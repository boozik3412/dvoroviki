#nullable enable
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.Activity.Client.Tests.Editor
{
    public sealed class AndroidBridgeSourceTests
    {
        [Test]
        public void TimingProvenanceJniUsesAtomicEnvelopeAndNoPersonalSensorIdentity()
        {
            string java = File.ReadAllText(Path.Combine(Application.dataPath, "Plugins/Android/DvorovikiActivity.androidlib/src/main/java/com/dvoroviki/activity/StepCounterBridge.java"));
            string provider = File.ReadAllText(Path.Combine(Application.dataPath, "Dvoroviki/Activity/Platform/AndroidStepCounterSource.cs"));
            Assert.That(java, Does.Contain("public synchronized NativeRead readWithTiming()"));
            Assert.That(provider, Does.Contain("\"readWithTiming\""));
            foreach (Match field in Regex.Matches(provider, "timing.Get<[^>]+>\\(\"([^\"]+)\"\\)"))
                Assert.That(java, Does.Match(@"\b" + field.Groups[1].Value + @"\b"), field.Value);
            Assert.That(java, Does.Contain("long receipt = SystemClock.elapsedRealtimeNanos();"));
            Assert.That(java, Does.Contain("callbackSequence++"));
            Assert.That(java, Does.Contain("UUID.randomUUID()"));
            Assert.That(java, Does.Contain("getReportingMode()"));
            foreach (string forbidden in new[] { "getId()", "getStringType()", "ANDROID_ID", "getSerial", "getUniqueId" })
                Assert.That(java, Does.Not.Contain(forbidden));
            Assert.That(provider, Does.Contain("catch (Exception) { return null; }"));
            // Source/JNI shape only; the ARM64 build must still compile this Java.
        }

        [Test]
        public void NarrowAndroidLibraryAndPermissionAreWiredWithoutFallback()
        {
            string assets = Application.dataPath;
            string plugin = Path.Combine(assets, "Plugins", "Android", "DvorovikiActivity.androidlib");
            string javaPath = Path.Combine(plugin, "src", "main", "java", "com", "dvoroviki",
                "activity", "StepCounterBridge.java");
            string mainManifest = File.ReadAllText(Path.Combine(assets, "Plugins", "Android",
                "AndroidManifest.xml"));
            string pluginManifest = File.ReadAllText(Path.Combine(plugin, "src", "main",
                "AndroidManifest.xml"));
            string java = File.ReadAllText(javaPath);
            string provider = File.ReadAllText(Path.Combine(assets, "Dvoroviki", "Activity",
                "Platform", "AndroidStepCounterSource.cs"));
            Assert.AreEqual(1, Regex.Matches(mainManifest,
                "android.permission.ACTIVITY_RECOGNITION").Count);
            Assert.That(mainManifest, Does.Contain("android.permission.INTERNET\" tools:node=\"remove"));
            Assert.That(pluginManifest, Does.Not.Contain("uses-permission"));
            Assert.That(java, Does.Contain("Sensor.TYPE_STEP_COUNTER"));
            Assert.That(java, Does.Contain("Settings.Global.BOOT_COUNT"));
            Assert.That(java, Does.Contain("registerListener"));
            Assert.That(java, Does.Contain("unregisterListener"));
            Assert.That(java, Does.Contain("SystemClock.elapsedRealtimeNanos"));
            Assert.That(provider, Does.Contain("Permission.RequestUserPermission(PermissionName)"));
            Assert.That(provider, Does.Contain("CounterAvailability.UnsupportedPlatform"));
            Assert.That(provider, Does.Not.Contain("FixtureCounterSource"));
            Assert.AreEqual(1, Directory.GetFiles(plugin, "*.java", SearchOption.AllDirectories).Length);
        }
    }
}
