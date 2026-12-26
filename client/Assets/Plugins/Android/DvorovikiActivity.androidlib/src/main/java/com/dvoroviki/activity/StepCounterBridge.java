package com.dvoroviki.activity;

import android.Manifest;
import android.app.Activity;
import android.content.Context;
import android.content.pm.PackageManager;
import android.hardware.Sensor;
import android.hardware.SensorEvent;
import android.hardware.SensorEventListener;
import android.hardware.SensorManager;
import android.os.Handler;
import android.os.HandlerThread;
import android.os.SystemClock;
import android.provider.Settings;

/** A narrow, foreground-owned TYPE_STEP_COUNTER registration. No service or step fallback. */
public final class StepCounterBridge implements SensorEventListener {
    public static final int READY = 0;
    public static final int PERMISSION_REQUIRED = 1;
    public static final int SENSOR_UNAVAILABLE = 2;
    public static final int BOOT_UNAVAILABLE = 3;
    public static final int INVALID_READING = 4;
    public static final int NATIVE_FAILURE = 5;
    public static final int AWAITING_EVENT = 6;

    private final Activity activity;
    private final SensorManager manager;
    private Sensor stepCounter;
    private final int bootCount;
    private HandlerThread callbackThread;
    private EventValue latest;
    private boolean registered;
    private int eventFailure = READY;

    public StepCounterBridge(Activity activity) {
        if (activity == null) throw new IllegalArgumentException("Activity required");
        this.activity = activity;
        SensorManager foundManager = null;
        int foundBoot = -1;
        try { foundManager = (SensorManager) activity.getSystemService(Context.SENSOR_SERVICE); }
        catch (RuntimeException ignored) { /* probe() reports unavailable. */ }
        try { foundBoot = Settings.Global.getInt(activity.getContentResolver(),
                Settings.Global.BOOT_COUNT, -1); }
        catch (RuntimeException ignored) { /* No guessed boot identity. */ }
        manager = foundManager;
        stepCounter = null; // Query only after permission has been granted.
        bootCount = foundBoot;
    }

    public synchronized int probe() {
        try {
            if (activity.checkSelfPermission(Manifest.permission.ACTIVITY_RECOGNITION)
                    != PackageManager.PERMISSION_GRANTED) return PERMISSION_REQUIRED;
        } catch (RuntimeException failure) {
            return NATIVE_FAILURE;
        }
        if (bootCount < 0) return BOOT_UNAVAILABLE;
        if (manager == null) return SENSOR_UNAVAILABLE;
        if (stepCounter == null) {
            try { stepCounter = manager.getDefaultSensor(Sensor.TYPE_STEP_COUNTER); }
            catch (SecurityException denied) { return PERMISSION_REQUIRED; }
            catch (RuntimeException failure) { return NATIVE_FAILURE; }
        }
        if (stepCounter == null) return SENSOR_UNAVAILABLE;
        return READY;
    }

    public synchronized int start() {
        int capability = probe();
        if (capability != READY) return capability;
        if (registered) return READY;
        latest = null;
        eventFailure = READY;
        HandlerThread thread = new HandlerThread("DvorovikiStepCounter");
        try {
            thread.start();
            Handler handler = new Handler(thread.getLooper());
            registered = true; // A callback may arrive before registerListener returns.
            if (!manager.registerListener(this, stepCounter, SensorManager.SENSOR_DELAY_NORMAL, handler)) {
                registered = false;
                thread.quitSafely();
                return NATIVE_FAILURE;
            }
            callbackThread = thread;
            return READY;
        } catch (SecurityException denied) {
            registered = false;
            thread.quitSafely();
            return PERMISSION_REQUIRED;
        } catch (RuntimeException failure) {
            registered = false;
            thread.quitSafely();
            return NATIVE_FAILURE;
        }
    }

    public synchronized int status() {
        int capability = probe();
        if (capability != READY) return capability;
        if (!registered) return NATIVE_FAILURE;
        if (eventFailure != READY) return eventFailure;
        return latest == null ? AWAITING_EVENT : READY;
    }

    public synchronized StepSample read() {
        if (status() != READY || latest == null) return null;
        return new StepSample("android-boot-count:" + bootCount, latest.counter,
                latest.eventElapsedNanos, SystemClock.elapsedRealtimeNanos(),
                System.currentTimeMillis());
    }

    public synchronized void finish() {
        if (registered && manager != null) {
            try { manager.unregisterListener(this); }
            catch (RuntimeException ignored) { /* The local recorder retains an explicit gap. */ }
        }
        registered = false;
        latest = null;
        eventFailure = READY;
        if (callbackThread != null) {
            callbackThread.quitSafely();
            callbackThread = null;
        }
    }

    @Override
    public synchronized void onSensorChanged(SensorEvent event) {
        if (!registered) return;
        if (event == null || event.sensor == null ||
                event.sensor.getType() != Sensor.TYPE_STEP_COUNTER ||
                event.values == null || event.values.length < 1) {
            eventFailure = INVALID_READING;
            return;
        }
        float raw = event.values[0];
        long now = SystemClock.elapsedRealtimeNanos();
        if (Float.isNaN(raw) || Float.isInfinite(raw) || raw < 0f || raw >= 16777216f ||
                raw != Math.floor(raw) || event.timestamp <= 0L || event.timestamp > now) {
            eventFailure = INVALID_READING;
            return;
        }
        latest = new EventValue((long) raw, event.timestamp);
    }

    @Override
    public void onAccuracyChanged(Sensor sensor, int accuracy) {
        // Accuracy is not a substitute for the physical EXP-01 reference count.
    }

    private static final class EventValue {
        final long counter;
        final long eventElapsedNanos;
        EventValue(long counter, long eventElapsedNanos) {
            this.counter = counter;
            this.eventElapsedNanos = eventElapsedNanos;
        }
    }

    public static final class StepSample {
        public final String bootId;
        public final long counter;
        public final long eventElapsedNanos;
        public final long observedElapsedNanos;
        public final long observedUtcMs;
        StepSample(String bootId, long counter, long eventElapsedNanos,
                long observedElapsedNanos, long observedUtcMs) {
            this.bootId = bootId;
            this.counter = counter;
            this.eventElapsedNanos = eventElapsedNanos;
            this.observedElapsedNanos = observedElapsedNanos;
            this.observedUtcMs = observedUtcMs;
        }
    }
}
