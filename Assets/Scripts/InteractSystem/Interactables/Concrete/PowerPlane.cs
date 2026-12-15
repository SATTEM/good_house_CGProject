using System.Collections.Generic;
using UnityEngine;

public class PowerPlane : ChangableBase
{
    [Header("光伏板参数")]
    [Tooltip("最大理论发电量（例如 5.0 表示满光照晴天无云时 5kW）")]
    public float maxPower = 5.0f;

    protected override void Awake()
    {
        base.Awake();

        value = 100f;       // 默认发电效率 100%
        min_value = 0f;     // 最低效率
        max_value = 100f;   // 最高效率
        unit = 10f;         // 每次按上下调 10%
        switch_state = true;
    }

    public override void Switch()
    {
        switch_state = !switch_state;
        Debug.Log($"[{GetID()}] 光伏板状态切换为: {(switch_state ? "运行中" : "停机")}");
    }

    public override Dictionary<string, float> Get()
    {
        var dict = base.Get();
        dict.Add("power", ComputePower());
        return dict;
    }

    private float ComputePower()
    {
        if (!switch_state) return 0f;

        float lightFactor = 0.5f; // 兜底光照因子（当环境系统没挂载时使用）

        // 1. 安全地从环境系统获取数据
        if (EnvironmentSystem.Instance != null && EnvironmentSystem.Instance.IsInitialized)
        {
            // 获取当前太阳光照强度
            float sunIntensity = EnvironmentSystem.Instance.GetSunIntensity();

            // 获取当前云量（0 表示晴空万里，1 表示乌云密布）
            float cloudiness = EnvironmentSystem.Instance.GetCloudiness();

            // 假设晴天时光照强度为 1.0 左右，用 Clamp01 限制在 0~1
            lightFactor = Mathf.Clamp01(sunIntensity);

            // 云量对发电的衰减影响（假设最大遮挡 80% 的发电效率）
            lightFactor *= (1f - cloudiness * 0.8f);
        }

        // 2. 核心公式：最大功率 * 当前效率(%) * 综合光照因子
        return maxPower * (value / 100f) * lightFactor;
    }
}