package com.dvoroviki.r1.c02;

import android.Manifest;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.KeyguardManager;
import android.app.Service;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.content.pm.ServiceInfo;
import android.hardware.Sensor;
import android.hardware.SensorEvent;
import android.hardware.SensorEventListener2;
import android.hardware.SensorManager;
import android.hardware.display.DisplayManager;
import android.view.Display;
import android.os.Build;
import android.os.Handler;
import android.os.HandlerThread;
import android.os.IBinder;
import android.os.PowerManager;
import android.os.SystemClock;
import android.provider.Settings;
import java.util.UUID;
import org.json.JSONObject;

/** Foreground health collector is independent of Unity's UI pause/process.
 * No START_STICKY or boot auto-start promise: real death is a recorded gap. */
public final class C02WalkService extends Service implements SensorEventListener2 {
    static volatile C02WalkService instance;
    private static final String CHANNEL="dvoroviki_walk_c02";
    private static final int NOTICE=2202;
    private final String epoch=UUID.randomUUID().toString().replace("-","");
    private HandlerThread thread;
    private Handler handler;
    private SensorManager manager;
    private Sensor sensor;
    private PowerManager.WakeLock wake;
    private NativeJournal journal;
    private JSONObject header,binding;
    private CounterLedger ledger;
    private String capture="",boot="";
    private long deadline,registration,cutoff=Long.MAX_VALUE;
    private boolean stopping,closing,registered;
    @Override public void onCreate(){
        super.onCreate();instance=this;thread=new HandlerThread("DvorovikiC02Sensor");thread.start();handler=new Handler(thread.getLooper());
        manager=(SensorManager)getSystemService(SENSOR_SERVICE);
    }
    @Override public int onStartCommand(Intent intent,int flags,int startId){
        if(intent!=null&&"STOP_C02".equals(intent.getAction())){requestStop(capture,"UserNotificationStop");return START_NOT_STICKY;}
        final String encoded=intent==null?null:intent.getStringExtra("binding");
        try{promote();}catch(Exception failure){refused(failure);stopSelf();return START_NOT_STICKY;}
        handler.post(()->begin(encoded));return START_NOT_STICKY;
    }
    private synchronized void begin(String encoded){
        try{
            if(encoded==null||encoded.length()>4096)throw new IllegalArgumentException("Binding missing/bounded");
            JSONObject next=new JSONObject(encoded);NativeJournal.validateBinding(next);
            if(stopping||closing){refused(new IllegalStateException("Prior collector closing"));return;}
            if(ledger!=null&&ledger.active()){
                if(!capture.equals(next.getString("capture_id")))refused(new IllegalStateException("Another native capture active"));
                return;
            }
            if(checkSelfPermission(Manifest.permission.ACTIVITY_RECOGNITION)!=PackageManager.PERMISSION_GRANTED)throw new SecurityException("Activity permission missing");
            sensor=manager.getDefaultSensor(Sensor.TYPE_STEP_COUNTER,true);if(sensor==null)sensor=manager.getDefaultSensor(Sensor.TYPE_STEP_COUNTER);
            if(sensor==null)throw new IllegalStateException("Step counter missing");
            int boots=Settings.Global.getInt(getContentResolver(),Settings.Global.BOOT_COUNT,-1);if(boots<0)throw new IllegalStateException("Boot counter unavailable");
            boot="android-boot-count:"+boots;
            long remaining=Math.min(next.getLong("remaining_ms"),next.getLong("expires_utc_ms")-System.currentTimeMillis());
            if(remaining<=0)throw new IllegalStateException("Lease expired");
            binding=next;capture=next.getString("capture_id");journal=NativeJournal.get(this);
            PowerManager power=(PowerManager)getSystemService(POWER_SERVICE);
            wake=power.newWakeLock(PowerManager.PARTIAL_WAKE_LOCK,"Dvoroviki:C02MeasuredWalk");wake.setReferenceCounted(false);wake.acquire(remaining);
            // Actual sensor-registration boundary, after storage/keystore setup.
            // Do not accept a cached last step from the preceding setup interval.
            registration=SystemClock.elapsedRealtimeNanos();deadline=Math.addExact(registration,Math.multiplyExact(remaining,1_000_000L));
            registered=manager.registerListener(this,sensor,SensorManager.SENSOR_DELAY_NORMAL,0,handler);
            if(!registered)throw new IllegalStateException("Sensor listener refused");
            ledger=new CounterLedger(boot,registration,deadline,next.getLong("expires_utc_ms"));
            header=journal.begin(next,boot,epoch,ledger,power());schedule();
        }catch(Exception failure){refused(failure);fail("NativeFailure");}
    }
    @Override public synchronized void onSensorChanged(SensorEvent event){
        if(ledger==null||!ledger.active()||event.sensor.getType()!=Sensor.TYPE_STEP_COUNTER)return;
        long observed=SystemClock.elapsedRealtimeNanos(),utc=System.currentTimeMillis();
        // A late aggregate crossing explicit stop is not split or filled by hand.
        if(event.timestamp>cutoff){try{header.put("tail_batch_after_stop",true);}catch(Exception ignored){}return;}
        try{
            boolean wasBased=ledger.hasBaseline();ledger.event(currentBoot(),event.values[0],event.timestamp,observed,utc);
            journal.save(capture,header,ledger,power());
            if(!ledger.active()){finish(false);return;}
            rotateIfDue();
            if(!wasBased&&ledger.hasBaseline())schedule();
        }catch(Exception failure){refused(failure);fail("NativeFailure");}
    }
    private final Runnable tick=()->observeTick();
    private synchronized void observeTick(){
        if(ledger==null||!ledger.active()||stopping)return;
        try{
            ledger.observe(currentBoot(),SystemClock.elapsedRealtimeNanos(),System.currentTimeMillis(),
                checkSelfPermission(Manifest.permission.ACTIVITY_RECOGNITION)==PackageManager.PERMISSION_GRANTED,sensor!=null&&registered);
            journal.save(capture,header,ledger,power());
            if(!ledger.active()){finish(false);return;}rotateIfDue();schedule();
        }catch(Exception failure){refused(failure);fail("NativeFailure");}
    }
    private void schedule(){
        handler.removeCallbacks(tick);long delay=ledger==null?60_000L:Math.max(1L,(ledger.nextObservationNs()-SystemClock.elapsedRealtimeNanos())/1_000_000L);
        handler.postDelayed(tick,Math.min(60_000L,delay));
    }
    private void rotateIfDue()throws Exception{
        if(closing||!ledger.rotationDue())return;
        CounterLedger.Point boundary=ledger.last();ledger.stop();journal.save(capture,header,ledger,power());
        ledger=new CounterLedger(boot,registration,deadline,binding.getLong("expires_utc_ms"));ledger.seedContinuousBoundary(boundary);journal.rotate(capture,header,ledger,power());
    }
    synchronized boolean owns(String id){return capture.equals(id)&&ledger!=null;}
    synchronized JSONObject snapshot(String id,boolean full)throws Exception{
        if(!owns(id))return NativeJournal.get(this).snapshot(id,false,full);
        return journal.snapshot(id,true,full).put("fgs_type","health").put("registered",registered).put("power_now",power());
    }
    synchronized void requestStop(String id,String reason){
        if(!owns(id)||stopping||closing)return;
        cutoff=SystemClock.elapsedRealtimeNanos();closing=true;
        handler.post(()->{
            synchronized(C02WalkService.this){try{journal.closing(capture,header,reason,cutoff);manager.flush(C02WalkService.this);}catch(Exception failure){refused(failure);fail("NativeFailure");return;}}
            // StepCounter delivery may lag up to10s. Keep the listener/wakelock
            // while closing, accept only real events at/before actual cutoff.
            handler.postDelayed(()->{synchronized(C02WalkService.this){finish(true);}},12_000L);
        });
    }
    private synchronized void fail(String reason){
        if(ledger!=null)ledger.interrupt(reason);finish(false);
    }
    private synchronized void finish(boolean explicit){
        if(stopping)return;stopping=true;
        if(handler!=null)handler.removeCallbacks(tick);
        try{
            if(ledger!=null){
                if(explicit&&ledger.active()){ledger.observe(currentBoot(),SystemClock.elapsedRealtimeNanos(),System.currentTimeMillis(),checkSelfPermission(Manifest.permission.ACTIVITY_RECOGNITION)==PackageManager.PERMISSION_GRANTED,registered);ledger.stop();}
                if(journal!=null&&header!=null)journal.finish(capture,header,ledger,power());
            }
        }catch(Exception failure){refused(failure);}
        if(manager!=null&&registered){manager.unregisterListener(this);registered=false;}
        if(wake!=null&&wake.isHeld())wake.release();
        stopForeground(STOP_FOREGROUND_REMOVE);stopSelf();
    }
    private String currentBoot(){return "android-boot-count:"+Settings.Global.getInt(getContentResolver(),Settings.Global.BOOT_COUNT,-1);}
    private JSONObject power()throws Exception{
        PowerManager power=(PowerManager)getSystemService(POWER_SERVICE);
        Display display=((DisplayManager)getSystemService(DISPLAY_SERVICE)).getDisplay(Display.DEFAULT_DISPLAY);
        JSONObject result=new JSONObject().put("interactive",power.isInteractive()).put("power_save",power.isPowerSaveMode()).put("device_idle",power.isDeviceIdleMode())
            .put("display_state",display==null?-1:display.getState()).put("keyguard_locked",((KeyguardManager)getSystemService(KEYGUARD_SERVICE)).isKeyguardLocked())
            .put("wake_lock_held",wake!=null&&wake.isHeld()).put("observed_elapsed_nanos",SystemClock.elapsedRealtimeNanos()).put("observed_utc_ms",System.currentTimeMillis());
        if(Build.VERSION.SDK_INT>=33)result.put("low_power_standby_enabled",power.isLowPowerStandbyEnabled());
        return result;
    }
    private void promote(){
        NotificationManager notices=(NotificationManager)getSystemService(NOTIFICATION_SERVICE);
        notices.createNotificationChannel(new NotificationChannel(CHANNEL,"Измеренная прогулка",NotificationManager.IMPORTANCE_LOW));
        Intent open=getPackageManager().getLaunchIntentForPackage(getPackageName());
        PendingIntent view=PendingIntent.getActivity(this,0,open,PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT);
        PendingIntent stop=PendingIntent.getService(this,1,new Intent(this,C02WalkService.class).setAction("STOP_C02"),PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT);
        Notification notice=new Notification.Builder(this,CHANNEL).setSmallIcon(android.R.drawable.ic_menu_compass).setContentTitle("Измеренная прогулка")
            .setContentText("Считаем шаги. Телефон можно убрать.").setContentIntent(view).setOngoing(true).setVisibility(Notification.VISIBILITY_SECRET)
            .addAction(new Notification.Action.Builder(null,"Закончить",stop).build()).build();
        if(Build.VERSION.SDK_INT>=34)startForeground(NOTICE,notice,ServiceInfo.FOREGROUND_SERVICE_TYPE_HEALTH);else startForeground(NOTICE,notice);
    }
    private static void refused(Exception failure){android.util.Log.w("DvorovikiC02","COLLECTOR_REFUSED type="+failure.getClass().getSimpleName());}
    @Override public void onAccuracyChanged(Sensor sensor,int accuracy){}
    @Override public void onFlushCompleted(Sensor sensor){} // Completion is a real callback, never an invented counter sample.
    @Override public IBinder onBind(Intent intent){return null;}
    @Override public void onTaskRemoved(Intent rootIntent){super.onTaskRemoved(rootIntent);} // stopWithTask=false; ordinary UI removal doesnot stop.
    @Override public void onDestroy(){
        if(!stopping){if(ledger!=null)ledger.interrupt("ProcessRestartUnproven");finish(false);}
        if(instance==this)instance=null;if(thread!=null)thread.quitSafely();super.onDestroy();
    }
}
