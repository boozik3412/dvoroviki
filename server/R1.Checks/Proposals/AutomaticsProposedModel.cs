namespace Dvoroviki.R1.Checks.Proposals;

// DETACHED MODEL ONLY. Checks assembly is not referenced by the production R1 project.
public enum ProposedAction { Move,Impulse,Shield,Repair,Dash,Wait }
public enum ProposedCondition { Always,HpAtMost,EnemyWithin2,EnergyAtLeast }
public sealed record ProposedCard(ProposedCondition Condition,int Threshold,ProposedAction Action);
public sealed record ProposedRobot(ProposedAction[] Modules,ProposedCard[] Cards,int X,int Y,int Hp=12,int Energy=3);
public sealed record ProposedRules(string Version,int ShieldEnergy)
{
    public bool Active=>false;
    public static ProposedRules Original=>new("automatics-r1-proposal-1",1);
    public static ProposedRules Corrected=>new("automatics-r1-proposed-shield2",2);
}
public sealed record ProposedTick(int Tick,int[] HpBefore,int[] EnergyAfterRefill,int[] SelectedCards,string[] Actions,string[] Reasons,int[] HpAfter,int[] EnergyAfter,int[][] Positions,int[] BlockedDamage);
public sealed record ProposedResult(string Version,bool Active,int? Winner,string Outcome,ProposedTick[] Trace);
public static class AutomaticsProposedModel
{
    private static int ModuleCost(ProposedAction a)=>a switch{ProposedAction.Move=>2,ProposedAction.Impulse=>3,ProposedAction.Shield=>2,ProposedAction.Repair=>3,ProposedAction.Dash=>3,_=>throw new ArgumentException("Wait has no module")};
    public static void Validate(ProposedRobot robot)
    {
        if(robot.Modules.Length is <2 or >4||robot.Modules.Distinct().Count()!=robot.Modules.Length||!robot.Modules.Contains(ProposedAction.Move)||!robot.Modules.Contains(ProposedAction.Impulse)||robot.Modules.Sum(ModuleCost)>10)throw new ArgumentException("Invalid proposed modules/budget");
        if(robot.Cards.Length!=2||robot.X is <0 or >6||robot.Y is <0 or >4||robot.Hp is <1 or >12||robot.Energy is <0 or >6)throw new ArgumentException("Invalid proposed snapshot");
        foreach(var card in robot.Cards)
        {
            if(!Enum.IsDefined(card.Condition)||!Enum.IsDefined(card.Action)||card.Action==ProposedAction.Wait||!robot.Modules.Contains(card.Action))throw new ArgumentException("Card action missing module");
            if(card.Condition==ProposedCondition.HpAtMost&&card.Threshold is <1 or >12||card.Condition==ProposedCondition.EnergyAtLeast&&card.Threshold is <1 or >6)throw new ArgumentException("Condition threshold invalid");
        }
    }
    public static ProposedResult Simulate(ProposedRules rules,ProposedRobot left,ProposedRobot right)
    {
        Validate(left);Validate(right);if(rules.ShieldEnergy is not(1 or 2))throw new ArgumentException("Only original and single corrected candidate in this bounded study");
        if(left.X==right.X&&left.Y==right.Y)throw new ArgumentException("Overlapping start");
        ProposedRobot[] robots=[left,right];int[] hp=[left.Hp,right.Hp],energy=[left.Energy,right.Energy],xs=[left.X,right.X],ys=[left.Y,right.Y];List<ProposedTick> trace=[];
        for(int tick=1;tick<=60;tick++)
        {
            int[] before=hp.ToArray();for(int p=0;p<2;p++)energy[p]=Math.Min(6,energy[p]+1);int[] refill=energy.ToArray(),selected=[-1,-1],shield=[0,0],repair=[0,0],damage=[0,0],steps=[0,0];
            ProposedAction[] actions=[ProposedAction.Wait,ProposedAction.Wait];string[] reason=["no_condition","no_condition"];
            for(int p=0;p<2;p++)
            {
                int distance=Math.Abs(xs[p]-xs[1-p])+Math.Abs(ys[p]-ys[1-p]);
                for(int card=0;card<2;card++)
                {
                    var c=robots[p].Cards[card];bool condition=c.Condition switch{ProposedCondition.Always=>true,ProposedCondition.HpAtMost=>before[p]<=c.Threshold,ProposedCondition.EnemyWithin2=>distance<=2,ProposedCondition.EnergyAtLeast=>refill[p]>=c.Threshold,_=>false};
                    if(condition){selected[p]=card;actions[p]=c.Action;break;}
                }
                int cost=actions[p] switch{ProposedAction.Move=>1,ProposedAction.Impulse=>2,ProposedAction.Shield=>rules.ShieldEnergy,ProposedAction.Repair=>3,ProposedAction.Dash=>2,_=>0};
                if(actions[p]==ProposedAction.Impulse&&distance>2){actions[p]=ProposedAction.Wait;reason[p]="out_of_range";continue;}
                if(energy[p]<cost){actions[p]=ProposedAction.Wait;reason[p]="insufficient_energy";continue;} // No fall-through to card2.
                if(actions[p]!=ProposedAction.Wait)reason[p]="selected";energy[p]-=cost;
                switch(actions[p])
                {
                    case ProposedAction.Impulse:damage[1-p]=2;break;
                    case ProposedAction.Shield:shield[p]=2;break;
                    case ProposedAction.Repair:repair[p]=2;break;
                    case ProposedAction.Move:steps[p]=1;break;
                    case ProposedAction.Dash:steps[p]=2;break;
                }
            }
            int[] blocked=[Math.Min(shield[0],damage[0]),Math.Min(shield[1],damage[1])];
            for(int p=0;p<2;p++)hp[p]=Math.Max(0,Math.Min(12,hp[p]+repair[p])-Math.Max(0,damage[p]-shield[p]));
            for(int phase=0;phase<2;phase++)
            {
                int[] tx=xs.ToArray(),ty=ys.ToArray();bool[] moving=[false,false];
                for(int p=0;p<2;p++)if(hp[p]>0&&steps[p]>phase)
                {
                    if(xs[p]!=xs[1-p])tx[p]+=Math.Sign(xs[1-p]-xs[p]);else if(ys[p]!=ys[1-p])ty[p]+=Math.Sign(ys[1-p]-ys[p]);
                    moving[p]=tx[p]!=xs[p]||ty[p]!=ys[p];
                }
                bool sameTarget=tx[0]==tx[1]&&ty[0]==ty[1];
                for(int p=0;p<2;p++)if(moving[p]&&(!sameTarget)&&!(tx[p]==xs[1-p]&&ty[p]==ys[1-p])&&tx[p] is >=0 and <=6&&ty[p] is >=0 and <=4)
                { /* Apply together below; original occupied cells remain unavailable for this subphase. */ }
                else moving[p]=false;
                for(int p=0;p<2;p++)if(moving[p]){xs[p]=tx[p];ys[p]=ty[p];}
            }
            trace.Add(new ProposedTick(tick,before,refill,selected,actions.Select(a=>a.ToString()).ToArray(),reason,hp.ToArray(),energy.ToArray(),[[xs[0],ys[0]],[xs[1],ys[1]]],blocked));
            if(hp.Any(h=>h==0))return Result();
        }
        return Result();
        ProposedResult Result()
        {int? winner=hp[0]==hp[1]?null:hp[0]>hp[1]?0:1;return new ProposedResult(rules.Version,false,winner,winner is null?"draw":"win",trace.ToArray());}
    }
}
