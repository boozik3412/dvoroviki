# R1 wire checkpoint — r1-wire-1.0.0

Владелец server/R1; source contract, не runtime/production acceptance. Machine-readable exact request/response schemas и HTTP/WS routes — contract-v1.json. Existing GDD/DEC031 и выбранная chalk-duel-0.1.0 сохраняются. Public/internal fixture endpoint только127.0.0.1:18190; real hosting/TLS/provider/channel/age flows требуют отдельного принятого решения.

## Клиентский старт

1. Генерировать/хранить ключ устройства на стороне клиента. POST /v1/auth/challenges с SPKI DER public key Base64, nonce, purpose=profile_login и optional private profile_key. Подписать возвращённый signing_text ECDSA P256/SHA256, signature64bytes IEEE-P1363; POST /v1/auth/sessions. Это device possession, не возраст/личность. Первый валидный вход создаёт первый локальный профиль без родительского кабинета. Для account-manage/recovery/deletion нужен отдельный свежий proof; семейное членство не даёт чужие права.
2. Все игровые HTTP requests: Authorization: Bearer <opaque token>; subject/profile берутся только из session. Никаких X-Profile headers/profile_id в payload/назначаемого клиентом XP. Session и credential material не логировать. Session expiry/revocation/deletion проверяются сервером. Shared-device A/B изолированы, выбор другого profile_key входит в подписанный challenge.
3. GET /v1/profile и /v1/capabilities. Policy_required/age_policy_required/provider_unavailable — честные закрытые gates, не fallback на synthetic authority. INTERNAL fixtures используют только подписанные синтетические identities; unknown-age production не разрешается автоматически.

## Сеть

POST /v1/matches отдаёт match_id/seat/revision; human Chalk seat2 и Varezhka2–4. Без скрытого бота. POST /matches/{id}/connect-ticket, затем WS /v1/ws с subprotocol dvoroviki.r1.v1; в течение5s первый connect frame с одноразовым ticket. Токен не в URL. Server sends recipient-filtered snapshot; commands contain command_id/expected_revision/action/typed payload. Identical replay returns prior reply; altered payload same id rejects; stale revision returns authorized current state. Unknown request fields/reward/winner/board injection reject. Limit20inputs/s,16KiB/frame.

Chalk:5×5/four-or-more,60s each/no increment; server clock expires before accepting move. Disconnect grace15s, clocks continue. One absent loses only if opponent connected; both absent at resolution =>interrupted/no reward. Saved terminal dominates later events; repeat result never settles twice. Versioned pure domain.ChalkDuel is reused, training bot never called for a human opponent.

Varezhka:3×30s rounds/6steps, role rotation executor i%N /observer(i+1)%N. Only observer sees current private_clue; executor chooses left/center/right; others support. Only server validates progress/contribution. Disconnect role transfer10s; fewer than2connected =>interrupted/no reward. Numeric coop rewards remain policy-gated, historical50/30 are NOT adopted. Nearby2–6 guests remain no-XP/no-steps/manual-story only.

## Progress/social/privacy

All mutations have UUID command_id and expected_revision; completion has event_id + issued ticket/lease. Day/versions/squad bound by server. Durable receipt/outbox/profile/quota changes atomic; duplicate ticket/source/match and overlaps survive changed event_id/restart. Care XP0; arena loss/draw XP0; winning values/scores/unlock thresholds unconfigured until explicit owner policy. Production gates stay distinct from labelled fixture values. Split100/80-20/80-10-10 and meaningful-day semantics preserved by domain rules.

Six scopes home/yard/school/district/city/country; independent scope/community/28day-season aliases/common avatars, public cohort20/closed3/round10/daily delayed views. No invented rows/profile_id/cross-table identity. Membership/invite/block/report/revoke checked on commands and recipient reads; family organizer has no cross-profile mutation authority. Purchases/restore/refund affect cosmetic/story entitlements only, never power/XP; no live-payment claim from fixture provider.

## Compatibility/checkpoint use

Requests strict v1 schema; clients tolerate additive optional response fields and retain offline queues on unknown major upgrade_required. HTTP successful payloads follow the route response schema directly; errors share Error(code,message_key,retryable,request_id). Null optional snapshot sections may be omitted. Revisions never come from local board merges. Raw sensor checkpoints are not proof of human identity/age. Command/result/cache must remain bound to selected profile on logout/switch/recovery.

Only contract checkpoint is frozen here; runnable implementation/evidence follows in this same block without ACK. Pending product choices are listed in contract policy_gates and are not silently resolved. Minor-compatible optional additions may follow; breaking semantics require a new contract major and explicit integration.
