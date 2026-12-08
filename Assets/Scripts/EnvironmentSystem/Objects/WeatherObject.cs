using System.Collections.Generic;
using UnityEngine;


/// <summary>
/// 天气环境对象（ID: Weather），提供并管理全局气温、风力、湿度、环境噪声强度、空气质量（PM2.5/AQI）、降雨量与云量等数据。
/// 挂载于场景中 Environment/Weather 节点上。
/// </summary>
public class WeatherObject : EnvironmentObjectBase
{
    public const float MIN_TEMPERATURE = -50f;
    public const float MAX_TEMPERATURE = 65f;
    public const float MAX_WIND_SPEED = 60f;
    public const float MAX_NOISE_DB = 140f;
    public const float MAX_PM25 = 500f;
    public const float MAX_AQI = 500f;
    public const float MAX_RAINFALL = 200f;

    [Header("视觉联动设置（雾效 / 雾霾粒子 / 雨滴粒子）")]
    public bool syncFogWithAirQuality = true;
    public bool enableRuntimeRainParticles = true;
    public bool enableRuntimeHazeParticles = true;

    [Header("当前天气数据")]
    public float globalTemperature = WeatherState.DEFAULT_GLOBAL_TEMPERATURE;
    public float windSpeed = WeatherState.DEFAULT_WIND_SPEED;
    public Vector3 windDirection = new Vector3(1f, 0f, 0f);
    public float humidity = WeatherState.DEFAULT_HUMIDITY;
    public float ambientNoiseDb = WeatherState.DEFAULT_AMBIENT_NOISE_DB;
    public float pm25 = WeatherState.DEFAULT_PM25;
    public float aqi = WeatherState.DEFAULT_AQI;
    public float rainfall = WeatherState.DEFAULT_RAINFALL;
    public float cloudiness = WeatherState.DEFAULT_CLOUDINESS;

    private ParticleSystem _rainParticles;
    private ParticleSystem _hazeParticles;
    private Material _hazeMaterial;
    private Texture2D _hazeSoftTexture;
    private bool _originalFogEnabled;
    private FogMode _originalFogMode;
    private float _originalFogDensity;
    private Color _originalFogColor;
    private Color _originalSkyboxTint = new Color(0.5f, 0.5f, 0.5f, 0.5f);
    private bool _hasCapturedOriginalSkyboxTint;
    private bool _hasCapturedOriginalFog;

    public override EnvironmentObjectID ObjectID => EnvironmentObjectID.Weather;


    private void Awake()
    {
        CaptureOriginalFog();
    }


    private void OnDestroy()
    {
        RestoreOriginalFog();
    }


    public override void Initialize(EnvironmentState defaultState)
    {
        CaptureOriginalFog();
        base.Initialize(defaultState);
    }


    protected override void ApplyDefaultState()
    {
        WeatherState state = _defaultState != null && _defaultState.weather != null
            ? _defaultState.weather
            : new WeatherState();
        ApplyState(state);
    }


    public void ApplyState(WeatherState state)
    {
        if (state == null)
        {
            return;
        }

        globalTemperature = Mathf.Clamp(state.globalTemperature, MIN_TEMPERATURE, MAX_TEMPERATURE);
        windSpeed = Mathf.Clamp(state.windSpeed, 0f, MAX_WIND_SPEED);
        windDirection = state.windDirection.sqrMagnitude > 0.0001f ? state.windDirection.normalized : Vector3.right;
        humidity = Mathf.Clamp(state.humidity, 0f, 100f);
        ambientNoiseDb = Mathf.Clamp(state.ambientNoiseDb, 0f, MAX_NOISE_DB);
        pm25 = Mathf.Clamp(state.pm25, 0f, MAX_PM25);
        aqi = Mathf.Clamp(state.aqi, 0f, MAX_AQI);
        rainfall = Mathf.Clamp(state.rainfall, 0f, MAX_RAINFALL);
        cloudiness = Mathf.Clamp01(state.cloudiness);

        SyncAtmosphereVisuals();
    }


    public WeatherState CaptureState()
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


    public void SetGlobalTemperature(float temperatureCelsius)
    {
        globalTemperature = Mathf.Clamp(temperatureCelsius, MIN_TEMPERATURE, MAX_TEMPERATURE);
    }


    public float GetGlobalTemperature()
    {
        return globalTemperature;
    }


    public void SetWindSpeed(float speedMetersPerSecond)
    {
        windSpeed = Mathf.Clamp(speedMetersPerSecond, 0f, MAX_WIND_SPEED);
        SyncAtmosphereVisuals();
    }


    public float GetWindSpeed()
    {
        return windSpeed;
    }


    public void SetWindDirection(Vector3 direction)
    {
        if (direction.sqrMagnitude > 0.0001f)
        {
            windDirection = direction.normalized;
            SyncAtmosphereVisuals();
        }
    }


    public Vector3 GetWindDirection()
    {
        return windDirection;
    }


    public void SetHumidity(float relativeHumidityPercent)
    {
        humidity = Mathf.Clamp(relativeHumidityPercent, 0f, 100f);
        SyncAtmosphereVisuals();
    }


    public float GetHumidity()
    {
        return humidity;
    }


    public void SetAmbientNoise(float noiseDb)
    {
        ambientNoiseDb = Mathf.Clamp(noiseDb, 0f, MAX_NOISE_DB);
    }


    public float GetAmbientNoise()
    {
        return ambientNoiseDb;
    }


    public void SetPM25(float pm25Value, bool syncAqi = true)
    {
        pm25 = Mathf.Clamp(pm25Value, 0f, MAX_PM25);
        if (syncAqi)
        {
            aqi = WeatherState.CalculateAqiFromPm25(pm25);
        }

        SyncAtmosphereVisuals();
    }


    public float GetPM25()
    {
        return pm25;
    }


    public void SetAirQuality(float aqiValue)
    {
        aqi = Mathf.Clamp(aqiValue, 0f, MAX_AQI);
        SyncAtmosphereVisuals();
    }


    public float GetAirQuality()
    {
        return aqi;
    }


    public void SetRainfall(float rainfallMmPerHour)
    {
        rainfall = Mathf.Clamp(rainfallMmPerHour, 0f, MAX_RAINFALL);
        SyncAtmosphereVisuals();
    }


    public float GetRainfall()
    {
        return rainfall;
    }


    public void SetCloudiness(float cloudCover01)
    {
        cloudiness = Mathf.Clamp01(cloudCover01);
        SyncAtmosphereVisuals();
    }


    public float GetCloudiness()
    {
        return cloudiness;
    }


    public string GetWeatherSummaryText()
    {
        List<string> tags = new List<string>();

        if (rainfall >= 15f)
        {
            tags.Add("大雨");
        }
        else if (rainfall >= 2f)
        {
            tags.Add("中雨");
        }
        else if (rainfall > 0.1f)
        {
            tags.Add("小雨");
        }

        if (pm25 >= 150f)
        {
            tags.Add("重度雾霾");
        }
        else if (pm25 >= 75f)
        {
            tags.Add("雾霾");
        }

        if (windSpeed >= 8f)
        {
            tags.Add("大风");
        }

        if (tags.Count == 0)
        {
            if (cloudiness >= 0.7f)
            {
                tags.Add("阴");
            }
            else if (cloudiness >= 0.35f)
            {
                tags.Add("多云");
            }
            else
            {
                tags.Add("晴");
            }
        }

        return $"{string.Join("+", tags)} · {globalTemperature:0.#}°C";
    }


    public override Dictionary<string, float> GetValues()
    {
        return new Dictionary<string, float>
        {
            { "globalTemperature", globalTemperature },
            { "windSpeed", windSpeed },
            { "windDirectionX", windDirection.x },
            { "windDirectionY", windDirection.y },
            { "windDirectionZ", windDirection.z },
            { "humidity", humidity },
            { "ambientNoiseDb", ambientNoiseDb },
            { "pm25", pm25 },
            { "aqi", aqi },
            { "rainfall", rainfall },
            { "cloudiness", cloudiness }
        };
    }


    public override bool TryGetProperty(EnvironmentPropertyType property, out float value)
    {
        switch (property)
        {
            case EnvironmentPropertyType.GlobalTemperature:
                value = globalTemperature;
                return true;
            case EnvironmentPropertyType.WindSpeed:
                value = windSpeed;
                return true;
            case EnvironmentPropertyType.WindDirectionX:
                value = windDirection.x;
                return true;
            case EnvironmentPropertyType.WindDirectionZ:
                value = windDirection.z;
                return true;
            case EnvironmentPropertyType.Humidity:
                value = humidity;
                return true;
            case EnvironmentPropertyType.AmbientNoiseDb:
                value = ambientNoiseDb;
                return true;
            case EnvironmentPropertyType.PM25:
                value = pm25;
                return true;
            case EnvironmentPropertyType.AQI:
                value = aqi;
                return true;
            case EnvironmentPropertyType.Rainfall:
                value = rainfall;
                return true;
            case EnvironmentPropertyType.Cloudiness:
                value = cloudiness;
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
            case EnvironmentPropertyType.GlobalTemperature:
                SetGlobalTemperature(value);
                return true;
            case EnvironmentPropertyType.WindSpeed:
                SetWindSpeed(value);
                return true;
            case EnvironmentPropertyType.WindDirectionX:
                SetWindDirection(new Vector3(value, 0f, windDirection.z));
                return true;
            case EnvironmentPropertyType.WindDirectionZ:
                SetWindDirection(new Vector3(windDirection.x, 0f, value));
                return true;
            case EnvironmentPropertyType.Humidity:
                SetHumidity(value);
                return true;
            case EnvironmentPropertyType.AmbientNoiseDb:
                SetAmbientNoise(value);
                return true;
            case EnvironmentPropertyType.PM25:
                SetPM25(value, true);
                return true;
            case EnvironmentPropertyType.AQI:
                SetAirQuality(value);
                return true;
            case EnvironmentPropertyType.Rainfall:
                SetRainfall(value);
                return true;
            case EnvironmentPropertyType.Cloudiness:
                SetCloudiness(value);
                return true;
            default:
                return false;
        }
    }


    private void CaptureOriginalFog()
    {
        if (!_hasCapturedOriginalFog)
        {
            _originalFogEnabled = RenderSettings.fog;
            _originalFogMode = RenderSettings.fogMode;
            _originalFogDensity = RenderSettings.fogDensity;
            _originalFogColor = RenderSettings.fogColor;
            _hasCapturedOriginalFog = true;
        }

        if (!_hasCapturedOriginalSkyboxTint && RenderSettings.skybox != null && RenderSettings.skybox.HasProperty("_Tint"))
        {
            _originalSkyboxTint = RenderSettings.skybox.GetColor("_Tint");
            _hasCapturedOriginalSkyboxTint = true;
        }
    }


    private void RestoreOriginalFog()
    {
        if (_hasCapturedOriginalFog)
        {
            RenderSettings.fog = _originalFogEnabled;
            RenderSettings.fogMode = _originalFogMode;
            RenderSettings.fogDensity = _originalFogDensity;
            RenderSettings.fogColor = _originalFogColor;
        }

        if (_hasCapturedOriginalSkyboxTint && RenderSettings.skybox != null && RenderSettings.skybox.HasProperty("_Tint"))
        {
            RenderSettings.skybox.SetColor("_Tint", _originalSkyboxTint);
        }

        if (_hazeSoftTexture != null)
        {
            Destroy(_hazeSoftTexture);
            _hazeSoftTexture = null;
        }
    }


    private void SyncAtmosphereVisuals()
    {
        float hazeFactor = Mathf.Clamp01((pm25 - 35f) / 185f);
        float rainMistFactor = Mathf.Clamp01(rainfall / 30f) * 0.5f;
        float humidityMistFactor = Mathf.Clamp01((humidity - 75f) / 25f) * 0.18f;
        float totalFogFactor = Mathf.Clamp01(Mathf.Max(hazeFactor, rainMistFactor + humidityMistFactor));

        if (syncFogWithAirQuality)
        {
            if (totalFogFactor > 0.02f)
            {
                // 住宅场景相机距房屋约 10~20m，使用 Exponential 雾并提升密度曲线，让近中景雾霾一眼可见
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.Exponential;
                RenderSettings.fogDensity = Mathf.Lerp(0.008f, 0.095f, Mathf.Pow(totalFogFactor, 0.8f));

                Color rainFogColor = new Color(0.55f, 0.62f, 0.70f, 1f);
                Color smogFogColor = new Color(0.75f, 0.69f, 0.56f, 1f);
                float smogRatio = hazeFactor / Mathf.Max(0.001f, hazeFactor + rainMistFactor);
                RenderSettings.fogColor = Color.Lerp(rainFogColor, smogFogColor, smogRatio);
            }
            else
            {
                RenderSettings.fog = _originalFogEnabled;
                RenderSettings.fogMode = _originalFogMode;
                RenderSettings.fogDensity = _originalFogDensity;
                RenderSettings.fogColor = _originalFogColor;
            }

            if (_hasCapturedOriginalSkyboxTint && RenderSettings.skybox != null && RenderSettings.skybox.HasProperty("_Tint"))
            {
                Color smogSkyTint = new Color(0.62f, 0.58f, 0.48f, 0.5f);
                Color rainSkyTint = new Color(0.40f, 0.45f, 0.52f, 0.5f);

                // 基于当前时段天空色调（如夕阳橙红/夜晚深蓝）叠加天气色调，避免互相覆盖
                Color baseTint = _originalSkyboxTint;
                if (EnvironmentSystem.Instance != null)
                {
                    DirectionalLightObject lightObj = EnvironmentSystem.Instance.GetEnvironmentObject<DirectionalLightObject>(EnvironmentObjectID.DirectionalLight);
                    if (lightObj != null)
                    {
                        baseTint = lightObj.CurrentTimeSkyboxTint;
                    }
                }

                Color targetTint = baseTint;

                if (hazeFactor > 0.02f)
                {
                    targetTint = Color.Lerp(targetTint, smogSkyTint, hazeFactor * 0.78f);
                }

                if (rainMistFactor > 0.02f)
                {
                    targetTint = Color.Lerp(targetTint, rainSkyTint, rainMistFactor * 0.82f);
                }

                RenderSettings.skybox.SetColor("_Tint", targetTint);
            }
        }

        SyncHazeParticles(hazeFactor);
        SyncRainParticles();
    }


    private void SyncHazeParticles(float hazeFactor)
    {
        if (!enableRuntimeHazeParticles || hazeFactor <= 0.05f)
        {
            if (_hazeParticles != null && _hazeParticles.isPlaying)
            {
                _hazeParticles.Stop();
            }

            return;
        }

        if (_hazeParticles == null)
        {
            _hazeParticles = CreateRuntimeHazeParticles();
        }

        ParticleSystem.EmissionModule emission = _hazeParticles.emission;
        emission.rateOverTime = Mathf.Lerp(8f, 45f, hazeFactor);

        ParticleSystem.MainModule main = _hazeParticles.main;
        float alpha = Mathf.Lerp(0.08f, 0.34f, hazeFactor);
        main.startColor = new Color(0.76f, 0.70f, 0.56f, alpha);

        ParticleSystem.VelocityOverLifetimeModule vel = _hazeParticles.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        Vector3 drift = windDirection * Mathf.Clamp(windSpeed * 0.2f, 0.2f, 2.5f);
        vel.x = drift.x;
        vel.y = 0.05f;
        vel.z = drift.z;

        if (!_hazeParticles.isPlaying)
        {
            _hazeParticles.Play();
        }
    }


    private void SyncRainParticles()
    {
        if (!enableRuntimeRainParticles)
        {
            if (_rainParticles != null && _rainParticles.isPlaying)
            {
                _rainParticles.Stop();
            }

            return;
        }

        if (rainfall <= 0.1f)
        {
            if (_rainParticles != null && _rainParticles.isPlaying)
            {
                _rainParticles.Stop();
            }

            return;
        }

        if (_rainParticles == null)
        {
            _rainParticles = CreateRuntimeRainParticles();
        }

        ParticleSystem.EmissionModule emission = _rainParticles.emission;
        emission.rateOverTime = Mathf.Clamp(rainfall * 70f, 120f, 2500f);

        ParticleSystem.VelocityOverLifetimeModule velocity = _rainParticles.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        Vector3 windVel = windDirection * Mathf.Clamp(windSpeed * 0.45f, 0f, 8f);
        velocity.x = windVel.x;
        velocity.y = -15f;
        velocity.z = windVel.z;

        if (!_rainParticles.isPlaying)
        {
            _rainParticles.Play();
        }
    }


    private ParticleSystem CreateRuntimeRainParticles()
    {
        GameObject rainObj = new GameObject("RuntimeRainParticles");
        rainObj.transform.SetParent(transform, false);

        // 对齐 HouseMain 房屋中心 (-0.4, *, -2.5)，保持零旋转，使 Box 的 X/Z 水平覆盖整栋房子与院落
        rainObj.transform.localPosition = new Vector3(-0.4f, 11.5f, -2.5f);
        rainObj.transform.localRotation = Quaternion.identity;

        ParticleSystem ps = rainObj.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = ps.main;
        main.loop = true;
        main.startLifetime = 0.95f;
        main.startSpeed = 0f;
        main.startSize = 0.045f;
        main.maxParticles = 3500;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startColor = new Color(0.78f, 0.88f, 0.98f, 0.65f);

        ParticleSystem.ShapeModule shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(28f, 1.0f, 26f);

        ParticleSystem.VelocityOverLifetimeModule velocity = ps.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = 0f;
        velocity.y = -15f;
        velocity.z = 0f;

        // 开启 3D 世界碰撞：雨滴打到屋顶/地面后消失，不会穿透屋顶落进室内房间
        ParticleSystem.CollisionModule collision = ps.collision;
        collision.enabled = true;
        collision.type = ParticleSystemCollisionType.World;
        collision.mode = ParticleSystemCollisionMode.Collision3D;
        collision.bounce = 0f;
        collision.lifetimeLoss = 1f;
        collision.dampen = 1f;

        ParticleSystemRenderer renderer = rainObj.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.velocityScale = 0.055f;
        renderer.lengthScale = 2.8f;
        renderer.sharedMaterial = CreateTransparentParticleMaterial(new Color(0.80f, 0.90f, 1.0f, 0.65f), null);

        return ps;
    }


    private ParticleSystem CreateRuntimeHazeParticles()
    {
        GameObject hazeObj = new GameObject("RuntimeHazeParticles");
        hazeObj.transform.SetParent(transform, false);
        hazeObj.transform.localPosition = new Vector3(-0.4f, 3.6f, -2.5f);
        hazeObj.transform.localRotation = Quaternion.identity;

        ParticleSystem ps = hazeObj.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = ps.main;
        main.loop = true;
        main.startLifetime = 6.5f;
        main.startSpeed = 0.25f;
        main.startSize = new ParticleSystem.MinMaxCurve(4.5f, 8.5f);
        main.maxParticles = 280;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startColor = new Color(0.76f, 0.70f, 0.56f, 0.24f);

        ParticleSystem.ShapeModule shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(28f, 6.5f, 26f);

        ParticleSystem.ColorOverLifetimeModule colOverLife = ps.colorOverLifetime;
        colOverLife.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new GradientColorKey[]
            {
                new GradientColorKey(Color.white, 0f),
                new GradientColorKey(Color.white, 1f)
            },
            new GradientAlphaKey[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(1f, 0.25f),
                new GradientAlphaKey(1f, 0.75f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        colOverLife.color = new ParticleSystem.MinMaxGradient(grad);

        if (_hazeSoftTexture == null)
        {
            _hazeSoftTexture = CreateSoftCloudTexture(64);
        }

        _hazeMaterial = CreateTransparentParticleMaterial(new Color(0.82f, 0.76f, 0.62f, 0.55f), _hazeSoftTexture);
        ParticleSystemRenderer renderer = hazeObj.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.sharedMaterial = _hazeMaterial;

        return ps;
    }


    private static Material CreateTransparentParticleMaterial(Color baseColor, Texture2D mainTex)
    {
        Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (particleShader == null)
        {
            particleShader = Shader.Find("Particles/Standard Unlit");
        }

        if (particleShader == null)
        {
            return null;
        }

        Material mat = new Material(particleShader);
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

        if (mat.HasProperty("_BaseColor"))
        {
            mat.SetColor("_BaseColor", baseColor);
        }

        mat.color = baseColor;

        if (mainTex != null)
        {
            if (mat.HasProperty("_BaseMap"))
            {
                mat.SetTexture("_BaseMap", mainTex);
            }

            mat.mainTexture = mainTex;
        }

        return mat;
    }


    private static Texture2D CreateSoftCloudTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        float half = (size - 1) * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float distSqr = dx * dx + dy * dy;
                float alpha = Mathf.Exp(-distSqr * 3.4f) * Mathf.Clamp01(1f - distSqr);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        tex.Apply();
        return tex;
    }
}
