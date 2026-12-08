using System;
using UnityEngine;


/// <summary>
/// 方向光环境对象的完整状态快照。
/// </summary>
[Serializable]
public class DirectionalLightState
{
    public const float DEFAULT_AZIMUTH = 150f;
    public const float DEFAULT_ELEVATION = 42f;
    public const float DEFAULT_INTENSITY = 1.2f;

    [Tooltip("太阳方位角（度）：0=北，90=东，180=南，270=西")]
    public float azimuth = DEFAULT_AZIMUTH;

    [Tooltip("太阳仰角/高度角（度）：-90~90，0为地平线，90为天顶")]
    public float elevation = DEFAULT_ELEVATION;

    [Tooltip("光照强度")]
    public float intensity = DEFAULT_INTENSITY;

    [Tooltip("光照颜色（当 useAutoColorTemperature 为 false 时直接生效）")]
    public Color lightColor = new Color(1f, 0.95686275f, 0.8392157f, 1f);

    [Tooltip("是否根据太阳仰角自动混合晨昏/正午/夜晚色温")]
    public bool useAutoColorTemperature = true;


    public DirectionalLightState Clone()
    {
        return new DirectionalLightState
        {
            azimuth = azimuth,
            elevation = elevation,
            intensity = intensity,
            lightColor = lightColor,
            useAutoColorTemperature = useAutoColorTemperature
        };
    }


    public Vector3 GetSunshineDirection()
    {
        float elevRad = elevation * Mathf.Deg2Rad;
        float azimRad = azimuth * Mathf.Deg2Rad;
        float cosElev = Mathf.Cos(elevRad);

        // 太阳所在方向（指向太阳）
        Vector3 toSun = new Vector3(
            Mathf.Sin(azimRad) * cosElev,
            Mathf.Sin(elevRad),
            Mathf.Cos(azimRad) * cosElev
        );

        // 光线照射方向（从太阳射向地面）
        return (-toSun).normalized;
    }


    public static DirectionalLightState Lerp(DirectionalLightState from, DirectionalLightState to, float t)
    {
        float clampedT = Mathf.Clamp01(t);
        float deltaAzimuth = Mathf.DeltaAngle(from.azimuth, to.azimuth);

        return new DirectionalLightState
        {
            azimuth = Mathf.Repeat(from.azimuth + deltaAzimuth * clampedT, 360f),
            elevation = Mathf.Lerp(from.elevation, to.elevation, clampedT),
            intensity = Mathf.Lerp(from.intensity, to.intensity, clampedT),
            lightColor = Color.Lerp(from.lightColor, to.lightColor, clampedT),
            useAutoColorTemperature = clampedT < 0.5f ? from.useAutoColorTemperature : to.useAutoColorTemperature
        };
    }
}


/// <summary>
/// 天气环境对象的完整状态快照。
/// </summary>
[Serializable]
public class WeatherState
{
    public const float DEFAULT_GLOBAL_TEMPERATURE = 26f;
    public const float DEFAULT_WIND_SPEED = 2.5f;
    public const float DEFAULT_HUMIDITY = 55f;
    public const float DEFAULT_AMBIENT_NOISE_DB = 42f;
    public const float DEFAULT_PM25 = 25f;
    public const float DEFAULT_AQI = 36f;
    public const float DEFAULT_RAINFALL = 0f;
    public const float DEFAULT_CLOUDINESS = 0.15f;

    [Tooltip("全局室外气温（摄氏度）")]
    public float globalTemperature = DEFAULT_GLOBAL_TEMPERATURE;

    [Tooltip("风速/风力（m/s）")]
    public float windSpeed = DEFAULT_WIND_SPEED;

    [Tooltip("风向向量（水平 XZ 平面为主）")]
    public Vector3 windDirection = new Vector3(1f, 0f, 0f);

    [Tooltip("相对湿度（0~100%）")]
    public float humidity = DEFAULT_HUMIDITY;

    [Tooltip("环境噪声强度（分贝 dB）")]
    public float ambientNoiseDb = DEFAULT_AMBIENT_NOISE_DB;

    [Tooltip("PM2.5 浓度（ug/m^3）")]
    public float pm25 = DEFAULT_PM25;

    [Tooltip("空气质量指数 AQI（0~500）")]
    public float aqi = DEFAULT_AQI;

    [Tooltip("降水量/降雨强度（mm/h）")]
    public float rainfall = DEFAULT_RAINFALL;

    [Tooltip("云量（0~1）")]
    public float cloudiness = DEFAULT_CLOUDINESS;


    public WeatherState Clone()
    {
        return new WeatherState
        {
            globalTemperature = globalTemperature,
            windSpeed = windSpeed,
            windDirection = windDirection,
            humidity = humidity,
            ambientNoiseDb = ambientNoiseDb,
            pm25 = pm25,
            aqi = aqi,
            rainfall = rainfall,
            cloudiness = cloudiness
        };
    }


    public static float CalculateAqiFromPm25(float pm25Value)
    {
        float c = Mathf.Max(0f, pm25Value);

        // 依据中国环境空气质量指数技术规定 HJ 633-2012 分段线性换算
        if (c <= 35f) return Mathf.Lerp(0f, 50f, c / 35f);
        if (c <= 75f) return Mathf.Lerp(50f, 100f, (c - 35f) / 40f);
        if (c <= 115f) return Mathf.Lerp(100f, 150f, (c - 75f) / 40f);
        if (c <= 150f) return Mathf.Lerp(150f, 200f, (c - 115f) / 35f);
        if (c <= 250f) return Mathf.Lerp(200f, 300f, (c - 150f) / 100f);
        if (c <= 350f) return Mathf.Lerp(300f, 400f, (c - 250f) / 100f);
        if (c <= 500f) return Mathf.Lerp(400f, 500f, (c - 350f) / 150f);
        return 500f;
    }


    public static WeatherState Lerp(WeatherState from, WeatherState to, float t)
    {
        float clampedT = Mathf.Clamp01(t);
        Vector3 dir = Vector3.Lerp(from.windDirection, to.windDirection, clampedT);
        if (dir.sqrMagnitude < 0.0001f)
        {
            dir = Vector3.right;
        }

        return new WeatherState
        {
            globalTemperature = Mathf.Lerp(from.globalTemperature, to.globalTemperature, clampedT),
            windSpeed = Mathf.Lerp(from.windSpeed, to.windSpeed, clampedT),
            windDirection = dir.normalized,
            humidity = Mathf.Lerp(from.humidity, to.humidity, clampedT),
            ambientNoiseDb = Mathf.Lerp(from.ambientNoiseDb, to.ambientNoiseDb, clampedT),
            pm25 = Mathf.Lerp(from.pm25, to.pm25, clampedT),
            aqi = Mathf.Lerp(from.aqi, to.aqi, clampedT),
            rainfall = Mathf.Lerp(from.rainfall, to.rainfall, clampedT),
            cloudiness = Mathf.Lerp(from.cloudiness, to.cloudiness, clampedT)
        };
    }
}


/// <summary>
/// 环境系统总状态对象，对应项目数据结构速查中的 EnvironmentState。
/// 包含时间、方向光、天气（气温、风力、湿度、噪声、PM2.5/空气质量、降雨、云量）等信息。
/// </summary>
[Serializable]
public class EnvironmentState
{
    public const float DEFAULT_TIME_OF_DAY = 13.5f;

    [Tooltip("当前模拟时间（0~24 小时）")]
    public float timeOfDay = DEFAULT_TIME_OF_DAY;

    public DirectionalLightState directionalLight = new DirectionalLightState();
    public WeatherState weather = new WeatherState();


    public EnvironmentState Clone()
    {
        return new EnvironmentState
        {
            timeOfDay = timeOfDay,
            directionalLight = directionalLight != null ? directionalLight.Clone() : new DirectionalLightState(),
            weather = weather != null ? weather.Clone() : new WeatherState()
        };
    }


    public static EnvironmentState CreateDefault()
    {
        return new EnvironmentState
        {
            timeOfDay = DEFAULT_TIME_OF_DAY,
            directionalLight = new DirectionalLightState(),
            weather = new WeatherState()
        };
    }


    public static EnvironmentState Lerp(EnvironmentState from, EnvironmentState to, float t)
    {
        float clampedT = Mathf.Clamp01(t);
        return new EnvironmentState
        {
            timeOfDay = Mathf.Lerp(from.timeOfDay, to.timeOfDay, clampedT),
            directionalLight = DirectionalLightState.Lerp(from.directionalLight, to.directionalLight, clampedT),
            weather = WeatherState.Lerp(from.weather, to.weather, clampedT)
        };
    }
}
