using System;
using System.Collections.Generic;
using UnityEngine;


/// <summary>
/// 室内温度场计算模型。
/// 完整实现：墙体扫描线房间划分 -> 全局/局部热源平衡求解 -> 墙体内外表面温度计算 -> 单点温度查询 / 区域采样表 / 全局热源工况预计算缓存。
/// </summary>
public class IndoorTemperatureCalculator
{
    public const float SOLAR_GAIN_COEFFICIENT = 7.5f;
    public const float WALL_THERMAL_COUPLING = 0.72f;
    public const float LOCAL_SOURCE_MAX_BLEND = 0.78f;
    public const float PRECOMPUTE_TEMP_TOLERANCE = 0.35f;
    public const float PRECOMPUTE_SOLAR_TOLERANCE = 0.15f;

    private readonly ScanlineRoomPartitioner _partitioner = new ScanlineRoomPartitioner();
    private readonly List<WallThermalSegment> _walls = new List<WallThermalSegment>();
    private readonly List<RoomThermalRegion> _rooms = new List<RoomThermalRegion>();
    private readonly List<LocalHeatSource> _activeSources = new List<LocalHeatSource>();
    private readonly List<PrecomputedGlobalOnlySnapshot> _precomputedSnapshots = new List<PrecomputedGlobalOnlySnapshot>();

    private float _lastGlobalTemperature = WeatherState.DEFAULT_GLOBAL_TEMPERATURE;
    private float _lastSolarIrradiance;
    private bool _isBuilt;

    public bool IsBuilt => _isBuilt;
    public IReadOnlyList<RoomThermalRegion> Rooms => _rooms;
    public IReadOnlyList<WallThermalSegment> Walls => _walls;
    public IReadOnlyList<LocalHeatSource> ActiveHeatSources => _activeSources;
    public IReadOnlyList<PrecomputedGlobalOnlySnapshot> PrecomputedSnapshots => _precomputedSnapshots;


    public void BuildTopology(
        List<WallThermalSegment> walls,
        Bounds houseFloorBounds,
        Dictionary<string, Vector3> roomAnchors,
        float scanlineGridResolution = 0.25f)
    {
        _walls.Clear();
        _rooms.Clear();
        _precomputedSnapshots.Clear();

        if (walls != null)
        {
            for (int i = 0; i < walls.Count; i++)
            {
                if (walls[i] != null)
                {
                    _walls.Add(walls[i]);
                }
            }
        }

        List<RoomThermalRegion> builtRooms = _partitioner.BuildRooms(_walls, houseFloorBounds, roomAnchors, scanlineGridResolution);
        _rooms.AddRange(builtRooms);
        _isBuilt = true;
    }


    public void UpdateThermalField(
        float globalTemperature,
        float solarIrradiance,
        Vector3 directionToSun,
        float windSpeed,
        float cloudiness,
        List<LocalHeatSource> localHeatSources)
    {
        _lastGlobalTemperature = globalTemperature;
        _lastSolarIrradiance = Mathf.Max(0f, solarIrradiance);
        _activeSources.Clear();

        if (!_isBuilt)
        {
            return;
        }

        // 1. 绑定局部冷热源到各自所属房间
        Dictionary<int, List<LocalHeatSource>> sourcesByRoom = new Dictionary<int, List<LocalHeatSource>>();
        if (localHeatSources != null)
        {
            for (int i = 0; i < localHeatSources.Count; i++)
            {
                LocalHeatSource src = localHeatSources[i];
                if (src == null || !src.isActive)
                {
                    continue;
                }

                src.roomId = _partitioner.GetRoomIdAt(src.position);
                _activeSources.Add(src);

                if (src.roomId >= 0)
                {
                    if (!sourcesByRoom.TryGetValue(src.roomId, out List<LocalHeatSource> list))
                    {
                        list = new List<LocalHeatSource>();
                        sourcesByRoom[src.roomId] = list;
                    }

                    list.Add(src);
                }
            }
        }

        // 2. 计算每面外墙的等效室外综合温度（气温 + 太阳辐射朝向增益 - 风速对流散热）
        Vector2 sunHorizontal = new Vector2(directionToSun.x, directionToSun.z);
        if (sunHorizontal.sqrMagnitude > 0.0001f)
        {
            sunHorizontal.Normalize();
        }

        float cloudAttenuation = 1f - 0.6f * Mathf.Clamp01(cloudiness);
        float windCoolingFactor = 1f / (1f + 0.08f * Mathf.Max(0f, windSpeed));

        for (int i = 0; i < _walls.Count; i++)
        {
            WallThermalSegment wall = _walls[i];
            if (wall.isExterior)
            {
                float sunFacing = Mathf.Max(0f, Vector2.Dot(wall.outwardNormalXZ, sunHorizontal));
                float solarDelta = SOLAR_GAIN_COEFFICIENT * _lastSolarIrradiance * cloudAttenuation * (0.25f + 0.75f * sunFacing) * windCoolingFactor;
                wall.outerTemperature = globalTemperature + solarDelta;
            }
            else
            {
                wall.outerTemperature = globalTemperature;
            }
        }

        // 3. 高斯-赛德尔迭代求解每个房间的稳态平均室内温度（综合外墙传热、邻室传热与局部冷热源）
        float[] roomTemps = new float[_rooms.Count];
        for (int i = 0; i < _rooms.Count; i++)
        {
            roomTemps[i] = globalTemperature;
        }

        const int SOLVER_ITERATIONS = 6;
        for (int iter = 0; iter < SOLVER_ITERATIONS; iter++)
        {
            for (int r = 0; r < _rooms.Count; r++)
            {
                RoomThermalRegion room = _rooms[r];
                float weightedTempSum = 0f;
                float totalConductance = 0f;

                // 屋顶/地板微弱背景导热兜底，保证即使无外墙的内室也有稳定解
                float roofConductance = 0.25f;
                float roofSolAirTemp = globalTemperature + SOLAR_GAIN_COEFFICIENT * 0.45f * _lastSolarIrradiance * cloudAttenuation * windCoolingFactor;
                weightedTempSum += roofConductance * roofSolAirTemp;
                totalConductance += roofConductance;

                for (int w = 0; w < room.boundaryWalls.Count; w++)
                {
                    WallThermalSegment wall = room.boundaryWalls[w];
                    float sharedSpan = EstimateSharedWallSpan(room, wall);
                    float conductance = wall.GetTransmittance() * Mathf.Max(0.4f, sharedSpan);

                    if (wall.isExterior)
                    {
                        weightedTempSum += conductance * wall.outerTemperature;
                        totalConductance += conductance;
                    }
                    else
                    {
                        List<int> oppositeRooms = wall.sideARoomIds.Contains(room.roomId) ? wall.sideBRoomIds : wall.sideARoomIds;
                        if (oppositeRooms != null && oppositeRooms.Count > 0)
                        {
                            float oppSum = 0f;
                            int oppCount = 0;
                            for (int o = 0; o < oppositeRooms.Count; o++)
                            {
                                int otherRoomId = oppositeRooms[o];
                                if (otherRoomId >= 0 && otherRoomId < roomTemps.Length && otherRoomId != room.roomId)
                                {
                                    oppSum += roomTemps[otherRoomId];
                                    oppCount++;
                                }
                            }

                            if (oppCount > 0)
                            {
                                weightedTempSum += conductance * (oppSum / oppCount);
                                totalConductance += conductance;
                            }
                        }
                    }
                }

                if (sourcesByRoom.TryGetValue(room.roomId, out List<LocalHeatSource> roomSources))
                {
                    for (int s = 0; s < roomSources.Count; s++)
                    {
                        LocalHeatSource src = roomSources[s];
                        float sourceConductance = Mathf.Max(0.2f, src.powerWeight) * 3.5f;
                        weightedTempSum += sourceConductance * src.temperature;
                        totalConductance += sourceConductance;
                    }
                }

                roomTemps[r] = totalConductance > 0.0001f ? weightedTempSum / totalConductance : globalTemperature;
            }
        }

        for (int r = 0; r < _rooms.Count; r++)
        {
            _rooms[r].meanIndoorTemperature = roomTemps[r];
        }

        // 4. 根据房间温度与隔热因子计算每面墙体的内/外两面温度
        for (int i = 0; i < _walls.Count; i++)
        {
            WallThermalSegment wall = _walls[i];
            float transmittance = wall.GetTransmittance();

            if (wall.isExterior)
            {
                float avgInsideTemp = ComputeAverageRoomTemp(wall.sideARoomIds, wall.sideBRoomIds, roomTemps, globalTemperature);
                wall.innerTemperature = Mathf.Lerp(avgInsideTemp, wall.outerTemperature, transmittance * WALL_THERMAL_COUPLING);
            }
            else
            {
                float tempA = ComputeSingleSideRoomTemp(wall.sideARoomIds, roomTemps, globalTemperature);
                float tempB = ComputeSingleSideRoomTemp(wall.sideBRoomIds, roomTemps, globalTemperature);
                wall.outerTemperature = Mathf.Lerp(tempA, tempB, 0.5f * transmittance);
                wall.innerTemperature = Mathf.Lerp(tempB, tempA, 0.5f * transmittance);
            }
        }

        // 5. 汇总每个房间的东/西/南/北四面墙体内表面温度，供点温度双线性模型使用
        for (int r = 0; r < _rooms.Count; r++)
        {
            ComputeRoomDirectionalWallTemps(_rooms[r], roomTemps);
        }
    }


    public float GetPointTemperature(Vector3 worldPoint)
    {
        if (!_isBuilt)
        {
            return _lastGlobalTemperature;
        }

        int roomId = _partitioner.GetRoomIdAt(worldPoint);
        if (roomId < 0 || !_partitioner.TryGetRoomById(roomId, out RoomThermalRegion room))
        {
            return _lastGlobalTemperature;
        }

        // 房间内归一化坐标 (u, v) in [0, 1]
        float u = room.xzBounds.width > 0.001f
            ? Mathf.Clamp01((worldPoint.x - room.xzBounds.xMin) / room.xzBounds.width)
            : 0.5f;
        float v = room.xzBounds.height > 0.001f
            ? Mathf.Clamp01((worldPoint.z - room.xzBounds.yMin) / room.xzBounds.height)
            : 0.5f;

        // 基于四面墙体温度的双线性边界插值场
        float tempHorizontal = Mathf.Lerp(room.westWallTemperature, room.eastWallTemperature, u);
        float tempVertical = Mathf.Lerp(room.southWallTemperature, room.northWallTemperature, v);
        float wallDrivenTemp = 0.5f * (tempHorizontal + tempVertical);

        // 叠加本房间内活跃局部冷热源的径向扩散场
        float localWeightedSum = 0f;
        float localWeightTotal = 0f;
        float maxProximity = 0f;

        for (int i = 0; i < _activeSources.Count; i++)
        {
            LocalHeatSource src = _activeSources[i];
            if (!src.isActive || src.roomId != roomId)
            {
                continue;
            }

            float dist = Vector2.Distance(new Vector2(worldPoint.x, worldPoint.z), new Vector2(src.position.x, src.position.z));
            float radius = Mathf.Max(0.8f, src.influenceRadius);
            float sigma = radius * 0.55f;
            float falloff = Mathf.Exp(-(dist * dist) / (2f * sigma * sigma));
            float weight = falloff * Mathf.Max(0.2f, src.powerWeight);

            localWeightedSum += src.temperature * weight;
            localWeightTotal += weight;
            if (falloff > maxProximity)
            {
                maxProximity = falloff;
            }
        }

        if (localWeightTotal <= 0.0001f)
        {
            return wallDrivenTemp;
        }

        float localSourceTemp = localWeightedSum / localWeightTotal;
        float blend = Mathf.Clamp01(maxProximity * LOCAL_SOURCE_MAX_BLEND);
        return Mathf.Lerp(wallDrivenTemp, localSourceTemp, blend);
    }


    public bool TryGetRoomMeanTemperature(string roomName, out float temperature)
    {
        if (_partitioner.TryGetRoomByName(roomName, out RoomThermalRegion room))
        {
            temperature = room.meanIndoorTemperature;
            return true;
        }

        temperature = _lastGlobalTemperature;
        return false;
    }


    public TemperatureRegionTable GetRegionTemperatures(Vector3 minCorner, Vector3 maxCorner, float precision)
    {
        float step = Mathf.Max(0.1f, precision);
        float minX = Mathf.Min(minCorner.x, maxCorner.x);
        float maxX = Mathf.Max(minCorner.x, maxCorner.x);
        float minZ = Mathf.Min(minCorner.z, maxCorner.z);
        float maxZ = Mathf.Max(minCorner.z, maxCorner.z);
        float sampleY = (minCorner.y + maxCorner.y) * 0.5f;

        int cols = Mathf.Max(1, Mathf.FloorToInt((maxX - minX) / step) + 1);
        int rows = Mathf.Max(1, Mathf.FloorToInt((maxZ - minZ) / step) + 1);

        TemperatureSamplePoint[] samples = new TemperatureSamplePoint[rows * cols];
        float minTemp = float.MaxValue;
        float maxTemp = float.MinValue;
        double sumTemp = 0d;

        for (int r = 0; r < rows; r++)
        {
            float z = Mathf.Min(minZ + r * step, maxZ);
            for (int c = 0; c < cols; c++)
            {
                float x = Mathf.Min(minX + c * step, maxX);
                Vector3 pos = new Vector3(x, sampleY, z);
                int roomId = _partitioner.GetRoomIdAt(pos);
                string roomName = roomId >= 0 && _partitioner.TryGetRoomById(roomId, out RoomThermalRegion room)
                    ? room.roomName
                    : "Outdoor";

                float temp = GetPointTemperature(pos);
                samples[r * cols + c] = new TemperatureSamplePoint
                {
                    worldPosition = pos,
                    roomId = roomId,
                    roomName = roomName,
                    temperature = temp
                };

                if (temp < minTemp) minTemp = temp;
                if (temp > maxTemp) maxTemp = temp;
                sumTemp += temp;
            }
        }

        return new TemperatureRegionTable
        {
            origin = new Vector3(minX, sampleY, minZ),
            stepSize = step,
            cols = cols,
            rows = rows,
            minTemperature = samples.Length > 0 ? minTemp : _lastGlobalTemperature,
            maxTemperature = samples.Length > 0 ? maxTemp : _lastGlobalTemperature,
            averageTemperature = samples.Length > 0 ? (float)(sumTemp / samples.Length) : _lastGlobalTemperature,
            samples = samples
        };
    }


    public TemperatureRegionTable GetRoomTemperatureTable(string roomName, float precision = 0.5f)
    {
        if (!_partitioner.TryGetRoomByName(roomName, out RoomThermalRegion room))
        {
            return null;
        }

        // 若当前没有活跃局部冷热源，优先命中预计算缓存表
        if (_activeSources.Count == 0 &&
            TryGetPrecomputedGlobalOnlyTable(roomName, _lastGlobalTemperature, _lastSolarIrradiance, precision, out TemperatureRegionTable cached))
        {
            return cached;
        }

        Vector3 minCorner = new Vector3(room.xzBounds.xMin, room.center.y, room.xzBounds.yMin);
        Vector3 maxCorner = new Vector3(room.xzBounds.xMax, room.center.y, room.xzBounds.yMax);
        return GetRegionTemperatures(minCorner, maxCorner, precision);
    }


    /// <summary>
    /// 预先计算常见工况（仅有全局热源、所有局部冷热源均关闭）下的各房间温度表并缓存。
    /// </summary>
    public void PrecomputeGlobalOnlyRoomTables(
        float[] referenceGlobalTemperatures,
        float referenceSolarIrradiance = 0.8f,
        Vector3? referenceSunDirection = null,
        float samplingPrecision = 0.5f)
    {
        _precomputedSnapshots.Clear();

        if (!_isBuilt || referenceGlobalTemperatures == null || referenceGlobalTemperatures.Length == 0)
        {
            return;
        }

        Vector3 sunDir = referenceSunDirection.HasValue ? referenceSunDirection.Value : new Vector3(0.4f, 0.7f, -0.55f).normalized;
        List<LocalHeatSource> emptySources = new List<LocalHeatSource>();

        // 备份当前热场状态，预计算完成后无副作用恢复
        float savedGlobalTemp = _lastGlobalTemperature;
        float savedSolar = _lastSolarIrradiance;
        List<LocalHeatSource> savedSources = new List<LocalHeatSource>(_activeSources);

        for (int i = 0; i < referenceGlobalTemperatures.Length; i++)
        {
            float refTemp = referenceGlobalTemperatures[i];
            UpdateThermalField(refTemp, referenceSolarIrradiance, sunDir, 2.5f, 0.15f, emptySources);

            PrecomputedGlobalOnlySnapshot snapshot = new PrecomputedGlobalOnlySnapshot
            {
                globalTemperature = refTemp,
                solarIrradiance = referenceSolarIrradiance,
                samplingPrecision = samplingPrecision
            };

            for (int r = 0; r < _rooms.Count; r++)
            {
                RoomThermalRegion room = _rooms[r];
                Vector3 minCorner = new Vector3(room.xzBounds.xMin, room.center.y, room.xzBounds.yMin);
                Vector3 maxCorner = new Vector3(room.xzBounds.xMax, room.center.y, room.xzBounds.yMax);
                snapshot.roomTables[room.roomName] = GetRegionTemperatures(minCorner, maxCorner, samplingPrecision);
                snapshot.roomMeanTemperatures[room.roomName] = room.meanIndoorTemperature;
            }

            _precomputedSnapshots.Add(snapshot);
        }

        // 恢复原实时热场
        UpdateThermalField(savedGlobalTemp, savedSolar, sunDir, 2.5f, 0.15f, savedSources);
    }


    public bool TryGetPrecomputedGlobalOnlyTable(
        string roomName,
        float globalTemperature,
        float solarIrradiance,
        float precision,
        out TemperatureRegionTable table)
    {
        for (int i = 0; i < _precomputedSnapshots.Count; i++)
        {
            PrecomputedGlobalOnlySnapshot snap = _precomputedSnapshots[i];
            if (Mathf.Abs(snap.globalTemperature - globalTemperature) <= PRECOMPUTE_TEMP_TOLERANCE &&
                Mathf.Abs(snap.solarIrradiance - solarIrradiance) <= PRECOMPUTE_SOLAR_TOLERANCE &&
                Mathf.Abs(snap.samplingPrecision - precision) <= 0.05f &&
                snap.roomTables.TryGetValue(roomName, out table))
            {
                return true;
            }
        }

        table = null;
        return false;
    }


    public int FindRoomId(Vector3 worldPoint)
    {
        return _partitioner.GetRoomIdAt(worldPoint);
    }


    public string FindRoomName(Vector3 worldPoint)
    {
        int id = _partitioner.GetRoomIdAt(worldPoint);
        if (id >= 0 && _partitioner.TryGetRoomById(id, out RoomThermalRegion room))
        {
            return room.roomName;
        }

        return "Outdoor";
    }


    private void ComputeRoomDirectionalWallTemps(RoomThermalRegion room, float[] roomTemps)
    {
        float northSum = 0f, northW = 0f;
        float southSum = 0f, southW = 0f;
        float eastSum = 0f, eastW = 0f;
        float westSum = 0f, westW = 0f;

        for (int i = 0; i < room.boundaryWalls.Count; i++)
        {
            WallThermalSegment wall = room.boundaryWalls[i];
            float wallSurfaceForRoom = GetWallSurfaceTemperatureForRoom(wall, room.roomId, roomTemps);
            float weight = Mathf.Max(0.3f, EstimateSharedWallSpan(room, wall));

            Vector3 diff = wall.worldBounds.center - room.center;
            if (wall.worldBounds.size.x >= wall.worldBounds.size.z)
            {
                if (diff.z >= 0f)
                {
                    northSum += wallSurfaceForRoom * weight;
                    northW += weight;
                }
                else
                {
                    southSum += wallSurfaceForRoom * weight;
                    southW += weight;
                }
            }
            else
            {
                if (diff.x >= 0f)
                {
                    eastSum += wallSurfaceForRoom * weight;
                    eastW += weight;
                }
                else
                {
                    westSum += wallSurfaceForRoom * weight;
                    westW += weight;
                }
            }
        }

        room.northWallTemperature = northW > 0f ? northSum / northW : room.meanIndoorTemperature;
        room.southWallTemperature = southW > 0f ? southSum / southW : room.meanIndoorTemperature;
        room.eastWallTemperature = eastW > 0f ? eastSum / eastW : room.meanIndoorTemperature;
        room.westWallTemperature = westW > 0f ? westSum / westW : room.meanIndoorTemperature;
    }


    private static float GetWallSurfaceTemperatureForRoom(WallThermalSegment wall, int roomId, float[] roomTemps)
    {
        float roomTemp = roomId >= 0 && roomId < roomTemps.Length ? roomTemps[roomId] : wall.innerTemperature;
        float transmittance = wall.GetTransmittance();

        if (wall.isExterior)
        {
            return Mathf.Lerp(roomTemp, wall.outerTemperature, transmittance * WALL_THERMAL_COUPLING);
        }

        List<int> opposite = wall.sideARoomIds.Contains(roomId) ? wall.sideBRoomIds : wall.sideARoomIds;
        float otherTemp = ComputeSingleSideRoomTemp(opposite, roomTemps, roomTemp);
        return Mathf.Lerp(roomTemp, otherTemp, 0.5f * transmittance);
    }


    private static float EstimateSharedWallSpan(RoomThermalRegion room, WallThermalSegment wall)
    {
        Bounds wb = wall.worldBounds;
        if (wb.size.x >= wb.size.z)
        {
            float overlap = Mathf.Min(room.xzBounds.xMax, wb.max.x) - Mathf.Max(room.xzBounds.xMin, wb.min.x);
            return Mathf.Max(0.3f, overlap);
        }

        float overlapZ = Mathf.Min(room.xzBounds.yMax, wb.max.z) - Mathf.Max(room.xzBounds.yMin, wb.min.z);
        return Mathf.Max(0.3f, overlapZ);
    }


    private static float ComputeSingleSideRoomTemp(List<int> roomIds, float[] roomTemps, float fallback)
    {
        if (roomIds == null || roomIds.Count == 0)
        {
            return fallback;
        }

        float sum = 0f;
        int count = 0;
        for (int i = 0; i < roomIds.Count; i++)
        {
            int id = roomIds[i];
            if (id >= 0 && id < roomTemps.Length)
            {
                sum += roomTemps[id];
                count++;
            }
        }

        return count > 0 ? sum / count : fallback;
    }


    private static float ComputeAverageRoomTemp(List<int> sideA, List<int> sideB, float[] roomTemps, float fallback)
    {
        float sum = 0f;
        int count = 0;

        if (sideA != null)
        {
            for (int i = 0; i < sideA.Count; i++)
            {
                int id = sideA[i];
                if (id >= 0 && id < roomTemps.Length)
                {
                    sum += roomTemps[id];
                    count++;
                }
            }
        }

        if (sideB != null)
        {
            for (int i = 0; i < sideB.Count; i++)
            {
                int id = sideB[i];
                if (id >= 0 && id < roomTemps.Length)
                {
                    sum += roomTemps[id];
                    count++;
                }
            }
        }

        return count > 0 ? sum / count : fallback;
    }
}
