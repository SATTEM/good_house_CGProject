using System;
using System.IO;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GoodHouse.UI
{
    [RequireComponent(typeof(HouseUIManager))]
    public sealed class HouseUIDemoBootstrap : MonoBehaviour, ISubSystem
    {
        [SerializeField] private string presentationScriptId = "";
        private static readonly Rect OverviewCameraRect = new Rect(.28f, .31f, .44f, .355f);
        private static readonly Color Bg = Hex("#07121D");
        private static readonly Color Surface = Hex("#102333");
        private static readonly Color Raised = Hex("#173044");
        private static readonly Color Accent = Hex("#5FE0B1");
        private static readonly Color Muted = Hex("#9AB3C1");
        private static readonly Color White = Hex("#F5FAFC");
        private HouseUIManager manager;
        private Text modeLabel, statusLabel, solarValue, rainValue, detailTitle, detailSubtitle, timeLabel;
        private Text[] tableValues;
        private string activeTopic = "solar";
        private Font font;
        private Camera previewCamera;
        private Rect originalCameraRect;
        private int presentationStep = -1;

        private void Awake()
        {
            manager = GetComponent<HouseUIManager>();
            font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "Arial" }, 18);
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            BuildCanvas();
            InitializeCameraViewport();
            manager.DefinePresetIfMissing("overview", "overviewBackground", "header", "mode", "demo", "topics", "metrics", "cameraView", "detail", "footer");
            manager.DefinePresetIfMissing("roam", "background", "header", "mode", "topics", "metrics", "footer");
            manager.DefinePresetIfMissing("presentation", "background", "header", "mode", "demo", "detail", "footer");
            manager.PresetChanged += OnPresetChanged;
            manager.MetricsUpdated += OnMetricsUpdated;
            manager.CommandRequested += OnCommandRequested;
            if (MainSystem.Instance != null)
                MainSystem.Instance.RegisterSubSystem(this);
            else
                manager.ApplyPreset("overview");
            SelectTopic("solar");
            manager.RefreshMetrics();
        }

        private void OnDestroy()
        {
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

        private void Start()
        {
            if (EnvironmentSystem.Instance != null && FindObjectOfType<EnvironmentUIBridge>() == null)
                gameObject.AddComponent<EnvironmentUIBridge>();
        }

        public SubSystemType SystemType { get { return SubSystemType.UI; } }

        public void ResetToDefault(SystemState newState)
        {
            OnSystemStateChange(newState);
        }

        public void OnSystemStateChange(SystemState newState)
        {
            if (newState != SystemState.Demostrate) presentationStep = -1;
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
                case "solar_demo":
                case "rain_demo":
                case "energy_demo":
                    MainSystem.Instance?.SwitchTo(SystemState.Demostrate);
                    break;
                case "auto_presentation":
                    MainSystem.Instance?.SwitchTo(SystemState.Demostrate);
                    StartPresentation();
                    break;
                case "presentation_next":
                    NextPresentation();
                    break;
                case "presentation_restart":
                    StartPresentation();
                    break;
            }
        }

        private void StartPresentation()
        {
            presentationStep = -1;
            if (string.IsNullOrEmpty(presentationScriptId))
            {
                statusLabel.text = "未配置讲解脚本 ID";
                return;
            }
            var demo = DemostrationSystem.Instance;
            if (demo == null) demo = gameObject.AddComponent<DemostrationSystem>();
            demo.FetchScriptInfos();
            if (VFXSystem.Instance == null)
            {
                statusLabel.text = "演示系统尚未就绪";
                return;
            }
            if (!demo.GetScriptInfos().ContainsKey(presentationScriptId))
            {
                statusLabel.text = "未配置可用的讲解脚本";
                return;
            }
            if (!File.Exists(Path.Combine(Application.streamingAssetsPath, "Demostrations", presentationScriptId, "VFXScript.json")))
            {
                statusLabel.text = "讲解脚本缺少 VFXScript.json";
                return;
            }
            demo.Terminate();
            demo.LoadScript(presentationScriptId);
            presentationStep = 0;
            statusLabel.text = "讲解已加载 · 点击下一步";
        }

        private void NextPresentation()
        {
            var demo = DemostrationSystem.Instance;
            if (demo == null || presentationStep < 0 ||
                !demo.GetScriptInfos().TryGetValue(presentationScriptId, out var info))
            {
                statusLabel.text = "请先加载讲解脚本";
                return;
            }
            if (presentationStep >= info.length)
            {
                statusLabel.text = "讲解已结束";
                return;
            }
            demo.Next();
            presentationStep++;
            statusLabel.text = $"讲解进度 {presentationStep}/{info.length}";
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
            var background = Panel("Background", root, 0, 0, 1, 1, Bg);
            manager.Register("background", background.gameObject);

            var overviewBackgroundObject = new GameObject("Overview Background", typeof(RectTransform));
            var overviewBackground = overviewBackgroundObject.GetComponent<RectTransform>();
            overviewBackground.SetParent(root, false);
            Stretch(overviewBackground);
            manager.Register("overviewBackground", overviewBackground.gameObject);
            Panel("Overview Background Top", overviewBackground, 0, OverviewCameraRect.yMax, 1, 1, Bg);
            Panel("Overview Background Bottom", overviewBackground, 0, 0, 1, OverviewCameraRect.yMin, Bg);
            Panel("Overview Background Left", overviewBackground, 0, OverviewCameraRect.yMin, OverviewCameraRect.xMin, OverviewCameraRect.yMax, Bg);
            Panel("Overview Background Right", overviewBackground, OverviewCameraRect.xMax, OverviewCameraRect.yMin, 1, OverviewCameraRect.yMax, Bg);

            var header = Panel("Header", root, 0, .89f, 1, 1, Surface);
            manager.Register("header", header.gameObject);
            TextAt("GOOD HOUSE  /  智慧住宅", header, .035f, .22f, .44f, .79f, 30, White, FontStyle.Bold);
            TextAt("可持续建筑 · 交互展示系统", header, .035f, .02f, .44f, .31f, 15, Muted);
            timeLabel = TextAt("14:32", header, .66f, .30f, .77f, .74f, 19, White, FontStyle.Bold, TextAnchor.MiddleRight);
            TextAt("●  系统运行中", header, .78f, .30f, .97f, .74f, 19, Accent, FontStyle.Bold, TextAnchor.MiddleRight);

            var mode = Panel("Mode switch", root, .035f, .795f, .49f, .865f, Surface);
            manager.Register("mode", mode.gameObject);
            TextAt("视角模式", mode, .03f, .15f, .21f, .85f, 20, Muted);
            ButtonAt("总览模式", mode, .22f, .17f, .48f, .83f, () => SwitchMode("overview"));
            ButtonAt("漫游模式", mode, .50f, .17f, .75f, .83f, () => SwitchMode("roam"));
            modeLabel = TextAt("当前：总览", mode, .77f, .15f, .98f, .85f, 17, Accent);

            var demo = Panel("Demonstrations", root, .035f, .31f, .26f, .765f, Surface);
            manager.Register("demo", demo.gameObject);
            TextAt("交互演示", demo, .07f, .88f, .92f, .98f, 25, White, FontStyle.Bold);
            TextAt("选择场景，观察住宅系统响应", demo, .07f, .79f, .93f, .88f, 15, Muted);
            ButtonAt("01   日照与光伏发电", demo, .07f, .63f, .93f, .75f, () => TriggerDemo("solar_demo", "正在演示：日照与光伏发电"));
            ButtonAt("02   降雨与雨水回收", demo, .07f, .47f, .93f, .59f, () => TriggerDemo("rain_demo", "正在演示：降雨与雨水回收"));
            ButtonAt("03   室内节能策略", demo, .07f, .31f, .93f, .43f, () => TriggerDemo("energy_demo", "室内节能演示尚未接入"));
            ButtonAt("04   自动讲解流程", demo, .07f, .15f, .93f, .27f, () => { manager.ApplyPreset("presentation"); manager.Trigger("auto_presentation"); });

            ButtonAt("下一步", demo, .07f, .02f, .48f, .13f, () => manager.Trigger("presentation_next"));
            ButtonAt("重新播放", demo, .52f, .02f, .93f, .13f, () => manager.Trigger("presentation_restart"));

            var topics = Panel("Topics", root, .28f, .69f, .72f, .765f, Surface);
            manager.Register("topics", topics.gameObject);
            ButtonAt("光伏发电", topics, .02f, .15f, .31f, .85f, () => SelectTopic("solar"));
            ButtonAt("雨水利用", topics, .35f, .15f, .64f, .85f, () => SelectTopic("rain"));
            ButtonAt("数据总览", topics, .68f, .15f, .98f, .85f, () => SelectTopic("all"));

            var metrics = Panel("Metrics", root, .74f, .31f, .965f, .765f, Surface);
            manager.Register("metrics", metrics.gameObject);
            TextAt("实时数据", metrics, .07f, .88f, .92f, .98f, 25, White, FontStyle.Bold);
            TextAt("光伏实时功率", metrics, .07f, .71f, .92f, .81f, 17, Muted);
            solarValue = TextAt("5.28 kW", metrics, .07f, .57f, .92f, .73f, 35, Accent, FontStyle.Bold);
            TextAt("雨水储量", metrics, .07f, .43f, .92f, .53f, 17, Muted);
            rainValue = TextAt("8.4 t", metrics, .07f, .29f, .92f, .45f, 35, Accent, FontStyle.Bold);
            ButtonAt("刷新数据  ↻", metrics, .07f, .08f, .93f, .21f, () => { manager.RefreshMetrics(); manager.Trigger("refresh_metrics"); statusLabel.text = "数据已刷新"; });

            var cameraViewObject = new GameObject("Main Camera View", typeof(RectTransform));
            var cameraView = cameraViewObject.GetComponent<RectTransform>();
            cameraView.SetParent(root, false);
            Place(cameraView, OverviewCameraRect.xMin, OverviewCameraRect.yMin, OverviewCameraRect.xMax, OverviewCameraRect.yMax);
            manager.Register("cameraView", cameraView.gameObject);
            TextAt("主摄像机画面", cameraView, .025f, .91f, .55f, .99f, 15, Accent, FontStyle.Bold);

            var detail = Panel("Data detail", root, .28f, .085f, .72f, .30f, Surface);
            manager.Register("detail", detail.gameObject);
            detailTitle = TextAt("光伏发电", detail, .045f, .80f, .94f, .94f, 27, White, FontStyle.Bold);
            detailSubtitle = TextAt("屋顶光伏阵列运行数据", detail, .045f, .68f, .94f, .79f, 16, Muted);
            string[] rows = { "指标", "实时 / 今日", "累计 / 效率" };
            for (int i = 0; i < rows.Length; i++) TextAt(rows[i], detail, .045f + i * .30f, .53f, .33f + i * .30f, .65f, 16, Accent, FontStyle.Bold);
            tableValues = new Text[6];
            for (int row = 0; row < 2; row++)
            {
                var y = row == 0 ? .35f : .17f;
                Panel("Table row", detail, .04f, y - .015f, .96f, y + .13f, row == 0 ? Raised : Hex("#132A3A"));
                for (int col = 0; col < 3; col++)
                    tableValues[row * 3 + col] = TextAt("—", detail, .06f + col * .30f, y, .34f + col * .30f, y + .11f, 18, White);
            }

            var footer = Panel("Footer", root, 0, 0, 1, .075f, Surface);
            manager.Register("footer", footer.gameObject);
            statusLabel = TextAt("就绪 · 请选择演示项目", footer, .035f, .15f, .70f, .85f, 17, Muted);
            ButtonAt("返回总览", footer, .82f, .16f, .97f, .84f, () => SwitchMode("overview"));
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
            manager.ApplyPreset(preset);
            manager.Trigger(preset == "roam" ? "enter_roam" : "enter_overview");
            statusLabel.text = preset == "roam" ? "已切换至漫游模式" : "已切换至总览模式";
        }

        private void TriggerDemo(string command, string message)
        {
            manager.Trigger(command);
            statusLabel.text = message;
        }

        private void SelectTopic(string topic)
        {
            activeTopic = topic;
            detailTitle.text = topic == "rain" ? "雨水利用" : topic == "all" ? "系统数据总览" : "光伏发电";
            detailSubtitle.text = topic == "rain" ? "收集、净化与再利用" : topic == "all" ? "能源与水资源关键指标" : "屋顶光伏阵列运行数据";
            UpdateTable(manager.CurrentMetrics ?? new HouseMetrics());
            manager.Trigger("show_" + topic);
        }

        private void OnPresetChanged(string preset)
        {
            if (previewCamera != null)
                previewCamera.rect = preset == "overview" ? OverviewCameraRect : originalCameraRect;
            modeLabel.text = preset == "roam" ? "当前：漫游" : preset == "presentation" ? "当前：演示" : "当前：总览";
            if (timeLabel != null && preset == "roam") timeLabel.text = "12:00";
        }

        private void OnMetricsUpdated(HouseMetrics data)
        {
            if (timeLabel != null) timeLabel.text = data.time;
            solarValue.text = data.solarPowerKw.ToString("0.00") + " kW";
            rainValue.text = data.rainStoredTons.ToString("0.0") + " t";
            UpdateTable(data);
        }

        private void UpdateTable(HouseMetrics d)
        {
            string[] values = activeTopic == "rain"
                ? new[] { "当前储量", d.rainStoredTons.ToString("0.0") + " t", "回用率 " + d.rainReusePercent.ToString("0") + "%", "今日收集", d.rainTodayLiters.ToString("0") + " L", "系统正常" }
                : activeTopic == "all"
                ? new[] { "光伏功率", d.solarPowerKw.ToString("0.00") + " kW", "今日 " + d.solarTodayKwh.ToString("0.0") + " kWh", "雨水储量", d.rainStoredTons.ToString("0.0") + " t", "回用率 " + d.rainReusePercent.ToString("0") + "%" }
                : new[] { "实时功率", d.solarPowerKw.ToString("0.00") + " kW", "今日 " + d.solarTodayKwh.ToString("0.0") + " kWh", "本月发电", d.solarMonthKwh.ToString("0.0") + " kWh", "系统正常" };
            for (int i = 0; i < tableValues.Length; i++) tableValues[i].text = values[i];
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
}
