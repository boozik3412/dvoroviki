using System;
using Dvoroviki.R1.Client;
using NUnit.Framework;

namespace Dvoroviki.R1.Tests
{
    public sealed class NearbyConcealTests
    {
        [Test]
        public void ConcealRequiresExplicitRevealAgainWithoutAdvancingGuest()
        {
            foreach (int guests in new[] { 2, 6 })
            {
                var game = new NearbyCodeGame(guests, 57);
                for (int guest = 0; guest < guests; guest++)
                {
                    string original = game.RevealCard();
                    game.ConcealCard(); game.ConcealCard();
                    Assert.IsFalse(game.CardVisible);
                    Assert.AreEqual(guest, game.NextGuest);
                    Assert.Throws<InvalidOperationException>(() => game.HideAndPass());
                    Assert.AreEqual(original, game.RevealCard());
                    game.HideAndPass();
                    Assert.AreEqual(guest + 1, game.NextGuest);
                }
                Assert.IsTrue(game.Ready);
            }
        }

        [Test]
        public void ConcealingAfterHandoffCannotChangeSharedAnswerOrRestartGuestSequence()
        {
            var game = new NearbyCodeGame(2, 21);
            while (!game.Ready) { game.RevealCard(); game.HideAndPass(); }
            game.Add(game.Symbols[0]);
            game.ConcealCard();
            Assert.AreEqual(2, game.NextGuest);
            Assert.That(game.Answer, Is.EqualTo(new[] { game.Symbols[0] }));
            Assert.Throws<InvalidOperationException>(() => game.RevealCard());
        }
    }
}
