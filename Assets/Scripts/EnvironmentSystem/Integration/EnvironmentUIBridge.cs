using GoodHouse.UI;
using UnityEngine;


/// <summary>
/// 环境系统与 UISystem（GoodHouse.UI.HouseUIManager）的非侵入式桥接组件。
/// 实现 IHouseDataSource，将环境系统的实时光照、气温、降雨和风速数据同步至 UI，并可选响应 UI 的演示按钮命令。
/// </summary>
public class EnvironmentUIBridge : MonoBehaviour, IHouseDataSource
{
    public const float ROOF_SOLAR_RATED_KW = 6.2f;
    public const float ROOF_CATCHMENT_AREA_M2 = 112f;

    [Header("桥接设置")]
    public bool handleUIDemoCommands = true;
    public float metricsRefreshInterval = 0.5f;

    private HouseUIManager _uiManager;
    private float _refreshTimer;
    private float _solarTodayKwh = 32.6f;
    private float _solarMonthKwh = 842.4f;
    private float _rainStoredTons = 8.4f;
    private float _rainTodayLiters = 268f;
    private float _rainReusePercent = 72f;
    private bool _isBound;


    private void Start()
    {
        BindNow();
    }


    private void Update()
    {
        if (!_isBound || _uiManager == null || EnvironmentSystem.Instance == null)
        {
            return;
        }

        float dt = Time.deltaTime;
        float solarKw = EstimateSolarPowerKw();
        float rainfall = EnvironmentSystem.Instance.GetRainfall();

        // 按实时仿真速率平滑累计今日发电量与雨水收集量
        _solarTodayKwh += solarKw * (dt / 3600f) * 60f;
        _solarMonthKwh += solarKw * (dt / 3600f) * 60f;

        if (rainfall > 0.05f)
        {
            float collectedLiters = rainfall * ROOF_CATCHMENT_AREA_M2 * (dt / 3600f) * 60f;
            _rainTodayLiters += collectedLiters;
            _rainStoredTons = Mathf.Min(25f, _rainStoredTons + collectedLiters * 0.001f);
        }

        _refreshTimer += dt;
        if (_refreshTimer >= metricsRefreshInterval)
        {
            _refreshTimer = 0f;
            _uiManager.RefreshMetrics();
        }
    }


    private void OnDestroy()
    {
        if (_uiManager != null)
        {
            _uiManager.CommandRequested -= HandleUICommand;
        }
    }


    public void BindNow()
    {
        if (_isBound)
        {
            return;
        }

        _uiManager = FindObjectOfType<HouseUIManager>();
        if (_uiManager == null)
        {
            return;
        }

        _uiManager.DataSource = this;
        _uiManager.CommandRequested += HandleUICommand;
        _isBound = true;
        _uiManager.RefreshMetrics();
    }


    public HouseMetrics GetMetrics()
    {
        EnvironmentSystem env = EnvironmentSystem.Instance;
        if (env == null)
        {
            return new HouseMetrics();
        }

        float hour = Mathf.Repeat(env.GetTimeOfDay(), 24f);
        int h = Mathf.FloorToInt(hour);
        int m = Mathf.FloorToInt((hour - h) * 60f);

        WeatherObject weatherObj = env.GetEnvironmentObject<WeatherObject>(EnvironmentObjectID.Weather);
        string weatherText = weatherObj != null ? weatherObj.GetWeatherSummaryText() : $"晴 · {env.GetGlobalTemperature():0.#}°C";

        return new HouseMetrics
        {
            time = $"{h:00}:{m:00}",
            weather = weatherText,
            solarPowerKw = EstimateSolarPowerKw(),
            solarTodayKwh = _solarTodayKwh,
            solarMonthKwh = _solarMonthKwh,
            rainStoredTons = _rainStoredTons,
            rainTodayLiters = _rainTodayLiters,
            rainReusePercent = _rainReusePercent
        };
    }


    private float EstimateSolarPowerKw()
    {
        EnvironmentSystem env = EnvironmentSystem.Instance;
        if (env == null)
        {
            return 0f;
        }

        DirectionalLightObject lightObj = env.GetEnvironmentObject<DirectionalLightObject>(EnvironmentObjectID.DirectionalLight);
        float irradiance = lightObj != null ? lightObj.GetSolarIrradianceFactor() : 0f;
        float cloudFactor = 1f - 0.65f * Mathf.Clamp01(env.GetCloudiness());
        float hazeFactor = 1f - 0.35f * Mathf.Clamp01(env.GetPM25() / 300f);

        return Mathf.Clamp(ROOF_SOLAR_RATED_KW * irradiance * cloudFactor * hazeFactor, 0f, ROOF_SOLAR_RATED_KW);
    }


    private void HandleUICommand(string command)
    {
        if (!handleUIDemoCommands || EnvironmentSystem.Instance == null)
        {
            return;
        }

        EnvironmentSystem env = EnvironmentSystem.Instance;
        switch (command)
        {
            case "solar_demo":
                if (env.IsScriptMode)
                {
                    env.ExitScript();
                }

                if (env.LoadScript(EnvironmentScript.CreateSolarCycleDemoScript(), out _) && env.InitAsScript(out _))
                {
                    env.PerformScript();
                    env.PerformScript();
                    env.PerformScript();
                }

                break;

            case "rain_demo":
                if (env.IsScriptMode)
                {
                    env.ExitScript();
                }

                if (env.LoadScript(EnvironmentScript.CreateRainDemoScript(), out _) && env.InitAsScript(out _))
                {
                    env.PerformScript();
                    env.PerformScript();
                }

                break;

            case "enter_overview":
            case "enter_roam":
                if (env.IsScriptMode)
                {
                    env.ExitScript();
                }

                break;
        }
    }
}
