# STORY-002 и STORY-003 — локальные content fixture v1

Назначение: точный технический перенос двух существующих русских историй из editorial-v001 для следующего локального каталога UX-08. Этот документ применяется только к story002.json и story003.json. Он не меняет content/p1/story001-source-v001/SCHEMA.md и не задаёт серверный wire format.

## Правила чтения

- Каждый файл — UTF-8 JSON с одним корневым объектом. Повтор JSON-ключа, NaN и Infinity отклоняются.
- Перечисленные ниже поля обязательны. Неизвестный ключ отклоняется на каждом уровне, включая страницу, вариант ответа и открытый вопрос.
- Типы проверяются строго. В частности, bool не является integer, а строка не заменяет bool.
- schema_version — локальное целое число 1. Оно не является server content_version; сопоставление на сервере остаётся OPEN.
- В корневом объекте нет XP, Искр, поля награды, результата игрока, времени успешности, синхронизации, ticket либо navigation action. Клиент ничего из этого не вычисляет по fixture.

## Корневые поля

| Поле | JSON-тип | STORY-002 | STORY-003 |
|---|---|---|---|
| schema_version | integer | 1 | 1 |
| fixture_kind | string | local_story_content | local_story_content |
| story_id | string | STORY-002 | STORY-003 |
| content_id | string | story_lights | story_second |
| story_family | string | story_lights | story_second |
| editorial_source | string | editorial-v001 | editorial-v001 |
| title | string | Окно с тремя огоньками | Второе место и первая находка |
| locale | string | ru | ru |
| status | string | draft | draft |
| editorial_status | string | not_approved | not_approved |
| rights_status | string | rights_review_pending | rights_review_pending |
| pages | array<object> | ровно 6 | ровно 5 |
| factual_question | object | один исходный вопрос A/B/C | один исходный вопрос A/B/C |
| open_question | object | один необязательный вопрос | один необязательный вопрос |
| reading_policy | object | два false-флага | два false-флага |

story_id — ID редакторской карточки. content_id и story_family пока повторяют уже существующее семейство. Их равенство в этой локальной fixture не утверждает серверное сопоставление. Один русский исходный текст не представляет две проверенные возрастные версии.

## Страницы

Каждая страница содержит ровно:

| Поле | JSON-тип | Правило |
|---|---|---|
| id | string | Уникальные page-01…page-06 для STORY-002 либо page-01…page-05 для STORY-003 |
| order | integer | Порядковый номер 1…6 либо 1…5, совпадает с позицией в массиве |
| text | string | Точное непустое тело соответствующей страницы editorial-v001 |

Порядок и число страниц проверяются целиком. Пропуск, перестановка, повтор ID, неверный order или текст отклоняются. Заголовки «Страница N» не входят в text. Markdown-абзацы после заголовка разделены двумя LF; завершающего LF у text нет. Конкатенация тел всех страниц с двумя LF между ними должна дословно совпасть с полным телом STORY-002 или STORY-003 в docs/17_prototype_content.md.

## factual_question

Объект содержит только prompt (string) и options (array из трёх объектов). Порядок вариантов — A, B, C. Каждый вариант содержит только id (string), text (string), is_correct (boolean) и explanation (string). Prompt, text и explanation посимвольно совпадают с соответствующей строкой editorial-v001; A=true, B=false, C=false. Ответ на фактологический вопрос сопровождается исходным объяснением. is_correct описывает факт сюжета, а не оценку ребёнка, личный рейтинг или награду.

## open_question

Объект содержит только:

| Поле | JSON-тип | Значение |
|---|---|---|
| prompt | string | точный открытый вопрос соответствующей истории |
| optional | boolean | true |
| skippable | boolean | true |
| answer_storage | string | none |
| graded | boolean | false |

Это приглашение к разговору можно пропустить. Личный ответ не записывается, не передаётся и не оценивается. Любое поле для ответа, записи голоса, подтверждения разговора или балла отклоняется как неизвестное.

## reading_policy

Объект содержит только time_scored=false и microphone_required=false (оба boolean). Время чтения не определяет успех. Микрофон не нужен.

## Происхождение и допуски

Полные страницы, вопросы, A/B/C и объяснения взяты из content/p1/editorial-v001/STORIES.md (23360 байт, SHA-256 b951d2aa46d4564427c24f749b237502c85da0e8f764abbed969e8ee96719398). Полные тела двух сюжетов сверяются с docs/17_prototype_content.md (13184 байт, SHA-256 b10f9101ee9fd1d406c0821d3f9fb450842cf8ad122abb7622322b4addd1ad60).

manifest.json хранит размеры и SHA-256 схемы, двух payloads и read-only источников. Собственный hash manifest и hash отчётных файлов в него не входят. Frozen Git commit и отчёт проверки передаются отдельно, без цикла self-hash.

Сохраняются draft, not_approved и rights_review_pending. Редакторский текст пока не имеет возрастного, педагогического, правового или владельческого допуска. Runtime UX-08, server mapping, story_completed ticket, navigation и решение «история и задача либо выбор одной» остаются OPEN. Здесь не выполняются Unity, Android, iOS и публикация.
