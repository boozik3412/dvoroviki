# Headquarters — чистое синтетическое ядро DV-T007-A

Модуль моделирует только появление одного заранее назначенного Импульса и
личный штаб двух синтетических профилей. Авторитетное назначение, профиль и
время приходят извне. Здесь нет авторизации, проверки полномочий, Unity,
сервера, файлового хранилища, сети, системных часов или генерации случайных ID.

## Контракт

- `HeadquartersHost` загружает профильный snapshot, применяет чистый переход,
  атомарно сохраняет его через `IHeadquartersStore` с expected revision/CAS и
  только после успешной записи публикует новое текущее состояние.
- `EnsureArrival` сохраняет одного Импульса L1. Повтор того же
  `assignment_id` и `hero_id` не пишет второй раз; другое назначение
  отклоняется без перезаписи.
- `ApplyCare` поддерживает четыре бесплатных действия: `Feed`,
  `PlayWithHero`, `Clean`, `Rest`. Они возвращают семантические cues, всегда
  дают 0 XP, 0 Искр и 0 прогресса экспедиции. `PlayWithHero` не является
  ареной и не запускает соревнование.
- Ledger ключуется профилем, героем и `event_id`. Тот же сохранённый event с
  тем же payload возвращает прежний receipt после reload без изменения
  revision; изменённый payload блокируется.
- UTC-счётчики и набор оплаченных care-kind сохраняются вместе со snapshot.
  Доверие принадлежит герою, кошелёк Искр — профилю. Повтор нового действия
  может снова изменить потребность и вернуть реакцию, но не доверие за тот же
  тип в тот же UTC-день.
- Schema version 2 сохраняет `CareEventCount` и `ObservationCount` вместе с
  revision. При reload проверяются точное число записей ledger и равенство
  `revision = 1 + care events + observations`. Поэтому частичная потеря даже
  нулевого care event или всего дневного bucket при неизменной revision
  отклоняется до публикации. Это проверка связности синтетического snapshot,
  не криптографическая защита и не источник серверных полномочий.
- `DecayAnchorUtc` хранит границу уже применённых 10-минутных периодов отдельно
  от `LastObservedAtUtc`. Короткие наблюдения и care сохраняют остаток времени
  после reload; отсутствие от одного часа применяет отдельное offline
  восстановление и начинает новый anchor. Семидневное отсутствие не меняет
  постоянный прогресс.
- Каноническая UTC-форма времени команды и доверенного времени проверяется до
  поиска event в ledger. Корректный UTC retry старого event остаётся доступным
  после смены UTC-дня; иной offset не считается тем же payload.
- `ObserveReturn` получает время параметром. Семидневный возврат применяет
  только baseline восстановления потребностей и не меняет hero/profile ID,
  XP, level, trust, wallet, cosmetics или bond-state.
- Повреждённая, частичная, чужая или неподдерживаемая схема отклоняется целиком
  без тихого создания нового героя.

`InMemoryHeadquartersStore` находится только в `Headquarters.Checks`. Это
deep-copy fixture с fault injection, а не реальное профильное или серверное
хранилище. Он не доказывает полномочия, кросс-девайсное восстановление или
production persistence.

## Approved и design_baseline

В source-контракте сохранены утверждённые принципы: постоянный личный герой,
первое появление-сюрприз, L1 нового героя, раздельные профильный кошелёк и
hero trust, отсутствие потери постоянного прогресса и личный цикл без
обязательной семейной группы.

Числа передаются в `HeadquartersRules` и остаются `design_baseline`, а не новой
приёмкой: потребности 0–100, старт 70/70/70, спад 1 раз в 10 минут,
offline-восстановление после часа, эффекты +20/+20/+10/до 100, trust +2,
care-cap 6, общий профильный cap 10 и пороги 20/60/120. Общий cap вычисляется
через существующий `Dvoroviki.Progression.TrustProgression`.

## Проверка

Из каталога `domain`:

```powershell
dotnet --version
dotnet restore Headquarters.Checks/Headquarters.Checks.csproj --configfile NuGet.Config
dotnet build Headquarters.Checks/Headquarters.Checks.csproj -c Release --no-restore
dotnet run --project Headquarters.Checks/Headquarters.Checks.csproj -c Release --no-build --no-restore

dotnet restore Progression.Checks/Progression.Checks.csproj --configfile NuGet.Config
dotnet build Progression.Checks/Progression.Checks.csproj -c Release --no-restore
dotnet run --project Progression.Checks/Progression.Checks.csproj -c Release --no-build --no-restore
```

Runner выполняет 29 именованных проверок RED-1/2/3 и FIX1/FIX2: стабильное
назначение и изоляцию двух профилей; четыре care-kind, persisted idempotency,
caps и нулевые награды; семидневный возврат, save-before-publish/CAS,
reload, UTC rollover и fail-closed схемы; проверку полноты ledger, времени
спада и UTC replay. Полные исходные RED/GREEN хранятся в
`reports/DV-T007-A/`, а точечная регрессия — в
`reports/DV-T007-A-FIX1/` и `reports/DV-T007-A-FIX2/`.

## Граница доказательства

Пакет является только source/pure evidence. Он не закрывает DV-T007, P1,
QA-001/002/004/028/035/036/055, видимый экран, V2/V4 в Unity, модель/риг/
анимации, SafeArea, 150% текст, реальные профили, серверную сохранность,
устройства или родительскую/художественную приёмку. Семейного `family_id`,
«Нашего уголка» и обязательного родительского кабинета в состоянии нет.
