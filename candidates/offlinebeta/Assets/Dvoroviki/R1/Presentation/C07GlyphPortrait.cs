#nullable enable
using System;
using System.Linq;
using Dvoroviki.R1.Wire;
using UnityEngine;
using UnityEngine.UI;
namespace Dvoroviki.R1.Presentation
{
    // Provisional technical asset. This class never recruits, mutates or saves a hero/profile.
    public sealed class C07GlyphPortrait : MonoBehaviour
    {
        private GameObject? stage;
        private RenderTexture? target;
        private Animation? motion;
        public GameObject Model { get; private set; } = null!;
        public bool Playing => motion != null && motion.isPlaying;
        public static bool Eligible(ProfileState? value) => value != null && value.heroes != null &&
            value.heroes.Any(h => h.archetype == "glyph" && h.hero_id == value.active_hero_id);
        public static C07GlyphPortrait? Create(Transform parent, ProfileState? value)
        {
            if (!Eligible(value)) return null;
            var card = new GameObject("GlyphPortrait", typeof(RectTransform), typeof(LayoutElement));
            card.transform.SetParent(parent, false); card.GetComponent<LayoutElement>().preferredHeight = 310;
            return card.AddComponent<C07GlyphPortrait>();
        }
        private void Awake()
        {
            stage = new GameObject("C07GlyphStage"); stage.transform.position = new Vector3(1000, 0, 0);
            Model = Instantiate(Resources.Load<GameObject>("C07Glyph/Glyph") ?? throw new InvalidOperationException("C07 exact prefab missing"), stage.transform);
            foreach (Transform t in Model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 30;
            motion = Model.GetComponent<Animation>();
            target = new RenderTexture(512, 640, 24, RenderTextureFormat.ARGB32); target.Create();
            var image = new GameObject("Image", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
            image.transform.SetParent(transform, false);
            image.GetComponent<RawImage>().texture = target;
            var aspect = image.GetComponent<AspectRatioFitter>(); aspect.aspectRatio = 512f / 640;
            aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            var cameraObject = new GameObject("PortraitCamera", typeof(Camera)); cameraObject.transform.SetParent(stage.transform, false);
            var camera = cameraObject.GetComponent<Camera>(); camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.81f, .87f, .88f);
            camera.cullingMask = 1 << 30; camera.targetTexture = target; camera.orthographic = true; camera.orthographicSize = .64f;
            camera.nearClipPlane = .01f; camera.farClipPlane = 10;
            // Verified FBX conversion: native(x,y,z) -> Unity(-x,z,-y); native front is -Y.
            camera.transform.localPosition = new Vector3(-.22f, .62f, 2.5f); camera.transform.LookAt(stage.transform.position + new Vector3(0, .55f, 0));
            var lightObject = new GameObject("PortraitLight", typeof(Light)); lightObject.transform.SetParent(stage.transform, false);
            var light = lightObject.GetComponent<Light>(); light.type = LightType.Directional; light.cullingMask = 1 << 30; light.intensity = 1.2f;
            lightObject.transform.localRotation = Quaternion.Euler(35, 155, 0);
            Play();
        }
        public void Play() { if (motion != null && motion.clip != null) { motion.wrapMode = WrapMode.Loop; motion.Play(); } }
        public void Pause() { if (motion != null) motion.Stop(); }
        private void OnEnable() { if (stage != null) stage.SetActive(true); Play(); }
        private void OnDisable() { Pause(); if (stage != null) stage.SetActive(false); }
        private void OnDestroy() { if (stage != null) Destroy(stage); if (target != null) { target.Release(); Destroy(target); } }
    }
}
