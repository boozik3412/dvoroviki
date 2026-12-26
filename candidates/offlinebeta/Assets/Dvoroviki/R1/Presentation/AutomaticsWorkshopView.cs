#nullable enable
using System;
using System.Collections.Generic;
using Dvoroviki.R1.Wire;
using Dvoroviki.R1.Client;
using UnityEngine;
using UnityEngine.UI;
namespace Dvoroviki.R1.Presentation
{
    /// <summary>Executable courtyard/workshop, raised7x5 board and modular
    /// wheeled robots. Geometry/materials are prototype, not production approval.
    /// Positions and combat effects follow server snapshots, never local combat.</summary>
    public sealed class AutomaticsWorkshopView : MonoBehaviour
    {
        private const int PreviewLayer = 29;
        private static int nextPreview;
        private GameObject? world, board;
        private Camera? view;
        private RawImage? attached;
        private int textureWidth, textureHeight;
        private readonly GameObject[] occupancy = new GameObject[2];
        private GameObject[] wheels = Array.Empty<GameObject>(), impulses = Array.Empty<GameObject>(), dashes = Array.Empty<GameObject>();
        private Renderer[][] eyes = Array.Empty<Renderer[]>();
        private RenderTexture? texture;
        private Transform[] robots = Array.Empty<Transform>();
        private GameObject[] shields = Array.Empty<GameObject>(), repairs = Array.Empty<GameObject>();
        private Vector3[] targets = new Vector3[2];
        private Material[] accents = Array.Empty<Material>();
        private readonly List<Material> materials = new List<Material>();
        private readonly List<Mesh> meshes = new List<Mesh>();
        private readonly Dictionary<Vector4, Mesh> roundedMeshes = new Dictionary<Vector4, Mesh>();
        private bool builder;
        private bool screenBackdrop29;
        private Transform? environmentBackdrop28;
        private Material? environmentMaterial28;
        private Texture2D? environmentTexture28;
        private readonly Camera?[] portraitCameras28 = new Camera?[2];
        private readonly RenderTexture?[] portraitTextures28 = new RenderTexture?[2];
        private readonly RawImage?[] portraitTargets28 = new RawImage?[2];
        private Material? cream, slate, rubber, wood, brick, leaf, visor, eyeBlue, eyeOrange, steel, tileWarm, tileCool, contact;
        public void Attach(RawImage target)
        {
            if (world == null)
            {
                try { CreateWorld(); }
                catch (InvalidOperationException) { ReleasePreview(); throw; }
            }
            attached = target; ResizeForTarget(); target.texture = texture; SetVisible(true);
        }
        public void SetVisible(bool visible) { if (world != null) world.SetActive(visible); }
        public void SetScreenBackdrop29(bool enabled)
        {
            screenBackdrop29 = enabled;
            if (view != null) view.backgroundColor = enabled ? Color.clear : new Color32(218, 202, 170, 255);
            if (environmentBackdrop28 != null) environmentBackdrop28.gameObject.SetActive(!enabled);
        }
        public void ShowBuilder(AutomaticsBlueprint blueprint)
        {
            if (world == null) CreateWorld();
            builder = true; board!.SetActive(false); robots[1].gameObject.SetActive(false);
            robots[0].gameObject.SetActive(true); robots[0].localScale = Vector3.one * 1.5f;
            targets[0] = new Vector3(0, .05f, 0); robots[0].localPosition = targets[0];
            robots[0].localRotation = Quaternion.Euler(0, -16, 0);
            PaintTeam(0, true);
            string[] selected = blueprint.modules ?? Array.Empty<string>();
            wheels[0].SetActive(Array.IndexOf(selected, "move") >= 0);
            impulses[0].SetActive(Array.IndexOf(selected, "impulse") >= 0);
            shields[0].SetActive(Array.IndexOf(selected, "shield") >= 0);
            repairs[0].SetActive(Array.IndexOf(selected, "repair") >= 0);
            dashes[0].SetActive(Array.IndexOf(selected, "dash") >= 0);
            PositionCamera(new Vector3(0, 2.5f, -6), new Vector3(0, 1.2f, 0), 36);
        }

        public void ShowBattle(AutomaticsView state, long self)
        {
            if (!R1AutomaticsMatchView.ValidRobots(state.robots) || self < 0 || self > 1)
                throw new ArgumentException("Server robot snapshot required.", nameof(state));
            if (world == null) CreateWorld();
            builder = false; board!.SetActive(true);
            for (int index = 0; index < 2; index++)
            {
                RobotState robot = state.robots[index];
                PlaceRobot(index, robot.x, robot.y);
                PaintTeam(index, index == self);
                // Only own disclosed blueprint is available in live battle.
                string[] known = index == self ? state.self_blueprint?.modules ?? Array.Empty<string>() : Array.Empty<string>();
                wheels[index].SetActive(true); impulses[index].SetActive(true);
                shields[index].SetActive(Array.IndexOf(known, "shield") >= 0);
                repairs[index].SetActive(Array.IndexOf(known, "repair") >= 0);
                dashes[index].SetActive(Array.IndexOf(known, "dash") >= 0);
            }
            PositionCamera(new Vector3(.1f, 11f, -5.2f), new Vector3(0, .45f, 0), 42);
        }

        public void ShowReplayFrame(AutomaticsReplayFrame frame, long self)
        {
            if (self < 0 || self > 1) throw new ArgumentOutOfRangeException(nameof(self));
            if (world == null) CreateWorld();
            builder = false; board!.SetActive(true);
            for (int index = 0; index < 2; index++)
            {
                AutomaticsReplayRobot robot = frame.Robots[index];
                PlaceRobot(index, robot.X, robot.Y);
                PaintTeam(index, index == self);
                wheels[index].SetActive(true); impulses[index].SetActive(true);
                // Actual frame effects only; no reconstruction of opponent build.
                shields[index].SetActive(robot.Shield > 0);
                repairs[index].SetActive(robot.Repair > 0);
                dashes[index].SetActive(robot.Action == "dash");
            }
            PositionCamera(new Vector3(.1f, 11f, -5.2f), new Vector3(0, .45f, 0), 42);
        }

        private void PlaceRobot(int seat, long x, long y)
        {
            robots[seat].gameObject.SetActive(true); robots[seat].localScale = Vector3.one * .85f;
            targets[seat] = new Vector3((x - 3) * .95f, .38f, (y - 2) * .95f);
            // Snapshots and backward seeks are exact: never traverse invented cells.
            robots[seat].localPosition = targets[seat];
            robots[seat].localRotation = Quaternion.Euler(0, seat == 0 ? -85 : 85, 0);
            occupancy[seat].transform.localPosition = new Vector3((x - 3) * .95f, .331f, (y - 2) * .95f);
        }

        private void PaintTeam(int seat, bool mine)
        {
            accents[seat].SetColor("_BaseColor", mine ? new Color32(22, 89, 206, 255) : new Color32(206, 96, 59, 255));
            foreach (Renderer eye in eyes[seat]) eye.sharedMaterial = mine ? eyeBlue! : eyeOrange!;
        }

        public void AttachPortrait(RawImage target, int seat, bool mine)
        {
            if (seat < 0 || seat > 1) throw new ArgumentOutOfRangeException(nameof(seat));
            if (world == null) CreateWorld();
            if (portraitCameras28[seat] == null)
            {
                var portraitRoot = new GameObject("StockHeadPortrait28-" + seat); portraitRoot.transform.SetParent(world!.transform, false);
                portraitRoot.transform.localPosition = new Vector3(40 + seat * 5, 0, 0);
                portraitRoot.transform.localRotation = Quaternion.Euler(0, -12, 0);
                var lamps = new List<Renderer>(eyes[seat]);
                foreach (Transform part in robots[seat])
                {
                    if (part.name != "Head" && part.name != "HeadEnamel" && part.name != "Visor" && part.name != "VisorRim" &&
                        part.name != "Eye" && part.name != "Antenna" && part.name != "AntennaTip") continue;
                    GameObject clone = Instantiate(part.gameObject, portraitRoot.transform, false);
                    clone.name = part.name;
                    if (part.name == "Eye") lamps.Add(clone.GetComponent<Renderer>());
                }
                eyes[seat] = lamps.ToArray(); // Generic stock head only, never opponent's undisclosed modules.
                var cameraHost = new GameObject("StockHeadCamera28-" + seat); cameraHost.transform.SetParent(world.transform, false);
                cameraHost.transform.localPosition = new Vector3(40 + seat * 5, 1.18f, -2);
                cameraHost.transform.LookAt(portraitRoot.transform.TransformPoint(new Vector3(0, 1.18f, 0)));
                Camera camera = cameraHost.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = .55f;
                camera.aspect = 1; camera.nearClipPlane = .1f; camera.farClipPlane = 3; camera.allowHDR = false;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.clear; camera.cullingMask = 1 << PreviewLayer;
                var texture = new RenderTexture(128, 128, 24, RenderTextureFormat.ARGB32) { name = "StockHeadPortrait28-" + seat, antiAliasing = 2 };
                texture.Create(); camera.targetTexture = texture; portraitCameras28[seat] = camera; portraitTextures28[seat] = texture;
            }
            portraitTargets28[seat] = target; target.texture = portraitTextures28[seat]; target.raycastTarget = false;
            PaintTeam(seat, mine); SetVisible(true);
        }

        private void LateUpdate()
        {
            if (world == null || !world.activeSelf) return;
            bool stageVisible = attached != null && attached.isActiveAndEnabled;
            bool portraitsVisible = false;
            for (int i = 0; i < 2; i++) if (portraitCameras28[i] != null)
            {
                bool visible = portraitTargets28[i] != null && portraitTargets28[i]!.isActiveAndEnabled;
                portraitCameras28[i]!.enabled = visible; portraitsVisible |= visible;
            }
            if (view != null) view.enabled = stageVisible;
            if (!stageVisible && !portraitsVisible) { SetVisible(false); return; }
            if (stageVisible) ResizeForTarget();
            if (builder) robots[0].localRotation = Quaternion.Euler(0,
                AutomaticsPressFeedback26.ReducedMotionRequested?.Invoke() == true ? -16 : -16 + Mathf.Sin(Time.unscaledTime * .35f) * 3, 0);
        }

        private void ResizeForTarget()
        {
            if (attached == null || view == null) return;
            Vector2 size = attached.rectTransform.rect.size;
            if (size.x <= 1 || size.y <= 1) return;
            float pixelScale = attached.canvas != null ? attached.canvas.scaleFactor : 1;
            float longest = Mathf.Max(size.x, size.y);
            float resolution = Mathf.Clamp(longest * pixelScale, 256, 1024);
            int width = Mathf.Max(1, Mathf.RoundToInt(resolution * size.x / longest));
            int height = Mathf.Max(1, Mathf.RoundToInt(resolution * size.y / longest));
            if (texture != null && textureWidth == width && textureHeight == height) return;
            if (texture != null)
            {
                view.targetTexture = null;
                texture.Release(); Destroy(texture);
            }
            textureWidth = width; textureHeight = height;
            texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
                { name = "C04_Workshop_Live3D", antiAliasing = 2 };
            texture.Create(); view.targetTexture = texture; view.aspect = (float)width / height;
            attached.texture = texture;
            FitCamera();
        }

        private void FitCamera()
        {
            if (view == null || world == null) return;
            // All board corners or the tallest selected module fit the actual UI aspect.
            Bounds bounds = new Bounds(new Vector3(0, .8f, 0), new Vector3(7.6f, 2.3f, 5.7f));
            if (builder)
            {
                bool first = true;
                foreach (Renderer renderer in robots[0].GetComponentsInChildren<Renderer>(false))
                {
                    Bounds item = renderer.bounds;
                    item.center -= world.transform.position;
                    if (first) { bounds = item; first = false; } else bounds.Encapsulate(item);
                }
            }
            // Center the actual fit bounds in both views; no transparent strip above the arena.
            Vector3 centerInView = view.transform.InverseTransformPoint(world.transform.TransformPoint(bounds.center));
            view.transform.position += view.transform.right * centerInView.x + view.transform.up * centerInView.y;
            float x = 0, y = 0;
            for (int a = -1; a <= 1; a += 2) for (int b = -1; b <= 1; b += 2) for (int c = -1; c <= 1; c += 2)
            {
                Vector3 corner = bounds.center + Vector3.Scale(bounds.extents, new Vector3(a, b, c));
                Vector3 cameraPoint = view.transform.InverseTransformPoint(world.transform.TransformPoint(corner));
                x = Mathf.Max(x, Mathf.Abs(cameraPoint.x)); y = Mathf.Max(y, Mathf.Abs(cameraPoint.y));
            }
            view.orthographic = true;
            view.orthographicSize = Mathf.Max(y, x / Mathf.Max(.1f, view.aspect)) * (builder ? 1.2f : 1.1f);
            FitEnvironment28();
        }

        private void FitEnvironment28()
        {
            if (environmentBackdrop28 == null || environmentMaterial28 == null || environmentTexture28 == null || view == null) return;
            environmentBackdrop28.localScale = new Vector3(view.orthographicSize * 2 * view.aspect, view.orthographicSize * 2, 1);
            float imageAspect = (float)environmentTexture28.width / environmentTexture28.height;
            Vector2 scale = view.aspect > imageAspect ? new Vector2(1, imageAspect / view.aspect) : new Vector2(view.aspect / imageAspect, 1);
            environmentMaterial28.SetTextureScale("_MainTex", scale);
            environmentMaterial28.SetTextureOffset("_MainTex", new Vector2((1 - scale.x) * .5f, (1 - scale.y) * .5f));
        }

        private void CreateWorld()
        {
            world = new GameObject("C04_Automatics_ApprovedDirection_PrototypeGeometry"); world.transform.position = new Vector3(12000 + nextPreview++ * 100, 12000, 12000);
            cream = Material("CeramicCream", new Color32(236, 231, 215, 255), .62f, metallic: .02f); slate = Material("WorkshopSlate", new Color32(52, 72, 91, 255), .5f, metallic: .55f);
            rubber = Material("Rubber", new Color32(37, 42, 49, 255), .16f, metallic: 0); wood = Material("WarmWood", new Color32(138, 93, 51, 255), .1f);
            brick = Material("CourtyardBrick", new Color32(151, 90, 66, 255), .05f); leaf = Material("CourtyardLeaf", new Color32(91, 123, 54, 255), .05f);
            visor = Material("RobotVisor", new Color32(7, 21, 36, 255), .88f, metallic: 0); eyeBlue = Material("BlueLight", new Color32(53, 214, 255, 255), .7f, true); eyeOrange = Material("WarmLight", new Color32(255, 178, 61, 255), .7f, true);
            steel = Material("BrushedSteel", new Color32(132, 144, 156, 255), .58f, metallic: .78f);
            tileWarm = Material("ArenaCeramicWarm", new Color32(213, 204, 190, 255), .35f, metallic: 0);
            tileCool = Material("ArenaCeramicCool", new Color32(209, 200, 186, 255), .35f, metallic: 0);
            contact = Material("ContactShadow", new Color32(44, 32, 23, 65), 0, metallic: 0);
            contact.SetFloat("_ZWrite", 0); contact.renderQueue = 3000;
            environmentTexture28 = Resources.Load<Texture2D>("UiPolish28/auto/courtyard-environment");
            if (environmentTexture28 == null)
            {
                Shape("Courtyard", PrimitiveType.Cube, world.transform, new Vector3(0, -.125f, 1), new Vector3(16, .25f, 13), cream);
                for (int i = 0; i < 16; i++) Shape("PavingJoint", PrimitiveType.Cube, world.transform, new Vector3(i - 7.5f, .006f, 1), new Vector3(.025f, .012f, 12), slate);
                for (int row = 0; row < 3; row++) for (int col = 0; col < 8; col++)
                    Shape("Brick", PrimitiveType.Cube, world.transform, new Vector3((col - 3.5f) * 1.7f + row % 2 * .4f, row * .65f, 6), new Vector3(1.62f, .58f, .5f), brick);
                for (int i = 0; i < 3; i++)
                {
                    float x = i == 0 ? -6 : i == 1 ? 6 : -5.5f;
                    Shape("TreePot", PrimitiveType.Cylinder, world.transform, new Vector3(x, -.1f, 3.6f + i * .2f), new Vector3(.7f, .45f, .7f), wood);
                    Shape("TreeTrunk", PrimitiveType.Cylinder, world.transform, new Vector3(x, 1.1f, 3.6f), new Vector3(.14f, 1.2f, .14f), wood);
                    Shape("TreeCrown", PrimitiveType.Sphere, world.transform, new Vector3(x, 2.6f, 3.6f), new Vector3(2.3f, 2.0f, 1.9f), leaf);
                }
                foreach (float x in new[] { -5.4f, 5.4f })
                {
                    Shape("Workbench", PrimitiveType.Cube, world.transform, new Vector3(x, .15f, .4f), new Vector3(1.7f, .18f, 2.2f), wood);
                    foreach (float z in new[] { -.4f, 1.1f }) Shape("WorkbenchLeg", PrimitiveType.Cube, world.transform, new Vector3(x, -.1f, z), new Vector3(.2f, .7f, .2f), slate);
                }
            }
            board = new GameObject("Raised_7x5_ServerBoard"); board.transform.SetParent(world.transform, false);
            RoundedShape("RaisedFrame", board.transform, Vector3.zero, new Vector3(7.15f, .45f, 5.2f), .14f, slate);
            for (int row = 0; row < 5; row++) for (int col = 0; col < 7; col++)
                RoundedShape("Tile_" + col + "_" + row, board.transform, new Vector3((col - 3) * .95f, .25f, (row - 2) * .95f), new Vector3(.9f, .13f, .9f), .045f, (row + col) % 3 == 0 ? tileCool : tileWarm);
            accents = new[] { Material("IndigoTeam", new Color32(22, 89, 206, 255), .70f, metallic: .12f), Material("CoralTeam", new Color32(206, 96, 59, 255), .64f, metallic: .10f) };
            Shape("IndigoRail", PrimitiveType.Cube, board.transform, new Vector3(-3.52f, .26f, 0), new Vector3(.17f, .3f, 4.9f), accents[0]);
            Shape("CoralRail", PrimitiveType.Cube, board.transform, new Vector3(3.52f, .26f, 0), new Vector3(.17f, .3f, 4.9f), accents[1]);
            foreach (float x in new[] { -3.48f, 3.48f }) foreach (float z in new[] { -2.42f, 2.42f })
            {
                RoundedShape("CornerGuard", board.transform, new Vector3(x, .27f, z), new Vector3(.36f, .22f, .42f), .08f, accents[x < 0 ? 0 : 1]);
                Shape("FrameBolt", PrimitiveType.Sphere, board.transform, new Vector3(x, .4f, z), Vector3.one * .07f, steel!);
            }
            foreach (float x in new[] { -2.4f, 0, 2.4f })
                RoundedShape("WarmArenaLamp", board.transform, new Vector3(x, .08f, -2.61f), new Vector3(.45f, .08f, .035f), .025f, eyeOrange!);

            robots = new Transform[2]; shields = new GameObject[2]; repairs = new GameObject[2];
            wheels = new GameObject[2]; impulses = new GameObject[2]; dashes = new GameObject[2]; eyes = new Renderer[2][];
            for (int i = 0; i < 2; i++)
                occupancy[i] = Shape("ServerCellSeat" + i, PrimitiveType.Cube, board.transform, Vector3.zero, new Vector3(.86f, .018f, .86f), accents[i]);
            for (int i = 0; i < 2; i++) robots[i] = Robot(i, out shields[i], out repairs[i]);
            var cameraObject = new GameObject("WorkshopCamera"); cameraObject.transform.SetParent(world.transform, false); view = cameraObject.AddComponent<Camera>();
            textureWidth = 768; textureHeight = 640;
            texture = new RenderTexture(textureWidth, textureHeight, 24, RenderTextureFormat.ARGB32) { name = "C04_Workshop_Live3D", antiAliasing = 2 }; texture.Create();
            view.targetTexture = texture; view.cullingMask = 1 << PreviewLayer; view.clearFlags = CameraClearFlags.SolidColor; view.backgroundColor = new Color32(218, 202, 170, 255); view.nearClipPlane = .1f; view.farClipPlane = 55; view.allowHDR = false;
            if (environmentTexture28 != null)
            {
                environmentMaterial28 = Material("EnvironmentOnly28", Color.white, 0, metallic: 0);
                environmentMaterial28.SetTexture("_MainTex", environmentTexture28); environmentMaterial28.SetFloat("_EnvironmentOnly", 1);
                environmentMaterial28.SetFloat("_Cull", 0);
                environmentMaterial28.renderQueue = 1000;
                environmentBackdrop28 = Shape("CourtyardEnvironmentOnly28", PrimitiveType.Quad, view.transform,
                    new Vector3(0, 0, 40), Vector3.one, environmentMaterial28).transform;
            }
            SetScreenBackdrop29(screenBackdrop29);
            // The resource shader supplies bounded prototype lighting. No
            // directional light can displace lighting in the existing HQ.
            foreach (Transform child in world.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = PreviewLayer;
        }
        private Transform Robot(int index, out GameObject shield, out GameObject repair)
        {
            var root = new GameObject(index == 0 ? "ModularRobotA" : "ModularRobotB"); root.transform.SetParent(world!.transform, false);
            Transform parent = root.transform; Material team = accents[index];
            wheels[index] = new GameObject("MoveModule"); wheels[index].transform.SetParent(parent, false);
            impulses[index] = new GameObject("ImpulseAssembly"); impulses[index].transform.SetParent(parent, false);
            Shape("ContactShadow", PrimitiveType.Sphere, parent, new Vector3(0, -.035f, 0), new Vector3(1.18f, .008f, 1.08f), contact!);
            RoundedShape("RoundedBase", parent, new Vector3(0, .29f, 0), new Vector3(.94f, .26f, .84f), .1f, slate!);
            foreach (float x in new[] { -.42f, .42f }) foreach (float z in new[] { -.28f, .28f })
            {
                GameObject tire = Shape("Wheel", PrimitiveType.Cylinder, wheels[index].transform, new Vector3(x, .24f, z), new Vector3(.51f, .11f, .51f), rubber!);
                tire.transform.localRotation = Quaternion.Euler(0, 0, 90);
                GameObject hub = Shape("WheelHub", PrimitiveType.Cylinder, wheels[index].transform, new Vector3(x * 1.22f, .24f, z), new Vector3(.31f, .018f, .31f), team);
                hub.transform.localRotation = Quaternion.Euler(0, 0, 90);
                GameObject axle = Shape("SteelAxle", PrimitiveType.Cylinder, wheels[index].transform, new Vector3(x * 1.27f, .24f, z), new Vector3(.12f, .022f, .12f), steel!);
                axle.transform.localRotation = Quaternion.Euler(0, 0, 90);
                // Sparse substantial tread blocks retain the same four-wheel silhouette.
                for (int step = 0; step < 12; step++)
                {
                    float angle = step * Mathf.PI / 6;
                    GameObject tread = RoundedShape("TireTread", wheels[index].transform,
                        new Vector3(x, .24f + Mathf.Cos(angle) * .25f, z + Mathf.Sin(angle) * .25f), new Vector3(.22f, .07f, .085f), .018f, rubber!);
                    tread.transform.localRotation = Quaternion.Euler(step * 30, 0, 0);
                }
            }
            RoundedShape("Torso", parent, new Vector3(0, .63f, -.01f), new Vector3(.82f, .59f, .7f), .15f, cream!);
            RoundedShape("TeamChest", parent, new Vector3(0, .53f, -.365f), new Vector3(.37f, .28f, .045f), .025f, team);
            var eyeRenderers = new List<Renderer>();
            foreach (float x in new[] { -.29f, .29f })
            {
                GameObject shoulder = RoundedShape("ShoulderEnamel", parent, new Vector3(x, .83f, -.34f), new Vector3(.22f, .095f, .07f), .03f, team);
                shoulder.transform.localRotation = Quaternion.Euler(0, 0, x < 0 ? -18 : 18);
                eyeRenderers.Add(RoundedShape("ShoulderLight", shoulder.transform, new Vector3(0, 0, -.04f), new Vector3(.15f, .022f, .012f), .008f, index == 0 ? eyeBlue! : eyeOrange!).GetComponent<Renderer>());
            }
            RoundedShape("Head", parent, new Vector3(0, 1.05f, -.015f), new Vector3(.82f, .56f, .66f), .16f, cream!);
            RoundedShape("HeadEnamel", parent, new Vector3(0, 1.29f, .005f), new Vector3(.56f, .07f, .43f), .03f, team);
            RoundedShape("VisorRim", parent, new Vector3(0, 1.05f, -.335f), new Vector3(.67f, .38f, .065f), .09f, steel!);
            RoundedShape("Visor", parent, new Vector3(0, 1.05f, -.375f), new Vector3(.61f, .32f, .04f), .075f, visor!);
            foreach (float x in new[] { -.15f, .15f })
            {
                // Two stable curved cyan/amber eyes; no blinking or inferred game event.
                GameObject eye = RoundedShape("Eye", parent, new Vector3(x, 1.07f, -.402f), new Vector3(.10f, .155f, .018f), .045f, index == 0 ? eyeBlue! : eyeOrange!);
                eyeRenderers.Add(eye.GetComponent<Renderer>());
            }
            Shape("Antenna", PrimitiveType.Cylinder, parent, new Vector3(.16f, 1.46f, .03f), new Vector3(.035f, .14f, .035f), slate!);
            RoundedShape("AntennaTip", parent, new Vector3(.16f, 1.59f, .03f), new Vector3(.065f, .13f, .06f), .025f, team);
            GameObject gun = Shape("ImpulseModule", PrimitiveType.Cylinder, impulses[index].transform, new Vector3(-.5f, .75f, -.12f), new Vector3(.33f, .25f, .33f), team);
            gun.transform.localRotation = Quaternion.Euler(90, 0, 0);
            foreach (float z in new[] { -.36f, .04f })
            {
                GameObject ring = Shape("ImpulseRim", PrimitiveType.Cylinder, impulses[index].transform, new Vector3(-.5f, .75f, z), new Vector3(.37f, .035f, .37f), steel!);
                ring.transform.localRotation = Quaternion.Euler(90, 0, 0);
            }
            GameObject lens = Shape("ImpulseLight", PrimitiveType.Sphere, impulses[index].transform, new Vector3(-.5f, .75f, -.405f), new Vector3(.25f, .25f, .035f), eyeBlue!);
            eyeRenderers.Add(lens.GetComponent<Renderer>()); eyes[index] = eyeRenderers.ToArray();
            shield = Shape("ShieldModule", PrimitiveType.Cylinder, parent, new Vector3(.51f, .7f, -.10f), new Vector3(.56f, .055f, .56f), steel!);
            shield.transform.localRotation = Quaternion.Euler(75, 0, 0);
            Shape("ShieldEnamel", PrimitiveType.Cylinder, shield.transform, new Vector3(0, .9f, 0), new Vector3(.88f, .18f, .88f), team);
            Shape("ShieldBoss", PrimitiveType.Cylinder, shield.transform, new Vector3(0, 1.12f, 0), new Vector3(.36f, .2f, .36f), cream!);
            for (int i = 0; i < 6; i++)
            {
                float angle = i * Mathf.PI / 3;
                Shape("ShieldBolt", PrimitiveType.Sphere, shield.transform, new Vector3(Mathf.Cos(angle) * .4f, 1.12f, Mathf.Sin(angle) * .4f), Vector3.one * .095f, steel!);
            }
            repair = new GameObject("RepairModule"); repair.transform.SetParent(parent, false);
            GameObject arm = RoundedShape("RepairArm", repair.transform, new Vector3(.30f, 1.36f, .22f), new Vector3(.12f, .58f, .12f), .045f, slate!);
            arm.transform.localRotation = Quaternion.Euler(0, 0, -14);
            RoundedShape("RepairCase", repair.transform, new Vector3(.34f, 1.46f, .21f), new Vector3(.28f, .25f, .22f), .06f, cream!);
            RoundedShape("RepairCrossH", repair.transform, new Vector3(.34f, 1.46f, .09f), new Vector3(.16f, .055f, .018f), .01f, team);
            RoundedShape("RepairCrossV", repair.transform, new Vector3(.34f, 1.46f, .08f), new Vector3(.055f, .16f, .018f), .01f, team);
            foreach (float x in new[] { .23f, .45f }) RoundedShape("WrenchJaw", repair.transform, new Vector3(x, 1.79f, .22f), new Vector3(.09f, .22f, .12f), .025f, steel!);
            RoundedShape("WrenchBase", repair.transform, new Vector3(.34f, 1.67f, .22f), new Vector3(.30f, .11f, .12f), .03f, steel!);
            dashes[index] = new GameObject("DashModule"); dashes[index].transform.SetParent(parent, false);
            foreach (float x in new[] { -.22f, .22f })
            {
                GameObject booster = Shape("DashBooster", PrimitiveType.Cylinder, dashes[index].transform,
                    new Vector3(x, .52f, .36f), new Vector3(.14f, .2f, .14f), team);
                booster.transform.localRotation = Quaternion.Euler(90, 0, 0);
            }
            return parent;
        }

        private GameObject RoundedShape(string name, Transform parent, Vector3 position, Vector3 size, float radius, Material material)
        {
            var value = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)); value.transform.SetParent(parent, false);
            value.transform.localPosition = position; value.layer = PreviewLayer;
            Vector4 key = new Vector4(size.x, size.y, size.z, radius);
            if (roundedMeshes.TryGetValue(key, out Mesh existing))
            {
                value.GetComponent<MeshFilter>().sharedMesh = existing;
                value.GetComponent<MeshRenderer>().sharedMaterial = material; return value;
            }
            const int segments = 4;
            var vertices = new List<Vector3>(); var normals = new List<Vector3>(); var indices = new List<int>();
            Vector3 half = size * .5f;
            Vector3 edge = new Vector3(Mathf.Min(radius, half.x), Mathf.Min(radius, half.y), Mathf.Min(radius, half.z));
            Vector3 inner = half - edge;
            Vector3[] directions = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            foreach (Vector3 normal in directions)
            {
                Vector3 u = Mathf.Abs(normal.y) > .5f ? Vector3.right : Vector3.Cross(Vector3.up, normal);
                Vector3 v = Vector3.Cross(normal, u); int start = vertices.Count;
                for (int y = 0; y <= segments; y++) for (int x = 0; x <= segments; x++)
                {
                    Vector3 point = Vector3.Scale(normal, half) + Vector3.Scale(u, half) * (x * 2f / segments - 1) +
                        Vector3.Scale(v, half) * (y * 2f / segments - 1);
                    Vector3 core = new Vector3(Mathf.Clamp(point.x, -inner.x, inner.x), Mathf.Clamp(point.y, -inner.y, inner.y), Mathf.Clamp(point.z, -inner.z, inner.z));
                    Vector3 delta = point - core;
                    Vector3 rounded = new Vector3(delta.x / edge.x, delta.y / edge.y, delta.z / edge.z).normalized;
                    vertices.Add(core + Vector3.Scale(rounded, edge));
                    normals.Add(new Vector3(rounded.x / edge.x, rounded.y / edge.y, rounded.z / edge.z).normalized);
                }
                for (int y = 0; y < segments; y++) for (int x = 0; x < segments; x++)
                {
                    int a = start + y * (segments + 1) + x, b = a + 1, c = a + segments + 1, d = c + 1;
                    indices.Add(a); indices.Add(b); indices.Add(c); indices.Add(b); indices.Add(d); indices.Add(c);
                }
            }
            var mesh = new Mesh { name = "Auto26Rounded_" + name };
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetTriangles(indices, 0); mesh.RecalculateBounds();
            meshes.Add(mesh); roundedMeshes.Add(key, mesh);
            value.GetComponent<MeshFilter>().sharedMesh = mesh; value.GetComponent<MeshRenderer>().sharedMaterial = material;
            return value;
        }
        private GameObject Shape(string name, PrimitiveType primitive, Transform parent, Vector3 position, Vector3 scale, Material material)
        {
            GameObject value = GameObject.CreatePrimitive(primitive); value.name = name; value.transform.SetParent(parent, false); value.transform.localPosition = position; value.transform.localScale = scale;
            value.layer = PreviewLayer; value.GetComponent<Renderer>().sharedMaterial = material; Collider collider = value.GetComponent<Collider>(); if (collider != null) Destroy(collider); return value;
        }
        private Material Material(string name, Color color, float smoothness, bool emission = false, float metallic = .1f)
        {
            Shader shader = Resources.Load<Shader>("R1Shaders/C04Workshop") ?? throw new InvalidOperationException("Pinned workshop shader resource missing.");
            var value = new Material(shader) { name = name, enableInstancing = true }; value.SetColor("_BaseColor", color); value.color = color; value.SetFloat("_Smoothness", smoothness); value.SetFloat("_Metallic", metallic);
            if (emission) { value.EnableKeyword("_EMISSION"); value.SetColor("_EmissionColor", color * 2.0f); } materials.Add(value); return value;
        }
        private void PositionCamera(Vector3 position, Vector3 lookAt, float fov)
        { view!.transform.localPosition = position; view.transform.LookAt(world!.transform.TransformPoint(lookAt)); view.fieldOfView = fov; FitCamera(); }
        private void ReleasePreview()
        {
            if (attached != null) attached.texture = null;
            if (view != null) view.targetTexture = null;
            if (world != null) { world.SetActive(false); Destroy(world); }
            if (texture != null) { texture.Release(); Destroy(texture); }
            for (int i = 0; i < 2; i++)
            {
                if (portraitTargets28[i] != null) portraitTargets28[i]!.texture = null;
                if (portraitCameras28[i] != null) portraitCameras28[i]!.targetTexture = null;
                if (portraitTextures28[i] != null) { portraitTextures28[i]!.Release(); Destroy(portraitTextures28[i]); }
                portraitTargets28[i] = null; portraitCameras28[i] = null; portraitTextures28[i] = null;
            }
            foreach (Material material in materials) Destroy(material);
            foreach (Mesh mesh in meshes) Destroy(mesh);
            meshes.Clear();
            roundedMeshes.Clear();
            environmentBackdrop28 = null; environmentMaterial28 = null; environmentTexture28 = null;
            materials.Clear(); world = null; board = null; view = null; texture = null; attached = null;
        }
        private void OnDisable() { SetVisible(false); }
        private void OnDestroy() { ReleasePreview(); }
    }
}
