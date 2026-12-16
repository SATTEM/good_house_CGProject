using System;
using System.Collections.Generic;
using System.IO;
using GoodHouse.Cameras;
using GoodHouse.Characters;
using GoodHouse.UI;
using UnityEngine;

[Serializable]
public class ScriptMetaInfo
{
    public string scriptName;
    public string description;
    public int length;
    public bool hideRoof;
}

[Serializable]
public class DemoCameraBinding
{
    public string scriptId;
    public CameraInitializeTable initTable;
    public CameraScript cameraScript;
}

[Serializable]
public class DemoCharacterBinding
{
    public string scriptId;
    public CharacterInitializeTable initTable;
    public CharacterScriptAsset characterScript;
}

public class DemostrationSystem : MonoBehaviour, ISubSystem
{
    public static DemostrationSystem Instance { get; private set; }
    public SubSystemType SystemType => SubSystemType.Demostrate;

    [Header("演示脚本 ID -> 相机资产映射")]
    [SerializeField] private DemoCameraBinding[] cameraBindings = new DemoCameraBinding[0];

    [Header("演示脚本 ID -> 角色资产映射")]
    [SerializeField] private DemoCharacterBinding[] characterBindings = new DemoCharacterBinding[0];

    private readonly Dictionary<string, DemoCameraBinding> _cameraBindingMap = new Dictionary<string, DemoCameraBinding>();
    private readonly Dictionary<string, DemoCharacterBinding> _characterBindingMap = new Dictionary<string, DemoCharacterBinding>();
    private readonly Dictionary<string, ScriptMetaInfo> _scriptMetaInfos = new Dictionary<string, ScriptMetaInfo>();
    private readonly List<string> _openedWindows = new List<string>();
    private readonly List<Renderer> _hiddenRoof = new List<Renderer>();

    private string _currentScriptId = null;
    private int _currentStep = -1;


    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        BuildCameraBindingMap();
        BuildCharacterBindingMap();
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


    private void BuildCameraBindingMap()
    {
        _cameraBindingMap.Clear();
        if (cameraBindings == null) return;

        foreach (var binding in cameraBindings)
        {
            if (binding == null || string.IsNullOrEmpty(binding.scriptId)) continue;
            _cameraBindingMap[binding.scriptId] = binding;
        }
    }


    private void BuildCharacterBindingMap()
    {
        _characterBindingMap.Clear();
        if (characterBindings == null) return;

        foreach (var binding in characterBindings)
        {
            if (binding == null || string.IsNullOrEmpty(binding.scriptId)) continue;
            _characterBindingMap[binding.scriptId] = binding;
        }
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

        if (_scriptMetaInfos.TryGetValue(scriptId, out var metaInfo) && metaInfo != null && metaInfo.hideRoof)
            HideRoof();

        if (string.Equals(scriptId, "Ventilation", StringComparison.OrdinalIgnoreCase))
            OpenAllWindows();

        TryLoadAndInitCharacterScript(scriptId);
        TryLoadAndInitCameraScript(scriptId);

        if (VFXSystem.Instance != null) VFXSystem.Instance.InitScript(scriptId);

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

        _currentStep++;

        var characterSystem = GetCharacterSystem();
        if (characterSystem != null) characterSystem.PerformScript();

        var cameraSystem = GetCameraSystem();
        if (cameraSystem != null) cameraSystem.PerformScript();

        completedStep = _currentStep;
        Debug.Log($"[DemostrationSystem] 推进到时间步: {_currentStep}");
        return true;
    }


    public void Terminate()
    {
        if (_currentScriptId != null)
        {
            if (VFXSystem.Instance != null) VFXSystem.Instance.ExitScript();

            var cameraSystem = GetCameraSystem();
            if (cameraSystem != null) cameraSystem.ExitScript();

            var characterSystem = GetCharacterSystem();
            if (characterSystem != null)
            {
                characterSystem.StepFinished -= OnCharacterStepFinished;
                characterSystem.ExitScript();
            }

            CloseOpenedWindows();
            RestoreRoof();

            _currentScriptId = null;
            _currentStep = -1;
            Debug.Log("[DemostrationSystem] 演示已终止，恢复原状。");
        }
        else
        {
            var cameraSystem = GetCameraSystem();
            if (cameraSystem != null) cameraSystem.ExitScript();

            var characterSystem = GetCharacterSystem();
            if (characterSystem != null)
            {
                characterSystem.StepFinished -= OnCharacterStepFinished;
                characterSystem.ExitScript();
            }

            CloseOpenedWindows();
            RestoreRoof();
        }
    }


    private CameraSystem GetCameraSystem()
    {
        return MainSystem.Instance == null ? null :
            MainSystem.Instance.GetSubSystem<CameraSystem>(SubSystemType.Camera);
    }


    private CharacterSystem GetCharacterSystem()
    {
        return MainSystem.Instance == null ? null :
            MainSystem.Instance.GetSubSystem<CharacterSystem>(SubSystemType.Character);
    }


    private void TryLoadAndInitCameraScript(string scriptId)
    {
        var cameraSystem = GetCameraSystem();
        if (cameraSystem == null) return;

        if (!_cameraBindingMap.TryGetValue(scriptId, out var binding) || binding == null) return;
        if (binding.initTable == null || binding.cameraScript == null)
        {
            Debug.LogWarning($"[DemostrationSystem] 脚本 {scriptId} 的相机资产未配置完整。");
            return;
        }

        if (!cameraSystem.LoadScript(binding.initTable, binding.cameraScript, out string error))
        {
            Debug.LogWarning($"[DemostrationSystem] 相机脚本加载失败: {error}");
            return;
        }

        if (!cameraSystem.InitAsScript(out string initError))
        {
            Debug.LogWarning($"[DemostrationSystem] 相机脚本初始化失败: {initError}");
            return;
        }

        Debug.Log($"[DemostrationSystem] 相机脚本初始化成功: {scriptId}");
    }


    private void TryLoadAndInitCharacterScript(string scriptId)
    {
        var characterSystem = GetCharacterSystem();
        if (characterSystem == null) return;

        if (!_characterBindingMap.TryGetValue(scriptId, out var binding) || binding == null) return;
        if (binding.initTable == null || binding.characterScript == null)
        {
            Debug.LogWarning($"[DemostrationSystem] 脚本 {scriptId} 的角色资产未配置完整。");
            return;
        }

        if (!characterSystem.LoadScript(binding.initTable, binding.characterScript, out string error))
        {
            Debug.LogWarning($"[DemostrationSystem] 角色脚本加载失败: {error}");
            return;
        }

        if (!characterSystem.InitAsScript(out string initError))
        {
            Debug.LogWarning($"[DemostrationSystem] 角色脚本初始化失败: {initError}");
            return;
        }

        characterSystem.StepFinished -= OnCharacterStepFinished;
        characterSystem.StepFinished += OnCharacterStepFinished;
        Debug.Log($"[DemostrationSystem] 角色脚本初始化成功: {scriptId}");
    }


    private void OnCharacterStepFinished(int index, bool success)
    {
        if (!success)
            Debug.LogWarning($"[DemostrationSystem] 角色时间步 {index} 执行失败，请检查 NavMesh 或移动路径。");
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