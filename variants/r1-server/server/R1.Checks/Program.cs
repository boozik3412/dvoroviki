using System.Security.Cryptography;
using System.Text;
using Dvoroviki.R1;
using Dvoroviki.R1.Checks;
using Dvoroviki.R1.Checks.Proposals;

if(args.Length==2&&args[0]=="--team-host-pins01")
{
    int hostPassed=0,hostFailed=0;
    void HostCheck(bool ok,string label){if(ok){hostPassed++;Console.WriteLine("PASS "+label);}else{hostFailed++;Console.WriteLine("FAIL "+label);}}
    try{new TeamHostBindingChecks(Path.GetFullPath(args[1]),HostCheck).Run();}
    catch(Exception e){hostFailed++;Console.WriteLine("FAIL team-host "+e.GetType().Name+": "+e.Message);Console.WriteLine(e.StackTrace);}
    Console.WriteLine($"host_passed={hostPassed} host_failed={hostFailed}");return hostFailed==0?0:1;
}

if(args.Length==2&&args[0]=="--team-loadout01")
{
    int teamPassed=0,teamFailed=0;
    void TeamCheck(bool ok,string label){if(ok){teamPassed++;Console.WriteLine("PASS "+label);}else{teamFailed++;Console.WriteLine("FAIL "+label);}}
    try{await new TeamLoadoutChecks(Path.GetFullPath(args[1]),TeamCheck).Run();}
    catch(Exception e){teamFailed++;Console.WriteLine("FAIL team/loadout uncaught "+e.GetType().Name);}
    Console.WriteLine($"team_passed={teamPassed} team_failed={teamFailed}");return teamFailed==0?0:1;
}

if(args.Contains("--s01-before",StringComparer.Ordinal))return S01DeliveryChecks.Before();
if(args.Length==3&&args[0]=="--s01-delivery")return await S01DeliveryChecks.Run(args[1],args[2]);

int passed = 0, failed = 0;
void Check(bool ok, string label)
{
    if (ok) { passed++; Console.WriteLine("PASS " + label); }
    else { failed++; Console.WriteLine("FAIL " + label); }
}
bool recoveryOnly=args.Contains("--recovery-only",StringComparer.Ordinal);
bool finalHttp=args.Contains("--final-http",StringComparer.Ordinal);
bool proposalOnly=args.Contains("--proposal-only",StringComparer.Ordinal);
bool cf06Only=args.Contains("--cf06-only",StringComparer.Ordinal);
bool e01Only=args.Contains("--e01-only",StringComparer.Ordinal);
bool e01Runtime=args.Contains("--e01-runtime",StringComparer.Ordinal);
bool e01Bundle=args.Contains("--e01-bundle",StringComparer.Ordinal);
bool e01Standings=args.Contains("--e01-standings",StringComparer.Ordinal);
bool e02Only=args.Contains("--e02-only",StringComparer.Ordinal);
bool e02Mode=args.Any(a=>a.StartsWith("--e02-",StringComparison.Ordinal));
var e02Flags=args.Where(a=>a.StartsWith("--e02-",StringComparison.Ordinal)).ToArray();
if(e02Flags.Length>1||e02Flags.Any(a=>a is not("--e02-only" or "--e02-contract" or "--e02-runtime" or "--e02-targeted" or "--e02-bundle" or "--e02-export" or "--e02-examples")))
{Console.Error.WriteLine("Exactly one known E02 mode required; native modes need a fresh exact grant.");return 2;}
if(!recoveryOnly&&!finalHttp&&!proposalOnly&&!cf06Only&&!e01Only&&!e01Runtime&&!e01Bundle&&!e01Standings&&!e02Mode)
{
using (var key = ECDsa.Create(ECCurve.NamedCurves.nistP256))
{
    const string text = "DV-R1-AUTH-V1\nfixture-challenge\nnonce\nrandom";
    string publicKey = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
    string signature = Convert.ToBase64String(key.SignData(Encoding.UTF8.GetBytes(text), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
    Check(AuthCrypto.Verify(publicKey, text, signature), "valid device possession proof is accepted");
    Check(!AuthCrypto.Verify(publicKey, text + "altered", signature), "signature cannot authenticate altered challenge");
    Check(!AuthCrypto.Verify(publicKey, text, "not-base64"), "malformed signature is rejected without an internal error");
}
}
string root=Path.GetFullPath(args.Length>0?args[0]:Directory.GetCurrentDirectory());
if(args.Contains("--e02-examples",StringComparer.Ordinal))
{
    Console.WriteLine((await new E02SourceChecks(root,Check).ConsumerExamples()).ToJsonString(Codec.Json));return 0;
}
if(args.Contains("--e02-export",StringComparer.Ordinal))
{
    var catalogue=new ContentCatalogue(Path.Combine(root,"server/R1/Inputs/Content-039d2771/content/r1-v001"));var mapping=catalogue.Expeditions.Mapping();
    Console.WriteLine(mapping.ToJsonString(Codec.Json));Console.Error.WriteLine("E02_MAPPING_CANONICAL_SHA256="+Codec.CanonicalHash(mapping));return 0;
}
if(!recoveryOnly&&!finalHttp&&!proposalOnly&&!cf06Only&&!e01Only&&!e01Runtime&&!e01Bundle&&!e01Standings&&!e02Mode)
{
try {await new FoundationChecks(root,Check).Run();}
catch(Exception e){failed++;Console.WriteLine("FAIL foundation uncaught "+e.GetType().Name+": "+e.Message);Console.WriteLine(e.StackTrace);}
try {await new ContractChecks(root,Check).Run();}
catch(Exception e){failed++;Console.WriteLine("FAIL contract uncaught "+e.GetType().Name+": "+e.Message);Console.WriteLine(e.StackTrace);}
try {await new MatchChecks(root,Check).Run();}
catch(Exception e){failed++;Console.WriteLine("FAIL matches uncaught "+e.GetType().Name+": "+e.Message);Console.WriteLine(e.StackTrace);}
try {await new SocialPurchaseChecks(root,Check).Run();}
catch(Exception e){failed++;Console.WriteLine("FAIL social/purchases uncaught "+e.GetType().Name+": "+e.Message);Console.WriteLine(e.StackTrace);}
try {await new EdgeChecks(root,Check).Run();}
catch(Exception e){failed++;Console.WriteLine("FAIL edges uncaught "+e.GetType().Name+": "+e.Message);Console.WriteLine(e.StackTrace);}
try {await new HttpContractChecks(root,Check).Run();}
catch(Exception e){failed++;Console.WriteLine("FAIL HTTP contract uncaught "+e.GetType().Name+": "+e.Message);Console.WriteLine(e.StackTrace);}
}
if(e01Only||(!recoveryOnly&&!finalHttp&&!proposalOnly&&!cf06Only&&!e01Runtime&&!e01Bundle&&!e01Standings&&!e02Mode))
{
    try{await new E01SourceChecks(root,Check).Run();}catch(Exception e){failed++;Console.WriteLine("FAIL E01 "+e.GetType().Name+": "+e.Message);Console.WriteLine(e.StackTrace);}
}
if(e02Only||(!recoveryOnly&&!finalHttp&&!proposalOnly&&!cf06Only&&!e01Only&&!e01Runtime&&!e01Bundle&&!e01Standings&&!e02Mode))
{
    try{await new E02SourceChecks(root,Check).Run();}catch(Exception e){failed++;Console.WriteLine("FAIL E02 "+e.GetType().Name+": "+e.Message);Console.WriteLine(e.StackTrace);}
}
if(args.Contains("--e02-contract",StringComparer.Ordinal))
{
    try{await new HttpContractChecks(root,Check).Run();}catch(Exception e){failed++;Console.WriteLine("FAIL E02contract "+e.GetType().Name+": "+e.Message);Console.WriteLine(e.StackTrace);}
}
if(args.Contains("--e02-runtime",StringComparer.Ordinal))
{
    try{await new E02RuntimeChecks(root,Check).Run();}catch(Exception e){failed++;Console.WriteLine("FAIL E02runtime "+e.GetType().Name+": "+e.Message);Console.WriteLine(e.StackTrace);}
}
if(args.Contains("--e02-targeted",StringComparer.Ordinal))
{
    try{await new E02RuntimeChecks(root,Check).RunTargeted();}catch(Exception e){failed++;Console.WriteLine("FAIL E02target "+e.GetType().Name+": "+e.Message);Console.WriteLine(e.StackTrace);}
}
if(args.Contains("--e02-bundle",StringComparer.Ordinal))
{
    try{await new E02RuntimeChecks(root,Check).RunBundle();}catch(Exception e){failed++;Console.WriteLine("FAIL E02bundle "+e.GetType().Name+": "+e.Message);Console.WriteLine(e.StackTrace);}
}
if(e01Standings)
{
    try{await new E01RuntimeChecks(root,Check).RunStandings();}catch(Exception e){failed++;Console.WriteLine("FAIL E01standings "+e.GetType().Name+": "+e.Message);Console.WriteLine(e.StackTrace);}
}
if(e01Bundle)
{
    try{await new E01RuntimeChecks(root,Check).RunBundle();}catch(Exception e){failed++;Console.WriteLine("FAIL E01bundle "+e.GetType().Name+": "+e.Message);Console.WriteLine(e.StackTrace);}
}
if(e01Runtime)
{
    try{await new E01RuntimeChecks(root,Check).Run();}catch(Exception e){failed++;Console.WriteLine("FAIL E01runtime "+e.GetType().Name+": "+e.Message);Console.WriteLine(e.StackTrace);}
}
if(cf06Only||(!recoveryOnly&&!finalHttp&&!proposalOnly&&!e01Only&&!e01Runtime&&!e01Bundle&&!e01Standings&&!e02Mode))
{
    try{await new CanonicalRulesChecks(root,Check).Run();}
    catch(Exception e){failed++;Console.WriteLine("FAIL CF06 uncaught "+e.GetType().Name+": "+e.Message);Console.WriteLine(e.StackTrace);}
}
if(proposalOnly||(!recoveryOnly&&!finalHttp&&!cf06Only&&!e01Only&&!e01Runtime&&!e01Bundle&&!e01Standings&&!e02Mode))
{
    try{new ProposalChecks(root,Check).Run(proposalOnly);}
    catch(Exception e){failed++;Console.WriteLine("FAIL inactive proposals "+e.GetType().Name+": "+e.Message);Console.WriteLine(e.StackTrace);}
}
int runtimeIndex=Array.IndexOf(args,recoveryOnly?"--recovery-only":finalHttp?"--final-http":"--runtime");
if(runtimeIndex>=0)
{
    if(args.Length!=runtimeIndex+5){Console.Error.WriteLine("Runtime arguments: <root> --runtime <pg-port> <owned-db> <fresh-owned-restore-db> <exact-pg-datadir>");return 2;}
    try{var runtime=new RuntimeChecks(root,int.Parse(args[runtimeIndex+1]),args[runtimeIndex+2],args[runtimeIndex+3],args[runtimeIndex+4],Check);if(recoveryOnly)await runtime.RunRecoveryOnly();else if(finalHttp)await runtime.RunFinalHttp();else await runtime.Run();}
    catch(Exception e){failed++;Console.WriteLine("FAIL runtime uncaught "+e.GetType().Name+": "+e.Message);Console.WriteLine(e.StackTrace);}
}
Console.WriteLine($"passed={passed} failed={failed}");
return failed == 0 ? 0 : 1;
