# Good House UI

在 Unity 2022.3 的 HouseMain 场景运行。House_UI_Demo 可单独预览界面，场景数据依赖相应子系统。

## 模式和组件

HouseUIManager 的 Configured Presets 可覆盖 overview、presentation。漫游仅保留右下角返回总览按钮。组件 ID 为 StatePanel、TipPanel、MainScreen、OverviewPanel、DemostratePanel、WanderExitButton。OverviewToggle 控制总览侧栏，demo 是临时场景选择列表。主相机直接渲染全屏，透明显示区和热力图不拦截射线。

进入漫游先退出环境脚本，再通过 IHouseTimeController 或 EnvironmentSystem 设置正午。返回总览后由相机系统恢复俯视。建筑系统可实现 IHouseBuildingView 的 SetRoofVisible 和 CheckLighting。缺少该接口时，UI 临时隐藏 Roof 系列渲染器并根据太阳高度调用交互系统开关灯。

## 总览

温度页按相机视线与室内采样平面的交点绘制温度遮罩，空调和物件控制通过 InteractSystem.GetItemState 和 Apply 调用。恢复默认会还原首次进入总览时记录的环境温度和空调状态。物件修改跨模式保留。光照页显示屋顶，可切换客厅、餐厅、厨房和卧室机位。通风和光照临时打开关闭的窗户，离开页面恢复，光照时间也会恢复，进入漫游时使用正午。通风和发电分别使用 Wind 与 GlowLine 特效。发电数据读取 PowerPlane 的 power 和 value。雨水数据来自 IHouseDataSource。

## 演示

演示列表优先读取 Assets/Demostrations/<ID>/Demostrate.asset，每个子目录名为演示 ID。使用 ScriptableObject 的 scriptName、description、length 字段，分别表示标题、说明和步数。编辑器打开列表时扫描，构建时将元数据写入场景副本。播放仍需同 ID 的 VFXScript.json。

列表合并 JSON 和 .asset 元数据，同 ID 优先使用有效的 .asset。仅在演示和特效系统确认推进后更新进度。没有 .asset 时显示预留入口。三个预留入口以 Inspector 中的 Ventilation Script Id、Solar Script Id、Fire Script Id 精确匹配，默认 Ventilation、Solar、Demo01。其余脚本按 ID 排序追加。预留入口缺少元信息时禁用。当前演示系统按 Assets/StreamingAssets/Demostrations/<ID>/Demostrate.json 和 VFXScript.json 加载。底栏可切换场景、推进、重新播放或退出。外部可用 auto_presentation、presentation_next、presentation_restart 命令。
