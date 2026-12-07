using System;


/// <summary>
/// 环境对象标识符枚举，与项目 ID 表“环境对象”小节严格一致。
/// 所有环境对象均为场景中 Environment 空物体的子物体。
/// </summary>
public enum EnvironmentObjectID
{
    DirectionalLight,
    Weather
}


/// <summary>
/// 环境对象属性枚举，用于脚本化分步操作与统一属性设置。
/// </summary>
public enum EnvironmentPropertyType
{
    LightAzimuth,
    LightElevation,
    LightIntensity,
    LightColorR,
    LightColorG,
    LightColorB,
    TimeOfDay,
    GlobalTemperature,
    WindSpeed,
    WindDirectionX,
    WindDirectionZ,
    Humidity,
    AmbientNoiseDb,
    PM25,
    AQI,
    Rainfall,
    Cloudiness
}


/// <summary>
/// 脚本时间步间隔过短、上一步平滑过渡尚未完成时的冲突处理策略。
/// </summary>
public enum EnvironmentStepOverlapPolicy
{
    /// <summary>
    /// 队列顺序执行（默认）：将后续时间步排队，待当前平滑过渡完成后依次执行。
    /// </summary>
    Queue,

    /// <summary>
    /// 平滑中断接管：立即取消剩余旧过渡，从当前实时插值状态无缝平滑过渡到新时间步目标值。
    /// </summary>
    InterruptAndSmoothBlend,

    /// <summary>
    /// 快进落位再过渡：立即将当前时间步置为目标终值，再开始向下一时间步平滑过渡。
    /// </summary>
    SnapAndStartNext
}


/// <summary>
/// 环境对象 ID 与属性归属校验辅助类。
/// </summary>
public static class EnvironmentObjectIDUtility
{
    public const string ENVIRONMENT_ROOT_NAME = "Environment";
    public const string DIRECTIONAL_LIGHT_ID_NAME = "DirectionalLight";
    public const string WEATHER_ID_NAME = "Weather";


    public static string ToIdString(EnvironmentObjectID objectID)
    {
        return objectID.ToString();
    }


    public static bool TryParseId(string idString, out EnvironmentObjectID objectID)
    {
        if (string.IsNullOrWhiteSpace(idString))
        {
            objectID = default;
            return false;
        }

        return Enum.TryParse(idString.Trim(), true, out objectID) && Enum.IsDefined(typeof(EnvironmentObjectID), objectID);
    }


    public static bool IsPropertyValidForObject(EnvironmentObjectID objectID, EnvironmentPropertyType property)
    {
        switch (objectID)
        {
            case EnvironmentObjectID.DirectionalLight:
                return property == EnvironmentPropertyType.LightAzimuth
                    || property == EnvironmentPropertyType.LightElevation
                    || property == EnvironmentPropertyType.LightIntensity
                    || property == EnvironmentPropertyType.LightColorR
                    || property == EnvironmentPropertyType.LightColorG
                    || property == EnvironmentPropertyType.LightColorB
                    || property == EnvironmentPropertyType.TimeOfDay;

            case EnvironmentObjectID.Weather:
                return property == EnvironmentPropertyType.GlobalTemperature
                    || property == EnvironmentPropertyType.WindSpeed
                    || property == EnvironmentPropertyType.WindDirectionX
                    || property == EnvironmentPropertyType.WindDirectionZ
                    || property == EnvironmentPropertyType.Humidity
                    || property == EnvironmentPropertyType.AmbientNoiseDb
                    || property == EnvironmentPropertyType.PM25
                    || property == EnvironmentPropertyType.AQI
                    || property == EnvironmentPropertyType.Rainfall
                    || property == EnvironmentPropertyType.Cloudiness;

            default:
                return false;
        }
    }
}
