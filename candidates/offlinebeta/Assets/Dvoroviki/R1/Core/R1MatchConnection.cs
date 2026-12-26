#nullable enable
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.R1.Content;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json.Linq;

namespace Dvoroviki.R1.Client
{
    public sealed class MatchUpdate
    {
        internal MatchUpdate(long generation, MatchSnapshot? snapshot, MatchReply? reply, string? error)
        { Generation = generation; Snapshot = snapshot; Reply = reply; ErrorCode = error; }
        public long Generation { get; }
        public MatchSnapshot? Snapshot { get; }
        public MatchReply? Reply { get; }
        public string? ErrorCode { get; }
        public MatchNoticeScope? NoticeOrigin { get; private set; }
        internal MatchUpdate WithOrigin(MatchNoticeScope? origin) => new MatchUpdate(Generation, Snapshot, Reply, ErrorCode) { NoticeOrigin = origin };
    }

    /// <summary>One authenticated recipient, one live connection, no local winner/clock authority.</summary>
    public sealed class R1MatchConnection : IDisposable
    {
        private readonly R1HttpApi api;
        private readonly WireCodec codec;
        private readonly R1LocalProfile? storage;
        private readonly string pendingRecord;
        private readonly R1Credentials credentials;
        private readonly ConcurrentQueue<MatchUpdate> updates = new ConcurrentQueue<MatchUpdate>();
        private readonly SemaphoreSlim sendGate = new SemaphoreSlim(1, 1);
        private readonly SemaphoreSlim lifecycleGate = new SemaphoreSlim(1, 1);
#if UNITY_EDITOR || (UNITY_STANDALONE_WIN && DV_R1_INTERNAL_FIXTURE)
        private Func<byte[], CancellationToken, Task>? controlledSend;
#endif
        private ClientWebSocket? socket;
        private CancellationTokenSource? lifetime;
        private Task? receiver;
        private byte[]? pendingCommand;
        private string? pendingId;
        private MatchNoticeScope? pendingNotice;
        public string ProfileKey => credentials.ProfileKey;
        public string? PendingCommandId => pendingId;
        public string? LastIssuedCommandId { get; private set; }
        public string? LastCompletedCommandId { get; private set; }
        public string? LastCompletedErrorCode { get; private set; }
        private long generation;
        private bool disposed;
        private bool freshSnapshot;
        public R1MatchConnection(R1HttpApi api, WireCodec codec, R1Credentials credentials, MatchReference match, R1LocalProfile? storage = null)
        {
            this.api = api; this.codec = codec; this.credentials = credentials;
            credentials.ValidateAudience(api.Endpoint, api.InternalFixture);
            Projection = new R1MatchProjection(match.match_id, match.seat, 0);
            this.storage = storage; pendingRecord = "match-command-c03-" + match.match_id;
            if (storage != null)
            {
                if (storage.ProfileKey != credentials.ProfileKey) throw new R1ApiException("forbidden", 403);
                JObject? record = storage.ReadFeatureRecord(pendingRecord);
                if (record != null)
                {
                    if (record["schema"]?.Value<int>() != 1 || record["match_id"]?.Value<string>() != match.match_id ||
                        record["profile_key"]?.Value<string>() != credentials.ProfileKey) throw new InvalidDataException("Pending match binding/version retained.");
                    if (record["state"]?.Value<string>() == "pending")
                    {
                        pendingCommand = Convert.FromBase64String(record["request"]!.Value<string>()!);
                        codec.ValidatePendingRequest<MatchCommand>(pendingCommand);
                        JObject request = JObject.Parse(new UTF8Encoding(false, true).GetString(pendingCommand));
                        pendingId = record["command_id"]!.Value<string>()!;
                        pendingNotice = record["notice_origin"]?.ToObject<MatchNoticeScope>();
                        if (pendingNotice != null && (pendingNotice.ProfileKey != credentials.ProfileKey || pendingNotice.MatchId != match.match_id || pendingNotice.CommandId != pendingId)) throw new InvalidDataException("Pending notice origin binding mismatch; bytes retained.");
                        if (request["match_id"]?.Value<string>() != match.match_id || request["command_id"]?.Value<string>() != pendingId)
                            throw new InvalidDataException("Exact pending match request scope mismatch.");
                    }
                    else if (record["state"]?.Value<string>() != "acknowledged") throw new InvalidDataException("Unknown match queue state retained.");
                }
            }
        }
        public R1MatchProjection Projection { get; }
        public bool Connected => socket?.State == WebSocketState.Open;
        public bool CommandPending => pendingCommand != null;
        public bool HasFreshSnapshot => freshSnapshot;

        public async Task ConnectAsync(CancellationToken cancel)
        {
            api.Channel?.CheckSend(api.Endpoint,"/v1/ws",credentials);
            if(pendingCommand!=null)api.Channel?.Stage("/v1/ws",pendingCommand,credentials,false); // Before connect-ticket or socket effects.
            await lifecycleGate.WaitAsync(cancel).ConfigureAwait(false);
            try
            {
                if (disposed) throw new ObjectDisposedException(nameof(R1MatchConnection));
                await StopSocketAsync().ConfigureAwait(false);
                long activeGeneration = Interlocked.Increment(ref generation);
                Projection.RebindGeneration(activeGeneration);
                freshSnapshot = false;
                while (updates.TryDequeue(out _)) { }
                ConnectTicket ticket = await api.PostAsync<Empty, ConnectTicket>("/v1/matches/" + Projection.MatchId + "/connect-ticket", new Empty(), credentials, cancel).ConfigureAwait(false);
                if (ticket.match_id != Projection.MatchId || ticket.protocol != "dvoroviki.r1.v1") throw new R1ApiException("protocol_error", 0);
                lifetime = api.Channel?.Operation(cancel,credentials) ?? CancellationTokenSource.CreateLinkedTokenSource(cancel);
                var client = new ClientWebSocket(); socket = client;
                if(api.Channel!=null)lifetime.Token.Register(()=>client.Abort());
                client.Options.AddSubProtocol("dvoroviki.r1.v1");
                client.Options.KeepAliveInterval = TimeSpan.FromSeconds(5);
                if (api.InternalFixture) client.Options.Proxy = null;
                var address = new UriBuilder(api.Endpoint) { Scheme = api.Endpoint.Scheme == "https" ? "wss" : "ws", Path = "/v1/ws", Query = string.Empty };
                using (var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token))
                {
                    connectTimeout.CancelAfter(TimeSpan.FromSeconds(8));
                    api.Channel?.CheckSend(api.Endpoint,"/v1/ws",credentials);
                    if(api.Channel!=null && address.Uri.AbsoluteUri!=Dvoroviki.R1.InternalChannel01.InternalChannelContractV1.WsUri)throw new InvalidDataException("Channel WS origin mismatch.");
                    await client.ConnectAsync(address.Uri, connectTimeout.Token).ConfigureAwait(false);
                    api.Channel?.CheckSend(api.Endpoint,"/v1/ws",credentials);
                    byte[] connect = codec.Encode(new ConnectFrame { connect_ticket = ticket.connect_ticket });
                    await client.SendAsync(new ArraySegment<byte>(connect), WebSocketMessageType.Text, true, connectTimeout.Token).ConfigureAwait(false);
                }
                receiver = ReceiveAsync(client, activeGeneration, lifetime.Token);
                // Same command identity and exact bytes after loss, not a new move at a guessed revision.
                if (pendingCommand != null) await SendBytesAsync(pendingCommand, lifetime.Token).ConfigureAwait(false);
            }
            finally { lifecycleGate.Release(); }
        }

        public async Task SendActionAsync(string action, IMatchPayload payload, CancellationToken cancel, MatchNoticeScope? noticeOrigin = null)
        {
            api.Channel?.CheckSend(api.Endpoint,"/v1/ws",credentials);
            await sendGate.WaitAsync(cancel).ConfigureAwait(false);
            try
            {
                if (pendingCommand != null) throw new InvalidOperationException("Сначала дождись подтверждения предыдущего действия.");
                if (!freshSnapshot) throw new InvalidOperationException("Ожидаем новый снимок матча после подключения.");
                MatchSnapshot current = Projection.Current ?? throw new InvalidOperationException("Ожидаем состояние матча от сервера.");
                if (Projection.IsTerminal) throw new InvalidOperationException("Матч уже завершён.");
                var command = new MatchCommand { match_id = Projection.MatchId, command_id = Guid.NewGuid().ToString("D"),
                    expected_revision = current.revision, action = action, payload = payload };
                byte[] bytes = codec.Encode(command);
                if (noticeOrigin != null && (noticeOrigin.ProfileKey != credentials.ProfileKey || noticeOrigin.MatchId != Projection.MatchId || noticeOrigin.Operation <= 0 || string.IsNullOrWhiteSpace(noticeOrigin.ContextId))) throw new InvalidDataException("Notice origin must belong to this exact match/profile.");
                pendingNotice = noticeOrigin?.BindCommand(command.command_id); LastIssuedCommandId = command.command_id;
                pendingCommand = bytes; pendingId = command.command_id;
                PersistPending("pending", null); // Durable exact bytes before the first socket send.
                await SendBytesAsync(bytes, cancel).ConfigureAwait(false);
            }
            finally { sendGate.Release(); }
        }
        private async Task SendBytesAsync(byte[] bytes, CancellationToken cancel)
        {
            api.Channel?.CheckSend(api.Endpoint,"/v1/ws",credentials);
            api.Channel?.Stage("/v1/ws",bytes,credentials,false);
            using var deadline=api.Channel?.Operation(cancel,credentials);cancel=deadline?.Token??cancel;
#if UNITY_EDITOR || (UNITY_STANDALONE_WIN && DV_R1_INTERNAL_FIXTURE)
            if (controlledSend != null)
            {
                if (!api.InternalFixture || api.Endpoint.Port != 18208) throw new InvalidOperationException("Only the owned C06 synthetic callback transport.");
                await controlledSend(bytes,cancel).ConfigureAwait(false);return;
            }
#endif
            ClientWebSocket client = socket ?? throw new R1ApiException("network_unavailable", 0);
            if (client.State != WebSocketState.Open) throw new R1ApiException("network_unavailable", 0);
            await client.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, cancel).ConfigureAwait(false);
        }

        /// <summary>Call on the UI thread; network tasks never modify GameObjects.</summary>
        public bool TryTake(out MatchUpdate? update)
        {
            while (updates.TryDequeue(out MatchUpdate? next))
            {
                if (next == null) continue;
                if (next.Generation != generation) continue;
                if (next.Snapshot != null && (next.Snapshot.match_id != Projection.MatchId || next.Snapshot.self_seat != Projection.SelfSeat)) continue;
                bool acknowledged = next.Reply != null && next.Reply.command_id == pendingId;
                MatchNoticeScope? origin = acknowledged ? pendingNotice : null;
                if (acknowledged) { PersistPending("acknowledged", next.Reply); LastCompletedCommandId = pendingId; LastCompletedErrorCode = next.ErrorCode ?? next.Reply!.error?.code ?? ""; pendingCommand = null; pendingId = null; pendingNotice = null; }
                if (next.Snapshot != null && !Projection.Apply(next.Generation, next.Snapshot))
                {
                    if (acknowledged) { update = new MatchUpdate(next.Generation, null, next.Reply, next.ErrorCode).WithOrigin(origin); return true; }
                    continue;
                }
                if (next.Snapshot != null) freshSnapshot = true;
                if (next.ErrorCode == "protocol_error" || next.ErrorCode == "network_unavailable") freshSnapshot = false;
                update = next.WithOrigin(origin); return true;
            }
            update = null; return false;
        }

        private async Task ReceiveAsync(ClientWebSocket client, long activeGeneration, CancellationToken cancel)
        {
            try
            {
                byte[] buffer = new byte[4096];
                while (!cancel.IsCancellationRequested && client.State == WebSocketState.Open)
                {
                    using (var frame = new MemoryStream())
                    {
                        WebSocketReceiveResult received;
                        do
                        {
                            received = await client.ReceiveAsync(new ArraySegment<byte>(buffer), cancel).ConfigureAwait(false);
                            if (received.MessageType == WebSocketMessageType.Close) { Queue(new MatchUpdate(activeGeneration, null, null, "network_unavailable")); return; }
                            if (received.MessageType != WebSocketMessageType.Text || frame.Length + received.Count > 16384) throw new InvalidDataException("Invalid bounded WS frame.");
                            frame.Write(buffer, 0, received.Count);
                        } while (!received.EndOfMessage);
                        byte[] bytes = frame.ToArray();
                        string? type = StrictContentJson.Object(new UTF8Encoding(false, true).GetString(bytes))["type"]?.Value<string>();
                        if (type == "snapshot") Queue(new MatchUpdate(activeGeneration, codec.Decode<MatchSnapshot>(bytes), null, null));
                        else if (type == "ack" || type == "error")
                        {
                            MatchReply reply = codec.Decode<MatchReply>(bytes);
                            Queue(new MatchUpdate(activeGeneration, reply.snapshot, reply, reply.error == null ? null : codec.KnownErrorCode(reply.error.code)));
                        }
                        else if (type == null)
                        {
                            Dvoroviki.R1.Wire.Error error = codec.Decode<Dvoroviki.R1.Wire.Error>(bytes);
                            Queue(new MatchUpdate(activeGeneration, error.snapshot, null, codec.KnownErrorCode(error.code)));
                            client.Abort(); return;
                        }
                        else throw new InvalidDataException("Unknown WS frame type.");
                    }
                }
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested) { return; }
            catch (WebSocketException) { Queue(new MatchUpdate(activeGeneration, null, null, "network_unavailable")); }
            catch (Exception error) when (error is InvalidDataException || error is Newtonsoft.Json.JsonException || error is DecoderFallbackException)
            { Queue(new MatchUpdate(activeGeneration, null, null, "protocol_error")); client.Abort(); }
        }
        private void PersistPending(string state, MatchReply? reply)
        {
            if (storage == null || pendingCommand == null || pendingId == null) return;
            storage.WriteFeatureRecord(pendingRecord, new JObject { ["schema"] = 1, ["profile_key"] = credentials.ProfileKey,
                ["match_id"] = Projection.MatchId, ["command_id"] = pendingId, ["state"] = state,
                ["request"] = Convert.ToBase64String(pendingCommand), ["accepted"] = reply?.accepted,
                ["notice_origin"] = pendingNotice == null ? null : JObject.FromObject(pendingNotice),
                ["error_code"] = reply?.error?.code });
        }
        private void Queue(MatchUpdate update)
        {
            if (updates.Count >= 256)
            {
                socket?.Abort();
                while (updates.TryDequeue(out _)) { }
                updates.Enqueue(new MatchUpdate(update.Generation, null, null, "protocol_error"));
                return;
            }
            updates.Enqueue(update);
        }
        public async Task DisconnectAsync()
        {
            await lifecycleGate.WaitAsync().ConfigureAwait(false);
            try { await StopSocketAsync().ConfigureAwait(false); }
            finally { lifecycleGate.Release(); }
        }
        private async Task StopSocketAsync()
        {
            lifetime?.Cancel(); socket?.Abort();
            if (receiver != null) await receiver.ConfigureAwait(false);
            socket?.Dispose(); socket = null; receiver = null; lifetime?.Dispose(); lifetime = null;
        }
        public void Dispose()
        {
            disposed = true; lifetime?.Cancel(); socket?.Abort();
            // Async owner calls DisconnectAsync before disposing credentials/profile state.
        }
    }
}
