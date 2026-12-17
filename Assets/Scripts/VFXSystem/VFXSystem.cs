using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class VFXSystem : MonoBehaviour, ISubSystem
{
    public static VFXSystem Instance { get; private set; }
    public SubSystemType SystemType => SubSystemType.VFX;

    [Header("请在这里拖入配置文件")]
    public VFXConfig vfxConfig;

    private readonly Dictionary<VFXID, VFXObject> _prefabDict = new Dictionary<VFXID, VFXObject>();
    private readonly Dictionary<VFXID, Queue<VFXObject>> _pool = new Dictionary<VFXID, Queue<VFXObject>>();
    private readonly List<VFXObject> _activeVFX = new List<VFXObject>();
    private readonly Dictionary<VFXObject, VFXRecord> _recordMap = new Dictionary<VFXObject, VFXRecord>();

    private List<VFXScriptStep> _loadedScript;
    private List<VFXRecord> _savedActiveRecords;
    private int _currentStep = -1;
    private bool _scriptMode;
    private bool _registered;

    public bool IsScriptMode => _scriptMode;
    public int RemainingSteps => _loadedScript == null ? 0 : Mathf.Max(0, _loadedScript.Count - 1 - _currentStep);
    public int ActiveEffectCount => _activeVFX.Count;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    private void Start()
    {
        if (MainSystem.Instance != null &&
            MainSystem.Instance.GetSubSystem<VFXSystem>(SubSystemType.VFX) == null)
        {
            MainSystem.Instance.RegisterSubSystem(this);
            _registered = true;
        }
        BuildPrefabDictionary();
    }

    private void BuildPrefabDictionary()
    {
        _prefabDict.Clear();
        if (vfxConfig == null) return;
        foreach (var entry in vfxConfig.entries)
        {
            if (entry != null && entry.prefab != null) _prefabDict[entry.vfxID] = entry.prefab;
        }
    }

    public VFXObject CreateVFX(VFXDescription description)
    {
        if (description == null) return null;
        if (_prefabDict.Count == 0) BuildPrefabDictionary();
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

    public VFXObject CreateVFX(VFXRecord record)
    {
        if (record == null) return null;
        VFXDescription description = record.ToDescription();
        VFXObject effect = CreateVFX(description);
        Destroy(description);
        return effect;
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

    public void ResetToDefault(SystemState newState)
    {
        if (_scriptMode) ExitScript();
        else ClearAllActiveVFX();
    }

    public void OnSystemStateChange(SystemState newState)
    {
        if (newState != SystemState.Demostrate && _scriptMode) ExitScript();
    }

    public void ClearAllActiveVFX()
    {
        List<VFXObject> copy = new List<VFXObject>(_activeVFX);
        foreach (VFXObject vfxObject in copy) RecycleVFX(vfxObject);
        _activeVFX.Clear();
        _recordMap.Clear();
    }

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
        if (_scriptMode) return;
        string path = Path.Combine(Application.persistentDataPath, fileName);
        if (!File.Exists(path)) return;

        VFXSaveData saveData = JsonUtility.FromJson<VFXSaveData>(File.ReadAllText(path));
        if (saveData == null || saveData.records == null) return;

        ClearAllActiveVFX();
        foreach (VFXRecord record in saveData.records)
        {
            if (record == null) continue;
            VFXObject vfxObj = CreateVFX(record);
            if (vfxObj != null && !record.isPlaying) vfxObj.Stop();
        }
    }

    public void DeleteSaveFile(string fileName = "vfx_records.json")
    {
        string path = Path.Combine(Application.persistentDataPath, fileName);
        if (File.Exists(path)) File.Delete(path);
    }

    public bool LoadScript(VFXScriptAsset asset, out string error)
    {
        if (_scriptMode) { error = "当前处于脚本演示模式，请先退出脚本。"; return false; }
        if (asset == null || asset.steps == null)
        {
            error = "VFXScriptAsset 或 steps 为空。";
            return false;
        }

        _loadedScript = null;
        if (_prefabDict.Count == 0) BuildPrefabDictionary();
        for (int i = 0; i < asset.steps.Count; i++)
        {
            string stepError;
            if (!ValidateStep(asset.steps[i], out stepError))
            {
                error = $"VFX 时间步 {i} 校验失败：{stepError}";
                return false;
            }
        }

        _loadedScript = new List<VFXScriptStep>(asset.steps);
        error = null;
        return true;
    }

    public bool InitAsScript(out string error)
    {
        if (_scriptMode) { error = "特效系统已处于脚本演示模式。"; return false; }
        if (_loadedScript == null) { error = "尚未加载 VFX 脚本。"; return false; }
        if (_loadedScript.Count == 0) { error = "VFX 脚本没有时间步。"; return false; }
        if (_prefabDict.Count == 0) BuildPrefabDictionary();

        _savedActiveRecords = new List<VFXRecord>();
        foreach (VFXRecord record in _recordMap.Values)
            _savedActiveRecords.Add(CloneRecord(record));
        ClearAllActiveVFX();

        _scriptMode = true;
        _currentStep = 0;
        LoadStepData(0);
        error = null;
        return true;
    }

    public bool PerformScript()
    {
        if (!_scriptMode || _loadedScript == null || _currentStep + 1 >= _loadedScript.Count)
            return false;

        VFXScriptStep next = _loadedScript[_currentStep + 1];
        string error;
        if (!ValidateStep(next, out error))
        {
            Debug.LogWarning($"[VFXSystem] {error}");
            return false;
        }

        ClearAllActiveVFX();
        _currentStep++;
        LoadStepData(_currentStep);
        Debug.Log($"[VFXSystem] 演示推进一步，当前为第 {_currentStep} 步。");
        return true;
    }

    public void ExitScript()
    {
        if (!_scriptMode) return;

        _scriptMode = false;
        _loadedScript = null;
        _currentStep = -1;
        ClearAllActiveVFX();

        List<VFXRecord> saved = _savedActiveRecords;
        _savedActiveRecords = null;
        if (saved != null)
        {
            foreach (VFXRecord record in saved)
            {
                VFXObject restored = CreateVFX(record);
                if (restored != null && !record.isPlaying) restored.Stop();
            }
        }
        Debug.Log("[VFXSystem] 已退出脚本演示模式并恢复原有特效。");
    }

    private bool ValidateStep(VFXScriptStep step, out string error)
    {
        if (step == null || step.vfxList == null)
        {
            error = "时间步或特效列表为空。";
            return false;
        }

        foreach (VFXRecord record in step.vfxList)
        {
            if (record == null || !Enum.IsDefined(typeof(VFXID), record.vfxID))
            {
                error = "特效记录为空或使用了未知 VFX ID。";
                return false;
            }
            if (!_prefabDict.ContainsKey(record.vfxID))
            {
                error = $"缺少 {record.vfxID} 的预制体配置。";
                return false;
            }
        }
        error = null;
        return true;
    }

    private static VFXRecord CloneRecord(VFXRecord source)
    {
        return new VFXRecord
        {
            vfxID = source.vfxID,
            position = source.position,
            rotation = source.rotation,
            scale = source.scale,
            mainColor = source.mainColor,
            playbackSpeed = source.playbackSpeed,
            extraFloatValue = source.extraFloatValue,
            isPlaying = source.isPlaying,
            points = source.points != null ? new List<Vector3>(source.points) : new List<Vector3>()
        };
    }

    private void LoadStepData(int stepIndex)
    {
        if (_loadedScript == null || stepIndex < 0 || stepIndex >= _loadedScript.Count) return;
        VFXScriptStep step = _loadedScript[stepIndex];
        if (step == null || step.vfxList == null) return;

        foreach (VFXRecord record in step.vfxList)
        {
            if (record == null) continue;
            CreateVFX(record);
        }
    }

    private void OnDestroy()
    {
        if (_scriptMode) ExitScript();
        if (_registered && MainSystem.Instance != null)
            MainSystem.Instance.UnregisterSubSystem(this);
        if (Instance == this) Instance = null;
    }
}
