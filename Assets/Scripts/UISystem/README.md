# Good House UI

适配 Unity 2022.3.62f3c1 / uGUI。独立演示场景为 `Assets/Scenes/House_UI_Demo.unity`。主场景 `Assets/Scenes/HouseMain.unity` 已挂载 UI 管理器和入口脚本。界面在运行时由入口构建，因此在编辑模式下场景仅有一个入口对象；点击 Play 后显示完整界面。

## 运行

打开 `Assets/Scenes/HouseMain.unity` 或独立演示场景 `Assets/Scenes/House_UI_Demo.unity`，点击 Play。

## 已实现的交互

进入 `roam` 预设时，`HouseUIManager` 先退出环境演示脚本，再调用已接入的 `IHouseTimeController.SetTime(12, 0)`；未绑定该接口时直接调用现有 `EnvironmentSystem.SetTimeOfDay(12f)`。界面时间显示为 `12:00`，同时广播 `set_daytime` 命令。环境系统不存在或设置失败时，把 `RenderSettings.sun` 的方向和亮度设为正午作为视觉兜底。主场景缺少 `EnvironmentUIBridge` 时，UI 入口会自动挂载它，以接入实时数据。

状态面板的“演示模式”按钮先调用 `DemostrationSystem.FetchScriptInfos()` 和 `GetScriptInfos()`，从 `Assets/StreamingAssets/Demostrations/<ID>/Demostrate.json` 生成可滚动的场景选择列表。列表固定保留通风、光伏发电、火灾三个流程位置：按脚本 ID 或名称匹配元信息，有对应脚本时可选择播放；尚未接入时显示“演示脚本待接入”并禁用按钮。其他已实现的脚本也会出现在列表中。选择有效脚本后才切换到 `Demostrate` 并调用 `LoadScript(ID)`。“下一步”和“重新播放”分别推进与重新加载当前脚本。当前仓库只有火灾测试脚本 `Demo01` 可匹配。`Presentation Script Id` 可供外部 `auto_presentation` 命令指定默认脚本，留空时须先从列表选择。

通风与光伏发电同时是《UI系统》文档中的总览面板主题。通风展示需要交互系统开窗和视觉特效系统的气流效果，光伏展示需要电力连接效果和发电数据。当前 `DemostrationSystem` 只驱动 VFX，其他子系统的 `.asset` 初始化表与脚本须由演示系统统一调度后才能播放对应流程。

| 功能 | UI / 调用方式 |
| --- | --- |
| 显示或隐藏组件 | `manager.SetVisible("metrics", false)`，可用 ID：`background`、`overviewBackground`、`header`、`mode`、`demo`、`topics`、`metrics`、`cameraView`、`detail`、`footer` |
| 加载预设状态 | `manager.ApplyPreset("overview")`、`"roam"`、`"presentation"`；可在 `HouseUIManager` 的 `Configured Presets` 中覆盖这些预设 |
| 模式切换 | 总览/漫游按钮触发 `enter_overview` / `enter_roam` 命令；演示按钮先展开场景列表 |
| 演示场景选择 | 从 `GetScriptInfos()` 读取脚本 ID、名称和说明；选择后调用 `LoadScript(ID)` |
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

界面以 1920×1080 为设计尺寸，CanvasScaler 会适配常见分辨率。中文字体优先使用系统中的微软雅黑、苹方或 Noto Sans CJK；缺失时回退 Unity 内置 Arial。未加载环境场景时默认 `SampleHouseDataSource` 提供示例数据。
