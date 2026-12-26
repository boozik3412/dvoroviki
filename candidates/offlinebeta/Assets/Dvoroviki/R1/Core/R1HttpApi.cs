#nullable enable
using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Dvoroviki.R1.Wire;
using Dvoroviki.R1.InternalChannel01;

namespace Dvoroviki.R1.Client
{
    public sealed class R1Credentials : IDisposable
    {
        private string bearer;
        private readonly Uri origin;
        private R1Credentials(Session session, DateTimeOffset expires, Uri origin)
        { bearer = session.access_token; ProfileKey = session.profile_key ?? string.Empty; Purpose = session.purpose; Expires = expires; FixtureOnly = session.fixture_only; AgePolicyState = session.age_policy_state; this.origin = origin; }
        public string ProfileKey { get; }
        public string Purpose { get; }
        public DateTimeOffset Expires { get; }
        public bool FixtureOnly { get; }
        public string AgePolicyState { get; }
        internal string Bearer
        {
            get
            {
                if (bearer.Length == 0) throw new ObjectDisposedException(nameof(R1Credentials));
                if (DateTimeOffset.UtcNow >= Expires) throw new R1ApiException("session_expired", 401);
                return bearer;
            }
        }
        public static R1Credentials FromSession(Session session, Uri? sourceEndpoint = null)
        {
            if (string.IsNullOrWhiteSpace(session.access_token) || session.access_token.Length > 128 || session.access_token.Any(char.IsControl) ||
                session.token_type != "Bearer" || session.purpose != "profile_login" && session.purpose != "account_manage" ||
                !DateTimeOffset.TryParse(session.expires_utc, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset expires) ||
                session.purpose == "profile_login" && !Guid.TryParseExact(session.profile_key, "D", out _))
                throw new InvalidDataException("Invalid session authority; credential values are not logged.");
            if (sourceEndpoint == null && !session.fixture_only) throw new ArgumentException("Production credentials require their verified HTTPS origin.");
            return new R1Credentials(session, expires, sourceEndpoint ?? new Uri("http://127.0.0.1:18190"));
        }
        internal void ValidateAudience(Uri endpoint, bool fixture)
        {
            if (fixture != FixtureOnly || origin.Scheme != endpoint.Scheme || origin.Port != endpoint.Port ||
                !string.Equals(origin.DnsSafeHost, endpoint.DnsSafeHost, StringComparison.OrdinalIgnoreCase)) throw new R1ApiException("forbidden", 403);
        }
        public void Dispose() => bearer = string.Empty;
        public override string ToString() => "R1Credentials(redacted)";
    }
    public sealed class R1ApiException : IOException
    {
        public R1ApiException(string code, int httpStatus, long? revision = null, MatchSnapshot? snapshot = null) : base(UserMessage(code))
        { Code = code; HttpStatus = httpStatus; CurrentRevision = revision; AuthorizedSnapshot = snapshot; }
        public string Code { get; }
        public int HttpStatus { get; }
        public long? CurrentRevision { get; }
        public MatchSnapshot? AuthorizedSnapshot { get; }
        public static string UserMessage(string code) => code switch
        {
            "channel_inactive" or "operator_binding_mismatch" => "Внутренний канал не подготовлен оператором. Локальные занятия доступны.",
            "channel_expired" => "Допуск внутреннего канала закончился. Очередь сохранена; можно продолжить без сети.",
            "channel_binding_mismatch" or "profile_mismatch" or "replay_binding_missing" => "Канал или профиль не совпадает с сохранённым. Исходная очередь не перенесена.",
            "session_denied" => "Вход этого внутреннего канала не подтверждён. Возрастные и реальные аккаунтные права не добавлены.",
            "session_expired" or "session_revoked" => "Сессия закончилась. Подключись снова — локальный прогресс сохранён.",
            "credential_invalid" or "challenge_invalid" => "Не удалось подтвердить вход с этого устройства. Можно повторить подключение.",
            "reauthentication_required" => "Для этого действия нужно ещё раз подтвердить вход.",
            "policy_required" => "Правила этой функции ещё ожидают утверждения. Другие занятия доступны.",
            "age_policy_required" => "Для этого канала ещё не подключён необходимый допуск.",
            "provider_unavailable" => "Этот сервис пока не подключён. Покупка или восстановление не выполнены.",
            "stale_revision" => "Состояние уже изменилось. Загружаем подтверждённую версию.",
            "duplicate_payload" => "Повтор действия отличается от исходного. Сохранённый результат не изменён.",
            "program_required" => "Сначала подтверди сборку робота и две карточки.",
            "program_frozen" => "Готовность уже подтверждена: программу этого боя менять нельзя.",
            "blueprint_hash_mismatch" or "program_invalid" => "Сборку не удалось подтвердить. Проверь модули и порядок двух карточек.",
            "bound_squad_busy" => "Состав закреплён за начатым делом. Сначала заверши его.",
            "bound_squad_changed" => "Состав изменился. Сохранённый результат не переносится другим героям.",
            "hero_unlock_required" or "hero_locked" => "Для нового героя нужны уровень и содержательные дни. Условия показаны в команде.",
            "activity_in_progress" => "Экипировка закреплена за начатой прогулкой или делом. Сначала заверши его.",
            "insufficient_sparks" => "Пока не хватает заработанных Искр. Цена и кошелёк подтверждаются сервером.",
            "item_not_owned" or "hero_not_owned" => "Предмет или герой не принадлежит этому профилю.",
            "placement_incompatible" => "Этот предмет предназначен для другого места.",
            "equipment_slot_incompatible" => "Для этого слота нужен подходящий собственный модуль или талисман.",
            "node_not_open" => "Сначала открой доступный узел экспедиции.",
            "node_already_resolved" => "Находка уже сохранена. Событие можно перечитать без новой выдачи.",
            "expedition_feature_unavailable" => "Нужна совместимая E02-версия сервера. Сохранения и очередь остаются на месте.",
            "wrong_turn" => "Сейчас ход другого участника.",
            "occupied" => "Эта клетка уже занята. Выбери пустую.",
            "invalid_role" => "Сейчас у тебя другая роль. Дождись своего действия.",
            "rate_limited" => "Слишком много действий подряд. Немного подожди.",
            "ticket_expired" => "Время задания закончилось. Локальное решение сохранено; для нового начала нужен новый допуск.",
            "content_unavailable" => "Материал пока недоступен. Выбери другое занятие.",
            "capability_unavailable" => "Измерение шагов сейчас недоступно. Введённые вручную шаги не засчитываются.",
            "upgrade_required" or "protocol_error" => "Нужна совместимая версия приложения. Очередь и сохранения не удалены.",
            "network_unavailable" or "network_timeout" => "Связь прервалась. Подтверждённые результаты и очередь сохранены.",
            "forbidden" => "Это действие недоступно текущему профилю.",
            "invite_invalid" => "Приглашение больше не действует или не подходит этому профилю.",
            "already_in_match" => "Сначала вернись в текущую игру или заверши её.",
            "room_unavailable" => "Комната по этому коду недоступна или не подходит выбранной игре. Проверь код, режим и число участников.",
            "rules_version_unsupported" => "Правила этой игры отличаются. Нужна совместимая версия приложения.",
            "page_sequence_incomplete" => "Сначала пройди все страницы этой подачи истории. Перечитывание доступно.",
            "answer_incorrect" => "Давай вспомним историю: посмотри объяснение и попробуй ответить снова.",
            "migration_conflict" => "Этот локальный профиль уже связан с другим сохранением. Исходные данные не изменены.",
            _ => "Не удалось выполнить действие. Прогресс сохранён; можно вернуться или повторить."
        };
    }
    public sealed class R1HttpApi : IDisposable
    {
        private readonly HttpClient client;
        private readonly WireCodec codec;
        private readonly ControlledResponseLossHandler responseLoss;
        public bool ControlledLossInjected => responseLoss.LossInjected;
        public void ArmOneCompletionResponseLoss() { if(Channel!=null)throw new ChannelFault("policy_required");responseLoss.ArmOneCompletionLoss(); }
        public bool ControlledE02LossInjected => responseLoss.E02LossInjected;
        public void ArmOneE02MutationResponseLoss() { if(Channel!=null)throw new ChannelFault("policy_required");responseLoss.ArmOneE02Loss(); }
        public bool ControlledJoinLossInjected => responseLoss.JoinLossInjected;
        public void ArmOneMatchJoinResponseLoss() { if(Channel!=null)throw new ChannelFault("policy_required");responseLoss.ArmOneJoinLoss(); }
        public Uri Endpoint { get; }
        public bool InternalFixture { get; }
        public InternalChannelLease? Channel { get; }
        public void ValidateChannelMutation(R1Credentials? value) { if(Channel!=null) { Channel.CheckOperator(); if(value!=null)Channel.CheckBoundProfile(value.ProfileKey); } }
        public void StageChannelRequest(string path,byte[] bytes,R1Credentials value,bool allowNew) => Channel?.Stage(path,bytes,value,allowNew);
        public R1HttpApi(Uri endpoint, bool internalFixture, WireCodec codec, HttpMessageHandler? handler = null, InternalChannelLease? channel = null)
        {
            if (!endpoint.IsAbsoluteUri || endpoint.UserInfo.Length != 0 || endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0 || endpoint.AbsolutePath != "/" ||
                (internalFixture ? endpoint.Scheme != "http" || endpoint.Host != "127.0.0.1" || endpoint.Port != 18190 && endpoint.Port != 18200 && endpoint.Port != 18208 && endpoint.Port != 18314 : endpoint.Scheme != "https"))
                throw new ArgumentException("HTTPS required outside the explicit owned localhost18190/18200/18208 fixture.");
            Channel = channel;
            if(channel!=null) { InternalChannelContractV1.ValidateOrigin(endpoint.AbsoluteUri); if(!internalFixture)throw new ChannelFault("endpoint_denied");
#if !UNITY_EDITOR
                if(handler!=null)throw new ChannelFault("transport_handler_denied");
#endif
            }
            Endpoint = endpoint; InternalFixture = internalFixture; this.codec = codec ?? throw new ArgumentNullException(nameof(codec));
            handler ??= new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = !internalFixture };
            responseLoss = new ControlledResponseLossHandler(internalFixture && channel == null, handler);
            client = new HttpClient(responseLoss, true) { Timeout = TimeSpan.FromSeconds(15) };
        }
        public async Task<ProfileState> GetProfileAsync(R1Credentials credentials, CancellationToken cancel)
        {
            ProfileState profile = await GetAsync<ProfileState>("/v1/profile", credentials, cancel).ConfigureAwait(false);
            if (profile.profile_key != credentials.ProfileKey) throw new R1ApiException("protocol_error", 0);
            return profile;
        }
        public Task<TReply> GetAsync<TReply>(string path, R1Credentials? credentials, CancellationToken cancel) where TReply : class =>
            SendAsync<TReply>(HttpMethod.Get, path, null, null, credentials, cancel);
        public Task<TReply> PostAsync<TRequest, TReply>(string path, TRequest body, R1Credentials? credentials, CancellationToken cancel)
            where TRequest : class where TReply : class
        { byte[] bytes=codec.Encode(body); if(credentials!=null)Channel?.Stage(path,bytes,credentials,true); return SendAsync<TReply>(HttpMethod.Post,path,bytes,typeof(TRequest).Name,credentials,cancel); }
        public Task<TReply> DeleteAsync<TReply>(string path, R1Credentials credentials, CancellationToken cancel) where TReply : class =>
            SendAsync<TReply>(HttpMethod.Delete, path, codec.Encode(new Empty()), nameof(Empty), credentials, cancel);
        public Task<TReply> ReplayAsync<TRequest, TReply>(string path, byte[] exactRequest, R1Credentials credentials, CancellationToken cancel)
            where TRequest : class where TReply : class
        {
            byte[] immutable = (byte[])exactRequest.Clone();
            codec.ValidatePendingRequest<TRequest>(immutable);
            Channel?.Stage(path,immutable,credentials,false);
            return SendAsync<TReply>(HttpMethod.Post, path, immutable, typeof(TRequest).Name, credentials, cancel);
        }
        public async Task<R1Credentials> AuthenticateAsync(IDeviceProof device, string? profileKey, string purpose, CancellationToken cancel)
        {
            if(Channel!=null && purpose!="profile_login")throw new ChannelFault("session_denied");
            if (purpose != "profile_login" && purpose != "account_manage") throw new ArgumentException("Unknown proof purpose.");
            byte[] random = new byte[32]; using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(random);
            string nonce = Convert.ToBase64String(random);
            Challenge challenge = await PostAsync<ChallengeRequest, Challenge>("/v1/auth/challenges", new ChallengeRequest
            { public_key_spki_base64 = device.PublicKeySpkiBase64, client_nonce = nonce, purpose = purpose, profile_key = profileKey }, null, cancel).ConfigureAwait(false);
            if (challenge.client_nonce != nonce || challenge.algorithm != "ES256-SPKI-P1363") throw new R1ApiException("protocol_error", 0);
            cancel.ThrowIfCancellationRequested();
            Session session = await PostAsync<SessionRequest, Session>("/v1/auth/sessions", new SessionRequest
            { challenge_id = challenge.challenge_id, signature_base64 = device.Sign(challenge.signing_text) }, null, cancel).ConfigureAwait(false);
            if (session.purpose != purpose || profileKey != null && session.profile_key != profileKey || InternalFixture && !session.fixture_only)
                throw new R1ApiException("protocol_error", 0);
            R1Credentials result=R1Credentials.FromSession(session,Endpoint);
            try { Channel?.ValidateSession(result);return result; } catch { result.Dispose();throw; }
        }
        private async Task<TReply> SendAsync<TReply>(HttpMethod method, string path, byte[]? bytes, string? requestType, R1Credentials? credentials, CancellationToken cancel) where TReply : class
        {
#if DV_OFFLINE_NARROW_BETA
            return await Task.FromException<TReply>(new R1ApiException("channel_disabled", 503)).ConfigureAwait(false);
#else
            Channel?.CheckSend(Endpoint,path,credentials);
            using var deadline=Channel?.Operation(cancel,credentials);cancel=deadline?.Token??cancel;
            string authority = codec.ValidateRoute(method.Method, path, requestType, typeof(TReply).Name);
            using (var request = new HttpRequestMessage(method, new Uri(Endpoint, path)))
            {
                if (authority == "profile_session" || authority == "account_manage_recent")
                {
                    string required = authority == "profile_session" ? "profile_login" : "account_manage";
                    if (credentials == null || credentials.Purpose != required) throw new R1ApiException("reauthentication_required", 401);
                    credentials.ValidateAudience(Endpoint, InternalFixture);
                    // Per-request header, never DefaultRequestHeaders or a URL parameter.
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credentials.Bearer);
                }
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                if (bytes != null) { request.Content = new ByteArrayContent(bytes); request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json"); }
                try
                {
                    using (HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false))
                    {
                        byte[] reply = await BoundedBody(response, cancel).ConfigureAwait(false);
                        if (!response.IsSuccessStatusCode)
                        {
                            Dvoroviki.R1.Wire.Error error = codec.Decode<Dvoroviki.R1.Wire.Error>(reply);
                            throw new R1ApiException(codec.KnownErrorCode(error.code), (int)response.StatusCode, error.current_revision, error.snapshot);
                        }
                        TReply result=codec.Decode<TReply>(reply);Channel?.CheckSend(Endpoint,path,credentials);return result;
                    }
                }
                catch (HttpRequestException) { throw new R1ApiException("network_unavailable", 0); }
                catch (TaskCanceledException) when (!cancel.IsCancellationRequested) { throw new R1ApiException("network_timeout", 0); }
                catch (Newtonsoft.Json.JsonException) { throw new R1ApiException("protocol_error", 0); }
                catch (InvalidDataException) { throw new R1ApiException("protocol_error", 0); }
            }
#endif
        }
        private static async Task<byte[]> BoundedBody(HttpResponseMessage response, CancellationToken cancel)
        {
            const int limit = 2 * 1024 * 1024;
            if (response.Content.Headers.ContentLength > limit) throw new InvalidDataException("Oversized HTTP reply.");
            using (Stream input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
            using (var output = new MemoryStream())
            {
                byte[] block = new byte[8192]; int count;
                while ((count = await input.ReadAsync(block, 0, block.Length, cancel).ConfigureAwait(false)) != 0)
                {
                    if (output.Length + count > limit) throw new InvalidDataException("Oversized HTTP reply.");
                    output.Write(block, 0, count);
                }
                return output.ToArray();
            }
        }
        public void Dispose() { Channel?.Dispose();client.Dispose(); }
    }
}
