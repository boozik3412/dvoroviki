#nullable enable
using System;
using System.Collections;
using System.IO;
using Dvoroviki.HeadquartersDelivery.Client;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
#endif

namespace Dvoroviki.HeadquartersDelivery.Tests.PlayMode
{
    public sealed class C01DeliveryPreflightTests
    {
        [Serializable] private sealed class Proof { public string state = "", failed_at = "", failure_type = "", error_code = ""; public string[] checks = Array.Empty<string>(); }
        [UnityTest]
        public IEnumerator ActualUiAndOwnCf06ServerRouteBeforeFinalAndroidUpdate()
        {
            Assert.Contains("--r1-fixture", Environment.GetCommandLineArgs());
#if UNITY_EDITOR
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Dvoroviki/HeadquartersDelivery/Scenes/MvpFirstPlayable.unity", new LoadSceneParameters(LoadSceneMode.Single));
#endif
            var root = new GameObject("C01OwnedPreflightDriver", typeof(R1C01DeliveryProof));
            string output = "X:/Workspace/BuildTools/builds/dv-r1-android-20261020-c01/reports/DV-R1-ANDROID/delivery-preflight-" + Guid.NewGuid().ToString("N");
            try
            {
                yield return root.GetComponent<R1C01DeliveryProof>().RunEditorPreflight(output);
                string file = Path.Combine(output, "proof.json"); Assert.IsTrue(File.Exists(file), "Actual preflight result missing.");
                Proof proof = JsonUtility.FromJson<Proof>(File.ReadAllText(file));
                Assert.AreEqual("PASS_WINDOWS_UI_PREFLIGHT_NOT_ANDROID_OR_PROCESS_REENTRY", proof.state,
                    "stage=" + proof.failed_at + "; type=" + proof.failure_type + "; canonical_error=" + proof.error_code + "; checks=" + proof.checks.Length);
            }
            finally { UnityEngine.Object.Destroy(root); }
            yield return null;
        }
    }
}
