"""Deterministic design model; never a runtime or health study."""
from __future__ import annotations
import argparse
import csv
import hashlib
import io
import json
import math
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def load_data(name: str) -> object:
    return json.loads((ROOT / "data" / name).read_text(encoding="utf-8"))


def weighted_quarters(steps: int, balance: dict) -> int:
    if type(steps) is not int or steps < 0:
        raise ValueError("steps must be a non-negative integer")
    remaining = steps
    result = 0
    for band in balance["steps"]["bands"]:
        used = min(remaining, band["count"])
        result += used * band["quarter_weight"]
        remaining -= used
    return result


def walk_reward(steps: int, balance: dict) -> tuple[int, int, int]:
    q = weighted_quarters(steps, balance)
    return (q // (4 * balance["steps"]["xp_divisor"]),
            q // (4 * balance["steps"]["sparks_divisor"]), q // 4)


def walk_delta(before: int, addition: int, balance: dict) -> tuple[int, int, int]:
    old = walk_reward(before, balance)
    new = walk_reward(before + addition, balance)
    return tuple(n - o for n, o in zip(new, old))


def hero_level(xp: int, balance: dict) -> int:
    if type(xp) is not int or xp < 0:
        raise ValueError("xp must be a non-negative integer")
    return min(balance["hero"]["max_level"],
               math.isqrt(xp // balance["hero"]["xp_coefficient"]) + 1)


def split_xp(xp: int, size: int, balance: dict) -> list[int]:
    if type(xp) is not int or xp < 0 or size not in (1, 2, 3):
        raise ValueError("invalid XP or squad size")
    if size == 1:
        return [xp]
    active = xp * balance["hero"]["primary_share_percent"] // 100
    each = (xp - active) // (size - 1)
    return [xp - each * (size - 1)] + [each] * (size - 1)


def daily_maximum(balance: dict) -> tuple[int, int]:
    steps = sum(b["count"] for b in balance["steps"]["bands"])
    xp, sparks, _ = walk_reward(steps, balance)
    for key in ("stories", "puzzles", "active", "automatic"):
        rule = balance[key]
        value = rule["xp"][0] if key == "stories" else rule.get("xp", rule.get("base_xp", 0))
        value += rule.get("win_bonus", 0)
        xp += rule["daily_limit"] * value
        sparks += rule["daily_limit"] * rule["sparks"]
    return xp, sparks


def simulate(balance: dict, scenario: dict, days: int = 30) -> list[dict]:
    if days < 1:
        raise ValueError("days must be positive")
    total_xp = total_sparks = spent = exp = 0
    readings = [0] * balance["stories"]["catalog_families"]
    story_cursor = new_puzzles = 0
    played = {"active": 0, "automatic": 0}
    purchases = list(balance["economy"]["planned_purchases"])
    next_purchase = 0
    snapshots = []
    team_day = None
    for day in range(1, days + 1):
        day_xp = day_sparks = 0
        if day not in scenario["absent_days"]:
            steps = scenario["steps"] if day % scenario["walk_every"] == 0 else 0
            dx, ds, dp = walk_reward(steps, balance)
            day_xp += dx
            day_sparks += ds
            exp += dp
            count = min(scenario["stories"], balance["stories"]["daily_limit"])
            for _ in range(count):
                family = story_cursor % len(readings)
                story_cursor += 1
                occurrence = readings[family]
                day_xp += balance["stories"]["xp"][min(occurrence, 2)]
                day_sparks += balance["stories"]["sparks"]
                readings[family] += 1
            count = min(scenario["puzzles"], balance["puzzles"]["daily_limit"],
                        balance["puzzles"]["catalog_unique"] - new_puzzles)
            day_xp += count * balance["puzzles"]["xp"]
            day_sparks += count * balance["puzzles"]["sparks"]
            new_puzzles += count
            for key in ("active", "automatic"):
                count = min(scenario[key], balance[key]["daily_limit"])
                previous = played[key]
                played[key] += count
                wins = math.floor(played[key] * scenario["win_rate"]) - math.floor(previous * scenario["win_rate"])
                day_xp += count * balance[key]["base_xp"] + wins * balance[key]["win_bonus"]
                day_sparks += count * balance[key]["sparks"]
        total_xp += day_xp
        total_sparks += day_sparks
        if team_day is None and hero_level(total_xp, balance) >= balance["hero"]["team_unlock"]:
            team_day = day
        while next_purchase < len(purchases) and total_sparks - spent >= purchases[next_purchase]:
            spent += purchases[next_purchase]
            next_purchase += 1
        snapshots.append({
            "scenario": scenario["id"], "title": scenario["title"], "day": day,
            "xp": total_xp, "level_solo": hero_level(total_xp, balance),
            "sparks_earned": total_sparks, "sparks_spent": spent, "wallet": total_sparks - spent,
            "expedition_progress": exp,
            "first_region_nodes": sum(exp >= n for n in balance["expedition"]["node_thresholds"]),
            "team_threshold_day": team_day,
            "daily_xp": day_xp, "new_puzzles_used": new_puzzles
        })
    return snapshots


def render_outputs(balance: dict, scenarios: list[dict]) -> dict[Path, str]:
    rows = []
    for scenario in scenarios:
        rows.extend(row for row in simulate(balance, scenario) if row["day"] in (1, 7, 30))
    stream = io.StringIO(newline="")
    writer = csv.DictWriter(stream, fieldnames=list(rows[0]), lineterminator="\n")
    writer.writeheader()
    writer.writerows(rows)
    digest = hashlib.sha256(json.dumps({"balance": balance, "scenarios": scenarios},
                                      ensure_ascii=False, sort_keys=True).encode("utf-8")).hexdigest()
    maximum = daily_maximum(balance)
    lines = [
        "# Расчёт стартового баланса", "",
        "Версия: " + balance["version"] + ". Модель: детерминированная, синтетическая, 30 суток.",
        "Входные параметры SHA-256: " + digest, "",
        "Это арифметическая проверка дизайна. Реальные дети, датчики, матчи и удержание здесь не измерены.",
        "Уровень считается для одного героя; открытие команды отмечено, но дальнейшее распределение не моделируется.",
        "Запас контента конечный: 12 историй по кругу и 36 новых задач. Порог команды — уровень 8.",
        "Модель учитывает покупки украшений 30 → 60 → 120 Искр; награды ухода/платных дополнений равны нулю.", "",
        "| Сценарий | День | XP | Уровень соло | Искры получено | Кошелёк | Узлы 1 региона | День порога команды |",
        "|---|---:|---:|---:|---:|---:|---:|---:|"
    ]
    for row in rows:
        team = str(row["team_threshold_day"]) if row["team_threshold_day"] is not None else "не достигнут"
        lines.append("| " + " | ".join(str(v) for v in (
            row["title"], row["day"], row["xp"], row["level_solo"],
            row["sparks_earned"], row["wallet"], row["first_region_nodes"], team)) + " |")
    lines += ["", "## Арифметические выводы", "",
              f"- Верхняя дневная награда при новизне и победах: {maximum[0]} XP и {maximum[1]} Искр.",
              "- Дробление прогулки не повышает итог: награждается разница накопленных округлённых значений.",
              "- Отсутствие не уменьшает накопленное; проигрыши оставляют положительный прогресс.",
              "- Максимизация упирается в квоты и конечный запас новизны, а не создаёт бесконечные выплаты.",
              "- По этим числам нельзя заключить, что баланс интересен или безопасен для реального ребёнка.",
              "", "Команда: python scripts/simulate_balance.py --write; проверка: та же команда с --check.", ""]
    return {ROOT / "reports" / "balance_results.csv": stream.getvalue(),
            ROOT / "reports" / "BALANCE_REPORT.md": "\n".join(lines)}


def main() -> int:
    parser = argparse.ArgumentParser()
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--write", action="store_true")
    mode.add_argument("--check", action="store_true")
    args = parser.parse_args()
    outputs = render_outputs(load_data("balance.json"), load_data("simulation_scenarios.json"))
    errors = []
    for path, content in outputs.items():
        if args.write:
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(content, encoding="utf-8", newline="\n")
        elif not path.exists() or path.read_text(encoding="utf-8") != content:
            errors.append(path.name)
    if errors:
        print("STALE/MISSING: " + ", ".join(errors))
        return 1
    print("PASS: 7 сценариев × 3 контрольных дня; производные таблицы " + ("созданы" if args.write else "совпадают"))
    return 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    raise SystemExit(main())
