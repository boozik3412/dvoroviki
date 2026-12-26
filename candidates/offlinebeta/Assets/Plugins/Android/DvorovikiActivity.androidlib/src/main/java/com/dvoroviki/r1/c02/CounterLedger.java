package com.dvoroviki.r1.c02;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;

/** Pure measurement policy used by the real service, not a sensor simulator.
 * Every time/counter is supplied by the production SensorEvent/SystemClock
 * boundary. Desktop tests deliberately supply labeled synthetic fixtures. */
public final class CounterLedger {
    public static final long MINUTE_NS = 60_000_000_000L;
    public static final long MAX_OBSERVATION_GAP_NS = 330_000_000_000L;
    public static final long ROTATION_NS = 3_600_000_000_000L;
    public static final long MAX_COUNTER = 16_777_216L;
    public static final class Point {
        public final long counter, eventNs, observedNs, utcMs;
        public final String kind;
        public Point(long counter, long eventNs, long observedNs, long utcMs, String kind) {
            this.counter=counter; this.eventNs=eventNs; this.observedNs=observedNs;
            this.utcMs=utcMs; this.kind=kind;
        }
    }
    private final String bootId;
    private final long registrationNs, deadlineNs, expiresUtcMs;
    private final ArrayList<Point> anchors = new ArrayList<>();
    private Point baseline, tail, latest;
    private String interruption="", state="starting";
    private int ignoredPrebaseline;
    public CounterLedger(String bootId, long registrationNs, long deadlineNs, long expiresUtcMs) {
        if (bootId==null || !bootId.matches("android-boot-count:[0-9]+") || registrationNs<=0 ||
            deadlineNs<=registrationNs || deadlineNs-registrationNs>86_400_000_000_000L || expiresUtcMs<=0)
            throw new IllegalArgumentException("Bounded boot/lease required");
        this.bootId=bootId; this.registrationNs=registrationNs; this.deadlineNs=deadlineNs; this.expiresUtcMs=expiresUtcMs;
    }
    public String bootId(){return bootId;}
    public long registrationNanos(){return registrationNs;}
    public String state(){return state;}
    public String interruption(){return interruption;}
    public boolean hasBaseline(){return baseline!=null;}
    public int ignoredPrebaseline(){return ignoredPrebaseline;}
    public long measured(){return baseline==null||tail==null?0:tail.counter-baseline.counter;}
    public Point last(){return tail;}
    public Point latestRaw(){return latest;}
    public long nextObservationNs(){return baseline==null?registrationNs+MINUTE_NS:anchors.get(anchors.size()-1).observedNs+MINUTE_NS;}
    public boolean active(){return state.equals("starting")||state.equals("measuring");}
    public boolean rotationDue(){return baseline!=null&&tail.observedNs-baseline.observedNs>=ROTATION_NS;}
    public boolean event(String currentBoot, float raw, long eventNs, long observedNs, long utcMs) {
        if(!active())return false;
        if(!bootId.equals(currentBoot)){interrupt("BootChanged");return false;}
        if(baseline==null&&Float.isFinite(raw)&&raw>=0&&raw<MAX_COUNTER&&raw==Math.rint(raw)&&eventNs>=0&&eventNs<registrationNs){ignoredPrebaseline++;return false;}
        if(!Float.isFinite(raw)||raw<0||raw>=MAX_COUNTER||raw!=Math.rint(raw)||eventNs<=0||observedNs<eventNs||utcMs<=0||utcMs>253_402_300_799_999L){interrupt("NativeFailure");return false;}
        if(eventNs<registrationNs){ignoredPrebaseline++;return false;}
        if(observedNs>deadlineNs||utcMs>expiresUtcMs){interrupt("LeaseExpired");return false;}
        Point incoming=new Point((long)raw,eventNs,observedNs,utcMs,"event");
        if(baseline==null){baseline=tail=latest=incoming;anchors.add(incoming);state="measuring";return true;}
        if(!ordered(incoming))return false;
        latest=incoming;
        // Same millisecond is real. Never make it previousUTC+1 to satisfy wire.
        if(incoming.utcMs==tail.utcMs)return true;
        tail=incoming;
        if(tail.observedNs-anchors.get(anchors.size()-1).observedNs>=MINUTE_NS)anchors.add(tail);
        return true;
    }
    public boolean observe(String currentBoot,long observedNs,long utcMs,boolean permission,boolean sensorAvailable) {
        if(!active())return false;
        if(!bootId.equals(currentBoot)){interrupt("BootChanged");return false;}
        if(!permission){interrupt("PermissionLost");return false;}
        if(!sensorAvailable){interrupt("SensorUnavailable");return false;}
        if(observedNs<=0||utcMs<=0||utcMs>253_402_300_799_999L){interrupt("NativeFailure");return false;}
        if(observedNs>deadlineNs||utcMs>expiresUtcMs){interrupt("LeaseExpired");return false;}
        if(baseline==null)return false; // A timer/cached counter cannot create baseline.
        Point observed=new Point(latest.counter,latest.eventNs,observedNs,utcMs,"periodic_last_event");
        if(!ordered(observed))return false;
        if(observed.utcMs==tail.utcMs)return false;
        tail=observed;
        if(tail.observedNs-anchors.get(anchors.size()-1).observedNs>=MINUTE_NS)anchors.add(tail);
        return true;
    }
    private boolean ordered(Point incoming) {
        if(incoming.counter<latest.counter){interrupt("CounterRegressed");return false;}
        if(incoming.eventNs<latest.eventNs||(incoming.counter>latest.counter&&incoming.eventNs<=latest.eventNs)||incoming.observedNs<=tail.observedNs||incoming.observedNs<=latest.observedNs){interrupt("EventTimeRegressed");return false;}
        if(incoming.utcMs<tail.utcMs){interrupt("UtcClockChanged");return false;}
        long elapsedMs=(incoming.observedNs-tail.observedNs)/1_000_000L;
        if(Math.abs((double)(incoming.utcMs-tail.utcMs)-elapsedMs)>120_000){interrupt("UtcClockChanged");return false;}
        if(incoming.observedNs-tail.observedNs>MAX_OBSERVATION_GAP_NS){interrupt("UnknownInterval");return false;}
        return true;
    }
    public void interrupt(String reason){if(!active())return;interruption=reason;state="interrupted";}
    public void stop(){if(active())state=baseline==null?"stopped_without_baseline":"stopped";}
    public List<Point> points(){
        ArrayList<Point> copy=new ArrayList<>(anchors);
        if(tail!=null&&(copy.isEmpty()||copy.get(copy.size()-1).observedNs!=tail.observedNs))copy.add(tail);
        return Collections.unmodifiableList(copy);
    }
    public boolean fiveMinutePoint(Point point){return baseline!=null&&anchors.contains(point)&&point.observedNs>baseline.observedNs&&
        (point.observedNs-baseline.observedNs)/MINUTE_NS%5==0;}
    public void seedContinuousBoundary(Point point){
        if(baseline!=null||point==null||point.eventNs<registrationNs||point.observedNs<point.eventNs||point.counter<0||point.counter>=MAX_COUNTER)
            throw new IllegalArgumentException("Actual prior boundary required");
        baseline=tail=latest=point;anchors.add(point);state="measuring";
    }
}
