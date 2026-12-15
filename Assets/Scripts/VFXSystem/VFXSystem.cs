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

    private VFXScriptData _currentScript;
    private int _currentStep = -1;
    private string _currentScriptId;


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


    public void ResetToDefault(SystemState newState) 
    { 
        ClearAllActiveVFX(); 
        ExitScript(); 
    }


    public void OnSystemStateChange(SystemState newState) 
    { 
        if (newState == SystemState.Overview || newState == SystemState.Wander)
        {
            if (_currentScript != null)
            {
                ExitScript();
            }
        }
    }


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

    public void InitScript(string scriptId)
    {
        _currentScriptId = scriptId;
        // 【已修改回标准路径】直接去 StreamingAssets/Demostrations/[scriptId]/VFXScript.json 找文件
        string path = Path.Combine(Application.streamingAssetsPath, "Demostrations", scriptId, "VFXScript.json");
        
        if (!File.Exists(path))
        {
            Debug.LogError($"[VFXSystem] 找不到演示脚本文件: {path}。请检查文件夹层级和拼写！");
            return;
        }

        string json = File.ReadAllText(path);
        _currentScript = JsonUtility.FromJson<VFXScriptData>(json);
        
        ClearAllActiveVFX(); 

        _currentStep = 0;
        LoadStepData(_currentStep); 
        Debug.Log($"[VFXSystem] 演示脚本 {scriptId} 加载成功，处于第0步。");
    }


    public void NextStep() => TryNextStep(_currentScriptId, _currentStep);

    public bool TryNextStep(string scriptId, int expectedStep)
    {
        if (_currentScriptId != scriptId || _currentStep != expectedStep ||
            _currentScript?.steps == null || _currentStep + 1 >= _currentScript.steps.Count)
            return false;

        var next = _currentScript.steps[_currentStep + 1];
        if (next == null) return false;
        // Reject bad effect references before clearing the previous step.
        if (next.vfxList != null)
            foreach (var item in next.vfxList)
                if (item == null || !System.Enum.TryParse(item.vfxID, out VFXID id) ||
                    !_prefabDict.TryGetValue(id, out var prefab) || prefab == null) return false;

        ClearAllActiveVFX();
        LoadStepData(_currentStep + 1);
        _currentStep++;
        Debug.Log($"[VFXSystem] 演示推进一步，当前为第 {_currentStep} 步。");
        return true;
    }

    public void ExitScript()
    {
        _currentScript = null;
        _currentStep = -1;
        _currentScriptId = null;
        ClearAllActiveVFX();
        Debug.Log("[VFXSystem] 已退出脚本演示模式，清空所有特效。");
    }


    private void LoadStepData(int stepIndex)
    {
        if (_currentScript == null || stepIndex >= _currentScript.steps.Count) return;

        var stepData = _currentScript.steps[stepIndex];
        if (stepData.vfxList == null) return;

        foreach (var data in stepData.vfxList)
        {
            VFXDescription desc = ScriptableObject.CreateInstance<VFXDescription>();
            
            if (System.Enum.TryParse(data.vfxID, out VFXID id))
            {
                desc.vfxID = id;
            }
            else
            {
                Debug.LogError($"[VFXSystem] 脚本解析失败：未知的特效 ID '{data.vfxID}'");
                Destroy(desc);
                continue;
            }

            desc.position = (data.position != null && data.position.Length >= 3) ? new Vector3(data.position[0], data.position[1], data.position[2]) : Vector3.zero;
            desc.rotation = (data.rotation != null && data.rotation.Length >= 3) ? Quaternion.Euler(data.rotation[0], data.rotation[1], data.rotation[2]) : Quaternion.identity;
            desc.scale = (data.scale != null && data.scale.Length >= 3) ? new Vector3(data.scale[0], data.scale[1], data.scale[2]) : Vector3.one;
            
            if (!string.IsNullOrEmpty(data.colorHex) && ColorUtility.TryParseHtmlString(data.colorHex, out Color color))
            {
                desc.mainColor = color;
            }
            else
            {
                desc.mainColor = Color.white;
            }
            
            desc.playbackSpeed = data.speed;
            desc.playOnCreate = true;

            desc.points.Clear();
            if (data.points != null)
            {
                foreach (var p in data.points)
                {
                    if (p != null && p.Length >= 3) desc.points.Add(new Vector3(p[0], p[1], p[2]));
                }
            }

            CreateVFX(desc);
            Destroy(desc);
        }
    }

    [System.Serializable]
    private class VFXScriptData
    {
        public List<VFXStepData> steps;
    }

    [System.Serializable]
    private class VFXStepData
    {
        public List<VFXItemData> vfxList;
    }

    [System.Serializable]
    private class VFXItemData
    {
        public string vfxID;
        public float[] position;
        public float[] rotation;
        public float[] scale;
        public string colorHex;
        public float speed;
        public List<float[]> points;
    }
}