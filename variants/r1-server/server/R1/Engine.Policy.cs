using System.Globalization;

namespace Dvoroviki.R1;

public sealed partial class R1Engine
{
    private SourceBinding? BindSource(World w,PlayerData p)
    {
        if(!policy.OwnerApproved)return null;
        return new SourceBinding{RewardVersion=ApprovedRules.Rewards,ScoreVersion=ApprovedRules.Scores,Started=Now,Day=Codec.Day(Now),Season=ActiveSeason(w,Now),
            Memberships=w.Memberships.Values.Where(m=>m.ProfileId==p.Id&&m.State=="active"&&Scopes.Contains(m.Scope)).Select(m=>new MembershipPin{CommunityId=m.CommunityId,Scope=m.Scope}).ToList()};
    }
    private static string ActiveSeason(World w,DateTimeOffset at)
    {
        var epoch=w.RuleActivationEpoch==default?w.SeasonEpoch:w.RuleActivationEpoch;
        return "r1-"+Math.Max(0,(long)Math.Floor((at-epoch).TotalDays/28)).ToString("D4",CultureInfo.InvariantCulture);
    }
    private static string CompositionKey(MatchData m)=>string.Join(':',m.Seats.Select(s=>s.ProfileId.ToString("D")).Order(StringComparer.Ordinal));
    private static int Count(World w,string key)=>w.GameCounters.GetValueOrDefault(key);
    private static void CountOne(World w,string key)=>w.GameCounters[key]=checked(Count(w,key)+1);
    private void ApprovedSettle(World w,MatchData m,string reason,int? winner,string finalState)
    {
        string day=m.Seats.Select(s=>s.Binding?.Day).FirstOrDefault(d=>d is not null)??Codec.Day(m.Created);
        string composition=(m.Mode=="varezhka"?"coop-composition:":"pvp-pair:")+day+":"+CompositionKey(m);
        bool competitive=finalState=="settled"&&!m.Practice;
        int previous=Count(w,composition);if(competitive)CountOne(w,composition);
        foreach(var seat in m.Seats)
        {
            if(!w.Profiles.TryGetValue(seat.ProfileId,out var p))continue;
            bool qualified=m.Mode=="varezhka"?m.CompletedCrossings>=2&&seat.Connected&&seat.CorrectExecutorActions>0&&seat.ObserverMessages>0:winner==m.Seats.IndexOf(seat);
            bool pairAllowed=competitive&&previous<2,scoreAdmitted=false;long xp=0,points=0;List<string> reasons=[reason];
            if(pairAllowed&&qualified&&Daily(p,"approved-xp:"+day)<5&&(m.Mode=="chalk"||Daily(p,"approved-xp:"+m.Mode+":"+day)<2))
            {xp=30;Increment(p,"approved-xp:"+day);Increment(p,"approved-xp:"+m.Mode+":"+day);}
            else if(qualified&&competitive)reasons.Add(previous>=2?"pair_or_composition_limit":"positive_xp_quota");
            if(m.Mode=="varezhka")
            {if(pairAllowed&&qualified&&Daily(p,"approved-score:varezhka:"+day)<2){points=10;scoreAdmitted=true;Increment(p,"approved-score:varezhka:"+day);}}
            else if(pairAllowed&&Daily(p,"approved-score:pvp:"+day)<5&&(m.Mode!="automatics"||Daily(p,"approved-score:automatics:"+day)<2))
            {
                scoreAdmitted=true;points=winner is null?5:qualified?10:0;Increment(p,"approved-score:pvp:"+day);Increment(p,"approved-score:"+m.Mode+":"+day);
            }
            if(!qualified)reasons.Add("ineligible_for_xp");
            var r=Grant(w,p,Guid.CreateVersion7(),"match:"+m.Id,m.Mode,xp,0,0,0,reasons,seat.BoundHeroes,seat.BoundActiveHero,day,AuthCrypto.HashSecret(m.Id.ToString()),rulesVersion:m.RulesVersion);
            r.RewardPolicyVersion=m.RewardPolicyVersion;r.ScorePolicyVersion=m.ScorePolicyVersion;m.Receipts[p.Id]=r.Id;
            if(scoreAdmitted)AddScore(w,p,seat.Binding,m.Mode,points,r.SourceKey,true);
        }
    }
    private void AddScore(World w,PlayerData p,SourceBinding? binding,string category,long points,string source,bool includeZero=false)
    {
        if(binding?.ScoreVersion!=ApprovedRules.Scores||points<0||points==0&&!includeZero)return;
        foreach(var member in binding.Memberships)
        {
            if(w.Scores.Any(s=>s.ProfileId==p.Id&&s.CommunityId==member.CommunityId&&s.Category==category&&s.SourceKey==source&&s.PolicyVersion==binding.ScoreVersion))continue;
            w.Scores.Add(new ScoreData{ProfileId=p.Id,CommunityId=member.CommunityId,Scope=member.Scope,Category=category,Season=binding.Season,Day=binding.Day,Score=points,SourceKey=source,Accepted=Now,PolicyVersion=binding.ScoreVersion});
        }
    }
    private void AdventureScore(World w,PlayerData p,SourceBinding? binding,ReceiptData receipt)
    {
        if(binding is null||receipt.Status!="accepted")return;
        long points=0;string day=binding.Day;
        if(receipt.Kind=="activity"&&receipt.Expedition>0)
        {
            string key="adventure-walk:"+day;long before=Daily(p,key),after=Math.Min(30,before+receipt.Expedition/100);
            // Total weighted day, not per-segment truncation; receipt.Expedition is already conserved by domain.
            long weighted=p.StepsByDay.GetValueOrDefault(day);after=Math.Min(30,Dvoroviki.Progression.StepRewards.Total(weighted,balance).ExpeditionProgress/100);
            points=Math.Max(0,after-before);p.Daily[key]=(int)after;
        }
        else if(receipt.Kind is "story" or "puzzle"&&receipt.Xp>0)
        {string key="adventure-"+receipt.Kind+":"+day;if(Daily(p,key)==0){points=10;Increment(p,key);}}
        AddScore(w,p,binding,"adventure",points,receipt.SourceKey);
        receipt.ScorePolicyVersion=binding.ScoreVersion;
    }
}
