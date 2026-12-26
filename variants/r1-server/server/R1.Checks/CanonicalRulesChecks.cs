using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Dvoroviki.R1;

namespace Dvoroviki.R1.Checks;

public sealed class CanonicalRulesChecks(string root,Action<bool,string> check)
{
    public async Task Run()
    {
        string directory=Path.Combine(root,"server/R1/Contracts");var wire=new WireContract(directory);JsonObject canonical=wire.Document;
        var content=new ContentCatalogue(Path.Combine(root,"server/R1/Inputs/Content-039d2771/content/r1-v001"));var balance=R1Balance.Load(Path.Combine(root,"data/balance.json"));
        var original=JsonNode.Parse(File.ReadAllText(Path.Combine(directory,"contract-v1.2.json")))!.AsObject();
        var identifierOnly=JsonNode.Parse(File.ReadAllText(Path.Combine(directory,"contract-v1.2-cf06.json")))!.AsObject();identifierOnly["rules"]!["varezhka"]!["version"]=original["rules"]!["varezhka"]!["version"]!.DeepClone();
        check(JsonNode.DeepEquals(original,identifierOnly),"CF06/full canonical document differs from frozen1.2 ONLY at /rules/varezhka/version");
        await using var store=new MemoryStore();var clock=new FixtureClock(new DateTimeOffset(2026,10,20,0,0,0,TimeSpan.Zero));var engine=new R1Engine(store,clock,new R1Policy(),wire,content,balance);await engine.Initialize();
        ApiReply capabilities=R1Host.Capabilities(engine);wire.ValidateResponse("GET","/v1/capabilities",capabilities);
        check(Codec.String(capabilities.Body,"contract_version")==Codec.String(canonical,"contract_version"),"CF06/capabilities wire version comes from actual host factory and agrees with current contract");
        string[] modes=capabilities.Body["modes"]!.AsArray().Select(n=>n!.GetValue<string>()).ToArray();
        check(modes.SequenceEqual(new[]{"chalk","varezhka"})&&!capabilities.Body["real_users_enabled"]!.GetValue<bool>(),"CF06/only implemented modes advertised; real-user gate unchanged");
        foreach(string mode in modes)
        {
            string advertised=Codec.String(canonical["rules"]![mode]!.AsObject(),"version");
            int[] counts=mode=="chalk"?[2]:canonical["rules"]![mode]!["participants"]!.AsArray().Select(n=>n!.GetValue<int>()).ToArray();
            foreach(int count in counts)
            {
                List<FixtureIdentity> identities=[];List<R1Connection> connections=[];Guid match=Guid.Empty;string? room=null;bool joinedAll=true;
                try
                {
                    for(int seat=0;seat<count;seat++)
                    {
                        var identity=new FixtureIdentity();identities.Add(identity);await FoundationChecks.Login(engine,identity);
                        var invalid=await FoundationChecks.Call(engine,"POST","/v1/matches",identity.Token,await FoundationChecks.Mutation(engine,identity,new{mode,participants=count,rules_version=advertised+"-unknown"}));
                        check(invalid.StatusCode==409&&Codec.String(invalid.Body,"code")=="rules_version_unsupported",$"CF06/{mode}/{count}p/seat{seat} wrong rules version rejected");
                        // This is the regression seam: NEVER substitute Game.RulesVersion or R1Engine.VarezhkaRules here.
                        var result=await FoundationChecks.Call(engine,"POST","/v1/matches",identity.Token,await FoundationChecks.Mutation(engine,identity,new{mode,participants=count,rules_version=advertised,room_code=room}));
                        bool accepted=result.StatusCode==200;
                        check(accepted,$"CF06/{mode}/{count}p/seat{seat} create or join accepts CANONICAL rules.version={advertised}");
                        if(!accepted){joinedAll=false;continue;}
                        wire.Validate("MatchReference",result.Body);
                        check(Codec.String(result.Body,"rules_version")==advertised,$"CF06/{mode}/{count}p/seat{seat} reply rules version equals published pin");
                        if(match==Guid.Empty)match=Codec.Id(result.Body,"match_id");
                        check(Codec.Id(result.Body,"match_id")==match,$"CF06/{mode}/{count}p/seat{seat} joins the same authorized room");room=Codec.String(result.Body,"room_code");
                    }
                    if(!joinedAll)continue;
                    foreach(var identity in identities)
                    {
                        var connectTicket=await FoundationChecks.Call(engine,"POST","/v1/matches/"+match+"/connect-ticket",identity.Token,new JsonObject());
                        check(Codec.String(connectTicket.Body,"protocol")==Codec.String(canonical["websocket"]!.AsObject(),"subprotocol"),$"CF06/{mode}/{count}p connect protocol agrees with canonical");
                        var frame=Codec.Obj(new{type="connect",contract_version=Codec.String(canonical,"contract_version"),connect_ticket=Codec.String(connectTicket.Body,"connect_ticket")});
                        connections.Add(await engine.Connect(frame,Guid.NewGuid().ToString("N")));
                    }
                    foreach(var connection in connections)
                    {
                        var snapshot=await engine.ConnectionSnapshot(connection);
                        var ready=Codec.Obj(new{type="command",contract_version=Codec.String(canonical,"contract_version"),match_id=match,command_id=Guid.NewGuid(),expected_revision=Codec.Long(snapshot,"revision"),action="ready",payload=new JsonObject()});
                        var reply=await engine.MatchCommand(connection,ready);wire.Validate("MatchReply",reply.Body);check(reply.StatusCode==200,$"CF06/{mode}/{count}p canonical wire ready accepted");
                    }
                    var running=await engine.ConnectionSnapshot(connections[0]);wire.Validate("MatchSnapshot",running);
                    check(Codec.String(running,"state")=="running"&&Codec.String(running,"contract_version")==Codec.String(canonical,"contract_version"),$"CF06/{mode}/{count}p advertised create/join/connect/ready reaches running");
                    if(mode=="varezhka")
                    {
                        var views=await Task.WhenAll(connections.Select(engine.ConnectionSnapshot));int observer=running["varezhka"]!["observer_seat"]!.GetValue<int>(),executor=running["varezhka"]!["executor_seat"]!.GetValue<int>();
                        check(views.Count(v=>v.ContainsKey("private_clue"))==1&&views[observer].ContainsKey("private_clue"),$"CF06/varezhka/{count}p canonical join preserves private clue filtering");
                        string direction=Codec.String(views[observer]["private_clue"]!.AsObject(),"direction");
                        await MatchChecks.Send(engine,connections[observer],"varezhka.signal",Codec.Obj(new{direction}));await MatchChecks.Send(engine,connections[executor],"varezhka.choose",Codec.Obj(new{direction}));
                        check((await engine.ConnectionSnapshot(connections[0]))["varezhka"]!["step_index"]!.GetValue<int>()==1,$"CF06/varezhka/{count}p canonical-version room performs authoritative step");
                    }
                    await MatchChecks.Send(engine,connections[0],"cancel",new JsonObject());
                }
                finally{foreach(var c in connections)await engine.Disconnect(c);foreach(var i in identities)i.Dispose();}
            }
        }
        using var probe=new FixtureIdentity();var session=await FoundationChecks.Login(engine,probe);
        check(Codec.String(session.Body,"token_type")=="Bearer","CF06/session Bearer contract unchanged");
        var challenge=await FoundationChecks.Call(engine,"POST","/v1/auth/challenges",body:Codec.Obj(new{public_key_spki_base64=probe.PublicKey,client_nonce=AuthCrypto.NewSecret(),purpose="profile_login"}));
        check(Codec.String(challenge.Body,"algorithm")=="ES256-SPKI-P1363"&&Codec.String(challenge.Body,"signing_text").StartsWith("DV-R1-AUTH-V1\n",StringComparison.Ordinal),"CF06/auth algorithm and signing-text version agree with public auth contract");
        var manifest=await FoundationChecks.Call(engine,"GET","/v1/content/manifest",probe.Token);wire.Validate("ContentManifest",manifest.Body);
        check(Codec.String(manifest.Body,"content_version")==content.Version&&Codec.Long(manifest.Body,"schema_version")==1,"CF06/content manifest wire schema/version agree with pinned catalogue");
        var ticket=await FoundationChecks.Call(engine,"POST","/v1/tickets",probe.Token,await FoundationChecks.Mutation(engine,probe,new{kind="puzzle",content_id="PUZ-001",content_version=Codec.String(manifest.Body,"content_version")}));
        check(ticket.StatusCode==200&&Codec.String(ticket.Body,"rules_version")==balance.Version&&Codec.String(ticket.Body,"content_version")==content.Version,"CF06/ticket content/rules versions come from pinned producer inputs");
        var complete=await FoundationChecks.Call(engine,"POST","/v1/completions",probe.Token,await FoundationChecks.Mutation(engine,probe,new{event_id=Guid.NewGuid(),ticket_id=Codec.Id(ticket.Body,"ticket_id"),kind="puzzle",answer=new{commands=new[]{"D","D","D","R","R","R"}}}));
        check(complete.StatusCode==200&&Codec.String(complete.Body,"rules_version")==Codec.String(ticket.Body,"rules_version"),"CF06/receipt preserves issued balance rules version");
        var automatic=await FoundationChecks.Call(engine,"POST","/v1/matches",probe.Token,await FoundationChecks.Mutation(engine,probe,new{mode="automatics",participants=2,rules_version="automatics-r1-proposed-shield2"}));
        check(automatic.StatusCode==409&&Codec.String(automatic.Body,"code")=="automatics_rules_required","CF06/inactive Automatics proposal remains rejected, never advertised as ready");
        var retired=await FoundationChecks.Call(engine,"POST","/v1/matches",probe.Token,await FoundationChecks.Mutation(engine,probe,new{mode="varezhka",participants=2,rules_version=Codec.String(original["rules"]!["varezhka"]!.AsObject(),"version")}));
        check(retired.StatusCode==409&&Codec.String(retired.Body,"code")=="rules_version_unsupported","CF06/retired erroneous canonical baseline pin explicitly rejected, no silent alias");
        var badEnvelope=Codec.Obj(new{type="connect",contract_version="r1-wire-1.1.0",connect_ticket="not-a-ticket"});bool unsupported=false;
        try{wire.Validate("ConnectFrame",badEnvelope);}catch(ApiFault e){unsupported=e.Code=="invalid_schema";}check(unsupported,"CF06/wrong wire version remains strictly rejected while1.2 transport version stays unchanged");
        foreach(string name in new[]{"ConnectFrame","MatchCommand","MatchSnapshot","Capabilities"})
            check(canonical["$defs"]![name]!["properties"]!["contract_version"]!["enum"]!.AsArray().Single()!.GetValue<string>()==Codec.String(canonical,"contract_version"),"CF06/wire version enum agrees in "+name);
        check(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(directory,"contract-v1.2.json")))).ToLowerInvariant()=="699c112340e790fbf3fa5eb6e971df53fead378b597a91b4f2ef28841eace4dc","CF06/frozen original 1.2 bytes and failed historical pin preserved");
    }
}
