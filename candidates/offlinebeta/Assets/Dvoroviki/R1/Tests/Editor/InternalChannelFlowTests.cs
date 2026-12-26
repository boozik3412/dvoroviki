#nullable enable
using System;
using Dvoroviki.R1.Client;
using NUnit.Framework;

namespace Dvoroviki.R1.Tests
{
    // Prepared C# behavior fixtures; execution requires the next explicitly authorized compile/test step.
    public sealed class InternalChannelFlowTests
    {
        [Test] public void NewFlowIsLocalNotAuthorized()
        { var f=new InternalChannelFlow();Assert.That(f.Phase,Is.EqualTo(InternalChannelPhase.Local));Assert.That(f.Slot,Is.EqualTo("")); }

        [Test] public void DoubleTapCannotReplacePendingConnection()
        {
            var f=new InternalChannelFlow();long first=f.BeginConnection("A");
            Assert.Throws<InvalidOperationException>(()=>f.BeginConnection("A"));
            Assert.That(f.IsCurrent(first),Is.True);f.Confirm(first,"A");Assert.That(f.Phase,Is.EqualTo(InternalChannelPhase.Connected));
        }
        [Test] public void CancelRejectsLateSuccess()
        {
            var f=new InternalChannelFlow();long first=f.BeginConnection("A");f.Leave();
            Assert.Throws<OperationCanceledException>(()=>f.Confirm(first,"A"));Assert.That(f.Phase,Is.EqualTo(InternalChannelPhase.Local));
        }
        [Test] public void SameProfileReconnectRejectsFirstAttemptEvenWithSameSlot()
        {
            var f=new InternalChannelFlow();long old=f.BeginConnection("A");f.Leave(InternalChannelPhase.Refused);
            long next=f.BeginConnection("A");Assert.Throws<OperationCanceledException>(()=>f.Confirm(old,"A"));
            Assert.That(f.IsCurrent(next),Is.True);f.Confirm(next,"A");Assert.That(f.Phase,Is.EqualTo(InternalChannelPhase.Connected));
        }
        [Test] public void ProfileSwitchCannotAcceptPreviousProfileCompletion()
        {
            var f=new InternalChannelFlow();long old=f.BeginConnection("A");f.Leave();long next=f.BeginConnection("B");
            Assert.Throws<OperationCanceledException>(()=>f.Confirm(old,"A"));Assert.Throws<OperationCanceledException>(()=>f.Confirm(next,"A"));
            f.Confirm(next,"B");Assert.That(f.Slot,Is.EqualTo("B"));
        }
        [Test] public void ExpiryInvalidatesConnectedGeneration()
        {
            var f=new InternalChannelFlow();long connected=f.BeginConnection("A");f.Confirm(connected,"A");f.Leave(InternalChannelPhase.Expired);
            Assert.That(f.IsCurrent(connected),Is.False);Assert.That(f.Phase,Is.EqualTo(InternalChannelPhase.Expired));
            Assert.Throws<OperationCanceledException>(()=>f.Confirm(connected,"A"));
        }
        [Test] public void InvalidSlotDoesNotChangeCurrentAttempt()
        {
            var f=new InternalChannelFlow();long first=f.BeginConnection("A");
            Assert.Throws<ArgumentException>(()=>f.BeginConnection("foreign"));Assert.That(f.IsCurrent(first),Is.True);Assert.That(f.Slot,Is.EqualTo("A"));
        }
        [Test] public void LeaveCannotManufactureConnectedState()
        {
            var f=new InternalChannelFlow();Assert.Throws<ArgumentException>(()=>f.Leave(InternalChannelPhase.Connected));
            Assert.That(f.Phase,Is.EqualTo(InternalChannelPhase.Local));
        }
    }
}
