using System.Globalization;
using System.Text.Json.Nodes;

namespace Dvoroviki.R1;

public sealed partial class R1Engine
{
    private ApiReply ApprovedLeaderboard(World w,PlayerData p,Dictionary<string,string> query)
    {
        if(!query.TryGetValue("scope",out string? scope)||!Scopes.Contains(scope)||!query.TryGetValue("community_id",out string? raw)||!Guid.TryParseExact(raw,"D",out Guid id)||!w.Communities.TryGetValue(id,out var community)||community.Scope!=scope)throw new ApiFault("not_found",404);
        _=Member(w,p.Id,id);
        if(!query.TryGetValue("category",out string? category)||!ApprovedRules.Categories.Contains(category))throw new ApiFault("category_required",400);
        string season=query.GetValueOrDefault("season_id")??ActiveSeason(w,Now);
        if(!season.StartsWith("r1-",StringComparison.Ordinal)||season.Length!=7||!int.TryParse(season[3..],NumberStyles.None,CultureInfo.InvariantCulture,out int index)||index<0)throw new ApiFault("season_invalid",400);
        DateTimeOffset epoch=w.RuleActivationEpoch==default?w.SeasonEpoch:w.RuleActivationEpoch,start=epoch.AddDays(28L*index),end=start.AddDays(28);
        if(start>Now)throw new ApiFault("season_invalid",400);
        DateTimeOffset cutoff=new(Now.UtcDateTime.Date,TimeSpan.Zero);long publication=1;
        if(Now>=end){cutoff=end;if(Now>=end.AddHours(72)){cutoff=end.AddHours(72);publication=2;}}
        string key=$"approved|{id}|{category}|{season}|{Codec.Utc(cutoff)}|{publication}";
        if(!w.Boards.TryGetValue(key,out var board))
        {
            board=new BoardData{Scope=scope,CommunityId=id,Category=category,Season=season,Day=Codec.Day(cutoff.AddDays(-1)),Cutoff=cutoff,PublishedRevision=publication};
            board.Raw=w.Scores.Where(s=>s.PolicyVersion==ApprovedRules.Scores&&s.Category==category&&s.CommunityId==id&&s.Season==season&&s.Accepted<cutoff&&string.CompareOrdinal(s.Day,Codec.Day(cutoff))<0).GroupBy(s=>s.ProfileId).ToDictionary(g=>g.Key,g=>g.Sum(s=>s.Score));
            w.Boards.Add(key,board);
        }
        var active=w.Memberships.Values.Where(m=>m.CommunityId==id&&m.State=="active").Select(m=>m.ProfileId).ToHashSet();
        var cohort=board.Raw.Where(r=>active.Contains(r.Key)&&!w.DeletedProfiles.Contains(r.Key)&&!Blocked(w,p.Id,r.Key)).ToArray();int minimum=scope is "home" or "yard" or "school"?3:20;
        string state=cohort.Length<minimum?"small_sample":"published";JsonArray rows=[];long? group=null;
        string context=CommunityContext(w,community,season)+":"+category;
        if(state=="published")
        {
            var entries=cohort.Select(r=>(Name:Alias(w,r.Key,context),Points:r.Value/10*10)).OrderByDescending(r=>r.Points).ThenBy(r=>r.Name,StringComparer.Ordinal).Take(100).ToArray();
            int rank=0;long last=-1;for(int n=0;n<entries.Length;n++){if(entries[n].Points!=last)rank=n+1;last=entries[n].Points;rows.Add(Codec.Obj(new{alias=entries[n].Name,avatar_id="avatar_circle",score_rounded=entries[n].Points,rank}));}
            group=cohort.Sum(r=>r.Value)/cohort.Length/10*10;
        }
        long self=w.Scores.Where(s=>s.PolicyVersion==ApprovedRules.Scores&&s.Category==category&&s.CommunityId==id&&s.Season==season&&s.ProfileId==p.Id).Sum(s=>s.Score);
        var response=Codec.Obj(new{scope,category,season_id=season,state,published_day=board.Day,rows,score_policy_version=ApprovedRules.Scores,cutoff_utc=Codec.Utc(cutoff),publication_revision=publication,self_score_exact=self,context_id=$"board:{id}:{category}:{season}"});
        response["group_score_rounded"]=group;return new ApiReply(200,response);
    }
}
