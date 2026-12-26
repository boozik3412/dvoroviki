# Данные и интерфейсы API v1
Это проектный контракт будущей реализации, не описание работающего сервиса. Базовый префикс /v1. JSON UTF-8, UTC RFC3339, целые числа для опыта, валюты и шагов; псевдонимные UUID. Клиент никогда не отправляет назначаемое количество XP. После DEC-031 разделение Account/PlayerProfile/FamilyGroup и новые семейные методы ниже имеют статус design_baseline/spec_pending: конкретная схема, миграция и этап поставки требуют DV-T032. Q011, текущие API-примеры и синтетические профили этим документом не изменяются.

## Сущности и владельцы
| Сущность | Основные поля | Владелец / ограничения |
|---|---|---|
| Account | id, credential_refs, created_at, deletion_state | Собственный доступ игрока; без обязательного аккаунта родителя, секреты не в контенте/логах |
| PlayerProfile | id, account_id, alias_id, age_band, capabilities, revision | Изолированный личный прогресс; семейное членство не передаёт ownership; без ФИО/даты рождения |
| FamilyGroup | id, working_name, created_at, state | Добровольный «Наш уголок»; закрыт от публичного поиска, отдельно от аккаунта |
| FamilyMembership | group_id, profile_id, role, state, notification_preference | Личное приглашение и подтверждение получателя; организатор управляет членством, не профилем |
| FamilySharedEvent | id, group_id, source_event_ref, author_profile_id, visibility_state | Только явное «Показать семье»; без адреса/маршрута и автоматического полного журнала |
| FamilyReaction | shared_event_id, actor_profile_id, preset_id | Только допустимая готовая поддержка; без изменения характеристик |
| Hero | id, profile_id, archetype, total_xp, trust, specialization | Только свой профиль |
| Squad | profile_id, hero_ids, active_id, revision | До 3; без копирования героя |
| Inventory | profile_id, item_ids, equipped_by_hero, revision | Уникальные предметы, два слота, без торговли |
| ActivityLease | id, profile_id, device_id, start, expires, status | Один активный lease на профиль и устройство |
| ActivitySegment | lease_id, source, boot_id, start/end, steps | Неотрицательно, интервалы не пересекаются |
| Expedition | profile_id, region_id, progress, claimed_nodes | Узел уникален на профиль/регион |
| ActivityTicket | id, profile_id, kind, content_version, balance_version, expires | Одно завершение; выдаётся сервером |
| Completion | event_id, ticket/lease, kind, payload_hash, state | Один payload на event_id |
| RewardReceipt | id, event_id, day_key, delta, before/after_revision, rules | Неизменяемая причина начисления |
| Match | id, mode, arena_id, rules_version, players, seed_ref, state, result | Итог только серверный; arena_id для основных арен, отдельный mode для совместных заданий; новые поля требуют спецификации DV-T029 |
| Membership | profile_id, community_id, from/to, role | Актуальная проверка доступа к одному из шести масштабов; отдельно от FamilyMembership |
| SeasonEntry | scope, alias, season, bracket, score | Публичная форма без profile_id |
| Entitlement | account_id, product, provider_ref, state | Подтверждённое право покупки; семейный организатор не получает его автоматически; не XP |
| ContentManifest | id, version, files_hashes, editorial_state, rights_state | Только допущенные версии для конкретного профиля |

## Будущее расширение R2 для мест

Текущие сущности/API ниже не реализуют [place-expedition](23_place_expeditions.md). Для неё требуется отдельная версия контрактов после EXP-08: принятый geo-start, исследователь, закреплённые состав/активный, время окончания, закрытая ссылка места, квота и единственное получение результата. Place_id не является открытым идентификатором; новый общий lock героя на уход/арены не определён. Идемпотентность, правила суток/отмены и повтора не выводятся из существующего puzzle ticket автоматически. Q011, api_examples и balance-0.1.0 этим документом не расширяются.

## HTTP-интерфейсы
| Метод и путь | Вход | Успех | Существенные ошибки |
|---|---|---|---|
| POST /accounts | Собственный credential или допустимый стартовый flow | account_id | credential_invalid, operation_check_required |
| POST /profiles | Собственный доступ, alias_id, age_band | profile_id, revision | forbidden, credential_invalid |
| POST /family-groups | Авторизованный профиль, создание добровольной группы | group_id | forbidden, operation_check_required |
| POST /family-groups/{id}/invites | Личное приглашение без публичного поиска | Одноразовое приглашение | forbidden, membership_conflict |
| POST /family-invites/{id}/accept | Подтверждение получателя | membership | invite_invalid, operation_check_required |
| POST /family-groups/{id}/shared-events | Явно выбранное своё событие и допустимая видимость | shared_event_id | forbidden, event_not_shareable |
| POST /family-shared-events/{id}/reactions | Готовая реакция участника | reaction_id | forbidden, preset_invalid |
| DELETE /family-groups/{id}/members/me | Собственный выход | Членство завершено; личный прогресс сохранён | forbidden |
| GET /profiles/{id}/state | revision/etag | Герои, очередь квитанций, кошелёк | forbidden |
| POST /profiles/{id}/loadout | revision, active_hero, equipped_items | Новый revision и закреплённый выбор | forbidden, activity_in_progress |
| POST /activity/start | profile, device, capability, region, revision | lease, bound_squad, rules, server_time | active_lease, capability_unavailable |
| POST /activity/{lease}/finish | event_id, segments | receipt или pending_review | overlap, expired_lease, source_invalid |
| POST /tickets | kind, content_id, profile | ticket, versions, expiry | quota_notice, content_unavailable |
| POST /completions | Конверт: event_id, profile_id, kind, authorization_id, occurred_at, payload, schema_version | receipt | duplicate_payload, answer_invalid |
| GET /receipts/{id} | — | Тот же receipt | forbidden |
| POST /matches | mode, profile, loadout | match_id, one_use_connect_ticket | already_in_match, social_disabled |
| GET /matches/{id}/result | — | state, result, receipt | not_settled |
| POST /friend-invites | Авторизованный профиль, личное приглашение | Одноразовый код; контакт ждёт подтверждения получателя | forbidden, operation_check_required |
| POST /memberships | invite_code / locality choice | membership | forbidden, switch_cooldown |
| GET /leaderboards | scope, bracket, season | Допустимые строки/малая выборка | forbidden |
| GET /content/manifest | locale, supported_version | manifest | upgrade_required |
| POST /purchases/verify | provider, receipt_ref, проверенные полномочия операции | entitlement | operation_check_required, provider_unavailable |
| DELETE /profiles/{id} | Повторная авторизация и право удалить именно этот профиль | deletion_job_id | forbidden, reauthentication_required |

У HTTP-ошибки единая форма: code, message_key, retryable, request_id. Не включать в ответ чужой профиль или исходный токен. Невалидная схема 400, нет доступа 403, конфликт состояния 409, лимит запросов 429, временный серверный сбой 503. Достигнутый игровой лимит — успешный receipt с нулевой дельтой и понятной причиной, не HTTP-ошибка. Названия новых ошибок/методов — предложения контракта, не принятый wire format; численный лимит профилей не установлен. `operation_check_required` не означает обязательное одобрение каждого друга взрослым: применимость точечной проверки задаётся конкретной операцией/каналом после EXP-05/08.

Права гостя совместной активности, завершение приглашения отказом, настройки уведомлений, удаление выбранной публикации и обработка выхода участников требуют полной версии семейного API. Организатор семьи не считается проверенным законным представителем. [Спецификация семьи](24_family_group.md) определяет продуктовый результат; точные контракты остаются spec_pending. Отправка семейного события/реакции должна быть идемпотентной и не создавать повторную квитанцию обычного занятия.

## Конверт завершения
Минимальная форма примера дана в data/api_examples.json:
schema_version=1, event_id, profile_id, kind, authorization_id, occurred_at, payload.
kind — одно из activity_completed, story_completed, puzzle_completed, match_settled. Для матча событие создаёт только сервер; публичный endpoint отклоняет клиентский match_settled.

authorization_id — lease или ticket. Сервер находит владельца, версии и состав по нему; клиентская подмена этих данных не принимается. Время клиента информационное. При награде используется привязанный серверный интервал. payload имеет отдельный тип по kind, без произвольного словаря, способного назначить XP.

Для чтения/задачи ticket действует 24 часа, закрепляет UTC-день выдачи, семью контента и состав; квота проверяется в этой группе суток при завершении. Истёкший ticket не выдаёт награду, но локальная позиция/решение сохраняются; новый старт требует нового ticket. В прототипе разрешён один незавершённый ticket каждого вида на профиль. Предварительная выдача ticket не обещает награду и не резервирует её в обход последующей проверки. Уход использует отдельный POST /profiles/{id}/care с enum-действием и event_id; сервер применяет только потребности/доверие с дневной квотой.

Квитанция содержит receipt_id, event_id, status (accepted/partial/pending_review/rejected), xp_delta, sparks_delta, expedition_delta, trust_delta, reasons, balance_version, state_revision. Для rejected положительные дельты запрещены; для pending_review дельты нулевые. XP раскладывается по героям внутри той же транзакции.

## Идемпотентность и гонки
Ключ (profile_id,event_id) уникален. Тот же event_id и payload_hash возвращает тот же receipt. Другой payload с тем же ключом — duplicate_payload. Дополнительно уникальны ticket completion, match participant reward, region node claim и нормализованные измеренные интервалы.

Один event_id не защищает от смены event_id, поэтому сервер проверяет авторизацию и временные пересечения. Дневные квоты блокируются в транзакции. Два одновременных последних задания не получают обе последние квоты. Outbox также идемпотентен по receipt_id.

## WebSocket
Контракт ниже — прежняя прототипная база. [Каталог арен](20_arena_catalog.md) различает `skill_category` и `control_type`; category не задаёт серверный протокол. DV-T029 должен определить действия, видимость и версии правил выбранной арены до реализации. Скрытые флот/код/буквы не отправляются сопернику; симметрия доступа к информации определяется правилами, а не раскрытием секретов обоим. Модули/программы роботов проверяются сервером в равном бюджете/классе. Эти требования не объявляют реализацию API готовой.

Клиент подключается с одноразовым connect_ticket. Сообщение input: match_id, sequence, client_tick, action(enum), value(enum). Максимум 20 inputs/с, значения ограничены режимом. Сервер отвергает повторы sequence, действия вне своей роли и слишком старые команды.

Сервер snapshot: server_tick, ack_sequence, видимое состояние собственного матча, status. Закрытые подсказки кооператива отправляются только соответствующей роли. Итог result содержит match_id, outcome, receipt_id; не секрет seed до фиксации подготовки.

Для прежнего «Прорыва»: частота симуляции 10 Гц, снимки 10/с, видимая клиентская интерполяция между ними. Входы принимаются до серверного контрольного тика; client_tick не позволяет задним числом перепрыгнуть препятствие. Это не универсальная частота десяти арен; пошаговые, активные и автоматические протоколы требуют DV-T029. Целевые задержки проверяются EXP-03.

## Контент и совместимость
manifest с номером схемы и SHA-256 каждого файла. Клиент хранит последнюю целую допустимую версию; частичная загрузка не подменяет её. Отозванный текст больше не выдаётся; начатая сессия может получить награду по закреплённым правилам, если отзыв не связан с недопустимым содержанием. При таком отзыве сервер завершает занятие без показа контента и выдаёт предусмотренную базовую награду один раз без требования дочитать.

Неизвестная minor-версия с добавленными необязательными полями допустима; неизвестная major-версия переводит зависимую функцию в upgrade_required, сохраняя локальную очередь.

## Безопасность и проверка
TLS, короткие токены с profile scope, секреты в защищённом хранилище платформы, повторная авторизация и проверка полномочий для покупок/удаления. Токен обычного занятия не даёт права на защищённую операцию; применимые взрослые действия определяются для конкретного потока. Семейное членство не повышает полномочия токена и не снимает изоляцию профилей. Нельзя считать App Attest/Play Integrity доказательством чтения или личности носителя. Античит — несколько сигналов и честные ограничения, без обещания абсолютной защиты.

QA-007…QA-012, QA-019…QA-022, QA-025, QA-026, QA-030…QA-036. Контракты P1 допускают локальный имитатор для разработки; такая сборка помечена INTERNAL и не открывает рейтинги.
