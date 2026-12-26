from __future__ import annotations
import copy
import json
from pathlib import Path
import sys
import tempfile
import unittest

ROOT=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(ROOT/"scripts"))
import check_project as checker
import simulate_balance as model


def data(name: str) -> object:
    return json.loads((ROOT/"data"/name).read_text(encoding="utf-8"))


class BalanceTests(unittest.TestCase):
    def setUp(self):
        self.b=data("balance.json")
        self.s=data("simulation_scenarios.json")[0]

    def test_daily_oracle(self):
        self.assertEqual(model.daily_maximum(self.b),(1115,95))

    def test_step_boundaries(self):
        expected={0:(0,0,0),1000:(100,10,1000),3000:(300,30,3000),
                  6000:(450,45,4500),9000:(525,52,5250),12000:(525,52,5250)}
        for steps,reward in expected.items():
            with self.subTest(steps=steps):
                self.assertEqual(model.walk_reward(steps,self.b),reward)

    def test_fragmented_walk_has_same_result(self):
        fragments=[3,7,499,1,2500,1,2999,3000,12000]
        total=0
        summed=[0,0,0]
        for count in fragments:
            delta=model.walk_delta(total,count,self.b)
            summed=[a+b for a,b in zip(summed,delta)]
            total+=count
        self.assertEqual(tuple(summed),model.walk_reward(total,self.b))

    def test_negative_or_fractional_steps_rejected(self):
        for value in (-1,0.5,True):
            with self.assertRaises(ValueError):
                model.walk_reward(value,self.b)

    def test_level_edges(self):
        for xp,level in [(0,1),(99,1),(100,2),(4899,7),(4900,8),(12100,12),(1000000,30)]:
            self.assertEqual(model.hero_level(xp,self.b),level)

    def test_team_rounding_conserves_xp(self):
        self.assertEqual(model.split_xp(101,1,self.b),[101])
        self.assertEqual(model.split_xp(101,2,self.b),[80,21])
        self.assertEqual(model.split_xp(101,3,self.b),[81,10,10])
        for value in range(25):
            for size in (1,2,3):
                result=model.split_xp(value,size,self.b)
                self.assertEqual(sum(result),value)
                self.assertTrue(all(v>=0 for v in result))

    def test_story_repeats_keep_lifetime_novelty(self):
        s=copy.deepcopy(self.s)
        s.update(steps=0,puzzles=0,active=0,automatic=0,stories=1)
        rows=model.simulate(self.b,s)
        self.assertEqual([rows[i]["daily_xp"] for i in (0,12,24)],[80,50,30])

    def test_finite_puzzle_catalog(self):
        s=copy.deepcopy(self.s)
        s.update(steps=0,stories=0,active=0,automatic=0,puzzles=10)
        rows=model.simulate(self.b,s)
        self.assertEqual(rows[11]["new_puzzles_used"],36)
        self.assertEqual(rows[12]["daily_xp"],0)

    def test_absence_never_removes_progress(self):
        s=next(s for s in data("simulation_scenarios.json") if s["id"]=="absence")
        rows=model.simulate(self.b,s)
        self.assertEqual(rows[6]["xp"],rows[13]["xp"])
        self.assertEqual(rows[6]["wallet"],rows[13]["wallet"])

    def test_maximizer_cannot_exceed_quotas(self):
        s=next(s for s in data("simulation_scenarios.json") if s["id"]=="maximizer")
        rows=model.simulate(self.b,s)
        self.assertEqual(rows[0]["daily_xp"],1115)
        self.assertTrue(all(row["daily_xp"]<=1115 for row in rows))
        self.assertTrue(all(row["wallet"]>=0 for row in rows))

    def test_paid_power_rejected(self):
        b=copy.deepcopy(self.b);b["economy"]["paid_xp"]=1
        self.assertTrue(any("paid power" in e for e in checker.validate_balance(b)))

    def test_divisor_zero_rejected(self):
        b=copy.deepcopy(self.b);b["steps"]["xp_divisor"]=0
        self.assertTrue(any("divisor zero" in e for e in checker.validate_balance(b)))

    def test_increasing_story_reward_rejected(self):
        b=copy.deepcopy(self.b);b["stories"]["xp"]=[30,50,80]
        self.assertTrue(any("novelty" in e for e in checker.validate_balance(b)))


class RegistryTests(unittest.TestCase):
    def setUp(self):
        self.r,self.t,self.q=data("requirements.json"),data("tasks.json"),data("test_cases.json")

    def test_valid_registry(self):
        self.assertEqual(checker.validate_registries(self.r,self.t,self.q),[])

    def test_duplicate_requirement_detected(self):
        self.r.append(copy.deepcopy(self.r[0]))
        self.assertTrue(any("duplicate" in e for e in checker.validate_registries(self.r,self.t,self.q)))

    def test_missing_approved_choice_detected(self):
        self.r[0]["status"]="design_baseline"
        self.assertTrue(any("approved choice" in e for e in checker.validate_registries(self.r,self.t,self.q)))

    def test_dependency_cycle_detected(self):
        self.t[0]["depends_on"]=["DV-T002"]
        self.assertTrue(any("cycle" in e for e in checker.validate_registries(self.r,self.t,self.q)))

    def test_missing_dependency_detected(self):
        self.t[0]["depends_on"]=["DV-T999"]
        self.assertTrue(any("missing dependency" in e for e in checker.validate_registries(self.r,self.t,self.q)))

    def test_later_stage_dependency_detected(self):
        self.t[0]["depends_on"]=["DV-T022"]
        self.assertTrue(any("later-stage" in e for e in checker.validate_registries(self.r,self.t,self.q)))

    def test_broken_reverse_trace_detected(self):
        self.t[0]["requirements"]=[]
        self.assertTrue(any("trace broken" in e for e in checker.validate_registries(self.r,self.t,self.q)))

    def test_runtime_pass_cannot_be_inferred(self):
        self.q[0]["status"]="PASS"
        self.assertTrue(any("runtime test status" in e for e in checker.validate_registries(self.r,self.t,self.q)))

    def test_empty_acceptance_detected(self):
        self.t[0]["acceptance"]=[]
        self.assertTrue(any("empty task" in e for e in checker.validate_registries(self.r,self.t,self.q)))


class PuzzleAndLinkTests(unittest.TestCase):
    def test_authored_puzzles_are_solvable(self):
        for puzzle in data("puzzle_fixtures.json"):
            self.assertEqual(checker.validate_puzzle(puzzle),[])

    def test_unreachable_map_detected(self):
        puzzle=copy.deepcopy(data("puzzle_fixtures.json")[0])
        puzzle["blocked"]=[[0,1],[1,0]]
        self.assertTrue(any("unreachable" in e for e in checker.validate_puzzle(puzzle)))

    def test_invalid_path_detected(self):
        puzzle=copy.deepcopy(data("puzzle_fixtures.json")[0])
        puzzle["solution"]=["L"]
        self.assertTrue(any("collision" in e for e in checker.validate_puzzle(puzzle)))

    def test_missing_local_link_detected(self):
        with tempfile.TemporaryDirectory() as temp:
            root=Path(temp)
            page=root/"a.md";page.write_text("[missing](missing.md)",encoding="utf-8")
            self.assertTrue(any("broken link" in e for e in checker.link_errors(page,root)))

    def test_outside_workspace_link_detected(self):
        with tempfile.TemporaryDirectory() as temp:
            root=Path(temp)
            page=root/"a.md";page.write_text("[outside](../outside.md)",encoding="utf-8")
            self.assertTrue(any("outside workspace" in e for e in checker.link_errors(page,root)))

    def test_explicit_anchor(self):
        with tempfile.TemporaryDirectory() as temp:
            root=Path(temp)
            (root/"b.md").write_text('<a id="dv-t001"></a>\n# B',encoding="utf-8")
            page=root/"a.md";page.write_text("[task](b.md#dv-t001)",encoding="utf-8")
            self.assertEqual(checker.link_errors(page,root),[])


if __name__=="__main__":
    unittest.main()

