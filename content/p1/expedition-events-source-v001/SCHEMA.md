# Меловые кварталы — четыре локальных источника событий v1

Назначение: точный технический перенос уже написанных EVENT-001 и трёх редакторских карточек CONTENT002 для будущего клиента. Формат локален для content/p1/expedition-events-source-v001. Он не задаёт серверный wire format, item ID, баланс или runtime-поведение.

## Строгое чтение

- Каждый event*.json — один UTF-8 JSON-объект. Лишние или отсутствующие ключи на любом уровне, дубли JSON-ключей, NaN и Infinity отклоняются.
- Типы проверяются строго. Boolean не принимается за integer. Порядок массивов и точный текст сверяются с закреплёнными источниками.
- schema_version — локальное целое 1; runtime_schema=false. Серверная версия контента, runtime event ID и region ID остаются OPEN.
- Четыре объекта в порядке event500, event1500, event3000, event5000. source_id — существующий EVENT-001 либо неизменённый локальный редакторский ID DV-CONTENT002-E1500/E3000/E5000; последним трём не присваиваются EVENT-002/003/004.

## Корневые поля каждого JSON

| Поле | Тип | Правило |
|---|---|---|
| schema_version | integer | 1 |
| fixture_kind | string | local_expedition_event |
| source_id | string | точный ID закреплённого источника |
| source_id_kind | string | existing_draft_event_id для EVENT-001; local_editorial_id для остальных |
| source_path | string | docs/17_prototype_content.md либо content/p1/expedition-editorial-v001/EVENTS.md |
| display_title | string | точный заголовок карточки без кавычек разметки |
| content_status | string | draft |
| editorial_status | string | editorial_pending |
| rights_status | string | rights_review_pending |
| owner_status | string | owner_acceptance_pending |
| runtime_status | string | NOT_RUN |
| runtime_schema | boolean | false |
| runtime_event_id | null | каноническое сопоставление OPEN |
| region_label | string | Меловые кварталы |
| region_id | null | каноническое сопоставление OPEN |
| node_order | integer | 1, 2, 3, 4 соответственно |
| threshold | object | только value и unit, см. ниже |
| progress_resets_between_days | boolean | false |
| progress_resets_between_nodes | boolean | false |
| prerequisite_text | string | точная исходная фраза предпосылки |
| panels | array<object> | ровно три исходные панели, порядок 1–3 |
| reply_variants | array<object> | ровно две исходные реплики, порядок 1–2 |
| reply_variants_equivalent | boolean | true — выбор не меняет прогресс или находку |
| outcome_text | string | точный исходный итог; для EVENT-001 текст панели 3, где отдельной строки «Итог» нет |
| guaranteed_finds | array<object> | одна категория для первых трёх, две для E5000 |
| story_fragment | string или null | точный полный фрагмент E5000 либо null |
| module_parameters | null | параметры не заданы |
| module_effect | null | эффект не задан |
| opens_once_per | string | profile_region_node |
| repeat_grants_find | boolean | false |
| additional_xp | integer | 0 |
| additional_sparks | integer | 0 |
| editorial_open_questions | array<string> | точные редакторские вопросы карточки; у EVENT-001 пустой массив |

threshold содержит только value (integer: 500/1500/3000/5000) и unit (string: accumulated_weighted_expedition_progress). Это накопленный взвешенный прогресс, не физические шаги одной прогулки, не длительность и не экранный таймер. Реальные принятые измерения принадлежат отдельному контракту прогулки. Этот JSON не начисляет XP/Искры.

panels: каждый объект содержит только order (integer 1–3) и text (string). Для EVENT-001 снимается ровно префикс «Панель N: »; для трёх карточек снимается только «**Панель N.** ». Пунктуация, внутренние кавычки и полный текст сохраняются.

reply_variants: каждый объект содержит только order (integer 1–2), text (string) и fragment_available (boolean). Из строк «1. «...»» и «2. «...»» берётся текст внутри кавычек; завершающая точка за кавычками является разметкой строки и не входит в реплику. Для EVENT-001 две реплики берутся из одной строки «Выбор реплики». fragment_available=false у первых трёх событий и true у обоих вариантов E5000. У двух вариантов каждого события одинаковы прогресс и гарантированные находки; нет единственного правильного выбора.

guaranteed_finds: каждый объект содержит только category (string), item_id (null) и working_label (string либо null). Категории берутся из таблицы docs/03_activity_expeditions.md и CONTENT002 source manifest; на 500 это «Наклейка в журнал», на 1500 «Предмет для комнаты», на 3000 «Модуль боковой специализации», на 5000 «Фрагмент истории» и «региональный сувенир». «Первый след», «Меловая рамка для находок» и «Знак четырёх узлов» — исходные названия/редакторские предложения в working_label, не item ID. Отсутствующий канонический ID остаётся null.

story_fragment у E5000 повторяет без сокращения цитату из раздела «Черновой фрагмент истории» в EVENTS.md после снятия только префикса Markdown «> ». В этом же source явно сказано, что обе реплики сохраняют доступ к одному тексту. Отдельный экран или новое условие получения не создаются.

outcome_text у E1500/E3000/E5000 берётся ровно после «- Итог: ». У EVENT-001 результат показан третьей панелью; берётся её же исходный текст без редактирования. editorial_open_questions берутся дословно из пунктов раздела «Открытые редакторские решения» каждой карточки.

## Происхождение, допуски и отрицательные проверки

Точные read-only файлы и SHA-256 зафиксированы в coordination/DV-CONTENT006_EXPEDITION_EVENTS_INPUTS.json и в manifest.json рядом с источниками. Manifest хеширует schema, четыре payload и входные файлы; он не хеширует себя либо собственные отчёты.

Проверяются данные и реальные изменённые варианты: пропуск/добавление/перестановка узла или панели, повтор ключа/ID, неверный текст/порог/единица, придуманный runtime ID или эффект модуля, ненулевой дополнительный XP/Искры, повторная выдача, потеря находки на 5000, потеря фрагмента в одной реплике и ложные approved/PASS. Валидный JSON с полным исходным текстом не заменяет возрастную, правовую, художественную, владельческую или игровую приёмку.

Сохраняются draft, editorial_pending, rights_review_pending, owner_acceptance_pending и runtime NOT_RUN. Контракты server mapping, ID предметов, эффект модуля, art, UI, квитанция и offline остаются OPEN. P1/T009/T012/MVP этим переносом не закрыты.
