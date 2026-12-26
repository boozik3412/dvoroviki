package com.dvoroviki.r1.online;

import android.content.ComponentName;
import android.content.ContentProvider;
import android.content.ContentValues;
import android.content.Context;
import android.content.pm.ApplicationInfo;
import android.content.pm.PackageInfo;
import android.content.pm.PackageManager;
import android.content.pm.ProviderInfo;
import android.database.Cursor;
import android.net.Uri;
import android.os.Binder;
import android.os.Build;
import android.os.Bundle;
import android.os.Process;
import android.os.SystemClock;
import android.util.Base64;
import android.util.JsonReader;
import android.util.JsonToken;
import java.io.File;
import java.io.FileInputStream;
import java.io.StringReader;
import java.nio.ByteBuffer;
import java.nio.charset.CodingErrorAction;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.SecureRandom;
import java.util.Arrays;
import java.util.HashMap;
import java.util.HashSet;
import java.util.Map;
import java.util.Set;
import org.json.JSONObject;

/**
 * Disabled-by-default shell-only Binder surface. No key/issuer, file configuration,
 * profile storage, endpoint discovery or UI-controlled authority.
 * Payload is authenticated by the OS caller, NOT by its contents or digest.
 * The separately accepted operator must check actual grants/transport/backend
 * before installation and before EVERY heartbeat.
 */
public final class OnlineOperatorProvider extends ContentProvider {
    private static final String PROTOCOL = "dv-online01-shell/1";
    private static final String PACKAGE = "com.dvoroviki.mvp.offlinebeta";
    private static final String ORIGIN = "http://127.0.0.1:18314";
    private static final String DESCRIPTOR = "cd8542771e59a737c148813218cdca283d9fa540e76f15e1d67f0956dce26e40";
    private static final String BACKEND = "4596d335e85713a221706d401b34731934e0e166b3a5c05b2f4a9203c4003c3d";
    // Existing accepted descriptor limit. Never silently extended by heartbeat.
    private static final long NOT_AFTER_MS = 1795651199000L; // 2026-11-25T23:59:59Z
    private static final long HEARTBEAT_MS = 10000L, CLOCK_TOLERANCE_MS = 5000L;
    private static final Object LOCK = new Object();
    private static final String EPOCH = epoch();
    private static final Set<String> USED_SESSIONS = new HashSet<String>();
    private static long lastSequence;
    private static long entryGeneration;
    private static State active;

    private static String epoch() {
        byte[] bytes = new byte[24];
        new SecureRandom().nextBytes(bytes); // Non-secret freshness challenge, not an issuer/key.
        return Base64.encodeToString(bytes, Base64.URL_SAFE | Base64.NO_WRAP | Base64.NO_PADDING);
    }
    @Override public boolean onCreate() { return true; }
    @Override public Bundle call(String authority, String method, String arg, Bundle extras) {
        if (!PACKAGE.concat(".onlineoperator").equals(authority))
            throw new SecurityException("operator_authority_mismatch");
        return dispatch(method, arg, extras);
    }
    @Override public Bundle call(String method, String arg, Bundle extras) {
        return dispatch(method, arg, extras);
    }
    private Bundle dispatch(String method, String arg, Bundle extras) {
        // API29+, hence available on minAPI31. Read BEFORE clearing Binder identity/parsing.
        // Root0, app UID, PID, caller package text and WorkSource UID are not shell proof.
        if (Build.VERSION.SDK_INT < 31 || Binder.getCallingUidOrThrow() != 2000)
            throw new SecurityException("operator_shell_uid_required");
        if (extras != null && !extras.isEmpty())
            throw new SecurityException("operator_extras_denied");
        Context context = getContext();
        if (context == null || !enabled(context))
            throw new SecurityException("operator_capability_disabled");
        long identity = Binder.clearCallingIdentity();
        try {
            final long generation;
            synchronized (LOCK) {
                if (!enabled(context)) throw new SecurityException("operator_capability_disabled");
                generation = entryGeneration;
            }
            boolean challenge = "challenge".equals(method);
            if (challenge && arg != null && !arg.isEmpty()) throw new IllegalArgumentException("operator_shape");
            if (!challenge && !"install".equals(method) && !"heartbeat".equals(method) &&
                !"revoke".equals(method) && !"disable".equals(method))
                throw new IllegalArgumentException("operator_method_denied");
            Request request = challenge ? null : Request.parse(arg);
            // Never hold the state lock while reading the APK: Unity's read-only JNI poll
            // must remain able to deny/expire during the initial full byte measurement.
            Apk measured = challenge || "install".equals(method) ? Apk.read(context, true) : null;
            synchronized (LOCK) {
                if (generation != entryGeneration || !enabled(context))
                    throw new SecurityException("operator_entry_changed");
                JSONObject reply;
                if (challenge) {
                    Apk apk = measured;
                    reply = new JSONObject().put("protocol", PROTOCOL).put("epoch", EPOCH)
                        .put("candidate_sha256", apk.sha).put("package", PACKAGE)
                        .put("version_code", apk.version).put("sequence", lastSequence)
                        .put("descriptor_sha256", DESCRIPTOR).put("backend_manifest_sha256", BACKEND)
                        .put("origin", ORIGIN).put("not_after_unix_ms", NOT_AFTER_MS);
                } else {
                    if ("install".equals(method)) reply = install(context, request, measured);
                    else if ("heartbeat".equals(method)) reply = heartbeat(context, request);
                    else if ("revoke".equals(method)) reply = revoke(request);
                    else if ("disable".equals(method)) reply = disable(context, request);
                    else throw new IllegalArgumentException("operator_method_denied");
                }
                Bundle result = new Bundle();
                result.putString("result_b64", Base64.encodeToString(reply.toString().getBytes(StandardCharsets.UTF_8),
                    Base64.URL_SAFE | Base64.NO_WRAP | Base64.NO_PADDING));
                return result;
            }
        } catch (RuntimeException error) {
            throw error; // No data/credentials reflected or logged.
        } catch (Exception error) {
            throw new IllegalStateException("operator_request_refused");
        } finally { Binder.restoreCallingIdentity(identity); }
    }

    private static boolean enabled(Context context) {
        if (!PACKAGE.equals(context.getPackageName())) return false;
        try {
            PackageManager pm = context.getPackageManager();
            ComponentName name = new ComponentName(context, OnlineOperatorProvider.class);
            int setting = pm.getComponentEnabledSetting(name);
            ProviderInfo info = pm.getProviderInfo(name, PackageManager.MATCH_DISABLED_COMPONENTS);
            return info.applicationInfo.enabled &&
                (setting == PackageManager.COMPONENT_ENABLED_STATE_ENABLED ||
                 setting == PackageManager.COMPONENT_ENABLED_STATE_DEFAULT && info.enabled);
        } catch (Exception error) { return false; }
    }
    private static Context ownContext(Context context) {
        if (Build.VERSION.SDK_INT < 31 || Binder.getCallingUid() != Process.myUid() ||
            context == null || !PACKAGE.equals(context.getPackageName()) ||
            context.getApplicationInfo().uid != Process.myUid())
            throw new SecurityException("operator_local_app_uid_required");
        return context.getApplicationContext();
    }
    /** Local UI only. Opening this fixed entry never creates or renews operator authority. */
    public static boolean setLocalEntryEnabled(Context context, boolean open) {
        Context own = ownContext(context);
        synchronized (LOCK) { return changeOwnComponent(own, open); }
    }
    /** Strict readback for UI/cleanup: uncertainty is an exception, not false/success. */
    public static boolean localEntryEnabled(Context context) {
        Context own = ownContext(context);
        synchronized (LOCK) {
            PackageManager pm = own.getPackageManager();
            ComponentName name = new ComponentName(own, OnlineOperatorProvider.class);
            int setting = pm.getComponentEnabledSetting(name);
            if (setting == PackageManager.COMPONENT_ENABLED_STATE_ENABLED) return true;
            if (setting == PackageManager.COMPONENT_ENABLED_STATE_DISABLED ||
                setting == PackageManager.COMPONENT_ENABLED_STATE_DISABLED_USER ||
                setting == PackageManager.COMPONENT_ENABLED_STATE_DISABLED_UNTIL_USED) return false;
            if (setting != PackageManager.COMPONENT_ENABLED_STATE_DEFAULT)
                throw new IllegalStateException("operator_component_state_unknown");
            try { return pm.getProviderInfo(name, PackageManager.MATCH_DISABLED_COMPONENTS).enabled; }
            catch (PackageManager.NameNotFoundException error) {
                throw new IllegalStateException("operator_component_state_unknown");
            }
        }
    }
    private static boolean changeOwnComponent(Context context, boolean open) {
        // Called either by the guarded app-UID UI method, or AFTER the shell Binder
        // guard and clearCallingIdentity in dispatch. No arbitrary component argument.
        active = null; // Even a failed PM change cannot leave old grant state live.
        entryGeneration = Math.addExact(entryGeneration, 1); // Fence already-running install/hash work.
        PackageManager pm = context.getPackageManager();
        ComponentName name = new ComponentName(context, OnlineOperatorProvider.class);
        int wanted = open ? PackageManager.COMPONENT_ENABLED_STATE_ENABLED : PackageManager.COMPONENT_ENABLED_STATE_DISABLED;
        pm.setComponentEnabledSetting(name, wanted, PackageManager.DONT_KILL_APP);
        if (pm.getComponentEnabledSetting(name) != wanted)
            throw new IllegalStateException("operator_component_readback_mismatch");
        return open;
    }
    private static JSONObject disable(Context context, Request r) throws Exception {
        // Cleanup is distinct from lease revoke. It must work after revoke/expiry or
        // an unknown mutation sequence; it can only remove access, never grant it.
        r.keys("protocol","epoch");
        if (!PROTOCOL.equals(r.string("protocol")) || !EPOCH.equals(r.string("epoch")))
            throw new SecurityException("operator_cleanup_epoch_mismatch");
        changeOwnComponent(context, false); // PM call now executes with app identity.
        return ack("disabled"); // Only after exact DISABLED readback; sequence unchanged.
    }
    private static void common(Request r) {
        if (!PROTOCOL.equals(r.string("protocol")) || !EPOCH.equals(r.string("epoch")) ||
            !r.string("session_id").matches("[a-f0-9]{32}") || r.string("session_id").matches("0{32}") ||
            r.number("sequence") != lastSequence + 1 ||
            r.number("sequence") > 9007199254740991L)
            throw new SecurityException("operator_context_or_replay");
        long wall = System.currentTimeMillis();
        long sent = r.number("sent_unix_ms");
        if (wall >= NOT_AFTER_MS || sent > wall + CLOCK_TOLERANCE_MS ||
            sent < wall - CLOCK_TOLERANCE_MS) throw new SecurityException("operator_clock_or_expiry");
    }
    private static JSONObject install(Context context, Request r, Apk apk) throws Exception {
        r.keys("protocol","epoch","session_id","sequence","candidate_sha256","descriptor_sha256",
            "backend_manifest_sha256","origin","candidate_grant_sha256","transport_lease_sha256",
            "backend_grant_sha256","not_before_unix_ms","candidate_expires_unix_ms",
            "transport_expires_unix_ms","backend_expires_unix_ms","sent_unix_ms");
        common(r);
        if (active != null && current(context) != null) throw new SecurityException("operator_revoke_before_replace");
        if (USED_SESSIONS.size() >= 64 || USED_SESSIONS.contains(r.string("session_id")))
            throw new SecurityException("operator_session_replay");
        if (!DESCRIPTOR.equals(r.string("descriptor_sha256")) || !BACKEND.equals(r.string("backend_manifest_sha256")) ||
            !ORIGIN.equals(r.string("origin"))) throw new SecurityException("operator_binding_mismatch");
        for (String field : new String[]{"candidate_sha256","candidate_grant_sha256","transport_lease_sha256","backend_grant_sha256"})
            if (!r.string(field).matches("[a-f0-9]{64}") || r.string(field).matches("0{64}"))
                throw new SecurityException("operator_hash_shape");
        long now = System.currentTimeMillis(), elapsed = SystemClock.elapsedRealtime();
        long before = r.number("not_before_unix_ms");
        if (before <= 0 || before > now) throw new SecurityException("operator_not_current");
        for (String field : new String[]{"candidate_expires_unix_ms","transport_expires_unix_ms","backend_expires_unix_ms"})
            if (r.number(field) <= now || r.number(field) <= before || r.number(field) > NOT_AFTER_MS)
                throw new SecurityException("operator_expired");
        if (apk == null || !apk.sameInstallation(context) || !apk.sha.equals(r.string("candidate_sha256")))
            throw new SecurityException("operator_candidate_mismatch");
        State next = new State(r, apk, now, elapsed);
        USED_SESSIONS.add(next.session); lastSequence = r.number("sequence"); active = next;
        return ack("installed");
    }
    private static JSONObject heartbeat(Context context, Request r) throws Exception {
        r.keys("protocol","epoch","session_id","sequence","sent_unix_ms"); common(r);
        State state = current(context);
        if (state == null || !state.session.equals(r.string("session_id")))
            throw new SecurityException("operator_inactive");
        // No deadline/hash/verified fields can be changed or widened by a heartbeat.
        lastSequence = r.number("sequence"); state.heartbeat = SystemClock.elapsedRealtime();
        return ack("heartbeat");
    }
    private static JSONObject revoke(Request r) throws Exception {
        r.keys("protocol","epoch","session_id","sequence","sent_unix_ms"); common(r);
        if (active == null || !active.session.equals(r.string("session_id")))
            throw new SecurityException("operator_session_mismatch");
        lastSequence = r.number("sequence"); active = null;
        return ack("revoked");
    }
    private static JSONObject ack(String status) throws Exception {
        return new JSONObject().put("protocol", PROTOCOL).put("epoch", EPOCH)
            .put("sequence", lastSequence).put("status", status);
    }
    private static State current(Context context) {
        State s = active;
        if (s == null) return null;
        long now = System.currentTimeMillis(), elapsed = SystemClock.elapsedRealtime();
        if (!enabled(context) || elapsed < s.lastElapsed || now < s.lastWall ||
            Math.abs((now - s.lastWall) - (elapsed - s.lastElapsed)) > CLOCK_TOLERANCE_MS ||
            elapsed - s.heartbeat >= HEARTBEAT_MS || elapsed >= s.deadlineElapsed ||
            now >= s.until || !s.apk.sameInstallation(context)) {
            active = null; return null; // Sticky for this session; no save/outbox writes.
        }
        s.lastWall = now; s.lastElapsed = elapsed; return s;
    }

    /** Read-only in-process JNI path. No install, UID parameter, JSON file or cached fallback. */
    public static String readSnapshot(Context context, String descriptor, String backend) {
        if (Build.VERSION.SDK_INT < 31 || Binder.getCallingUid() != Process.myUid())
            throw new SecurityException("operator_snapshot_same_app_only");
        synchronized (LOCK) {
            try {
                if (!DESCRIPTOR.equals(descriptor) || !BACKEND.equals(backend))
                    throw new SecurityException("operator_context_mismatch");
                State s = current(context.getApplicationContext());
                if (s == null) throw new SecurityException("operator_inactive");
                return new JSONObject().put("protocol", PROTOCOL).put("epoch", EPOCH)
                    .put("session_id", s.session).put("candidate_sha256", s.apk.sha)
                    .put("descriptor_sha256", DESCRIPTOR).put("backend_manifest_sha256", BACKEND).put("origin", ORIGIN)
                    .put("candidate_grant_sha256", s.candidateGrant).put("transport_lease_sha256", s.transportGrant)
                    .put("backend_grant_sha256", s.backendGrant).put("not_before_unix_ms", s.before)
                    .put("candidate_expires_unix_ms", s.candidateUntil).put("transport_expires_unix_ms", s.transportUntil)
                    .put("backend_expires_unix_ms", s.backendUntil).toString();
            } catch (RuntimeException error) { throw error; }
            catch (Exception error) { throw new IllegalStateException("operator_snapshot_refused"); }
        }
    }
    private static final class State {
        final String session, candidateGrant, transportGrant, backendGrant;
        final long before, candidateUntil, transportUntil, backendUntil, until, deadlineElapsed;
        final Apk apk;
        long heartbeat, lastWall, lastElapsed;
        State(Request r, Apk identity, long wall, long elapsed) {
            session=r.string("session_id"); apk=identity;
            candidateGrant=r.string("candidate_grant_sha256"); transportGrant=r.string("transport_lease_sha256");
            backendGrant=r.string("backend_grant_sha256"); before=r.number("not_before_unix_ms");
            candidateUntil=r.number("candidate_expires_unix_ms"); transportUntil=r.number("transport_expires_unix_ms");
            backendUntil=r.number("backend_expires_unix_ms");
            until=Math.min(candidateUntil,Math.min(transportUntil,backendUntil));
            deadlineElapsed=Math.addExact(elapsed,until-wall);
            heartbeat=elapsed; lastElapsed=elapsed; lastWall=wall;
        }
    }
    private static final class Apk {
        final String path, sha; final long size, modified, version, updated;
        Apk(String path, String sha, long size, long modified, long version, long updated) {
            this.path=path; this.sha=sha; this.size=size; this.modified=modified; this.version=version; this.updated=updated;
        }
        static Apk read(Context context, boolean hash) throws Exception {
            PackageInfo info=context.getPackageManager().getPackageInfo(context.getPackageName(),0);
            ApplicationInfo app=info.applicationInfo;
            if (app == null || !PACKAGE.equals(context.getPackageName()) ||
                app.splitSourceDirs != null && app.splitSourceDirs.length != 0) throw new SecurityException("operator_split_apk_denied");
            File file=new File(app.sourceDir);
            if (!file.isFile() || file.length()<=0 || file.length()>1073741824L) throw new SecurityException("operator_apk_missing");
            long size=file.length(), modified=file.lastModified();
            String sha="";
            if (hash) {
                MessageDigest digest=MessageDigest.getInstance("SHA-256"); byte[] block=new byte[1024*1024];
                try (FileInputStream in=new FileInputStream(file)) {
                    int count; while ((count=in.read(block))!=-1) digest.update(block,0,count);
                }
                StringBuilder hex=new StringBuilder(64);
                for (byte b:digest.digest()) hex.append(String.format(java.util.Locale.ROOT,"%02x",b & 255));
                sha=hex.toString();
                if (file.length()!=size || file.lastModified()!=modified) throw new SecurityException("operator_apk_changed");
            }
            return new Apk(file.getCanonicalPath(),sha,size,modified,info.getLongVersionCode(),info.lastUpdateTime);
        }
        boolean sameInstallation(Context context) {
            try {
                Apk now=read(context,false);
                return path.equals(now.path) && size==now.size && modified==now.modified && version==now.version && updated==now.updated;
            } catch (Exception error) { return false; }
        }
    }
    private static final class Request {
        final Map<String,String> strings=new HashMap<String,String>();
        final Map<String,Long> numbers=new HashMap<String,Long>();
        static Request parse(String encoded) throws Exception {
            if (encoded==null || !encoded.matches("[A-Za-z0-9_-]{1,12288}")) throw new IllegalArgumentException("operator_shape");
            byte[] bytes=Base64.decode(encoded,Base64.URL_SAFE|Base64.NO_WRAP|Base64.NO_PADDING);
            if (bytes.length>8192 || !Base64.encodeToString(bytes,Base64.URL_SAFE|Base64.NO_WRAP|Base64.NO_PADDING).equals(encoded))
                throw new IllegalArgumentException("operator_encoding");
            String text=StandardCharsets.UTF_8.newDecoder().onMalformedInput(CodingErrorAction.REPORT)
                .onUnmappableCharacter(CodingErrorAction.REPORT).decode(ByteBuffer.wrap(bytes)).toString();
            Request result=new Request();
            try (JsonReader reader=new JsonReader(new StringReader(text))) {
                reader.setLenient(false); reader.beginObject();
                while(reader.hasNext()) {
                    String name=reader.nextName();
                    if (result.strings.containsKey(name) || result.numbers.containsKey(name)) throw new IllegalArgumentException("operator_duplicate_key");
                    if(reader.peek()==JsonToken.STRING) {
                        String value=reader.nextString();
                        if(value.length()>512) throw new IllegalArgumentException("operator_string_bound");
                        result.strings.put(name,value);
                    } else if(reader.peek()==JsonToken.NUMBER) {
                        String value=reader.nextString();
                        if(!value.matches("0|[1-9][0-9]{0,15}")) throw new IllegalArgumentException("operator_integer");
                        result.numbers.put(name,Long.parseLong(value));
                    } else throw new IllegalArgumentException("operator_value_type");
                }
                reader.endObject();
                if(reader.peek()!=JsonToken.END_DOCUMENT) throw new IllegalArgumentException("operator_trailing_data");
            }
            return result;
        }
        String string(String name) {
            String value=strings.get(name);
            if(value==null) throw new IllegalArgumentException("operator_string_required"); return value;
        }
        long number(String name) {
            Long value=numbers.get(name);
            if(value==null) throw new IllegalArgumentException("operator_integer_required"); return value.longValue();
        }
        void keys(String... expected) {
            Set<String> actual=new HashSet<String>(strings.keySet()); actual.addAll(numbers.keySet());
            if(!actual.equals(new HashSet<String>(Arrays.asList(expected)))) throw new IllegalArgumentException("operator_shape");
        }
    }
    // No table/file surface, URI grants, implicit intent or arbitrary content access.
    @Override public Cursor query(Uri uri,String[] projection,String selection,String[] args,String sort) { throw new SecurityException("operator_call_only"); }
    @Override public String getType(Uri uri) { throw new SecurityException("operator_call_only"); }
    @Override public Uri insert(Uri uri,ContentValues values) { throw new SecurityException("operator_call_only"); }
    @Override public int delete(Uri uri,String selection,String[] args) { throw new SecurityException("operator_call_only"); }
    @Override public int update(Uri uri,ContentValues values,String selection,String[] args) { throw new SecurityException("operator_call_only"); }
}
