#nullable enable
#if UNITY_STANDALONE_WIN
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dvoroviki.R1.Presentation;
using UnityEngine;
namespace Dvoroviki.HeadquartersDelivery.Client
{
    public sealed class R1PlayerProof : MonoBehaviour
    {
        private const string Owned = "X:/Workspace/BuildTools/builds/dv-r1-android-20261023-c06/builds/DV-R1-ANDROID-C06/";
        private string output = ""; private readonly List<string> checks = new List<string>(), failures = new List<string>();
        private IEnumerator Start()
        {
            if (Application.isEditor) yield break;
            string root = Environment.GetCommandLineArgs().FirstOrDefault(x => x.StartsWith("--r1-proof-root=", StringComparison.Ordinal))?.Substring("--r1-proof-root=".Length) ?? "";
            output = Path.GetFullPath(root); if (!output.Replace((char)92, '/').StartsWith(Owned, StringComparison.Ordinal) || Directory.Exists(output)) throw new IOException("Fresh own C06 proof output required."); Directory.CreateDirectory(output);
            new GameObject("C06ProofCoroutine", typeof(MvpProofCoroutineHost)).GetComponent<MvpProofCoroutineHost>().StartCoroutine(Guarded());
        }
        private IEnumerator Guarded()
        {
            string fault = ""; var stack = new Stack<IEnumerator>(); stack.Push(Sequence());
            while (stack.Count > 0)
            {
                object? value = null; bool next; try { next = stack.Peek().MoveNext(); if (next) value = stack.Peek().Current; } catch (Exception error) { fault = error.GetType().Name + ": " + error.Message; break; }
                if (!next) { stack.Pop(); continue; } if (value is IEnumerator nested) stack.Push(nested); else yield return value;
            }
            bool passed = fault.Length == 0 && failures.Count == 0;
            File.WriteAllText(output + "/proof.json", JsonUtility.ToJson(new Result { state = passed ? "PASS_ACTUAL_C06_UI_SYNTHETIC_CALLBACK_ORDER" : "FAIL", checks = checks.ToArray(), failures = failures.ToArray(), fault = fault, engine = Application.unityVersion }, true));
            Debug.Log("C06_CALLBACK_UI state=" + (passed ? "PASS" : "FAIL") + " checks=" + checks.Count); Application.Quit(passed ? 0 : 1);
        }
        private IEnumerator Sequence()
        {
            Application.runInBackground = true; Screen.SetResolution(413, 915, FullScreenMode.Windowed); for (int i = 0; i < 8; i++) yield return null; Screen.SetResolution(412, 915, FullScreenMode.Windowed); for (int i = 0; i < 8; i++) yield return null;
            yield return C06CallbackScenario.Run(output + "/synthetic-owned-records", (name, passed) => { checks.Add(name); if (!passed) failures.Add(name); }, Capture);
        }
        private IEnumerator Capture(string name)
        {
            yield return null; yield return new WaitForEndOfFrame(); var pixels = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false); pixels.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0); pixels.Apply();
            if (!pixels.GetPixels32().Any(x => x.r > 16 || x.g > 16 || x.b > 16)) throw new InvalidOperationException("Nonblack full UI frame required."); File.WriteAllBytes(output + "/" + name + ".png", pixels.EncodeToPNG()); Destroy(pixels);
        }
        [Serializable] private sealed class Result { public string state = "", fault = "", engine = ""; public string[] checks = Array.Empty<string>(), failures = Array.Empty<string>(); public bool live_HTTP_WS_PG = false, physical_device = false; }
    }
}
#endif
