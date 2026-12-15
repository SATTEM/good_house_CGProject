using System.Collections.Generic;
using UnityEngine;


/// <summary>
/// 默认场景建筑热学数据采集器。
/// 当尚未接入外部 BuildingSystem 时，自动扫描场景中 ID 表规定的墙体（ExteriorWall 及 4 组内墙）与 8 个房间锚点。
/// 待 BuildingSystem 完成后，可调用 EnvironmentSystem.SetBuildingThermalProvider() 无缝替换，或直接同步隔热因子。
/// </summary>
public class DefaultSceneBuildingThermalProvider : IBuildingThermalProvider
{
    private static readonly string[] WALL_OBJECT_NAMES = new string[]
    {
        "ExteriorWall",
        "BottomLeftWall",
        "BottomRightWall",
        "TopLeftWall",
        "TopRightWall"
    };

    private static readonly string[] ROOM_SECTION_NAMES = new string[]
    {
        "TopLeft",
        "TopMiddle",
        "TopRight",
        "MiddleLeft",
        "MiddleRight",
        "BottomLeft",
        "BottomMiddle",
        "BottomRight"
    };

    private readonly float _defaultExteriorInsulation;
    private readonly float _defaultInteriorInsulation;
    private readonly Dictionary<string, float> _customInsulationByWallId = new Dictionary<string, float>();


    public DefaultSceneBuildingThermalProvider(float defaultExteriorInsulation = 0.65f, float defaultInteriorInsulation = 0.45f)
    {
        _defaultExteriorInsulation = Mathf.Clamp01(defaultExteriorInsulation);
        _defaultInteriorInsulation = Mathf.Clamp01(defaultInteriorInsulation);
    }


    public void SetWallInsulationFactor(string wallId, float insulationFactor)
    {
        if (string.IsNullOrEmpty(wallId))
        {
            return;
        }

        _customInsulationByWallId[wallId] = Mathf.Clamp01(insulationFactor);
    }


    public List<WallThermalSegment> GetWallSegments()
    {
        List<WallThermalSegment> segments = new List<WallThermalSegment>();
        GameObject houseRoot = GameObject.Find("House");

        for (int i = 0; i < WALL_OBJECT_NAMES.Length; i++)
        {
            string wallName = WALL_OBJECT_NAMES[i];
            GameObject wallObj = FindNamedObject(houseRoot != null ? houseRoot.transform : null, wallName);
            if (wallObj == null)
            {
                continue;
            }

            bool isExterior = wallName == "ExteriorWall";
            float insulation = GetInsulationForWall(wallName, isExterior);

            BoxCollider[] boxColliders = wallObj.GetComponentsInChildren<BoxCollider>(true);
            if (boxColliders != null && boxColliders.Length > 0)
            {
                for (int c = 0; c < boxColliders.Length; c++)
                {
                    BoxCollider box = boxColliders[c];
                    if (box == null)
                    {
                        continue;
                    }

                    segments.Add(new WallThermalSegment
                    {
                        wallId = $"{wallName}_{c}",
                        worldBounds = ComputeWorldBounds(box),
                        isExterior = isExterior,
                        insulationFactor = insulation
                    });
                }
            }
            else
            {
                Renderer[] renderers = wallObj.GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < renderers.Length; r++)
                {
                    segments.Add(new WallThermalSegment
                    {
                        wallId = $"{wallName}_R{r}",
                        worldBounds = renderers[r].bounds,
                        isExterior = isExterior,
                        insulationFactor = insulation
                    });
                }
            }
        }

        return segments;
    }


    private static GameObject FindNamedObject(Transform preferredRoot, string targetName)
    {
        if (preferredRoot != null)
        {
            Transform found = FindTransformRecursive(preferredRoot, targetName);
            if (found != null)
            {
                return found.gameObject;
            }
        }

        return GameObject.Find(targetName);
    }


    private static Transform FindTransformRecursive(Transform parent, string targetName)
    {
        if (parent == null)
        {
            return null;
        }

        if (parent.name == targetName)
        {
            return parent;
        }

        for (int i = 0; i < parent.childCount; i++)
        {
            Transform hit = FindTransformRecursive(parent.GetChild(i), targetName);
            if (hit != null)
            {
                return hit;
            }
        }

        return null;
    }


    public Bounds GetHouseFloorBounds()
    {
        GameObject floorObj = GameObject.Find("Floor");
        if (floorObj != null)
        {
            Collider col = floorObj.GetComponent<Collider>();
            if (col != null)
            {
                return col.bounds;
            }

            Renderer rend = floorObj.GetComponentInChildren<Renderer>();
            if (rend != null)
            {
                return rend.bounds;
            }
        }

        List<WallThermalSegment> walls = GetWallSegments();
        if (walls.Count > 0)
        {
            Bounds combined = walls[0].worldBounds;
            for (int i = 1; i < walls.Count; i++)
            {
                combined.Encapsulate(walls[i].worldBounds);
            }

            return combined;
        }

        // 兜底为 HouseMain 实测外墙范围
        return new Bounds(new Vector3(-0.4f, 1.4f, -2.47f), new Vector3(11.8f, 2.8f, 9.6f));
    }


    public Dictionary<string, Vector3> GetNamedRoomAnchors()
    {
        Dictionary<string, Vector3> anchors = new Dictionary<string, Vector3>();

        for (int i = 0; i < ROOM_SECTION_NAMES.Length; i++)
        {
            string sectionName = ROOM_SECTION_NAMES[i];
            GameObject sectionObj = GameObject.Find(sectionName);
            if (sectionObj == null)
            {
                continue;
            }

            // 以该房间分组下所有家具渲染包围盒的平均中心作为房间锚点
            Renderer[] renderers = sectionObj.GetComponentsInChildren<Renderer>();
            if (renderers != null && renderers.Length > 0)
            {
                Vector3 sum = Vector3.zero;
                for (int r = 0; r < renderers.Length; r++)
                {
                    sum += renderers[r].bounds.center;
                }

                anchors[sectionName] = sum / renderers.Length;
            }
            else
            {
                anchors[sectionName] = sectionObj.transform.position;
            }
        }

        return anchors;
    }


    private float GetInsulationForWall(string wallName, bool isExterior)
    {
        if (_customInsulationByWallId.TryGetValue(wallName, out float custom))
        {
            return custom;
        }

        return isExterior ? _defaultExteriorInsulation : _defaultInteriorInsulation;
    }


    private static Bounds ComputeWorldBounds(BoxCollider box)
    {
        Transform t = box.transform;
        Vector3 worldCenter = t.TransformPoint(box.center);
        Vector3 half = box.size * 0.5f;

        Vector3 axisX = t.TransformVector(new Vector3(half.x, 0f, 0f));
        Vector3 axisY = t.TransformVector(new Vector3(0f, half.y, 0f));
        Vector3 axisZ = t.TransformVector(new Vector3(0f, 0f, half.z));

        Vector3 worldExtents = new Vector3(
            Mathf.Abs(axisX.x) + Mathf.Abs(axisY.x) + Mathf.Abs(axisZ.x),
            Mathf.Abs(axisX.y) + Mathf.Abs(axisY.y) + Mathf.Abs(axisZ.y),
            Mathf.Abs(axisX.z) + Mathf.Abs(axisY.z) + Mathf.Abs(axisZ.z)
        );

        return new Bounds(worldCenter, worldExtents * 2f);
    }
}


/// <summary>
/// 默认交互系统冷热源采集器。
/// 通过 InteractSystem.Instance 查询所有空调对象状态（switch_state 与目标温度 value），
/// 并从空调子物体 Indoor/HeatSource 获取热源世界坐标。
/// </summary>
public class DefaultInteractHeatSourceProvider : IHeatSourceProvider
{
    public List<LocalHeatSource> GetLocalHeatSources()
    {
        List<LocalHeatSource> sources = new List<LocalHeatSource>();
        AirConditioner[] conditioners = Object.FindObjectsOfType<AirConditioner>();

        for (int i = 0; i < conditioners.Length; i++)
        {
            AirConditioner ac = conditioners[i];
            if (ac == null)
            {
                continue;
            }

            string id = ac.GetID();
            bool isOn = ac.switch_state;
            float targetTemp = ac.value;

            // 优先通过 InteractSystem 统一接口读取状态，符合“外部系统通过交互系统通信”的规范
            if (InteractSystem.Instance != null && !string.IsNullOrEmpty(id))
            {
                Dictionary<string, float> stateDict = InteractSystem.Instance.GetItemState(id);
                if (stateDict != null)
                {
                    if (stateDict.TryGetValue("switch_state", out float switchVal))
                    {
                        isOn = switchVal > 0.5f;
                    }

                    if (stateDict.TryGetValue("value", out float tempVal))
                    {
                        targetTemp = tempVal;
                    }
                }
            }

            Transform heatSourceTransform = ac.transform.Find("Indoor/HeatSource");
            if (heatSourceTransform == null)
            {
                heatSourceTransform = ac.transform.Find("Indoor");
            }

            Vector3 worldPos = heatSourceTransform != null ? heatSourceTransform.position : ac.transform.position;

            sources.Add(new LocalHeatSource
            {
                sourceId = string.IsNullOrEmpty(id) ? ac.name : id,
                position = worldPos,
                temperature = targetTemp,
                powerWeight = 2.8f,
                influenceRadius = 4.5f,
                isActive = isOn
            });
        }

        return sources;
    }
}
