using System.Security.Cryptography;
using System.Text;
using Dvoroviki.R1;
using Dvoroviki.R1.Checks;
using Dvoroviki.R1.Checks.Proposals;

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
if(!recoveryOnly&&!finalHttp&&!proposalOnly&&!cf06Only)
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
if(!recoveryOnly&&!finalHttp&&!proposalOnly&&!cf06Only)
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
if(cf06Only||(!recoveryOnly&&!finalHttp&&!proposalOnly))
{
    try{await new CanonicalRulesChecks(root,Check).Run();}
    catch(Exception e){failed++;Console.WriteLine("FAIL CF06 uncaught "+e.GetType().Name+": "+e.Message);Console.WriteLine(e.StackTrace);}
}
if(proposalOnly||(!recoveryOnly&&!finalHttp&&!cf06Only))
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
