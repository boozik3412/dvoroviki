using System.Text.Json;
using Dvoroviki.R1;

namespace Dvoroviki.R1.Checks.Proposals;

public sealed class ProposalChecks(string root,Action<bool,string> check)
{
    private static ProposedRobot Shield(int x=1,int y=2,int energy=3)=>new([ProposedAction.Move,ProposedAction.Impulse,ProposedAction.Shield],[new(ProposedCondition.Always,0,ProposedAction.Shield),new(ProposedCondition.Always,0,ProposedAction.Impulse)],x,y,12,energy);
    private static ProposedRobot Aggressive(int x=5,int y=2)=>new([ProposedAction.Move,ProposedAction.Impulse],[new(ProposedCondition.EnemyWithin2,0,ProposedAction.Impulse),new(ProposedCondition.Always,0,ProposedAction.Move)],x,y);
    private static ProposedRobot Wait(int x,int y)=>new([ProposedAction.Move,ProposedAction.Impulse],[new(ProposedCondition.HpAtMost,1,ProposedAction.Impulse),new(ProposedCondition.HpAtMost,1,ProposedAction.Move)],x,y);
    public void Run(bool writeTrace=false)
    {
        Dictionary<string,ProposedResult> results=[];
        ProposedResult Case(string name,ProposedRules rules,ProposedRobot a,ProposedRobot b){var result=AutomaticsProposedModel.Simulate(rules,a,b);results.Add(name,result);return result;}
        var original=Case("original_always_shield_vs_approach_attack",ProposedRules.Original,Shield(),Aggressive());
        check(original.Winner is null&&original.Trace[^1].HpAfter.SequenceEqual([12,12])&&original.Trace.All(t=>t.Actions[0]=="Shield"&&t.EnergyAfter[0]==3),"proposal/original infinite shield maintains energy3 and HP12 for60ticks");
        check(original.Trace.Any(t=>t.BlockedDamage[0]==2)&&original.Trace.All(t=>t.HpAfter[0]==12),"proposal/original absorbs every in-range impulse2, not an out-of-range-only draw");
        var corrected=Case("shield2_vs_approach_attack",ProposedRules.Corrected,Shield(),Aggressive());
        check(corrected.Winner==1&&corrected.Trace[^1].HpAfter.SequenceEqual([10,12]),"proposal/cost2 counterexample: ordinary approach/impulse beats always-shield byHP10:12");
        check(corrected.Trace[3].Actions[0]=="Wait"&&corrected.Trace[3].Reasons[0]=="insufficient_energy"&&corrected.Trace[3].HpAfter[0]==10,"proposal/shield2 first exposed tick4; card2 does not run on energy failure");
        var mirrored=Case("shield2_mirrored_seats",ProposedRules.Corrected,Aggressive(1,2),Shield(5,2));
        check(mirrored.Winner==0&&mirrored.Trace[^1].HpAfter.SequenceEqual([12,10]),"proposal/counterexample mirrors by seat; no ID tie-break advantage");
        var adjacent=Case("shield2_adjacent_unmodulated_impulse",ProposedRules.Corrected,Shield(),Aggressive(3,2));
        check(adjacent.Winner is null&&adjacent.Trace[^1].HpAfter.SequenceEqual([12,12]),"proposal/cost2 does not ban legitimate synchronized draws, only breaks universal guarantee");
        var deliberate=new ProposedRobot([ProposedAction.Move,ProposedAction.Impulse],[new(ProposedCondition.EnergyAtLeast,3,ProposedAction.Impulse),new(ProposedCondition.HpAtMost,1,ProposedAction.Move)],3,2);
        var phase=Case("shield2_adjacent_energy3_attack",ProposedRules.Corrected,Shield(),deliberate);
        check(phase.Winner==1&&phase.Trace.Any(t=>t.Actions[0]=="Wait"&&t.Actions[1]=="Impulse"&&t.HpAfter[0]<12),"proposal/delayed legal energy3 program punishes exposed shield ticks even at initial range2");
        var zero=Case("shield2_initial_energy0",ProposedRules.Corrected,Shield(1,2,0),Aggressive(3,2));
        check(zero.Trace[0].Actions[0]=="Wait"&&zero.Trace[0].HpAfter[0]==10,"proposal/shield2 cannot be paid from the first refill of energy0");
        var waiting=Case("both_wait",ProposedRules.Corrected,Wait(1,2),Wait(5,2));
        check(waiting.Winner is null&&waiting.Trace.Length==60&&waiting.Trace.All(t=>t.EnergyAfter.All(e=>e<=6)),"proposal/both wait reaches60tick draw without energy overflow");
        var knockout=Case("simultaneous_knockout",ProposedRules.Corrected,Aggressive(1,2),Aggressive(3,2));
        check(knockout.Winner is null&&knockout.Trace[^1].HpAfter.SequenceEqual([0,0]),"proposal/simultaneous knockout stays a draw");
        var movingA=new ProposedRobot([ProposedAction.Move,ProposedAction.Impulse],[new(ProposedCondition.Always,0,ProposedAction.Move),new(ProposedCondition.Always,0,ProposedAction.Impulse)],2,2);
        var movingB=movingA with{X=4};var collision=Case("movement_same_target",ProposedRules.Corrected,movingA,movingB);
        check(collision.Trace[0].Positions[0].SequenceEqual([2,2])&&collision.Trace[0].Positions[1].SequenceEqual([4,2])&&collision.Trace[0].EnergyAfter.SequenceEqual([3,3]),"proposal/same-cell collision moves neither robot but spends selected movement energy");
        bool invalid=false;try{AutomaticsProposedModel.Validate(Shield() with{Modules=[ProposedAction.Move,ProposedAction.Impulse]});}catch(ArgumentException){invalid=true;}check(invalid,"proposal/first-card shield is invalid without shield module");
        check(results.Values.All(r=>!r.Active)&&!ProposedRules.Original.Active&&!ProposedRules.Corrected.Active,"proposal/all original/corrected models remain active=false");
        // Proposed season examples, arithmetic only. No R1Policy/World mutation or server activation.
        check(3*10+2*5==40,"proposal/season PvP3wins2draws gives40 rawpoints, not Elo or a permanent zero");
        check(Math.Min(5,7)*10==50&&Math.Min(2,4)*10==20,"proposal/season PvP50/day and cooperative20/day caps are finite");
        check(Math.Min(30,5250/100)+10+10==50,"proposal/season adventure weighted walk+story+puzzle example50/day");
        check(12*10/10*10==120&&39/10*10==30,"proposal/season public scores round down to10; private exact score remains separate");
        if(writeTrace)
        {
            string path=Path.Combine(root,"reports/DV-R1-SERVER/proposals/automatics-model-results01.json");Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read);
            JsonSerializer.Serialize(file,new{active=false,evidence_type="DETERMINISTIC_PROPOSED_MODEL_NOT_RUNTIME",cases=results},Codec.Json);
            Console.WriteLine("PROPOSAL_TRACE_FILE "+path);
        }
    }
}
