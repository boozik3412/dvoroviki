using System;
using System.Globalization;
using UnityEngine;

namespace Dvoroviki
{
    public sealed class BootstrapView : MonoBehaviour
    {
        private static readonly Color[] Palette =
        {
            new Color(0.12f, 0.64f, 1.00f),
            new Color(1.00f, 0.45f, 0.18f),
            new Color(0.32f, 0.82f, 0.42f),
            new Color(0.72f, 0.36f, 0.95f)
        };

        private int _counter;
        private int _colorIndex;
        [SerializeField] private Material _technicalMaterial;
        private Transform _visualTransform;
        private Renderer _visualRenderer;
        private Material _visualMaterial;
        private GUIStyle _titleStyle;
        private GUIStyle _internalStyle;
        private GUIStyle _bodyStyle;
        private GUIStyle _buttonStyle;
        private Rect _runtimeBounds;
        private bool _runtimeBoundsResolved;

        public int Counter => _counter;

        public int CurrentColorIndex => _colorIndex;

        public Material TechnicalMaterial => _technicalMaterial;

        public static Rect CalculateButtonRect(Rect screenBounds)
        {
            float horizontalMargin = screenBounds.width * 0.08f;
            float height = Mathf.Clamp(screenBounds.height * 0.10f, 112f, 240f);
            float bottomMargin = Mathf.Max(72f, screenBounds.height * 0.08f);

            return new Rect(
                screenBounds.x + horizontalMargin,
                screenBounds.yMax - bottomMargin - height,
                screenBounds.width - (horizontalMargin * 2f),
                height);
        }

        public static Rect CalculateGuiBounds(Rect safeArea, float screenHeight)
        {
            return new Rect(
                safeArea.x,
                screenHeight - safeArea.yMax,
                safeArea.width,
                safeArea.height);
        }

        public static Vector2 CalculateGuiPoint(Vector2 screenPoint, float screenHeight)
        {
            return new Vector2(screenPoint.x, screenHeight - screenPoint.y);
        }

        public static Rect CalculateSurfaceBounds(float width, float height)
        {
            return new Rect(0f, 0f, Mathf.Max(1f, width), Mathf.Max(1f, height));
        }

        public static Rect CalculateInsetBounds(
            float screenWidth,
            float screenHeight,
            float leftInset,
            float topInset,
            float rightInset,
            float bottomInset)
        {
            return new Rect(
                leftInset,
                topInset,
                Mathf.Max(1f, screenWidth - leftInset - rightInset),
                Mathf.Max(1f, screenHeight - topInset - bottomInset));
        }

        public static bool IsUsableTechnicalShader(Shader shader)
        {
            return shader != null &&
                   shader.isSupported &&
                   shader.name == "Universal Render Pipeline/Lit";
        }

        public static string BuildLabelFor(string applicationVersion)
        {
            return "Build: " + applicationVersion;
        }

        public void ConfigureTechnicalMaterial(Material material)
        {
            _technicalMaterial = material;
        }

        public void SimulateCheck()
        {
            _counter++;
            _colorIndex = _counter % Palette.Length;

            if (_visualRenderer != null)
            {
                _visualRenderer.material.color = Palette[_colorIndex];
            }

            Debug.Log($"DV_SMOKE counter={_counter} color={_colorIndex}");
        }

        private void Awake()
        {
            Screen.orientation = ScreenOrientation.Portrait;
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;
            _runtimeBounds = CalculateGuiBounds(Screen.safeArea, Screen.height);
            CreateVisualScene();
        }

        private void Start()
        {
            string boundsSource;
            Rect runtimeBounds = ResolveRuntimeBounds(out boundsSource);
            _runtimeBounds = runtimeBounds;
            Rect button = CalculateButtonRect(runtimeBounds);
            Vector2 center = button.center;
            Debug.Log(
                string.Format(
                    CultureInfo.InvariantCulture,
                    "DV_SMOKE ready build={0} counter=0 screen={1}x{2} bounds={3:0.##},{4:0.##},{5:0.##},{6:0.##} boundsSource={7} button={8:0.##},{9:0.##},{10:0.##},{11:0.##} center={12:0.##},{13:0.##} shader={14}",
                    Application.version,
                    Screen.width,
                    Screen.height,
                    runtimeBounds.x,
                    runtimeBounds.y,
                    runtimeBounds.width,
                    runtimeBounds.height,
                    boundsSource,
                    button.x,
                    button.y,
                    button.width,
                    button.height,
                    center.x,
                    center.y,
                    _visualMaterial != null ? _visualMaterial.shader.name : "invalid"));
        }

        private void Update()
        {
            if (_visualTransform != null)
            {
                _visualTransform.Rotate(24f * Time.deltaTime, 42f * Time.deltaTime, 12f * Time.deltaTime, Space.World);
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            if (Input.touchCount > 0)
            {
                Touch touch = Input.GetTouch(0);
                if (touch.phase == TouchPhase.Began || touch.phase == TouchPhase.Ended)
                {
                    Rect bounds = GetRuntimeBounds();
                    Rect button = CalculateButtonRect(bounds);
                    Vector2 guiPoint = CalculateGuiPoint(touch.position, Screen.height);
                    Vector2 mouse = Input.mousePosition;
                    Vector2 mouseGui = CalculateGuiPoint(mouse, Screen.height);
                    Debug.Log(
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "DV_INPUT source=touch phase={0} touch={1:0.##},{2:0.##} guiFromTouch={3:0.##},{4:0.##} mouse={5:0.##},{6:0.##} guiFromMouse={7:0.##},{8:0.##} bounds={9:0.##},{10:0.##},{11:0.##},{12:0.##} button={13:0.##},{14:0.##},{15:0.##},{16:0.##} touchHit={17} mouseHit={18}",
                            touch.phase,
                            touch.position.x,
                            touch.position.y,
                            guiPoint.x,
                            guiPoint.y,
                            mouse.x,
                            mouse.y,
                            mouseGui.x,
                            mouseGui.y,
                            bounds.x,
                            bounds.y,
                            bounds.width,
                            bounds.height,
                            button.x,
                            button.y,
                            button.width,
                            button.height,
                            button.Contains(guiPoint),
                            button.Contains(mouseGui)));
                }
            }
#endif
        }

        private void OnGUI()
        {
            EnsureStyles();

            Rect bounds = GetRuntimeBounds();
            Rect panel = new Rect(
                bounds.width * 0.06f,
                bounds.height * 0.055f,
                bounds.width * 0.88f,
                bounds.height * 0.31f);

            Color previousColor = GUI.color;
            GUI.color = new Color(0.025f, 0.055f, 0.11f, 0.88f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = previousColor;

            float inset = bounds.width * 0.045f;
            GUI.Label(
                new Rect(panel.x + inset, panel.y + bounds.height * 0.025f, panel.width - inset * 2f, bounds.height * 0.085f),
                "Дворовики — технический прототип",
                _titleStyle);
            GUI.Label(
                new Rect(panel.x + inset, panel.y + bounds.height * 0.115f, panel.width - inset * 2f, bounds.height * 0.060f),
                "INTERNAL",
                _internalStyle);
            GUI.Label(
                new Rect(panel.x + inset, panel.y + bounds.height * 0.185f, panel.width - inset * 2f, bounds.height * 0.050f),
                BuildLabelFor(Application.version),
                _bodyStyle);
            GUI.Label(
                new Rect(panel.x + inset, panel.y + bounds.height * 0.238f, panel.width - inset * 2f, bounds.height * 0.050f),
                "Счётчик: " + _counter,
                _bodyStyle);

            Rect buttonRect = CalculateButtonRect(bounds);
            Event guiEvent = Event.current;
            if (guiEvent != null &&
                (guiEvent.rawType == EventType.MouseDown || guiEvent.rawType == EventType.MouseUp))
            {
                Vector2 inputMouse = Input.mousePosition;
                Vector2 inputGui = CalculateGuiPoint(inputMouse, Screen.height);
                Debug.Log(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "DV_INPUT source=ongui type={0} raw={1} event={2:0.##},{3:0.##} mouse={4:0.##},{5:0.##} guiFromMouse={6:0.##},{7:0.##} bounds={8:0.##},{9:0.##},{10:0.##},{11:0.##} button={12:0.##},{13:0.##},{14:0.##},{15:0.##} eventHit={16} mouseHit={17}",
                        guiEvent.type,
                        guiEvent.rawType,
                        guiEvent.mousePosition.x,
                        guiEvent.mousePosition.y,
                        inputMouse.x,
                        inputMouse.y,
                        inputGui.x,
                        inputGui.y,
                        bounds.x,
                        bounds.y,
                        bounds.width,
                        bounds.height,
                        buttonRect.x,
                        buttonRect.y,
                        buttonRect.width,
                        buttonRect.height,
                        buttonRect.Contains(guiEvent.mousePosition),
                        buttonRect.Contains(inputGui)));
            }

            Color previousBackground = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.08f, 0.64f, 1.00f, 1f);
            if (GUI.Button(buttonRect, "Проверить", _buttonStyle))
            {
                SimulateCheck();
            }
            GUI.backgroundColor = previousBackground;
        }

        private void OnDestroy()
        {
            if (_visualMaterial != null)
            {
                Destroy(_visualMaterial);
            }
        }

        private void CreateVisualScene()
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                GameObject cameraObject = new GameObject("Main Camera");
                cameraObject.tag = "MainCamera";
                camera = cameraObject.AddComponent<Camera>();
            }

            camera.transform.position = new Vector3(0f, 0.15f, -6f);
            camera.transform.rotation = Quaternion.identity;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.015f, 0.035f, 0.075f, 1f);
            camera.fieldOfView = 48f;

            GameObject lightObject = new GameObject("Key Light");
            Light keyLight = lightObject.AddComponent<Light>();
            keyLight.type = LightType.Directional;
            keyLight.intensity = 1.35f;
            keyLight.color = new Color(1f, 0.93f, 0.80f);
            lightObject.transform.rotation = Quaternion.Euler(35f, -28f, 0f);

            GameObject fillObject = new GameObject("Fill Light");
            Light fillLight = fillObject.AddComponent<Light>();
            fillLight.type = LightType.Point;
            fillLight.intensity = 3.5f;
            fillLight.range = 8f;
            fillLight.color = new Color(0.18f, 0.52f, 1f);
            fillObject.transform.position = new Vector3(-2.2f, 1.8f, -2f);

            GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visual.name = "Technical Hero Placeholder";
            visual.transform.position = new Vector3(0f, -0.25f, 0f);
            visual.transform.localScale = new Vector3(1.75f, 1.75f, 1.75f);
            _visualTransform = visual.transform;
            _visualRenderer = visual.GetComponent<Renderer>();

            if (_technicalMaterial != null && IsUsableTechnicalShader(_technicalMaterial.shader))
            {
                _visualMaterial = new Material(_technicalMaterial)
                {
                    color = Palette[0]
                };
                _visualRenderer.material = _visualMaterial;
            }
            else
            {
                _visualRenderer.enabled = false;
                Debug.LogError("DV_SMOKE material=invalid renderer=disabled");
            }
        }

        private Rect GetRuntimeBounds()
        {
            if (!_runtimeBoundsResolved)
            {
                string ignored;
                _runtimeBounds = ResolveRuntimeBounds(out ignored);
            }

            return _runtimeBounds;
        }

        private Rect ResolveRuntimeBounds(out string source)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (AndroidJavaClass unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (AndroidJavaObject activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (AndroidJavaObject window = activity.Call<AndroidJavaObject>("getWindow"))
                using (AndroidJavaObject decorView = window.Call<AndroidJavaObject>("getDecorView"))
                {
                    int surfaceWidth = 0;
                    int surfaceHeight = 0;
                    using (AndroidJavaObject resources = activity.Call<AndroidJavaObject>("getResources"))
                    {
                        string packageName = activity.Call<string>("getPackageName");
                        int surfaceId = resources.Call<int>("getIdentifier", "unitySurfaceView", "id", packageName);
                        if (surfaceId > 0)
                        {
                            using (AndroidJavaObject surfaceView = activity.Call<AndroidJavaObject>("findViewById", surfaceId))
                            {
                                surfaceWidth = surfaceView != null ? surfaceView.Call<int>("getWidth") : 0;
                                surfaceHeight = surfaceView != null ? surfaceView.Call<int>("getHeight") : 0;
                            }
                        }

                        using (AndroidJavaObject insets = decorView.Call<AndroidJavaObject>("getRootWindowInsets"))
                        {
                            if (insets != null)
                            {
                                int left = insets.Call<int>("getSystemWindowInsetLeft");
                                int top = insets.Call<int>("getSystemWindowInsetTop");
                                int right = insets.Call<int>("getSystemWindowInsetRight");
                                int bottom = insets.Call<int>("getSystemWindowInsetBottom");
                                if (left > 0 || top > 0 || right > 0 || bottom > 0)
                                {
                                    _runtimeBoundsResolved = true;
                                    source = "android-window-insets";
                                    return CalculateInsetBounds(
                                        Screen.width,
                                        Screen.height,
                                        left,
                                        top,
                                        right,
                                        bottom);
                                }
                            }
                        }

                        int navigationBarId = resources.Call<int>(
                            "getIdentifier",
                            "navigation_bar_height",
                            "dimen",
                            "android");
                        int navigationBarHeight = navigationBarId > 0
                            ? resources.Call<int>("getDimensionPixelSize", navigationBarId)
                            : 0;
                        if (navigationBarHeight > 0 && navigationBarHeight < Screen.height)
                        {
                            _runtimeBoundsResolved = true;
                            source = "android-navigation-bar-resource";
                            return CalculateInsetBounds(
                                Screen.width,
                                Screen.height,
                                0f,
                                0f,
                                0f,
                                navigationBarHeight);
                        }
                    }

                    if (surfaceWidth > 0 && surfaceHeight > 0)
                    {
                        _runtimeBoundsResolved = true;
                        source = "android-unity-surface-view";
                        return CalculateSurfaceBounds(surfaceWidth, surfaceHeight);
                    }
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("DV_SMOKE bounds=native-unavailable reason=" + exception.GetType().Name);
            }
#endif
            source = "unity-safe-area";
            return CalculateGuiBounds(Screen.safeArea, Screen.height);
        }

        private void EnsureStyles()
        {
            if (_titleStyle != null)
            {
                return;
            }

            int titleSize = Mathf.Clamp(Mathf.RoundToInt(Screen.width * 0.050f), 32, 64);
            int internalSize = Mathf.Clamp(Mathf.RoundToInt(Screen.width * 0.045f), 28, 58);
            int bodySize = Mathf.Clamp(Mathf.RoundToInt(Screen.width * 0.034f), 22, 46);
            int buttonSize = Mathf.Clamp(Mathf.RoundToInt(Screen.width * 0.048f), 30, 60);

            _titleStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = titleSize,
                fontStyle = FontStyle.Bold,
                normal = { textColor = Color.white },
                wordWrap = true
            };
            _internalStyle = new GUIStyle(_titleStyle)
            {
                fontSize = internalSize,
                normal = { textColor = new Color(1f, 0.52f, 0.18f) }
            };
            _bodyStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = bodySize,
                normal = { textColor = new Color(0.78f, 0.88f, 1f) }
            };
            _buttonStyle = new GUIStyle(GUI.skin.button)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = buttonSize,
                fontStyle = FontStyle.Bold,
                normal = { textColor = Color.white },
                active = { textColor = Color.white },
                hover = { textColor = Color.white },
                focused = { textColor = Color.white }
            };
        }
    }
}
