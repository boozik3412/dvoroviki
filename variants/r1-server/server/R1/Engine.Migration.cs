using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Dvoroviki.Headquarters;
using Dvoroviki.Headquarters.Client;

namespace Dvoroviki.R1;

public sealed partial class R1Engine
{
    private ApiReply ImportMvp(World w,PlayerData p,JsonObject b)
    {
        if(policy.Mode!="internal_fixture")throw new ApiFault("synthetic_migration_only",403);
        Guid migration=Codec.Id(b,"migration_id");string slot=Codec.String(b,"profile_slot"),key=p.AccountId+"|"+slot;
        byte[] bytes;
        try{bytes=Convert.FromBase64String(Codec.String(b,"local_payload_base64"));}catch(FormatException){throw new ApiFault("migration_invalid",400);}
        string hash=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if(hash!=Codec.String(b,"sha256"))throw new ApiFault("migration_hash_mismatch",400);
        if(bytes.Length>786432)throw new ApiFault("migration_invalid",400);
        wire.Validate("MvpSnapshot",StrictJson.Parse(bytes));
        if(w.Migrations.TryGetValue(key,out var old))
        {if(old.ProfileId!=p.Id||old.Id!=migration||old.PayloadHash!=hash)throw new ApiFault("migration_conflict");return new ApiReply(200,ProfileState(w,p));}
        if(w.Migrations.Values.Any(m=>m.ProfileId==p.Id||m.Id==migration))throw new ApiFault("migration_conflict");
        if(w.Receipts.Values.Any(r=>r.ProfileId==p.Id)||p.Heroes.Count!=1||p.Heroes[0].Xp!=0||p.Heroes[0].Trust!=0)throw new ApiFault("migration_requires_fresh_profile");
        var profiles=new SyntheticProfileProvider();var synthetic=profiles.Get(slot=="A"?SyntheticProfileSlot.A:SyntheticProfileSlot.B);
        var rules=new HeadquartersRules(balance,0,100,70,TimeSpan.FromMinutes(10),1,TimeSpan.FromHours(1),60,80,70,20,20,10,100,2,6,[20,60,120]);
        var codec=new HeadquartersLocalCodec(profiles,rules);
        if(!codec.TryDecode(synthetic.ProfileId,bytes,out HeadquartersSnapshot? snapshot,out _))throw new ApiFault("migration_invalid",400);
        // Accepted MVP is a zero-XP/zero-currency synthetic care demo, never a transferable economy authority.
        if(snapshot!.TotalXp!=0||snapshot.WalletSparks!=0||snapshot.CosmeticIds.Count!=0)throw new ApiFault("migration_unverified_economy",403);
        p.Heroes[0].Archetype="impulse";p.Heroes[0].Trust=snapshot.HeroTrust;
        p.Hunger=snapshot.Needs.Satiety;p.Energy=snapshot.Needs.Energy;p.Mood=snapshot.Needs.Mood;p.LastSeen=Now;p.DecayAnchor=Now;
        foreach(var counter in snapshot.DailyCounters)
        {
            string day=$"{counter.Day.Year:0000}-{counter.Day.Month:00}-{counter.Day.Day:00}";
            p.Daily["trust:"+day]=counter.TotalSyntheticTrustAwarded;p.Daily["care:"+day]=counter.CareTrustAwarded;
            foreach(var kind in counter.PaidCareKinds)
            {
                string action=kind switch{CareKind.Feed=>"feed",CareKind.PlayWithHero=>"play",CareKind.Clean=>"wash",_=>"rest"};
                p.CareMarks.Add("care."+action+":"+day);
            }
        }
        p.AppliedMigrations.Add(migration);p.Revision++;w.Migrations[key]=new MigrationData{Id=migration,ProfileId=p.Id,PayloadHash=hash,Slot=slot,ServerHeroId=p.Heroes[0].Id,
            SourceProfileId=snapshot.ProfileId.Value,SourceAssignmentId=snapshot.AssignmentId.Value,SourceHeroId=snapshot.HeroId.Value};
        return new ApiReply(200,ProfileState(w,p));
    }
    private ApiReply FeatureHttp(World w,SessionData session,PlayerData p,string method,string path,JsonObject body,Dictionary<string,string> query)
    {
        if(path=="/v1/matches"||path.StartsWith("/v1/matches/",StringComparison.Ordinal))return MatchHttp(w,session,p,method,path,body);
        if(method=="GET"&&path=="/v1/profile/care-state")
        {Needs(p);return new ApiReply(200,Codec.Obj(new{revision=p.Revision,hunger=p.Hunger,energy=p.Energy,mood=p.Mood,bond_state=p.BondState,redraw_available=!p.RedrawUsed}));}
        if(method=="POST"&&path is "/v1/profile/redraw" or "/v1/profile/recruit")
        {
            wire.Validate("HeroChoice",body);
            return Command(w,p.Id,path,body,next=>
            {
                var player=next.Profiles[p.Id];Revision(player.Revision,body);string archetype=Codec.String(body,"archetype");
                if(path.EndsWith("redraw",StringComparison.Ordinal))
                {
                    if(player.RedrawUsed||player.Heroes.Count!=1||player.Heroes[0].Archetype==archetype)throw new ApiFault("redraw_unavailable");
                    player.Heroes[0].Archetype=archetype;player.RedrawUsed=true;player.BondState="bonded";
                }
                else
                {
                    int? threshold=player.Heroes.Count==1?policy.SecondHeroLevel:policy.ThirdHeroLevel;
                    if(threshold is null)throw new ApiFault("hero_unlock_policy_required");
                    if(player.Heroes.Count>=3||player.MeaningfulDays.Count<7||player.Heroes.Max(h=>h.Level)<threshold||player.Heroes.Any(h=>h.Archetype==archetype))throw new ApiFault("hero_locked");
                    player.Heroes.Add(new HeroData{Id=Guid.CreateVersion7(),Archetype=archetype});
                }
                player.Revision++;return new ApiReply(200,ProfileState(next,player));
            });
        }
        if(method=="POST"&&path=="/v1/nearby/complete")
        {
            wire.Validate("NearbyCompletion",body);
            return Command(w,p.Id,path,body,next=>
            {var player=next.Profiles[p.Id];Revision(player.Revision,body);return new ApiReply(200,Codec.Obj(new{revision=player.Revision,status="manual_guest_no_progress",xp_delta=0,sparks_delta=0,steps_delta=0,season_delta=0}));});
        }
        return SocialHttp(w,p,method,path,body,query);
    }
}
