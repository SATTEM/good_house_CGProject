using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GoodHouse.UI
{
    [RequireComponent(typeof(HouseUIManager))]
    public sealed partial class HouseUIDemoBootstrap : MonoBehaviour, ISubSystem
    {
        [SerializeField] private string presentationScriptId = "";
        [SerializeField] private string ventilationScriptId = "Ventilation";
        [SerializeField] private string solarScriptId = "Solar";
        [SerializeField] private string fireScriptId = "Demo01";
        private static readonly Color Bg = Hex("#07121D");
        private static readonly Color Surface = Hex("#102333");
        private static readonly Color Raised = Hex("#173044");
        private static readonly Color Accent = Hex("#5FE0B1");
        private static readonly Color Muted = Hex("#9AB3C1");
        private static readonly Color White = Hex("#F5FAFC");
        private HouseUIManager manager;
        private Text modeLabel, statusLabel, timeLabel, progressLabel;
        private float hideTipAt;
        private string activeTopic = "solar";
        private Font font;
        private Camera previewCamera;
        private Rect originalCameraRect;
        private RectTransform demoContent;
        private ScrollRect demoScroll;
        private Text demoSummary;
        private int presentationStep = -1;

        private void Awake()
        {
            manager = GetComponent<HouseUIManager>();
            font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "Arial" }, 18);
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            BuildCanvas();
            InitializeCameraViewport();
            manager.DefinePresetIfMissing("overview", "StatePanel", "MainScreen", "OverviewPanel", "OverviewToggle");
            manager.DefinePreset("roam", "WanderExitButton");
            manager.DefinePresetIfMissing("presentation", "StatePanel", "MainScreen", "DemostratePanel");
            manager.PresetChanged += OnPresetChanged;
            manager.MetricsUpdated += OnMetricsUpdated;
            manager.CommandRequested += OnCommandRequested;
            if (MainSystem.Instance != null)
                MainSystem.Instance.RegisterSubSystem(this);
            else
                manager.ApplyPreset("overview");

            manager.RefreshMetrics();
        }

        private void OnDestroy()
        {
            ReleaseOverview();
            if (heat != null) Destroy(heat);
            if (manager != null)
            {
                manager.PresetChanged -= OnPresetChanged;
                manager.MetricsUpdated -= OnMetricsUpdated;
                manager.CommandRequested -= OnCommandRequested;
            }
            if (previewCamera != null)
                previewCamera.rect = originalCameraRect;
            if (MainSystem.Instance != null)
                MainSystem.Instance.UnregisterSubSystem(this);
        }

        private System.Collections.IEnumerator Start()
        {
            if (EnvironmentSystem.Instance != null && FindObjectOfType<EnvironmentUIBridge>() == null)
                gameObject.AddComponent<EnvironmentUIBridge>();
            yield return null;
            ready = true;
            if (manager.CurrentPreset == "overview" && manager.IsVisible("OverviewPanel")) EnterOverview();
        }

        public SubSystemType SystemType { get { return SubSystemType.UI; } }

        public void ResetToDefault(SystemState newState)
        {
            OnSystemStateChange(newState);
        }

        public void OnSystemStateChange(SystemState newState)
        {
            if (newState != SystemState.Demostrate)
            {
                if (presentationStep >= 0 && DemostrationSystem.Instance != null)
                    DemostrationSystem.Instance.Terminate();
                presentationStep = -1;
            }
            string preset;
            switch (newState)
            {
                case SystemState.Overview: preset = "overview"; break;
                case SystemState.Wander: preset = "roam"; break;
                case SystemState.Demostrate: preset = "presentation"; break;
                default: throw new ArgumentOutOfRangeException(nameof(newState), newState, null);
            }

            if (!manager.ApplyPreset(preset))
                Debug.LogError("UI preset is not configured: " + preset, this);

        }

        private void OnCommandRequested(string command)
        {
            switch (command)
            {
                case "enter_overview":
                    MainSystem.Instance?.SwitchTo(SystemState.Overview);
                    break;
                case "enter_roam":
                    MainSystem.Instance?.SwitchTo(SystemState.Wander);
                    break;
                case "auto_presentation":
                    StartPresentation(presentationScriptId);
                    break;
                case "presentation_next":
                    NextPresentation();
                    break;
                case "presentation_restart":
                    StartPresentation(presentationScriptId);
                    break;
            }
        }

        private DemostrationSystem EnsureDemoSystem()
        {
            var demo = DemostrationSystem.Instance;
            if (demo == null) demo = FindObjectOfType<DemostrationSystem>();
            if (demo == null) demo = gameObject.AddComponent<DemostrationSystem>();
            return demo;
        }

        [Serializable]
        private sealed class DemoEntry
        {
            public string id;
            public ScriptMetaInfo info;
        }

        [SerializeField, HideInInspector] private DemoEntry[] catalog = Array.Empty<DemoEntry>();

#if UNITY_EDITOR
        // Capture plain metadata in the build scene so players need no AssetDatabase.
        internal void CollectDemoAssets()
        {
            const string root = "Assets/Demostrations";
            var entries = new List<DemoEntry>();
            if (UnityEditor.AssetDatabase.IsValidFolder(root))
                foreach (string folder in UnityEditor.AssetDatabase.GetSubFolders(root))
                {
                    var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<ScriptableObject>(folder + "/Demostrate.asset");
                    if (asset == null) continue;
                    var info = JsonUtility.FromJson<ScriptMetaInfo>(JsonUtility.ToJson(asset));
                    if (info == null) continue;
                    entries.Add(new DemoEntry { id = Path.GetFileName(folder), info = info });
                }
            catalog = entries.ToArray();
        }
#endif

        private Dictionary<string, ScriptMetaInfo> ReadDemoCatalog(DemostrationSystem demo)
        {
#if UNITY_EDITOR
            CollectDemoAssets();
#endif
            demo.FetchScriptInfos();
            var infos = demo.GetScriptInfos();
            foreach (var entry in catalog)
                if (entry.info != null && (entry.info.length > 0 || !infos.ContainsKey(entry.id)))
                    infos[entry.id] = entry.info;
            return infos;
        }

        private int RefreshDemoList()
        {
            if (demoContent == null) return 0;
            foreach (Transform child in demoContent)
            {
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }

            var infos = ReadDemoCatalog(EnsureDemoSystem());
            var ids = new List<string>(infos.Keys);
            ids.Sort(StringComparer.Ordinal);
            var displayed = new HashSet<string>(StringComparer.Ordinal);
            int count = 0;
            if (catalog.Length == 0)
            {
                count += AddPlannedEntry("通风流程", ventilationScriptId, infos, displayed);
                count += AddPlannedEntry("光伏发电流程", solarScriptId, infos, displayed);
                count += AddPlannedEntry("火灾流程", fireScriptId, infos, displayed);
            }
            foreach (var id in ids)
            {
                if (displayed.Contains(id)) continue;
                var info = infos[id];
                if (info == null) continue;
                AddDemoEntry(string.IsNullOrWhiteSpace(info.scriptName) ? id : info.scriptName,
                    string.IsNullOrWhiteSpace(info.description) ? "脚本 ID：" + id : info.description, id);
                count++;
            }
            demoSummary.text = "选择流程 · 共 " + count + " 个演示场景";
            demoScroll.verticalNormalizedPosition = 1f;
            return count;
        }

        private int AddPlannedEntry(string title, string id,
            Dictionary<string, ScriptMetaInfo> infos, HashSet<string> displayed)
        {
            if (!string.IsNullOrWhiteSpace(id) && infos.TryGetValue(id, out var info) &&
                info != null && displayed.Add(id))
            {
                AddDemoEntry(title, info.description ?? "", id);
                return 1;
            }
            AddDemoEntry(title, "待接入", null);
            return 0;
        }

        private void ShowDemoSelection()
        {
            bool show = !manager.IsVisible("demo");
            manager.SetVisible("demo", show);
            if (!show) return;
            int count = RefreshDemoList();
            Tip(count == 0 ? "暂无可用演示场景" : "请选择演示场景");
        }

        private void AddDemoEntry(string title, string description, string scriptId)
        {
            var item = new GameObject("Demonstration " + title, typeof(RectTransform), typeof(Image),
                typeof(Button), typeof(LayoutElement));
            var rect = item.GetComponent<RectTransform>();
            rect.SetParent(demoContent, false);
            item.GetComponent<LayoutElement>().preferredHeight = 78f;
            item.GetComponent<Image>().color = scriptId == null ? Surface : Raised;
            var button = item.GetComponent<Button>();
            button.interactable = scriptId != null;
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = Accent;
            colors.pressedColor = Hex("#3BAE88");
            colors.selectedColor = Accent;
            button.colors = colors;
            if (scriptId != null) button.onClick.AddListener(() => StartPresentation(scriptId));
            TextAt(title, rect, .04f, .48f, .96f, .94f, 18,
                scriptId == null ? Muted : White, FontStyle.Bold);
            TextAt(description, rect, .04f, .08f, .96f, .48f, 13, Muted);
        }

        private void StartPresentation(string scriptId)
        {
            if (string.IsNullOrEmpty(scriptId))
            {
                Tip("请先选择演示场景或配置讲解脚本 ID");
                return;
            }
            var demo = EnsureDemoSystem();
            if (!ReadDemoCatalog(demo).TryGetValue(scriptId, out var info) || info == null)
            {
                Tip("演示场景未找到：" + scriptId);
                return;
            }
            if (MainSystem.Instance == null || VFXSystem.Instance == null)
            {
                Tip("主系统或特效系统尚未就绪");
                return;
            }
            if (!File.Exists(Path.Combine(Application.streamingAssetsPath, "Demostrations", scriptId, "VFXScript.json")))
            {
                Tip("演示场景缺少 VFXScript.json");
                return;
            }
            manager.SetVisible("demo", false);
            demo.Terminate();
            presentationStep = -1;
            MainSystem.Instance.SwitchTo(SystemState.Demostrate);
            demo.LoadScript(scriptId);
            presentationScriptId = scriptId;
            presentationStep = 0;
            progressLabel.text = $"{info.scriptName}  0/{info.length}";
            Tip((string.IsNullOrWhiteSpace(info.scriptName) ? scriptId : info.scriptName) +
                "已加载 · 点击下一步");
        }

        private void NextPresentation()
        {
            var demo = DemostrationSystem.Instance;
            if (demo == null || presentationStep < 0 ||
                !demo.GetScriptInfos().TryGetValue(presentationScriptId, out var info))
            {
                Tip("请先加载讲解脚本");
                return;
            }
            if (presentationStep >= info.length)
            {
                Tip("讲解已结束");
                return;
            }
            if (!demo.TryNext(out int completedStep))
            {
                Tip("演示未能推进，请检查脚本或重新播放");
                return;
            }
            presentationStep = completedStep;
            progressLabel.text = $"{info.scriptName}  {presentationStep}/{info.length}";
            if (presentationStep == info.length) Tip("演示已完成");
        }

        private void BuildCanvas()
        {
            if (Camera.main == null)
            {
                var cameraObject = new GameObject("UI Demo Camera", typeof(Camera));
                cameraObject.tag = "MainCamera";
                cameraObject.transform.SetParent(transform, false);
                var camera = cameraObject.GetComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Bg;
            }
            if (FindObjectOfType<EventSystem>() == null)
            {
                var eventObject = new GameObject("UI Event System", typeof(EventSystem), typeof(StandaloneInputModule));
                eventObject.transform.SetParent(transform, false);
            }
            var canvasObject = new GameObject("Good House UI Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = .5f;
            var root = canvasObject.GetComponent<RectTransform>();
            Stretch(root);
            BuildOverview(root);
            var mode = Panel("StatePanel", root, .012f, .924f, .53f, .986f, Surface);
            manager.Register("StatePanel", mode.gameObject);
            TextAt("智慧住宅", mode, .018f, .1f, .145f, .9f, 21, White, FontStyle.Bold);
            ButtonAt("总览", mode, .16f, .12f, .31f, .88f, () => SwitchMode("overview"));
            ButtonAt("漫游", mode, .32f, .12f, .47f, .88f, () => SwitchMode("roam"));
            ButtonAt("演示模式", mode, .48f, .12f, .68f, .88f, ShowDemoSelection);
            modeLabel = TextAt("当前：总览", mode, .7f, .1f, .88f, .9f, 17, Accent);
            timeLabel = TextAt("", mode, .88f, .1f, .99f, .9f, 16, White);
            var collapse = Panel("OverviewToggle", root, .012f, .016f, .115f, .075f, Surface);
            manager.Register("OverviewToggle", collapse.gameObject);
            ButtonAt("收起 / 展开", collapse, 0, 0, 1, 1, () =>
            {
                bool show = !manager.IsVisible("OverviewPanel");
                manager.SetVisible("OverviewPanel", show);
                // Collapsing controls must not change the camera, roof or simulation.
                if (show && !overviewActive) EnterOverview();
            });
            var tips = Panel("TipPanel", root, .54f, .924f, .986f, .986f, Surface);
            manager.Register("TipPanel", tips.gameObject);
            statusLabel = TextAt("", tips, .04f, .1f, .96f, .9f, 18, White);
            var demo = Panel("Demonstrations", root, .25f, .37f, .52f, .915f, Surface);
            manager.Register("demo", demo.gameObject);
            TextAt("交互演示", demo, .07f, .88f, .92f, .98f, 25, White, FontStyle.Bold);
            demoSummary = TextAt("读取演示场景中…", demo, .07f, .79f, .93f, .88f, 15, Muted);
            var scrollObject = new GameObject("Demonstration Scroll View", typeof(RectTransform), typeof(ScrollRect));
            var scrollRect = scrollObject.GetComponent<RectTransform>();
            scrollRect.SetParent(demo, false);
            Place(scrollRect, .07f, .05f, .93f, .77f);
            var viewportObject = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            var viewport = viewportObject.GetComponent<RectTransform>();
            viewport.SetParent(scrollRect, false);
            Stretch(viewport);
            viewportObject.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f);
            var contentObject = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            demoContent = contentObject.GetComponent<RectTransform>();
            demoContent.SetParent(viewport, false);
            demoContent.anchorMin = new Vector2(0f, 1f);
            demoContent.anchorMax = Vector2.one;
            demoContent.pivot = new Vector2(.5f, 1f);
            demoContent.anchoredPosition = Vector2.zero;
            demoContent.sizeDelta = Vector2.zero;
            var layout = contentObject.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 12f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var fitter = contentObject.GetComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            demoScroll = scrollObject.GetComponent<ScrollRect>();
            demoScroll.viewport = viewport;
            demoScroll.content = demoContent;
            demoScroll.horizontal = false;
            demoScroll.vertical = true;
            demoScroll.movementType = ScrollRect.MovementType.Clamped;
            demoScroll.scrollSensitivity = 40f;

            ButtonAt("关闭", demo, .76f, .895f, .94f, .97f, () => manager.SetVisible("demo", false));
            var controls = Panel("DemostratePanel", root, .10f, .015f, .90f, .095f, Surface);
            manager.Register("DemostratePanel", controls.gameObject);
            progressLabel = TextAt("", controls, .015f, .1f, .255f, .9f, 19, Accent);
            ButtonAt("选择场景", controls, .26f, .15f, .42f, .85f, ShowDemoSelection);
            ButtonAt("下一步", controls, .43f, .15f, .59f, .85f, () => manager.Trigger("presentation_next"));
            ButtonAt("重新播放", controls, .60f, .15f, .78f, .85f, () => manager.Trigger("presentation_restart"));
            ButtonAt("返回总览", controls, .79f, .15f, .985f, .85f, () => SwitchMode("overview"));
            var exit = Panel("WanderExitButton", root, .84f, .02f, .985f, .085f, Surface);
            manager.Register("WanderExitButton", exit.gameObject);
            ButtonAt("返回总览", exit, .04f, .1f, .96f, .9f, () => SwitchMode("overview"));
        }

        private void InitializeCameraViewport()
        {
            previewCamera = Camera.main;
            if (previewCamera == null)
            {
                Debug.LogError("MainCamera is required to show the camera viewport.", this);
                return;
            }

            originalCameraRect = previewCamera.rect;
        }

        private void SwitchMode(string preset)
        {
            if (MainSystem.Instance == null || manager.CurrentPreset == preset)
                manager.ApplyPreset(preset);
            manager.Trigger(preset == "roam" ? "enter_roam" : "enter_overview");
        }

        private void Tip(string message)
        {
            statusLabel.text = message;
            hideTipAt = Time.unscaledTime + 3f;
            manager.SetVisible("TipPanel", true);
        }

        private void OnPresetChanged(string preset)
        {
            manager.SetVisible("demo", false);
            if (previewCamera != null) previewCamera.rect = new Rect(0, 0, 1, 1);
            modeLabel.text = preset == "roam" ? "当前：漫游" : preset == "presentation" ? "当前：演示" : "当前：总览";
            if (preset == "roam")
            {
                manager.SetVisible("StatePanel", false);
                manager.SetVisible("WanderExitButton", true);
                timeLabel.text = "12:00";
            }
            if (preset != "presentation") progressLabel.text = "";
            if (!ready) return;
            ReleaseOverview();
            if (preset == "overview" && manager.IsVisible("OverviewPanel"))
            {
                if (activeTopic == "lighting") activeTopic = "solar";
                EnterOverview();
            }
        }

        private void OnMetricsUpdated(HouseMetrics data)
        {
            timeLabel.text = data.time;
            if (ready && manager.CurrentPreset == "overview") RefreshTopic();
        }

        private static Color Hex(string value) { Color c; ColorUtility.TryParseHtmlString(value, out c); return c; }
        private static void Stretch(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = Vector2.zero; r.offsetMax = Vector2.zero; }
        private static void Place(RectTransform r, float x0, float y0, float x1, float y1)
        { r.anchorMin = new Vector2(x0, y0); r.anchorMax = new Vector2(x1, y1); r.offsetMin = Vector2.zero; r.offsetMax = Vector2.zero; }

        private RectTransform Panel(string name, RectTransform parent, float x0, float y0, float x1, float y1, Color color)
        {
            var o = new GameObject(name, typeof(RectTransform), typeof(Image));
            var r = o.GetComponent<RectTransform>(); r.SetParent(parent, false); Place(r, x0, y0, x1, y1);
            o.GetComponent<Image>().color = color;
            return r;
        }

        private Text TextAt(string value, RectTransform parent, float x0, float y0, float x1, float y1, int size, Color color, FontStyle style = FontStyle.Normal, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var o = new GameObject(value, typeof(RectTransform), typeof(Text));
            var r = o.GetComponent<RectTransform>(); r.SetParent(parent, false); Place(r, x0, y0, x1, y1);
            var t = o.GetComponent<Text>(); t.font = font; t.text = value; t.fontSize = size; t.fontStyle = style;
            t.color = color; t.alignment = align; t.resizeTextForBestFit = true; t.resizeTextMinSize = 11; t.resizeTextMaxSize = size;
            t.raycastTarget = false;
            return t;
        }

        private void ButtonAt(string label, RectTransform parent, float x0, float y0, float x1, float y1, Action action)
        {
            var o = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
            var r = o.GetComponent<RectTransform>(); r.SetParent(parent, false); Place(r, x0, y0, x1, y1);
            o.GetComponent<Image>().color = Raised;
            var b = o.GetComponent<Button>();
            var colors = b.colors; colors.normalColor = Color.white; colors.highlightedColor = Accent;
            colors.pressedColor = Hex("#3BAE88"); colors.selectedColor = Accent; b.colors = colors;
            b.onClick.AddListener(() => action());
            TextAt(label, r, .05f, .05f, .95f, .95f, 18, White, FontStyle.Bold, TextAnchor.MiddleCenter);
        }
    }

#if UNITY_EDITOR
    internal sealed class DemoCatalogBuildProcessor : UnityEditor.Build.IProcessSceneWithReport
    {
        public int callbackOrder => 0;
        public void OnProcessScene(UnityEngine.SceneManagement.Scene scene, UnityEditor.Build.Reporting.BuildReport report)
        {
            if (report == null) return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var ui in root.GetComponentsInChildren<HouseUIDemoBootstrap>(true))
                    ui.CollectDemoAssets();
        }
    }
#endif
}
