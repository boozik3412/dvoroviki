# CF04: полный canonical producer contract

Текущая версия **r1-wire-1.2.0**, самостоятельный `contract-v1.2.json`, immutable checkpoint `edb9298d12ed6ed7cddf4e46b0cc5cb2609d90c3`, SHA256 `699c112340e790fbf3fa5eb6e971df53fead378b597a91b4f2ef28841eace4dc`.
Consumer entry: `current.json` →file/version/SHA256/checkpoint, `self_contained=true`, `required_extensions=[]`. Producer проверяет hash этого указателя при загрузке. Не нужно самостоятельно накладывать social/feature extensions или угадывать DTO.
Frozen v1/v1.1 сохранены byte-exact. CF01–CF03 payload semantics не меняются. HTTP пути/auth/request прежние; все ранее реализованные social routes включены в единый документ. WS subprotocol `dvoroviki.r1.v1` прежний, поле `contract_version` явно переводится на1.2.0. Старый frame version отклоняется, не принимается молча.

## Два отсутствовавших ответа

`GET /v1/profile/care-state` →`$defs.CareState`: обязательные `revision` integer≥0, `hunger/energy/mood` integer0…100, `bond_state=provisional|bonded`, `redraw_available` boolean. Все поля возвращаются актуальным server profile handler; нет локальных needs-заглушек. Request body отсутствует, query строго пустая.
`POST /v1/nearby/complete` сохраняет `$defs.NearbyCompletion` (`command_id`, `expected_revision`, `participants=2…6`, `outcome=success|incomplete|cancelled`) →`$defs.NearbyResult`: обязательные `revision`, `status=manual_guest_no_progress`, `xp_delta=0`, `sparks_delta=0`, `steps_delta=0`, `season_delta=0`. Client-supplied winner/XP/steps не допускаются. Это квитанция ручного гостевого итога безпрогресса, не доказательство полного nearbydevice-сценария.

## Точные query/path shapes

- `GET /v1/leaderboards?scope=<home|yard|school|district|city|country>&community_id=<UUID-D>` —оба обязательны, `$defs.LeaderboardQuery`, `additionalProperties=false`. Нельзя передавать profile_id, season, category, table, score или cursor. Текущий season/D−1 определяет server; актуальное membership проверяется на каждом запросе. Реальные scoring rules остаютсяpolicy_pending, не вечными fakezero.
- `GET /v1/account/profiles?after=<UUID-D>` —`after` необязателен, exclusive ascendingUUID cursor, до20строк настраницу; это не totalprofilecap. Остальные query запрещены.
- `GET /v1/shared-events?community_id=<UUID-D>` —обязательныйprivatefamily ID/active membership; выдаютсядо100 выбранныхкарточек. Иные query запрещены.
- Все прочие52маршрута используют `$defs.EmptyQuery`: query keys отсутствуют. Каждоеqueryзначение —одна UTF-8/RFC3986 URL-encoded строка; дублиключа отклоняются HTTPслоем, даже если совпадают значения. UUIDпараметрыпути перечислены в`path_parameters` и проверяются strictUUID-D/nonempty. Неизвестныеmethod/path→404.

Каждый route содержит явный `response.$ref`, `query.$ref`, `path_parameters`, `error_response.$ref`, `success_status=200`; GET `request=null`, POST/DELETEимеютtypedrequest. Всеobjects строгие, безextra client fields. Общая точка`WireContract.ValidateHttp` проверяетrequest/queryдоhandler;`ValidateResponse` проверяетуспешныйactualhandleroutputиcommanderrors. Несоответствиеproduceroutput —serverdiagnostic/completion_unknown, не предложениеconsumerвыдуматьDTO. Publichealth/capabilityfactoriesпровереныадреснотестом;WSразличаетMatchReplyиstandaloneErrorдляневалидногоenvelope/rate/session.

## Аудит и evidence

Единый v1.2: **52 routes /93 definitions /237 refs /0 unresolved**, без дублирования extensions. Полный machine-readable crosswalk route→handler/request/query/response/auth —`reports/DV-R1-SERVER/CF04-ROUTE-AUDIT.json`. Проверены все52 template и unknown-query rejection, actual care/nearby/leaderboard query/localities/own receipt/account cursor/recruit gate/revoke ответы; общая response-проверка действует также во всех ранее авторских608 checks.
Последнийпрогон`cf04-checks02.json`: **782/782 PASS**, exit0, warnings0/errors0. Предыдущий607PASS/1FAILсохранён: test ожидал404дляfamilyquery, тогдакакноваястрогая6scopeenumзакономерноотклоняетего400доhandler; assertionуточнёнбезослаблениявалидации.
Этоsource/in-processcontractconformance. **v1.2 HTTP/WS/PG runtime NOT_RUN**: текущийpacketcap8/8исчерпан, expiryнерасширялся. Earlieractual18190/18191evidenceостаетсясвоейверсией;никакихпроцессовна18193этотproducerнеостанавливалинезапускал. Клиентскийcopiedfixture18193—отдельныйкоординаторскийдопуск,неизменениесервера18190.
ПолныйR1/владелец/реальныедети/платежи/пилотнепринимаютсяпотому,чтоконтрактполный. Неактивныеshield2/seasonproposalsостаютсяactive=false.
