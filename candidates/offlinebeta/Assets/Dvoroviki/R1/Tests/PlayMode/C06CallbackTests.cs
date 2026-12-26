#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Dvoroviki.R1.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
namespace Dvoroviki.R1.Tests
{
    public sealed class C06CallbackTests
    {
        [UnityTest] public IEnumerator ActualUpdateTryTakeOrdering()
        {
            var failures = new List<string>(); int count = 0;
            string root = "X:/Workspace/BuildTools/builds/dv-r1-android-20261023-c06/callback-tests/" + Guid.NewGuid().ToString("N");
            yield return C06CallbackScenario.Run(root, (label, passed) => { count++; Debug.Log((passed ? "PASS " : "FAIL ") + "C06_CALLBACK " + label); if (!passed) failures.Add(label); });
            File.WriteAllText(root + "/result.txt", "Synthetic deterministic callback injection, actual UI/SendAction/TryTake/Update; no live HTTP/WS/PG/phone. checks=" + count + " failures=" + failures.Count + "\n" + string.Join("\n", failures));
            Assert.IsEmpty(failures, string.Join("; ", failures));
        }
    }
}
