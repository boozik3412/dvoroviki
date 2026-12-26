"""Render documentation registries from canonical JSON; stdlib only."""
from __future__ import annotations
import argparse
import json
import sys
from pathlib import Path
ROOT = Path(__file__).resolve().parents[1]


def read(name: str) -> list:
    return json.loads((ROOT / "data" / name).read_text(encoding="utf-8"))


def outputs() -> dict[Path, str]:
    reqs, tasks, tests = read("requirements.json"), read("tasks.json"), read("test_cases.json")
    lines = ["# Трассировка требований", "", "Создано из data/requirements.json. Статус относится к решению, не к реализации.", "",
             "| ID | Требование | Статус | Этап | Спецификация | Задачи | Проверки |",
             "|---|---|---|---|---|---|---|"]
    for r in reqs:
        spec = "[" + r["spec"] + "](../" + r["spec"] + ")"
        lines.append("| " + " | ".join([r["id"], r["title"], r["status"], r["stage"], spec,
                                       ", ".join(r["tasks"]), ", ".join(r["tests"])]) + " |")
    lines.append("")
    qa = ["# Матрица проверок", "", "Источник data/test_cases.json. Ни один будущий игровой тест не считается пройденным от наличия этой строки.",
          "Фактические проверки комплекта описаны отдельно в VALIDATION.md.", "",
          "| ID | Сценарий | Предусловие | Действия | Ожидаемый результат | Этап | Статус |",
          "|---|---|---|---|---|---|---|"]
    for t in tests:
        qa.append("| " + " | ".join(t[k] for k in ("id","title","preconditions","steps","expected","stage","status")) + " |")
    qa.append("")
    cards = ["# Задания для Codex", "", "Создано из data/tasks.json; редактировать исходный реестр, затем выполнять render_registers.py --write.",
             "Все карточки planned — канонические шаблоны задания и приёмки. Фактическое выполнение: [координация](../coordination/STATUS.md).",
             "Статус шаблона не подтверждает и не опровергает отдельный технический результат; игровой цикл и приёмка требуют своих доказательств.",
             "Применимость правил и приёмки проверяется перед исполнением; задачи арен требуют DV-T029, интеграции зависят от результатов экспериментов.", ""]
    for task in tasks:
        cards += ['<a id="' + task["id"].lower() + '"></a>', "## " + task["id"] + " — " + task["title"], "",
                  "**Этап:** " + task["stage"] + ". **Статус:** " + task["status"] + ".",
                  "**Результат:** " + task["goal"], "",
                  "**Зависимости:** " + (", ".join(task["depends_on"]) or "Нет в каноническом графе."),
                  "**Контекст:** " + ", ".join("[" + p + "](../" + p + ")" for p in task["context"]),
                  "**Требования:** " + ", ".join(task["requirements"]), "",
                  "**Реализация:**", ""]
        cards += ["- " + s for s in task["implementation"]]
        cards += ["", "**Приёмка:**", ""] + ["- " + s for s in task["acceptance"]]
        cards += ["", "**Сценарии проверки:** " + ", ".join(task["tests"]),
                  "**Границы:** " + task["boundary"],
                  "**Область файлов по шаблону:** " + ", ".join(task["ownership"]) + "; фактический состав и владение проверяются перед исполнением.",
                  "**Материалы:** контекстные спецификации и соответствующий этап data/content_catalog.json.",
                  "**Подтверждение результата:** " + task["evidence"],
                  "**Гипотеза трудоёмкости:** " + task["effort_hypothesis"] + "; не обязательство по сроку.", ""]
        if task.get("proposal_status"):
            cards += ["**Статус предложения:** " + task["proposal_status"] +
                      ". **Ворота перед реализацией:** " + task["implementation_gate"] +
                      "; выбрать арену и актуализировать эту карточку до исполнения.", ""]
    sources = ["# Реестр официальных источников", "", "Дата чтения: 2026-09-11. Сетевые проверки не подтверждают техническую интеграцию.", ""]
    for s in read("sources.json"):
        sources += ["## " + s["id"] + " — " + s["title"], "",
                    "[Официальная страница](" + s["url"] + ")", "",
                    s["claim"] + ".", s["limitation"], ""]
    return {ROOT/"reports"/"TRACEABILITY.md":"\n".join(lines),
            ROOT/"reports"/"TEST_MATRIX.md":"\n".join(qa),
            ROOT/"docs"/"14_tasks.md":"\n".join(cards),
            ROOT/"reports"/"SOURCES.md":"\n".join(sources)}


def main() -> int:
    parser=argparse.ArgumentParser()
    group=parser.add_mutually_exclusive_group()
    group.add_argument("--write",action="store_true")
    group.add_argument("--check",action="store_true")
    args=parser.parse_args()
    stale=[]
    for path,content in outputs().items():
        if args.write:
            if not path.exists() or path.read_text(encoding="utf-8")!=content:
                path.parent.mkdir(parents=True,exist_ok=True)
                path.write_text(content,encoding="utf-8",newline="\n")
        elif not path.exists() or path.read_text(encoding="utf-8")!=content:
            stale.append(str(path.relative_to(ROOT)))
    if stale:
        print("STALE/MISSING: "+", ".join(stale));return 1
    print("PASS: реестры и карточки "+("созданы" if args.write else "совпадают"));return 0


if __name__=="__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    raise SystemExit(main())
