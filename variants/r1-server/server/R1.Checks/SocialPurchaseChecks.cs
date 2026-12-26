using System.Text.Json.Nodes;
using Dvoroviki.R1;

namespace Dvoroviki.R1.Checks;

public sealed class SocialPurchaseChecks(string root,Action<bool,string> check)
{
    public async Task Run()
    {
        await using var store=new MemoryStore();var clock=new FixtureClock(new DateTimeOffset(2026,10,20,12,0,0,TimeSpan.Zero));
        var wire=new WireContract(Path.Combine(root,"server/R1/Contracts"));var provider=new FixtureEntitlementProvider();
        var policy=new R1Policy{FixtureValues=true,ScorePolicyVersion="FIXTURE_XP_UNIT_NOT_CANON"};
        var engine=new R1Engine(store,clock,policy,wire,new ContentCatalogue(Path.Combine(root,"server/R1/Inputs/Content-039d2771/content/r1-v001")),R1Balance.Load(Path.Combine(root,"data/balance.json")),provider);await engine.Initialize();
        List<FixtureIdentity> people=[];
        try
        {
            for(int n=0;n<20;n++){var person=new FixtureIdentity();people.Add(person);await FoundationChecks.Login(engine,person);}
            var a=people[0];var b=people[1];var c=people[2];
            async Task<ApiReply> Post(FixtureIdentity person,string path,object fields)=>await FoundationChecks.Call(engine,"POST",path,person.Token,await FoundationChecks.Mutation(engine,person,fields));
            var home=await Post(a,"/v1/communities",new{scope="home",catalog_name_id="home.sun"});wire.Validate("Membership",home.Body);Guid homeId=Codec.Id(home.Body,"community_id");
            async Task<ApiReply> Invite(FixtureIdentity issuer,Guid group,bool family=false)=>await Post(issuer,family?"/v1/families/invites":"/v1/invites",new{community_id=group,role="member"});
            var invitation=await Invite(a,homeId);var preview=await FoundationChecks.Call(engine,"POST","/v1/invites/preview",b.Token,Codec.Obj(new{invite_code=Codec.String(invitation.Body,"invite_code")}));wire.Validate("GroupView",preview.Body);
            check(preview.StatusCode==200&&preview.Body.ContainsKey("visibility_notice"),"social/invite preview explains visibility before explicit recipient confirmation");
            check((await FoundationChecks.Call(engine,"GET","/v1/communities/"+homeId,b.Token)).StatusCode==404,"social/preview does not grant membership");
            var joinBody=await FoundationChecks.Mutation(engine,b,new{scope="home",invite_code=Codec.String(invitation.Body,"invite_code")});
            var joined=await FoundationChecks.Call(engine,"POST","/v1/memberships",b.Token,joinBody);check(joined.StatusCode==200,"social/personal invitation plus authenticated confirmation joins closed scope");
            check(JsonNode.DeepEquals(joined.Body,(await FoundationChecks.Call(engine,"POST","/v1/memberships",b.Token,joinBody)).Body),"social/consumed invite preserves exact successful command replay");
            var reused=await Post(c,"/v1/memberships",new{scope="home",invite_code=Codec.String(invitation.Body,"invite_code")});check(reused.StatusCode==409,"social/one-time invitation cannot join another profile");
            var roster=await FoundationChecks.Call(engine,"GET","/v1/communities/"+homeId,a.Token);wire.Validate("GroupView",roster.Body);
            check(!roster.Body.ToJsonString().Contains(b.Profile.ToString(),StringComparison.Ordinal)&&!roster.Body.ToJsonString().Contains("xp",StringComparison.Ordinal),"social/organizer roster does not expose profile IDs/private progress");
            var school=await Post(a,"/v1/communities",new{scope="school",catalog_name_id="school.sun"});
            var unverified=await Invite(a,Codec.Id(school.Body,"community_id"));check(unverified.StatusCode==403,"social/school organizer requires independent operator verification, not self-claim");
            var yard=await Post(a,"/v1/communities",new{scope="yard",catalog_name_id="yard.sun"});wire.Validate("Membership",yard.Body);
            var district=await Post(a,"/v1/memberships",new{scope="district",locality_id="fixture-district-1"});
            var wrongCity=await Post(a,"/v1/memberships",new{scope="city",locality_id="fixture-city-2"});check(wrongCity.StatusCode==400,"social/city must match selected district");
            var city=await Post(a,"/v1/memberships",new{scope="city",locality_id="fixture-city-1"});var country=await Post(a,"/v1/memberships",new{scope="country",locality_id="ru"});
            var memberships=await FoundationChecks.Call(engine,"GET","/v1/memberships",a.Token);wire.Validate("MembershipList",memberships.Body);
            check(memberships.Body["memberships"]!.AsArray().Count==6,"social/all six territorial scopes exist independently of family");
            Guid countryId=Codec.Id(country.Body,"community_id"),cityId=Codec.Id(city.Body,"community_id");
            check((await FoundationChecks.Call(engine,"GET","/v1/communities/"+countryId,a.Token)).StatusCode==403,"privacy/public roster cannot bypass minimum-cohort hiding");
            var small=await FoundationChecks.Call(engine,"GET","/v1/leaderboards",a.Token,query:new(){{"scope","country"},{"community_id",countryId.ToString()},{"category","adventure"}});wire.Validate("Leaderboard",small.Body);
            check(Codec.String(small.Body,"state")=="small_sample"&&small.Body["rows"]!.AsArray().Count==0,"privacy/small public cohort emits no hidden rows or count");
            for(int n=1;n<20;n++)await Post(people[n],"/v1/memberships",new{scope="country",locality_id="ru"});
            // Explicit synthetic score rows exercise privacy projection; these are not populated production leaderboards.
            await store.Transact(w=>
            {
                foreach(var person in people)w.Scores.Add(new ScoreData{ProfileId=person.Profile,CommunityId=countryId,Scope="country",Season="r1-0000",Day="2026-10-20",Score=123});
                w.Scores.Add(new ScoreData{ProfileId=a.Profile,CommunityId=cityId,Scope="city",Season="r1-0000",Day="2026-10-20",Score=123});return true;
            });
            check((await FoundationChecks.Call(engine,"GET","/v1/leaderboards",a.Token,query:new(){{"scope","country"},{"community_id",countryId.ToString()},{"category","adventure"}})).Body["rows"]!.AsArray().Count==0,"privacy/same-day scores remain hidden and publication is stable within day");
            clock.Advance(TimeSpan.FromDays(1));foreach(var person in people.Take(3))await FoundationChecks.Login(engine,person);
            var published=await FoundationChecks.Call(engine,"GET","/v1/leaderboards",a.Token,query:new(){{"scope","country"},{"community_id",countryId.ToString()},{"category","adventure"}});wire.Validate("Leaderboard",published.Body);
            check(Codec.String(published.Body,"state")=="published"&&published.Body["rows"]!.AsArray().Count==20&&published.Body["rows"]!.AsArray().All(r=>r!["score_rounded"]!.GetValue<long>()==120&&r["rank"]!.GetValue<int>()==1),"privacy/20-member delayed daily table rounds to10 and ties rounded scores");
            check(!published.Body.ToJsonString().Contains("profile_id",StringComparison.Ordinal)&&published.Body["rows"]!.AsArray().All(r=>r!["avatar_id"]!.GetValue<string>()=="avatar_circle"),"privacy/public table has no linked identities or unique equipment");
            var revoke=await FoundationChecks.Call(engine,"DELETE","/v1/memberships/"+Codec.String(joined.Body,"membership_key"),a.Token,new JsonObject());check(revoke.StatusCode==200&&(await FoundationChecks.Call(engine,"GET","/v1/communities/"+homeId,b.Token)).StatusCode==404,"social/organizer exclusion immediately revokes saved-URL access");
            var anotherHome=await Post(b,"/v1/communities",new{scope="home",catalog_name_id="home.sun"});check(Codec.String(anotherHome.Body,"code")=="membership_switch_cooldown","social/closed-scope switch cannot move historical points during 28-day cooldown");
            var family=await Post(a,"/v1/families",new{catalog_name_id="family.corner"});wire.Validate("FamilyMembership",family.Body);Guid familyId=Codec.Id(family.Body,"group_id");
            var fi=await Invite(a,familyId,true);wire.Validate("FamilyInvite",fi.Body);var fj=await Post(b,"/v1/families/join",new{invite_code=Codec.String(fi.Body,"invite_code")});wire.Validate("FamilyMembership",fj.Body);
            check((await FoundationChecks.Call(engine,"GET","/v1/leaderboards",a.Token,query:new(){{"scope","family"},{"community_id",familyId.ToString()}})).StatusCode==400,"family/private group rejected by strict six-scope query enum, not seventh ranking");
            check((await FoundationChecks.Call(engine,"GET","/v1/account/profiles",a.Token)).StatusCode==403,"family/organizer does not gain account authority over any participant");
            var feed=await FoundationChecks.Call(engine,"GET","/v1/shared-events",b.Token,query:new(){{"community_id",familyId.ToString()}});wire.Validate("SharedFeed",feed.Body);check(feed.Body["cards"]!.AsArray().Count==0,"family/private activity never appears in feed automatically");
            var ticket=await Post(a,"/v1/tickets",new{kind="puzzle",content_id="PUZ-001",content_version="r1-v001"});
            var receipt=await Post(a,"/v1/completions",new{event_id=Guid.NewGuid(),ticket_id=Codec.Id(ticket.Body,"ticket_id"),kind="puzzle",answer=new{commands=new[]{"D","D","D","R","R","R"}}});
            var share=await Post(a,"/v1/shared-events",new{receipt_id=Codec.Id(receipt.Body,"receipt_id"),community_id=familyId});wire.Validate("ShareResult",share.Body);
            feed=await FoundationChecks.Call(engine,"GET","/v1/shared-events",b.Token,query:new(){{"community_id",familyId.ToString()}});
            check(feed.Body["cards"]!.AsArray().Count==1&&!feed.Body.ToJsonString().Contains("steps",StringComparison.Ordinal)&&!feed.Body.ToJsonString().Contains(a.Profile.ToString(),StringComparison.Ordinal),"family/explicit selected card exposes no raw measurements or account identity");
            await FoundationChecks.Call(engine,"DELETE","/v1/shared-events/"+Codec.String(share.Body,"shared_event_id"),a.Token,new JsonObject());
            check((await FoundationChecks.Call(engine,"GET","/v1/shared-events",b.Token,query:new(){{"community_id",familyId.ToString()}})).Body["cards"]!.AsArray().Count==0,"family/author can withdraw selected card");
            var group=await FoundationChecks.Call(engine,"GET","/v1/communities/"+familyId,b.Token);string alias=group.Body["members"]!.AsArray().Single(m=>m!["role"]!.GetValue<string>()=="organizer")!["alias"]!.GetValue<string>();
            var report=await Post(b,"/v1/reports",new{context_id="community:"+familyId,target_alias=alias,reason="unsafe"});
            var block=await Post(b,"/v1/blocks",new{context_id="community:"+familyId,target_alias=alias});check(report.StatusCode==200&&block.StatusCode==200,"social/context-scoped alias supports immediate canned report and block");
            var leave=await FoundationChecks.Call(engine,"DELETE","/v1/memberships/"+Codec.String(fj.Body,"membership_key"),b.Token,new JsonObject());
            check(leave.StatusCode==200&&(await FoundationChecks.Call(engine,"GET","/v1/shared-events",b.Token,query:new(){{"community_id",familyId.ToString()}})).StatusCode==404,"family/free leave immediately closes future feed without deleting personal progress");
            var blockedInvite=await Invite(a,familyId,true);var blockedJoin=await Post(b,"/v1/families/join",new{invite_code=Codec.String(blockedInvite.Body,"invite_code")});check(blockedJoin.StatusCode==403,"social/blocked issuer cannot bypass recipient choice with new invite");
            for(int n=0;n<5;n++)await Post(c,"/v1/families/join",new{invite_code="invalid-code"});
            check((await Post(c,"/v1/families/join",new{invite_code="invalid-code"})).StatusCode==429,"social/five invalid codes per15min limit persists despite rejected mutations");
            var manage=await FoundationChecks.Login(engine,a,"account_manage",a.Profile);string manageToken=Codec.String(manage.Body,"access_token");Guid account=await store.Read(w=>w.Profiles[a.Profile].AccountId);
            string reference=provider.Issue(account,"fixture.cosmetic.ribbon");
            var purchaseBody=Codec.Obj(new{command_id=Guid.NewGuid(),expected_revision=Codec.Long(manage.Body,"revision"),provider="fixture",receipt_ref=reference,product_id="fixture.cosmetic.ribbon"});
            long xpBefore=await store.Read(w=>w.Profiles[a.Profile].Heroes.Sum(h=>h.Xp)),sparksBefore=await store.Read(w=>w.Profiles[a.Profile].Sparks);
            var purchased=await FoundationChecks.Call(engine,"POST","/v1/purchases/verify",manageToken,purchaseBody);wire.Validate("Entitlement",purchased.Body);check(purchased.StatusCode==200,"purchases/injected trusted fixture adapter verifies opaque receipt");
            check(JsonNode.DeepEquals(purchased.Body,(await FoundationChecks.Call(engine,"POST","/v1/purchases/verify",manageToken,purchaseBody)).Body)&&await store.Read(w=>w.Entitlements.Count)==1,"purchases/replay cannot mint a second entitlement");
            var state=await FoundationChecks.Call(engine,"GET","/v1/profile",a.Token);string hero=state.Body["heroes"]![0]!["hero_id"]!.GetValue<string>();
            check(state.Body["inventory"]!.AsArray().Any(i=>i!.GetValue<string>()=="fixture.cosmetic.ribbon"),"purchases/active cosmetic is usable without XP or stat change");
            await Post(a,"/v1/profile/loadout",new{hero_ids=new[]{hero},active_hero_id=hero,equipped_item_ids=new[]{"fixture.cosmetic.ribbon"}});
            provider.Refund(reference);var restore=await FoundationChecks.Call(engine,"POST","/v1/purchases/restore",manageToken,new JsonObject());
            check(restore.StatusCode==200&&await store.Read(w=>w.Entitlements.Values.Single().State)=="refunded"&&await store.Read(w=>w.Profiles[a.Profile].Equipped.Count)==0,"purchases/trusted refund reconciliation removes entitlement/equipment");
            check(xpBefore==await store.Read(w=>w.Profiles[a.Profile].Heroes.Sum(h=>h.Xp))&&sparksBefore==await store.Read(w=>w.Profiles[a.Profile].Sparks),"purchases/verify restore refund never changes XP/currency/strength");
            var list=await FoundationChecks.Call(engine,"GET","/v1/purchases",manageToken);wire.Validate("EntitlementList",list.Body);
            check((await FoundationChecks.Call(engine,"POST","/v1/purchases/verify",a.Token,purchaseBody)).StatusCode==403,"purchases/profile bearer cannot substitute for recent account proof");
            var closed=new R1Engine(store,clock,new R1Policy(),wire,new ContentCatalogue(Path.Combine(root,"server/R1/Inputs/Content-039d2771/content/r1-v001")),R1Balance.Load(Path.Combine(root,"data/balance.json")));
            var real=(JsonObject)purchaseBody.DeepClone();real["provider"]="rustore";real["command_id"]=Guid.NewGuid().ToString();
            check((await FoundationChecks.Call(closed,"POST","/v1/purchases/verify",manageToken,real)).StatusCode==403,"purchases/unconfigured real provider is not reported as a live payment");
            var doomed=people[^1];var deletionProof=await FoundationChecks.Login(engine,doomed,"account_manage",doomed.Profile);
            await FoundationChecks.Call(engine,"DELETE","/v1/profile",Codec.String(deletionProof.Body,"access_token"),new JsonObject());
            var afterDeletion=await FoundationChecks.Call(engine,"GET","/v1/leaderboards",a.Token,query:new(){{"scope","country"},{"community_id",countryId.ToString()},{"category","adventure"}});
            check(Codec.String(afterDeletion.Body,"state")=="small_sample"&&afterDeletion.Body["rows"]!.AsArray().Count==0,"privacy/deletion immediately hides cached public alias and re-applies20-person minimum");
        }
        finally{foreach(var person in people)person.Dispose();}
    }
}
