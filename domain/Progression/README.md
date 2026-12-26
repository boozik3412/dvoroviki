# Чистые правила развития и наград

`Dvoroviki.Progression` — подготовительный пакет DV-T004. Библиотека выполняет только детерминированные расчёты и не читает часы, устройство, сеть или профиль. Она не сохраняет и не начисляет награду: вызывающий слой передаёт уже проверенные факты и сам решает, применять ли возвращённую дельту.

Целевой стек: `netstandard2.1`, C# 9, без внешних пакетов и без UnityEngine. Проверки — отдельный console runner `net10.0`.

## Контракт баланса

`BalanceRules.Version` обязателен и переносится в каждый результат награды, XP, доверия и распределения команды. Console checks читают неизменённый `data/balance.json` версии `balance-0.1.0` и создают `BalanceRules`; сама библиотека не содержит JSON-I/O.

Основные группы параметров: `HeroRules`, `StepRules`, `StoryRules`, `PuzzleRules`, `LegacyCompetitionRules`, `CareRules`. Некорректные диапазоны отклоняются в конструкторах.

## Публичный API

```csharp
RewardDelta total = StepRewards.Total(acceptedStepsToday, rules);
RewardDelta delta = StepRewards.Delta(acceptedBefore, acceptedAddition, rules);

int level = HeroProgression.LevelFor(totalXp, rules);
HeroProgressState next = HeroProgression.ApplyXp(totalXp, earnedXp, rules);

RewardDecision story = StoryRewards.Evaluate(
    familyCompletionsBefore, rewardedStoriesToday, familyRewardedToday, rules);
RewardDecision puzzle = PuzzleRewards.Evaluate(
    firstSolve, uniquePuzzlesSolvedLifetime, rewardedPuzzlesToday, rules);

SquadDistribution shares = SquadXp.Distribute(eventXp, squadSize, activeIndex, rules);
TrustDelta trust = TrustProgression.DailyDelta(awardedTrustToday, requestedTrust, rules);
long wallet = WalletMath.Apply(currentSparks, sparksDelta);
```

`RewardDecision` возвращает типизированную причину нулевого результата: `AlreadyRewarded`, `DailyLimitReached` или `CatalogExhausted`. Дробление прогулки не меняет сумму: награждается разница дневного итога до и после события. Командный XP остаётся целочисленным, сумма сохраняется, остаток получает активный герой.

`LegacyCompetitionRewards` воспроизводит только параметры прежней расчётной модели активного/автоматического испытания. Он не подключён к Меловой дуэли или новой арене. Формулы рейтинга в библиотеке нет; рейтинг, кошелёк, доверие и XP не объединены в один показатель.

Уход возвращает 0 XP и 0 Искр; доверие рассчитывается отдельно. Нулевая XP-дельта сохраняет постоянный прогресс. Отрицательные входы, неверные размеры команды, долг кошелька и арифметическое переполнение отклоняются.

## Запуск проверок

Из каталога `domain`:

```powershell
dotnet --version
dotnet restore Progression.Checks/Progression.Checks.csproj --configfile NuGet.Config
dotnet build Progression.Checks/Progression.Checks.csproj -c Release --no-restore
dotnet run --project Progression.Checks/Progression.Checks.csproj -c Release --no-build --no-restore
```

Runner сверяет границы W и уровней, `2×500 = 1000`, дневные квоты, проигрыш, истощение новизны, нулевые результаты, сумму XP команды и прежний максимум `1115 XP / 95 Искр`. Последнее число относится только к прежней синтетической модели и не является утверждением баланса Меловой дуэли.

## Граница доказательства

Пакет не измеряет шаги, не доказывает носителя, не обрабатывает event_id, не пишет профиль и не выдаёт реальную валюту. Unity, сервер, датчики, рейтинг, новая арена и аппаратная приёмка остаются отдельными работами. DV-T004, T1 и P1 этим модулем не закрываются.
