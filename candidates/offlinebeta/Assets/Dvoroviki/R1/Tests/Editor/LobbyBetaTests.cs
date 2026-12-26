#nullable enable
using System;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using NUnit.Framework;
namespace Dvoroviki.R1.Tests
{
    public sealed class LobbyBetaTests
    {
        [Test] public void ExplicitCreateAlwaysUsesNullRoomAndBlankJoinNeverFallsBackToCreate()
        {
            var selection=new R1LobbySelection("chalk",2);
            foreach(string? text in new string?[]{null,""," \t "," Existing-Code "})
            {
                var create=selection.Prepare(LobbyIntent.Create,text,true,false);
                Assert.That(create.Route,Is.EqualTo(LobbyRoute.Start));Assert.That(create.Entry!.Intent,Is.EqualTo(LobbyIntent.Create));
                Assert.That(create.Entry.RoomCode,Is.Null);
            }
            foreach(string? text in new string?[]{null,""," \t "})
            {
                var join=selection.Prepare(LobbyIntent.Join,text,true,false);
                Assert.That(join.Route,Is.EqualTo(LobbyRoute.CodeRequired));Assert.That(join.Entry,Is.Null);
            }
        }
        [Test] public void JoinOnlyTrimsAndPreservesServerAuthoritativeCaseAndCodeFormat()
        {
            var selected=new R1LobbySelection("varezhka",4);string text="  aB-01 /?  ";
            var result=selected.Prepare(LobbyIntent.Join,text,true,false);
            Assert.That(result.Route,Is.EqualTo(LobbyRoute.Start));Assert.That(result.Entry!.Intent,Is.EqualTo(LobbyIntent.Join));
            Assert.That(result.Entry.RoomCode,Is.EqualTo("aB-01 /?"));
            Assert.That(result.Entry.Selection.Mode,Is.EqualTo("varezhka"));Assert.That(result.Entry.Selection.Participants,Is.EqualTo(4));
            Assert.That(result.Entry.RulesVersion,Is.EqualTo(WireContractPin.VarezhkaRules));
        }
        [Test] public void ExistingModeParticipantLimitsAndRulesPinsRemainExactAndSelectionImmutable()
        {
            var chalk=new R1LobbySelection();var automatic=chalk.ForMode("automatics");
            Assert.That(chalk.Mode,Is.EqualTo("chalk"));Assert.That(automatic.Participants,Is.EqualTo(2));
            Assert.That(chalk.Prepare(LobbyIntent.Create,"",true,false).Entry!.RulesVersion,Is.EqualTo(WireContractPin.ChalkRules));
            Assert.That(automatic.Prepare(LobbyIntent.Create,"",true,false).Entry!.RulesVersion,Is.EqualTo(WireContractPin.AutomaticsRules));
            foreach(int count in new[]{2,3,4})
            {
                var coop=chalk.ForMode("varezhka").ForParticipants(count);
                Assert.That(coop.Participants,Is.EqualTo(count));Assert.That(coop.ForMode("chalk").Participants,Is.EqualTo(2));
                Assert.That(coop.Prepare(LobbyIntent.Create,"",true,false).Entry!.RulesVersion,Is.EqualTo(WireContractPin.VarezhkaRules));
            }
            Assert.Throws<ArgumentException>(()=>new R1LobbySelection("unknown",2));
            Assert.Throws<ArgumentException>(()=>new R1LobbySelection("chalk",3));
            Assert.Throws<ArgumentException>(()=>new R1LobbySelection("automatics",4));
            Assert.Throws<ArgumentException>(()=>new R1LobbySelection("varezhka",5));
        }
        [Test] public void PendingRoutesOnlyToOriginalRecoveryAndStaleViewCannotProduceAnEntry()
        {
            foreach(string mode in new[]{"chalk","automatics","varezhka"})foreach(LobbyIntent intent in new[]{LobbyIntent.Create,LobbyIntent.Join})
            {
                var selection=new R1LobbySelection(mode,2);
                foreach(string text in new[]{""," Another-Code "})
                {
                    var pending=selection.Prepare(intent,text,true,true);
                    Assert.That(pending.Route,Is.EqualTo(LobbyRoute.RecoverOriginal));Assert.That(pending.Entry,Is.Null);
                    var stale=selection.Prepare(intent,text,false,true);
                    Assert.That(stale.Route,Is.EqualTo(LobbyRoute.StaleView));Assert.That(stale.Entry,Is.Null);
                    Assert.That(selection.Prepare(intent,text,false,false).Entry,Is.Null);
                }
            }
        }
    }
}
