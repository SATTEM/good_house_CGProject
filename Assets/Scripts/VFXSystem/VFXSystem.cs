using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class VFXSystem : MonoBehaviour, ISubSystem 
{
    public static VFXSystem Instance { get; private set; }
    public SubSystemType SystemType => SubSystemType.VFX;

    [Header("请在这里拖入配置文件")]
    public VFXConfig vfxConfig;
    
    private Dictionary<VFXID, VFXObject> _prefabDict = new Dictionary<VFXID, VFXObject>();
    private Dictionary<VFXID, Queue<VFXObject>> _pool = new Dictionary<VFXID, Queue<VFXObject>>();
    private List<VFXObject> _activeVFX = new List<VFXObject>();
    private Dictionary<VFXObject, VFXRecord> _recordMap = new Dictionary<VFXObject, VFXRecord>();
    private bool _registered;


    private void Awake() 
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }


    private void Start()
    {
        if (MainSystem.Instance != null)
        {
            MainSystem.Instance.RegisterSubSystem(this);
            _registered = MainSystem.Instance.GetSubSystem<VFXSystem>(SubSystemType.VFX) == this;
        }
        BuildPrefabDictionary();
    }

    private void OnDestroy()
    {
        if (_registered && MainSystem.Instance != null)
            MainSystem.Instance.UnregisterSubSystem(this);
        if (Instance == this) Instance = null;
    }


    private void BuildPrefabDictionary() 
    {
        _prefabDict.Clear();
        if (vfxConfig == null) return;
        foreach (var entry in vfxConfig.entries) 
        {
            if (entry.prefab != null) _prefabDict[entry.vfxID] = entry.prefab;
        }
    }


    public VFXObject CreateVFX(VFXDescription description) 
    {
        if (description == null) return null;
        if (!_prefabDict.TryGetValue(description.vfxID, out VFXObject prefab)) 
        {
            Debug.LogError($"[VFXSystem] 找不到 ID 为 {description.vfxID} 的预制体配置！");
            return null;
        }

        if (!_pool.ContainsKey(description.vfxID)) _pool[description.vfxID] = new Queue<VFXObject>();

        VFXObject vfxObject;
        if (_pool[description.vfxID].Count > 0) vfxObject = _pool[description.vfxID].Dequeue();
        else vfxObject = Instantiate(prefab, transform);

        vfxObject.gameObject.SetActive(true);
        vfxObject.Initialize(description);
        _activeVFX.Add(vfxObject);

        // 记录到内存表
        VFXRecord record = new VFXRecord 
        {
            vfxID = description.vfxID,
            position = vfxObject.transform.position,
            rotation = vfxObject.transform.rotation,
            scale = vfxObject.transform.localScale,
            mainColor = description.mainColor,
            playbackSpeed = description.playbackSpeed,
            extraFloatValue = description.extraFloatValue,
            isPlaying = description.playOnCreate,
            points = new List<Vector3>(description.points)
        };
        _recordMap[vfxObject] = record;

        if (description.playOnCreate) vfxObject.Play();
        return vfxObject;
    }


    public void RecycleVFX(VFXObject vfxObject) 
    {
        if (vfxObject == null) return;
        vfxObject.Stop();
        vfxObject.gameObject.SetActive(false);
        _activeVFX.Remove(vfxObject);
        _recordMap.Remove(vfxObject);
        
        if (!_pool.ContainsKey(vfxObject.VfxID)) _pool[vfxObject.VfxID] = new Queue<VFXObject>();
        _pool[vfxObject.VfxID].Enqueue(vfxObject);
    }


    public void ResetToDefault(SystemState newState) { ClearAllActiveVFX(); }
    public void OnSystemStateChange(SystemState newState) { }


    public void ClearAllActiveVFX() 
    {
        List<VFXObject> copy = new List<VFXObject>(_activeVFX);
        foreach (VFXObject vfxObject in copy) RecycleVFX(vfxObject);
        _activeVFX.Clear();
        _recordMap.Clear();
    }


    // ================= 本地存读档接口 =================

    public string SaveToFile(string fileName = "vfx_records.json") 
    {
        VFXSaveData saveData = new VFXSaveData();
        saveData.records = new List<VFXRecord>(_recordMap.Values);
        string path = Path.Combine(Application.persistentDataPath, fileName);
        File.WriteAllText(path, JsonUtility.ToJson(saveData, true));
        Debug.Log($"[VFXSystem] 特效已保存到: {path}");
        return path;
    }


    public void LoadFromFile(string fileName = "vfx_records.json") 
    {
        string path = Path.Combine(Application.persistentDataPath, fileName);
        if (!File.Exists(path)) return;

        VFXSaveData saveData = JsonUtility.FromJson<VFXSaveData>(File.ReadAllText(path));
        if (saveData == null || saveData.records == null) return;

        ClearAllActiveVFX();
        foreach (VFXRecord record in saveData.records) 
        {
            VFXDescription desc = record.ToDescription();
            VFXObject vfxObj = CreateVFX(desc);
            if (vfxObj != null && !record.isPlaying) vfxObj.Stop();
            Destroy(desc);
        }
    }


    public void DeleteSaveFile(string fileName = "vfx_records.json")
    {
        string path = Path.Combine(Application.persistentDataPath, fileName);
        if (File.Exists(path)) File.Delete(path);
    }


    // ================= 脚本分步演示驱动接口 =================

    // 外部系统传入当前步的特效，系统自动清空上一步并生成当前步
    public void UpdateVFXForStep(List<VFXDescription> currentStepDescriptions)
    {
        ClearAllActiveVFX(); 

        if (currentStepDescriptions == null || currentStepDescriptions.Count == 0) return;

        foreach (var desc in currentStepDescriptions)
        {
            CreateVFX(desc);
        }
    }
    
    // 演示结束或中断接口
    public void StopScriptDemo()
    {
        ClearAllActiveVFX();
        Debug.Log("[VFXSystem] 演示模式结束或中断，已清空所有特效。");
    }
}