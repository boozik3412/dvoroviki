#nullable enable
using System;
using NUnit.Framework;

namespace Dvoroviki.ImpulseMobile.Tests.Editor
{
    public sealed class Home33IdleClockTests
    {
        [Test]
        public void StartsAtAuthoredFirstPoseThenAdvancesAndWraps()
        {
            var clock = new Home33IdleClock();
            Assert.That(clock.Advance(10, true, false, false, out int frame), Is.True);
            Assert.That(frame, Is.Zero);
            clock.Advance(3.99, true, false, false, out frame);
            Assert.That(frame, Is.EqualTo(119));
            clock.Advance(.02, true, false, false, out frame);
            Assert.That(frame, Is.Zero);
        }
        [Test]
        public void PauseAndHiddenTimeDoNotJumpOnResume()
        {
            var clock = new Home33IdleClock();
            clock.Advance(0, true, false, false, out _);
            clock.Advance(.5, true, false, false, out _);
            Assert.That(clock.Advance(100, true, true, false, out _), Is.False);
            Assert.That(clock.Advance(100, false, false, false, out _), Is.False);
            Assert.That(clock.Advance(.04, true, false, false, out int frame), Is.True);
            Assert.That(frame, Is.EqualTo(16));
        }
        [Test]
        public void ReducedEffectsHoldsFirstFrameWithoutRepeatedRendering()
        {
            var clock = new Home33IdleClock();
            clock.Advance(0, true, false, false, out _);
            clock.Advance(.5, true, false, false, out _);
            Assert.That(clock.Advance(0, true, false, true, out int frame), Is.True);
            Assert.That(frame, Is.Zero);
            Assert.That(clock.Advance(20, true, false, true, out _), Is.False);
            Assert.That(clock.Advance(.1, true, false, false, out frame), Is.True);
            Assert.That(frame, Is.EqualTo(3));
        }
        [Test]
        public void SubframeTickDoesNotRequestRedrawAndResetReleasesOldPhase()
        {
            var clock = new Home33IdleClock();
            clock.Advance(0, true, false, false, out _);
            Assert.That(clock.Advance(.001, true, false, false, out _), Is.False);
            clock.Advance(.5, true, false, false, out _);
            clock.Reset();
            Assert.That(clock.Ordinal, Is.EqualTo(-1));
            Assert.That(clock.Advance(20, true, false, false, out int frame), Is.True);
            Assert.That(frame, Is.Zero);
        }
        [TestCase(-1d)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        public void InvalidTimeIsRejected(double delta)
        {
            var clock = new Home33IdleClock();
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                clock.Advance(delta, true, false, false, out _));
        }
    }
}
