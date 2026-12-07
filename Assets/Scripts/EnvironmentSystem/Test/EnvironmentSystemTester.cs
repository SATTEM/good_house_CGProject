using System.Collections.Generic;
using UnityEngine;


/// <summary>
/// 环境系统运行时调试与验收面板（按 F8 开关显示，支持 Scene 视图绘制房间温度 Gizmos）。
/// </summary>
public class EnvironmentSystemTester : MonoBehaviour
{
    [Header("调试显示设置")]
    public bool showDebugPanel = false;
    public KeyCode toggleKey = KeyCode.F8;
    public bool drawThermalGizmos = true;

    private string _statusMessage = "就绪（按 F8 展开/收起环境系统调试面板）";
    private Vector2 _scrollPos;
    private float _sampleStep = 0.75f;
    private string _thermalReport = "";


    private void Update()
    {
        if (Input.GetKeyDown(toggleKey))
        {
            showDebugPanel = !showDebugPanel;
        }
    }


    private void OnGUI()
    {
        if (!showDebugPanel)
        {
            return;
        }

        EnvironmentSystem env = EnvironmentSystem.Instance;
        if (env == null)
        {
            GUI.Box(new Rect(20, 20, 320, 50), "未检测到 EnvironmentSystem.Instance");
            return;
        }

        GUILayout.BeginArea(new Rect(18, 18, 410, 620), "EnvironmentSystem 调试与验收面板 (F8 隐藏)", GUI.skin.window);
        _scrollPos = GUILayout.BeginScrollView(_scrollPos);

        GUILayout.Label($"状态: {_statusMessage}");
        GUILayout.Label($"对象可用性 -> DirectionalLight: {env.IsObjectAvailable(EnvironmentObjectID.DirectionalLight)} | Weather: {env.IsObjectAvailable(EnvironmentObjectID.Weather)}");
        GUILayout.Label($"脚本模式: {env.IsScriptMode} | 过渡中: {env.IsTransitioning} | 剩余步数: {env.RemainingScriptSteps} | 排队步数: {env.QueuedScriptSteps}");

        GUILayout.Space(8);
        GUILayout.Label("=== 1. 方向光时段 & 天气自由叠加开关 ===");

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("清晨 07:30"))
        {
            env.SetTimeOfDay(7.5f, 1.5f);
            _statusMessage = "平滑过渡至清晨 07:30（保留当前天气）";
        }

        if (GUILayout.Button("正午 12:30"))
        {
            env.SetTimeOfDay(12.5f, 1.5f);
            _statusMessage = "平滑过渡至正午 12:30（保留当前天气）";
        }

        if (GUILayout.Button("黄昏 17:15"))
        {
            env.SetTimeOfDay(17.25f, 1.5f);
            _statusMessage = "平滑过渡至黄金夕阳 17:15（保留当前天气）";
        }

        if (GUILayout.Button("夜晚 21:00"))
        {
            env.SetTimeOfDay(21.0f, 1.5f);
            _statusMessage = "平滑过渡至夜晚 21:00（保留当前天气）";
        }

        GUILayout.EndHorizontal();

        // 独立天气开关（支持任意组合叠加：如下雨 + 雾霾 + 大风）
        GUILayout.BeginHorizontal();
        bool raining = env.IsRaining;
        if (GUILayout.Button(raining ? "大雨 [开]" : "大雨 [关]"))
        {
            env.SetRainEnabled(!raining, 28f, 1.0f);
            _statusMessage = !raining ? "已开启大雨（可与其他天气叠加）" : "已关闭大雨";
        }

        bool hazy = env.IsHazy;
        if (GUILayout.Button(hazy ? "雾霾 [开]" : "雾霾 [关]"))
        {
            env.SetHazeEnabled(!hazy, 220f, 1.0f);
            _statusMessage = !hazy ? "已开启雾霾 PM2.5=220（可与下雨叠加）" : "已关闭雾霾";
        }

        bool windy = env.IsWindy;
        if (GUILayout.Button(windy ? "大风 [开]" : "大风 [关]"))
        {
            env.SetStrongWindEnabled(!windy, 12f, 1.0f);
            _statusMessage = !windy ? "已开启大风 12m/s（可叠加）" : "已关闭大风";
        }

        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("晴朗（清空全部天气）"))
        {
            env.SetClearWeather(1.2f);
            _statusMessage = "已清空降雨/雾霾/大风，恢复晴朗 26°C";
        }

        if (GUILayout.Button("高温 36°C"))
        {
            env.SetGlobalTemperature(36f, 1.0f);
            _statusMessage = "室外气温过渡至 36°C（保留当前天气）";
        }

        if (GUILayout.Button("低温 10°C"))
        {
            env.SetGlobalTemperature(10f, 1.0f);
            _statusMessage = "室外气温过渡至 10°C（保留当前天气）";
        }

        GUILayout.EndHorizontal();

        // 实时连续滑块微调
        DrawSliderRow("降雨量 (mm/h)", env.GetRainfall(), 0f, 60f, v => env.SetRainfall(v, 0f));
        DrawSliderRow("PM2.5 (ug/m3)", env.GetPM25(), 0f, 350f, v => env.SetPM25(v, 0f));
        DrawSliderRow("风速 (m/s)", env.GetWindSpeed(), 0f, 25f, v => env.SetWind(v, env.GetWindDirection(), 0f));
        DrawSliderRow("气温 (°C)", env.GetGlobalTemperature(), -10f, 45f, v => env.SetGlobalTemperature(v, 0f));

        GUILayout.Label($"当前光: 方位={env.GetSunAzimuth():0.0}° 仰角={env.GetSunElevation():0.0}° 强度={env.GetSunIntensity():0.00}");
        GUILayout.Label($"当前天气: 气温={env.GetGlobalTemperature():0.0}°C 风速={env.GetWindSpeed():0.0}m/s 湿度={env.GetHumidity():0}% 噪声={env.GetAmbientNoise():0}dB PM2.5={env.GetPM25():0} AQI={env.GetAirQuality():0}");

        // 创意扩展：世界天空主题 & RGB 自定义调色板 & 云海缓流
        DirectionalLightObject lightObj = env.GetEnvironmentObject<DirectionalLightObject>(EnvironmentObjectID.DirectionalLight);
        if (lightObj != null)
        {
            GUILayout.Space(8);
            GUILayout.Label("=== 1.5 世界天空配色 & 自由调色板 ===");

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("自动昼夜"))
            {
                env.ApplyWorldSkyTheme("Auto");
                _statusMessage = "天空已恢复随昼夜自动变色";
            }

            if (GUILayout.Button("圣托里尼蓝"))
            {
                env.ApplyWorldSkyTheme("Santorini");
                _statusMessage = "已切换天空主题：圣托里尼澄蓝";
            }

            if (GUILayout.Button("京都樱花粉"))
            {
                env.ApplyWorldSkyTheme("KyotoSakura");
                _statusMessage = "已切换天空主题：京都樱花粉霞";
            }

            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("冰岛极光绿"))
            {
                env.ApplyWorldSkyTheme("IcelandAurora");
                _statusMessage = "已切换天空主题：冰岛极光青绿";
            }

            if (GUILayout.Button("撒哈拉琥珀"))
            {
                env.ApplyWorldSkyTheme("SaharaGold");
                _statusMessage = "已切换天空主题：撒哈拉琥珀金";
            }

            if (GUILayout.Button("挪威紫暮光"))
            {
                env.ApplyWorldSkyTheme("NordicViolet");
                _statusMessage = "已切换天空主题：挪威紫罗兰暮光";
            }

            GUILayout.EndHorizontal();

            Color skyCol = lightObj.useCustomSkyTint ? lightObj.customSkyTint : lightObj.CurrentTimeSkyboxTint;
            float r = skyCol.r;
            float g = skyCol.g;
            float b = skyCol.b;
            bool colorEdited = false;

            DrawSliderRow("天空红 R", r, 0.05f, 1f, v => { r = v; colorEdited = true; });
            DrawSliderRow("天空绿 G", g, 0.05f, 1f, v => { g = v; colorEdited = true; });
            DrawSliderRow("天空蓝 B", b, 0.05f, 1f, v => { b = v; colorEdited = true; });

            float skyExp = lightObj.customSkyExposure;
            DrawSliderRow("天空亮度", skyExp, 0.25f, 2.0f, v => { skyExp = v; colorEdited = true; });

            if (colorEdited)
            {
                env.SetCustomSkyColor(new Color(r, g, b, 0.5f), skyExp);
                _statusMessage = $"自定义天空 RGB({r:0.00}, {g:0.00}, {b:0.00}) 亮度={skyExp:0.00}";
            }

            GUILayout.BeginHorizontal();
            DrawSliderRow("天空旋转°", lightObj.skyboxRotation, 0f, 360f, v => env.SetSkyRotation(v));
            if (GUILayout.Button(lightObj.autoRotateSky ? "云海缓流 [开]" : "云海缓流 [关]", GUILayout.Width(105)))
            {
                env.SetAutoRotateSky(!lightObj.autoRotateSky, 2.2f);
                _statusMessage = lightObj.autoRotateSky ? "已开启天空云海缓慢流动" : "已暂停天空云海流动";
            }

            GUILayout.EndHorizontal();
        }

        GUILayout.Space(8);
        GUILayout.Label("=== 2. 脚本化分步演示测试 ===");

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("加载日照脚本"))
        {
            bool ok = env.LoadScript(EnvironmentScript.CreateSolarCycleDemoScript(), out string err);
            _statusMessage = ok ? "已加载日照演示脚本（3步：晨->午->夜）" : $"加载失败: {err}";
        }

        if (GUILayout.Button("加载降雨脚本"))
        {
            bool ok = env.LoadScript(EnvironmentScript.CreateRainDemoScript(), out string err);
            _statusMessage = ok ? "已加载降雨演示脚本（3步）" : $"加载失败: {err}";
        }

        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("InitAsScript"))
        {
            bool ok = env.InitAsScript(out string err);
            _statusMessage = ok ? "已备份原状态并进入脚本等待态" : $"初始化失败: {err}";
        }

        if (GUILayout.Button("PerformScript (下一步)"))
        {
            bool ok = env.PerformScript();
            _statusMessage = ok ? "已触发下一时间步平滑过渡" : "无可执行时间步（未进入脚本模式或已到末尾）";
        }

        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("连发3次 PerformScript"))
        {
            int count = 0;
            if (env.PerformScript()) count++;
            if (env.PerformScript()) count++;
            if (env.PerformScript()) count++;
            _statusMessage = $"连续触发 {count} 步（策略: {env.stepOverlapPolicy}）";
        }

        if (GUILayout.Button("ExitScript (恢复原状)"))
        {
            env.ExitScript();
            _statusMessage = "已退出脚本演示并恢复备份状态";
        }

        GUILayout.EndHorizontal();

        GUILayout.Space(8);
        GUILayout.Label("=== 3. 室内温度场（扫描线 + 热源模型） ===");

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("刷新热场 & 统计各房间温度"))
        {
            env.RefreshIndoorThermalField();
            _thermalReport = BuildThermalSummary(env);
            _statusMessage = "已完成房间温度刷新";
        }

        if (GUILayout.Button("预计算全局工况缓存"))
        {
            env.PrecomputeGlobalOnlyRoomTables(_sampleStep);
            _statusMessage = "已完成全局热源常见工况房间温度表预计算";
        }

        GUILayout.EndHorizontal();

        if (!string.IsNullOrEmpty(_thermalReport))
        {
            GUILayout.TextArea(_thermalReport, GUILayout.MinHeight(150));
        }

        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }


    private void OnDrawGizmosSelected()
    {
        if (!drawThermalGizmos || EnvironmentSystem.Instance == null)
        {
            return;
        }

        IReadOnlyList<RoomThermalRegion> rooms = EnvironmentSystem.Instance.GetRooms();
        if (rooms == null)
        {
            return;
        }

        for (int i = 0; i < rooms.Count; i++)
        {
            RoomThermalRegion r = rooms[i];
            float tNorm = Mathf.InverseLerp(16f, 36f, r.meanIndoorTemperature);
            Gizmos.color = Color.Lerp(Color.cyan, Color.red, tNorm);
            Vector3 size = new Vector3(r.xzBounds.width, 0.15f, r.xzBounds.height);
            Vector3 center = new Vector3(r.xzBounds.center.x, r.minY + 0.15f, r.xzBounds.center.y);
            Gizmos.DrawWireCube(center, size);
        }
    }


    private string BuildThermalSummary(EnvironmentSystem env)
    {
        IReadOnlyList<RoomThermalRegion> rooms = env.GetRooms();
        if (rooms == null || rooms.Count == 0)
        {
            return "未扫描到封闭房间（请确认场景内存在墙体碰撞体）。";
        }

        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        sb.AppendLine($"共识别 {rooms.Count} 个房间（室外气温 {env.GetGlobalTemperature():0.0}°C）：");
        for (int i = 0; i < rooms.Count; i++)
        {
            RoomThermalRegion r = rooms[i];
            float centerPointTemp = env.GetPointTemperature(r.center, false);
            sb.AppendLine($"- {r.roomName}: 均温 {r.meanIndoorTemperature:0.00}°C | 中心点 {centerPointTemp:0.00}°C | 范围 X[{r.xzBounds.xMin:0.0},{r.xzBounds.xMax:0.0}] Z[{r.xzBounds.yMin:0.0},{r.xzBounds.yMax:0.0}]");
        }

        return sb.ToString();
    }


    private static void DrawSliderRow(string label, float currentValue, float minValue, float maxValue, System.Action<float> onChanged)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label($"{label}: {currentValue:0.0}", GUILayout.Width(145));
        float next = GUILayout.HorizontalSlider(currentValue, minValue, maxValue);
        if (Mathf.Abs(next - currentValue) > 0.05f && onChanged != null)
        {
            onChanged(next);
        }

        GUILayout.EndHorizontal();
    }
}
