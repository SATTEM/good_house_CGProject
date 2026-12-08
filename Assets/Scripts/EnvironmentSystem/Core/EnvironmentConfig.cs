using System;
using System.Collections.Generic;
using UnityEngine;


/// <summary>
/// 单个环境对象在配置文件中的映射条目。
/// 若 objectName 为空（NULL）或 isEnabled 为 false，则该环境对象被视为不可用。
/// </summary>
[Serializable]
public class EnvironmentObjectConfigEntry
{
    public EnvironmentObjectID objectID;

    [Tooltip("在 Environment 根节点下的子物体名称（为空则视为 NULL / 不可用）")]
    public string objectName;

    [Tooltip("是否在当前场景中启用该环境对象")]
    public bool isEnabled = true;


    public bool IsConfiguredValid()
    {
        return isEnabled && !string.IsNullOrWhiteSpace(objectName);
    }
}


/// <summary>
/// 环境系统静态配置文件（ScriptableObject）。
/// 初始化时环境系统从此配置读取所有可用环境对象 ID 并绑定场景对象。
/// </summary>
[CreateAssetMenu(fileName = "MainEnvironmentConfig", menuName = "Environment/EnvironmentConfig")]
public class EnvironmentConfig : ScriptableObject
{
    public const float DEFAULT_TRANSITION_DURATION = 1.5f;
    public const float DEFAULT_WALL_INSULATION = 0.65f;
    public const float DEFAULT_GRID_RESOLUTION = 0.25f;

    [Header("环境根节点名称")]
    public string environmentRootName = EnvironmentObjectIDUtility.ENVIRONMENT_ROOT_NAME;

    [Header("可用环境对象配置表")]
    public List<EnvironmentObjectConfigEntry> entries = new List<EnvironmentObjectConfigEntry>
    {
        new EnvironmentObjectConfigEntry
        {
            objectID = EnvironmentObjectID.DirectionalLight,
            objectName = EnvironmentObjectIDUtility.DIRECTIONAL_LIGHT_ID_NAME,
            isEnabled = true
        },
        new EnvironmentObjectConfigEntry
        {
            objectID = EnvironmentObjectID.Weather,
            objectName = EnvironmentObjectIDUtility.WEATHER_ID_NAME,
            isEnabled = true
        }
    };

    [Header("默认环境状态（脚本初始化表未指定时使用）")]
    public EnvironmentState defaultState = new EnvironmentState();

    [Header("脚本演示平滑过渡设置")]
    [Min(0f)]
    public float defaultTransitionDuration = DEFAULT_TRANSITION_DURATION;

    public EnvironmentStepOverlapPolicy defaultOverlapPolicy = EnvironmentStepOverlapPolicy.Queue;

    [Header("室内温度计算默认参数")]
    [Range(0f, 1f)]
    public float defaultExteriorWallInsulation = DEFAULT_WALL_INSULATION;

    [Range(0f, 1f)]
    public float defaultInteriorWallInsulation = 0.45f;

    [Min(0.1f)]
    public float scanlineGridResolution = DEFAULT_GRID_RESOLUTION;

    public float[] precomputeGlobalTemperatures = new float[] { 10f, 20f, 26f, 35f };


    public EnvironmentObjectConfigEntry FindEntry(EnvironmentObjectID objectID)
    {
        if (entries == null)
        {
            return null;
        }

        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i] != null && entries[i].objectID == objectID)
            {
                return entries[i];
            }
        }

        return null;
    }


    public bool IsObjectConfigured(EnvironmentObjectID objectID)
    {
        EnvironmentObjectConfigEntry entry = FindEntry(objectID);
        return entry != null && entry.IsConfiguredValid();
    }


    public static EnvironmentConfig CreateRuntimeDefault()
    {
        EnvironmentConfig config = CreateInstance<EnvironmentConfig>();
        config.environmentRootName = EnvironmentObjectIDUtility.ENVIRONMENT_ROOT_NAME;
        config.defaultState = EnvironmentState.CreateDefault();
        config.defaultTransitionDuration = DEFAULT_TRANSITION_DURATION;
        config.defaultOverlapPolicy = EnvironmentStepOverlapPolicy.Queue;
        config.defaultExteriorWallInsulation = DEFAULT_WALL_INSULATION;
        config.defaultInteriorWallInsulation = 0.45f;
        config.scanlineGridResolution = DEFAULT_GRID_RESOLUTION;
        config.entries = new List<EnvironmentObjectConfigEntry>
        {
            new EnvironmentObjectConfigEntry
            {
                objectID = EnvironmentObjectID.DirectionalLight,
                objectName = EnvironmentObjectIDUtility.DIRECTIONAL_LIGHT_ID_NAME,
                isEnabled = true
            },
            new EnvironmentObjectConfigEntry
            {
                objectID = EnvironmentObjectID.Weather,
                objectName = EnvironmentObjectIDUtility.WEATHER_ID_NAME,
                isEnabled = true
            }
        };
        return config;
    }
}
