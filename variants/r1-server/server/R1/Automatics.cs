namespace Dvoroviki.R1;

public sealed class AutomaticsCard
{
    public string Condition {get;set;}="always";
    public int Threshold {get;set;}
    public string Action {get;set;}="move";
}
public sealed class AutomaticsBlueprint
{
    public List<string> Modules {get;set;}=[];
    public List<AutomaticsCard> Cards {get;set;}=[];
}
public sealed class RobotState
{
    public int Hp {get;set;}=12;public int Energy {get;set;}=3;
    public int X {get;set;} public int Y {get;set;}=2;
}
public sealed class AutomaticsState
{
    public int Tick {get;set;}
    public List<RobotState> Robots {get;set;}=[new(){X=1},new(){X=5}];
}
public sealed record RobotTick(int HpBefore,int RefilledEnergy,int SelectedCard,string Action,string Reason,int HpAfter,int EnergyAfter,int X,int Y,int Shield,int Repair,int IncomingDamage,int BlockedDamage);
public sealed record AutomaticsTick(int Tick,List<RobotTick> Robots);

/// <summary>Owner-approved equal-class simulation; no profile XP, currency, RNG or IO enters this module.</summary>
public static class AutomaticsModel
{
    public const string Version=ApprovedRules.Automatics;
    private static readonly Dictionary<string,int> ModulePrices=new(StringComparer.Ordinal){{"move",2},{"impulse",3},{"shield",2},{"repair",3},{"dash",3}};
    public static void Validate(AutomaticsBlueprint blueprint)
    {
        if(blueprint.Modules.Count is <2 or >4||blueprint.Modules.Distinct(StringComparer.Ordinal).Count()!=blueprint.Modules.Count||!blueprint.Modules.Contains("move")||!blueprint.Modules.Contains("impulse")||blueprint.Modules.Any(m=>!ModulePrices.ContainsKey(m))||blueprint.Modules.Sum(m=>ModulePrices[m])>10)throw new ApiFault("blueprint_modules_invalid",400);
        if(blueprint.Cards.Count!=2)throw new ApiFault("program_cards_invalid",400);
        foreach(var card in blueprint.Cards)
        {
            if(!blueprint.Modules.Contains(card.Action)||card.Condition is not("always" or "hp_at_most" or "enemy_within2" or "energy_at_least"))throw new ApiFault("program_action_invalid",400);
            if(card.Condition=="hp_at_most"&&card.Threshold is <1 or >12||card.Condition=="energy_at_least"&&card.Threshold is <1 or >6||card.Condition is "always" or "enemy_within2"&&card.Threshold!=0)throw new ApiFault("program_threshold_invalid",400);
        }
    }
    public static AutomaticsTick Step(AutomaticsState state,IReadOnlyList<AutomaticsBlueprint> blueprints)
    {
        if(state.Tick>=60||state.Robots.Count!=2||state.Robots.Any(r=>r.Hp<=0)||blueprints.Count!=2)throw new ApiFault("automatics_terminal");
        var before=state.Robots.Select(r=>Codec.Clone(r)).ToArray();int[] energy=before.Select(r=>Math.Min(6,r.Energy+1)).ToArray(),refilled=energy.ToArray(),hp=before.Select(r=>r.Hp).ToArray();
        int[] selected=[-1,-1],shield=[0,0],repair=[0,0],damage=[0,0],steps=[0,0];string[] actions=["wait","wait"],reasons=["no_condition","no_condition"];
        for(int p=0;p<2;p++)
        {
            int distance=Math.Abs(before[p].X-before[1-p].X)+Math.Abs(before[p].Y-before[1-p].Y);
            for(int c=0;c<2;c++)
            {
                var card=blueprints[p].Cards[c];bool yes=card.Condition switch{"always"=>true,"hp_at_most"=>hp[p]<=card.Threshold,"enemy_within2"=>distance<=2,"energy_at_least"=>refilled[p]>=card.Threshold,_=>false};
                if(yes){selected[p]=c;actions[p]=card.Action;break;}
            }
            int cost=actions[p] switch{"move"=>1,"impulse"=>2,"shield"=>2,"repair"=>3,"dash"=>2,_=>0};
            if(actions[p]=="impulse"&&distance>2){actions[p]="wait";reasons[p]="out_of_range";continue;}
            if(actions[p] is "move" or "dash"&&distance==0){actions[p]="wait";reasons[p]="no_useful_step";continue;}
            if(energy[p]<cost){actions[p]="wait";reasons[p]="insufficient_energy";continue;}
            energy[p]-=cost;if(actions[p]!="wait")reasons[p]="selected";
            switch(actions[p]){case "impulse":damage[1-p]=2;break;case "shield":shield[p]=2;break;case "repair":repair[p]=2;break;case "move":steps[p]=1;break;case "dash":steps[p]=2;break;}
        }
        for(int p=0;p<2;p++)hp[p]=Math.Max(0,Math.Min(12,hp[p]+repair[p])-Math.Max(0,damage[p]-shield[p]));
        int[] xs=before.Select(r=>r.X).ToArray(),ys=before.Select(r=>r.Y).ToArray();
        for(int phase=0;phase<2;phase++)
        {
            int[] targetX=xs.ToArray(),targetY=ys.ToArray();bool[] moving=[false,false];
            for(int p=0;p<2;p++)if(hp[p]>0&&steps[p]>phase)
            {if(xs[p]!=xs[1-p])targetX[p]+=Math.Sign(xs[1-p]-xs[p]);else targetY[p]+=Math.Sign(ys[1-p]-ys[p]);moving[p]=targetX[p]!=xs[p]||targetY[p]!=ys[p];}
            bool collision=targetX[0]==targetX[1]&&targetY[0]==targetY[1];
            for(int p=0;p<2;p++)moving[p]&=!collision&&!(targetX[p]==xs[1-p]&&targetY[p]==ys[1-p])&&targetX[p] is >=0 and <=6&&targetY[p] is >=0 and <=4;
            for(int p=0;p<2;p++)if(moving[p]){xs[p]=targetX[p];ys[p]=targetY[p];}
        }
        state.Tick++;List<RobotTick> trace=[];
        for(int p=0;p<2;p++)
        {
            state.Robots[p]=new RobotState{Hp=hp[p],Energy=energy[p],X=xs[p],Y=ys[p]};
            trace.Add(new RobotTick(before[p].Hp,refilled[p],selected[p],actions[p],reasons[p],hp[p],energy[p],xs[p],ys[p],shield[p],repair[p],damage[p],Math.Min(shield[p],damage[p])));
        }
        return new AutomaticsTick(state.Tick,trace);
    }
    public static bool Finished(AutomaticsState state)=>state.Tick>=60||state.Robots.Any(r=>r.Hp==0);
    public static int? Winner(AutomaticsState state)=>state.Robots[0].Hp==state.Robots[1].Hp?null:state.Robots[0].Hp>state.Robots[1].Hp?0:1;
}
