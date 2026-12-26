# ActivityDelivery — INTERNAL synthetic client bridge

This source module connects the accepted local `MeasuredActivityRecorder` to the
accepted but provisional activity lease/finish prototype. It is **not** a
production walk, real authorization, local XP minting, device proof or canonical
T006/M2 transport. No Headquarters/UI or existing Activity/ReceiptPrototype code
is changed. `SyntheticCarrier.A/B` map only to the two server fixture profile
GUIDs and the existing disposable activity-test device GUID `...4700`; the
region is the fixture `region-fixture-01`.

Consumer API: construct an isolated `MeasuredActivityStore`/`MeasuredActivityRecorder`,
an `ActivityDeliveryJournalStore` at an absolute path ending exactly in
`ActivityDelivery-INTERNAL`, and an `IActivityDeliveryTransport`. Then call
`ActivityDeliveryCoordinator.BeginAsync(carrier, currentSyntheticRevision,
online:true)` only after the user explicitly starts a walk and capability is
ready. `ReadSensor()` forwards an intentional measurement read; it never asks
for permission. `FinishToPending()` closes the real recorder and persists its
original segment, deterministic wire mapping, event ID and exact finish bytes
before any send. `SyncAsync(online:false)` preserves pending without a request;
`SyncAsync(online:true)` sends those same bytes. `View()` exposes an internal
acknowledged receipt, not a write into wallet/hero/region state. The production
transport accepts only a captured `http://127.0.0.1:<port>/` and the two POST
activity routes; source tests substitute a visible fake transport.
The transport uses the existing managed `System.Net.Http` reference because
the protected Unity package manifest does not enable
`com.unity.modules.unitywebrequest`; no package is installed or changed.
Proxy, cookies and redirects are disabled, the request/body read has an
8-second cancellation bound, and responses are limited to 65,536 bytes.
An uncertain outcome remains uncertain.

An uncertain `POST /v1/activity/start` result becomes `StartUnknown` and blocks
new starts even after restart. The server currently has no GET-by-lease/profile
or idempotent start key, so this module invents no recovery route. A confirmed
lease is persisted before calling `recorder.Start`. Capture failure or a
corrupted/foreign journal fails closed. An offline finish or a timeout/503
after possible server commit retains the exact pending event/request. A valid
HTTP 200 receipt is verified against event/lease, bounded squad, rule version,
revision, status and nonnegative/reconciled deltas before one atomic internal
acknowledgement. HTTP 400/403/409 retains the immutable request in
`TerminalError`, with no local positive result. Starting another cycle after
an acknowledged one is deliberately blocked until a separate consumer/history
policy exists; this packet proves one complete cycle.

Mapping is intentionally narrower than the raw sensor journal. The original
`LocalStepSegment` JSON and SHA-256 stay alongside the wire JSON and a mapping
note. A Completed tail observation later than the last genuine checkpoint is
not represented as an invented checkpoint: wire `end_utc_ms` uses the last
checkpoint, while the original later `end_utc_ms` remains in the journal. A
tail over the accepted recorder's 120-second technical tolerance is held for
review because its elapsed proof is not persisted. Adjacent checkpoint
UTC/elapsed drift also holds; the recorder's own `UtcClockChanged` gap remains
an explicit non-rewarding gap. Only the exact zero/empty/-1
`Gap/MissingBaseline` maps with empty boot; other unbased gaps are held rather
than forged. This is not a cadence or new step attribution rule.

`ActivityDeliveryJournalStore` uses its own v1 filename, strict canonical
UTF-8/JSON, revision CAS, fresh temp, flushed readback and atomic replace with
an untouched previous-version backup. Corrupt/unknown/foreign primary, partial
temp or occupied backup is not deleted or overwritten. A write whose outcome
is uncertain faults the current coordinator; reconstruct it from disk before
further action. The sensor journal is never edited by this module.

The server's lease and receipt responses have no explicit `schema_version`,
`profile_id`/`device_id` are absent from the receipt, and there is no safe
unknown-start lookup. The client binds the fields actually present and rejects
extra/wrong-type JSON. Exact `System.Text.Json`→`JsonUtility` bytes were checked
for the bounded INTERNAL RUNTIME03 fixture, not for every future server shape.
The 72-hour anchor to server-issued start, fixture region, synthetic header and
response format remain provisional. No physical phone, real identity/rewards or
persistent INTERNAL service is accepted by this result.

The separate `ActivityDeliveryLoopbackFixtureTests` class completed its actual
RUNTIME03 EditMode case **1/1 PASS** after the earlier RUNTIME01 compile/restore
failures and RUNTIME02 wire-root rejection (all retained as failed history).
The temporary in-memory server used a captured random loopback port, never
18080. The controller supplied only `DV_ACTIVITY_CLIENT001_ORIGIN` and an exact
fresh `DV_ACTIVITY_CLIENT001_EVIDENCE_ROOT` below the strict
`builds/DV-M2-ACTIVITY-CLIENT001/runtimeNN/wire-attemptNN` namespace. Four
synthetic HTTP requests returned 201/200/200/201; eight raw request/response
files were saved before strict decode. After offline finish and an intentionally
hidden first actual 200 response, journal reopen/retry used the same event ID
and request bytes and received the same receipt bytes. The result was
`pending_review` for `missing_baseline` with XP/Sparks/expedition/accepted-step
deltas all **0**; B received a separate lease while A's acknowledgement stayed
isolated. The previous four pure Editor fixtures remain 14/14 PASS by unchanged
runtime/test pins; they were not rerun for RUNTIME03. This is synthetic HTTP
evidence, not positive measured reward or device acceptance.

`ActivityDeliveryPendingConflictTests` adds one isolated source testcase for a
different negative path: a real pending journal has changed saved request bytes
and a matching stored hash at the **same event ID**, and coordinator sync must
reject its rebuilt-byte mismatch before `FinishAsync` without rewriting the
pending primary or backup. This testcase completed its separate FIX01 EDITOR01
window **1/1 PASS**, with Unity and runner exit 0; the targeted QA closure
confirmed this client-side refusal before transport. The older fake HTTP 409 test does not prove this
case, and the RUNTIME03 identical-byte retry does not prove a server conflict
for a changed payload. UI integration, real accounts, rewards, device steps and
whole M2/T006 acceptance remain OPEN.
