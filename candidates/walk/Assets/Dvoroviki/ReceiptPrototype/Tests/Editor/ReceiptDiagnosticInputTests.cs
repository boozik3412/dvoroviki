using Dvoroviki.ReceiptPrototype.Client;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.ReceiptPrototype.Tests.Editor
{
    public sealed class ReceiptDiagnosticInputTests
    {
        [Test]
        public void HardwareNumberKeysMapOnlyToTheFiveInternalActions()
        {
            Assert.That(ReceiptDiagnosticBehaviour.ActionForKey(KeyCode.Alpha1), Is.EqualTo(ReceiptDiagnosticAction.Ticket));
            Assert.That(ReceiptDiagnosticBehaviour.ActionForKey(KeyCode.Alpha2), Is.EqualTo(ReceiptDiagnosticAction.QueueOffline));
            Assert.That(ReceiptDiagnosticBehaviour.ActionForKey(KeyCode.Alpha3), Is.EqualTo(ReceiptDiagnosticAction.Sync));
            Assert.That(ReceiptDiagnosticBehaviour.ActionForKey(KeyCode.Alpha4), Is.EqualTo(ReceiptDiagnosticAction.ProfileA));
            Assert.That(ReceiptDiagnosticBehaviour.ActionForKey(KeyCode.Alpha5), Is.EqualTo(ReceiptDiagnosticAction.ProfileB));
            Assert.That(ReceiptDiagnosticBehaviour.ActionForKey(KeyCode.Alpha6), Is.EqualTo(ReceiptDiagnosticAction.None));
        }
    }
}
