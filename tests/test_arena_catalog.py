from __future__ import annotations
import copy
import json
from pathlib import Path
import sys
import unittest

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "scripts"))
import check_project as checker


class ArenaCatalogTests(unittest.TestCase):
    def setUp(self):
        self.inputs = [json.loads((ROOT / "data" / name).read_text(encoding="utf-8"))
                       for name in ("arena_catalog.json", "tasks.json", "requirements.json",
                                    "test_cases.json", "content_catalog.json")]

    def assert_rejected(self, inputs, fragment):
        errors = checker.validate_arena_catalog(*inputs)
        self.assertTrue(any(fragment in error for error in errors), errors)

    def test_current_catalog_and_traces_are_valid(self):
        self.assertEqual(checker.validate_arena_catalog(*self.inputs), [])

    def test_duplicate_and_eleventh_arena_are_rejected(self):
        for kind in ("id", "name", "eleventh"):
            with self.subTest(kind=kind):
                inputs = copy.deepcopy(self.inputs)
                arenas = inputs[0]["primary_arenas"]
                if kind == "eleventh":
                    extra = copy.deepcopy(arenas[2])
                    extra.update(id="ARENA-011", name="Mastermind")
                    arenas.append(extra)
                    fragment = "exactly ten"
                else:
                    arenas[1][kind] = arenas[0][kind]
                    fragment = "duplicate"
                self.assert_rejected(inputs, fragment)

    def test_mechanic_conflations_are_rejected(self):
        mutations = [(1, "mechanic", "bulls_and_cows"),
                     (4, "mechanic", "close_square_edges"),
                     (5, "mechanic", "solo_fortress"),
                     (5, "opponent", "solo_challenge"),
                     (5, "fairness_profile", "unlimited_modules"),
                     (7, "mechanic", "measured_physical_tag")]
        for index, field, value in mutations:
            with self.subTest(index=index, field=field):
                inputs = copy.deepcopy(self.inputs)
                inputs[0]["primary_arenas"][index][field] = value
                self.assert_rejected(inputs, "arena")

    def test_approval_and_working_classification_stay_distinct(self):
        mutations = [("selection_status", "design_baseline"),
                     ("classification_status", "approved"),
                     ("rules_status", "approved"),
                     ("balance_status", "validated"),
                     ("control_type", "ingenuity")]
        for field, value in mutations:
            with self.subTest(field=field):
                inputs = copy.deepcopy(self.inputs)
                inputs[0]["primary_arenas"][0][field] = value
                self.assert_rejected(inputs, "arena")
        inputs = copy.deepcopy(self.inputs)
        inputs[0]["categories"].pop()
        self.assert_rejected(inputs, "approved categories")

    def test_unapproved_release_assignments_are_rejected(self):
        inputs = copy.deepcopy(self.inputs)
        for arena in inputs[0]["primary_arenas"]:
            arena["release_stage"] = "R1"
        self.assert_rejected(inputs, "unapproved arena release")
        inputs = copy.deepcopy(self.inputs)
        inputs[0]["release_plan_status"] = "approved"
        self.assert_rejected(inputs, "release_plan_status")

    def test_required_modes_scopes_and_measured_carrier_are_protected(self):
        mutations = {"simultaneous_online_coop": False, "simultaneous_online_pvp": False,
                     "automatic_competition": False, "local_coop": False,
                     "ranking_scopes": ["house", "courtyard", "school", "city", "country"],
                     "walk_evidence": "parent_confirmation", "skills_are_child_assessment": True}
        for key, value in mutations.items():
            with self.subTest(key=key):
                inputs = copy.deepcopy(self.inputs)
                inputs[0]["protected_contract"][key] = value
                self.assert_rejected(inputs, "protected contract " + key)

    def test_cooperative_tasks_and_old_proposals_stay_separate(self):
        inputs = copy.deepcopy(self.inputs)
        inputs[0]["cooperative_tasks"].pop()
        self.assert_rejected(inputs, "separate cooperative")
        inputs = copy.deepcopy(self.inputs)
        inputs[0]["primary_arenas"][0]["name"] = "Операция Варежка"
        self.assert_rejected(inputs, "identity/mechanic")
        inputs = copy.deepcopy(self.inputs)
        inputs[0]["legacy_proposals"][0]["status"] = "approved"
        self.assert_rejected(inputs, "legacy proposal state")

    def test_arena_tasks_cannot_bypass_specification_gate(self):
        for task_id in ("DV-T011", "DV-T016", "DV-T017"):
            with self.subTest(task_id=task_id):
                inputs = copy.deepcopy(self.inputs)
                task = next(t for t in inputs[1] if t["id"] == task_id)
                task["depends_on"].remove(task["implementation_gate"])
                self.assert_rejected(inputs, "gate bypass " + task_id)

    def test_first_prototype_requires_author_choice_and_matching_rules(self):
        for field, value in (("arena_id", "ARENA-001"), ("selection_status", "design_baseline"),
                             ("source_quote", ""), ("rules_version", "unversioned")):
            with self.subTest(field=field):
                inputs = copy.deepcopy(self.inputs)
                inputs[0]["first_prototype"][field] = value
                self.assert_rejected(inputs, "first prototype")
        inputs = copy.deepcopy(self.inputs)
        inputs[0]["primary_arenas"][3]["rules_spec"] = "docs/05_competitions.md"
        self.assert_rejected(inputs, "first prototype")

    def test_remaining_specification_and_release_gates_are_preserved(self):
        for task_id, dependency in (("DV-T030", "DV-T029"), ("DV-T022", "DV-T031")):
            with self.subTest(task=task_id):
                inputs = copy.deepcopy(self.inputs)
                task = next(t for t in inputs[1] if t["id"] == task_id)
                task["depends_on"].remove(dependency)
                self.assert_rejected(inputs, "remaining arena gate")

    def test_rules_requirement_cannot_be_promoted_to_author_approval(self):
        for field, value in (("status", "approved"), ("source", "USER-DECISION"),
                             ("spec", "docs/05_competitions.md")):
            with self.subTest(field=field):
                inputs = copy.deepcopy(self.inputs)
                rules = next(r for r in inputs[2] if r["id"] == "REQ-051")
                rules[field] = value
                self.assert_rejected(inputs, "rules requirement")

    def test_catalog_trace_and_content_stage_are_checked(self):
        inputs = copy.deepcopy(self.inputs)
        req = next(r for r in inputs[2] if r["id"] == "REQ-048")
        req["status"] = "design_baseline"
        self.assert_rejected(inputs, "approved requirement trace")
        inputs = copy.deepcopy(self.inputs)
        qa = next(q for q in inputs[3] if q["id"] == "QA-049")
        qa["requirements"].remove("REQ-049")
        self.assert_rejected(inputs, "reverse requirement trace")
        inputs = copy.deepcopy(self.inputs)
        content = next(c for c in inputs[4] if c["id"] == "ARENA-CATALOG-G0")
        content["stage"] = "R1"
        self.assert_rejected(inputs, "cannot imply release readiness")


if __name__ == "__main__":
    unittest.main()
