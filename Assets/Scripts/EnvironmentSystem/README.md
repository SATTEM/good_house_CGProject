# Good House 环境系统（EnvironmentSystem）

适配 Unity `2022.3.62f3c1`（URP 14.0.12），实现项目 `ISubSystem` 接口并注册为 `SubSystemType.Environment`。严格遵循团队编码规范（大驼峰类/方法/枚举、小驼峰公共字段、`_` 私有字段、全大写常量、方法间空两行）与 ID 表规范。

---

## 一、快速运行与验收

1. 用 Unity `2022.3.62f3c1` 打开项目，打开主场景 `Assets/Scenes/HouseMain.unity`。
   - 主场景已完成默认装配：
     - `ScriptInstances/EnvironmentSystem`：已挂载 `EnvironmentSystem`（绑定 `Assets/Configs/Environment/MainEnvironmentConfig.asset`）与 `EnvironmentSystemTester`。
     - `Environment/DirectionalLight`：已挂载 `DirectionalLightObject` 并绑定场景主方向光。
     - `Environment/Weather`：已创建并挂载 `WeatherObject`。
2. 如需在其他场景一键初始化环境系统，可执行顶部菜单：
   - **Good House → Environment → 1. Create Default Config Asset**
   - **Good House → Environment → 2. Create Demo Script Assets**
   - **Good House → Environment → 3. Setup Current Scene**
3. 点击 Play 后按 **`F8`** 可打开内置验收面板（`EnvironmentSystemTester`），直接测试：
   - 方向光四时段（清晨/艳阳正午/黄金夕阳/夜晚）与天气独立叠加开关（大雨/雾霾/大风任意组合、一键晴朗清空、实时滑块微调）；
   - 世界天空配色主题（圣托里尼蓝/京都樱花粉/冰岛极光绿/撒哈拉琥珀/挪威紫暮光）、RGB 自由天空调色板与云海缓流；
   - 脚本化分步演示（加载脚本 → `InitAsScript` 备份与初始化 → 逐步/连续快速触发 `PerformScript` 验证防冲突策略 → `ExitScript` 恢复备份）；
   - 室内温度场（扫描线房间划分结果、各房间平均温度、单点温度、区域温度表与全局工况预计算缓存）。

---

## 二、目录结构

- `Assets/Configs/Environment/MainEnvironmentConfig.asset`：环境对象静态配置文件（控制可用环境对象 ID、默认值、过渡时长、温度模型默认参数）。
- `Assets/Scripts/EnvironmentSystem/Core/`
  - `EnvironmentObjectID.cs`：`EnvironmentObjectID`（`DirectionalLight`, `Weather`）、`EnvironmentPropertyType`、`EnvironmentStepOverlapPolicy` 与校验工具。
  - `EnvironmentState.cs`：`EnvironmentState`、`DirectionalLightState`、`WeatherState`（含 HJ 633-2012 PM2.5→AQI 换算与平滑插值）。
  - `EnvironmentConfig.cs`：`EnvironmentConfig`（ScriptableObject 配置表）。
  - `EnvironmentSystem.cs`：`EnvironmentSystem` 主单例与 `ISubSystem` 实现。
- `Assets/Scripts/EnvironmentSystem/Objects/`
  - `IEnvironmentObject.cs` / `EnvironmentObjectBase.cs`：环境对象统一接口与基类。
  - `DirectionalLightObject.cs`：`DirectionalLight` 封装（方位角、仰角、方向向量、光强、自动色温、环境光/天空盒曝光联动、太阳辐照度计算）。
  - `WeatherObject.cs`：`Weather` 封装（全局气温、风速/风向、湿度、环境噪声、PM2.5/AQI、降雨量、云量，及雾霾雾效/运行时雨滴粒子联动）。
- `Assets/Scripts/EnvironmentSystem/ScriptDemo/`
  - `EnvironmentScript.cs`：初始化表 `EnvironmentInitEntry`、时间步 `EnvironmentStep`、指令 `EnvironmentStepCommand`、脚本 `EnvironmentScript` 及资产 `EnvironmentScriptAsset`。
  - `EnvironmentScriptRunner.cs`：脚本校验、状态备份、平滑插值与防快速连发冲突引擎（支持 `Queue` / `InterruptAndSmoothBlend` / `SnapAndStartNext`）。
- `Assets/Scripts/EnvironmentSystem/Thermal/`
  - `ThermalDataTypes.cs`：墙体热学段、局部冷热源、房间区域、点/区域温度采样表、预计算缓存与解耦接口 `IBuildingThermalProvider` / `IHeatSourceProvider`。
  - `ScanlineRoomPartitioner.cs`：二维水平扫描线（Scanline Span + 并查集）封闭房间区域划分器，自动匹配 ID 表 8 个房间名与多房间长墙体邻接关系。
  - `IndoorTemperatureCalculator.cs`：稳态高斯-赛德尔热平衡求解器、墙体内外表面温度计算、单点温度查询、区域均匀采样表与全局热源常见工况预计算缓存。
  - `SceneThermalProviders.cs`：默认场景墙体采集器（扫描 `ExteriorWall` 及 4 组内墙碰撞体）与 `InteractSystem` 空调冷热源采集器（读取 `AirConditioner` 状态及 `Indoor/HeatSource` 坐标）。
- `Assets/Scripts/EnvironmentSystem/Integration/`
  - `EnvironmentUIBridge.cs`：实现 `GoodHouse.UI.IHouseDataSource`，将环境实时数据同步到 UI 并可选响应 `solar_demo` / `rain_demo`。
- `Assets/Scripts/EnvironmentSystem/Editor/EnvironmentSystemSetupMenu.cs`：Unity 编辑器一键配置菜单。
- `Assets/Scripts/EnvironmentSystem/Test/EnvironmentSystemTester.cs`：`F8` 运行时调试面板与 Scene 温度 Gizmos。

---

## 三、可直接同步到团队「实现时设计」文档的内容

> 以下内容已按团队《实现时设计》格式整理好，可直接复制粘贴进团队共享文档：

### 关于环境系统

1. 环境系统实现 `ISubSystem` 接口，声明 `public SubSystemType SystemType => SubSystemType.Environment;`。采用单例模式（`EnvironmentSystem.Instance`，执行顺序 `[DefaultExecutionOrder(-20)]`），挂于 `ScriptInstances/EnvironmentSystem`，初始化时自动向 `MainSystem` 注册。
2. 静态配置与可用性检查：存在 `EnvironmentConfig`（ScriptableObject，默认资产 `Assets/Configs/Environment/MainEnvironmentConfig.asset`），配置所有可用环境对象 ID（`EnvironmentObjectID`：`DirectionalLight`、`Weather`）及其在场景 `Environment` 节点下的子物体名。若配置项为空（NULL）或未启用，则该对象不可用。所有对外读写接口调用前均通过 `IsObjectAvailable(EnvironmentObjectID)` 检查可用性。
3. 环境对象与总接口：
   - 场景对象均位于 `Environment` 节点下：`DirectionalLight` 挂载 `DirectionalLightObject`（支持获取/设置方位角 `azimuth`、仰角 `elevation`、方向向量 `sunshineDirection`、光照强度 `intensity`、色温与时间 `timeOfDay`）；`Weather` 挂载 `WeatherObject`（支持获取/设置 `globalTemperature`、`windSpeed`/`windDirection`、`humidity`、`ambientNoiseDb`、`pm25`、`aqi`、`rainfall`、`cloudiness`）。
   - 提供粗粒度接口 `SetEnvironment(EnvironmentState, float transitionDuration = 0f)` / `GetEnvironment()`，以及按属性和按对象细粒度读写接口（如 `SetPM25(...)`、`SetDirectionalLight(...)`、`SetGlobalTemperature(...)`、`SetProperty(...)`、`TryGetProperty(...)`、`GetObjectValues(...)`），均支持可选平滑过渡时长。
4. 脚本化分步演示接口（与角色系统保持同风格）：
   - 数据结构：`EnvironmentScript` 包含初始化表 `List<EnvironmentInitEntry>`（每项 `[objectID, property, value]`，未指定的对象/属性取 `EnvironmentConfig.defaultState` 默认值）与时间步表 `List<EnvironmentStep>`（每项 `[stepIndex, transitionDuration, List<EnvironmentStepCommand>]`，要求 `stepIndex` 严格递增且引用对象在配置中可用）。
   - 流程接口：
     - `bool LoadScript(EnvironmentScript script, out string error)`：校验并深拷贝脚本，不立即执行；
     - `bool InitAsScript(out string error)`：备份当前环境状态，应用默认值与初始化表，进入脚本等待态；
     - `bool PerformScript()`：按时间步平滑过渡（SmoothStep）至下一目标状态；
     - `void ExitScript()`（别名 `StopScriptDemo()`）：随时中断演示并恢复备份的原始状态。
   - 快速连续调用防冲突机制：通过 `stepOverlapPolicy` 控制，默认 `Queue`（将后续时间步入队，待当前平滑过渡完成后无缝衔接执行），也支持 `InterruptAndSmoothBlend`（从当前实时插值态无缝重规划到新目标）和 `SnapAndStartNext`（落位后过渡），确保无协程残留和状态错乱。
   - 状态机联动：`OnSystemStateChange` 在退出 `SystemState.Demostrate` 时自动调用 `ExitScript()` 恢复现场；`ResetToDefault` 在脚本模式下调用 `ExitScript()`，非脚本模式下重置全部环境对象为默认值。
5. 室内环境数据（温度场）计算接口：
   - 房间划分：通过 `IBuildingThermalProvider` 获取墙体包围盒与隔热因子（当前内置 `DefaultSceneBuildingThermalProvider` 自动读取 `HouseMain.unity` 中 `ExteriorWall`、`BottomLeftWall`、`BottomRightWall`、`TopLeftWall`、`TopRightWall` 的 `BoxCollider`，待 `BuildingSystem` 完成后可通过 `SetBuildingThermalProvider` 或 `SetWallInsulationFactor` 无缝对接），利用二维水平扫描线与并查集算法（`ScanlineRoomPartitioner`）自动划分封闭房间坐标范围并绑定各房间相邻墙体。
   - 局部与全局热源：通过 `IHeatSourceProvider`（默认 `DefaultInteractHeatSourceProvider` 调用 `InteractSystem.Instance.GetItemState` 并读取空调 `Indoor/HeatSource` 坐标）构建局部冷热源表，结合 `Weather.globalTemperature`、太阳直射辐照与风速计算外墙综合温度。
   - 墙体与室内温度模型：采用多轮高斯-赛德尔稳态热平衡求解各房间均温，再按墙体隔热因子计算每面墙的内/外表面温度；单点查询 `GetPointTemperature(Vector3)` 先定位所属房间，再基于房间四面墙内表面温度双线性插值并叠加房间内活跃冷热源的径向扩散场；区域查询 `GetRegionTemperatures(Vector3 minCorner, Vector3 maxCorner, float precision)` 按精度均匀采样返回 `TemperatureRegionTable`（含最小/最大/平均温度及网格采样数组）；同时支持 `PrecomputeGlobalOnlyRoomTables(...)` 预计算常见全局热源工况（无局部热源工作）下的各房间温度表并在命中时直接复用缓存。

---

## 四、常用调用示例

```csharp
var env = EnvironmentSystem.Instance;

// 1. 单独调节环境对象（自动检查可用性，支持平滑过渡）
env.SetPM25(120f, 1.5f);
env.SetDirectionalLight(azimuth: 180f, elevation: 65f, intensity: 1.4f, transitionDuration: 2f);

// 2. 脚本化分步演示（供 DemostrateSystem 调用）
var script = EnvironmentScript.CreateSolarCycleDemoScript();
if (env.LoadScript(script, out string err) && env.InitAsScript(out err))
{
    env.PerformScript(); // 第 1 步：早晨
    env.PerformScript(); // 第 2 步：正午（如第 1 步未播完，将按 Queue 策略自动排队无缝衔接）
    env.PerformScript(); // 第 3 步：夜晚
}
// 随时可退出并恢复原状态：
env.ExitScript();

// 3. 室内温度计算（单点 / 房间 / 区域采样表）
float temp = env.GetPointTemperature(new Vector3(-3f, 1.2f, -2.5f));
TemperatureRegionTable grid = env.GetRegionTemperatures(new Vector3(-6f, 1f, -7f), new Vector3(5f, 1f, 2f), 0.5f);
```
