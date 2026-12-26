package com.dvoroviki.offlinewalk;

import android.Manifest;
import android.app.Activity;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.os.Process;
import android.os.SystemClock;
import java.io.IOException;
import java.util.UUID;
import org.json.JSONObject;

/** Own-process calls only, no exported provider/receiver or external command transport. */
public final class LocalWalkBridge {
    static final Object GATE=new Object();
    static String pending="", pendingProfile="";
    static LocalWalkStore store(Context context,String profile)throws IOException {
        return new LocalWalkStore(context.getFilesDir().toPath(),profile);
    }
    static void own(Context c){if(c==null||c.getApplicationInfo().uid!=Process.myUid())throw new SecurityException("own_uid");}
    public static String start(Activity activity,String profile) {
        synchronized(GATE){try{
            own(activity);
            if(!activity.hasWindowFocus()||activity.isFinishing()||activity.isDestroyed())throw new SecurityException("visible_tap_required");
            if(activity.checkSelfPermission(Manifest.permission.ACTIVITY_RECOGNITION)!=PackageManager.PERMISSION_GRANTED)throw new SecurityException("activity_permission_required");
            if(android.os.Build.VERSION.SDK_INT>=33 && activity.checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS)!=PackageManager.PERMISSION_GRANTED)throw new SecurityException("visible_notification_required");
            if(!LocalWalkService.notificationsVisible(activity))throw new SecurityException("notification_hidden");
            if(!pending.isEmpty()||LocalWalkService.instance!=null)throw new IllegalStateException("collector_busy");
            // Old active state is a gap, never re-adopted by a new service/process.
            LocalWalkStore old=store(activity,profile);old.rejectActive("process_or_service_lost",SystemClock.elapsedRealtimeNanos());
            String id=UUID.randomUUID().toString();pending=id;pendingProfile=profile;
            // Exact selected profile only; another profile journal is never read here.
            try{activity.startForegroundService(new Intent(activity,LocalWalkService.class).setAction("START_LOCAL").putExtra("profile",profile).putExtra("session",id));}
            catch(RuntimeException e){pending="";pendingProfile="";throw e;}
            return new JSONObject().put("ok",true).put("id",id).put("phase","starting").put("steps",0).put("finding",false).toString();
        }catch(Exception e){return error(e);}}
    }
    public static String finish(Activity activity,String profile,String id){
        synchronized(GATE){try{own(activity);LocalWalkService service=LocalWalkService.instance;
            if(service!=null&&service.owns(profile,id))service.requestClose(id);
            else {LocalWalkStore s=store(activity,profile);LocalWalkStore.Session value=s.get(id);if(value.active())s.rejectActive("process_or_service_lost",SystemClock.elapsedRealtimeNanos());}
            return readSession(activity,profile,id);
        }catch(Exception e){return error(e);}}
    }
    public static String snapshot(Activity activity,String profile){return read(activity,profile,null);}
    public static String readSession(Activity activity,String profile,String id){return read(activity,profile,id);}
    private static String read(Activity activity,String profile,String id){
        synchronized(GATE){try{
            own(activity);
            if(profile.equals(pendingProfile)&&(id==null||id.equals(pending)))return new JSONObject().put("ok",true).put("id",pending).put("phase","starting").put("steps",0).put("finding",false).toString();
            LocalWalkStore s=store(activity,profile);LocalWalkStore.Session x=id==null?s.latest():s.get(id);
            if(x==null)return new JSONObject().put("ok",true).put("id","").put("phase","idle").put("steps",0).put("finding",false).toString();
            boolean live=LocalWalkService.instance!=null&&LocalWalkService.instance.owns(profile,x.id);
            String phase=x.active()&&!live?"unproven":x.phase;
            return new JSONObject().put("ok",true).put("id",x.id).put("phase",phase).put("steps",x.steps()).put("finding",x.finding()).put("reason",x.reason).toString();
        }catch(Exception e){return error(e);}}
    }
    static String error(Exception e){return "{\"ok\":false,\"error\":\""+e.getClass().getSimpleName()+"\"}";}
    private LocalWalkBridge(){}
}
