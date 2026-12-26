# CF01–CF03: canonical producer resolution

Новая версия: `r1-wire-1.1.0`, самостоятельная схема `contract-v1.1.json`.
Contract commit: `6b217d6951536dff25c9e94ab00523bb80d84100`.
Contract tree: `6133bee9e6ebed2861e3be330565d9dd642aa08f`.
SHA256 файла: `f456d7ef1aac377d3b633742ea08952cf8bf2b7095bcf8dba14a46d99483cf7d`.
Это очередной ранний контрактный checkpoint, не завершение всего DV-R1-SERVER.

## Совместимость

Frozen `contract-v1.json` и checkpoint `78c218fcb835f75f788a2da76b75c6e034f0f749` не изменены; SHA256 прежний `b30088be2e74342ddeec7264512953bb0758170936380130a1ea25287ceae839`.
HTTP пути, challenge/signature, account/profile scope, UUID идентичности, квитанции и ревизии сохранены.
Активный producer загружает самостоятельный v1.1; клиент должен проверить `/v1/capabilities.contract_version` и посылать `contract_version=r1-wire-1.1.0` в WS. Subprotocol остаётся `dvoroviki.r1.v1` (семейство протокола), connect ticket — только первым frame, не URL.
`selected_option_id` больше не является ответом последовательности; старый story answer без страниц не считается полным завершением v1.1. Это явная миграция клиента, не молчаливое принятие старого недоопределённого ответа.
Маршрут принимает основной `{commands:["D","R",...]}` либо прежний `{path:[{row,column},...]}` с начальной клеткой; энергетическая сеть — `{edges:[["A","B"],...]}` либо прежний `selected_edges`. В обоих случаях проверяется само решение, а не совпадение с автором.
Неиспользуемые подготовительные `content-answers-v1.json` / `features-v1.json`, если видны в рабочей папке, не являются отдельными consumer contracts: v1.1 самодостаточен и их не загружает.

## CF01: порядок карточек

`Completion.answer = {"order":["card-id-1","card-id-2",...]}`; тип `$defs.SequenceAnswer`.
Полная перестановка ровно всех `definition.cards[].id`, без дублей/чужих/пропусков. Для каждой пары `precedence=[a,b]` индекс a строго меньше b. Принимается любой допустимый топологический порядок, в том числе отличный от `author_solution`. Произвольная строка с закодированным JSON и несуществующий option_id не поддерживаются.
Авторский тип называется `lyuma_sequence`; 12 задач этого типа загружены из frozen каталога, не из раннего example-only набора.

## CF02: страницы истории

`Completion.answer = {"answer_id":"A","presented_page_ids":["page-01","page-02",...]}`; тип `$defs.StoryAnswer`.
Ticket фиксирует story family, content version и выбранную подачу (`presentation=7_9|10_12`, при отсутствии — 10_12), её snapshot и порядок `pages[].order`.
Клиент передаёт IDs страниц в порядке первого последовательного показа до последней. Перечитывание не добавляет второй такой же ID. Сервер требует точного равенства полной последовательности IDs snapshot: пропуск, дубль, перестановка, чужая страница или страницы другой подачи отклоняются `page_sequence_incomplete`; отсутствующее обязательное поле — `invalid_schema`.
После этого проверяется фактологический `answer_id`; неправильный ответ — `answer_incorrect`, ticket не расходуется и допускает исправление с новым command_id. Полный replay одного command_id возвращает исходный ответ, изменение payload того же ID — `duplicate_payload`.
Это проверка полноты клиентского заявления о показанных страницах. Она НЕ доказывает фактическое чтение, понимание, скорость, присутствие взрослого или личность. Таймер чтения/оценка скорости отсутствуют. Открытый личный ответ, голос, свободный текст и этическая оценка не входят в wire; дополнительные поля отвергаются.
Смена подачи/alias content_id не сбрасывает общий story_family/day лимит и пожизненную повторность.

## CF03: внутренние bytes MVP

`Migration.format=mvp002-v2`; `local_payload_base64` — стандартный RFC4648 Base64 ТОЧНЫХ UTF-8 bytes `HeadquartersLocalCodec` schema2, без дополнительной оболочки, переименования полей, JSON в строке или серверного прогресса. SHA256 — 64 lowercase hex от декодированных bytes, до их любого преобразования. Максимум outer Base64 1048576 символов, decoded bytes 786432; более крупный источник не обрезается, а отклоняется.
Полная типизированная внутренняя схема: `$defs.MvpSnapshot`, `MvpNeeds`, `MvpCareEvent`, `MvpCareReceipt`, `MvpDailyCounter` в v1.1. Это camelCase принятых локальных bytes (наружный HTTP — snake_case).

Точные поля snapshot: `schemaVersion=2`, `profileId`, `assignmentId`, `heroId`, `archetype=Impulse`, `bondState`, `totalXp=0`, `level=1`, `heroTrust`, `walletSparks=0`, `cosmeticIds=[]`, `needs`, `revision`, `lastObservedAtUtc`, `eventLedger`, `dailyCounters`, `careEventCount`, `observationCount`, `decayAnchorUtc`. Никаких иных полей. UTC в локальном codec — `yyyy-MM-ddTHH:mm:ss.fffffffZ`; integers, не float/bool/null. Проверяется не только shape: принятый codec вызывает domain `HeadquartersHost.Reload` для полной проверки ledger/counters/revision/assignment.

Привязка A: `internal-hq-demo-a` / `internal-hq-assignment-a` / `internal-impulse-a`.
Привязка B: те же префиксы с `b`. `profile_slot` обязан совпадать со всеми тремя IDs; A не сливается с B. Принятый codec/provider взяты copy-only из `1c0051ebfb3afe69292e11856f0936b9fcaae370`; domain — неизменённый tree `f0a2e4ecff8f4c11cfc955a341d89895353ee5c8`.

Импорт — только INTERNAL/SYNTHETIC care demo, не доверенный перенос реального аккаунта. Требуется свежий авторизованный серверный профиль: один исходный герой, нулевые XP/trust и отсутствие собственных receipts. Для A и B нужны два раздельных profile scope; account management сам по себе не даёт права играть чужим профилем.
Первый существующий server hero UUID НЕ меняется и новый герой НЕ создаётся. Его исходный archetype/needs/валидированный synthetic care trust переносятся из MVP; оригинальные строковые local IDs НЕ превращаются в UUID и НЕ теряются. Ответ `ProfileState.migration` содержит `migration_id`, `profile_slot`, `source_profile_id`, `source_assignment_id`, `source_hero_id`, `server_hero_id`, `source_sha256`, `synthetic_only=true`. Это явная неизменяемая таблица соответствия старой идентичности и первого server UUID; клиент хранит оба, не подменяет literal source ID. Повторный импорт не reroll и не второй arrival.
XP/Искры/косметические права из недоверенных bytes не принимаются; источник с ненулевыми totalXp/walletSparks или cosmeticIds отклоняется. Валидированные care daily markers переносятся, чтобы повтор Feed того же дня не дал trust заново; meaningful days от care не появляются. Срок чтения/аренные результаты/шаги из локального snapshot не выдумываются.
`migration_id` и account/slot/source hash фиксируются транзакционно. Тот же импорт с новым command_id возвращает текущее состояние без повторного применения; изменённый ID/hash/целевой профиль для уже занятого slot — `migration_conflict`. Наличие серверного прогресса не перезаписывается. Старые локальные bytes/файлы importer не удаляет/не меняет; copy-only backup клиента остаётся источником восстановления. Ошибка импорта не даёт разрешения чистить/заменять предыдущие данные.

## Каталог и адресная проверка

Используется весь frozen content `039d277131ad6540c747fcb884de06b744dd6a72`: 12 story families / 24 подачи / 36 puzzles, плюс события/decor в manifest. Contract SHA `5086d2bc3b2697a42047d8eb138580f7575c7181fd5b67e4627324eec4f537d9` подтверждён. Loader сверяет все `file_pins` по bytes/SHA256, а не повышает draft до production.
Рабочая реализация: build exit0, warnings0/errors0; совокупно 352/352 адресных checks PASS, включая 295 проверок contract/catalogue/CF поверх 57 проверок основы. V1.1: 41 HTTP route /73 definitions /108 resolved refs /0 unresolved. Полный журнал: `reports/DV-R1-SERVER/cf-checks01.json`; код checks: `server/R1.Checks/ContractChecks.cs`.
Проверены авторские positive/negative fixtures всех 36 задач, альтернативные порядки; для всех 24 подач — полная/пропущенная/обратная последовательность; schema2 codec/import/replay/foreign slot/нулевая экономика/identity mapping. Это SOURCE/in-process fixture evidence. HTTP+WS+PostgreSQL runtime, клиентская/телефонная и продуктовая приёмки на этом checkpoint — NOT_RUN. Весь серверный блок продолжается без нового ACK.
