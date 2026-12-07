using System;
using System.Collections.Generic;
using UnityEngine;


/// <summary>
/// 环境系统主控制类（单例，实现 ISubSystem 接口，挂载于 ScriptInstances/EnvironmentSystem）。
/// 负责环境对象配置加载与可用性检查、统一参数调整与平滑插值、脚本化分步演示及室内温度场计算。
/// </summary>
[DefaultExecutionOrder(-20)]
public class EnvironmentSystem : MonoBehaviour, ISubSystem
{
    public const float MIN_TRANSITION_DURATION = 0.0001f;

    public static EnvironmentSystem Instance { get; private set; }

    [Header("静态配置文件（留空将自动使用运行时默认配置）")]
    public EnvironmentConfig environmentConfig;

    [Header("运行设置")]
    [Tooltip("若场景中 Environment 下缺少 Weather 节点，是否在初始化时自动补建")]
    public bool autoCreateMissingWeatherObject = true;

    [Tooltip("脚本时间步间隔过短时的冲突处理策略")]
    public EnvironmentStepOverlapPolicy stepOverlapPolicy = EnvironmentStepOverlapPolicy.Queue;

    [Tooltip("启动时自动建立房间扫描线拓扑并预计算全局热源温度缓存")]
    public bool autoBuildThermalModelOnStart = true;

    [Tooltip("是否将环境系统状态自动同步到主场景 UI（如存在 HouseUIManager）")]
    public bool autoBindUIDataSource = true;

    private readonly Dictionary<EnvironmentObjectID, EnvironmentObjectBase> _environmentObjects = new Dictionary<EnvironmentObjectID, EnvironmentObjectBase>();
    private readonly EnvironmentScriptRunner _scriptRunner = new EnvironmentScriptRunner();
    private readonly IndoorTemperatureCalculator _temperatureCalculator = new IndoorTemperatureCalculator();

    private IBuildingThermalProvider _buildingProvider;
    private IHeatSourceProvider _heatSourceProvider;
    private Transform _environmentRoot;

    private EnvironmentState _currentState;
    private bool _isInitialized;
    private bool _isRegisteredToMainSystem;
    private SystemState _lastSystemState = SystemState.Overview;

    // 非脚本模式下的手动平滑过渡状态
    private bool _isManualTransitioning;
    private EnvironmentState _manualFromState;
    private EnvironmentState _manualToState;
    private float _manualDuration;
    private float _manualElapsed;

    public SubSystemType SystemType => SubSystemType.Environment;
    public bool IsInitialized => _isInitialized;
    public bool IsScriptMode => _scriptRunner.IsScriptMode;
    public bool IsTransitioning => _scriptRunner.IsTransitioning || _isManualTransitioning;
    public int RemainingScriptSteps => _scriptRunner.RemainingStepCount;
    public int QueuedScriptSteps => _scriptRunner.QueuedStepCount;

    public event Action<EnvironmentState> OnEnvironmentChanged;
    public event Action<int> OnScriptStepStarted;
    public event Action<int, bool> OnScriptStepFinished;


    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        _scriptRunner.OnStepStarted += HandleRunnerStepStarted;
        _scriptRunner.OnStepFinished += HandleRunnerStepFinished;

        InitializeSystem();
        TryRegisterToMainSystem();
    }


    private void Start()
    {
        TryRegisterToMainSystem();

        if (autoBuildThermalModelOnStart)
        {
            RebuildThermalTopology();
            RefreshIndoorThermalField();
            PrecomputeGlobalOnlyRoomTables();
        }

        if (autoBindUIDataSource)
        {
            TryAttachUIBridge();
        }
    }


    private void Update()
    {
        if (!_isInitialized)
        {
            return;
        }

        float dt = Time.deltaTime;

        if (_scriptRunner.IsScriptMode && _scriptRunner.IsTransitioning)
        {
            float defaultDur = GetDefaultTransitionDuration();
            if (_scriptRunner.Tick(dt, defaultDur, out EnvironmentState scriptUpdatedState) && scriptUpdatedState != null)
            {
                ApplyStateInternal(scriptUpdatedState, true);
            }

            return;
        }

        if (_isManualTransitioning)
        {
            _manualElapsed += dt;
            float normalized = _manualDuration <= MIN_TRANSITION_DURATION
                ? 1f
                : Mathf.Clamp01(_manualElapsed / _manualDuration);
            float smoothT = normalized * normalized * (3f - 2f * normalized);

            EnvironmentState blended = EnvironmentState.Lerp(_manualFromState, _manualToState, smoothT);
            if (normalized >= 1f)
            {
                blended = _manualToState.Clone();
                _isManualTransitioning = false;
            }

            ApplyStateInternal(blended, true);
        }
    }


    private void OnDestroy()
    {
        _scriptRunner.OnStepStarted -= HandleRunnerStepStarted;
        _scriptRunner.OnStepFinished -= HandleRunnerStepFinished;

        if (_isRegisteredToMainSystem && MainSystem.Instance != null)
        {
            MainSystem.Instance.UnregisterSubSystem(this);
            _isRegisteredToMainSystem = false;
        }

        if (Instance == this)
        {
            Instance = null;
        }
    }


    // ================= ISubSystem 生命周期接口 =================


    public void ResetToDefault(SystemState newState)
    {
        if (_scriptRunner.IsScriptMode)
        {
            ExitScript();
            return;
        }

        CancelManualTransition();
        EnvironmentState defaultState = GetDefaultState();
        ApplyStateInternal(defaultState, true);
        RefreshIndoorThermalField();
    }


    public void OnSystemStateChange(SystemState newState)
    {
        // 从演示模式切回总览/漫游时，自动退出演示脚本并恢复原状态，防止脏数据残留
        if (_lastSystemState == SystemState.Demostrate && newState != SystemState.Demostrate && _scriptRunner.IsScriptMode)
        {
            ExitScript();
        }

        _lastSystemState = newState;
    }


    // ================= 初始化与环境对象可用性检查 =================


    public void InitializeSystem()
    {
        if (environmentConfig == null)
        {
            environmentConfig = EnvironmentConfig.CreateRuntimeDefault();
            Debug.LogWarning("[EnvironmentSystem] 未指定 EnvironmentConfig，已自动创建运行时默认配置。");
        }
        else
        {
            stepOverlapPolicy = environmentConfig.defaultOverlapPolicy;
        }

        _environmentObjects.Clear();
        _environmentRoot = ResolveEnvironmentRoot(environmentConfig.environmentRootName);
        _currentState = GetDefaultState();

        if (environmentConfig.entries != null)
        {
            for (int i = 0; i < environmentConfig.entries.Count; i++)
            {
                EnvironmentObjectConfigEntry entry = environmentConfig.entries[i];
                if (entry == null || !entry.IsConfiguredValid())
                {
                    continue;
                }

                BindConfiguredObject(entry);
            }
        }

        if (_buildingProvider == null)
        {
            _buildingProvider = new DefaultSceneBuildingThermalProvider(
                environmentConfig.defaultExteriorWallInsulation,
                environmentConfig.defaultInteriorWallInsulation
            );
        }

        if (_heatSourceProvider == null)
        {
            _heatSourceProvider = new DefaultInteractHeatSourceProvider();
        }

        _isInitialized = true;
        ApplyStateInternal(_currentState, false);
    }


    /// <summary>
    /// 检查指定环境对象在当前配置中是否可用。
    /// 依据需求说明：若环境对象对应 ID 在配置文件中不为 NULL 且已成功绑定，则认为始终可用。
    /// </summary>
    public bool IsObjectAvailable(EnvironmentObjectID objectID)
    {
        return _environmentObjects.TryGetValue(objectID, out EnvironmentObjectBase obj)
            && obj != null
            && obj.IsAvailable;
    }


    public bool IsObjectAvailable(string objectIdString)
    {
        if (!EnvironmentObjectIDUtility.TryParseId(objectIdString, out EnvironmentObjectID parsed))
        {
            return false;
        }

        return IsObjectAvailable(parsed);
    }


    public T GetEnvironmentObject<T>(EnvironmentObjectID objectID) where T : EnvironmentObjectBase
    {
        if (!IsObjectAvailable(objectID))
        {
            return null;
        }

        return _environmentObjects[objectID] as T;
    }


    public Dictionary<string, float> GetObjectValues(EnvironmentObjectID objectID)
    {
        if (!CheckObjectAvailableOrWarn(objectID, nameof(GetObjectValues)))
        {
            return null;
        }

        return _environmentObjects[objectID].GetValues();
    }


    // ================= 架构约定对外总接口 =================


    public void SetEnvironment(EnvironmentState targetState, float transitionDuration = 0f)
    {
        if (targetState == null)
        {
            return;
        }

        EnvironmentState safeTarget = targetState.Clone();

        if (transitionDuration > MIN_TRANSITION_DURATION)
        {
            StartManualTransition(safeTarget, transitionDuration);
        }
        else
        {
            CancelManualTransition();
            ApplyStateInternal(safeTarget, true);
        }
    }


    public EnvironmentState GetEnvironment()
    {
        return CaptureLiveState();
    }


    public bool SetProperty(EnvironmentObjectID objectID, EnvironmentPropertyType property, float value, float transitionDuration = 0f)
    {
        if (!CheckObjectAvailableOrWarn(objectID, nameof(SetProperty)))
        {
            return false;
        }

        if (!EnvironmentObjectIDUtility.IsPropertyValidForObject(objectID, property))
        {
            Debug.LogWarning($"[EnvironmentSystem] 环境对象 {objectID} 不支持属性 {property}。");
            return false;
        }

        EnvironmentState target = CaptureTargetBaseState();
        EnvironmentScriptRunner.ApplyPropertyToState(target, objectID, property, value);

        if (transitionDuration > MIN_TRANSITION_DURATION)
        {
            StartManualTransition(target, transitionDuration);
        }
        else
        {
            CancelManualTransition();
            ApplyStateInternal(target, true);
        }

        return true;
    }


    public bool TryGetProperty(EnvironmentObjectID objectID, EnvironmentPropertyType property, out float value)
    {
        value = 0f;
        if (!CheckObjectAvailableOrWarn(objectID, nameof(TryGetProperty)))
        {
            return false;
        }

        if (property == EnvironmentPropertyType.TimeOfDay && objectID == EnvironmentObjectID.DirectionalLight)
        {
            value = _currentState != null ? _currentState.timeOfDay : EnvironmentState.DEFAULT_TIME_OF_DAY;
            return true;
        }

        return _environmentObjects[objectID].TryGetProperty(property, out value);
    }


    // ================= DirectionalLight 专用便捷接口 =================


    public bool SetDirectionalLight(float azimuth, float elevation, float intensity, float transitionDuration = 0f)
    {
        if (!CheckObjectAvailableOrWarn(EnvironmentObjectID.DirectionalLight, nameof(SetDirectionalLight)))
        {
            return false;
        }

        EnvironmentState target = CaptureTargetBaseState();
        target.directionalLight.azimuth = Mathf.Repeat(azimuth, 360f);
        target.directionalLight.elevation = Mathf.Clamp(elevation, DirectionalLightObject.MIN_ELEVATION, DirectionalLightObject.MAX_ELEVATION);
        target.directionalLight.intensity = Mathf.Clamp(intensity, 0f, DirectionalLightObject.MAX_INTENSITY);
        if (target.directionalLight.useAutoColorTemperature)
        {
            target.directionalLight.lightColor = DirectionalLightObject.EvaluateColorByElevation(target.directionalLight.elevation);
        }

        SetEnvironment(target, transitionDuration);
        return true;
    }


    public bool SetSunAzimuth(float azimuth, float transitionDuration = 0f)
    {
        return SetProperty(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightAzimuth, azimuth, transitionDuration);
    }


    public float GetSunAzimuth()
    {
        return TryGetProperty(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightAzimuth, out float v) ? v : 0f;
    }


    public bool SetSunElevation(float elevation, float transitionDuration = 0f)
    {
        return SetProperty(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightElevation, elevation, transitionDuration);
    }


    public float GetSunElevation()
    {
        return TryGetProperty(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightElevation, out float v) ? v : 0f;
    }


    public bool SetSunIntensity(float intensity, float transitionDuration = 0f)
    {
        return SetProperty(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightIntensity, intensity, transitionDuration);
    }


    public float GetSunIntensity()
    {
        return TryGetProperty(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightIntensity, out float v) ? v : 0f;
    }


    public bool SetSunshineDirection(Vector3 direction, float transitionDuration = 0f)
    {
        if (!CheckObjectAvailableOrWarn(EnvironmentObjectID.DirectionalLight, nameof(SetSunshineDirection)))
        {
            return false;
        }

        if (direction.sqrMagnitude < 0.0001f)
        {
            return false;
        }

        Vector3 toSun = (-direction).normalized;
        float elev = Mathf.Asin(Mathf.Clamp(toSun.y, -1f, 1f)) * Mathf.Rad2Deg;
        float azim = Mathf.Repeat(Mathf.Atan2(toSun.x, toSun.z) * Mathf.Rad2Deg, 360f);
        return SetDirectionalLight(azim, elev, GetSunIntensity(), transitionDuration);
    }


    public Vector3 GetSunshineDirection()
    {
        DirectionalLightObject lightObj = GetEnvironmentObject<DirectionalLightObject>(EnvironmentObjectID.DirectionalLight);
        return lightObj != null ? lightObj.GetSunshineDirection() : Vector3.down;
    }


    public bool SetTimeOfDay(float hourOfDay, float transitionDuration = 0f)
    {
        return SetProperty(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.TimeOfDay, hourOfDay, transitionDuration);
    }


    public float GetTimeOfDay()
    {
        return _currentState != null ? _currentState.timeOfDay : EnvironmentState.DEFAULT_TIME_OF_DAY;
    }


    // ================= Weather 专用便捷接口 =================


    public bool SetGlobalTemperature(float temperatureCelsius, float transitionDuration = 0f)
    {
        return SetProperty(EnvironmentObjectID.Weather, EnvironmentPropertyType.GlobalTemperature, temperatureCelsius, transitionDuration);
    }


    public float GetGlobalTemperature()
    {
        return TryGetProperty(EnvironmentObjectID.Weather, EnvironmentPropertyType.GlobalTemperature, out float v)
            ? v
            : WeatherState.DEFAULT_GLOBAL_TEMPERATURE;
    }


    public bool SetWind(float windSpeed, Vector3 windDirection, float transitionDuration = 0f)
    {
        if (!CheckObjectAvailableOrWarn(EnvironmentObjectID.Weather, nameof(SetWind)))
        {
            return false;
        }

        EnvironmentState target = CaptureTargetBaseState();
        target.weather.windSpeed = Mathf.Clamp(windSpeed, 0f, WeatherObject.MAX_WIND_SPEED);
        if (windDirection.sqrMagnitude > 0.0001f)
        {
            target.weather.windDirection = windDirection.normalized;
        }

        SetEnvironment(target, transitionDuration);
        return true;
    }


    public float GetWindSpeed()
    {
        return TryGetProperty(EnvironmentObjectID.Weather, EnvironmentPropertyType.WindSpeed, out float v) ? v : 0f;
    }


    public Vector3 GetWindDirection()
    {
        WeatherObject weatherObj = GetEnvironmentObject<WeatherObject>(EnvironmentObjectID.Weather);
        return weatherObj != null ? weatherObj.GetWindDirection() : Vector3.right;
    }


    public bool SetHumidity(float humidityPercent, float transitionDuration = 0f)
    {
        return SetProperty(EnvironmentObjectID.Weather, EnvironmentPropertyType.Humidity, humidityPercent, transitionDuration);
    }


    public float GetHumidity()
    {
        return TryGetProperty(EnvironmentObjectID.Weather, EnvironmentPropertyType.Humidity, out float v) ? v : 0f;
    }


    public bool SetAmbientNoise(float noiseDb, float transitionDuration = 0f)
    {
        return SetProperty(EnvironmentObjectID.Weather, EnvironmentPropertyType.AmbientNoiseDb, noiseDb, transitionDuration);
    }


    public float GetAmbientNoise()
    {
        return TryGetProperty(EnvironmentObjectID.Weather, EnvironmentPropertyType.AmbientNoiseDb, out float v) ? v : 0f;
    }


    public bool SetPM25(float pm25Value, float transitionDuration = 0f)
    {
        return SetProperty(EnvironmentObjectID.Weather, EnvironmentPropertyType.PM25, pm25Value, transitionDuration);
    }


    public float GetPM25()
    {
        return TryGetProperty(EnvironmentObjectID.Weather, EnvironmentPropertyType.PM25, out float v) ? v : 0f;
    }


    public bool SetAirQuality(float aqiValue, float transitionDuration = 0f)
    {
        return SetProperty(EnvironmentObjectID.Weather, EnvironmentPropertyType.AQI, aqiValue, transitionDuration);
    }


    public float GetAirQuality()
    {
        return TryGetProperty(EnvironmentObjectID.Weather, EnvironmentPropertyType.AQI, out float v) ? v : 0f;
    }


    public bool SetRainfall(float rainfallMmPerHour, float transitionDuration = 0f)
    {
        return SetProperty(EnvironmentObjectID.Weather, EnvironmentPropertyType.Rainfall, rainfallMmPerHour, transitionDuration);
    }


    public float GetRainfall()
    {
        return TryGetProperty(EnvironmentObjectID.Weather, EnvironmentPropertyType.Rainfall, out float v) ? v : 0f;
    }


    public bool SetCloudiness(float cloudiness01, float transitionDuration = 0f)
    {
        return SetProperty(EnvironmentObjectID.Weather, EnvironmentPropertyType.Cloudiness, cloudiness01, transitionDuration);
    }


    public float GetCloudiness()
    {
        return TryGetProperty(EnvironmentObjectID.Weather, EnvironmentPropertyType.Cloudiness, out float v) ? v : 0f;
    }


    // ================= 天气效果独立叠加开关与一键晴朗复位 =================


    public bool IsRaining => GetRainfall() > 0.1f;
    public bool IsHazy => GetPM25() >= 75f;
    public bool IsWindy => GetWindSpeed() >= 8f;


    /// <summary>
    /// 独立开关降雨效果，不影响雾霾（PM2.5）、风速、气温等其他已开启的天气状态，支持任意叠加。
    /// </summary>
    public bool SetRainEnabled(bool enabled, float intensityMmPerHour = 28f, float transitionDuration = 1.0f)
    {
        if (!CheckObjectAvailableOrWarn(EnvironmentObjectID.Weather, nameof(SetRainEnabled)))
        {
            return false;
        }

        EnvironmentState target = CaptureTargetBaseState();
        target.weather.rainfall = enabled ? Mathf.Clamp(intensityMmPerHour, 0.5f, WeatherObject.MAX_RAINFALL) : 0f;
        target.weather.humidity = enabled ? Mathf.Max(target.weather.humidity, 90f) : WeatherState.DEFAULT_HUMIDITY;
        target.weather.cloudiness = enabled ? Mathf.Max(target.weather.cloudiness, 0.85f) : 0.2f;
        target.weather.ambientNoiseDb = enabled ? Mathf.Max(target.weather.ambientNoiseDb, 64f) : WeatherState.DEFAULT_AMBIENT_NOISE_DB;

        if (IsObjectAvailable(EnvironmentObjectID.DirectionalLight) && target.directionalLight.elevation > 0f)
        {
            target.directionalLight.intensity = enabled ? 0.48f : DirectionalLightState.DEFAULT_INTENSITY;
        }

        SetEnvironment(target, transitionDuration);
        return true;
    }


    /// <summary>
    /// 独立开关雾霾（PM2.5）效果，不影响降雨、风速等其他已开启的天气状态，支持与下雨同时叠加。
    /// </summary>
    public bool SetHazeEnabled(bool enabled, float pm25Value = 220f, float transitionDuration = 1.0f)
    {
        if (!CheckObjectAvailableOrWarn(EnvironmentObjectID.Weather, nameof(SetHazeEnabled)))
        {
            return false;
        }

        float targetPm25 = enabled ? Mathf.Clamp(pm25Value, 75f, WeatherObject.MAX_PM25) : 20f;
        return SetPM25(targetPm25, transitionDuration);
    }


    /// <summary>
    /// 独立开关大风效果，不影响降雨、雾霾等其他天气状态。
    /// </summary>
    public bool SetStrongWindEnabled(bool enabled, float speedMetersPerSecond = 12f, float transitionDuration = 1.0f)
    {
        if (!CheckObjectAvailableOrWarn(EnvironmentObjectID.Weather, nameof(SetStrongWindEnabled)))
        {
            return false;
        }

        float targetSpeed = enabled ? Mathf.Clamp(speedMetersPerSecond, 8f, WeatherObject.MAX_WIND_SPEED) : WeatherState.DEFAULT_WIND_SPEED;
        return SetProperty(EnvironmentObjectID.Weather, EnvironmentPropertyType.WindSpeed, targetSpeed, transitionDuration);
    }


    /// <summary>
    /// 一键切换为晴朗天气：同时清空降雨、雾霾与大风并恢复舒适晴朗参数。
    /// </summary>
    public bool SetClearWeather(float transitionDuration = 1.2f)
    {
        if (!CheckObjectAvailableOrWarn(EnvironmentObjectID.Weather, nameof(SetClearWeather)))
        {
            return false;
        }

        EnvironmentState target = CaptureTargetBaseState();
        target.weather.globalTemperature = WeatherState.DEFAULT_GLOBAL_TEMPERATURE;
        target.weather.rainfall = 0f;
        target.weather.pm25 = 20f;
        target.weather.aqi = WeatherState.CalculateAqiFromPm25(20f);
        target.weather.windSpeed = WeatherState.DEFAULT_WIND_SPEED;
        target.weather.humidity = WeatherState.DEFAULT_HUMIDITY;
        target.weather.cloudiness = WeatherState.DEFAULT_CLOUDINESS;
        target.weather.ambientNoiseDb = WeatherState.DEFAULT_AMBIENT_NOISE_DB;

        if (IsObjectAvailable(EnvironmentObjectID.DirectionalLight) && target.directionalLight.elevation > 0f)
        {
            target.directionalLight.intensity = DirectionalLightState.DEFAULT_INTENSITY;
        }

        SetEnvironment(target, transitionDuration);
        return true;
    }


    // ================= 自定义天空颜色与世界各地风光天空主题 =================


    public bool SetCustomSkyColor(Color skyTint, float exposureMultiplier = 1.0f)
    {
        DirectionalLightObject lightObj = GetEnvironmentObject<DirectionalLightObject>(EnvironmentObjectID.DirectionalLight);
        if (lightObj == null)
        {
            return false;
        }

        lightObj.SetCustomSkyColor(skyTint, exposureMultiplier);
        ReapplyWeatherVisualOverlay();
        return true;
    }


    public bool ClearCustomSkyColor()
    {
        DirectionalLightObject lightObj = GetEnvironmentObject<DirectionalLightObject>(EnvironmentObjectID.DirectionalLight);
        if (lightObj == null)
        {
            return false;
        }

        lightObj.ClearCustomSkyColor();
        ReapplyWeatherVisualOverlay();
        return true;
    }


    public bool SetSkyRotation(float degrees)
    {
        DirectionalLightObject lightObj = GetEnvironmentObject<DirectionalLightObject>(EnvironmentObjectID.DirectionalLight);
        if (lightObj == null)
        {
            return false;
        }

        lightObj.SetSkyboxRotation(degrees);
        return true;
    }


    public bool SetAutoRotateSky(bool enabled, float speedDegPerSec = 1.8f)
    {
        DirectionalLightObject lightObj = GetEnvironmentObject<DirectionalLightObject>(EnvironmentObjectID.DirectionalLight);
        if (lightObj == null)
        {
            return false;
        }

        lightObj.SetAutoRotateSky(enabled, speedDegPerSec);
        return true;
    }


    /// <summary>
    /// 一键套用世界各地标志性天空配色主题（Santorini / KyotoSakura / IcelandAurora / SaharaGold / NordicViolet / Auto）。
    /// </summary>
    public bool ApplyWorldSkyTheme(string themeName)
    {
        if (string.IsNullOrWhiteSpace(themeName) || themeName == "Auto")
        {
            return ClearCustomSkyColor();
        }

        switch (themeName)
        {
            case "Santorini":
                return SetCustomSkyColor(new Color(0.32f, 0.62f, 0.98f, 0.5f), 1.25f);
            case "KyotoSakura":
                return SetCustomSkyColor(new Color(0.96f, 0.58f, 0.74f, 0.5f), 1.08f);
            case "IcelandAurora":
                return SetCustomSkyColor(new Color(0.20f, 0.78f, 0.62f, 0.5f), 0.78f);
            case "SaharaGold":
                return SetCustomSkyColor(new Color(0.95f, 0.68f, 0.30f, 0.5f), 1.15f);
            case "NordicViolet":
                return SetCustomSkyColor(new Color(0.58f, 0.42f, 0.90f, 0.5f), 0.92f);
            default:
                return false;
        }
    }


    private void ReapplyWeatherVisualOverlay()
    {
        WeatherObject weatherObj = GetEnvironmentObject<WeatherObject>(EnvironmentObjectID.Weather);
        if (weatherObj != null)
        {
            weatherObj.ApplyState(weatherObj.CaptureState());
        }
    }


    // ================= 脚本化分步演示接口（对齐角色系统与特效系统） =================


    public bool LoadScript(EnvironmentScript script, out string error)
    {
        return _scriptRunner.LoadScript(script, IsObjectAvailable, out error);
    }


    public bool LoadScriptAsset(EnvironmentScriptAsset asset, out string error)
    {
        if (asset == null)
        {
            error = "EnvironmentScriptAsset 为空。";
            return false;
        }

        return LoadScript(asset.script, out error);
    }


    public bool InitAsScript(out string error)
    {
        CancelManualTransition();
        EnvironmentState liveState = CaptureLiveState();
        EnvironmentState defaultState = GetDefaultState();

        if (!_scriptRunner.InitAsScript(liveState, defaultState, out EnvironmentState initializedState, out error))
        {
            return false;
        }

        ApplyStateInternal(initializedState, true);
        return true;
    }


    public bool PerformScript()
    {
        EnvironmentState liveState = CaptureLiveState();
        bool accepted = _scriptRunner.PerformScript(
            liveState,
            stepOverlapPolicy,
            GetDefaultTransitionDuration(),
            out EnvironmentState immediateState
        );

        if (accepted)
        {
            CancelManualTransition();
            if (immediateState != null)
            {
                ApplyStateInternal(immediateState, true);
            }
        }

        return accepted;
    }


    public void ExitScript()
    {
        if (_scriptRunner.ExitScript(out EnvironmentState restoredState) && restoredState != null)
        {
            CancelManualTransition();
            ApplyStateInternal(restoredState, true);
        }
    }


    public void StopScriptDemo()
    {
        ExitScript();
    }


    // ================= 室内环境数据（温度场）计算接口 =================


    public void SetBuildingThermalProvider(IBuildingThermalProvider provider)
    {
        if (provider == null)
        {
            return;
        }

        _buildingProvider = provider;
        RebuildThermalTopology();
        RefreshIndoorThermalField();
    }


    public void SetHeatSourceProvider(IHeatSourceProvider provider)
    {
        if (provider == null)
        {
            return;
        }

        _heatSourceProvider = provider;
        RefreshIndoorThermalField();
    }


    public void SetWallInsulationFactor(string wallId, float insulationFactor)
    {
        if (_buildingProvider != null)
        {
            _buildingProvider.SetWallInsulationFactor(wallId, insulationFactor);
            RebuildThermalTopology();
            RefreshIndoorThermalField();
        }
    }


    public void RebuildThermalTopology()
    {
        if (_buildingProvider == null)
        {
            return;
        }

        List<WallThermalSegment> walls = _buildingProvider.GetWallSegments();
        Bounds floorBounds = _buildingProvider.GetHouseFloorBounds();
        Dictionary<string, Vector3> anchors = _buildingProvider.GetNamedRoomAnchors();
        float gridRes = environmentConfig != null ? environmentConfig.scanlineGridResolution : EnvironmentConfig.DEFAULT_GRID_RESOLUTION;

        _temperatureCalculator.BuildTopology(walls, floorBounds, anchors, gridRes);
    }


    public void RefreshIndoorThermalField()
    {
        if (!_temperatureCalculator.IsBuilt)
        {
            RebuildThermalTopology();
        }

        float globalTemp = GetGlobalTemperature();
        float windSpeed = GetWindSpeed();
        float cloudiness = GetCloudiness();

        DirectionalLightObject lightObj = GetEnvironmentObject<DirectionalLightObject>(EnvironmentObjectID.DirectionalLight);
        float solarIrradiance = lightObj != null ? lightObj.GetSolarIrradianceFactor() : 0f;
        Vector3 dirToSun = lightObj != null ? lightObj.GetDirectionToSun() : Vector3.up;

        List<LocalHeatSource> localSources = _heatSourceProvider != null
            ? _heatSourceProvider.GetLocalHeatSources()
            : new List<LocalHeatSource>();

        _temperatureCalculator.UpdateThermalField(
            globalTemp,
            solarIrradiance,
            dirToSun,
            windSpeed,
            cloudiness,
            localSources
        );
    }


    public float GetPointTemperature(Vector3 worldPoint, bool refreshField = true)
    {
        if (refreshField)
        {
            RefreshIndoorThermalField();
        }

        return _temperatureCalculator.GetPointTemperature(worldPoint);
    }


    public bool TryGetRoomTemperature(string roomName, out float temperature, bool refreshField = true)
    {
        if (refreshField)
        {
            RefreshIndoorThermalField();
        }

        return _temperatureCalculator.TryGetRoomMeanTemperature(roomName, out temperature);
    }


    public TemperatureRegionTable GetRegionTemperatures(Vector3 minCorner, Vector3 maxCorner, float precision = 0.5f, bool refreshField = true)
    {
        if (refreshField)
        {
            RefreshIndoorThermalField();
        }

        return _temperatureCalculator.GetRegionTemperatures(minCorner, maxCorner, precision);
    }


    public TemperatureRegionTable GetRoomTemperatureTable(string roomName, float precision = 0.5f, bool refreshField = true)
    {
        if (refreshField)
        {
            RefreshIndoorThermalField();
        }

        return _temperatureCalculator.GetRoomTemperatureTable(roomName, precision);
    }


    public void PrecomputeGlobalOnlyRoomTables(float samplingPrecision = 0.5f)
    {
        if (!_temperatureCalculator.IsBuilt)
        {
            RebuildThermalTopology();
        }

        float[] refTemps = environmentConfig != null && environmentConfig.precomputeGlobalTemperatures != null && environmentConfig.precomputeGlobalTemperatures.Length > 0
            ? environmentConfig.precomputeGlobalTemperatures
            : new float[] { 10f, 20f, 26f, 35f };

        DirectionalLightObject lightObj = GetEnvironmentObject<DirectionalLightObject>(EnvironmentObjectID.DirectionalLight);
        float refSolar = lightObj != null ? lightObj.GetSolarIrradianceFactor() : 0.8f;
        Vector3 refSunDir = lightObj != null ? lightObj.GetDirectionToSun() : Vector3.up;

        _temperatureCalculator.PrecomputeGlobalOnlyRoomTables(refTemps, refSolar, refSunDir, samplingPrecision);
    }


    public IReadOnlyList<RoomThermalRegion> GetRooms()
    {
        return _temperatureCalculator.Rooms;
    }


    public IReadOnlyList<WallThermalSegment> GetWalls()
    {
        return _temperatureCalculator.Walls;
    }


    public string FindRoomNameAt(Vector3 worldPoint)
    {
        return _temperatureCalculator.FindRoomName(worldPoint);
    }


    // ================= 内部辅助方法 =================


    private void TryRegisterToMainSystem()
    {
        if (_isRegisteredToMainSystem || MainSystem.Instance == null)
        {
            return;
        }

        if (MainSystem.Instance.GetSubSystem<EnvironmentSystem>(SubSystemType.Environment) == null)
        {
            MainSystem.Instance.RegisterSubSystem(this);
            _isRegisteredToMainSystem = true;
            _lastSystemState = MainSystem.Instance.GetCurrentState();
        }
    }


    private Transform ResolveEnvironmentRoot(string rootName)
    {
        string targetName = string.IsNullOrWhiteSpace(rootName)
            ? EnvironmentObjectIDUtility.ENVIRONMENT_ROOT_NAME
            : rootName;

        GameObject found = GameObject.Find(targetName);
        if (found != null)
        {
            return found.transform;
        }

        GameObject created = new GameObject(targetName);
        Debug.LogWarning($"[EnvironmentSystem] 场景中未找到 '{targetName}' 节点，已自动创建。");
        return created.transform;
    }


    private void BindConfiguredObject(EnvironmentObjectConfigEntry entry)
    {
        Transform child = FindChildRecursive(_environmentRoot, entry.objectName);

        if (child == null && entry.objectID == EnvironmentObjectID.Weather && autoCreateMissingWeatherObject)
        {
            GameObject weatherObj = new GameObject(entry.objectName);
            weatherObj.transform.SetParent(_environmentRoot, false);
            child = weatherObj.transform;
        }

        if (child == null)
        {
            Debug.LogWarning($"[EnvironmentSystem] 配置文件启用了 {entry.objectID}（目标对象名 '{entry.objectName}'），但在 '{_environmentRoot.name}' 下未找到对应子物体，该对象将保持不可用。");
            return;
        }

        EnvironmentObjectBase component = null;
        switch (entry.objectID)
        {
            case EnvironmentObjectID.DirectionalLight:
                DirectionalLightObject lightComp = child.GetComponent<DirectionalLightObject>();
                if (lightComp == null)
                {
                    lightComp = child.gameObject.AddComponent<DirectionalLightObject>();
                }

                component = lightComp;
                break;

            case EnvironmentObjectID.Weather:
                WeatherObject weatherComp = child.GetComponent<WeatherObject>();
                if (weatherComp == null)
                {
                    weatherComp = child.gameObject.AddComponent<WeatherObject>();
                }

                component = weatherComp;
                break;
        }

        if (component != null)
        {
            component.Initialize(GetDefaultState());
            _environmentObjects[entry.objectID] = component;
        }
    }


    private static Transform FindChildRecursive(Transform root, string targetName)
    {
        if (root == null || string.IsNullOrEmpty(targetName))
        {
            return null;
        }

        Transform direct = root.Find(targetName);
        if (direct != null)
        {
            return direct;
        }

        for (int i = 0; i < root.childCount; i++)
        {
            Transform child = root.GetChild(i);
            if (child.name == targetName)
            {
                return child;
            }

            Transform nested = FindChildRecursive(child, targetName);
            if (nested != null)
            {
                return nested;
            }
        }

        return null;
    }


    private EnvironmentState GetDefaultState()
    {
        if (environmentConfig != null && environmentConfig.defaultState != null)
        {
            return environmentConfig.defaultState.Clone();
        }

        return EnvironmentState.CreateDefault();
    }


    private float GetDefaultTransitionDuration()
    {
        return environmentConfig != null
            ? Mathf.Max(0f, environmentConfig.defaultTransitionDuration)
            : EnvironmentConfig.DEFAULT_TRANSITION_DURATION;
    }


    private EnvironmentState CaptureLiveState()
    {
        EnvironmentState snapshot = _currentState != null ? _currentState.Clone() : EnvironmentState.CreateDefault();

        DirectionalLightObject lightObj = GetEnvironmentObject<DirectionalLightObject>(EnvironmentObjectID.DirectionalLight);
        if (lightObj != null)
        {
            snapshot.directionalLight = lightObj.CaptureState();
        }

        WeatherObject weatherObj = GetEnvironmentObject<WeatherObject>(EnvironmentObjectID.Weather);
        if (weatherObj != null)
        {
            snapshot.weather = weatherObj.CaptureState();
        }

        return snapshot;
    }


    private void ApplyStateInternal(EnvironmentState state, bool notifyListeners)
    {
        if (state == null)
        {
            return;
        }

        _currentState = state.Clone();

        DirectionalLightObject lightObj = GetEnvironmentObject<DirectionalLightObject>(EnvironmentObjectID.DirectionalLight);
        if (lightObj != null && _currentState.directionalLight != null)
        {
            lightObj.ApplyState(_currentState.directionalLight);
        }

        WeatherObject weatherObj = GetEnvironmentObject<WeatherObject>(EnvironmentObjectID.Weather);
        if (weatherObj != null && _currentState.weather != null)
        {
            weatherObj.ApplyState(_currentState.weather);
        }

        if (notifyListeners)
        {
            OnEnvironmentChanged?.Invoke(_currentState.Clone());
        }
    }


    private EnvironmentState CaptureTargetBaseState()
    {
        if (_isManualTransitioning && _manualToState != null)
        {
            return _manualToState.Clone();
        }

        return CaptureLiveState();
    }


    private void StartManualTransition(EnvironmentState targetState, float duration)
    {
        _manualFromState = CaptureLiveState();
        _manualToState = targetState.Clone();
        _manualDuration = Mathf.Max(MIN_TRANSITION_DURATION, duration);
        _manualElapsed = 0f;
        _isManualTransitioning = true;
    }


    private void CancelManualTransition()
    {
        _isManualTransitioning = false;
        _manualElapsed = 0f;
    }


    private bool CheckObjectAvailableOrWarn(EnvironmentObjectID objectID, string callerName)
    {
        if (IsObjectAvailable(objectID))
        {
            return true;
        }

        Debug.LogWarning($"[EnvironmentSystem] 调用 {callerName} 失败：环境对象 {objectID} 在当前配置中不可用（NULL 或未绑定）。");
        return false;
    }


    private void TryAttachUIBridge()
    {
        EnvironmentUIBridge bridge = GetComponent<EnvironmentUIBridge>();
        if (bridge == null)
        {
            bridge = gameObject.AddComponent<EnvironmentUIBridge>();
        }

        bridge.BindNow();
    }


    private void HandleRunnerStepStarted(int stepIndex)
    {
        OnScriptStepStarted?.Invoke(stepIndex);
    }


    private void HandleRunnerStepFinished(int stepIndex, bool completed)
    {
        OnScriptStepFinished?.Invoke(stepIndex, completed);
    }
}
