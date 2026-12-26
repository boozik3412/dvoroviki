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
import java.util.UUID;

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
    private String registrationId;
    private long registrationBegin;
    private long registrationConfirmed;
    private long callbackSequence;
    private Timing timing;
    private Timing latestRejection;
    private String sensorName;
    private String sensorVendor;
    private int sensorVersion;
    private int reportingMode;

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
        timing = null;
        latestRejection = null;
        registrationId = null;
        callbackSequence = 0L;
        try {
            registrationId = UUID.randomUUID().toString().replace("-", "");
            sensorName = bounded(stepCounter.getName());
            sensorVendor = bounded(stepCounter.getVendor());
            sensorVersion = stepCounter.getVersion();
            reportingMode = stepCounter.getReportingMode();
        } catch (RuntimeException ignored) { registrationId = null; }
        HandlerThread thread = new HandlerThread("DvorovikiStepCounter");
        try {
            thread.start();
            Handler handler = new Handler(thread.getLooper());
            registrationBegin = SystemClock.elapsedRealtimeNanos();
            registered = true; // A callback may arrive before registerListener returns.
            if (!manager.registerListener(this, stepCounter, SensorManager.SENSOR_DELAY_NORMAL, handler)) {
                registered = false;
                thread.quitSafely();
                return NATIVE_FAILURE;
            }
            callbackThread = thread;
            registrationConfirmed = SystemClock.elapsedRealtimeNanos();
            recordTiming(null, false, "None", 0L);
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

    /** Status, cached sample and metadata from one monitor acquisition. No extra sensor read. */
    public synchronized NativeRead readWithTiming() {
        int availability = status();
        StepSample sample = availability == READY && latest != null ?
                new StepSample("android-boot-count:" + bootCount, latest.counter,
                    latest.eventElapsedNanos, SystemClock.elapsedRealtimeNanos(), System.currentTimeMillis()) : null;
        return new NativeRead(availability, sample, availability == INVALID_READING ? latestRejection : timing);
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
        // Processing receipt after acquiring this monitor; not HAL or OS enqueue time.
        long receipt = SystemClock.elapsedRealtimeNanos();
        callbackSequence++;
        if (event == null || event.sensor == null ||
                event.sensor.getType() != Sensor.TYPE_STEP_COUNTER ||
                event.values == null || event.values.length < 1) {
            eventFailure = INVALID_READING;
            recordTiming(event, false, event == null || event.sensor == null ||
                    event.sensor.getType() != Sensor.TYPE_STEP_COUNTER ? "wrong_sensor" : "invalid_values", receipt);
            return;
        }
        float raw = event.values[0];
        long now = SystemClock.elapsedRealtimeNanos();
        if (Float.isNaN(raw) || Float.isInfinite(raw) || raw < 0f || raw >= 16777216f ||
                raw != Math.floor(raw) || event.timestamp <= 0L || event.timestamp > now) {
            eventFailure = INVALID_READING;
            recordTiming(event, false, event.timestamp <= 0L || event.timestamp > now ?
                    "invalid_clock" : "invalid_counter", receipt);
            return;
        }
        latest = new EventValue((long) raw, event.timestamp);
        recordTiming(event, true, "None", receipt);
    }

    private void recordTiming(SensorEvent event, boolean accepted, String rejection, long receipt) {
        timing = null;
        if (registrationId == null) return;
        try {
            timing = new Timing(registrationId, registrationBegin, registrationConfirmed,
                    callbackSequence, receipt, event != null, event == null ? 0L : event.timestamp,
                    accepted, rejection, sensorName, sensorVendor, sensorVersion, reportingMode);
            if (!accepted && callbackSequence > 0L) latestRejection = timing;
        } catch (RuntimeException ignored) { /* Diagnostics must not change step availability. */ }
    }

    private static String bounded(String text) {
        if (text == null) return "";
        StringBuilder value = new StringBuilder();
        for (int i = 0; i < text.length() && value.length() < 128; i++) {
            char c = text.charAt(i);
            if (!Character.isISOControl(c)) value.append(c);
        }
        return value.toString();
    }

    public static final class NativeRead {
        public final int availability;
        public final StepSample sample;
        public final Timing timing;
        NativeRead(int availability, StepSample sample, Timing timing) {
            this.availability = availability; this.sample = sample; this.timing = timing;
        }
    }

    public static final class Timing {
        public final String registrationId, rejection, sensorName, sensorVendor;
        public final long registrationBegin, registrationConfirmed, callbackSequence, receipt, reportedEvent;
        public final boolean hasReportedEvent, accepted;
        public final int sensorType = Sensor.TYPE_STEP_COUNTER;
        public final int sensorVersion, reportingMode;
        Timing(String id, long begin, long confirmed, long sequence, long receipt,
                boolean hasEvent, long event, boolean accepted, String rejection,
                String name, String vendor, int version, int mode) {
            registrationId = id; registrationBegin = begin; registrationConfirmed = confirmed;
            callbackSequence = sequence; this.receipt = receipt; hasReportedEvent = hasEvent;
            reportedEvent = event; this.accepted = accepted; this.rejection = rejection;
            sensorName = name; sensorVendor = vendor; sensorVersion = version; reportingMode = mode;
        }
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
