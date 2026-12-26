package com.dvoroviki.r1.c02;

import android.content.Context;
import android.os.SystemClock;
import android.util.AtomicFile;
import com.dvoroviki.r1.SecureBridge;
import java.io.File;
import java.io.FileOutputStream;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.util.Arrays;
import java.util.HashSet;
import java.util.Iterator;
import java.util.Set;
import java.util.UUID;
import org.json.JSONArray;
import org.json.JSONObject;

/** New app-internal authenticated atomic files only. C01 files are never opened.
 * Segment snapshots contain actual anchors + latest real tail, not an invented
 * per-step stream. Sealed hourly segments are immutable after their boundary. */
final class NativeJournal {
    static final int SCHEMA=2;
    private final File root;
    private final String alias;
    private String powerSegment="";
    private JSONArray powerHistory=new JSONArray();
    private static NativeJournal shared;
    static synchronized NativeJournal get(Context context)throws Exception{if(shared==null)shared=new NativeJournal(context.getApplicationContext());return shared;}
    NativeJournal(Context context)throws Exception{
        // Context is the trusted app-internal root; Android may alias /data/user/0.
        root=new File(context.getFilesDir().getCanonicalFile(),"dvoroviki-walk-c02").getCanonicalFile();
        alias="dvoroviki.r1.aes."+hash("C02NativeJournal:"+root.getPath());
    }
    static String hash(String value)throws Exception{
        byte[] digest=MessageDigest.getInstance("SHA-256").digest(value.getBytes(StandardCharsets.UTF_8));
        StringBuilder result=new StringBuilder();for(byte b:digest)result.append(String.format(java.util.Locale.ROOT,"%02x",b&255));return result.toString();
    }
    static void id(String value){if(value==null||!value.matches("[0-9a-f]{32}"))throw new IllegalArgumentException("Capture/segment id");}
    static void validateBinding(JSONObject value)throws Exception{
        Set<String> allowed=new HashSet<>(Arrays.asList("schema","capture_id","slot","profile_scope","lease_id","device_key","expires_utc_ms","remaining_ms","rules_version"));
        Iterator<String> keys=value.keys();while(keys.hasNext())if(!allowed.contains(keys.next()))throw new IllegalArgumentException("Unexpected native binding field");
        if(value.getInt("schema")!=SCHEMA)throw new IllegalArgumentException("Native binding schema");
        id(value.getString("capture_id"));String slot=value.getString("slot");
        if(!slot.equals("A")&&!slot.equals("B"))throw new IllegalArgumentException("Carrier slot");
        if(!value.getString("profile_scope").matches("[0-9a-f]{64}")||!value.getString("device_key").matches("[0-9a-f]{64}"))throw new IllegalArgumentException("Profile/device binding");
        UUID.fromString(value.getString("lease_id"));long remaining=value.getLong("remaining_ms");
        if(remaining<1||remaining>86_400_000L||value.getLong("expires_utc_ms")<=0||value.getString("rules_version").length()>128)throw new IllegalArgumentException("Lease/time bound");
    }
    private File file(String name)throws Exception{
        if(!name.matches("(?:active|[0-9a-f]{32}\\.(?:header|segment))\\.c02"))throw new IllegalArgumentException("Native file name");
        File target=new File(root,name).getAbsoluteFile();if(!target.getCanonicalFile().equals(target)||!target.getParentFile().equals(root))throw new IllegalStateException("Native file escape");return target;
    }
    private JSONObject read(String name)throws Exception{
        File target=file(name);AtomicFile atomic=new AtomicFile(target);
        if(!target.exists()&&!new File(target.getPath()+".bak").exists())return null;
        byte[] encrypted=atomic.readFully();if(encrypted.length<33||encrypted.length>3*1024*1024)throw new IllegalStateException("Native record size");
        byte[] plain=SecureBridge.unprotect(alias,"C02Native:"+target.getPath(),encrypted);
        try{JSONObject value=new JSONObject(new String(plain,StandardCharsets.UTF_8));if(value.getInt("schema")!=SCHEMA)throw new IllegalStateException("Unknown native record retained");return value;}
        finally{Arrays.fill(plain,(byte)0);}
    }
    private void write(String name,JSONObject value)throws Exception{
        File target=file(name);if(!root.exists()&&!root.mkdirs())throw new IllegalStateException("Native journal directory");
        value.put("schema",SCHEMA);byte[] plain=value.toString().getBytes(StandardCharsets.UTF_8);byte[] encrypted;
        try{if(plain.length>2*1024*1024)throw new IllegalStateException("Native journal capacity");encrypted=SecureBridge.protect(alias,"C02Native:"+target.getPath(),plain);}
        finally{Arrays.fill(plain,(byte)0);}
        AtomicFile atomic=new AtomicFile(target);FileOutputStream stream=null;
        try{stream=atomic.startWrite();stream.write(encrypted);stream.getFD().sync();atomic.finishWrite(stream);}
        catch(Exception failure){if(stream!=null)atomic.failWrite(stream);throw failure;}
    }
    synchronized JSONObject begin(JSONObject binding,String boot,String process,CounterLedger ledger,JSONObject power)throws Exception{
        validateBinding(binding);String capture=binding.getString("capture_id");JSONObject active=read("active.c02");
        if(active!=null&&!active.optString("capture_id").equals(capture)&&active.optBoolean("collecting"))throw new IllegalStateException("Another carrier/lease active");
        JSONObject header=read(capture+".header.c02");
        if(header==null){header=new JSONObject().put("binding",new JSONObject(binding.toString())).put("segments",new JSONArray()).put("gaps",new JSONArray()).put("state","starting");}
        else{
            JSONObject prior=header.getJSONObject("binding");
            for(String key:new String[]{"capture_id","slot","profile_scope","lease_id","device_key","expires_utc_ms","rules_version"})
                if(!prior.get(key).toString().equals(binding.get(key).toString()))throw new IllegalStateException("Native immutable binding mismatch");
            String state=header.getString("state");
            if(state.equals("stopped")||state.equals("stopped_without_baseline")||state.equals("expired"))throw new IllegalStateException("Finished native capture cannot restart");
            if(!header.optString("process").equals(process))noteGap(header,header.optString("boot").equals(boot)?"ProcessRestartUnproven":"BootChanged");
        }
        JSONArray segments=header.getJSONArray("segments");if(segments.length()>=256)throw new IllegalStateException("Native segment capacity");
        String segment=UUID.randomUUID().toString().replace("-","");segments.put(segment);
        header.remove("stop_requested");header.remove("stop_reason");header.remove("stop_requested_elapsed_nanos");header.remove("stop_requested_utc_ms");
        header.put("active_segment",segment).put("process",process).put("boot",boot).put("state","starting");
        // A committed header must never refer to a segment that doesnot yet
        // exist. This initial durable zero-point record is MissingBaseline,
        // not a synthetic sensor reading. Callbacks still queue behind begin.
        save(capture,header,ledger,power);
        write(capture+".header.c02",header);write("active.c02",new JSONObject().put("capture_id",capture).put("collecting",true));return header;
    }
    static void noteGap(JSONObject header,String reason)throws Exception{
        header.getJSONArray("gaps").put(new JSONObject().put("reason",reason).put("discovered_elapsed_nanos",SystemClock.elapsedRealtimeNanos()).put("discovered_utc_ms",System.currentTimeMillis()));
    }
    synchronized void save(String capture,JSONObject header,CounterLedger ledger,JSONObject power)throws Exception{
        id(capture);JSONArray points=new JSONArray();for(CounterLedger.Point point:ledger.points())points.put(point(point,ledger.fiveMinutePoint(point)));
        String activeSegment=header.getString("active_segment");
        if(!powerSegment.equals(activeSegment)){powerSegment=activeSegment;powerHistory=new JSONArray();}
        boolean retain=powerHistory.length()==0;
        if(!retain){JSONObject previous=powerHistory.getJSONObject(powerHistory.length()-1);
            retain=power.getLong("observed_elapsed_nanos")-previous.getLong("observed_elapsed_nanos")>=CounterLedger.MINUTE_NS;
            for(String key:new String[]{"interactive","display_state","keyguard_locked","power_save","device_idle","wake_lock_held","low_power_standby_enabled"})
                if(!String.valueOf(previous.opt(key)).equals(String.valueOf(power.opt(key))))retain=true;
        }
        if(retain){if(powerHistory.length()>=512)throw new IllegalStateException("Power observation capacity");powerHistory.put(new JSONObject(power.toString()));}
        JSONObject segment=new JSONObject().put("segment_id",header.getString("active_segment")).put("boot_id",ledger.bootId()).put("source","android.step_counter")
            .put("synthetic_carrier",header.getJSONObject("binding").getString("slot")).put("state",ledger.state()).put("gap_reason",ledger.interruption())
            .put("registration_elapsed_nanos",ledger.registrationNanos()).put("measured_steps",ledger.measured()).put("checkpoints",points).put("power",power).put("power_observations",powerHistory).put("ignored_prebaseline_events",ledger.ignoredPrebaseline());
        if(ledger.latestRaw()!=null)segment.put("latest_raw",point(ledger.latestRaw(),false));
        write(header.getString("active_segment")+".segment.c02",segment);
        String state=header.optBoolean("stop_requested")&&ledger.active()?"closing":ledger.state();
        if(!header.getString("state").equals(state)){header.put("state",state);write(capture+".header.c02",header);}
    }
    synchronized void closing(String capture,JSONObject header,String reason,long cutoff)throws Exception{
        header.put("stop_requested",true).put("stop_reason",reason).put("stop_requested_elapsed_nanos",cutoff).put("stop_requested_utc_ms",System.currentTimeMillis()).put("state","closing");
        write(capture+".header.c02",header);
    }
    synchronized void rotate(String capture,JSONObject header,CounterLedger next,JSONObject power)throws Exception{
        JSONArray segments=header.getJSONArray("segments");if(segments.length()>=256)throw new IllegalStateException("Native segment capacity");
        String id=UUID.randomUUID().toString().replace("-","");segments.put(id);header.put("active_segment",id);
        // Persist the exact shared real boundary before publishing the header.
        save(capture,header,next,power);write(capture+".header.c02",header);
    }
    synchronized void finish(String capture,JSONObject header,CounterLedger ledger,JSONObject power)throws Exception{
        save(capture,header,ledger,power);header.put("state",ledger.state());if(!ledger.interruption().isEmpty())noteGap(header,ledger.interruption());
        write(capture+".header.c02",header);JSONObject active=read("active.c02");
        if(active!=null&&active.optString("capture_id").equals(capture))write("active.c02",new JSONObject().put("capture_id",capture).put("collecting",false));
    }
    synchronized JSONObject snapshot(String capture,boolean alive,boolean full)throws Exception{
        id(capture);JSONObject header=read(capture+".header.c02");if(header==null)return new JSONObject().put("schema",SCHEMA).put("state","missing").put("service_alive",false);
        JSONObject binding=header.getJSONObject("binding");String state=header.getString("state");JSONObject pointer=read("active.c02");
        boolean unclosed=state.equals("starting")||state.equals("measuring")||state.equals("closing")||pointer!=null&&pointer.optString("capture_id").equals(capture)&&pointer.optBoolean("collecting");
        JSONObject result=new JSONObject().put("schema",SCHEMA).put("capture_id",capture).put("slot",binding.getString("slot")).put("profile_scope",binding.getString("profile_scope"))
            .put("lease_id",binding.getString("lease_id")).put("device_key",binding.getString("device_key")).put("expires_utc_ms",binding.getLong("expires_utc_ms")).put("rules_version",binding.getString("rules_version")).put("service_alive",alive).put("recorded_state",state)
            .put("state",!alive&&unclosed?"interrupted":state).put("gaps",header.getJSONArray("gaps")).put("probe_elapsed_nanos",SystemClock.elapsedRealtimeNanos()).put("probe_utc_ms",System.currentTimeMillis());
        if(!alive&&unclosed)result.put("interruption","ProcessRestartUnproven");
        if(header.optBoolean("stop_requested"))result.put("stop_reason",header.getString("stop_reason")).put("stop_requested_elapsed_nanos",header.getLong("stop_requested_elapsed_nanos")).put("stop_requested_utc_ms",header.getLong("stop_requested_utc_ms"));
        JSONArray selected=new JSONArray();long measured=0;boolean baseline=false;
        for(int i=0;i<header.getJSONArray("segments").length();i++){
            String segmentId=header.getJSONArray("segments").getString(i);id(segmentId);JSONObject segment=read(segmentId+".segment.c02");
            if(segment==null){if(segmentId.equals(header.getString("active_segment"))&&state.equals("starting"))continue;throw new IllegalStateException("Native segment missing, original records retained");}
            measured=Math.addExact(measured,segment.getLong("measured_steps"));baseline|=segment.getJSONArray("checkpoints").length()>0;
            if(full)selected.put(segment);
        }
        result.put("measured_steps",measured).put("has_baseline",baseline);if(full)result.put("segments",selected);return result;
    }
    synchronized String captureForOtherCarrier(String selected)throws Exception{
        if(!selected.equals("A")&&!selected.equals("B"))throw new IllegalArgumentException("Carrier slot");
        JSONObject pointer=read("active.c02");if(pointer==null||!pointer.optBoolean("collecting"))return "";
        String capture=pointer.getString("capture_id");id(capture);JSONObject header=read(capture+".header.c02");
        if(header==null)throw new IllegalStateException("Active native header missing");
        return header.getJSONObject("binding").getString("slot").equals(selected)?"":capture;
    }
    synchronized void reconcileAbsent(String capture)throws Exception{
        id(capture);JSONObject header=read(capture+".header.c02");if(header==null)return;
        JSONObject pointer=read("active.c02");
        if(pointer!=null&&pointer.optString("capture_id").equals(capture)&&pointer.optBoolean("collecting")){
            noteGap(header,"ProcessRestartUnproven");header.put("state","interrupted");write(capture+".header.c02",header);
            write("active.c02",new JSONObject().put("capture_id",capture).put("collecting",false));
        }
    }
    private static JSONObject point(CounterLedger.Point point,boolean five)throws Exception{
        return new JSONObject().put("counter",point.counter).put("event_elapsed_nanos",point.eventNs).put("observed_elapsed_nanos",point.observedNs)
            .put("observed_utc_ms",point.utcMs).put("observation_kind",point.kind).put("five_minute_mark",five);
    }
}
