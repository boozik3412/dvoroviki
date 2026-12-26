using Dvoroviki.ReceiptPrototype.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;

namespace Dvoroviki.ReceiptPrototype.Tests.Editor
{
    public sealed class ReceiptDiagnosticBuildTests
    {
        [Test]
        public void DiagnosticBuildRejectsMissingModuleDefineAndDevelopmentHttpGate()
        {
            Assert.DoesNotThrow(() => ReceiptDiagnosticBuild.ValidateInputs(
                "1.0.0", true, true, "DV_INTERNAL_RECEIPT", InsecureHttpOption.DevelopmentOnly));
            Assert.Throws<BuildFailedException>(() => ReceiptDiagnosticBuild.ValidateInputs(
                "1.0.1", true, true, "DV_INTERNAL_RECEIPT", InsecureHttpOption.DevelopmentOnly));
            Assert.Throws<BuildFailedException>(() => ReceiptDiagnosticBuild.ValidateInputs(
                "1.0.0", false, true, "DV_INTERNAL_RECEIPT", InsecureHttpOption.DevelopmentOnly));
            Assert.Throws<BuildFailedException>(() => ReceiptDiagnosticBuild.ValidateInputs(
                "1.0.0", true, false, "DV_INTERNAL_RECEIPT", InsecureHttpOption.DevelopmentOnly));
            Assert.Throws<BuildFailedException>(() => ReceiptDiagnosticBuild.ValidateInputs(
                "1.0.0", true, true, string.Empty, InsecureHttpOption.DevelopmentOnly));
            Assert.Throws<BuildFailedException>(() => ReceiptDiagnosticBuild.ValidateInputs(
                "1.0.0", true, true, "DV_INTERNAL_RECEIPT", InsecureHttpOption.NotAllowed));
        }
    }
}
