using System;
using System.Collections.Generic;
using System.IO;
using GoodHouse.Cameras;
using GoodHouse.UI;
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
    private readonly List<string> _openedWindows = new List<string>();
    private readonly List<Renderer> _hiddenRoof = new List<Renderer>();

    // Solar 演示专用机位列表：0=西墙，1=东墙，2=北墙
    private readonly Vector3[] _solarCamPositions = new Vector3[]
    {
        new Vector3(-10f, 3.5f, -1f),
        new Vector3(10f, 3.5f, 2f),
        new Vector3(1f, 3.5f, -10f)
    };
    private readonly Vector3[] _solarCamLookAt = new Vector3[]
    {
        new Vector3(-5f, 1.5f, -1f),
        new Vector3(5f, 1.5f, 2f),
        new Vector3(1.5f, 1.5f, -4f)
    };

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

        Terminate();
        _currentScriptId = scriptId;

        if (string.Equals(scriptId, "Ventilation", StringComparison.OrdinalIgnoreCase))
        {
            HideRoof();
            OpenAllWindows();
        }
        else if (string.Equals(scriptId, "Solar", StringComparison.OrdinalIgnoreCase))
        {
            SetSolarCamera(0);
        }

        if (VFXSystem.Instance != null) VFXSystem.Instance.InitScript(scriptId);
        _currentStep = 0;
        Debug.Log($"[DemostrationSystem] 成功加载并初始化脚本: {scriptId}");
    }

    public void Next()
    {
        if (_currentScriptId == null || _currentStep == -1) return;
        ScriptMetaInfo info = _scriptMetaInfos[_currentScriptId];
        if (_currentStep >= info.length) return;

        _currentStep++;
        if (VFXSystem.Instance != null) VFXSystem.Instance.NextStep();

        if (string.Equals(_currentScriptId, "Solar", StringComparison.OrdinalIgnoreCase))
        {
            int stepIndex = Mathf.Clamp(_currentStep, 0, _solarCamPositions.Length - 1);
            SetSolarCamera(stepIndex);
        }

        Debug.Log($"[DemostrationSystem] 推进到时间步: {_currentStep}");
    }

    public void Terminate()
    {
        if (_currentScriptId != null)
        {
            if (VFXSystem.Instance != null) VFXSystem.Instance.ExitScript();
            CloseOpenedWindows();
            RestoreRoof();
            _currentScriptId = null;
            _currentStep = -1;
            Debug.Log("[DemostrationSystem] 演示已终止，恢复原状。");
        }
        else
        {
            CloseOpenedWindows();
            RestoreRoof();
        }
    }

    private void SetSolarCamera(int stepIndex)
    {
        if (stepIndex < 0 || stepIndex >= _solarCamPositions.Length) return;

        var cameraSystem = MainSystem.Instance == null ? null :
            MainSystem.Instance.GetSubSystem<CameraSystem>(SubSystemType.Camera);

        Vector3 pos = _solarCamPositions[stepIndex];
        Vector3 lookAt = _solarCamLookAt[stepIndex];
        Quaternion rot = Quaternion.LookRotation(lookAt - pos);

        if (cameraSystem != null) cameraSystem.Set(pos, rot);
        else if (Camera.main != null) Camera.main.transform.SetPositionAndRotation(pos, rot);
    }

    private void HideRoof()
    {
        var building = MainSystem.Instance == null ? null :
            MainSystem.Instance.GetSubSystem<IHouseBuildingView>(SubSystemType.Building);

        if (building != null)
        {
            building.SetRoofVisible(false);
            return;
        }

        _hiddenRoof.Clear();
        foreach (var node in FindObjectsOfType<Transform>())
        {
            if (node.name == "Roof" || node.name == "RoofTop" || node.name == "RoofBottom" || node.name == "RoofSide")
            {
                foreach (var renderer in node.GetComponentsInChildren<Renderer>())
                {
                    if (renderer.enabled)
                    {
                        _hiddenRoof.Add(renderer);
                        renderer.enabled = false;
                    }
                }
            }
        }
        Debug.Log($"[DemostrationSystem] 已隐藏屋顶 {_hiddenRoof.Count} 个渲染器。");
    }

    private void RestoreRoof()
    {
        var building = MainSystem.Instance == null ? null :
            MainSystem.Instance.GetSubSystem<IHouseBuildingView>(SubSystemType.Building);

        if (building != null)
        {
            building.SetRoofVisible(true);
            return;
        }

        foreach (var renderer in _hiddenRoof)
            if (renderer != null) renderer.enabled = true;
        _hiddenRoof.Clear();
    }

    private void OpenAllWindows()
    {
        _openedWindows.Clear();
        if (InteractSystem.Instance == null) return;

        List<string> allIds = InteractSystem.Instance.GetItemsInRange(Vector3.zero, float.MaxValue, float.MaxValue);
        foreach (string id in allIds)
        {
            if (!IsType(id, "Window") && !IsType(id, "SingleWindow")) continue;

            var state = InteractSystem.Instance.GetItemState(id);
            if (state == null || !state.TryGetValue("switch_state", out float value)) continue;

            if (value <= 0f)
            {
                InteractSystem.Instance.Apply(Command.Switch, new List<string> { id });
                _openedWindows.Add(id);
            }
        }
        Debug.Log($"[DemostrationSystem] 通风演示：已打开 {_openedWindows.Count} 扇窗户。");
    }

    private void CloseOpenedWindows()
    {
        if (_openedWindows.Count == 0 || InteractSystem.Instance == null) return;

        foreach (string id in _openedWindows)
        {
            var state = InteractSystem.Instance.GetItemState(id);
            if (state != null && state.TryGetValue("switch_state", out float value) && value > 0f)
            {
                InteractSystem.Instance.Apply(Command.Switch, new List<string> { id });
            }
        }
        Debug.Log($"[DemostrationSystem] 已恢复关闭 {_openedWindows.Count} 扇窗户。");
        _openedWindows.Clear();
    }

    private static bool IsType(string id, string type) =>
        id == type || id.EndsWith("-" + type, StringComparison.OrdinalIgnoreCase);
}
