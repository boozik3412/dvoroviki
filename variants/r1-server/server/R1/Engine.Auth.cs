using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Dvoroviki.Progression;

namespace Dvoroviki.R1;

public sealed partial class R1Engine
{
    private readonly IR1Store store;
    private readonly TimeProvider clock;
    private readonly R1Policy policy;
    private readonly WireContract wire;
    private readonly ContentCatalogue content;
    private readonly BalanceRules balance;
    private readonly IEntitlementProvider entitlementProvider;
    private DateTimeOffset Now => clock.GetUtcNow();
    public R1Engine(IR1Store store,TimeProvider clock,R1Policy policy,WireContract wire,ContentCatalogue content,BalanceRules balance,IEntitlementProvider? entitlementProvider=null)
    {this.store=store;this.clock=clock;this.policy=policy;this.wire=wire;this.content=content;this.balance=balance;this.entitlementProvider=entitlementProvider??new ClosedEntitlementProvider();}
    public Task Initialize() => store.Transact(w=>
    {
        if(w.SeasonEpoch==default)w.SeasonEpoch=new DateTimeOffset(Now.UtcDateTime.Date,TimeSpan.Zero);
        if(policy.OwnerApproved&&w.RuleActivationEpoch==default)w.RuleActivationEpoch=new DateTimeOffset(Now.UtcDateTime.Date,TimeSpan.Zero);
        if(policy.OwnerApproved){w.StateSchema=2;if(w.OriginId==Guid.Empty)w.OriginId=Guid.CreateVersion7();}
        InitializeExpeditions(w);
        return true;
    });
    public async Task<ApiReply> Request(string method,string path,string? bearer,JsonObject? request=null,Dictionary<string,string>? query=null)
    {
        ValidateHttp(method,path,request??new JsonObject(),query??[]);
        ApiReply result=await RequestCore(method,path,bearer,request,query);wire.ValidateResponse(method,path,result);return result;
    }
    public void ValidateHttp(string method,string path,JsonObject body,Dictionary<string,string> query)=>wire.ValidateHttp(method,path,body,query);
    private Task<ApiReply> RequestCore(string method,string path,string? bearer,JsonObject? request,Dictionary<string,string>? query)
    {
        JsonObject body=request??new JsonObject();
        if(path.StartsWith("/v1/purchases",StringComparison.Ordinal))return PurchaseRequest(method,path,bearer,body);
        return store.Transact(w=>
        {
            if(method=="POST" && path=="/v1/auth/challenges") {wire.Validate("ChallengeRequest",body);return Challenge(w,body);}
            if(method=="POST" && path=="/v1/auth/sessions") {wire.Validate("SessionRequest",body);return Login(w,body);}
            if(method=="POST" && path=="/v1/auth/recovery") {wire.Validate("RecoveryRequest",body);return Recover(w,body);}
            SessionData session=Authenticate(w,bearer);
            if(path=="/v1/auth/revoke" && method=="POST")
            {wire.Validate("Empty",body);session.Revoked=true;return new ApiReply(200,Codec.Obj(new{revision=0,status="revoked"}));}
            if(path=="/v1/auth/recovery-kit" && method=="POST")
            {
                wire.Validate("Empty",body);
                AccountData a=Manage(w,session);string secret=AuthCrypto.NewSecret();
                foreach(var pair in w.Recoveries.Where(p=>p.Value.AccountId==a.Id))pair.Value.Consumed=true;
                w.Recoveries[AuthCrypto.HashSecret(secret)]=new RecoveryData{AccountId=a.Id};
                return new ApiReply(200,Codec.Obj(new{recovery_code=secret,one_time=true}));
            }
            if(path=="/v1/account/profiles" && method=="GET")
            {
                AccountData a=Manage(w,session);
                Guid after=query is not null && query.TryGetValue("after",out string? cursor) && Guid.TryParse(cursor,out Guid parsed)?parsed:Guid.Empty;
                var ordered=a.Profiles.Where(w.Profiles.ContainsKey).Order().SkipWhile(id=>after!=Guid.Empty && id.CompareTo(after)<=0).Take(20);
                return new ApiReply(200,Codec.Obj(new{profiles=ordered.Select(id=>ProfileSummary(w.Profiles[id])).ToArray()}));
            }
            if(path=="/v1/account/profiles" && method=="POST")
            {
                wire.Validate("ProfileCreate",body);AccountData account=Manage(w,session);
                return Command(w,account.Id,path,body,next=>
                {
                    AccountData a=Manage(next,session);Revision(a.Revision,body);
                    if(Codec.String(body,"alias_id") is not("spark" or "leaf" or "star" or "cloud"))throw new ApiFault("alias_catalogue_required",400);
                    PlayerData p=NewProfile(a.Id,Codec.String(body,"alias_id"),Codec.String(body,"age_band"));
                    next.Profiles[p.Id]=p;a.Profiles.Add(p.Id);a.Revision++;
                    return new ApiReply(200,ProfileSummary(p));
                });
            }
            if(path=="/v1/account" && method=="DELETE")
            {
                wire.Validate("Empty",body);
                AccountData account=Manage(w,session);
                DeleteAccount(w,account);
                return new ApiReply(200,Codec.Obj(new{revision=0,status="deleted"}));
            }
            if(path=="/v1/profile" && method=="DELETE")
            {
                wire.Validate("Empty",body);
                _=Manage(w,session);Guid id=session.ProfileId??throw new ApiFault("forbidden",403);
                DeleteProfile(w,id);return new ApiReply(200,Codec.Obj(new{revision=0,status="deleted"}));
            }
            Guid profileId=Play(w,session).Id;
            return ProfileRequest(w,session,profileId,method,path,body,query??[]);
        });
    }
    private ApiReply Challenge(World w,JsonObject body)
    {
        if(policy.Mode!="internal_fixture")throw new ApiFault("age_policy_required",403);
        string key=Codec.String(body,"public_key_spki_base64");string fingerprint;
        try{fingerprint=AuthCrypto.Fingerprint(key);}catch(CryptographicException){throw new ApiFault("credential_invalid",401);}
        catch(FormatException){throw new ApiFault("credential_invalid",401);}
        string purpose=Codec.String(body,"purpose"),nonce=Codec.String(body,"client_nonce");
        if(nonce.Length<16)throw new ApiFault("invalid_schema",400);
        Guid? profile=body["profile_key"] is null?null:Codec.Id(body,"profile_key");
        string id=Guid.NewGuid().ToString("D"),random=AuthCrypto.NewSecret();
        string text=$"DV-R1-AUTH-V1\n{id}\n{nonce}\n{random}";
        var c=new ChallengeData{Id=id,PublicSpki=key,Fingerprint=fingerprint,Purpose=purpose,ProfileId=profile,
            SigningText=text,ClientNonce=nonce,RandomChallenge=random,Expires=Now.AddMinutes(2)};
        w.Challenges[id]=c;
        foreach(string old in w.Challenges.Where(p=>p.Value.Expires<Now.AddHours(-1)).Select(p=>p.Key).ToArray())w.Challenges.Remove(old);
        return new ApiReply(200,Codec.Obj(new{challenge_id=id,challenge=random,client_nonce=nonce,expires_utc=Codec.Utc(c.Expires),algorithm="ES256-SPKI-P1363",signing_text=text}));
    }
    private ApiReply Login(World w,JsonObject body)
    {
        string id=Codec.String(body,"challenge_id");
        if(!w.Challenges.TryGetValue(id,out ChallengeData? c)||c.Consumed||Now>=c.Expires)throw new ApiFault("challenge_invalid",401);
        if(!AuthCrypto.Verify(c.PublicSpki,c.SigningText,Codec.String(body,"signature_base64")))throw new ApiFault("credential_invalid",401);
        if(w.DeletedCredentials.Contains(c.Fingerprint))throw new ApiFault("credential_invalid",401);
        c.Consumed=true;
        AccountData? a=w.Accounts.Values.SingleOrDefault(a=>a.CredentialFingerprint==c.Fingerprint);
        if(a is null)
        {
            a=new AccountData{Id=Guid.CreateVersion7(),CredentialFingerprint=c.Fingerprint,PublicSpki=c.PublicSpki,FixtureOnly=true};
            var p=NewProfile(a.Id,"spark","unknown");a.Profiles.Add(p.Id);w.Accounts.Add(a.Id,a);w.Profiles.Add(p.Id,p);
        }
        Guid selected=c.ProfileId??a.Profiles.FirstOrDefault(w.Profiles.ContainsKey);
        bool emptyManagement=c.Purpose=="account_manage"&&c.ProfileId is null&&a.Profiles.Count==0;
        if(!emptyManagement&&(!a.Profiles.Contains(selected)||!w.Profiles.ContainsKey(selected)||w.DeletedProfiles.Contains(selected)))throw new ApiFault("forbidden",403);
        string secret=AuthCrypto.NewSecret();var session=new SessionData{AccountId=a.Id,ProfileId=emptyManagement?null:selected,Purpose=c.Purpose,Issued=Now,Expires=Now.AddMinutes(c.Purpose=="account_manage"?5:15)};
        w.Sessions[AuthCrypto.HashSecret(secret)]=session;
        return new ApiReply(200,Codec.Obj(new{access_token=secret,token_type="Bearer",expires_utc=Codec.Utc(session.Expires),purpose=session.Purpose,
            profile_key=session.ProfileId,revision=session.Purpose=="account_manage"?a.Revision:w.Profiles[selected].Revision,fixture_only=a.FixtureOnly,age_policy_state="unknown"}));
    }
    private ApiReply Recover(World w,JsonObject body)
    {
        string hash=AuthCrypto.HashSecret(Codec.String(body,"recovery_code"));
        if(!w.Recoveries.TryGetValue(hash,out var recovery)||recovery.Consumed||!w.Accounts.TryGetValue(recovery.AccountId,out var a))throw new ApiFault("credential_invalid",401);
        string key=Codec.String(body,"new_public_key_spki_base64"),fingerprint;
        try{fingerprint=AuthCrypto.Fingerprint(key);}catch(Exception e) when(e is FormatException or CryptographicException){throw new ApiFault("credential_invalid",401);}
        if(w.Accounts.Values.Any(x=>x.Id!=a.Id&&x.CredentialFingerprint==fingerprint)||w.DeletedCredentials.Contains(fingerprint))throw new ApiFault("credential_invalid",401);
        recovery.Consumed=true;w.DeletedCredentials.Add(a.CredentialFingerprint);a.CredentialFingerprint=fingerprint;a.PublicSpki=key;a.Revision++;
        foreach(var s in w.Sessions.Values.Where(s=>s.AccountId==a.Id))s.Revoked=true;
        return new ApiReply(200,Codec.Obj(new{revision=a.Revision,status="credential_recovered_login_required"}));
    }
    private SessionData Authenticate(World w,string? token)
    {
        if(token is null||token.Length>256||!w.Sessions.TryGetValue(AuthCrypto.HashSecret(token),out var session))throw new ApiFault("credential_invalid",401);
        if(session.Revoked||!w.Accounts.ContainsKey(session.AccountId))throw new ApiFault("session_revoked",401);
        if(Now>=session.Expires)throw new ApiFault("session_expired",401);
        return session;
    }
    private AccountData Manage(World w,SessionData s)
    {
        if(s.Purpose!="account_manage"||Now-s.Issued>TimeSpan.FromMinutes(5)||!w.Accounts.TryGetValue(s.AccountId,out var a))throw new ApiFault("reauthentication_required",403);
        return a;
    }
    private static PlayerData Play(World w,SessionData s)
    {
        if(s.Purpose!="profile_login"||s.ProfileId is not Guid id||!w.Profiles.TryGetValue(id,out var p)||p.AccountId!=s.AccountId||w.DeletedProfiles.Contains(id))throw new ApiFault("forbidden",403);
        return p;
    }
    private PlayerData NewProfile(Guid account,string alias,string age)
    {
        var h=new HeroData{Id=Guid.CreateVersion7(),Archetype=new[]{"impulse","bastion","glyph"}[RandomNumberGenerator.GetInt32(3)]};
        return new PlayerData{Id=Guid.CreateVersion7(),AccountId=account,AliasId=alias,AgeBand=age,Heroes=[h],ActiveHeroId=h.Id,LastSeen=Now,DecayAnchor=Now};
    }
    private static JsonObject ProfileSummary(PlayerData p)=>Codec.Obj(new{profile_key=p.Id,alias_id=p.AliasId,revision=p.Revision,deletion_state="active"});
    private static void Revision(long current,JsonObject body){if(Codec.Long(body,"expected_revision")!=current)throw new ApiFault("stale_revision");}
    private static ApiReply Command(World w,Guid subject,string route,JsonObject body,Func<World,ApiReply> action,Func<ApiReply,World,ApiReply>? projection=null)
    {
        Guid id=Codec.Id(body,"command_id");string key=subject.ToString("D")+"|"+id.ToString("D");
        string hash=Codec.CanonicalHash(Codec.Obj(new{route,body}));
        if(w.Commands.TryGetValue(key,out var old))
        {
            if(old.PayloadHash==hash)return new ApiReply(old.StatusCode,(JsonObject)old.Body.DeepClone());
            var error=Codec.Error("duplicate_payload");return projection is null?error:projection(error,w);
        }
        World fork=Codec.Clone(w);ApiReply result;
        try{result=action(fork);Adopt(w,fork);}
        catch(ApiFault e){result=Codec.Error(e.Code,e.Status,e.Retryable);}
        if(projection is not null)result=projection(result,w);
        w.Commands[key]=new CommandData{PayloadHash=hash,StatusCode=result.StatusCode,Body=(JsonObject)result.Body.DeepClone()};
        return result;
    }
    internal static void Adopt(World w,World c)
    {
        w.StorageRevision=c.StorageRevision;w.AliasSecret=c.AliasSecret;w.SeasonEpoch=c.SeasonEpoch;
        w.Accounts=c.Accounts;w.Challenges=c.Challenges;w.Sessions=c.Sessions;w.Recoveries=c.Recoveries;w.Profiles=c.Profiles;
        w.Tickets=c.Tickets;w.Leases=c.Leases;w.Receipts=c.Receipts;w.Outbox=c.Outbox;w.Commands=c.Commands;
        w.Matches=c.Matches;w.ConnectTickets=c.ConnectTickets;w.Communities=c.Communities;w.Memberships=c.Memberships;
        w.Invites=c.Invites;w.Boards=c.Boards;w.Scores=c.Scores;w.Blocks=c.Blocks;w.Reports=c.Reports;w.SharedEvents=c.SharedEvents;
        w.Entitlements=c.Entitlements;w.DeletedProfiles=c.DeletedProfiles;w.DeletedCredentials=c.DeletedCredentials;
        w.Migrations=c.Migrations;
        w.StateSchema=c.StateSchema;w.RuleActivationEpoch=c.RuleActivationEpoch;w.GameCounters=c.GameCounters;w.OriginId=c.OriginId;
    }
    internal static void DeleteProfile(World w,Guid id)
    {
        if(!w.Profiles.Remove(id,out var profile))return;
        w.DeletedProfiles.Add(id);
        if(w.Accounts.TryGetValue(profile.AccountId,out var a)){a.Profiles.Remove(id);a.Revision++;}
        foreach(var s in w.Sessions.Values.Where(s=>s.ProfileId==id))s.Revoked=true;
        foreach(var m in w.Memberships.Values.Where(m=>m.ProfileId==id))m.State="revoked";
        foreach(Guid key in w.Receipts.Where(p=>p.Value.ProfileId==id).Select(p=>p.Key).ToArray()){w.Receipts.Remove(key);w.Outbox.Remove(key);}
        foreach(Guid key in w.Tickets.Where(p=>p.Value.ProfileId==id).Select(p=>p.Key).ToArray())w.Tickets.Remove(key);
        foreach(Guid key in w.Leases.Where(p=>p.Value.ProfileId==id).Select(p=>p.Key).ToArray())w.Leases.Remove(key);
        foreach(string key in w.Commands.Keys.Where(k=>k.StartsWith(id.ToString("D")+"|",StringComparison.Ordinal)).ToArray())w.Commands.Remove(key);
        foreach(var e in w.SharedEvents.Values.Where(e=>e.Author==id))e.Hidden=true;
        w.Scores.RemoveAll(s=>s.ProfileId==id);
    }
    internal static void DeleteAccount(World w,AccountData account)
    {
        foreach(Guid id in account.Profiles.ToArray())DeleteProfile(w,id);
        w.DeletedCredentials.Add(account.CredentialFingerprint);w.Accounts.Remove(account.Id);
        foreach(var s in w.Sessions.Values.Where(s=>s.AccountId==account.Id))s.Revoked=true;
        foreach(var r in w.Recoveries.Values.Where(r=>r.AccountId==account.Id))r.Consumed=true;
        foreach(string key in w.Commands.Keys.Where(k=>k.StartsWith(account.Id.ToString("D")+"|",StringComparison.Ordinal)).ToArray())w.Commands.Remove(key);
        foreach(string key in w.Entitlements.Where(p=>p.Value.AccountId==account.Id).Select(p=>p.Key).ToArray())w.Entitlements.Remove(key);
    }
}
