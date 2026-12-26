#nullable enable
using System;
using System.Linq;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using NUnit.Framework;
namespace Dvoroviki.R1.Tests
{
    public sealed class VarezhkaBetaTests
    {
        private static MatchSnapshot State(int count = 3, long self = 1) => new MatchSnapshot
        {
            match_id="coop-A",mode="varezhka",state="running",revision=9,self_seat=self,server_time="frame-1",
            seats=Enumerable.Range(0,count).Select(i=>new Seat{seat=i,connected=true,role=i==0?"executor":i==1?"observer":"support"}).ToArray(),
            varezhka=new VarezhkaView{round_index=0,step_index=0,round_remaining_ms=24000,completed_crossings=0,executor_seat=0,observer_seat=1},
            private_clue=new PrivateClue{direction="left"}
        };
        private static VarezhkaContext Context(MatchSnapshot state,object connection,object profile,long generation=1,
            bool connected=true,bool fresh=true,bool pending=false,bool matches=true,string key="profile-A")
            => new VarezhkaContext(state,connection,profile,key,generation,connected,fresh,pending,matches);
        [Test] public void OnlyCurrentObserverReadsClueForTwoThreeAndFourParticipants()
        {
            foreach(int count in new[]{2,3,4})foreach(long self in Enumerable.Range(0,count).Select(i=>(long)i))
            {
                var state=State(count,self);var context=Context(state,new object(),new object());var stamp=new VarezhkaViewStamp(context);var gate=new VarezhkaPrivateViewGate(stamp);
                if(self==1)Assert.That(gate.Read(context),Is.EqualTo("left"));else Assert.That(gate.Read(context),Is.Null);
                Assert.That(VarezhkaViewRules.CanAct(context,stamp,VarezhkaAction.Signal,"left"),Is.EqualTo(self==1));
                Assert.That(VarezhkaViewRules.CanAct(context,stamp,VarezhkaAction.Signal,"right"),Is.False);
            }
            var missing=State();missing.private_clue=null;var c=Context(missing,new object(),new object());var s=new VarezhkaViewStamp(c);
            Assert.That(new VarezhkaPrivateViewGate(s).Read(c),Is.Null);
            Assert.That(VarezhkaViewRules.CanAct(c,s,VarezhkaAction.Signal,"left"),Is.False);
            Assert.That(VarezhkaViewRules.Status(c),Does.Contain("пока не получена"));
        }
        [Test] public void RoleActionsUseServerAssignmentsAndExistingChoiceSemantics()
        {
            var state=State(3,0);var context=Context(state,new object(),new object());var stamp=new VarezhkaViewStamp(context);
            Assert.That(VarezhkaViewRules.Role(context),Is.EqualTo(VarezhkaRole.Executor));
            foreach(string direction in new[]{"left","center","right"})Assert.That(VarezhkaViewRules.CanAct(context,stamp,VarezhkaAction.Choose,direction),Is.True);
            Assert.That(state.varezhka!.last_message,Is.Null); // Server permits executor choice without a message.
            Assert.That(VarezhkaViewRules.CanAct(context,stamp,VarezhkaAction.Support,"thanks"),Is.False);
            state=State(3,2);context=Context(state,new object(),new object());stamp=new VarezhkaViewStamp(context);
            foreach(string preset in new[]{"thanks","good_luck","well_done"})Assert.That(VarezhkaViewRules.CanAct(context,stamp,VarezhkaAction.Support,preset),Is.True);
            Assert.That(VarezhkaViewRules.CanAct(context,stamp,VarezhkaAction.Support,"left"),Is.False);
            Assert.That(VarezhkaViewRules.CanAct(context,stamp,VarezhkaAction.Choose,"left"),Is.False);
            // Actual fields can skip an unavailable participant; do not recompute role from step modulo N.
            VarezhkaView game=state.varezhka!;game.executor_seat=2;game.observer_seat=0;state.seats[0].role="observer";state.seats[1].role="support";state.seats[2].role="executor";
            state.self_seat=1;context=Context(state,new object(),new object());
            Assert.That(VarezhkaViewRules.Role(context),Is.EqualTo(VarezhkaRole.Support));
        }
        [Test] public void PendingLostConnectionFreshnessOrRecipientNeverExposesClueOrAllowsFreshAction()
        {
            foreach(var flags in new[]{(true,true,true,true),(false,true,false,true),(true,false,false,true),(true,true,false,false)})
            {
                var state=State();object connection=new object(),profile=new object();var initial=Context(state,connection,profile);
                var stamp=new VarezhkaViewStamp(initial);var gate=new VarezhkaPrivateViewGate(stamp);Assert.That(gate.Read(initial),Is.EqualTo("left"));
                var changed=Context(state,connection,profile,connected:flags.Item1,fresh:flags.Item2,pending:flags.Item3,matches:flags.Item4);
                Assert.That(gate.Read(changed),Is.Null);Assert.That(VarezhkaViewRules.CanAct(changed,stamp,VarezhkaAction.Signal,"left"),Is.False);
            }
            var pending=Context(State(),new object(),new object(),pending:true);
            Assert.That(VarezhkaViewRules.Status(pending),Does.Contain("исходное действие"));
        }
        [Test] public void StepRoleRevisionGenerationMatchAndProfileChangesInvalidateOldViewStamp()
        {
            foreach(int change in Enumerable.Range(0,10))
            {
                var state=State();object connection=new object(),profile=new object();var initial=Context(state,connection,profile);var stamp=new VarezhkaViewStamp(initial);var gate=new VarezhkaPrivateViewGate(stamp);
                Assert.That(gate.Read(initial),Is.EqualTo("left"));VarezhkaContext next;
                switch(change)
                {
                    case 0:state.varezhka!.step_index=1;next=Context(state,connection,profile);break;
                    case 1:state.varezhka!.round_index=1;next=Context(state,connection,profile);break;
                    case 2:state.varezhka!.observer_seat=2;state.seats[1].role="support";state.seats[2].role="observer";next=Context(state,connection,profile);break;
                    case 3:state.revision++;next=Context(state,connection,profile);break;
                    case 4:state.match_id="coop-B";next=Context(state,connection,profile);break;
                    case 5:next=Context(state,new object(),profile);break;
                    case 6:next=Context(state,connection,new object());break;
                    case 7:next=Context(state,connection,profile,generation:2);break;
                    case 8:next=Context(state,connection,profile,key:"profile-B");break;
                    default:state.seats[1].role="support";next=Context(state,connection,profile);break;
                }
                Assert.That(gate.Read(next),Is.Null,"change"+change);
                Assert.That(VarezhkaViewRules.CanAct(next,stamp,VarezhkaAction.Signal,"left"),Is.False);
            }
        }
        [Test] public void PauseRequiresANewPublicSnapshotAndExitClearsTheViewGate()
        {
            var state=State();var context=Context(state,new object(),new object());var stamp=new VarezhkaViewStamp(context);var gate=new VarezhkaPrivateViewGate(stamp);
            Assert.That(gate.Read(context),Is.EqualTo("left"));gate.Suspend(context);Assert.That(gate.Read(context),Is.Null);
            gate.Resume();Assert.That(gate.Read(context),Is.Null);
            state.server_time="frame-2";Assert.That(gate.Read(context),Is.EqualTo("left")); // Current authorized snapshot, not cached clue.
            gate.Close();state.server_time="frame-3";Assert.That(gate.Read(context),Is.Null);Assert.That(gate.Active(context),Is.False);
        }
        [Test] public void PublicSupportDoesNotBecomeADirectionOrRevealAnExecutorClue()
        {
            var state=State(3,0);var context=Context(state,new object(),new object());var gate=new VarezhkaPrivateViewGate(new VarezhkaViewStamp(context));
            state.varezhka!.last_message="left";Assert.That(VarezhkaViewRules.PublicDirection(context),Is.EqualTo("left"));
            state.varezhka.last_message="thanks";Assert.That(VarezhkaViewRules.PublicDirection(context),Is.Null);Assert.That(VarezhkaViewRules.PublicSupport(context),Is.EqualTo("thanks"));
            Assert.That(gate.Read(context),Is.Null);
            state.varezhka.last_message=null;Assert.That(VarezhkaViewRules.PublicSupport(context),Is.Null);
            Assert.That(VarezhkaViewRules.PublicDirection(context),Is.Null);
        }
        [Test] public void ReadinessAndExpiredOrMalformedRunningStepAreUnavailableUntilConfirmed()
        {
            var state=State();state.state="ready";state.seats[1].role="waiting";var context=Context(state,new object(),new object());var stamp=new VarezhkaViewStamp(context);
            Assert.That(VarezhkaViewRules.CanAct(context,stamp,VarezhkaAction.Ready,""),Is.True);
            state.seats[1].ready=true;Assert.That(VarezhkaViewRules.CanAct(context,stamp,VarezhkaAction.Ready,""),Is.False);
            foreach(Action<MatchSnapshot> corrupt in new Action<MatchSnapshot>[]{
                s=>s.varezhka!.round_remaining_ms=0,s=>s.varezhka!.round_remaining_ms=30001,s=>s.varezhka!.step_index=6,
                s=>s.varezhka!.round_index=3,s=>s.varezhka!.executor_seat=1,s=>s.seats[1].connected=false,
                s=>s.seats[2].seat=1,s=>s.private_clue!.direction="unknown"})
            {
                state=State();corrupt(state);context=Context(state,new object(),new object());stamp=new VarezhkaViewStamp(context);
                Assert.That(new VarezhkaPrivateViewGate(stamp).Read(context),Is.Null);
                Assert.That(VarezhkaViewRules.CanAct(context,stamp,VarezhkaAction.Signal,"left"),Is.False);
            }
        }
        [Test] public void TerminalOutcomeAndContributionRemainServerAuthorityWithoutLocalSuccessInference()
        {
            var state=State();state.state="settled";state.varezhka!.completed_crossings=3;state.result=null;
            Assert.That(VarezhkaViewRules.Result(state),Does.Contain("Ожидаем"));
            state.result=new MatchResult{outcome="incomplete"};Assert.That(VarezhkaViewRules.Result(state),Is.EqualTo("Поможем в следующий раз"));
            state.state="cancelled";state.result.outcome="success";Assert.That(VarezhkaViewRules.Result(state),Is.EqualTo("Сессия отменена"));
            state.state="interrupted";Assert.That(VarezhkaViewRules.Result(state),Is.EqualTo("Сессия прервана"));
            var context=Context(state,new object(),new object());var stamp=new VarezhkaViewStamp(context);
            Assert.That(new VarezhkaPrivateViewGate(stamp).Read(context),Is.Null);
            Assert.That(VarezhkaViewRules.CanAct(context,stamp,VarezhkaAction.Signal,"left"),Is.False);
        }
    }
}
