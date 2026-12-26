package com.dvoroviki.r1.c02;

import android.Manifest;
import android.app.Activity;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.hardware.Sensor;
import android.hardware.SensorManager;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import org.json.JSONObject;

/** Narrow Unity JNI boundary. No runtime permission request, hidden system
 * choice, typed steps or private key/token is accepted by this class. */
public final class C02WalkBridge {
    private C02WalkBridge(){}
    public static String capability(Activity activity){
        try{
            SensorManager sensors=(SensorManager)activity.getSystemService(Context.SENSOR_SERVICE);
            boolean available=sensors.getDefaultSensor(Sensor.TYPE_STEP_COUNTER)!=null;
            boolean granted=activity.checkSelfPermission(Manifest.permission.ACTIVITY_RECOGNITION)==PackageManager.PERMISSION_GRANTED;
            JSONObject result=new JSONObject().put("schema",2).put("sensor_available",available).put("activity_permission",granted)
                .put("notification_permission",Build.VERSION.SDK_INT<33||activity.checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS)==PackageManager.PERMISSION_GRANTED);
            return result.toString();
        }catch(Exception failure){return "{\"schema\":2,\"sensor_available\":false,\"activity_permission\":false}";}
    }
    public static String start(Activity activity,String binding){
        if(activity==null||activity.isFinishing()||activity.isDestroyed()||!activity.hasWindowFocus())throw new IllegalStateException("Visible user action required");
        if(activity.checkSelfPermission(Manifest.permission.ACTIVITY_RECOGNITION)!=PackageManager.PERMISSION_GRANTED)throw new SecurityException("Human activity grant required");
        try{JSONObject parsed=new JSONObject(binding);NativeJournal.validateBinding(parsed);
            activity.startForegroundService(new Intent(activity,C02WalkService.class).putExtra("binding",binding));
            return "{\"schema\":2,\"state\":\"requested\"}";
        }catch(RuntimeException failure){throw failure;}catch(Exception failure){throw new IllegalArgumentException("Bounded native binding required");}
    }
    public static String snapshot(Activity activity,String capture,boolean full){return call(activity,full?"journal":"snapshot",capture,null);}
    public static String carrier(Activity activity,String selected){
        if(!selected.equals("A")&&!selected.equals("B"))throw new IllegalArgumentException("Carrier slot");
        Bundle result=activity.getContentResolver().call(Uri.parse("content://"+activity.getPackageName()+".c02walk"),"carrier",selected,null);
        if(result==null)throw new IllegalStateException("Native carrier IPC unavailable");return result.getString("json","{}");
    }
    public static String stop(Activity activity,String capture,String reason){
        Bundle extras=new Bundle();extras.putString("reason",reason==null?"UserStop":reason);return call(activity,"stop",capture,extras);
    }
    private static String call(Activity activity,String method,String capture,Bundle extras){
        NativeJournal.id(capture);Uri address=Uri.parse("content://"+activity.getPackageName()+".c02walk");
        Bundle result=activity.getContentResolver().call(address,method,capture,extras);
        if(result==null)throw new IllegalStateException("Native collector IPC unavailable");return result.getString("json", "{\"schema\":2,\"state\":\"unavailable\"}");
    }
}
