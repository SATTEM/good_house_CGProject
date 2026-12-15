using System.Collections.Generic;
using System.IO;
using UnityEngine;

[System.Serializable]
public class ScriptMetaInfo
{
    public string scriptName;
    public string description;
    public int length;
}

public class DemostrationSystem : MonoBehaviour, ISubSystem
{
    public static DemostrationSystem Instance { get; private set; }
    public SubSystemType SystemType => SubSystemType.Demostrate;

    private Dictionary<string, ScriptMetaInfo> _scriptMetaInfos = new Dictionary<string, ScriptMetaInfo>();
    private string _currentScriptId = null;
    private int _currentStep = -1;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    private void Start()
    {
        if (MainSystem.Instance != null) MainSystem.Instance.RegisterSubSystem(this);
        FetchScriptInfos();
    }

    public void ResetToDefault(SystemState newState) { Terminate(); }

    public void OnSystemStateChange(SystemState newState)
    {
        if (newState != SystemState.Demostrate && _currentStep != -1) Terminate();
    }

    public void FetchScriptInfos()
    {
        _scriptMetaInfos.Clear();
        string basePath = Path.Combine(Application.streamingAssetsPath, "Demostrations");
        if (!Directory.Exists(basePath)) return;

        string[] directories = Directory.GetDirectories(basePath);
        foreach (string dir in directories)
        {
            string scriptId = Path.GetFileName(dir);
            string metaPath = Path.Combine(dir, "Demostrate.json");
            if (File.Exists(metaPath))
            {
                string json = File.ReadAllText(metaPath);
                ScriptMetaInfo info = JsonUtility.FromJson<ScriptMetaInfo>(json);
                if (info != null) _scriptMetaInfos[scriptId] = info;
            }
        }
        Debug.Log($"[DemostrationSystem] 扫描完成，共找到 {_scriptMetaInfos.Count} 个演示脚本。");
    }

    public Dictionary<string, ScriptMetaInfo> GetScriptInfos() { return _scriptMetaInfos; }

    public void LoadScript(string scriptId)
    {
        if (!_scriptMetaInfos.ContainsKey(scriptId)) return;
        _currentScriptId = scriptId;
        VFXSystem.Instance.InitScript(scriptId);
        _currentStep = 0;
        Debug.Log($"[DemostrationSystem] 成功加载并初始化脚本: {scriptId}");
    }

    public void Next() => TryNext(out _);

    public bool TryNext(out int completedStep)
    {
        completedStep = _currentStep;
        if (_currentScriptId == null || _currentStep < 0 ||
            !_scriptMetaInfos.TryGetValue(_currentScriptId, out var info) || info == null ||
            _currentStep >= info.length || VFXSystem.Instance == null ||
            !VFXSystem.Instance.TryNextStep(_currentScriptId, _currentStep)) return false;

        completedStep = ++_currentStep;
        Debug.Log($"[DemostrationSystem] 推进到时间步: {_currentStep}");
        return true;
    }

    public void Terminate()
    {
        if (_currentScriptId == null) return;
        VFXSystem.Instance.ExitScript();
        _currentScriptId = null;
        _currentStep = -1;
        Debug.Log("[DemostrationSystem] 演示已终止，恢复原状。");
    }
}