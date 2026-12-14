# Good House UI

适配 Unity 2022.3.62f3c1 / uGUI。独立演示场景为 `Assets/Scenes/House_UI_Demo.unity`。主场景 `Assets/Scenes/HouseMain.unity` 已挂载 UI 管理器和入口脚本。界面在运行时由入口构建，因此在编辑模式下场景仅有一个入口对象；点击 Play 后显示完整界面。

## 运行

打开 `Assets/Scenes/HouseMain.unity` 或独立演示场景 `Assets/Scenes/House_UI_Demo.unity`，点击 Play。

## 已实现的交互

进入 `roam` 预设时，`HouseUIManager` 先退出环境演示脚本，再调用已接入的 `IHouseTimeController.SetTime(12, 0)`；未绑定该接口时直接调用现有 `EnvironmentSystem.SetTimeOfDay(12f)`。界面时间显示为 `12:00`，同时广播 `set_daytime` 命令。环境系统不存在或设置失败时，把 `RenderSettings.sun` 的方向和亮度设为正午作为视觉兜底。主场景缺少 `EnvironmentUIBridge` 时，UI 入口会自动挂载它，以接入实时数据和日照、降雨按钮。

“自动讲解流程”使用 `HouseUIDemoBootstrap` 的 `Presentation Script Id` 字段读取 `Assets/StreamingAssets/Demostrations/<ID>/Demostrate.json` 和 `VFXScript.json`，通过现有 `DemostrationSystem` 加载，再由“下一步”“重新播放”按钮驱动。该字段默认为空，因为仓库当前仅有火灾测试脚本 `Demo01`，不适合作为住宅讲解内容。配置与讲解内容相符的脚本后按钮才会播放；未配置时界面明确提示。该演示系统当前只驱动 VFX，其他子系统的 `.asset` 脚本须由各自加载接口接入。室内节能按钮目前只发出 `energy_demo` 命令，界面提示尚未接入。

| 功能 | UI / 调用方式 |
| --- | --- |
| 显示或隐藏组件 | `manager.SetVisible("metrics", false)`，可用 ID：`background`、`overviewBackground`、`header`、`mode`、`demo`、`topics`、`metrics`、`cameraView`、`detail`、`footer` |
| 加载预设状态 | `manager.ApplyPreset("overview")`、`"roam"`、`"presentation"`；可在 `HouseUIManager` 的 `Configured Presets` 中覆盖这些预设 |
| 模式切换 | 总览/漫游按钮触发 `enter_overview` / `enter_roam` 命令 |
| 演示按钮 | 触发 `solar_demo`、`rain_demo`、`energy_demo`、`auto_presentation` 命令 |
| 内容切换 | 光伏/雨水/总览按钮更新表格，触发 `show_solar`、`show_rain`、`show_all` 命令 |
| 拉取数据 | 刷新按钮调用 `RefreshMetrics()`，再触发 `refresh_metrics` 命令 |
| 主摄像机画面 | 总览模式中央窗口直接显示 `MainCamera` 输出；数据详情移至中央窗口下方 |

主场景中的 UI 子系统会将模式切换和演示命令映射到 `MainSystem` 状态；总览模式下唯一的 `MainCamera` 直接渲染到屏幕中央视口，UI 在该区域留出透明窗口，不创建第二台摄像机，也不把相机输出重定向到 RenderTexture。漫游和演示模式会恢复相机原视口。外部系统仍可订阅 `HouseUIManager.CommandRequested` 来接入镜头、动画或仿真逻辑。数据由 `IHouseDataSource.GetMetrics()` 提供；默认 `SampleHouseDataSource` 只返回演示数据。业务接入时在 UI 入口初始化后设置 `manager.DataSource = yourDataSource`，再调用 `manager.RefreshMetrics()`。也可订阅 `MetricsUpdated`、`PresetChanged`。

示例：

```csharp
var manager = FindObjectOfType<GoodHouse.UI.HouseUIManager>();
manager.CommandRequested += command => Debug.Log("UI command: " + command);
manager.SetVisible("demo", false);
manager.ApplyPreset("roam");
```

界面以 1920×1080 为设计尺寸，CanvasScaler 会适配常见分辨率。中文字体优先使用系统中的微软雅黑、苹方或 Noto Sans CJK；缺失时回退 Unity 内置 Arial。未加载环境场景时默认 `SampleHouseDataSource` 提供示例数据；住宅讲解需要另行配置与场景匹配的脚本内容。
