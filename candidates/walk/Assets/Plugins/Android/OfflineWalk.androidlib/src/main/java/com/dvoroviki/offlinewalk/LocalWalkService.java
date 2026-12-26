package com.dvoroviki.offlinewalk;

import android.Manifest;
import android.app.*;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.content.pm.ServiceInfo;
import android.hardware.*;
import android.os.*;
import android.provider.Settings;
import java.util.UUID;

/** Private health foreground service; Activity pause/destruction does not own registration. */
public final class LocalWalkService extends Service implements SensorEventListener2 {
    static volatile LocalWalkService instance;
    private static final String CHANNEL="offline_local_walk_v1";
    private static final int NOTICE=4317;
    private final String epoch=android.os.Process.myPid()+":"+android.os.Process.getStartElapsedRealtime()+":"+UUID.randomUUID();
    private SensorManager manager;private Sensor sensor;private Handler handler;
    private LocalWalkStore store;private String profile="",id="",boot="";
    private boolean registered,stopping,closing;
    @Override public void onCreate(){super.onCreate();instance=this;handler=new Handler(getMainLooper());manager=(SensorManager)getSystemService(SENSOR_SERVICE);}
    private String boot(){int n=Settings.Global.getInt(getContentResolver(),Settings.Global.BOOT_COUNT,-1);if(n<0)throw new IllegalStateException("boot_unknown");return "boot:"+n;}
    @Override public int onStartCommand(Intent intent,int flags,int startId){
        synchronized(LocalWalkBridge.GATE){
            if(intent==null){fail("null_intent");return START_NOT_STICKY;}
            if("STOP_LOCAL".equals(intent.getAction())){
                String target=intent.getStringExtra("session");if(target!=null&&target.equals(id)&&!id.isEmpty()&&stopUri(id).equals(intent.getData()))requestClose(target);else if(id.isEmpty())stopSelf();return START_NOT_STICKY;
            }
            try{
                String next=intent.getStringExtra("session"),owner=intent.getStringExtra("profile");
                if(!"START_LOCAL".equals(intent.getAction())||next==null||owner==null||!next.equals(LocalWalkBridge.pending)||!owner.equals(LocalWalkBridge.pendingProfile)||!id.isEmpty())throw new IllegalStateException("start_not_owned");
                if(checkSelfPermission(Manifest.permission.ACTIVITY_RECOGNITION)!=PackageManager.PERMISSION_GRANTED)throw new SecurityException("permission_denied");
                sensor=manager==null?null:manager.getDefaultSensor(Sensor.TYPE_STEP_COUNTER,true);if(sensor==null&&manager!=null)sensor=manager.getDefaultSensor(Sensor.TYPE_STEP_COUNTER);if(sensor==null)throw new IllegalStateException("counter_unavailable");
                profile=owner;id=next;boot=boot();store=LocalWalkBridge.store(this,profile);
                store.begin(id,boot,epoch,SystemClock.elapsedRealtimeNanos());promote();
                long begin=SystemClock.elapsedRealtimeNanos();registered=manager.registerListener(this,sensor,SensorManager.SENSOR_DELAY_NORMAL,0,handler);
                if(!registered)throw new IllegalStateException("registration_denied");
                store.registered(id,epoch,begin,SystemClock.elapsedRealtimeNanos());
                LocalWalkBridge.pending="";LocalWalkBridge.pendingProfile="";
                handler.postDelayed(healthTick,5000L);
                handler.postDelayed(()->{synchronized(LocalWalkBridge.GATE){fail("bounded_session_limit");}},LocalWalkStore.MAX_NS/1000000L);
            }catch(Exception e){fail("start_failed");}
            return START_NOT_STICKY;
        }
    }
    boolean owns(String owner,String session){return !stopping&&profile.equals(owner)&&id.equals(session)&&store!=null;}
    void requestClose(String session){
        synchronized(LocalWalkBridge.GATE){if(stopping||closing||!id.equals(session)||store==null)return;
            try{store.requestClose(id,epoch,SystemClock.elapsedRealtimeNanos());closing=true;manager.flush(this);
                // Bounded delivery drain; accept only actual counter events at/before original cutoff.
                handler.postDelayed(()->{synchronized(LocalWalkBridge.GATE){try{store.close(id,epoch,boot(),SystemClock.elapsedRealtimeNanos(),healthy());stopOwned();}catch(Exception e){fail("close_failed");}}},12000L);
            }catch(Exception e){fail("close_failed");}
        }
    }
    @Override public void onSensorChanged(SensorEvent event){
        synchronized(LocalWalkBridge.GATE){if(stopping||store==null)return;
            try{
                if(event==null||event.sensor==null||event.sensor.getType()!=Sensor.TYPE_STEP_COUNTER||event.values==null||event.values.length<1)throw new IllegalArgumentException("invalid_event");
                if(checkSelfPermission(Manifest.permission.ACTIVITY_RECOGNITION)!=PackageManager.PERMISSION_GRANTED)throw new SecurityException("permission_lost");
                store.event(id,epoch,boot(),event.values[0],event.timestamp,SystemClock.elapsedRealtimeNanos());
                if(!store.get(id).active())stopOwned();
            }catch(Exception e){fail("sample_failed");}
        }
    }
    static boolean notificationsVisible(android.content.Context context){
        NotificationManager nm=(NotificationManager)context.getSystemService(NOTIFICATION_SERVICE);
        if(nm==null||!nm.areNotificationsEnabled())return false;
        NotificationChannel channel=nm.getNotificationChannel(CHANNEL);
        return channel==null||channel.getImportance()!=NotificationManager.IMPORTANCE_NONE;
    }
    private boolean healthy(){return registered&&sensor!=null&&manager!=null&&manager.getDefaultSensor(Sensor.TYPE_STEP_COUNTER)!=null&&notificationsVisible(this)&&checkSelfPermission(Manifest.permission.ACTIVITY_RECOGNITION)==PackageManager.PERMISSION_GRANTED;}
    private final Runnable healthTick=new Runnable(){public void run(){synchronized(LocalWalkBridge.GATE){if(stopping)return;try{if(!healthy()||!boot.equals(boot())){fail("permission_notification_or_sensor_lost");return;}handler.postDelayed(this,5000L);}catch(Exception e){fail("health_unavailable");}}}};
    private static android.net.Uri stopUri(String session){
        if(!UUID.fromString(session).toString().equals(session))throw new IllegalArgumentException("session_id");
        return android.net.Uri.parse("offline-walk://stop/"+session);
    }
    private void promote(){
        NotificationManager nm=(NotificationManager)getSystemService(NOTIFICATION_SERVICE);
        nm.createNotificationChannel(new NotificationChannel(CHANNEL,"Локальная прогулка",NotificationManager.IMPORTANCE_LOW));
        if(!notificationsVisible(this))throw new SecurityException("notification_hidden");
        Intent action=new Intent(this,LocalWalkService.class).setAction("STOP_LOCAL").setData(stopUri(id)).putExtra("session",id);
        PendingIntent stop=PendingIntent.getService(this,NOTICE,action,PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT);
        Notification.Builder b=new Notification.Builder(this,CHANNEL).setSmallIcon(android.R.drawable.ic_menu_compass).setContentTitle("Локальная прогулка")
            .setContentText("Измерение шагов продолжается").setOngoing(true).setVisibility(Notification.VISIBILITY_SECRET)
            .addAction(new Notification.Action.Builder(null,"Завершить",stop).build());
        Intent launch=getPackageManager().getLaunchIntentForPackage(getPackageName());if(launch!=null)b.setContentIntent(PendingIntent.getActivity(this,0,launch,PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT));
        if(Build.VERSION.SDK_INT>=34)startForeground(NOTICE,b.build(),ServiceInfo.FOREGROUND_SERVICE_TYPE_HEALTH);else startForeground(NOTICE,b.build());
    }
    private void fail(String reason){
        if(stopping)return;
        try{if(store!=null)store.rejectActive(reason,SystemClock.elapsedRealtimeNanos());}catch(Exception error){android.util.Log.w("OfflineWalk","journal_unknown "+error.getClass().getSimpleName());}
        LocalWalkBridge.pending="";LocalWalkBridge.pendingProfile="";stopOwned();
    }
    private void stopOwned(){if(stopping)return;stopping=true;handler.removeCallbacksAndMessages(null);if(manager!=null&&registered)manager.unregisterListener(this);registered=false;stopForeground(STOP_FOREGROUND_REMOVE);stopSelf();}
    @Override public IBinder onBind(Intent intent){return null;}
    @Override public void onAccuracyChanged(Sensor sensor,int accuracy){}
    @Override public void onFlushCompleted(Sensor sensor){} // callback is not a fabricated final sample
    @Override public void onDestroy(){synchronized(LocalWalkBridge.GATE){if(!stopping)fail("service_destroyed");if(instance==this)instance=null;}super.onDestroy();}
}
