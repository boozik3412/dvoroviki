#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Dvoroviki.R1.Client;
using Dvoroviki.R1.Presentation;
using Dvoroviki.R1.Wire;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Dvoroviki.R1.Tests
{
    // Executes only this regression's callback inside the actual Canvas layout pass.
    internal sealed class ModuleIconLayoutProbe29 : UIBehaviour, ILayoutSelfController
    {
        internal Action? DuringLayout;
        public void SetLayoutHorizontal() => DuringLayout?.Invoke();
        public void SetLayoutVertical() { }
    }
    /// <summary>Changed presentation behavior only. No server, device, profile or save fixture.</summary>
    public sealed class AutomaticsPresentation02Tests
    {
        private readonly List<GameObject> roots = new List<GameObject>();
        private GameObject New(string name, params Type[] components)
        {
            var root = new GameObject(name, components);
            roots.Add(root); return root;
        }
        private RawImage Target(float width = 336, float height = 230)
        {
            var canvas = New("TestCanvas", typeof(RectTransform), typeof(Canvas));
            var target = new GameObject("Preview", typeof(RectTransform), typeof(RawImage));
            target.transform.SetParent(canvas.transform, false);
            var image = target.GetComponent<RawImage>();
            image.rectTransform.sizeDelta = new Vector2(width, height);
            return image;
        }
        private AutomaticsWorkshopView Workshop(out RawImage target)
        {
            target = Target();
            var view = New("WorkshopOwner").AddComponent<AutomaticsWorkshopView>();
            view.Attach(target); return view;
        }
        private static T Field<T>(object value, string name) =>
            (T)value.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(value)!;
        private static void Invoke(object value, string method, params object[] args) =>
            value.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(value, args);
        private static Transform Robot(AutomaticsWorkshopView view, int seat) =>
            Field<GameObject>(view, "world").transform.Find(seat == 0 ? "ModularRobotA" : "ModularRobotB");
        private static RobotTick TickRobot(long x, long shield, long repair) => new RobotTick
        {
            hp_before = 12, hp_after = 10, refilled_energy = 4, energy_after = 2, x = x, y = 2,
            selected_card = 0, action = shield > 0 ? "shield" : "move", reason = "selected",
            shield = shield, repair = repair, incoming_damage = 2, blocked_damage = shield
        };
        private static R1AutomaticsReplay Replay() => R1AutomaticsReplay.Read(new MatchReplay
        {
            match_id = "presentation02", state = "settled", rules_version = WireContractPin.AutomaticsRules,
            initial_state = new AutomaticsState
            {
                tick = 0, robots = new[] {
                    new RobotState { hp = 12, energy = 3, x = 0, y = 2 },
                    new RobotState { hp = 12, energy = 3, x = 6, y = 2 } }
            },
            ticks = new[] { new AutomaticsTick { tick = 1, robots = new[] { TickRobot(1, 2, 0), TickRobot(5, 0, 2) } } }
        }, "presentation02");

        [UnityTest] public IEnumerator BuilderModulesFollowSelectionWithoutChangingDraft()
        {
            AutomaticsWorkshopView view = Workshop(out _);
            AutomaticsBlueprint draft = R1AutomaticsProgram.Default();
            string[] before = draft.modules.ToArray();
            view.ShowBuilder(draft);
            Transform robot = Robot(view, 0);
            Assert.That(robot.Find("ShieldModule").gameObject.activeSelf, Is.True);
            Assert.That(robot.Find("RepairModule").gameObject.activeSelf, Is.True);
            Assert.That(robot.Find("DashModule").gameObject.activeSelf, Is.False);
            draft.modules = new[] { "move", "impulse", "dash" };
            view.ShowBuilder(draft);
            Assert.That(robot.Find("ShieldModule").gameObject.activeSelf, Is.False);
            Assert.That(robot.Find("RepairModule").gameObject.activeSelf, Is.False);
            Assert.That(robot.Find("DashModule").gameObject.activeSelf, Is.True);
            Assert.That(draft.modules, Is.EqualTo(new[] { "move", "impulse", "dash" }));
            draft.modules = before; view.ShowBuilder(draft);
            Assert.That(draft.modules, Is.EqualTo(before));
            yield return null;
        }

        [UnityTest] public IEnumerator BothSeatPositionsAndOwnModulesFollowSnapshotWithoutOpponentDisclosure()
        {
            AutomaticsWorkshopView view = Workshop(out _);
            view.ShowBattle(new AutomaticsView {
                tick = 3, rules_version = WireContractPin.AutomaticsRules,
                robots = new[] { new RobotState { hp = 9, energy = 2, x = 1, y = 4 },
                    new RobotState { hp = 10, energy = 5, x = 5, y = 0 } },
                self_blueprint = R1AutomaticsProgram.Default()
            }, 1);
            Assert.That(Robot(view, 0).localPosition.x, Is.EqualTo(-1.9f).Within(.001));
            Assert.That(Robot(view, 0).localPosition.z, Is.EqualTo(1.9f).Within(.001));
            Assert.That(Robot(view, 1).localPosition.x, Is.EqualTo(1.9f).Within(.001));
            Assert.That(Robot(view, 0).Find("RepairModule").gameObject.activeSelf, Is.False);
            Assert.That(Robot(view, 1).Find("RepairModule").gameObject.activeSelf, Is.True);
            Material[] accents = Field<Material[]>(view, "accents");
            Assert.That((Color32)accents[1].GetColor("_BaseColor"), Is.EqualTo(new Color32(22, 89, 206, 255)));
            Assert.That((Color32)accents[0].GetColor("_BaseColor"), Is.EqualTo(new Color32(206, 96, 59, 255)));
            yield return null;
        }

        [UnityTest] public IEnumerator BackwardsReplaySeekPlacesRecordedCellsAndClearsLaterEffects()
        {
            AutomaticsWorkshopView view = Workshop(out _);
            R1AutomaticsReplay replay = Replay();
            view.ShowReplayFrame(replay.Frames[1], 0);
            Assert.That(Robot(view, 0).Find("ShieldModule").gameObject.activeSelf, Is.True);
            Assert.That(Robot(view, 1).Find("RepairModule").gameObject.activeSelf, Is.True);
            view.ShowReplayFrame(replay.Frames[0], 0);
            Assert.That(Robot(view, 0).localPosition.x, Is.EqualTo(-2.85f).Within(.001));
            Assert.That(Robot(view, 1).localPosition.x, Is.EqualTo(2.85f).Within(.001));
            Assert.That(Robot(view, 0).Find("ShieldModule").gameObject.activeSelf, Is.False);
            Assert.That(Robot(view, 1).Find("RepairModule").gameObject.activeSelf, Is.False);
            yield return null;
            Assert.That(Robot(view, 0).localPosition.x, Is.EqualTo(-2.85f).Within(.001));
        }

        [UnityTest] public IEnumerator TextureMatchesAllocatedAspectAndEveryBoardCornerFitsAfterResize()
        {
            AutomaticsWorkshopView view = Workshop(out RawImage target);
            view.ShowBattle(new AutomaticsView {
                robots = new[] { new RobotState { hp = 12, energy = 3, x = 0, y = 0 },
                    new RobotState { hp = 12, energy = 3, x = 6, y = 4 } }
            }, 0);
            foreach (Vector2 size in new[] { new Vector2(336, 230), new Vector2(280, 390), new Vector2(640, 240) })
            {
                target.rectTransform.sizeDelta = size; yield return null;
                RenderTexture texture = (RenderTexture)target.texture;
                Assert.That((float)texture.width / texture.height, Is.EqualTo(size.x / size.y).Within(.015));
                Assert.That(Math.Max(texture.width, texture.height), Is.LessThanOrEqualTo(1024));
                Camera camera = Field<Camera>(view, "view");
                Transform world = Field<GameObject>(view, "world").transform;
                foreach (float x in new[] { -3.575f, 3.575f }) foreach (float z in new[] { -2.6f, 2.6f })
                {
                    Vector3 point = camera.WorldToViewportPoint(world.TransformPoint(new Vector3(x, .25f, z)));
                    Assert.That(point.x, Is.InRange(0f, 1f)); Assert.That(point.y, Is.InRange(0f, 1f));
                    Assert.That(point.z, Is.GreaterThan(0));
                }
            }
        }

        [UnityTest] public IEnumerator DetachedOldImageCannotHideReplacementAndInactiveCurrentImageStopsPreview()
        {
            AutomaticsWorkshopView view = Workshop(out RawImage first);
            view.ShowBuilder(R1AutomaticsProgram.Default());
            RawImage second = Target(340, 250);
            view.Attach(second); UnityEngine.Object.Destroy(first.gameObject); yield return null;
            Assert.That(Field<GameObject>(view, "world").activeSelf, Is.True);
            second.gameObject.SetActive(false); yield return null;
            Assert.That(Field<GameObject>(view, "world").activeSelf, Is.False);
            second.gameObject.SetActive(true); view.Attach(second); yield return null;
            Assert.That(Field<GameObject>(view, "world").activeSelf, Is.True);
        }

        [UnityTest] public IEnumerator ReplayHudCallbackUsesSelectedFrameAndReleasesOnDisable()
        {
            var root = New("ReplayControls");
            var controls = root.AddComponent<AutomaticsReplayControls>();
            Text Text(string name) => New(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            Button Button(string name)
            {
                var button = New(name, typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Button>();
                var label = new GameObject("Label", typeof(RectTransform), typeof(Text));
                label.transform.SetParent(button.transform, false); return button;
            }
            var seen = new List<long>();
            controls.Configure(Replay(), 0, null, Text("Clock"), Text("Details"), Button("Play"), Button("Prev"), Button("Next"),
                frame => seen.Add(frame.Tick));
            controls.Next(); controls.Previous();
            Assert.That(seen, Is.EqualTo(new long[] { 0, 1, 0 }));
            root.SetActive(false);
            controls.Next();
            Assert.That(seen, Is.EqualTo(new long[] { 0, 1, 0 }));
            yield return null;
        }

        [UnityTest] public IEnumerator BusyCompletionCannotEnableInvalidOrLockedPreparationButton()
        {
            var panel = New("PanelOwner").AddComponent<R1Panel>();
            Button valid = New("Valid", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Button>();
            Button invalid = New("Invalid", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Button>();
            Invoke(panel, "AutoGuardButton", valid, true); Invoke(panel, "AutoGuardButton", invalid, false);
            Invoke(panel, "SetInteractable", false); Invoke(panel, "SetInteractable", true);
            Assert.That(valid.interactable, Is.True); Assert.That(invalid.interactable, Is.False);
            Invoke(panel, "AutoGuardButton", valid, false);
            Invoke(panel, "SetInteractable", true);
            Assert.That(valid.interactable, Is.False);
            yield return null;
        }

        [UnityTest] public IEnumerator Finish26RoundedGeometryUsesRoleMaterialsAndReleasesOwnedMeshes()
        {
            AutomaticsWorkshopView view = Workshop(out _); view.ShowBuilder(R1AutomaticsProgram.Default());
            List<Mesh> meshes = Field<List<Mesh>>(view, "meshes");
            Assert.Greater(meshes.Count, 0); Assert.AreEqual(meshes.Count, meshes.Distinct().Count());
            Transform board = Field<GameObject>(view, "board").transform;
            Assert.AreSame(board.Find("Tile_0_0").GetComponent<MeshFilter>().sharedMesh,
                board.Find("Tile_1_0").GetComponent<MeshFilter>().sharedMesh, "Same rounded tile geometry is shared.");
            foreach (Mesh mesh in meshes)
            {
                Assert.AreEqual(150, mesh.vertexCount);
                Assert.IsTrue(mesh.vertices.All(p => !float.IsNaN(p.x) && !float.IsNaN(p.y) && !float.IsNaN(p.z)));
                Assert.IsTrue(mesh.normals.All(n => n.sqrMagnitude > .99f && n.sqrMagnitude < 1.01f));
            }
            Material[] materials = Field<List<Material>>(view, "materials").ToArray();
            Material ceramic = materials.Single(x => x.name == "CeramicCream");
            Material rubber = materials.Single(x => x.name == "Rubber");
            Material steel = materials.Single(x => x.name == "BrushedSteel");
            Assert.AreEqual(.62f, ceramic.GetFloat("_Smoothness"), .001f);
            Assert.AreEqual(.02f, ceramic.GetFloat("_Metallic"), .001f);
            Assert.AreEqual(.16f, rubber.GetFloat("_Smoothness"), .001f);
            Assert.AreEqual(.78f, steel.GetFloat("_Metallic"), .001f);
            Mesh[] retainedMeshes = meshes.ToArray();
            UnityEngine.Object.Destroy(view.gameObject); yield return null;
            Assert.IsTrue(retainedMeshes.All(x => x == null)); Assert.IsTrue(materials.All(x => x == null));
        }

        [UnityTest] public IEnumerator Finish26ShaderActuallyChangesRenderedMetallicAndSmoothness()
        {
            AutomaticsWorkshopView view = Workshop(out _); view.ShowBuilder(R1AutomaticsProgram.Default()); yield return null;
            Material[] materials = Field<List<Material>>(view, "materials").ToArray();
            Material ceramic = materials.Single(x => x.name == "CeramicCream"), steel = materials.Single(x => x.name == "BrushedSteel");
            float smoothness = ceramic.GetFloat("_Smoothness"), metallic = steel.GetFloat("_Metallic");
            try
            {
                Color32[] Snapshot()
                {
                    Camera camera = Field<Camera>(view, "view"); camera.Render();
                    RenderTexture target = camera.targetTexture; RenderTexture previous = RenderTexture.active;
                    var readback = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                    try { RenderTexture.active = target; readback.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); readback.Apply(); return readback.GetPixels32(); }
                    finally { RenderTexture.active = previous; UnityEngine.Object.Destroy(readback); }
                }
                int Different(Color32[] first, Color32[] second) => first.Zip(second, (a, b) =>
                    Math.Abs(a.r - b.r) > 1 || Math.Abs(a.g - b.g) > 1 || Math.Abs(a.b - b.b) > 1).Count(x => x);
                ceramic.SetFloat("_Smoothness", 0); Color32[] matte = Snapshot();
                ceramic.SetFloat("_Smoothness", .88f); Color32[] glossy = Snapshot();
                Assert.Greater(Different(matte, glossy), 12, "Smoothness must affect actual pixels, not only material metadata.");
                steel.SetFloat("_Metallic", 0); Color32[] dielectric = Snapshot();
                steel.SetFloat("_Metallic", .9f); Color32[] metal = Snapshot();
                Assert.Greater(Different(dielectric, metal), 12, "Metallic must affect actual pixels.");
            }
            finally { ceramic.SetFloat("_Smoothness", smoothness); steel.SetFloat("_Metallic", metallic); }
        }

        [UnityTest] public IEnumerator Finish26BuilderWheelsAndSelectedModulesStayInsideActualViewport()
        {
            AutomaticsWorkshopView view = Workshop(out RawImage target);
            foreach (Vector2 size in new[] { new Vector2(200, 136), new Vector2(328, 190) })
            {
                target.rectTransform.sizeDelta = size; view.ShowBuilder(R1AutomaticsProgram.Default()); yield return null;
                Camera camera = Field<Camera>(view, "view");
                foreach (Renderer renderer in Robot(view, 0).GetComponentsInChildren<Renderer>(false))
                {
                    Bounds bounds = renderer.bounds;
                    foreach (int x in new[] { -1, 1 }) foreach (int y in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 })
                    {
                        Vector3 point = camera.WorldToViewportPoint(bounds.center + Vector3.Scale(bounds.extents, new Vector3(x, y, z)));
                        Assert.That(point.x, Is.InRange(0f, 1f), renderer.name);
                        Assert.That(point.y, Is.InRange(0f, 1f), renderer.name); Assert.Greater(point.z, 0);
                    }
                }
            }
        }

        [UnityTest] public IEnumerator Finish26PressLeavesHitboxAndNativeActivationUntouchedAndResets()
        {
            EventSystem system = EventSystem.current ?? New("Auto26EventSystem", typeof(EventSystem)).GetComponent<EventSystem>();
            Button button = New("Auto26PressTarget", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Button>();
            RectTransform hit = (RectTransform)button.transform; hit.sizeDelta = new Vector2(240, 88);
            var labelObject = new GameObject("Label", typeof(RectTransform), typeof(Text)); labelObject.transform.SetParent(hit, false);
            RectTransform label = labelObject.GetComponent<RectTransform>();
            Vector3 rootScale = hit.localScale; Vector2 rootPosition = hit.anchoredPosition, labelPosition = label.anchoredPosition;
            int clicks = 0; button.onClick.AddListener(() => clicks++);
            AutomaticsPressFeedback26.Attach(button, false);
            var effect = button.GetComponent<AutomaticsPressFeedback26>();
            Invoke(effect, "OnApplicationFocus", true); // Explicit fixture state, independent of batch/window focus.
            var pointer = new PointerEventData(system) { pointerId = -1, button = PointerEventData.InputButton.Left };
            effect.OnPointerDown(pointer); yield return new WaitForSecondsRealtime(.1f);
            Assert.Less(label.localScale.x, 1); Assert.Less(label.anchoredPosition.y, labelPosition.y);
            Assert.AreEqual(rootScale, hit.localScale); Assert.AreEqual(rootPosition, hit.anchoredPosition);
            Assert.IsTrue(button.IsInteractable()); Assert.AreEqual(0, clicks, "Visual handlers must never activate gameplay.");
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            Assert.AreEqual(1, clicks);
            effect.OnPointerUp(pointer); yield return new WaitForSecondsRealtime(.2f);
            Assert.AreEqual(Vector3.one, label.localScale); Assert.AreEqual(labelPosition, label.anchoredPosition, $"Exact reset expected=({labelPosition.x:R},{labelPosition.y:R}) actual=({label.anchoredPosition.x:R},{label.anchoredPosition.y:R}) delta=({(label.anchoredPosition-labelPosition).x:R},{(label.anchoredPosition-labelPosition).y:R}) UIunits");
            effect.OnPointerDown(pointer); yield return new WaitForSecondsRealtime(.04f); effect.OnCancel(new BaseEventData(system));
            Assert.AreEqual(Vector3.one, label.localScale); Assert.AreEqual(labelPosition, label.anchoredPosition, $"Exact reset expected=({labelPosition.x:R},{labelPosition.y:R}) actual=({label.anchoredPosition.x:R},{label.anchoredPosition.y:R}) delta=({(label.anchoredPosition-labelPosition).x:R},{(label.anchoredPosition-labelPosition).y:R}) UIunits");
            effect.ReduceMotion = true; effect.OnPointerDown(pointer); yield return new WaitForSecondsRealtime(.1f);
            Assert.AreEqual(Vector3.one, label.localScale); Assert.AreEqual(labelPosition, label.anchoredPosition, $"Exact reset expected=({labelPosition.x:R},{labelPosition.y:R}) actual=({label.anchoredPosition.x:R},{label.anchoredPosition.y:R}) delta=({(label.anchoredPosition-labelPosition).x:R},{(label.anchoredPosition-labelPosition).y:R}) UIunits");
            effect.OnPointerUp(pointer); effect.ReduceMotion = false;
            button.interactable = false; effect.OnPointerDown(pointer); yield return null;
            Assert.AreEqual(Vector3.one, label.localScale); Assert.AreEqual(1, clicks);
            button.interactable = true; ExecuteEvents.Execute(button.gameObject, new BaseEventData(system), ExecuteEvents.submitHandler);
            Assert.AreEqual(2, clicks, "Keyboard submit still belongs to the existing Button exactly once.");
            button.gameObject.SetActive(false); Assert.AreEqual(Vector3.one, label.localScale);
        }

        [UnityTest] public IEnumerator Finish26MotionStaysSuspendedUntilFocusAndResumeBothReturn()
        {
            bool background = Application.runInBackground; Application.runInBackground = true;
            try
            {
                EventSystem system = EventSystem.current ?? New("Auto26FocusEvents", typeof(EventSystem)).GetComponent<EventSystem>();
                Button button = New("Auto26FocusTarget", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Button>();
                button.image.sprite = Resources.Load<Sprite>("UiAutomaticsFinish26/skins/cobalt-primary");
                Assert.IsNotNull(button.image.sprite);
                var labelObject = new GameObject("Label", typeof(RectTransform), typeof(Text)); labelObject.transform.SetParent(button.transform, false);
                RectTransform label = labelObject.GetComponent<RectTransform>(); Vector2 initial = label.anchoredPosition;
                AutomaticsPressFeedback26.Attach(button, true);
                var effect = button.GetComponent<AutomaticsPressFeedback26>();
                Invoke(effect, "OnApplicationFocus", true); Invoke(effect, "OnApplicationPause", false);
                Invoke(effect, "CreateSheen"); RectTransform sheen = Field<RectTransform>(effect, "sheenRoot");
                var pointer = new PointerEventData(system) { pointerId = 1, button = PointerEventData.InputButton.Left };
                bool Available() => (bool)typeof(AutomaticsPressFeedback26).GetProperty("Available", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(effect)!;

                effect.OnPointerDown(pointer); yield return new WaitForSecondsRealtime(.1f);
                Assert.Less(label.localScale.x, 1); sheen.gameObject.SetActive(true);
                Invoke(effect, "OnApplicationFocus", false);
                for (int i = 0; i < 3; i++)
                {
                    effect.OnPointerDown(pointer); Invoke(effect, "Update"); yield return null;
                    Assert.IsFalse(Available(), "runInBackground must not make lost-focus input available again.");
                    Assert.IsFalse(sheen.gameObject.activeSelf); Assert.AreEqual(initial, label.anchoredPosition, $"Exact reset expected=({initial.x:R},{initial.y:R}) actual=({label.anchoredPosition.x:R},{label.anchoredPosition.y:R}) delta=({(label.anchoredPosition-initial).x:R},{(label.anchoredPosition-initial).y:R}) UIunits");
                    Assert.AreEqual(Vector3.one, label.localScale);
                }
                Invoke(effect, "OnApplicationPause", true); Invoke(effect, "OnApplicationFocus", true);
                for (int i = 0; i < 3; i++)
                {
                    effect.OnPointerDown(pointer); Invoke(effect, "Update"); yield return null;
                    Assert.IsFalse(Available(), "Focus gain must not clear an outstanding pause."); Assert.IsFalse(sheen.gameObject.activeSelf);
                    Assert.AreEqual(initial, label.anchoredPosition, $"Exact reset expected=({initial.x:R},{initial.y:R}) actual=({label.anchoredPosition.x:R},{label.anchoredPosition.y:R}) delta=({(label.anchoredPosition-initial).x:R},{(label.anchoredPosition-initial).y:R}) UIunits"); Assert.AreEqual(Vector3.one, label.localScale);
                }
                Invoke(effect, "OnApplicationPause", false); Assert.IsTrue(Available());
                effect.OnPointerDown(pointer); yield return new WaitForSecondsRealtime(.1f);
                Assert.Less(label.localScale.x, 1, "A fresh press works after both conditions actually return.");
                Invoke(effect, "OnApplicationFocus", false); Invoke(effect, "OnApplicationPause", false);
                Invoke(effect, "Update"); Assert.IsFalse(Available(), "Resume alone cannot clear lost focus.");
                Assert.IsFalse(sheen.gameObject.activeSelf); Assert.AreEqual(initial, label.anchoredPosition, $"Exact reset expected=({initial.x:R},{initial.y:R}) actual=({label.anchoredPosition.x:R},{label.anchoredPosition.y:R}) delta=({(label.anchoredPosition-initial).x:R},{(label.anchoredPosition-initial).y:R}) UIunits");
            }
            finally { Application.runInBackground = background; }
        }

        [UnityTest] public IEnumerator Finish26MotionKeepsLatestLayoutOnUpdateAndCancelAfterCaptionResize()
        {
            EventSystem system = EventSystem.current ?? New("Auto26LayoutEvents", typeof(EventSystem)).GetComponent<EventSystem>();
            GameObject canvas = New("Auto26LayoutCanvas", typeof(RectTransform), typeof(Canvas));
            Button button = New("Auto26LayoutTarget", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Button>();
            button.transform.SetParent(canvas.transform, false);
            RectTransform hit = (RectTransform)button.transform; hit.sizeDelta = new Vector2(240, 100);
            var layout = button.gameObject.AddComponent<VerticalLayoutGroup>(); layout.padding = new RectOffset(10, 10, 6, 6);
            layout.childControlWidth = layout.childControlHeight = true; layout.childForceExpandHeight = false;
            var labelObject = new GameObject("Label", typeof(RectTransform), typeof(Text)); labelObject.transform.SetParent(hit, false);
            Text text = labelObject.GetComponent<Text>(); text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 16; text.text = "СОХРАНИТЬ ЧЕРНОВИК";
            RectTransform label = text.rectTransform; LayoutRebuilder.ForceRebuildLayoutImmediate(hit);
            Vector2 initial = label.anchoredPosition;
            AutomaticsPressFeedback26.Attach(button, false);
            var effect = button.GetComponent<AutomaticsPressFeedback26>(); Invoke(effect, "OnApplicationFocus", true);
            var pointer = new PointerEventData(system) { pointerId = 1, button = PointerEventData.InputButton.Left };
            effect.OnPointerDown(pointer); yield return new WaitForSecondsRealtime(.1f);

            hit.sizeDelta = new Vector2(180, 160); layout.padding = new RectOffset(10, 10, 24, 6);
            text.fontSize = 24; text.text += "\nСохранено по кнопке на этом устройстве.";
            LayoutRebuilder.ForceRebuildLayoutImmediate(hit); Vector2 resized = label.anchoredPosition;
            Assert.Greater((resized - initial).sqrMagnitude, .01f);
            Invoke(effect, "Update");
            Assert.Less((label.anchoredPosition - (resized + Vector2.down * 2)).sqrMagnitude, .0001f,
                "Motion applies its delta to the new layout, not the captured old origin.");
            effect.OnCancel(new BaseEventData(system));
            Assert.Less((label.anchoredPosition - resized).sqrMagnitude, .0001f);

            effect.OnPointerDown(pointer); yield return new WaitForSecondsRealtime(.1f);
            layout.padding = new RectOffset(10, 10, 40, 6); text.fontSize = 27;
            text.text = "Не удалось сохранить. Правки остаются на экране; повтори нажатие.";
            LayoutRebuilder.ForceRebuildLayoutImmediate(hit); Vector2 latest = label.anchoredPosition;
            effect.OnCancel(new BaseEventData(system)); // No intervening motion Update after this layout write.
            Assert.Less((label.anchoredPosition - latest).sqrMagnitude, .0001f,
                "Cancel must leave an externally written layout position untouched.");
            Assert.AreEqual(Vector3.one, label.localScale); Assert.AreEqual(new Vector2(180, 160), hit.sizeDelta);
            Assert.IsTrue(button.IsInteractable());
        }

        [UnityTest] public IEnumerator Finish26PlateKeepsRootRaycastAndNativePressedSelectedDisabledTint()
        {
            EventSystem system = EventSystem.current ?? New("Auto26PlateEvents", typeof(EventSystem)).GetComponent<EventSystem>();
            GameObject canvas = New("Auto26PlateCanvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            Button button = New("Auto26PlateTarget", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Button>();
            button.transform.SetParent(canvas.transform, false);
            RectTransform hit = (RectTransform)button.transform; hit.sizeDelta = new Vector2(240, 88);
            Image source = button.image; source.sprite = Resources.Load<Sprite>("UiAutomaticsFinish26/skins/cobalt-primary");
            button.targetGraphic = source; button.transition = Selectable.Transition.ColorTint;
            var outline = button.gameObject.AddComponent<Outline>();
            ColorBlock colors = button.colors; colors.fadeDuration = 0; colors.colorMultiplier = 1;
            colors.pressedColor = new Color(.93f, .93f, .93f, 1); button.colors = colors;
            Sprite plateSprite = Resources.Load<Sprite>("UiAutomaticsFinish26/materials/cobalt"); Assert.IsNotNull(plateSprite);
            Vector2 position = hit.anchoredPosition, size = hit.sizeDelta; Vector3 scale = hit.localScale;
            Assert.IsTrue(AutomaticsPressFeedback26.BindMaterialPlate(source, plateSprite, Color.white));
            Image plate = button.transform.Find("Auto26MaterialPlate").GetComponent<Image>();
            Assert.AreSame(plate, button.targetGraphic); Assert.IsFalse(plate.raycastTarget); Assert.IsTrue(source.enabled && source.raycastTarget);
            Assert.AreEqual(0, source.color.a); Assert.IsFalse(source.canvasRenderer.cullTransparentMesh); Assert.IsFalse(outline.enabled);
            Assert.AreEqual(new Vector2(-12, -12), plate.rectTransform.offsetMin); Assert.AreEqual(new Vector2(12, 12), plate.rectTransform.offsetMax);
            Assert.IsTrue(plate.GetComponent<LayoutElement>().ignoreLayout); Assert.AreEqual(Image.Type.Sliced, plate.type);
            Assert.AreEqual(400, plate.sprite.pixelsPerUnit); Assert.AreEqual(new Vector4(136, 136, 136, 136), plate.sprite.border);
            Canvas.ForceUpdateCanvases(); yield return null;
            var data = new PointerEventData(system) { pointerId = -1, button = PointerEventData.InputButton.Left };
            data.position = RectTransformUtility.WorldToScreenPoint(null, hit.position);
            var hits = new List<RaycastResult>(); canvas.GetComponent<GraphicRaycaster>().Raycast(data, hits);
            Assert.IsTrue(hits.Any(x => x.gameObject == button.gameObject), "Transparent legacy Graphic must retain the original hit area.");
            var corners = new Vector3[4]; hit.GetWorldCorners(corners);
            data.position = RectTransformUtility.WorldToScreenPoint(null, new Vector3(corners[2].x + 6, hit.position.y, hit.position.z));
            hits.Clear(); canvas.GetComponent<GraphicRaycaster>().Raycast(data, hits);
            Assert.IsFalse(hits.Any(x => x.gameObject == button.gameObject || x.gameObject.transform.IsChildOf(button.transform)), "Gutter glow must not enlarge the hit area.");
            data.position = RectTransformUtility.WorldToScreenPoint(null, hit.position);
            var effect = button.GetComponent<AutomaticsPressFeedback26>(); Invoke(effect, "OnApplicationFocus", true); effect.ReduceMotion = true;
            system.SetSelectedGameObject(button.gameObject);
            ExecuteEvents.Execute(button.gameObject, data, ExecuteEvents.pointerDownHandler);
            Assert.Less(((Vector4)(plate.canvasRenderer.GetColor() - colors.pressedColor)).sqrMagnitude, .000001f);
            Assert.AreEqual(position, hit.anchoredPosition); Assert.AreEqual(size, hit.sizeDelta); Assert.AreEqual(scale, hit.localScale);
            ExecuteEvents.Execute(button.gameObject, data, ExecuteEvents.pointerUpHandler);
            Assert.Less(((Vector4)(plate.canvasRenderer.GetColor() - colors.selectedColor)).sqrMagnitude, .000001f);
            button.interactable = false;
            Assert.Less(((Vector4)(plate.canvasRenderer.GetColor() - colors.disabledColor)).sqrMagnitude, .000001f);
            Assert.AreSame(plate, button.targetGraphic); Assert.IsFalse(button.IsInteractable());
        }

        [UnityTest] public IEnumerator Finish26PlateRestoresFallbackAndDoesNotLeakThroughPersistentBack()
        {
            Button button = New("Auto26PlateFallback", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Button>();
            Image source = button.image; source.sprite = Resources.Load<Sprite>("UiAutomaticsFinish26/skins/ivory-panel");
            source.color = Color.white; button.targetGraphic = source;
            bool culling = source.canvasRenderer.cullTransparentMesh; ColorBlock colors = button.colors;
            var outline = button.gameObject.AddComponent<Outline>();
            Sprite sprite = Resources.Load<Sprite>("UiAutomaticsFinish26/materials/ivory"); Assert.IsNotNull(sprite);
            Assert.IsTrue(AutomaticsPressFeedback26.BindMaterialPlate(source, sprite, Color.white));
            var effect = button.GetComponent<AutomaticsPressFeedback26>();
            Image plate = button.transform.Find("Auto26MaterialPlate").GetComponent<Image>();
            Assert.IsFalse(AutomaticsPressFeedback26.BindMaterialPlate(source, null, Color.white));
            Assert.AreSame(source, button.targetGraphic); Assert.AreEqual(Color.white, source.color);
            Assert.AreEqual(culling, source.canvasRenderer.cullTransparentMesh); Assert.IsTrue(outline.enabled); Assert.IsFalse(plate.gameObject.activeSelf);
            Assert.AreEqual(colors, button.colors);
            AutomaticsPressFeedback26.BindMaterialPlate(source, sprite, Color.white);
            Color authored = new Color32(214, 231, 255, 255); source.color = authored; Invoke(effect, "LateUpdate");
            Assert.AreEqual(Color.clear, source.color); Assert.AreEqual(authored, plate.color);
            AutomaticsPressFeedback26.RestoreMaterialPlate(source); Assert.AreEqual(authored, source.color);
            AutomaticsPressFeedback26.BindMaterialPlate(source, sprite, Color.white);
            var panel = New("Auto26PlateScope", typeof(R1Panel)).GetComponent<R1Panel>();
            typeof(R1Panel).GetField("back", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(panel, button);
            Invoke(panel, "SetAutomaticsStyle", false);
            Assert.IsFalse(plate.gameObject.activeSelf); Assert.AreSame(source, button.targetGraphic); Assert.IsFalse(effect.PresentationEnabled);
            typeof(R1Panel).GetMethod("Auto26ButtonSurface", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, new object[] { button, "cobalt-primary" });
            Assert.IsTrue(plate.gameObject.activeSelf); Assert.AreSame(plate, button.targetGraphic); Assert.IsTrue(effect.PresentationEnabled);
            Assert.AreEqual(1, button.GetComponentsInChildren<Image>(true).Count(x => x.name == "Auto26MaterialPlate"));
            yield return null;
        }

        [UnityTest] public IEnumerator Finish26PlateMotionAndSheenUseOneLayerAndKeepFocusReset()
        {
            EventSystem system = EventSystem.current ?? New("Auto26PlateMotionEvents", typeof(EventSystem)).GetComponent<EventSystem>();
            Button button = New("Auto26PlateMotion", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Button>();
            RectTransform hit = (RectTransform)button.transform; hit.sizeDelta = new Vector2(240, 88);
            button.image.sprite = Resources.Load<Sprite>("UiAutomaticsFinish26/skins/cobalt-primary"); button.targetGraphic = button.image;
            Sprite sprite = Resources.Load<Sprite>("UiAutomaticsFinish26/materials/cobalt");
            Assert.IsTrue(AutomaticsPressFeedback26.BindMaterialPlate(button.image, sprite, Color.white));
            AutomaticsPressFeedback26.Attach(button, true); var effect = button.GetComponent<AutomaticsPressFeedback26>();
            Invoke(effect, "OnApplicationFocus", true); Invoke(effect, "CreateSheen");
            Image plate = button.transform.Find("Auto26MaterialPlate").GetComponent<Image>();
            RectTransform sheen = Field<RectTransform>(effect, "sheenRoot");
            Assert.AreEqual(plate.transform, sheen.parent); Assert.AreSame(sprite, sheen.GetComponent<Image>().sprite);
            Vector2 rootPosition = hit.anchoredPosition, visualPosition = plate.rectTransform.anchoredPosition;
            var data = new PointerEventData(system) { pointerId = 1, button = PointerEventData.InputButton.Left };
            effect.OnPointerDown(data); yield return new WaitForSecondsRealtime(.1f);
            Assert.Less((plate.rectTransform.anchoredPosition - (visualPosition + Vector2.down * 2)).sqrMagnitude, .0001f);
            Assert.AreEqual(.975f, plate.rectTransform.localScale.x, .001f); Assert.AreEqual(rootPosition, hit.anchoredPosition);
            Invoke(effect, "OnApplicationFocus", false); Invoke(effect, "Update");
            Assert.AreEqual(visualPosition, plate.rectTransform.anchoredPosition, $"Exact reset expected=({visualPosition.x:R},{visualPosition.y:R}) actual=({plate.rectTransform.anchoredPosition.x:R},{plate.rectTransform.anchoredPosition.y:R}) delta=({(plate.rectTransform.anchoredPosition-visualPosition).x:R},{(plate.rectTransform.anchoredPosition-visualPosition).y:R}) UIunits"); Assert.AreEqual(Vector3.one, plate.rectTransform.localScale);
            Assert.IsFalse(sheen.gameObject.activeSelf);
            effect.enabled = false; Assert.AreSame(button.image, button.targetGraphic); Assert.IsFalse(plate.gameObject.activeSelf);
            button.image.enabled = false;
            effect.enabled = true; Invoke(effect, "OnApplicationFocus", true); Invoke(effect, "Update");
            Assert.IsFalse(plate.gameObject.activeSelf, "A hidden original Graphic must not grow a visible replacement.");
            button.image.enabled = true; Invoke(effect, "LateUpdate");
            Assert.AreSame(plate, button.targetGraphic); Assert.IsTrue(plate.gameObject.activeSelf); Assert.AreEqual(plate.transform, sheen.parent);
            effect.ReduceMotion = true; effect.OnPointerDown(data); yield return new WaitForSecondsRealtime(.1f);
            Assert.AreEqual(visualPosition, plate.rectTransform.anchoredPosition, $"Exact reset expected=({visualPosition.x:R},{visualPosition.y:R}) actual=({plate.rectTransform.anchoredPosition.x:R},{plate.rectTransform.anchoredPosition.y:R}) delta=({(plate.rectTransform.anchoredPosition-visualPosition).x:R},{(plate.rectTransform.anchoredPosition-visualPosition).y:R}) UIunits"); Assert.AreEqual(Vector3.one, plate.rectTransform.localScale);
            Assert.IsFalse(sheen.gameObject.activeSelf); Assert.AreEqual(rootPosition, hit.anchoredPosition);
        }

        [UnityTest] public IEnumerator Polish28EnvironmentAndLivePortraitsKeepCellsDisclosureAndOwnedCleanup()
        {
            AutomaticsWorkshopView view = Workshop(out RawImage target);
            view.ShowBattle(new AutomaticsView {
                robots = new[] { new RobotState { hp = 10, energy = 2, x = 1, y = 2 }, new RobotState { hp = 11, energy = 4, x = 5, y = 2 } },
                self_blueprint = R1AutomaticsProgram.Default()
            }, 1);
            RawImage left = Target(36, 36), right = Target(36, 36);
            view.AttachPortrait(left, 0, false); view.AttachPortrait(right, 1, true); yield return null;
            Assert.That(Robot(view, 0).localPosition.x, Is.EqualTo(-1.9f).Within(.001));
            Assert.That(Robot(view, 1).localPosition.x, Is.EqualTo(1.9f).Within(.001));
            Assert.IsFalse(Robot(view, 0).Find("RepairModule").gameObject.activeSelf);
            GameObject world = Field<GameObject>(view, "world");
            Transform background = Field<Transform>(view, "environmentBackdrop28");
            Assert.IsNotNull(background); Assert.IsTrue(background.IsChildOf(Field<Camera>(view, "view").transform));
            Assert.AreSame(Resources.Load<Texture2D>("UiPolish28/auto/courtyard-environment"), Field<Texture2D>(view, "environmentTexture28"));
            foreach (int seat in new[] { 0, 1 })
            {
                Transform portrait = world.transform.Find("StockHeadPortrait28-" + seat); Assert.IsNotNull(portrait);
                Assert.IsFalse(portrait.GetComponentsInChildren<Transform>(true).Any(x => x.name.Contains("Module") || x.name.Contains("Shield") || x.name.Contains("Repair")));
            }
            var textures = new[] { (RenderTexture)left.texture, (RenderTexture)right.texture };
            foreach (RenderTexture texture in textures) { Assert.IsTrue(texture.IsCreated()); Assert.AreEqual(128, texture.width); Assert.AreEqual(128, texture.height); }
            right.gameObject.SetActive(false); yield return null;
            Assert.IsFalse(Field<Camera[]>(view, "portraitCameras28")[1].enabled); Assert.IsTrue(world.activeSelf);
            foreach (Vector2 size in new[] { new Vector2(336, 300), new Vector2(280, 390) })
            {
                target.rectTransform.sizeDelta = size; yield return null;
                Assert.That((float)((RenderTexture)target.texture).width / ((RenderTexture)target.texture).height, Is.EqualTo(size.x / size.y).Within(.015));
            }
            UnityEngine.Object.Destroy(view.gameObject); yield return null;
            Assert.IsTrue(textures.All(x => x == null)); Assert.IsNull(left.texture);
        }

        [UnityTearDown] public IEnumerator Cleanup()
        {
            foreach (GameObject root in roots) if (root != null) UnityEngine.Object.Destroy(root);
            roots.Clear(); yield return null;
        }

        [UnityTest] public IEnumerator ModuleIcon29DefersGraphicMutationUntilCanvasRebuildEndsAndRestoresLegacy()
        {
            GameObject host = New("ModuleIconCanvas29", typeof(RectTransform), typeof(Canvas));
            host.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            Button button = New("Draft20Module-move", typeof(RectTransform), typeof(Image), typeof(Button)).GetComponent<Button>();
            button.transform.SetParent(host.transform, false);
            RectTransform hit = (RectTransform)button.transform; hit.sizeDelta = new Vector2(240, 100);
            var slotObject = new GameObject("Icon-move", typeof(RectTransform)); slotObject.transform.SetParent(hit, false);
            RectTransform slot = slotObject.GetComponent<RectTransform>(); slot.anchorMin = Vector2.zero; slot.anchorMax = Vector2.one;
            slot.offsetMin = slot.offsetMax = Vector2.zero;
            var legacyObject = new GameObject("Legacy", typeof(RectTransform), typeof(Image)); legacyObject.transform.SetParent(slot, false);
            Image legacy = legacyObject.GetComponent<Image>(); legacy.enabled = true;
            UIReference24ModuleIcon.Attach(button, "move");
            var skin = button.GetComponent<UIReference24ModuleIcon>();
            Image icon = button.GetComponentsInChildren<Image>(true).Single(x => x.name == "UI24ModuleIcon");
            yield return null; Assert.IsTrue(icon.enabled); Assert.IsFalse(legacy.enabled);
            bool sawLayout = false;
            var probe = button.gameObject.AddComponent<ModuleIconLayoutProbe29>();
            probe.DuringLayout = () =>
            {
                Assert.IsTrue(CanvasUpdateRegistry.IsRebuildingLayout()); sawLayout = true;
                hit.sizeDelta = new Vector2(20, 20); // Real dimension callback must only invalidate.
                Invoke(skin, "Place"); // Other synchronous callers must defer too.
                Assert.IsTrue(icon.enabled, "Do not remove a Graphic from the active rebuild list.");
                Assert.IsFalse(legacy.enabled);
            };
            LayoutRebuilder.MarkLayoutForRebuild(hit); Canvas.ForceUpdateCanvases();
            Assert.IsTrue(sawLayout); probe.DuringLayout = null;
            yield return null;
            Assert.IsFalse(icon.enabled); Assert.IsTrue(legacy.enabled, "The deferred non-fitting icon must restore the existing renderer.");
            hit.sizeDelta = new Vector2(240, 100); yield return null;
            Assert.IsTrue(icon.enabled); Assert.IsFalse(legacy.enabled); Assert.IsFalse(icon.raycastTarget);
            UnityEngine.Object.DestroyImmediate(skin);
            Assert.IsTrue(legacy.enabled, "Disposal restores the pre-skin renderer state.");
            yield return null; Assert.IsTrue(icon == null, "Disposal releases only the allocated icon.");
        }
    }
}
