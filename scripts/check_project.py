"""Checks the GDD package. Does not run the mobile game."""
from __future__ import annotations
import argparse
from collections import deque
from datetime import datetime, timezone
import hashlib
import json
from pathlib import Path
import re
import sys
from urllib.parse import unquote
from simulate_balance import daily_maximum, walk_reward
import render_registers
import simulate_balance

ROOT = Path(__file__).resolve().parents[1]
STAGES = {"G0": 0, "T1": 1, "P1": 2, "P2": 3, "R1": 4, "R2": 5, "R3": 6}
REQUIRED_DOCS = ["README.md", "GDD.md", "AGENTS.md", "CLAUDE.md"] + [
    "docs/" + name for name in (
        "00_contract.md","01_scenarios.md","02_hero_world.md",
        "03_activity_expeditions.md","04_reading_puzzles.md","05_competitions.md",
        "06_social_parent.md","07_economy.md","08_ux_art_content.md",
        "09_architecture.md","10_api_data.md","11_sources_constraints.md",
        "12_experiments.md","13_roadmap.md","14_tasks.md","15_qa.md",
        "16_decisions.md","17_prototype_content.md","20_arena_catalog.md")]
SAFE_DIRS = ("docs", "data", "scripts", "tests", "reports", "sources")
LINK = re.compile(r'\[[^\]\n]*\]\(([^)]+)\)')


def read_json(path: Path) -> object:
    return json.loads(path.read_text(encoding="utf-8"))


def index_records(records: list[dict], prefix: str) -> tuple[dict, list[str]]:
    index, errors = {}, []
    for record in records:
        key = record.get("id", "")
        if not re.fullmatch(re.escape(prefix) + r"\d{3}", key):
            errors.append("invalid id " + key)
        if key in index:
            errors.append("duplicate " + key)
        index[key] = record
    return index, errors


def validate_registries(reqs: list[dict], tasks: list[dict], tests: list[dict]) -> list[str]:
    ri, errors = index_records(reqs, "REQ-")
    ti, e = index_records(tasks, "DV-T"); errors += e
    qi, e = index_records(tests, "QA-"); errors += e
    for i in range(1, 22):
        key = f"REQ-{i:03}"
        if key not in ri or ri[key].get("status") != "approved":
            errors.append("missing approved choice " + key)
    for req in reqs:
        if req.get("stage") not in STAGES or req.get("status") not in {
            "approved","design_baseline","research_required","deferred","superseded"}:
            errors.append("invalid requirement state " + req["id"])
        if not req.get("source") or not req.get("spec"):
            errors.append("missing requirement origin/spec " + req["id"])
        if not req.get("tasks") or not req.get("tests"):
            errors.append("uncovered " + req["id"])
        for task in req.get("tasks", []):
            if task not in ti or req["id"] not in ti[task].get("requirements", []):
                errors.append("task trace broken " + req["id"] + "/" + task)
        for test in req.get("tests", []):
            if test not in qi or req["id"] not in qi[test].get("requirements", []):
                errors.append("test trace broken " + req["id"] + "/" + test)
    for task in tasks:
        for field in ("title","stage","goal","implementation","acceptance","context",
                      "ownership","boundary","evidence","requirements","tests"):
            if not task.get(field):
                errors.append("empty task " + task["id"] + "/" + field)
        if task.get("status") != "planned":
            errors.append("game task cannot be marked implemented by GDD " + task["id"])
        if task.get("stage") not in STAGES:
            errors.append("invalid task stage " + task["id"])
        for req in task.get("requirements", []):
            if req not in ri or task["id"] not in ri[req].get("tasks", []):
                errors.append("reverse task trace broken " + task["id"] + "/" + req)
        for test in task.get("tests", []):
            if test not in qi:
                errors.append("missing task test " + test)
        for dep in task.get("depends_on", []):
            if dep not in ti:
                errors.append("missing dependency " + dep)
            elif STAGES.get(ti[dep]["stage"], 99) > STAGES.get(task["stage"], -1):
                errors.append("later-stage dependency " + task["id"] + "/" + dep)
    states = {}
    def visit(key: str) -> None:
        if states.get(key) == 1:
            errors.append("dependency cycle " + key)
            return
        if states.get(key) == 2:
            return
        states[key] = 1
        for dep in ti[key].get("depends_on", []):
            if dep in ti:
                visit(dep)
        states[key] = 2
    for key in ti:
        visit(key)
    for test in tests:
        for field in ("title","preconditions","steps","expected","stage","requirements"):
            if not test.get(field):
                errors.append("empty test " + test["id"] + "/" + field)
        if test.get("status") != "NOT_RUN":
            errors.append("runtime test status must not be inferred " + test["id"])
        for req in test.get("requirements", []):
            if req not in ri or test["id"] not in ri[req].get("tests", []):
                errors.append("reverse test trace broken " + test["id"] + "/" + req)
    return errors


def validate_arena_catalog(catalog: dict, tasks: list[dict], reqs: list[dict],
                           tests: list[dict], contents: list[dict]) -> list[str]:
    """Guard the bounded DEC-015/016 contract, not gameplay or release readiness."""
    errors = []
    expected_states = {
        "schema_version": 1, "selection_status": "approved", "selection_decision": "DEC-015",
        "category_status": "approved", "classification_status": "design_baseline",
        "classification_decision": "DEC-016", "release_plan_status": "partial_first_prototype_selected",
        "implementation_gate": "DV-T029", "spec": "docs/20_arena_catalog.md"}
    for key, expected in expected_states.items():
        if catalog.get(key) != expected:
            errors.append("arena catalog state " + key)
    source = catalog.get("source", {})
    if (source.get("task_id") != "REDACTED"
            or not source.get("received_at_utc") or not source.get("quote")):
        errors.append("arena approval provenance missing")
    first = catalog.get("first_prototype", {})
    first_expected = {"arena_id": "ARENA-004", "stage": "P1", "selection_status": "approved",
                      "decision_id": "DEC-017", "source_kind": "direct_user_answer",
                      "source_quote": "Меловая дуэль — крестики-нолики",
                      "rules_version": "chalk-duel-0.1.0", "rules_status": "design_baseline",
                      "spec": "docs/22_chalk_duel_spec.md", "implementation_status": "not_started",
                      "remaining_release_plan_task": "DV-T031"}
    for key, expected in first_expected.items():
        if first.get(key) != expected:
            errors.append("arena first prototype " + key)
    if not first.get("received_at_utc"):
        errors.append("arena first prototype provenance missing")
    categories = catalog.get("categories", [])
    if categories != [{"id": "ingenuity", "name": "Смекалка"},
                      {"id": "speed", "name": "Скорость"},
                      {"id": "knowledge", "name": "Знания"}]:
        errors.append("arena approved categories changed")
    # Mechanic identifiers preserve distinctions explicitly requested in DEC-015.
    expected_arenas = {
        "ARENA-001": ("Морской бой", "ingenuity", "turn_based", "hidden_fleet", "equal_rules_information"),
        "ARENA-002": ("Дуэль Искр", "ingenuity", "turn_based", "match3_shared_board", "equal_rules_information"),
        "ARENA-003": ("Тайный код", "ingenuity", "turn_based", "bulls_and_cows", "equal_rules_information"),
        "ARENA-004": ("Меловая дуэль", "ingenuity", "turn_based", "noughts_and_crosses", "equal_rules_information"),
        "ARENA-005": ("Точки", "ingenuity", "turn_based", "surround_opponent_points", "equal_rules_information"),
        "ARENA-006": ("Автоматика", "ingenuity", "automatic", "robot_programming_pvp", "equal_robot_budget_class"),
        "ARENA-007": ("Захват земли", "speed", "realtime", "trail_territory_capture", "hero_preparation_pending"),
        "ARENA-008": ("Салочки", "speed", "realtime", "digital_tag", "hero_preparation_pending"),
        "ARENA-009": ("Балда", "knowledge", "turn_based", "add_letter_make_word", "equal_rules_information"),
        "ARENA-010": ("Потерянное слово", "knowledge", "turn_based", "restore_hidden_word", "equal_rules_information")}
    arenas = catalog.get("primary_arenas", [])
    ai, e = index_records(arenas, "ARENA-"); errors += e
    if len(arenas) != 10 or set(ai) != set(expected_arenas):
        errors.append("arena primary set must contain exactly ten approved arenas")
    names = [a.get("name") for a in arenas]
    if len(names) != len(set(names)):
        errors.append("duplicate arena name")
    for arena in arenas:
        key = arena["id"]
        fields = ("name", "skill_category", "control_type", "mechanic", "fairness_profile")
        if tuple(arena.get(f) for f in fields) != expected_arenas.get(key):
            errors.append("arena identity/mechanic/classification mismatch " + key)
        for field, expected in (("selection_status", "approved"),
                                ("classification_status", "design_baseline"),
                                ("rules_status", "design_baseline" if key == "ARENA-004" else "spec_pending"),
                                ("balance_status", "research_required"),
                                ("opponent", "other_player")):
            if arena.get(field) != expected:
                errors.append("arena state " + key + "/" + field)
        if "release_stage" not in arena or arena["release_stage"] != ("P1" if key == "ARENA-004" else None):
            errors.append("unapproved arena release stage " + key)
        if key == "ARENA-004" and (arena.get("rules_version") != first_expected["rules_version"]
                                    or arena.get("rules_spec") != first_expected["spec"]):
            errors.append("arena first prototype rules mismatch")
        if arena.get("secondary_skills") != (["ingenuity"] if key == "ARENA-007" else []):
            errors.append("arena secondary classification " + key)
        if not arena.get("summary"):
            errors.append("arena mechanic description missing " + key)
    protected = {
        "required_release": "R1", "simultaneous_online_pvp": True, "simultaneous_online_coop": True,
        "automatic_competition": True, "local_coop": True,
        "ranking_scopes": ["house", "courtyard", "school", "district", "city", "country"],
        "walk_evidence": "measured_steps_single_carrier", "skills_are_child_assessment": False,
        "paid_advantage": False}
    for key, expected in protected.items():
        actual = catalog.get("protected_contract", {}).get(key)
        if actual != expected or type(actual) is not type(expected):
            errors.append("arena protected contract " + key)
    coop = catalog.get("cooperative_tasks", [])
    if (len(coop) != 2 or {(c.get("name"), c.get("mode")) for c in coop} != {
            ("Операция Варежка", "online_coop"), ("Разделённый код", "local_coop")}):
        errors.append("arena separate cooperative tasks changed")
    for record in coop:
        if (record.get("catalog_role") != "separate_cooperative_task"
                or record.get("status") != "design_baseline"):
            errors.append("arena cooperative task state " + record.get("id", ""))
    legacy = catalog.get("legacy_proposals", [])
    if len(legacy) != 2 or {p.get("name") for p in legacy} != {"Прорыв", "Крепость из коробок"}:
        errors.append("arena legacy proposals lost")
    for record in legacy:
        if record.get("status") != "superseded_primary" or record.get("role") != "prototype_proposal":
            errors.append("arena legacy proposal state " + record.get("id", ""))
    ti = {t["id"]: t for t in tasks}
    gate = ti.get("DV-T029", {})
    if gate.get("stage") != "G0" or gate.get("status") != "planned":
        errors.append("arena specification gate missing or misrepresented")
    task_gates = {"DV-T011": ("DV-T029", "selected_first_prototype"),
                  "DV-T016": ("DV-T029", "design_baseline_followup"),
                  "DV-T017": ("DV-T030", "requires_dedicated_specification")}
    for key, (dependency, proposal_state) in task_gates.items():
        task = ti.get(key, {})
        if (dependency not in task.get("depends_on", [])
                or task.get("implementation_gate") != dependency
                or task.get("proposal_status") != proposal_state):
            errors.append("arena implementation gate bypass " + key)
    for key, dependency in (("DV-T030", "DV-T029"), ("DV-T022", "DV-T031")):
        if dependency not in ti.get(key, {}).get("depends_on", []):
            errors.append("remaining arena gate " + key)
    ri = {r["id"]: r for r in reqs}
    qi = {q["id"]: q for q in tests}
    for key in ("REQ-048", "REQ-049"):
        req = ri.get(key, {})
        if (req.get("status") != "approved" or "DV-T029" not in req.get("tasks", [])
                or "QA-049" not in req.get("tests", [])):
            errors.append("arena approved requirement trace " + key)
        if key not in gate.get("requirements", []) or key not in qi.get("QA-049", {}).get("requirements", []):
            errors.append("arena reverse requirement trace " + key)
    selected = ri.get("REQ-050", {})
    if (selected.get("status") != "approved" or "DV-T011" not in selected.get("tasks", [])
            or "QA-049" not in selected.get("tests", []) or "REQ-050" not in gate.get("requirements", [])):
        errors.append("arena first prototype requirement trace")
    rules_requirement = ri.get("REQ-051", {})
    if (rules_requirement.get("status") != "design_baseline"
            or rules_requirement.get("source") != "DESIGN/DEC-018/chalk-duel-0.1.0"
            or rules_requirement.get("spec") != "docs/22_chalk_duel_spec.md"):
        errors.append("arena first prototype rules requirement must remain design baseline")
    ci = {c["id"]: c for c in contents}
    entry = ci.get("ARENA-CATALOG-G0", {})
    if (entry.get("quantity") != 10 or entry.get("stage") != "G0"
            or entry.get("status") != "spec_pending"
            or entry.get("release_plan_status") != "partial_first_prototype_selected"):
        errors.append("arena content reference cannot imply release readiness")
    for key in ("MINIGAME-P1", "MODES-R1"):
        if ci.get(key, {}).get("status") != "prototype_proposal":
            errors.append("arena old content plan must remain prototype " + key)
    return errors


def validate_balance(balance: dict) -> list[str]:
    errors = []
    def inspect(value: object, path: str) -> None:
        if isinstance(value, dict):
            for k, v in value.items():
                inspect(v, path + "/" + k)
        elif isinstance(value, list):
            for i, v in enumerate(value):
                inspect(v, path + "/" + str(i))
        elif isinstance(value, (int, float)) and (type(value) is not int or value < 0):
            errors.append("balance must use nonnegative integers " + path)
    inspect(balance, "")
    if errors:
        return errors
    try:
        if balance["hero"]["xp_coefficient"] <= 0:
            errors.append("xp coefficient zero")
        if balance["steps"]["xp_divisor"] <= 0 or balance["steps"]["sparks_divisor"] <= 0:
            errors.append("step divisor zero")
        if not 0 < balance["hero"]["primary_share_percent"] <= 100:
            errors.append("invalid squad share")
        if balance["stories"]["xp"] != sorted(balance["stories"]["xp"], reverse=True):
            errors.append("story novelty must not increase")
        for field in ("paid_xp","paid_sparks"):
            if balance["economy"][field] != 0:
                errors.append("paid power forbidden")
        if balance["expedition"]["extra_xp"] or balance["expedition"]["extra_sparks"]:
            errors.append("expedition double reward")
        if balance["day_timezone"] != "UTC":
            errors.append("game day differs from documented contract")
        if balance["status"] != "design_baseline":
            errors.append("unverified balance cannot claim validation")
    except (KeyError, TypeError) as exc:
        errors.append("balance schema " + str(exc))
    return errors


MOVES = {"U": (0,-1), "R": (1,0), "D": (0,1), "L": (-1,0)}


def validate_puzzle(puzzle: dict) -> list[str]:
    errors = []
    n = puzzle["size"]
    start, goal = tuple(puzzle["start"]), tuple(puzzle["goal"])
    blocked = {tuple(p) for p in puzzle["blocked"]}
    valid = lambda p: 0 <= p[0] < n and 0 <= p[1] < n and p not in blocked
    if not valid(start) or not valid(goal):
        return ["invalid puzzle endpoints " + puzzle["id"]]
    q, seen = deque([start]), {start}
    while q:
        x,y = q.popleft()
        for dx,dy in MOVES.values():
            dest=x+dx,y+dy
            if valid(dest) and dest not in seen:
                seen.add(dest); q.append(dest)
    if goal not in seen:
        errors.append("unreachable puzzle " + puzzle["id"])
    pos=start
    if not 1 <= len(puzzle["solution"]) <= 12:
        errors.append("invalid solution length " + puzzle["id"])
    for command in puzzle["solution"]:
        if command not in MOVES:
            errors.append("invalid puzzle command " + puzzle["id"]); break
        dx,dy=MOVES[command]
        pos=pos[0]+dx,pos[1]+dy
        if not valid(pos):
            errors.append("solution collision " + puzzle["id"]); break
    if pos != goal:
        errors.append("solution misses goal " + puzzle["id"])
    return errors


def owned_files(root: Path) -> list[Path]:
    result = [p for p in root.iterdir() if p.is_file() and p.suffix in (".md", ".json")]
    for directory in SAFE_DIRS:
        base=root/directory
        if base.exists():
            result += [p for p in base.rglob("*") if p.is_file()
                       and p.suffix in (".md",".json",".py",".csv")
                       and "__pycache__" not in p.parts
                       and "secrets" not in p.parts
                       and not p.name.startswith(".env")]
    return sorted(set(result))


def link_errors(path: Path, root: Path) -> list[str]:
    errors=[]
    text=path.read_text(encoding="utf-8")
    for raw in LINK.findall(text):
        link=raw.strip("<>")
        if re.match(r"^[a-zA-Z]+://",link) or link.startswith("mailto:"):
            continue
        local, _, anchor=unquote(link).partition("#")
        target=(path.parent/local).resolve() if local else path.resolve()
        if not target.is_relative_to(root.resolve()):
            errors.append("outside workspace link " + str(path.relative_to(root)) + "/" + link)
            continue
        if not target.exists():
            errors.append("broken link " + str(path.relative_to(root)) + "/" + link)
            continue
        if anchor and target.suffix==".md":
            content=target.read_text(encoding="utf-8")
            anchors=set(re.findall(r'<a id="([^"]+)"',content))
            for heading in re.findall(r"^#{1,6}\s+(.+)$",content,re.M):
                slug=re.sub(r"[^\w\- ]","",heading.lower()).replace(" ","-")
                anchors.add(slug)
            if anchor not in anchors:
                errors.append("missing anchor " + link)
    return errors


def check(root: Path = ROOT) -> tuple[list[str], dict]:
    errors=[]
    for name in REQUIRED_DOCS:
        if not (root/name).is_file():
            errors.append("missing required " + name)
    reqs=read_json(root/"data/requirements.json")
    tasks=read_json(root/"data/tasks.json")
    tests=read_json(root/"data/test_cases.json")
    errors += validate_registries(reqs,tasks,tests)
    arenas=read_json(root/"data/arena_catalog.json")
    contents=read_json(root/"data/content_catalog.json")
    errors += validate_arena_catalog(arenas,tasks,reqs,tests,contents)
    balance=read_json(root/"data/balance.json")
    errors += validate_balance(balance)
    for p in read_json(root/"data/puzzle_fixtures.json"):
        errors += validate_puzzle(p)
    for record in reqs:
        if not (root/record["spec"]).is_file():
            errors.append("missing specification " + record["id"])
    for task in tasks:
        for context in task["context"]:
            if not (root/context).is_file():
                errors.append("missing task context " + task["id"])
    for record in contents:
        if record["status"] == "published" and (
            record["editorial_status"] != "approved" or record["rights_status"] != "approved"):
            errors.append("unapproved published content " + record["id"])
        if not (root/record["spec"]).is_file():
            errors.append("missing content specification " + record["id"])
    a,b=root/"AGENTS.md",root/"CLAUDE.md"
    if a.exists() and b.exists():
        if a.read_bytes()!=b.read_bytes():
            errors.append("AGENTS/CLAUDE differ")
        if len(a.read_bytes())>32768:
            errors.append("project instructions exceed 32 KiB")
    prov=read_json(root/"data/provenance.json")
    if hashlib.sha256((root/prov["source"]).read_bytes()).hexdigest()!=prov["sha256"]:
        errors.append("source summary hash mismatch")
    files=owned_files(root)
    for path in files:
        if path.suffix==".md" and "sources" not in path.relative_to(root).parts:
            errors += link_errors(path,root)
    for path,content in render_registers.outputs().items():
        if not path.exists() or path.read_text(encoding="utf-8")!=content:
            errors.append("stale generated register " + path.name)
    for path,content in simulate_balance.render_outputs(balance,read_json(root/"data/simulation_scenarios.json")).items():
        if not path.exists() or path.read_text(encoding="utf-8")!=content:
            errors.append("stale balance report " + path.name)
    checks_path=root/"reports/source_checks.json"
    sources=read_json(root/"data/sources.json")
    if not checks_path.exists():
        errors.append("missing source checks")
    else:
        checks=read_json(checks_path)
        by_id={item["id"]:item for item in checks["sources"]}
        for source in sources:
            if source["id"] not in by_id or by_id[source["id"]]["status"]!="checked":
                errors.append("source not checked " + source["id"])
    stats={"requirements":len(reqs),"approved_choices":sum(r["status"]=="approved" for r in reqs),
           "tasks":len(tasks),"test_scenarios":len(tests),"primary_arenas":len(arenas["primary_arenas"]),
           "puzzle_fixtures":len(read_json(root/"data/puzzle_fixtures.json")),
           "sources":len(sources),"files":len(files),"daily_max":list(daily_maximum(balance)),
           "mobile_runtime":"NOT_RUN","family_pilot":"NOT_RUN","store_acceptance":"NOT_RUN"}
    return errors,stats


def write_report(errors: list[str], stats: dict) -> None:
    timestamp=datetime.now(timezone.utc).isoformat()
    record={"checked_at":timestamp,"scope":"documentation_and_design_model_only",
            "status":"PASS" if not errors else "FAIL","stats":stats,"errors":errors}
    (ROOT/"reports/validation.json").write_text(json.dumps(record,ensure_ascii=False,indent=2)+"\n",encoding="utf-8",newline="\n")
    lines=["# Проверка комплекта GDD", "", "Дата UTC: "+timestamp, "",
           "**Результат: "+record["status"]+" — только документация и расчётная модель.**", "",
           "| Проверено | Количество |","|---|---:|"]
    for key in ("requirements","approved_choices","tasks","test_scenarios","primary_arenas","puzzle_fixtures","sources","files"):
        lines.append("| "+key+" | "+str(stats[key])+" |")
    lines += ["", "Проверены структура/ссылки, граф зависимостей, трассировка, зеркала, происхождение саммари, каталог десяти арен и его ограничения, достижимость карт и воспроизводимость численных отчётов.",
              "Этот прогон не проверяет игровой runtime, сервер, датчики, реальные семьи, визуальную приёмку или магазины. Их фактические результаты — в [координации](../coordination/STATUS.md).",
              "Карточки QA описывают будущую приёмку; наличие карточки не означает выполнение сценария.", "",
              "## Команды", "", "- python scripts/check_project.py --report",
              "- python -m unittest discover -s tests -v",
              "- python scripts/simulate_balance.py --check",
              "- python scripts/render_registers.py --check", "",
              "Исходный прогон: checks_execution.json. Проверки обновления каталога арен: [ARENAS_REVIEW.md](ARENAS_REVIEW.md).",
              "Проверка источников: source_checks.json. Численные результаты: BALANCE_REPORT.md.", ""]
    if errors:
        lines += ["## Ошибки",""]+["- "+e for e in errors]+[""]
    (ROOT/"reports/VALIDATION.md").write_text("\n".join(lines),encoding="utf-8",newline="\n")


def main() -> int:
    parser=argparse.ArgumentParser()
    parser.add_argument("--report",action="store_true")
    args=parser.parse_args()
    try:
        errors,stats=check()
    except (KeyError,TypeError,ValueError,OSError) as exc:
        print("FAIL: malformed or missing input: "+str(exc));return 1
    # Report can create the documented entry point on its first run.
    if args.report and not (ROOT/"reports/VALIDATION.md").exists():
        errors=[e for e in errors if "reports/VALIDATION.md" not in e]
        write_report(errors,stats)
        errors,stats=check()
    if args.report:
        write_report(errors,stats)
    for error in errors:
        print("FAIL: "+error)
    print(("PASS" if not errors else "FAIL")+": "+json.dumps(stats,ensure_ascii=False))
    return 1 if errors else 0


if __name__=="__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    raise SystemExit(main())
