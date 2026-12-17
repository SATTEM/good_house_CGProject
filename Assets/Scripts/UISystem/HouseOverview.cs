using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace GoodHouse.UI
{
    public interface IHouseBuildingView : ISubSystem
    {
        void SetRoofVisible(bool visible);
        void CheckLighting();
    }

    public sealed partial class HouseUIDemoBootstrap
    {
        private bool ready, overviewActive;
        private bool isBirdEyeView = true;
        private string currentViewName = "鸟瞰";
        private RectTransform topicBody;
        private RectTransform cameraPanel;
        private Text cameraStatusLabel;
        private Text summary;
        private RawImage overlay;
        private Texture2D heat;
        private float nextRefresh;
        private float? savedHour, defaultTemperature;
        private readonly Dictionary<string, bool> savedLights = new Dictionary<string, bool>();
        private readonly List<string> ids = new List<string>();
        private readonly List<string> openedWindows = new List<string>();
        private readonly List<VFXObject> effects = new List<VFXObject>();
        private readonly Dictionary<Renderer, bool> roofRenderers = new Dictionary<Renderer, bool>();
        private readonly Dictionary<GameObject, bool> roofNodes = new Dictionary<GameObject, bool>();
        private readonly Dictionary<string, Text> rows = new Dictionary<string, Text>();
        private readonly Dictionary<string, float> initialAc = new Dictionary<string, float>();
        private readonly HashSet<string> initiallyOn = new HashSet<string>();
        private int page;
        private const int PageSize = 6;
        private IHouseBuildingView Building => MainSystem.Instance == null ? null :
            MainSystem.Instance.GetSubSystem<IHouseBuildingView>(SubSystemType.Building);

        private void BuildOverview(RectTransform root)
        {
            var screen = Panel("MainScreen", root, 0, 0, 1, 1, Color.clear);
            screen.GetComponent<Image>().raycastTarget = false;
            manager.Register("MainScreen", screen.gameObject);
            var map = new GameObject("Temperature", typeof(RectTransform), typeof(RawImage));
            overlay = map.GetComponent<RawImage>();
            overlay.rectTransform.SetParent(screen, false);
            Stretch(overlay.rectTransform);
            overlay.raycastTarget = false;
            overlay.enabled = false;
            var panel = Panel("OverviewPanel", root, .012f, .09f, .225f, .91f, Surface);
            manager.Register("OverviewPanel", panel.gameObject);
            string[] names = { "温度", "通风", "光照", "光伏发电", "物件" };
            string[] keys = { "temperature", "ventilation", "lighting", "solar", "items" };
            for (int i = 0; i < keys.Length; i++)
            {
                var key = keys[i];
                float x = .04f + (i % 3) * .31f, y = .915f - (i / 3) * .08f;
                ButtonAt(names[i], panel, x, y, x + .295f, y + .065f, () => SelectTopic(key));
            }
            summary = TextAt("", panel, .05f, .69f, .95f, .825f, 20, Accent, FontStyle.Bold);
            topicBody = Panel("Controls", panel, .04f, .03f, .96f, .685f, Color.clear);
            topicBody.GetComponent<Image>().raycastTarget = false;
            BuildCameraPanel(root);
        }

        private void Update()
        {
            if (Time.unscaledTime >= hideTipAt && manager.IsVisible("TipPanel"))
                manager.SetVisible("TipPanel", false);
            AnimatePhone();
            if (!overviewActive || Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + .5f;
            RefreshTopic();
            if (activeTopic == "temperature") DrawHeat();
        }

        private void EnterOverview()
        {
            overviewActive = true;
            ids.Clear();
            if (InteractSystem.Instance != null)
                ids.AddRange(InteractSystem.Instance.GetItemsInRange(Vector3.zero, float.MaxValue, float.MaxValue));
            ids.Sort(StringComparer.Ordinal);
            if (EnvironmentSystem.Instance != null && !defaultTemperature.HasValue)
                defaultTemperature = EnvironmentSystem.Instance.GetGlobalTemperature();
            foreach (var id in ids)
            {
                if (!IsType(id, "AirConditioner") || initialAc.ContainsKey(id)) continue;
                var state = State(id);
                if (state == null || !state.TryGetValue("value", out float value)) continue;
                initialAc.Add(id, value);
                if (state.TryGetValue("switch_state", out var on) && on > 0) initiallyOn.Add(id);
            }
            if (Cameras != null && manager.CurrentPreset == "overview" &&
                MainSystem.Instance != null && MainSystem.Instance.GetCurrentState() == SystemState.Overview)
                Cameras.Set("Overview");
            isBirdEyeView = true;
            currentViewName = "鸟瞰";
            UpdateCameraStatus();
            SelectTopic(activeTopic);
        }

        private void ReleaseOverview()
        {
            if (!overviewActive) return;
            overviewActive = false;
            ClearTopic();
        }

        private void SetRoof(bool visible)
        {
            if (Building != null) { Building.SetRoofVisible(visible); return; }
            // HouseMain can start with an inactive roof in its imported frame.
            if (roofNodes.Count == 0)
                foreach (var node in FindObjectsOfType<Transform>(true))
                {
                    if (node.name != "Roof" && node.name != "RoofTop" &&
                        node.name != "RoofBottom" && node.name != "RoofSide") continue;
                    roofNodes[node.gameObject] = node.gameObject.activeSelf;
                    foreach (var renderer in node.GetComponentsInChildren<Renderer>(true))
                        if (!roofRenderers.ContainsKey(renderer)) roofRenderers[renderer] = renderer.enabled;
                }
            foreach (var node in roofNodes)
                if (node.Key != null) node.Key.SetActive(visible);
            foreach (var renderer in roofRenderers)
                if (renderer.Key != null) renderer.Key.enabled = visible;
        }

        private void RestoreRoof()
        {
            if (Building != null) { Building.SetRoofVisible(true); return; }
            if (roofNodes.Count == 0 && roofRenderers.Count == 0) return;
            foreach (var pair in roofNodes)
                if (pair.Key != null) pair.Key.SetActive(pair.Value);
            foreach (var pair in roofRenderers)
                if (pair.Key != null) pair.Key.enabled = pair.Value;
            roofNodes.Clear();
            roofRenderers.Clear();
        }

        private GoodHouse.Cameras.CameraSystem Cameras => MainSystem.Instance == null ? null :
            MainSystem.Instance.GetSubSystem<GoodHouse.Cameras.CameraSystem>(SubSystemType.Camera);

        private void BuildCameraPanel(RectTransform root)
        {
            cameraPanel = Panel("CameraPanel", root, .765f, .50f, .988f, .905f, Surface);
            manager.Register("CameraPanel", cameraPanel.gameObject);
            TextAt("总览机位", cameraPanel, .05f, .86f, .95f, .97f, 19, White, FontStyle.Bold);
            cameraStatusLabel = TextAt("当前机位  鸟瞰", cameraPanel, .05f, .74f, .95f, .84f, 14, Muted);
            AddStand(0, "鸟瞰", "Overview");
            AddStand(1, "正门", "GateOut");
            // HouseMain room origins are shared. Use room-local eye and window positions.
            AddRoomView(2, "客厅", "BottomMiddle", .95f, .35f, -1f, 3.85f);
            AddRoomView(3, "餐厅", "TopMiddle", 1.2f, -1.35f, -.9f, -4.76f);
            AddRoomView(4, "厨房", "TopLeft", 3.05f, -1.95f, 4.8f, -4.76f);
            AddRoomView(5, "卧室", "BottomLeft", 2.85f, 1.45f, 3.97f, 4.65f);

            void AddStand(int index, string label, string standId)
            {
                float left = .04f + index % 2 * .48f, bottom = .48f - index / 2 * .23f;
                ButtonAt(label, cameraPanel, left, bottom, left + .44f, bottom + .19f,
                    () => SelectCameraStand(standId, label));
            }

            void AddRoomView(int index, string label, string room, float x, float z, float tx, float tz)
            {
                var anchor = GameObject.Find(room);
                Vector3 eye = new Vector3(x, 1.55f, z);
                Vector3 target = new Vector3(tx, 1.25f, tz);
                if (anchor != null)
                {
                    eye = anchor.transform.TransformPoint(eye);
                    target = anchor.transform.TransformPoint(target);
                }
                float left = .04f + index % 2 * .48f, bottom = .48f - index / 2 * .23f;
                ButtonAt(label, cameraPanel, left, bottom, left + .44f, bottom + .19f,
                    () => ApplyCameraPose(eye, Quaternion.LookRotation(target - eye), false, label));
            }
        }

        private void SelectCameraStand(string standId, string label)
        {
            if (Cameras == null || !Cameras.Set(standId)) return;
            isBirdEyeView = string.Equals(standId, "Overview", StringComparison.OrdinalIgnoreCase);
            currentViewName = label;
            UpdateCameraStatus();
            UpdateRoofVisibility();
        }

        private void ApplyCameraPose(Vector3 position, Quaternion rotation, bool birdEye, string label)
        {
            isBirdEyeView = birdEye;
            currentViewName = label;
            Cameras?.Set(position, rotation);
            UpdateCameraStatus();
            UpdateRoofVisibility();
        }

        private void UpdateCameraStatus()
        {
            if (cameraStatusLabel != null) cameraStatusLabel.text = "当前机位  " + currentViewName;
        }

        private void UpdateRoofVisibility()
        {
            if (!overviewActive) return;
            SetRoof(activeTopic == "lighting" || !isBirdEyeView);
        }

        private void UpdateCameraPanelAvailability()
        {
            if (cameraPanel == null) return;
            bool available = overviewActive && activeTopic != "temperature" && activeTopic != "ventilation";
            cameraPanel.gameObject.SetActive(available);
        }

        private void ResetOverviewCamera()
        {
            if (manager.CurrentPreset == "overview" && MainSystem.Instance != null &&
                MainSystem.Instance.GetCurrentState() == SystemState.Overview)
                Cameras?.Set("Overview");
            isBirdEyeView = true;
            currentViewName = "鸟瞰";
            UpdateCameraStatus();
        }

        private void ClearTopic()
        {
            foreach (Transform child in topicBody)
            {
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
            rows.Clear();
            overlay.enabled = false;
            if (savedHour.HasValue && EnvironmentSystem.Instance != null)
                EnvironmentSystem.Instance.SetTimeOfDay(manager.CurrentPreset == "roam" ? 12f : savedHour.Value);
            foreach (var light in savedLights) SwitchTo(light.Key, light.Value);
            savedLights.Clear();
            savedHour = null;
            foreach (var id in openedWindows) SwitchTo(id, false);
            openedWindows.Clear();
            foreach (var effect in effects)
                if (effect != null && effect.gameObject.activeSelf && VFXSystem.Instance != null)
                    VFXSystem.Instance.RecycleVFX(effect);
            effects.Clear();
            RestoreRoof();
        }

        private static bool IsType(string id, string type) =>
            id == type || id.EndsWith("-" + type, StringComparison.OrdinalIgnoreCase);

        private static Dictionary<string, float> State(string id) =>
            InteractSystem.Instance == null ? null : InteractSystem.Instance.GetItemState(id);

        private static void Apply(string id, Command command)
        {
            if (InteractSystem.Instance != null) InteractSystem.Instance.Apply(command, new List<string> { id });
        }

        private static bool SwitchTo(string id, bool on)
        {
            var state = State(id);
            if (state == null || !state.TryGetValue("switch_state", out var value) || (value > 0f) == on) return false;
            Apply(id, Command.Switch);
            return true;
        }

        private void SelectTopic(string key)
        {
            ClearTopic();
            activeTopic = key;
            bool cameraUnavailable = key == "temperature" || key == "ventilation";
            if (cameraUnavailable) ResetOverviewCamera();
            UpdateCameraPanelAvailability();
            UpdateRoofVisibility();
            page = 0;
            var env = EnvironmentSystem.Instance;
            if (key == "temperature")
            {
                if (env != null && !defaultTemperature.HasValue) defaultTemperature = env.GetGlobalTemperature();
                ButtonAt("降温", topicBody, 0, .9f, .28f, 1, () => ChangeTemperature(-1));
                ButtonAt("升温", topicBody, .30f, .9f, .58f, 1, () => ChangeTemperature(1));
                ButtonAt("恢复默认", topicBody, .60f, .9f, 1, 1, ResetTemperature);
                BuildItems();
                DrawHeat();
            }
            else if (key == "items") BuildItems();
            else if (key == "ventilation" || key == "lighting")
            {
                foreach (var id in ids)
                    if (IsType(id, "Window") || IsType(id, "SingleWindow"))
                        if (SwitchTo(id, true)) openedWindows.Add(id);
                if (key == "ventilation") ShowScriptEffects(ventilationOverviewVfx);
                if (key == "lighting" && env != null)
                {
                    foreach (var id in ids)
                    {
                        if (!IsType(id, "Light") && !IsType(id, "Lighting")) continue;
                        var state = State(id);
                        if (state != null && state.TryGetValue("switch_state", out float on)) savedLights[id] = on > 0;
                    }
                    savedHour = env.GetTimeOfDay();
                    BuildSlider(savedHour.Value);
                }
            }
            else if (key == "solar")
            {
                ShowScriptEffects(solarOverviewVfx);
            }
            if (key == "solar")
                ButtonAt("刷新数据", topicBody, 0, .79f, 1, .9f, () => { manager.RefreshMetrics(); manager.Trigger("refresh_metrics"); });
            manager.Trigger("show_" + key);
            RefreshTopic();
        }

        private void BuildItems()
        {
            var items = activeTopic == "items" ? ids : ids.FindAll(id => IsType(id, "AirConditioner"));
            for (int i = page * PageSize; i < Mathf.Min(items.Count, (page + 1) * PageSize); i++)
            {
                var id = items[i];
                var state = State(id);
                if (state == null) continue;
                float top = .87f - .128f * (i % PageSize);
                rows[id] = TextAt(id, topicBody, 0, top - .055f, 1, top, 16, White);
                if (state.TryGetValue("switch_state", out var on))
                    ButtonAt("开 / 关", topicBody, 0, top - .119f, .46f, top - .058f, () => Change(id, Command.Switch));
                if (!state.ContainsKey("unit") || !state.ContainsKey("value")) continue;
                ButtonAt("−", topicBody, .48f, top - .119f, .72f, top - .058f, () => Change(id, Command.Down));
                ButtonAt("+", topicBody, .74f, top - .119f, 1, top - .058f, () => Change(id, Command.Up));
            }
            if (items.Count <= PageSize) return;
            if (page > 0) ButtonAt("上一页", topicBody, 0, 0, .48f, .09f, () => TurnPage(-1));
            if ((page + 1) * PageSize < items.Count)
                ButtonAt("下一页", topicBody, .52f, 0, 1, .09f, () => TurnPage(1));
        }

        private void TurnPage(int delta)
        {
            ClearTopic();
            page += delta;
            UpdateRoofVisibility();
            BuildItems();
            RefreshTopic();
        }

        private void Change(string id, Command command)
        {
            Apply(id, command);
            RefreshTopic();
            if (activeTopic == "temperature") DrawHeat();
        }

        private void ResetTemperature()
        {
            if (defaultTemperature.HasValue && EnvironmentSystem.Instance != null)
                EnvironmentSystem.Instance.SetGlobalTemperature(defaultTemperature.Value);
            foreach (var pair in initialAc)
            {
                var state = State(pair.Key);
                if (state == null || !state.TryGetValue("unit", out var unit) || unit <= 0f) continue;
                int steps = Mathf.RoundToInt((pair.Value - state["value"]) / unit);
                for (int i = 0; i < Mathf.Abs(steps); i++)
                    Apply(pair.Key, steps > 0 ? Command.Up : Command.Down);
                SwitchTo(pair.Key, initiallyOn.Contains(pair.Key));
            }
            RefreshTopic();
            DrawHeat();
        }

        private void ChangeTemperature(float delta)
        {
            var env = EnvironmentSystem.Instance;
            if (env == null || !env.SetGlobalTemperature(env.GetGlobalTemperature() + delta))
            { Tip("无法调整环境温度"); return; }
            RefreshTopic();
            DrawHeat();
        }

        private void BuildSlider(float hour)
        {
            var track = Panel("Time", topicBody, .04f, .81f, .96f, .89f, Raised);
            var slider = track.gameObject.AddComponent<Slider>();
            var handle = Panel("Thumb", track, 0, 0, 0, 1, Accent);
            handle.sizeDelta = new Vector2(18, 0);
            slider.handleRect = handle;
            slider.targetGraphic = handle.GetComponent<Image>();
            slider.maxValue = 23.99f;
            slider.SetValueWithoutNotify(hour);
            slider.onValueChanged.AddListener(SetHour);
            TextAt("00:00             12:00             24:00", topicBody, 0, .71f, 1, .8f, 16, Muted,
                FontStyle.Normal, TextAnchor.MiddleCenter);
        }

        private void SetHour(float hour)
        {
            var env = EnvironmentSystem.Instance;
            if (env == null || !env.SetTimeOfDay(hour)) return;
            if (Building != null) Building.CheckLighting();
            else
                foreach (var id in ids)
                    if (IsType(id, "Light") || IsType(id, "Lighting")) SwitchTo(id, env.GetSunElevation() <= 0);
            RefreshTopic();
        }

        private void RefreshTopic()
        {
            if (!overviewActive) return;
            var env = EnvironmentSystem.Instance;
            foreach (var row in rows)
            {
                var state = State(row.Key);
                if (state == null) continue;
                string value = state.TryGetValue("value", out var v) ? $"   {v:0.#}" : "";
                row.Value.text = row.Key + (state.TryGetValue("switch_state", out var on) && on > 0 ? "   开" : "   关") + value;
            }
            switch (activeTopic)
            {
                case "temperature":
                    summary.text = env == null ? "环境系统未就绪" : $"环境温度   {env.GetGlobalTemperature():0.#} °C\n蓝色偏冷 · 红色偏热";
                    break;
                case "items": summary.text = $"可交互物件   {ids.Count} 件\n第 {page + 1} 页"; break;
                case "lighting":
                    int minutes = env == null ? 0 : Mathf.FloorToInt(env.GetTimeOfDay() * 60);
                    summary.text = env == null ? "环境系统未就绪" : $"光照时间   {minutes / 60:00}:{minutes % 60:00}\n拖动滑块调整时间";
                    break;
                case "ventilation":
                    int windows = ids.FindAll(id => IsType(id, "Window") || IsType(id, "SingleWindow")).Count;
                    summary.text = $"通风   {windows} 扇窗" + (env == null ? "" : $"\n风速   {env.GetWindSpeed():0.0} m/s");
                    break;
                default:
                    var panel = ids.Find(id => IsType(id, "PowerPlane"));
                    var solar = panel == null ? null : State(panel);
                    summary.text = solar != null && solar.TryGetValue("power", out var power) && solar.TryGetValue("value", out var efficiency)
                        ? $"光伏发电   {power:0.00} kW\n发电效率   {efficiency:0.#}%"
                        : "光伏板数据暂不可用";
                    break;
            }
        }

        private void ShowScriptEffects(VFXScriptAsset script)
        {
            var system = VFXSystem.Instance;
            if (system == null || script == null || script.steps == null) return;

            foreach (var step in script.steps)
            {
                if (step == null || step.vfxList == null) continue;
                foreach (var record in step.vfxList)
                {
                    if (record == null) continue;
                    var effect = system.CreateVFX(record);
                    if (effect != null) effects.Add(effect);
                }
            }
        }

        private void DrawHeat()
        {
            var env = EnvironmentSystem.Instance;
            if (env == null || !env.IsInitialized || previewCamera == null) return;
            const int width = 96, height = 54;
            if (heat == null)
            {
                heat = new Texture2D(width, height, TextureFormat.RGBA32, false);
                heat.wrapMode = TextureWrapMode.Clamp;
                overlay.texture = heat;
            }
            env.RefreshIndoorThermalField();
            var floor = new Plane(Vector3.up, Vector3.up);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    var ray = previewCamera.ViewportPointToRay(new Vector3((x + .5f) / width, (y + .5f) / height, 0));
                    var color = Color.clear;
                    if (floor.Raycast(ray, out float distance))
                    {
                        var point = ray.GetPoint(distance);
                        var room = env.FindRoomNameAt(point);
                        if (!string.IsNullOrEmpty(room) && room != "Outdoor")
                        {
                            float value = env.GetPointTemperature(point, false);
                            color = Color.Lerp(new Color(.1f,.4f,1f,.43f), new Color(1f,.18f,.05f,.43f),
                                Mathf.InverseLerp(16, 34, value));
                        }
                    }
                    heat.SetPixel(x, y, color);
                }
            heat.Apply(false);
            overlay.enabled = true;
        }
    }
}
