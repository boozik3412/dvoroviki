# ReceiptPrototype (INTERNAL)

`ReceiptPrototype` сохраняет принятый путь `puzzle_completed` для шести
синтетических карт и добавляет отдельный INTERNAL-прототип измеренной активности:
он выдаёт серверный lease, проверяет типизированные сегменты и в одной транзакции
записывает профиль, activity-квитанцию и outbox. Это не production-сервер,
не пользовательская авторизация и не доказательство физического датчика.

Фиксированный toolchain на 14 сентября 2026 года: .NET SDK `10.0.401`,
`net10.0`, Npgsql 10.0.3. Источники NuGet очищены в `server/NuGet.Config`,
серверные restore выполняются в locked mode из отдельного кэша
`builds/DV-Q011/nuget-packages`.

## Три раздельных режима процесса

| Режим | Запуск и storage | Listener и граница |
|---|---|---|
| Default | без аргументов; только in-memory | ровно один `127.0.0.1:<ephemeral>`; PostgreSQL health routes отсутствуют; restart теряет tickets/receipts/state |
| Windows fixture | `--storage postgres-fixture` и полный набор test-only параметров | ровно один loopback listener; только собственный non-5432 PostgreSQL datadir/marker под `builds/DV-Q011`; `trust` и синтетические профили не являются auth или production-конфигурацией |
| Container | `--container`; только PostgreSQL, без fallback на in-memory | ровно один `0.0.0.0:8080` внутри container; health routes включены; Linux/Docker runtime проверяется отдельным deployment-пакетом |

Container принимает ровно шесть `DV_PG_*`: `DV_PG_HOST`, `DV_PG_PORT`,
`DV_PG_DATABASE`, `DV_PG_USERNAME`, `DV_PG_PASSWORD_FILE` и
`DV_PG_SCHEMA_MARKER`. Password читает только приложение из
`/run/secrets/postgres_password`; значение, connection string и marker не
печатаются. Runtime content фиксирован и доступен read-only в `/app/content`:

- `/app/content/balance.json`;
- `/app/content/puzzle_fixtures.json`.

`GET /health/live` подтверждает только живой event loop. `GET /health/ready`
возвращает ready только после загрузки content, доступности PostgreSQL и exact
schema version/marker gate. Эти probes не требуют synthetic profile header и не
меняют профиль, ticket, receipt или outbox.

Текущий Docker host publish `127.0.0.1:18080:8080` принадлежит внешнему
deployment-пакету `DV-DEPLOY001`; адрес `192.0.2.1`, Docker/Compose, secret,
image build, SSH и Linux runtime не задаются этим source и не проверяются
source-contract runner. Публичный или LAN bind не принят.

## HTTP-контракт

Во всех четырёх игровых маршрутах нужен открытый test-only заголовок
`X-Dvoroviki-Test-Profile` с одним из двух синтетических UUID:

- `00000000-0000-4000-8000-000000000001` — два героя;
- `00000000-0000-4000-8000-000000000002` — один герой.

Поддержаны:

- `POST /v1/tickets`;
- `POST /v1/completions`;
- `GET /v1/receipts/{id}`;
- `GET /v1/profiles/{id}/state`;
- `POST /v1/activity/start`;
- `POST /v1/activity/{lease}/finish`.

### INTERNAL activity DTO proposal

Точный формат ниже — **prototype proposal**, а не канонический wire контракт
клиента/MEASURE002 export. Заголовок `X-Dvoroviki-Test-Profile` открыт и
ограничивает только два fixture UUID; `device_id` — синтетический UUID,
`region_id` — параметр fixture, не назначенный ID «Меловых кварталов».

`/v1/activity/start` принимает ровно `schema_version=1`, `profile_id`,
`device_id`, `capability="ready"`, `region_id`, `revision`. Сервер возвращает
`lease_id`, закреплённые профиль/устройство/регион/состав/версию правил,
`issued_at`, `expires_at` и `server_time`. Одновременно один активный lease
на профиль и на устройство; срок 24 часа. Отсутствие разрешения/датчика —
`capability_unavailable`, не синтетические шаги.

`/v1/activity/{lease}/finish` принимает `schema_version=1`, `event_id`,
`profile_id`, `device_id` и массив `segments`. Каждый сегмент содержит
`segment_id`, `source="android.step_counter"`, `boot_id`, `phase`, `gap_reason`,
`start_utc_ms`, `end_utc_ms`, `measured_steps`, `unattributed_steps` и
`checkpoints[]` с `counter`, `event_elapsed_nanos`, `observed_elapsed_nanos`,
`observed_utc_ms`. XP/Искры клиент не задаёт. Последняя доставка — 72 часа
после server-issued start; данные за пределами 24-часового lease не получают
автоматическую награду. Неоднозначный UTC-день, gap, reboot или темп выше
300 шагов/мин дают `pending_review` с нулевыми положительными дельтами.
Перед наградой сервер также сравнивает UTC- и observed-elapsed-интервалы каждой
пары соседних checkpoints: расхождение свыше 120 000 мс даёт
`pending_review` без награды. Это консервативная INTERNAL-проверка по уже
действующему техническому лимиту client recorder, а не гарантия датчика.
Checkpoint-less `Gap/MissingBaseline` с пустым `boot_id`, обоими UTC `-1`,
нулевыми counts и пустыми checkpoints сохраняется только как `pending_review`:
ему не придумываются boot, время или оплачиваемый интервал. Почти похожие
формы с пустым boot отклоняются.
Это не вводит cadence 5 минут: формулировка docs03 и client MaxObservedGap
остаются разными границами. Тот же `profile_id/event_id/payload_hash` возвращает
неизменяемый activity receipt; иной payload — `duplicate_payload`, другой
event_id не обходит overlap.

PostgreSQL schema v2 накладывает только аддитивную `Storage/002_activity.sql`
после exact v1: новая колонка `profiles.activity_json` и три activity-таблицы.
`001_initial.sql`, прежние puzzle tickets/receipts/outbox и их семантика не
переписываются. Постоянная INTERNAL БД по этому source-пакету не мигрируется;
это делает только будущий собственный disposable PostgreSQL fixture.

Первое новое решение даёт `40 XP / 3 Искры`; для двух героев XP делится
`32/8`. Повтор карты и исчерпанная дневная квота дают принятую нулевую
квитанцию. Каждый принятый receipt, включая нулевой, увеличивает revision и
создаёт ровно одну outbox-запись. PostgreSQL хранит полный rules snapshot и
puzzle geometry snapshot, а `(profile_id,event_id)`, ticket и outbox защищены
уникальными ограничениями.

Test-only process faults `--terminate-before-commit-event` и
`--terminate-after-commit-event` допустимы только вместе с
`--storage postgres-fixture`. HTTP-клиент не может включить fault или передать
готовые XP/Искры.

## Текущие проверки

Из каталога `server` обычная in-memory регрессия:

```powershell
dotnet restore ReceiptPrototype.Checks/ReceiptPrototype.Checks.csproj `
  --configfile NuGet.Config --packages ../builds/DV-Q011/nuget-packages `
  --artifacts-path ../builds/DV-Q011/manual/inmemory --locked-mode
dotnet build ReceiptPrototype.Checks/ReceiptPrototype.Checks.csproj -c Release `
  --artifacts-path ../builds/DV-Q011/manual/inmemory --no-restore
dotnet run --project ReceiptPrototype.Checks/ReceiptPrototype.Checks.csproj -c Release `
  --artifacts-path ../builds/DV-Q011/manual/inmemory --no-build --no-restore
```

Ожидаемый итог: `passed=26 failed=0`. PostgreSQL runner содержит следующие
непропускаемые группы: `toolchain 12`, `cluster-schema 14`, `persistence 7`,
`crash 7`, `concurrency 6`, `container-contract 9` и nonempty
`source-contract` (сейчас 14). Нулевой selected count, skip или failure даёт
ненулевой exit.
Семь подписанных activity-сценариев исполняются внутри существующего
in-memory happy-path case; v1→v2 migration и activity durability/race проверки
вложены в существующие `cluster-schema`/`persistence` cases. Это сохраняет
принятые числа верхнеуровневых cases и lifecycle `30/29/1`, но не скрывает
сценарии: каждый in-memory activity subcase пишет отдельный `PASS activity`
или точную причину отказа.

Дешёвый source-precommit gate не повторяет PostgreSQL durability matrix:

```powershell
pwsh -NoProfile -File server/test-scripts/run-dv-q011.ps1 `
  -RepositoryPath $PWD `
  -OutputDirectory "$PWD/builds/DV-Q011/source-precommit-manual" `
  -PostgresBinDirectory 'X:/Program Files/PostgreSQL/17/bin' `
  -DeploymentPackageDirectory 'X:/Workspace/Project/deploy/dvoroviki' `
  -SourcePrecommitOnly
```

Он запускает только baseline guards, in-memory 26, source-contract, portable
publish, raw-process ticket smoke, настоящий reviewed `prepare-payload.ps1`,
оба `git diff --check` / `git diff --cached --check` и cleanup audit. Начальный
и конечный HEAD/status записываются; clean postcommit source обязан остаться
clean. `toolchain`, `cluster-schema`,
`persistence`, `crash`, `concurrency`, `container-contract`, Progression,
ChalkDuel, Python, Docker и SSH в этом режиме имеют статус `NOT_RUN`.

Полный финальный запуск после independent review использует новый output:

```powershell
pwsh -NoProfile -File server/test-scripts/run-dv-q011.ps1 `
  -RepositoryPath $PWD `
  -OutputDirectory "$PWD/builds/DV-Q011/final-accepted" `
  -PostgresBinDirectory 'X:/Program Files/PostgreSQL/17/bin' `
  -DeploymentPackageDirectory 'X:/Workspace/Project/deploy/dvoroviki'
```

Он дополнительно запускает полный PostgreSQL matrix, Progression 26,
ChalkDuel `43 / reachable_3x3_states=5478` и четыре Python-команды проекта.
Каждый dotnet build использует fresh `--artifacts-path`; старые `bin/obj` и
принятые DLL/APK не перезаписываются. Full mode требует clean source в начале,
тот же HEAD и clean status в конце. Cleanup допускает только явно распознанный
negative evidence-write fixture, агрегирует lifecycle start/valid stop/invalid
stop receipts и требует ровно ноль оставшихся `postmaster.pid`. Для текущего
full matrix ожидается one-to-one учёт `30/29/1`; для SourcePrecommitOnly —
ровно `0/0/0`.

## Portable publish и payload

Финальный framework-dependent publish создаётся только в новом каталоге:

```powershell
dotnet publish ReceiptPrototype/ReceiptPrototype.csproj -c Release --no-restore `
  --artifacts-path ../builds/DV-Q011/source-precommit/publish-artifacts `
  --output ../builds/DV-Q011/source-precommit/portable-publish `
  -p:UseAppHost=false -p:DebugType=None -p:DebugSymbols=false `
  -p:StaticWebAssetsEnabled=false -p:IsTransformWebConfigDisabled=true
```

В корне допустимы ровно семь файлов:

- `ReceiptPrototype.dll`;
- `ReceiptPrototype.deps.json`;
- `ReceiptPrototype.runtimeconfig.json`;
- `Progression.dll`;
- `Npgsql.dll`;
- `balance.json`;
- `puzzle_fixtures.json`.

Apphost, PDB, `web.config`, каталоги и
`ReceiptPrototype.staticwebassets.endpoints.json` не принимаются. Raw smoke
запускает `dotnet ReceiptPrototype.dll` в default режиме, выдаёт один ticket,
останавливает captured process и доказывает повторный bind его порта.
Любой неожиданный stderr после captured cleanup проваливает source/payload gate;
ошибка операции и ошибка cleanup сохраняются вместе.

Reviewed deployment script вызывается только после exact seven-file gate:

```powershell
prepare-payload.ps1 `
  -PublishDirectory <portable-publish> `
  -BackendSource <40-hex-source-commit> `
  -OutputDirectory <fresh-builds-owned-output>
```

Он переносит только два content JSON в `publish/content`, сохраняет байты
managed assemblies, фиксирует source revision и отклоняет неизвестный файл.
`server/test-scripts/deployment-package-lock.json` закрепляет reviewed merge,
tree и SHA-256 всех девяти потребляемых файлов package (скрипт и восемь
копируемых). Orchestrator сверяет input package и все восемь prepared copies,
записывает provenance/хеши и не доверяет одному имени каталога.
Это подготовка payload, не Docker build, SSH или deployment.

## Граница доказательства

PostgreSQL 17.2 — только наблюдавшийся локальный Windows integration fixture,
не решение о production-версии. Process termination и `pg_ctl -m immediate`
не доказывают физическую потерю питания. Не реализованы внешний outbox consumer,
реальные аккаунты/auth, другие event kinds, mobile client integration,
физический Android/iPhone, iOS/macOS, публичная эксплуатация и полная приёмка
DV-T005/T1/P1.
