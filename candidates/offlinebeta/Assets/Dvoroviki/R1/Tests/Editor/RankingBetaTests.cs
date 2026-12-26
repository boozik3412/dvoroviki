#nullable enable
using System;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Wire;
using NUnit.Framework;
namespace Dvoroviki.R1.Tests
{
    public sealed class RankingBetaTests
    {
        private const string Community = "11111111-2222-4333-8444-555555555555";
        [Test] public void ExplicitHistoricalSeasonSurvivesEveryCategoryAndKeepsSelectedScopeCommunity()
        {
            foreach(string scope in new[]{"home","yard","school","district","city","country"})
            {
                var original=new R1RankingNavigation(scope,Community,"chalk","season-previous");
                foreach(string category in new[]{"chalk","automatics","varezhka","adventure"})
                {
                    var next=original.ForCategory(category);
                    Assert.That(next.RequestedSeason,Is.EqualTo("season-previous"));
                    Assert.That(next.CurrentSeason,Is.False);
                    Assert.That(next.Scope,Is.EqualTo(scope));Assert.That(next.Community,Is.EqualTo(Community));
                    Assert.That(next.Category,Is.EqualTo(category));Assert.That(next.Query,Does.Contain("&season_id=season-previous"));
                    Assert.That(original.Category,Is.EqualTo("chalk"));Assert.That(original.RequestedSeason,Is.EqualTo("season-previous"));
                }
            }
        }
        [Test] public void CurrentSeasonRemainsUnpinnedAfterResolvedResponseAndOnlyExplicitInputChangesIt()
        {
            var current=new R1RankingNavigation("yard",Community,"chalk",null);
            Assert.That(current.CurrentSeason,Is.True);Assert.That(current.Query,Does.Not.Contain("season_id"));
            Assert.That(current.ResolvedCaption("season-current-response"),Does.Contain("season-current-response"));
            var next=current.ForCategory("automatics");
            Assert.That(next.RequestedSeason,Is.Empty);Assert.That(next.Query,Does.Not.Contain("season_id"));
            var explicitSeason=next.ForSeason("  season-historical  ");
            Assert.That(explicitSeason.RequestedSeason,Is.EqualTo("season-historical"));
            Assert.That(explicitSeason.Category,Is.EqualTo("automatics"));Assert.That(explicitSeason.Scope,Is.EqualTo("yard"));
            Assert.That(explicitSeason.RequestedCaption,Does.Contain("Явно"));
            var reset=explicitSeason.ForSeason(null);
            Assert.That(reset.CurrentSeason,Is.True);Assert.That(reset.Category,Is.EqualTo("automatics"));
            Assert.That(explicitSeason.CurrentSeason,Is.False);Assert.That(current.CurrentSeason,Is.True);
        }
        [Test] public void QueryUsesOnlyExistingEscapedSelectionParametersAndRejectsUnknownScopeCategory()
        {
            var context=new R1RankingNavigation("school",Community,"varezhka","season/old?x& y");
            Assert.That(context.Query,Is.EqualTo("/v1/leaderboards?scope=school&community_id="+Community+"&category=varezhka&season_id=season%2Fold%3Fx%26%20y"));
            Assert.Throws<ArgumentException>(()=>new R1RankingNavigation("family",Community,"chalk",null));
            Assert.Throws<ArgumentException>(()=>context.ForCategory("combined"));
            Assert.Throws<ArgumentException>(()=>new R1RankingNavigation("home","unknown","chalk",null));
        }
        [Test] public void PublicationStatesDoNotInventRowsRanksOrInferPrivacyStateFromEmptyPublishedBoard()
        {
            var rows=new[]{new LeaderboardRow{rank=7,alias="synthetic-row",score_rounded=40}};
            var board=new Leaderboard{state="published",rows=rows,season_id="season-previous",self_score_exact=43};
            Assert.That(R1RankingPresentation.ShowRows(board),Is.True);
            foreach(string state in new[]{"small_sample","unpublished","policy_pending","unknown"})
            {
                board.state=state;Assert.That(R1RankingPresentation.ShowRows(board),Is.False);
                Assert.That(ReferenceEquals(board.rows,rows),Is.True);Assert.That(board.rows[0].rank,Is.EqualTo(7));
                Assert.That(board.self_score_exact,Is.EqualTo(43));Assert.That(R1RankingPresentation.Explanation(state),Is.Not.Empty);
            }
            board.state="published";board.rows=Array.Empty<LeaderboardRow>();
            Assert.That(R1RankingPresentation.ShowRows(board),Is.True);
            Assert.That(R1RankingPresentation.Status(board.state),Is.EqualTo("Опубликованная таблица"));
            Assert.That(board.rows,Is.Empty);
        }
    }
}
