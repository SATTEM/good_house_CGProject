# Good House UI

适配仓库 `SATTEM/good_house_CGProject` 的 Unity 2022.3.62f3c1 / uGUI。独立演示场景为 `Assets/GoodHouseUI/Scenes/House_UI_Demo.unity`。界面在运行时由场景入口构建，因此在编辑模式下场景仅有一个入口对象；点击 Play 后显示完整界面。

## 导入和运行

1. 把本目录的 `Assets/GoodHouseUI` 整个复制到目标 Unity 项目的 `Assets` 下。
2. 打开 `Assets/GoodHouseUI/Scenes/House_UI_Demo.unity`，点击 Play。
3. 若要叠加到主场景，把 `Good House UI Demo` 场景对象复制到主场景，或在主场景空对象上挂载 `HouseUIManager` 和 `HouseUIDemoBootstrap`。

## 已实现的交互

| 功能 | UI / 调用方式 |
| --- | --- |
| 显示或隐藏组件 | `manager.SetVisible("metrics", false)`，可用 ID：`header`、`mode`、`demo`、`topics`、`metrics`、`detail`、`footer` |
| 加载预设状态 | `manager.ApplyPreset("overview")`、`"roam"`、`"presentation"`；可在 `HouseUIManager` 的 `Configured Presets` 中覆盖这些预设 |
| 模式切换 | 总览/漫游按钮触发 `enter_overview` / `enter_roam` 命令 |
| 演示按钮 | 触发 `solar_demo`、`rain_demo`、`energy_demo`、`auto_presentation` 命令 |
| 内容切换 | 光伏/雨水/总览按钮更新表格，触发 `show_solar`、`show_rain`、`show_all` 命令 |
| 拉取数据 | 刷新按钮调用 `RefreshMetrics()`，再触发 `refresh_metrics` 命令 |

外部系统可订阅 `HouseUIManager.CommandRequested` 来接入镜头、动画或仿真逻辑。数据由 `IHouseDataSource.GetMetrics()` 提供；默认 `SampleHouseDataSource` 只返回演示数据。业务接入时在 UI 入口初始化后设置 `manager.DataSource = yourDataSource`，再调用 `manager.RefreshMetrics()`。也可订阅 `MetricsUpdated`、`PresetChanged`。

示例：

```csharp
var manager = FindObjectOfType<GoodHouse.UI.HouseUIManager>();
manager.CommandRequested += command => Debug.Log("UI command: " + command);
manager.SetVisible("demo", false);
manager.ApplyPreset("roam");
```

界面以 1920×1080 为设计尺寸，CanvasScaler 会适配常见分辨率。中文字体优先使用系统中的微软雅黑、苹方或 Noto Sans CJK；缺失时回退 Unity 内置 Arial。当前仓库未提供真实数据接口和演示控制函数，已用明确的命令及示例数据作为接入点。
