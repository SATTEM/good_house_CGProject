using System.Collections.Generic;
using UnityEngine;


/// <summary>
/// 方向光环境对象（ID: DirectionalLight），用于模拟太阳光的方位、仰角、方向向量与光照强度。
/// 挂载于场景中 Environment/DirectionalLight 节点上。
/// </summary>
public class DirectionalLightObject : EnvironmentObjectBase
{
    public const float MIN_ELEVATION = -90f;
    public const float MAX_ELEVATION = 90f;
    public const float MAX_INTENSITY = 8f;

    [Header("组件与视觉联动设置")]
    public UnityEngine.Light targetLight;
    public bool syncAmbientAndSkybox = true;

    [Header("当前运行状态（只读查看或调试）")]
    public float azimuth = DirectionalLightState.DEFAULT_AZIMUTH;
    public float elevation = DirectionalLightState.DEFAULT_ELEVATION;
    public float intensity = DirectionalLightState.DEFAULT_INTENSITY;
    public Vector3 sunshineDirection = Vector3.down;
    public Color lightColor = new Color(1f, 0.95686275f, 0.8392157f, 1f);
    public bool useAutoColorTemperature = true;

    [Header("自定义天空配色与流动（创意扩展）")]
    public bool useCustomSkyTint = false;
    public Color customSkyTint = new Color(0.55f, 0.72f, 0.96f, 0.5f);
    [Range(0.2f, 2.2f)]
    public float customSkyExposure = 1.0f;
    [Range(0f, 360f)]
    public float skyboxRotation = 0f;
    public bool autoRotateSky = false;
    public float skyRotateSpeed = 1.8f;

    private float _baseSkyboxExposure = 1f;
    private float _baseSkyboxRotation = 0f;
    private Color _baseSkyboxTint = new Color(0.5f, 0.5f, 0.5f, 0.5f);
    private Color _currentTimeSkyboxTint = new Color(0.5f, 0.5f, 0.5f, 0.5f);
    private bool _hasCapturedSkyboxDefaults;

    public override EnvironmentObjectID ObjectID => EnvironmentObjectID.DirectionalLight;
    public Color CurrentTimeSkyboxTint => _currentTimeSkyboxTint;


    private void Awake()
    {
        EnsureLightComponent();
        CaptureSkyboxDefaults();
    }


    private void Update()
    {
        if (autoRotateSky && syncAmbientAndSkybox)
        {
            skyboxRotation = Mathf.Repeat(skyboxRotation + skyRotateSpeed * Time.deltaTime, 360f);
            if (RenderSettings.skybox != null && RenderSettings.skybox.HasProperty("_Rotation"))
            {
                RenderSettings.skybox.SetFloat("_Rotation", skyboxRotation);
            }
        }
    }


    private void OnDestroy()
    {
        RestoreSkyboxDefaults();
    }


    public override void Initialize(EnvironmentState defaultState)
    {
        EnsureLightComponent();
        CaptureSkyboxDefaults();
        base.Initialize(defaultState);
    }


    protected override void ApplyDefaultState()
    {
        DirectionalLightState state = _defaultState != null && _defaultState.directionalLight != null
            ? _defaultState.directionalLight
            : new DirectionalLightState();
        ApplyState(state);
    }


    public void ApplyState(DirectionalLightState state)
    {
        if (state == null)
        {
            return;
        }

        azimuth = Mathf.Repeat(state.azimuth, 360f);
        elevation = Mathf.Clamp(state.elevation, MIN_ELEVATION, MAX_ELEVATION);
        intensity = Mathf.Clamp(state.intensity, 0f, MAX_INTENSITY);
        lightColor = state.lightColor;
        useAutoColorTemperature = state.useAutoColorTemperature;
        SyncTransformAndLight();
    }


    public DirectionalLightState CaptureState()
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


    public void SetAzimuth(float newAzimuth)
    {
        azimuth = Mathf.Repeat(newAzimuth, 360f);
        SyncTransformAndLight();
    }


    public float GetAzimuth()
    {
        return azimuth;
    }


    public void SetElevation(float newElevation)
    {
        elevation = Mathf.Clamp(newElevation, MIN_ELEVATION, MAX_ELEVATION);
        SyncTransformAndLight();
    }


    public float GetElevation()
    {
        return elevation;
    }


    public void SetIntensity(float newIntensity)
    {
        intensity = Mathf.Clamp(newIntensity, 0f, MAX_INTENSITY);
        SyncTransformAndLight();
    }


    public float GetIntensity()
    {
        return intensity;
    }


    public void SetColor(Color newColor, bool disableAutoColor = true)
    {
        lightColor = newColor;
        if (disableAutoColor)
        {
            useAutoColorTemperature = false;
        }

        SyncTransformAndLight();
    }


    public Color GetColor()
    {
        return lightColor;
    }


    public void SetOrientation(float newAzimuth, float newElevation, float newIntensity)
    {
        azimuth = Mathf.Repeat(newAzimuth, 360f);
        elevation = Mathf.Clamp(newElevation, MIN_ELEVATION, MAX_ELEVATION);
        intensity = Mathf.Clamp(newIntensity, 0f, MAX_INTENSITY);
        SyncTransformAndLight();
    }


    public void SetDirectionVector(Vector3 newSunshineDirection)
    {
        if (newSunshineDirection.sqrMagnitude < 0.0001f)
        {
            return;
        }

        Vector3 lightDir = newSunshineDirection.normalized;
        Vector3 toSun = -lightDir;
        elevation = Mathf.Asin(Mathf.Clamp(toSun.y, -1f, 1f)) * Mathf.Rad2Deg;
        azimuth = Mathf.Repeat(Mathf.Atan2(toSun.x, toSun.z) * Mathf.Rad2Deg, 360f);
        SyncTransformAndLight();
    }


    public Vector3 GetSunshineDirection()
    {
        return sunshineDirection;
    }


    public Vector3 GetDirectionToSun()
    {
        return (-sunshineDirection).normalized;
    }


    public void ApplyTimeOfDay(float hourOfDay)
    {
        float wrappedHour = Mathf.Repeat(hourOfDay, 24f);
        DirectionalLightState solarState = ComputeSolarStateForHour(wrappedHour);
        ApplyState(solarState);
    }


    public static DirectionalLightState ComputeSolarStateForHour(float hourOfDay)
    {
        float wrappedHour = Mathf.Repeat(hourOfDay, 24f);

        // 06:00 东方日出（azimuth=90, elevation=0），12:00 正南最高点（azimuth=180, elevation=68），18:00 西方日落（azimuth=270, elevation=0）
        float dayPhase = (wrappedHour - 6f) / 12f; // 0 at 6:00, 0.5 at 12:00, 1.0 at 18:00
        float computedElevation = Mathf.Sin(dayPhase * Mathf.PI) * 68f;
        float computedAzimuth = Mathf.Repeat(90f + dayPhase * 180f, 360f);

        float normalizedSun = Mathf.Clamp01(Mathf.Sin(dayPhase * Mathf.PI));
        float computedIntensity;
        if (computedElevation > 0f)
        {
            // 拉开时段对比度：清晨/黄昏保持适中暖光(~1.0~1.15)，正午高仰角显著增亮至 2.35 形成强烈晴空艳阳感
            computedIntensity = 0.88f + 1.47f * Mathf.Pow(normalizedSun, 1.35f);
        }
        else if (computedElevation > -6f)
        {
            computedIntensity = Mathf.Lerp(0.12f, 0.88f, (computedElevation + 6f) / 6f);
        }
        else
        {
            computedIntensity = 0.12f;
        }

        return new DirectionalLightState
        {
            azimuth = computedAzimuth,
            elevation = computedElevation,
            intensity = computedIntensity,
            lightColor = EvaluateColorByElevation(computedElevation, computedAzimuth),
            useAutoColorTemperature = true
        };
    }


    /// <summary>
    /// 返回归一化的太阳直射辐照因子（0~1.5+），供室内温度模型与光伏发电估算使用。
    /// </summary>
    public float GetSolarIrradianceFactor()
    {
        if (elevation <= 0f || intensity <= 0f)
        {
            return 0f;
        }

        float sinElev = Mathf.Sin(elevation * Mathf.Deg2Rad);
        return Mathf.Max(0f, sinElev * intensity);
    }


    public override Dictionary<string, float> GetValues()
    {
        return new Dictionary<string, float>
        {
            { "azimuth", azimuth },
            { "elevation", elevation },
            { "intensity", intensity },
            { "directionX", sunshineDirection.x },
            { "directionY", sunshineDirection.y },
            { "directionZ", sunshineDirection.z },
            { "solarIrradiance", GetSolarIrradianceFactor() }
        };
    }


    public override bool TryGetProperty(EnvironmentPropertyType property, out float value)
    {
        switch (property)
        {
            case EnvironmentPropertyType.LightAzimuth:
                value = azimuth;
                return true;
            case EnvironmentPropertyType.LightElevation:
                value = elevation;
                return true;
            case EnvironmentPropertyType.LightIntensity:
                value = intensity;
                return true;
            case EnvironmentPropertyType.LightColorR:
                value = lightColor.r;
                return true;
            case EnvironmentPropertyType.LightColorG:
                value = lightColor.g;
                return true;
            case EnvironmentPropertyType.LightColorB:
                value = lightColor.b;
                return true;
            default:
                value = 0f;
                return false;
        }
    }


    public override bool TrySetProperty(EnvironmentPropertyType property, float value)
    {
        switch (property)
        {
            case EnvironmentPropertyType.LightAzimuth:
                SetAzimuth(value);
                return true;
            case EnvironmentPropertyType.LightElevation:
                SetElevation(value);
                return true;
            case EnvironmentPropertyType.LightIntensity:
                SetIntensity(value);
                return true;
            case EnvironmentPropertyType.LightColorR:
                SetColor(new Color(Mathf.Clamp01(value), lightColor.g, lightColor.b, 1f));
                return true;
            case EnvironmentPropertyType.LightColorG:
                SetColor(new Color(lightColor.r, Mathf.Clamp01(value), lightColor.b, 1f));
                return true;
            case EnvironmentPropertyType.LightColorB:
                SetColor(new Color(lightColor.r, lightColor.g, Mathf.Clamp01(value), 1f));
                return true;
            case EnvironmentPropertyType.TimeOfDay:
                ApplyTimeOfDay(value);
                return true;
            default:
                return false;
        }
    }


    private void EnsureLightComponent()
    {
        if (targetLight == null)
        {
            targetLight = GetComponent<UnityEngine.Light>();
        }
    }


    public void SetCustomSkyColor(Color tintColor, float exposureMultiplier = 1.0f)
    {
        useCustomSkyTint = true;
        customSkyTint = new Color(Mathf.Clamp01(tintColor.r), Mathf.Clamp01(tintColor.g), Mathf.Clamp01(tintColor.b), 0.5f);
        customSkyExposure = Mathf.Clamp(exposureMultiplier, 0.2f, 2.2f);
        SyncTransformAndLight();
    }


    public void ClearCustomSkyColor()
    {
        useCustomSkyTint = false;
        customSkyExposure = 1.0f;
        SyncTransformAndLight();
    }


    public void SetSkyboxRotation(float degrees)
    {
        skyboxRotation = Mathf.Repeat(degrees, 360f);
        if (RenderSettings.skybox != null && RenderSettings.skybox.HasProperty("_Rotation"))
        {
            RenderSettings.skybox.SetFloat("_Rotation", skyboxRotation);
        }
    }


    public void SetAutoRotateSky(bool enabled, float speedDegPerSec = 1.8f)
    {
        autoRotateSky = enabled;
        skyRotateSpeed = speedDegPerSec;
    }


    private void CaptureSkyboxDefaults()
    {
        if (_hasCapturedSkyboxDefaults)
        {
            return;
        }

        if (RenderSettings.skybox != null)
        {
            if (RenderSettings.skybox.HasProperty("_Exposure"))
            {
                _baseSkyboxExposure = RenderSettings.skybox.GetFloat("_Exposure");
            }

            if (RenderSettings.skybox.HasProperty("_Tint"))
            {
                _baseSkyboxTint = RenderSettings.skybox.GetColor("_Tint");
                _currentTimeSkyboxTint = _baseSkyboxTint;
            }

            if (RenderSettings.skybox.HasProperty("_Rotation"))
            {
                _baseSkyboxRotation = RenderSettings.skybox.GetFloat("_Rotation");
                skyboxRotation = _baseSkyboxRotation;
            }

            _hasCapturedSkyboxDefaults = true;
        }
    }


    private void RestoreSkyboxDefaults()
    {
        if (!_hasCapturedSkyboxDefaults || RenderSettings.skybox == null)
        {
            return;
        }

        if (RenderSettings.skybox.HasProperty("_Exposure"))
        {
            RenderSettings.skybox.SetFloat("_Exposure", _baseSkyboxExposure);
        }

        if (RenderSettings.skybox.HasProperty("_Tint"))
        {
            RenderSettings.skybox.SetColor("_Tint", _baseSkyboxTint);
        }

        if (RenderSettings.skybox.HasProperty("_Rotation"))
        {
            RenderSettings.skybox.SetFloat("_Rotation", _baseSkyboxRotation);
        }
    }


    private void SyncTransformAndLight()
    {
        float elevRad = elevation * Mathf.Deg2Rad;
        float azimRad = azimuth * Mathf.Deg2Rad;
        float cosElev = Mathf.Cos(elevRad);

        Vector3 toSun = new Vector3(
            Mathf.Sin(azimRad) * cosElev,
            Mathf.Sin(elevRad),
            Mathf.Cos(azimRad) * cosElev
        );

        sunshineDirection = (-toSun).normalized;
        if (sunshineDirection.sqrMagnitude > 0.0001f)
        {
            transform.rotation = Quaternion.LookRotation(sunshineDirection, Vector3.up);
        }

        Color resolvedColor = useAutoColorTemperature ? EvaluateColorByElevation(elevation, azimuth) : lightColor;
        lightColor = resolvedColor;

        if (targetLight != null)
        {
            targetLight.intensity = intensity;
            targetLight.color = resolvedColor;
            targetLight.enabled = intensity > 0.001f;
        }

        if (syncAmbientAndSkybox)
        {
            // 拉开四时段明暗层次：夜晚(0.22) -> 清晨/黄昏(0.80~0.85) -> 正午艳阳(1.32)
            float twilightFactor = Mathf.Clamp01((elevation + 8f) / 14f); // -8°->0, +6°->1
            float highSunFactor = Mathf.Clamp01((elevation - 24f) / 42f); // 24°->0, 66°->1
            float ambientVal = Mathf.Lerp(0.22f, 0.82f, twilightFactor) + 0.50f * Mathf.Pow(highSunFactor, 1.1f);
            RenderSettings.ambientIntensity = Mathf.Clamp(ambientVal, 0.22f, 1.35f);

            // 区分清晨清透晨曦、正午高亮晴空、黄昏炽热晚霞、夜晚深蓝
            float goldenBell = EvaluateGoldenHourWeight(elevation);
            bool isEvening = azimuth >= 180f;
            Color nightSkyTint = new Color(0.14f, 0.20f, 0.38f, 0.5f);
            Color morningSkyTint = new Color(0.68f, 0.58f, 0.54f, 0.5f);
            Color sunsetSkyTint = new Color(0.98f, 0.44f, 0.20f, 0.5f);
            Color brightNoonSkyTint = new Color(0.58f, 0.60f, 0.63f, 0.5f);

            Color daySkyBase = Color.Lerp(_baseSkyboxTint, brightNoonSkyTint, highSunFactor);
            Color baseDayTint = Color.Lerp(nightSkyTint, daySkyBase, twilightFactor);
            Color horizonTint = isEvening ? sunsetSkyTint : morningSkyTint;
            float horizonBlend = isEvening ? goldenBell * 0.82f : goldenBell * 0.45f;
            Color autoSkyTint = Color.Lerp(baseDayTint, horizonTint, horizonBlend);

            _currentTimeSkyboxTint = useCustomSkyTint ? customSkyTint : autoSkyTint;

            if (RenderSettings.skybox != null)
            {
                if (RenderSettings.skybox.HasProperty("_Exposure"))
                {
                    float baseDayExp = Mathf.Lerp(0.18f, _baseSkyboxExposure * 0.92f, twilightFactor);
                    float autoExposure = baseDayExp + _baseSkyboxExposure * 0.46f * Mathf.Pow(highSunFactor, 1.1f);
                    float targetExposure = useCustomSkyTint
                        ? Mathf.Clamp(_baseSkyboxExposure * customSkyExposure, 0.12f, 2.5f)
                        : autoExposure;
                    RenderSettings.skybox.SetFloat("_Exposure", targetExposure);
                }

                if (RenderSettings.skybox.HasProperty("_Tint"))
                {
                    RenderSettings.skybox.SetColor("_Tint", _currentTimeSkyboxTint);
                }

                if (RenderSettings.skybox.HasProperty("_Rotation"))
                {
                    RenderSettings.skybox.SetFloat("_Rotation", skyboxRotation);
                }
            }
        }
    }


    public static float EvaluateGoldenHourWeight(float elevationDeg)
    {
        if (elevationDeg <= -5f || elevationDeg >= 28f)
        {
            return 0f;
        }

        if (elevationDeg <= 10f)
        {
            return Mathf.Clamp01((elevationDeg + 5f) / 15f);
        }

        return Mathf.Clamp01((28f - elevationDeg) / 18f);
    }


    public static Color EvaluateColorByElevation(float elevationDeg, float azimuthDeg = 180f)
    {
        Color nightColor = new Color(0.42f, 0.56f, 0.88f, 1f);
        Color deepSunsetColor = new Color(1.0f, 0.42f, 0.14f, 1f);
        Color goldenSunsetColor = new Color(1.0f, 0.60f, 0.24f, 1f);
        Color freshMorningColor = new Color(1.0f, 0.84f, 0.68f, 1f);
        Color middaySunColor = new Color(1.0f, 0.99f, 0.96f, 1f);

        if (elevationDeg <= -6f)
        {
            return nightColor;
        }

        bool isEvening = azimuthDeg >= 180f;

        if (elevationDeg <= 3f)
        {
            Color lowColor = isEvening ? deepSunsetColor : new Color(1.0f, 0.66f, 0.40f, 1f);
            return Color.Lerp(nightColor, lowColor, (elevationDeg + 6f) / 9f);
        }

        if (elevationDeg <= 16f)
        {
            Color lowColor = isEvening ? deepSunsetColor : new Color(1.0f, 0.66f, 0.40f, 1f);
            Color midLowColor = isEvening ? goldenSunsetColor : freshMorningColor;
            return Color.Lerp(lowColor, midLowColor, (elevationDeg - 3f) / 13f);
        }

        if (elevationDeg <= 32f)
        {
            Color midLowColor = isEvening ? goldenSunsetColor : freshMorningColor;
            return Color.Lerp(midLowColor, middaySunColor, (elevationDeg - 16f) / 16f);
        }

        return middaySunColor;
    }
}
