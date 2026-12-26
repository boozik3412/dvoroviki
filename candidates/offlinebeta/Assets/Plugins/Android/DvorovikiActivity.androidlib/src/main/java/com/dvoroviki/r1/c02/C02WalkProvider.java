package com.dvoroviki.r1.c02;

import android.content.ContentProvider;
import android.content.ContentValues;
import android.database.Cursor;
import android.net.Uri;
import android.os.Binder;
import android.os.Bundle;
import android.os.Process;
import org.json.JSONObject;

/** Non-exported same-UID IPC in the collector process. Presence is observed
 * from the live Service instance, never guessed from a stale file/PID. */
public final class C02WalkProvider extends ContentProvider {
    @Override public boolean onCreate(){return true;}
    @Override public Bundle call(String method,String id,Bundle extras){
        if(Binder.getCallingUid()!=Process.myUid())throw new SecurityException("Own app UID only");
        Bundle result=new Bundle();
        try{
            if(method.equals("carrier")){
                String old=NativeJournal.get(getContext()).captureForOtherCarrier(id);C02WalkService current=C02WalkService.instance;
                if(!old.isEmpty()&&current!=null)current.requestStop(old,"CarrierChanged");
                if(!old.isEmpty()&&current==null)NativeJournal.get(getContext()).reconcileAbsent(old);
                result.putString("json",new JSONObject().put("schema",2).put("state","carrier_observed").toString());return result;
            }
            NativeJournal.id(id);C02WalkService service=C02WalkService.instance;
            if(method.equals("stop")){if(service!=null)service.requestStop(id,extras==null?"UserStop":extras.getString("reason","UserStop"));else NativeJournal.get(getContext()).reconcileAbsent(id);}
            else if(!method.equals("snapshot")&&!method.equals("journal"))throw new IllegalArgumentException("Unknown collector IPC");
            JSONObject state=service!=null?service.snapshot(id,method.equals("journal")):NativeJournal.get(getContext()).snapshot(id,false,method.equals("journal"));
            result.putString("json",state.toString());
        }catch(Exception failure){result.putString("json","{\"schema\":2,\"state\":\"unavailable\",\"error\":\""+failure.getClass().getSimpleName()+"\"}");}
        return result;
    }
    @Override public Cursor query(Uri u,String[] projection,String selection,String[] args,String sort){throw new UnsupportedOperationException();}
    @Override public String getType(Uri u){return null;}
    @Override public Uri insert(Uri u,ContentValues v){throw new UnsupportedOperationException();}
    @Override public int delete(Uri u,String s,String[] a){throw new UnsupportedOperationException();}
    @Override public int update(Uri u,ContentValues v,String s,String[] a){throw new UnsupportedOperationException();}
}
