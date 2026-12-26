#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Dvoroviki.Activity.Client;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Platform;
using Dvoroviki.R1.Wire;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Dvoroviki.R1.Tests
{
    public sealed class R1AndroidWalkTests
    {
        [Test]
        public void UnknownWalkDraftCannotCloseOrRewriteAnExistingNativeJournal()
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../..", "reports/DV-R1-ANDROID", "walk-version-" + Guid.NewGuid().ToString("N")));
            var local = new R1LocalProfile(root, "A");
            MethodInfo write = typeof(R1LocalProfile).GetMethod("WriteFeatureRecord", BindingFlags.Instance | BindingFlags.NonPublic)!;
            write.Invoke(local, new object[] { "walk", new JObject { ["schema"] = 99, ["state"] = "recording", ["future_payload"] = "retain" } });
            string id = Guid.NewGuid().ToString("N");
            var store = new MeasuredActivityStore(local.ActivityRoot);
            store.Save(new LocalActivityJournal { revision = 1, active_segment_id = id, active_carrier = "A",
                segments = new[] { new LocalStepSegment { segment_id = id, synthetic_carrier = "A" } } });
            string journal = Directory.GetFiles(local.ActivityRoot, "*.json").Single(); byte[] original = File.ReadAllBytes(journal);
            var codec = new WireCodec(Resources.Load<TextAsset>(WireContractPin.ResourceName).bytes);
            using var api = new R1HttpApi(new Uri("http://127.0.0.1:18190"), true, codec);
            Assert.Throws<InvalidDataException>(() => new R1MeasuredWalkSession(local, api, codec));
            CollectionAssert.AreEqual(original, File.ReadAllBytes(journal));
            Assert.AreEqual(id, store.Load().active_segment_id);
            JObject retained = (JObject)typeof(R1LocalProfile).GetMethod("ReadFeatureRecord", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(local, new object[] { "walk" })!;
            Assert.AreEqual(99, retained["schema"]!.Value<int>()); Assert.AreEqual("retain", retained["future_payload"]!.Value<string>());
        }
    }
}
