#nullable enable
#if UNITY_STANDALONE_WIN || UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Dvoroviki.R1.Wire;
using UnityEngine;
using UnityEngine.Profiling;
namespace Dvoroviki.R1.Presentation
{
    // Isolated synthetic in-memory profile, no server/auth/reward/production unlock.
    public sealed class C07PlayerProof : MonoBehaviour
    {
        private readonly List<string> checks = new List<string>();
        private readonly List<string> errors = new List<string>();
        private string output = "";
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRequested()
        {
            string? arg = Environment.GetCommandLineArgs().FirstOrDefault(x => x.StartsWith("--c07-proof=", StringComparison.Ordinal));
            if (arg == null || Application.isEditor) return;
            const string root = "X:/DvorovikiBuilds/dv-r1-final-c07-20261024/";
            string path = Path.GetFullPath(arg.Substring(12)).Replace('\\', '/');
            if (!Application.dataPath.Replace('\\', '/').StartsWith(root, StringComparison.Ordinal) || !path.StartsWith(root + "artifacts/player", StringComparison.Ordinal) || Directory.Exists(path))
                throw new IOException("Fresh owned C07 player output required");
            var proof = new GameObject("C07SyntheticProof").AddComponent<C07PlayerProof>(); proof.output = path; Directory.CreateDirectory(path);
            proof.StartCoroutine(proof.Guard(proof.Run()));
        }
        private void Check(string name, bool value) { checks.Add((value ? "PASS " : "FAIL ") + name); if (!value) throw new InvalidOperationException(name); }
        private void Log(string message, string stack, LogType kind) { if (kind == LogType.Error || kind == LogType.Exception || kind == LogType.Assert) errors.Add(message); }
        private IEnumerator Capture(string name)
        {
            yield return new WaitForEndOfFrame();
            var image = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0); image.Apply();
            File.WriteAllBytes(Path.Combine(output, name), image.EncodeToPNG()); Destroy(image);
        }
        private IEnumerator Guard(IEnumerator route)
        {
            Application.logMessageReceived += Log;
            while (true) { object? current; try { if (!route.MoveNext()) break; current = route.Current; } catch (Exception e) { errors.Add(e.ToString()); break; } yield return current; }
            Application.logMessageReceived -= Log;
            File.WriteAllText(Path.Combine(output, "proof.json"), JsonUtility.ToJson(new Result { checks = checks.ToArray(), errors = errors.ToArray(), state = errors.Count == 0 ? "PASS_ACTUAL_UNITY_SYNTHETIC_PROFILE" : "FAIL", memoryBytes = Profiler.GetTotalAllocatedMemoryLong() }, true));
            Application.Quit(errors.Count == 0 ? 0 : 1);
        }
        private IEnumerator Run()
        {
            yield return new WaitForSeconds(2);
            yield return Capture("01-original-hq.png");
            var root = new GameObject("C07SyntheticTeam"); var panel = root.AddComponent<R1Panel>();
            panel.Configure(output + "/empty-old", output + "/isolated-profile", () => { }); panel.Open("team", "A", 1);
            var glyph = new Hero { hero_id = Guid.NewGuid().ToString("D"), archetype = "glyph", level = 6, stage = 0, xp = 2500 };
            var impulse = new Hero { hero_id = Guid.NewGuid().ToString("D"), archetype = "impulse", level = 6, stage = 0, xp = 2500 };
            var profile = new ProfileState { profile_key = Guid.NewGuid().ToString("D"), active_hero_id = glyph.hero_id, heroes = new[] { impulse, glyph }, meaningful_days = 7 };
            Check("locked_or_unselected_never_displays", !C07GlyphPortrait.Eligible(null) && !C07GlyphPortrait.Eligible(new ProfileState { active_hero_id = glyph.hero_id, heroes = new[] { impulse } }));
            typeof(R1Panel).GetField("profile", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(panel, profile);
            typeof(R1Panel).GetMethod("ShowTeam", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(panel, null);
            yield return null;
            var portrait = panel.GetComponentInChildren<C07GlyphPortrait>(); Check("actual_selected_Glyph_path", portrait != null); if(portrait == null) throw new InvalidOperationException("Missing portrait"); Check("recorded_motion_playing", portrait.Playing);
            var skin = portrait.Model.GetComponentsInChildren<SkinnedMeshRenderer>().First(x => x.sharedMesh.blendShapeCount > 60);
            var mesh = new Mesh(); skin.BakeMesh(mesh); Vector3[] before = mesh.vertices;
            float[] delta = new float[120]; for (int i = 0; i < delta.Length; i++) { yield return null; delta[i] = Time.unscaledDeltaTime; }
            skin.BakeMesh(mesh); Vector3[] after = mesh.vertices; Check("actual_recorded_vertices_move", before.Zip(after, (a,b) => Vector3.Distance(a,b)).Max() > .0001f); Destroy(mesh);
            Check("no_missing_shader", portrait.Model.GetComponentsInChildren<Renderer>().All(r => r.sharedMaterials.All(m => m != null && m.shader != null && m.shader.isSupported && !m.shader.name.Contains("Error"))));
            yield return Capture("02-glyph-team-motion.png");
            var render = (RenderTexture)portrait.GetComponentInChildren<UnityEngine.UI.RawImage>().texture;
            RenderTexture previous = RenderTexture.active; RenderTexture.active = render;
            var portraitImage = new Texture2D(render.width, render.height, TextureFormat.RGB24, false);
            try { portraitImage.ReadPixels(new Rect(0, 0, render.width, render.height), 0, 0); portraitImage.Apply(); File.WriteAllBytes(Path.Combine(output, "02-actual-portrait-buffer.png"), portraitImage.EncodeToPNG()); }
            finally { RenderTexture.active = previous; Destroy(portraitImage); }
            portrait.Pause(); Check("motion_stop", !portrait.Playing); portrait.Play(); Check("motion_restart", portrait.Playing);
            profile.active_hero_id = impulse.hero_id; typeof(R1Panel).GetMethod("ShowTeam", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(panel, null); yield return null;
            Check("select_other_hides_glyph", panel.GetComponentInChildren<C07GlyphPortrait>() == null);
            panel.Open("team", "B", 1); yield return null; Check("profile_B_no_glyph_leak", panel.ServerProfile == null && panel.GetComponentInChildren<C07GlyphPortrait>() == null);
            yield return Capture("03-profile-b.png");
            panel.Close(); Destroy(root); yield return null; Check("portrait_stage_released", GameObject.Find("C07GlyphStage") == null);
            yield return Capture("04-return-hq.png");
            Array.Sort(delta); File.WriteAllText(Path.Combine(output,"cost.json"),JsonUtility.ToJson(new Cost { frames=delta.Length,medianMs=delta[60]*1000,p95Ms=delta[114]*1000,memoryBytes=Profiler.GetTotalAllocatedMemoryLong(),scope="Windows PC synthetic profile, capped CPU2; not phone FPS or runtime cloth" },true));
            Check("no_runtime_errors", errors.Count == 0);
        }
        [Serializable] private sealed class Result { public string state=""; public string[] checks=Array.Empty<string>(),errors=Array.Empty<string>(); public long memoryBytes; }
        [Serializable] private sealed class Cost { public int frames; public float medianMs,p95Ms; public long memoryBytes; public string scope=""; }
    }
}
#endif
