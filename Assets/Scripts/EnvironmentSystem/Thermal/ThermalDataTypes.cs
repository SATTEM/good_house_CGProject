using System;
using System.Collections.Generic;
using UnityEngine;


/// <summary>
/// 建筑墙体热学片段，描述单段墙体的空间包围盒、隔热因子以及计算出的内外表面温度。
/// </summary>
[Serializable]
public class WallThermalSegment
{
    public string wallId;
    public Bounds worldBounds;
    public bool isExterior;

    [Range(0f, 1f)]
    public float insulationFactor = 0.65f;

    public int sideARoomId = -1;
    public int sideBRoomId = -1;
    public List<int> sideARoomIds = new List<int>();
    public List<int> sideBRoomIds = new List<int>();
    public Vector2 outwardNormalXZ = Vector2.zero;

    public float outerTemperature = 26f;
    public float innerTemperature = 26f;


    public float GetTransmittance()
    {
        // 隔热因子越大，等效传热系数 U 越小；保留最低 0.12 的残余导热率
        return Mathf.Lerp(1.0f, 0.12f, Mathf.Clamp01(insulationFactor));
    }


    public float GetHorizontalLength()
    {
        return Mathf.Max(worldBounds.size.x, worldBounds.size.z);
    }
}


/// <summary>
/// 局部冷源/热源记录（例如来自交互系统的空调内机 Indoor/HeatSource）。
/// </summary>
[Serializable]
public class LocalHeatSource
{
    public string sourceId;
    public Vector3 position;
    public float temperature = 26f;
    public float powerWeight = 2.6f;
    public float influenceRadius = 4.5f;
    public bool isActive;
    public int roomId = -1;
}


/// <summary>
/// 由扫描线算法划分出的单个房间坐标范围与四面墙体温度摘要。
/// </summary>
[Serializable]
public class RoomThermalRegion
{
    public int roomId;
    public string roomName;
    public Rect xzBounds;
    public float minY;
    public float maxY = 2.8f;
    public Vector3 center;
    public int cellCount;

    public float northWallTemperature = 26f;
    public float southWallTemperature = 26f;
    public float eastWallTemperature = 26f;
    public float westWallTemperature = 26f;
    public float meanIndoorTemperature = 26f;

    [NonSerialized]
    public List<WallThermalSegment> boundaryWalls = new List<WallThermalSegment>();
}


/// <summary>
/// 单个采样点的温度查询结果。
/// </summary>
[Serializable]
public struct TemperatureSamplePoint
{
    public Vector3 worldPosition;
    public int roomId;
    public string roomName;
    public float temperature;
}


/// <summary>
/// 区域均匀采样返回的温度表。
/// </summary>
[Serializable]
public class TemperatureRegionTable
{
    public Vector3 origin;
    public float stepSize;
    public int cols;
    public int rows;
    public float minTemperature;
    public float maxTemperature;
    public float averageTemperature;
    public TemperatureSamplePoint[] samples;


    public TemperatureSamplePoint GetAt(int row, int col)
    {
        if (samples == null || row < 0 || row >= rows || col < 0 || col >= cols)
        {
            return default;
        }

        return samples[row * cols + col];
    }
}


/// <summary>
/// 预计算的常见工况（例如仅全局热源、局部冷热源均关闭）房间温度表缓存。
/// </summary>
[Serializable]
public class PrecomputedGlobalOnlySnapshot
{
    public float globalTemperature;
    public float solarIrradiance;
    public float samplingPrecision;
    public Dictionary<string, TemperatureRegionTable> roomTables = new Dictionary<string, TemperatureRegionTable>();
    public Dictionary<string, float> roomMeanTemperatures = new Dictionary<string, float>();
}


/// <summary>
/// 建筑热学数据提供接口：便于未来直接对接 BuildingSystem，也可使用场景默认采集实现。
/// </summary>
public interface IBuildingThermalProvider
{
    List<WallThermalSegment> GetWallSegments();


    Bounds GetHouseFloorBounds();


    Dictionary<string, Vector3> GetNamedRoomAnchors();


    void SetWallInsulationFactor(string wallId, float insulationFactor);
}


/// <summary>
/// 局部冷热源提供接口：默认从 InteractSystem / AirConditioner 获取，也支持外部注入自定义热源。
/// </summary>
public interface IHeatSourceProvider
{
    List<LocalHeatSource> GetLocalHeatSources();
}
