using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Dvoroviki.Progression;

namespace Dvoroviki.R1;

public sealed partial class R1Engine
{
    private static readonly HashSet<string> GapReasons=["None","MissingBaseline","PermissionLost","SensorUnavailable","BootUnavailable","NativeFailure","BootChanged","CounterRegressed","EventTimeRegressed","UnknownInterval","UtcClockChanged","UtcBoundaryAmbiguous","ProcessRestartUnproven","StorageCapacity"];
    private ApiReply ActivityStart(World w,PlayerData p,SessionData session,JsonObject b)
    {
        if(Codec.String(b,"capability")!="android.step_counter.ready")throw new ApiFault("capability_unavailable");
        string device=Codec.String(b,"device_key"),region=Codec.String(b,"region_id");
        // A client cannot claim a second profile's device identifier: it is the proved account key fingerprint.
        if(device!=w.Accounts[session.AccountId].CredentialFingerprint)throw new ApiFault("device_mismatch",403);
        if(!Regex.IsMatch(region,"^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$",RegexOptions.CultureInvariant))throw new ApiFault("region_invalid",400);
        if(w.Leases.Values.Any(l=>l.ProfileId==p.Id&&l.ReceiptId is null&&l.Expires>Now))throw new ApiFault("activity_already_running");
        if(policy.ExpeditionsEnabled)
        {
            var selected=ExpeditionCatalog.Region(region)??throw new ApiFault("region_invalid",400);
            if(!RegionUnlocked(Expedition(w,p),selected))throw new ApiFault("region_locked");region=selected.Key;
        }
        var lease=new LeaseData{Id=Guid.CreateVersion7(),ProfileId=p.Id,DeviceKey=device,RegionId=region,Issued=Now,Expires=Now.AddHours(24),HeroIds=Squad(p),ActiveHeroId=p.ActiveHeroId,Binding=BindSource(w,p),StartRevision=p.Revision+1,ExpeditionLoadout=policy.ExpeditionsEnabled?CaptureExpeditionLoadout(w,p):null};
        w.Leases.Add(lease.Id,lease);p.Revision++;
        return new ApiReply(200,Codec.Obj(new{lease_id=lease.Id,issued_utc=Codec.Utc(lease.Issued),expires_utc=Codec.Utc(lease.Expires),delivery_until_utc=Codec.Utc(lease.Issued.AddHours(72)),rules_version=balance.Version,revision=p.Revision}));
    }
    private static bool Overlaps(IntervalData a,IntervalData b)=>a.StartUtcMs<b.EndUtcMs&&b.StartUtcMs<a.EndUtcMs;
    private static bool NativeOverlaps(IntervalData a,IntervalData b)=>a.BootId==b.BootId&&a.StartNanos<b.EndNanos&&b.StartNanos<a.EndNanos;
    private ApiReply ActivityFinish(World w,PlayerData p,JsonObject b)
    {
        if(!w.Leases.TryGetValue(Codec.Id(b,"lease_id"),out var lease)||lease.ProfileId!=p.Id)throw new ApiFault("not_found",404);
        if(Now>lease.Issued.AddHours(72))throw new ApiFault("delivery_expired");
        Bound(p,lease.HeroIds,lease.ActiveHeroId);
        var segments=b["segments"]!.AsArray();if(segments.Count==0)throw new ApiFault("source_invalid",400);
        HashSet<Guid> ids=[];HashSet<string> reviews=[];List<IntervalData> intervals=[];string? boot=null,day=null;long measured=0;
        foreach(var node in segments)
        {
            var s=node!.AsObject();if(!ids.Add(Codec.Id(s,"segment_id")))throw new ApiFault("overlap");
            string currentBoot=Codec.String(s,"boot_id"),phase=Codec.String(s,"phase"),gap=Codec.String(s,"gap_reason");
            long start=Codec.Long(s,"start_utc_ms"),end=Codec.Long(s,"end_utc_ms"),count=Codec.Long(s,"measured_steps"),unattributed=Codec.Long(s,"unattributed_steps");
            var checkpoints=s["checkpoints"]!.AsArray();
            bool sentinel=currentBoot==""&&phase=="gap"&&gap=="MissingBaseline"&&start==-1&&end==-1&&count==0&&unattributed==0&&checkpoints.Count==0;
            if(sentinel){reviews.Add("missing_baseline");continue;}
            if(!currentBoot.StartsWith("android-boot-count:",StringComparison.Ordinal)||!int.TryParse(currentBoot[19..],NumberStyles.None,CultureInfo.InvariantCulture,out int bootCount)||bootCount<0||!GapReasons.Contains(gap)||start<0||end<0)throw new ApiFault("source_invalid",400);
            if(phase!="measured"||gap!="None"||unattributed>0)reviews.Add("gap_unproven");
            if(checkpoints.Count==0)
            {if(count!=0)throw new ApiFault("source_invalid",400);reviews.Add("missing_baseline");continue;}
            var first=checkpoints[0]!.AsObject();var previous=first;
            foreach(var point in checkpoints)
            {
                var c=point!.AsObject();long counter=Codec.Long(c,"counter"),eventNs=Codec.Long(c,"event_elapsed_nanos"),observed=Codec.Long(c,"observed_elapsed_nanos"),utc=Codec.Long(c,"observed_utc_ms");
                if(counter is <0 or >=16_777_216||eventNs<=0||observed<eventNs||utc is <=0 or >253_402_300_799_999L)throw new ApiFault("source_invalid",400);
                if(!ReferenceEquals(c,first))
                {
                    long delta=counter-Codec.Long(previous,"counter"),elapsed=observed-Codec.Long(previous,"observed_elapsed_nanos"),utcDelta=utc-Codec.Long(previous,"observed_utc_ms");
                    if(delta<0||elapsed<=0||utcDelta<=0||eventNs<Codec.Long(previous,"event_elapsed_nanos")||(delta>0&&eventNs<=Codec.Long(previous,"event_elapsed_nanos")))throw new ApiFault("source_invalid",400);
                    if(Math.Abs((decimal)utcDelta-elapsed/1_000_000m)>120_000m)reviews.Add("utc_clock_changed");
                    if((decimal)delta*60_000_000_000m>(decimal)elapsed*300m)reviews.Add("rate_review");
                }
                previous=c;
            }
            if(count!=Codec.Long(previous,"counter")-Codec.Long(first,"counter")||start!=Codec.Long(first,"observed_utc_ms")||end!=Codec.Long(previous,"observed_utc_ms"))throw new ApiFault("source_invalid",400);
            if(boot is not null&&boot!=currentBoot)reviews.Add("boot_changed");boot??=currentBoot;
            var startTime=DateTimeOffset.FromUnixTimeMilliseconds(start);var endTime=DateTimeOffset.FromUnixTimeMilliseconds(end);string thisDay=Codec.Day(startTime);
            if((day is not null&&day!=thisDay)||thisDay!=Codec.Day(endTime))reviews.Add("utc_boundary_ambiguous");day??=thisDay;
            if(startTime<lease.Issued||endTime>lease.Expires||endTime>Now)reviews.Add("time_unproven");
            measured=checked(measured+count);
            if(end>start)intervals.Add(new IntervalData{BootId=currentBoot,StartNanos=Codec.Long(first,"observed_elapsed_nanos"),EndNanos=Codec.Long(previous,"observed_elapsed_nanos"),StartUtcMs=start,EndUtcMs=end});
        }
        foreach(var interval in intervals)
        {
            if(intervals.Any(other=>!ReferenceEquals(other,interval)&&(Overlaps(interval,other)||NativeOverlaps(interval,other)))||w.Leases.Values.Where(l=>l.ProfileId==p.Id||l.DeviceKey==lease.DeviceKey).Any(l=>l.Intervals.Any(old=>Overlaps(interval,old)||(l.DeviceKey==lease.DeviceKey&&NativeOverlaps(interval,old)))))throw new ApiFault("overlap");
        }
        day??=Codec.Day(lease.Issued);long accepted=reviews.Count==0?measured:0;long before=p.StepsByDay.GetValueOrDefault(day);
        var reward=StepRewards.Delta(before,accepted,balance);long trust=accepted>0?Trust(p,"walk.first",day,lease.ActiveHeroId,2):0;
        if(reviews.Count==0){p.StepsByDay[day]=checked(before+accepted);reviews.Add(accepted>0?"measured_steps":"zero_steps");}
        var receipt=Grant(w,p,Codec.Id(b,"event_id"),"lease:"+lease.Id,"activity",reward.Xp,reward.Sparks,reward.ExpeditionProgress,trust,reviews.Order().ToList(),lease.HeroIds,lease.ActiveHeroId,day,EventHash(b),accepted==measured&&reviews.All(r=>r is "measured_steps" or "zero_steps")?"accepted":"pending_review");
        if(lease.Binding is not null)
        {
            var measurement=Codec.Clone(lease.Binding);measurement.Day=day;measurement.Season=ActiveSeason(w,DateTimeOffset.ParseExact(day,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal));
            AdventureScore(w,p,measurement,receipt);
        }
        lease.ReceiptId=receipt.Id;lease.Intervals=intervals;AdvanceExpedition(p,lease,receipt);return new ApiReply(200,ReceiptView(receipt));
    }
}
