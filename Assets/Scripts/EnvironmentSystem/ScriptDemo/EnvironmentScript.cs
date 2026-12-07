using System;
using System.Collections.Generic;
using UnityEngine;


/// <summary>
/// 脚本初始化表中的单条环境对象初始值配置。
/// 未出现在初始化表中的环境对象或属性将采用配置文件中的默认值。
/// </summary>
[Serializable]
public class EnvironmentInitEntry
{
    public EnvironmentObjectID objectID;
    public EnvironmentPropertyType property;
    public float value;


    public EnvironmentInitEntry()
    {
    }


    public EnvironmentInitEntry(EnvironmentObjectID id, EnvironmentPropertyType prop, float val)
    {
        objectID = id;
        property = prop;
        value = val;
    }


    public EnvironmentInitEntry Clone()
    {
        return new EnvironmentInitEntry(objectID, property, value);
    }
}


/// <summary>
/// 单个时间步内对某一环境对象属性的变更指令。
/// </summary>
[Serializable]
public class EnvironmentStepCommand
{
    public EnvironmentObjectID objectID;
    public EnvironmentPropertyType property;
    public float targetValue;


    public EnvironmentStepCommand()
    {
    }


    public EnvironmentStepCommand(EnvironmentObjectID id, EnvironmentPropertyType prop, float target)
    {
        objectID = id;
        property = prop;
        targetValue = target;
    }


    public EnvironmentStepCommand Clone()
    {
        return new EnvironmentStepCommand(objectID, property, targetValue);
    }
}


/// <summary>
/// 环境脚本中的单个时间步。
/// stepIndex 必须严格递增；transitionDuration 小于等于 0 时采用系统默认平滑过渡时长。
/// </summary>
[Serializable]
public class EnvironmentStep
{
    public int stepIndex;

    [Tooltip("平滑过渡时长（秒），<= 0 则采用 EnvironmentConfig.defaultTransitionDuration")]
    public float transitionDuration = 1.5f;

    public List<EnvironmentStepCommand> commands = new List<EnvironmentStepCommand>();


    public EnvironmentStep Clone()
    {
        EnvironmentStep copy = new EnvironmentStep
        {
            stepIndex = stepIndex,
            transitionDuration = transitionDuration,
            commands = new List<EnvironmentStepCommand>()
        };

        if (commands != null)
        {
            for (int i = 0; i < commands.Count; i++)
            {
                if (commands[i] != null)
                {
                    copy.commands.Add(commands[i].Clone());
                }
            }
        }

        return copy;
    }
}


/// <summary>
/// 环境系统演示脚本数据结构（对应角色系统的 CharacterScript 风格）。
/// 包含初始化表 initialValues 与时间步变化表 steps。
/// </summary>
[Serializable]
public class EnvironmentScript
{
    public List<EnvironmentInitEntry> initialValues = new List<EnvironmentInitEntry>();
    public List<EnvironmentStep> steps = new List<EnvironmentStep>();


    public EnvironmentScript Clone()
    {
        EnvironmentScript copy = new EnvironmentScript
        {
            initialValues = new List<EnvironmentInitEntry>(),
            steps = new List<EnvironmentStep>()
        };

        if (initialValues != null)
        {
            for (int i = 0; i < initialValues.Count; i++)
            {
                if (initialValues[i] != null)
                {
                    copy.initialValues.Add(initialValues[i].Clone());
                }
            }
        }

        if (steps != null)
        {
            for (int i = 0; i < steps.Count; i++)
            {
                if (steps[i] != null)
                {
                    copy.steps.Add(steps[i].Clone());
                }
            }
        }

        return copy;
    }


    /// <summary>
    /// 构建“太阳东升西落（早晨 -> 中午 -> 傍晚/夜晚）”示例脚本，供快速联调与演示使用。
    /// </summary>
    public static EnvironmentScript CreateSolarCycleDemoScript()
    {
        EnvironmentScript script = new EnvironmentScript();

        // 初始状态：清晨（太阳刚升起于东方）
        script.initialValues.Add(new EnvironmentInitEntry(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightAzimuth, 95f));
        script.initialValues.Add(new EnvironmentInitEntry(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightElevation, 10f));
        script.initialValues.Add(new EnvironmentInitEntry(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightIntensity, 0.55f));
        script.initialValues.Add(new EnvironmentInitEntry(EnvironmentObjectID.Weather, EnvironmentPropertyType.GlobalTemperature, 21f));
        script.initialValues.Add(new EnvironmentInitEntry(EnvironmentObjectID.Weather, EnvironmentPropertyType.Humidity, 68f));
        script.initialValues.Add(new EnvironmentInitEntry(EnvironmentObjectID.Weather, EnvironmentPropertyType.PM25, 20f));
        script.initialValues.Add(new EnvironmentInitEntry(EnvironmentObjectID.Weather, EnvironmentPropertyType.Rainfall, 0f));

        // 时间步 1：早晨
        EnvironmentStep morning = new EnvironmentStep { stepIndex = 1, transitionDuration = 2.0f };
        morning.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightAzimuth, 120f));
        morning.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightElevation, 28f));
        morning.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightIntensity, 0.95f));
        morning.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.Weather, EnvironmentPropertyType.GlobalTemperature, 24f));
        morning.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.Weather, EnvironmentPropertyType.Humidity, 60f));
        script.steps.Add(morning);

        // 时间步 2：正午
        EnvironmentStep noon = new EnvironmentStep { stepIndex = 2, transitionDuration = 2.0f };
        noon.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightAzimuth, 180f));
        noon.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightElevation, 68f));
        noon.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightIntensity, 2.3f));
        noon.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.Weather, EnvironmentPropertyType.GlobalTemperature, 32f));
        noon.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.Weather, EnvironmentPropertyType.Humidity, 45f));
        script.steps.Add(noon);

        // 时间步 3：夜晚
        EnvironmentStep night = new EnvironmentStep { stepIndex = 3, transitionDuration = 2.0f };
        night.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightAzimuth, 275f));
        night.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightElevation, -15f));
        night.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightIntensity, 0.1f));
        night.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.Weather, EnvironmentPropertyType.GlobalTemperature, 20f));
        night.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.Weather, EnvironmentPropertyType.Humidity, 72f));
        script.steps.Add(night);

        return script;
    }


    /// <summary>
    /// 构建“阴天 -> 降雨与降温 -> 雾霾/晴朗恢复”示例脚本。
    /// </summary>
    public static EnvironmentScript CreateRainDemoScript()
    {
        EnvironmentScript script = new EnvironmentScript();

        script.initialValues.Add(new EnvironmentInitEntry(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightAzimuth, 165f));
        script.initialValues.Add(new EnvironmentInitEntry(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightElevation, 45f));
        script.initialValues.Add(new EnvironmentInitEntry(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightIntensity, 1.1f));
        script.initialValues.Add(new EnvironmentInitEntry(EnvironmentObjectID.Weather, EnvironmentPropertyType.GlobalTemperature, 27f));
        script.initialValues.Add(new EnvironmentInitEntry(EnvironmentObjectID.Weather, EnvironmentPropertyType.Humidity, 58f));
        script.initialValues.Add(new EnvironmentInitEntry(EnvironmentObjectID.Weather, EnvironmentPropertyType.Rainfall, 0f));
        script.initialValues.Add(new EnvironmentInitEntry(EnvironmentObjectID.Weather, EnvironmentPropertyType.Cloudiness, 0.3f));

        EnvironmentStep overcast = new EnvironmentStep { stepIndex = 1, transitionDuration = 1.5f };
        overcast.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightIntensity, 0.55f));
        overcast.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.Weather, EnvironmentPropertyType.Cloudiness, 0.85f));
        overcast.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.Weather, EnvironmentPropertyType.WindSpeed, 6.5f));
        overcast.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.Weather, EnvironmentPropertyType.Humidity, 78f));
        script.steps.Add(overcast);

        EnvironmentStep heavyRain = new EnvironmentStep { stepIndex = 2, transitionDuration = 1.8f };
        heavyRain.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightIntensity, 0.35f));
        heavyRain.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.Weather, EnvironmentPropertyType.GlobalTemperature, 21f));
        heavyRain.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.Weather, EnvironmentPropertyType.Rainfall, 28f));
        heavyRain.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.Weather, EnvironmentPropertyType.Humidity, 94f));
        heavyRain.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.Weather, EnvironmentPropertyType.AmbientNoiseDb, 64f));
        heavyRain.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.Weather, EnvironmentPropertyType.PM25, 12f));
        script.steps.Add(heavyRain);

        EnvironmentStep clearing = new EnvironmentStep { stepIndex = 3, transitionDuration = 2.0f };
        clearing.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.DirectionalLight, EnvironmentPropertyType.LightIntensity, 1.25f));
        clearing.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.Weather, EnvironmentPropertyType.GlobalTemperature, 24f));
        clearing.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.Weather, EnvironmentPropertyType.Rainfall, 0f));
        clearing.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.Weather, EnvironmentPropertyType.Cloudiness, 0.2f));
        clearing.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.Weather, EnvironmentPropertyType.WindSpeed, 2.0f));
        clearing.commands.Add(new EnvironmentStepCommand(EnvironmentObjectID.Weather, EnvironmentPropertyType.AmbientNoiseDb, 40f));
        script.steps.Add(clearing);

        return script;
    }
}


/// <summary>
/// 可在 Unity 编辑器中持久化的环境演示脚本资产。
/// </summary>
[CreateAssetMenu(fileName = "EnvironmentScriptAsset", menuName = "Environment/EnvironmentScript")]
public class EnvironmentScriptAsset : ScriptableObject
{
    public EnvironmentScript script = new EnvironmentScript();
}
