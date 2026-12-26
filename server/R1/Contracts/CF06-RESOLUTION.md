# CF06 — опубликованный идентификатор правил «Варежки»

Поручение №14/20. Только SOURCE / contract / in-process проверки и перепаковка; серверное окно8/8 не возобновляется. Живой API18190+PG18194 принадлежит CLIENT/B01; этот producer не запускает, не опрашивает и не останавливает его.

## Каноническое исправление

Immutable contract checkpoint: **`67629431cdef72aa54b36934018e928bbc6a5944`**.
Новый самостоятельный файл: **`contract-v1.2-cf06.json`**, SHA256 **`7539ddbb54164d65c9c570b36969fc13f2a16816478cd9a6b08d06998ad22ee0`**.
Единственное semantic JSON изменение относительно frozen1.2/SHA699c: **`/rules/varezhka/version`: `varezhka-baseline-0.1` → `varezhka-r1-1`**. `current.json` указывает на новый файл/SHA/checkpoint и содержит `contract_revision=r1-wire-1.2.0-cf06` плюс явный erratum. Frozen `contract-v1.2.json` сохранён byte-exact.

**Миграция consumer:** прочитать current.json, проверить новый SHA и использовать `rules.varezhka.version` нового canonical document при create/join. Не подставлять строку из implementation приватно. Wire envelope `contract_version=r1-wire-1.2.0`, subprotocol `dvoroviki.r1.v1`,52маршрута/DTO/query/path/response не меняются; новый transport dialect не вводится. Сохранённые Chalk/авторизационные receipts не переписываются. Старое неверное varezhka-baseline-0.1 теперь явно не является поддерживаемым match rules pin и по-прежнему отклоняется409/rules_version_unsupported.

## Почему это identifier erratum, не новые правила

Сверены docs/05_competitions.md:59–79 и текущий Engine.Matches:2–4 участника,3раунда×30с,6шагов; только наблюдатель видит подсказку, исполнитель выбирает; успех≥2переправ; роли ротируются, после10с отключённая роль передаётся, при недостатке участников interruption без награды. Поля canonical rules уже описывают эту реализацию. Строка `varezhka-baseline-0.1` была ошибкой producer contract, не отдельной реализованной версией. `Engine.Matches.cs` и numeric policy не меняются. Исторические50/30/4 из GDD не активируются; default аренные награды остаютсяpending_policy.

## Регрессия и provenance

Новый `CanonicalRulesChecks` берёт каждый advertisedmode из ФАКТИЧЕСКОЙ host capabilities factory, затем rules.version ТОЛЬКО из canonical current document, не из Game.RulesVersion/R1Engine.VarezhkaRules. Проверяет create/join всех мест Chalk2 и Varezhka2/3/4, совпадение output rules_version, wrong-version rejection, connect/ready/running/privatehint/один реальный in-process шаг. Также сверяет wire/WS protocol, auth algorithm/signing-text version, content/schema/balance ticket/receipt pins; Automatics остаётся gated.
Red до исправления контракта: buildexit0,0warnings/errors;35PASS/9FAIL — именно9мест Varezhka2+3+4 отклонены по опубликованному baseline pin. Полный журнал: `reports/DV-R1-SERVER/CF06/source-red02.json`. Первое составление regression имело1CS0136 compilererror (`ticket` shadowing); исправлено именем connectTicket, исходная диагностика `source-red01.json` сохранена.

Compiled code меняется только в двух узких местах: WireContract загружает/проверяет новый canonical filename через обновлённый pointer; прежний capabilities payload вынесен без изменения полей в чистую `R1Host.Capabilities(engine)`, вызываемую тем же handler и тестом без запуска host/listener. Поэтому старый publish03DLL hash НЕ переиспользовать. Игровой Engine.Matches, store, авторизация и награды неизменны.

Итог адресной проверки: **92/92 PASS, exit0**, build warnings0/errors0; `reports/DV-R1-SERVER/CF06/source-final03.json`. Проверка добавлена и в обычный будущий source runner; в этом поручении выполнялся только `--cf06-only`, не весь782-check suite/wholeQA. Проверка полногоJSONдокумента доказывает единственное semantic отличие rules pin; также старый неверный pin и неверный wire envelope явно отвергаются. Crosswalk версионных полей —`CF06/VERSION-AUDIT.json`.
Новый bundle: `builds/DV-R1-SERVER/r1-server-publish04-cf06.zip`, SHA256 **`8e10314ddf315a94683f6f71e6c31095ca0190d23b186f4f298ec51ab7608f53`**.
Новый R1.dll SHA256 **`f5f59ba5325a9c22aae8baf2093a4dd4e45edc4ec9d5d7473d242900e0597d5f`**, прежний publish03 —`6962f5ccbbb60fc49b92a4d6be52382ae6235e6c7c2d5086798d9e0d86e24c9b`. Полный109-file manifest и before/afterpins —`CF06/bundle-manifest04.json`; oldbundle не перезаписывался. В составе contracts изменён только current.json и добавлен contract-v1.2-cf06.json, frozen1.2 неизменён. Domain DLL/PDB также имеют новые hashes из-за build SourceRevisionId: информационная версия1.0.0+45c02a5d… сменилась на1.0.0+e0ddb7bf…; source domain tree одинаковый`f0a2e4ecff8f4c11cfc955a341d89895353ee5c8`. Равенства старых и новых compiled artifacts не заявляется.
Client actual4Playercoop01 остаётся **FAIL / NOT_ACCEPTED**. Сообщённый клиентом Chalk02PASS и прежние producer15/9runtime сохраняют прежние версии/границы; этот SOURCE erratum не превращает их в новый runtime PASS. Новых API/PG/Unity/ADB/service/process-lifecycle tests нет. Клиенту peer-message не отправляется; повторную интеграцию и закрытие CLIENT/B01 выполняет его владелец.
