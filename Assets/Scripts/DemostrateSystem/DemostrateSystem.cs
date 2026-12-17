using System;
using System.Collections.Generic;
using System.IO;
using GoodHouse.Cameras;
using GoodHouse.Characters;
using GoodHouse.UI;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[Serializable]
public sealed class DemostrateRecord
{
    public string id;
    public DemostrateMeta meta;
    public CameraInitializeTable cameraTable;
    public CameraScript cameraScript;
    public CharacterInitializeTable characterTable;
    public CharacterScriptAsset characterScript;
    public VFXScriptAsset vfxScript;
    public EnvironmentScriptAsset environmentScript;
    public DemostratePromptScript promptScript;
    public DemostratePhoneScript phoneScript;
    public InteractScriptAsset interactScript;
}

public class DemostrateSystem : MonoBehaviour, ISubSystem
{
    private const string RootFolder = "Assets/Demostrations";

    public static DemostrateSystem Instance { get; private set; }
    public SubSystemType SystemType => SubSystemType.Demostrate;

    // Built players use this generated catalog. In the editor it is rebuilt from
    // Assets/Demostrations/<id>/Demostrate.asset on every refresh.
    [SerializeField, HideInInspector] private DemostrateRecord[] runtimeCatalog = new DemostrateRecord[0];

    private readonly Dictionary<string, ScriptMetaInfo> _scriptMetaInfos = new Dictionary<string, ScriptMetaInfo>();
    private readonly Dictionary<Renderer, bool> _roofRendererStates = new Dictionary<Renderer, bool>();
    private readonly Dictionary<GameObject, bool> _roofNodeStates = new Dictionary<GameObject, bool>();
    private readonly HashSet<SubSystemType> _pendingSubsystems = new HashSet<SubSystemType>();

    private Dictionary<string, Dictionary<string, float>> _interactSnapshot;
    private DemostrateRecord _loadedRecord;
    private DemostrateMeta _currentMeta;
    private string _currentScriptId;
    private int _currentStep = -1;
    private bool _active;
    private bool _dispatching;
    private bool _stepSucceeded;
    private bool _registered;
    private bool _cameraInitialized;
    private bool _characterInitialized;
    private bool _environmentInitialized;
    private bool _vfxInitialized;
    private bool _interactInitialized;
    private bool _roofHidden;
    private bool _roofSnapshotTaken;
    private string _currentPrompt = "";
    private DemostratePhoneStep _currentPhone;

    public bool IsActive => _active;
    public bool IsStepRunning => _dispatching;
    public int CurrentStep => _currentStep;
    public int StepCount => _currentMeta != null ? _currentMeta.length : 0;
    public string CurrentScriptId => _currentScriptId;
    public string CurrentPrompt => _currentPrompt;
    public DemostratePhoneStep CurrentPhone => _currentPhone;
    public event Action<int, bool> StepFinished;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        RefreshCatalog();
    }

    private void Start()
    {
        if (MainSystem.Instance != null &&
            MainSystem.Instance.GetSubSystem<DemostrateSystem>(SubSystemType.Demostrate) == null)
        {
            MainSystem.Instance.RegisterSubSystem(this);
            _registered = true;
        }
        FetchScriptInfos();
    }

    public void ResetToDefault(SystemState newState) { Terminate(); }

    public void OnSystemStateChange(SystemState newState)
    {
        if (newState != SystemState.Demostrate && (_active || _loadedRecord != null)) Terminate();
    }

    private void RefreshCatalog()
    {
#if UNITY_EDITOR
        runtimeCatalog = LoadCatalogFromProject();
#endif
    }

#if UNITY_EDITOR
    private static DemostrateRecord[] LoadCatalogFromProject()
    {
        var records = new List<DemostrateRecord>();
        if (!AssetDatabase.IsValidFolder(RootFolder)) return records.ToArray();

        string[] folders = AssetDatabase.GetSubFolders(RootFolder);
        Array.Sort(folders, StringComparer.Ordinal);
        foreach (string folder in folders)
        {
            string id = Path.GetFileName(folder);
            var meta = AssetDatabase.LoadAssetAtPath<DemostrateMeta>(folder + "/Demostrate.asset");
            if (meta == null) continue;

            records.Add(new DemostrateRecord
            {
                id = id,
                meta = meta,
                cameraTable = LoadOptional<CameraInitializeTable>(folder, "CameraSystem/InitializeTable.asset"),
                cameraScript = LoadOptional<CameraScript>(folder, "CameraSystem/CameraScript.asset"),
                characterTable = LoadOptional<CharacterInitializeTable>(folder, "CharacterSystem/InitializeTable.asset"),
                characterScript = LoadOptional<CharacterScriptAsset>(folder, "CharacterSystem/CharacterScript.asset"),
                vfxScript = LoadOptional<VFXScriptAsset>(folder, "VFXSystem/VFXScript.asset"),
                environmentScript = LoadOptional<EnvironmentScriptAsset>(folder, "EnvironmentSystem/EnvironmentScript.asset"),
                promptScript = LoadOptional<DemostratePromptScript>(folder, "UISystem/PromptScript.asset"),
                phoneScript = LoadOptional<DemostratePhoneScript>(folder, "UISystem/PhoneScript.asset"),
                interactScript = LoadOptional<InteractScriptAsset>(folder, "InteractSystem/InteractScript.asset")
            });
        }
        return records.ToArray();
    }

    private static T LoadOptional<T>(string folder, string relativePath) where T : UnityEngine.Object
    {
        return AssetDatabase.LoadAssetAtPath<T>(folder + "/" + relativePath);
    }

    internal void CollectCatalogForBuild()
    {
        runtimeCatalog = LoadCatalogFromProject();
        _scriptMetaInfos.Clear();
        foreach (var record in runtimeCatalog)
            if (record != null && record.meta != null && !string.IsNullOrEmpty(record.id))
                _scriptMetaInfos[record.id] = ToInfo(record.meta);
    }
#endif

    private static ScriptMetaInfo ToInfo(DemostrateMeta meta)
    {
        return new ScriptMetaInfo
        {
            scriptName = meta.scriptName,
            description = meta.description,
            length = Mathf.Max(0, meta.length),
            hideRoof = meta.hideRoof
        };
    }

    public void FetchScriptInfos()
    {
        RefreshCatalog();
        _scriptMetaInfos.Clear();
        if (runtimeCatalog == null) return;

        foreach (var record in runtimeCatalog)
        {
            if (record == null || record.meta == null || string.IsNullOrEmpty(record.id)) continue;
            _scriptMetaInfos[record.id] = ToInfo(record.meta);
        }
        Debug.Log($"[DemostrateSystem] 扫描完成，共找到 {_scriptMetaInfos.Count} 个演示场景。");
    }

    public Dictionary<string, ScriptMetaInfo> GetScriptInfos() { return _scriptMetaInfos; }

    public bool TryGetScriptInfo(string scriptId, out ScriptMetaInfo info)
    {
        if (string.IsNullOrEmpty(scriptId)) { info = null; return false; }
        return _scriptMetaInfos.TryGetValue(scriptId, out info) && info != null;
    }

    public void LoadScript(string scriptId)
    {
        if (!LoadScript(scriptId, out string error) && !string.IsNullOrEmpty(error))
            Debug.LogWarning($"[DemostrateSystem] 演示脚本加载失败: {error}");
    }

    // Loads and validates metadata and subsystem scripts without changing live state.
    public bool LoadScript(string scriptId, out string error)
    {
        error = null;
        Terminate();
        FetchScriptInfos();

        if (string.IsNullOrEmpty(scriptId))
        {
            error = "演示场景 ID 为空。";
            return false;
        }

        DemostrateRecord record = FindRecord(scriptId);
        if (record == null || record.meta == null)
        {
            error = $"未找到演示场景 {scriptId} 或缺少 Demostrate.asset。";
            return false;
        }
        if (record.meta.length < 0)
        {
            error = $"{scriptId}/Demostrate.asset 的时间步长度无效。";
            return false;
        }

        bool hasCamera = record.cameraTable != null || record.cameraScript != null;
        if (hasCamera && (record.cameraTable == null || record.cameraScript == null))
        {
            error = $"{scriptId}/CameraSystem 必须同时包含 InitializeTable.asset 和 CameraScript.asset。";
            return false;
        }
        bool hasCharacter = record.characterTable != null || record.characterScript != null;
        if (hasCharacter && (record.characterTable == null || record.characterScript == null))
        {
            error = $"{scriptId}/CharacterSystem 必须同时包含 InitializeTable.asset 和 CharacterScript.asset。";
            return false;
        }
        if (record.promptScript != null && !ValidatePromptScript(record.promptScript, record.meta.length, out error))
        {
            error = $"{scriptId}/UISystem/PromptScript.asset 校验失败：{error}";
            return false;
        }
        if (record.phoneScript != null && !ValidatePhoneScript(record.phoneScript, record.meta.length, out error))
        {
            error = $"{scriptId}/UISystem/PhoneScript.asset 校验失败：{error}";
            return false;
        }

        CameraSystem cameraSystem = hasCamera ? GetCameraSystem() : null;
        CharacterSystem characterSystem = hasCharacter ? GetCharacterSystem() : null;
        EnvironmentSystem environmentSystem = record.environmentScript != null ? GetEnvironmentSystem() : null;
        VFXSystem vfxSystem = record.vfxScript != null ? GetVfxSystem() : null;
        InteractSystem interactSystem = record.interactScript != null ? InteractSystem.Instance : null;

        if (hasCamera && cameraSystem == null) { error = "相机系统尚未就绪。"; return false; }
        if (hasCharacter && characterSystem == null) { error = "角色系统尚未就绪。"; return false; }
        if (record.environmentScript != null && environmentSystem == null) { error = "环境系统尚未就绪。"; return false; }
        if (record.vfxScript != null && vfxSystem == null) { error = "特效系统尚未就绪。"; return false; }
        if (record.interactScript != null && interactSystem == null) { error = "交互系统尚未就绪。"; return false; }

        if (hasCamera && !cameraSystem.LoadScript(record.cameraTable, record.cameraScript, out error)) return false;
        if (hasCharacter && !characterSystem.LoadScript(record.characterTable, record.characterScript, out error)) return false;
        if (environmentSystem != null && !environmentSystem.LoadScriptAsset(record.environmentScript, out error)) return false;
        if (vfxSystem != null && !vfxSystem.LoadScript(record.vfxScript, out error)) return false;
        if (interactSystem != null && !interactSystem.LoadScript(record.interactScript, out error)) return false;

        _loadedRecord = record;
        _currentMeta = record.meta;
        _currentScriptId = scriptId;
        _currentStep = -1;
        Debug.Log($"[DemostrateSystem] 已加载并校验演示脚本: {scriptId}");
        return true;
    }

    public void InitScript()
    {
        if (!InitScript(out string error) && !string.IsNullOrEmpty(error))
            Debug.LogWarning($"[DemostrateSystem] 演示脚本初始化失败: {error}");
    }

    // Snapshots live subsystem state, then applies initialization tables and starts at step 0.
    public bool InitScript(out string error)
    {
        error = null;
        if (_active) { error = "演示脚本已初始化。"; return false; }
        DemostrateRecord record = _loadedRecord;
        if (record == null || record.meta == null) { error = "请先调用 LoadScript 加载演示脚本。"; return false; }

        bool hasCamera = record.cameraTable != null && record.cameraScript != null;
        bool hasCharacter = record.characterTable != null && record.characterScript != null;
        CameraSystem cameraSystem = hasCamera ? GetCameraSystem() : null;
        CharacterSystem characterSystem = hasCharacter ? GetCharacterSystem() : null;
        EnvironmentSystem environmentSystem = record.environmentScript != null ? GetEnvironmentSystem() : null;
        VFXSystem vfxSystem = record.vfxScript != null ? GetVfxSystem() : null;
        InteractSystem interactSystem = record.interactScript != null ? InteractSystem.Instance : null;
        _interactSnapshot = InteractSystem.Instance != null
            ? InteractSystem.Instance.CaptureStateSnapshot()
            : null;

        if (hasCamera)
        {
            if (!cameraSystem.InitAsScript(out error)) { FailLoad(error); return false; }
            _cameraInitialized = true;
        }
        if (hasCharacter)
        {
            if (!characterSystem.InitAsScript(out error)) { FailLoad(error); return false; }
            _characterInitialized = true;
        }
        if (environmentSystem != null)
        {
            if (!environmentSystem.InitAsScript(out error)) { FailLoad(error); return false; }
            _environmentInitialized = true;
        }
        if (vfxSystem != null)
        {
            if (!vfxSystem.InitAsScript(out error)) { FailLoad(error); return false; }
            _vfxInitialized = true;
        }
        if (interactSystem != null)
        {
            if (!interactSystem.InitAsScript(out error)) { FailLoad(error); return false; }
            _interactInitialized = true;
        }

        Subscribe(cameraSystem, characterSystem, environmentSystem);
        if (record.meta.hideRoof) HideRoof();

        _active = true;
        _dispatching = false;
        _currentStep = 0;
        _stepSucceeded = true;
        _pendingSubsystems.Clear();
        _currentPrompt = ResolvePrompt(record.promptScript, 0);
        _currentPhone = ResolvePhone(record.phoneScript, 0);
        Debug.Log($"[DemostrateSystem] 成功初始化演示脚本: {_currentScriptId}");
        return true;
    }

    private void FailLoad(string message)
    {
        string detail = message;
        Terminate();
        if (!string.IsNullOrEmpty(detail))
            Debug.LogWarning($"[DemostrateSystem] {detail}");
    }

    private DemostrateRecord FindRecord(string scriptId)
    {
        if (runtimeCatalog == null) return null;
        foreach (var record in runtimeCatalog)
            if (record != null && string.Equals(record.id, scriptId, StringComparison.Ordinal))
                return record;
        return null;
    }

    private void Subscribe(CameraSystem cameraSystem, CharacterSystem characterSystem,
        EnvironmentSystem environmentSystem)
    {
        if (_cameraInitialized) { cameraSystem.StepFinished -= OnCameraStepFinished; cameraSystem.StepFinished += OnCameraStepFinished; }
        if (_characterInitialized) { characterSystem.StepFinished -= OnCharacterStepFinished; characterSystem.StepFinished += OnCharacterStepFinished; }
        if (_environmentInitialized) { environmentSystem.OnScriptStepFinished -= OnEnvironmentStepFinished; environmentSystem.OnScriptStepFinished += OnEnvironmentStepFinished; }
    }

    public bool Next() => TryNext(out _);

    public bool TryNext(out int completedStep)
    {
        completedStep = _currentStep;
        if (!_active || _dispatching || _currentMeta == null || _currentStep >= _currentMeta.length) return false;

        _dispatching = true;
        _stepSucceeded = true;
        _pendingSubsystems.Clear();

        VFXSystem vfxSystem = _vfxInitialized ? GetVfxSystem() : null;
        if (vfxSystem != null && vfxSystem.RemainingSteps > 0 && !vfxSystem.PerformScript())
        {
            _stepSucceeded = false;
            Debug.LogWarning("[DemostrateSystem] 特效脚本时间步执行失败。");
        }

        InteractSystem interactSystem = _interactInitialized ? InteractSystem.Instance : null;
        if (interactSystem != null && interactSystem.RemainingScriptSteps > 0 && !interactSystem.PerformScript())
        {
            _stepSucceeded = false;
            Debug.LogWarning("[DemostrateSystem] 交互脚本时间步执行失败。");
        }

        CameraSystem cameraSystem = _cameraInitialized ? GetCameraSystem() : null;
        if (cameraSystem != null && cameraSystem.RemainingSteps > 0)
        {
            _pendingSubsystems.Add(SubSystemType.Camera);
            if (!cameraSystem.PerformScript())
            {
                _pendingSubsystems.Remove(SubSystemType.Camera);
                _stepSucceeded = false;
            }
        }

        CharacterSystem characterSystem = _characterInitialized ? GetCharacterSystem() : null;
        if (characterSystem != null && characterSystem.RemainingSteps > 0)
        {
            _pendingSubsystems.Add(SubSystemType.Character);
            if (!characterSystem.PerformScript())
            {
                _pendingSubsystems.Remove(SubSystemType.Character);
                _stepSucceeded = false;
            }
        }

        EnvironmentSystem environmentSystem = _environmentInitialized ? GetEnvironmentSystem() : null;
        if (environmentSystem != null && environmentSystem.RemainingScriptSteps > 0)
        {
            _pendingSubsystems.Add(SubSystemType.Environment);
            if (!environmentSystem.PerformScript())
            {
                _pendingSubsystems.Remove(SubSystemType.Environment);
                _stepSucceeded = false;
            }
        }

        if (_dispatching && _pendingSubsystems.Count == 0) CompleteStep();
        completedStep = _currentStep;
        return true;
    }

    private void OnCameraStepFinished(int index, bool success) { HandleSubsystemFinished(SubSystemType.Camera, index, success); }
    private void OnCharacterStepFinished(int index, bool success) { HandleSubsystemFinished(SubSystemType.Character, index, success); }
    private void OnEnvironmentStepFinished(int index, bool success) { HandleSubsystemFinished(SubSystemType.Environment, index, success); }

    private void HandleSubsystemFinished(SubSystemType type, int index, bool success)
    {
        if (!_dispatching || !_pendingSubsystems.Remove(type)) return;
        if (!success)
        {
            _stepSucceeded = false;
            Debug.LogWarning($"[DemostrateSystem] 子系统 {type} 的时间步 {index} 执行失败。");
        }
        if (_pendingSubsystems.Count == 0) CompleteStep();
    }

    private void CompleteStep()
    {
        _dispatching = false;
        _pendingSubsystems.Clear();
        _currentStep++;
        _currentPrompt = ResolvePrompt(_loadedRecord != null ? _loadedRecord.promptScript : null, _currentStep);
        _currentPhone = ResolvePhone(_loadedRecord != null ? _loadedRecord.phoneScript : null, _currentStep);
        bool success = _stepSucceeded;
        Debug.Log($"[DemostrateSystem] 推进到时间步: {_currentStep}");
        StepFinished?.Invoke(_currentStep, success);
    }

    public void Terminate()
    {
        bool hadSession = _active || _cameraInitialized || _characterInitialized || _environmentInitialized ||
                          _vfxInitialized || _interactInitialized || _interactSnapshot != null || _roofHidden ||
                          _roofSnapshotTaken || _loadedRecord != null;
        _dispatching = false;
        _pendingSubsystems.Clear();

        if (_characterInitialized)
        {
            CharacterSystem characterSystem = GetCharacterSystem();
            if (characterSystem != null)
            {
                characterSystem.StepFinished -= OnCharacterStepFinished;
                characterSystem.ExitScript();
            }
        }
        if (_cameraInitialized)
        {
            CameraSystem cameraSystem = GetCameraSystem();
            if (cameraSystem != null)
            {
                cameraSystem.StepFinished -= OnCameraStepFinished;
                cameraSystem.ExitScript();
            }
        }
        if (_environmentInitialized)
        {
            EnvironmentSystem environmentSystem = GetEnvironmentSystem();
            if (environmentSystem != null)
            {
                environmentSystem.OnScriptStepFinished -= OnEnvironmentStepFinished;
                environmentSystem.ExitScript();
            }
        }
        if (_vfxInitialized)
        {
            VFXSystem vfxSystem = GetVfxSystem();
            if (vfxSystem != null) vfxSystem.ExitScript();
        }
        if (_interactInitialized && InteractSystem.Instance != null) InteractSystem.Instance.ExitScript();

        if (_interactSnapshot != null && InteractSystem.Instance != null)
            InteractSystem.Instance.RestoreStateSnapshot(_interactSnapshot);
        _interactSnapshot = null;
        RestoreRoof();

        _cameraInitialized = false;
        _characterInitialized = false;
        _environmentInitialized = false;
        _vfxInitialized = false;
        _interactInitialized = false;
        _currentPrompt = "";
        _currentPhone = null;
        _loadedRecord = null;
        _currentMeta = null;
        _currentScriptId = null;
        _currentStep = -1;
        _active = false;
        _stepSucceeded = true;
        if (hadSession) Debug.Log("[DemostrateSystem] 演示已终止，恢复原状。");
    }

    private static bool ValidatePromptScript(DemostratePromptScript script, int length, out string error)
    {
        error = null;
        if (script.steps == null) { error = "时间步列表为空。"; return false; }
        int lastIndex = int.MinValue;
        foreach (DemostratePromptStep step in script.steps)
        {
            if (step == null || step.index < 0 || step.index > length || step.index <= lastIndex)
            {
                error = "提示的时间步索引必须严格递增，且处于 0 到演示长度之间。";
                return false;
            }
            if (string.IsNullOrWhiteSpace(step.message))
            {
                error = $"第 {step.index} 步的提示文本为空。";
                return false;
            }
            lastIndex = step.index;
        }
        return true;
    }

    private static string ResolvePrompt(DemostratePromptScript script, int step)
    {
        if (script == null || script.steps == null) return "";
        foreach (DemostratePromptStep entry in script.steps)
            if (entry != null && entry.index == step) return entry.message ?? "";
        return "";
    }

    private static bool ValidatePhoneScript(DemostratePhoneScript script, int length, out string error)
    {
        error = null;
        if (script.steps == null) { error = "手机界面时间步列表为空。"; return false; }
        int lastIndex = int.MinValue;
        foreach (DemostratePhoneStep step in script.steps)
        {
            if (step == null || step.index < 0 || step.index > length || step.index <= lastIndex)
            {
                error = "手机界面的时间步索引必须严格递增，且处于 0 到演示长度之间。";
                return false;
            }
            if (!Enum.IsDefined(typeof(DemostratePhoneTone), step.tone))
            {
                error = $"第 {step.index} 步的手机界面色调无效。";
                return false;
            }
            if (step.visible && (string.IsNullOrWhiteSpace(step.appName) || string.IsNullOrWhiteSpace(step.title) ||
                                 string.IsNullOrWhiteSpace(step.message)))
            {
                error = $"第 {step.index} 步的手机界面缺少应用名、标题或正文。";
                return false;
            }
            lastIndex = step.index;
        }
        return true;
    }

    private static DemostratePhoneStep ResolvePhone(DemostratePhoneScript script, int step)
    {
        if (script == null || script.steps == null) return null;
        foreach (DemostratePhoneStep entry in script.steps)
            if (entry != null && entry.index == step && entry.visible) return entry;
        return null;
    }

    private static CameraSystem GetCameraSystem()
    {
        return MainSystem.Instance == null ? null :
            MainSystem.Instance.GetSubSystem<CameraSystem>(SubSystemType.Camera);
    }

    private static CharacterSystem GetCharacterSystem()
    {
        return MainSystem.Instance == null ? null :
            MainSystem.Instance.GetSubSystem<CharacterSystem>(SubSystemType.Character);
    }

    private static EnvironmentSystem GetEnvironmentSystem()
    {
        return EnvironmentSystem.Instance;
    }

    private static VFXSystem GetVfxSystem()
    {
        return VFXSystem.Instance;
    }

    private void HideRoof()
    {
        var building = MainSystem.Instance == null ? null :
            MainSystem.Instance.GetSubSystem<IHouseBuildingView>(SubSystemType.Building);

        if (building != null)
        {
            building.SetRoofVisible(false);
            _roofHidden = true;
            return;
        }

        if (!_roofSnapshotTaken)
        {
            foreach (var node in FindObjectsOfType<Transform>())
            {
                if (node.name != "Roof" && node.name != "RoofTop" &&
                    node.name != "RoofBottom" && node.name != "RoofSide") continue;
                _roofNodeStates[node.gameObject] = node.gameObject.activeSelf;
                foreach (var renderer in node.GetComponentsInChildren<Renderer>(true))
                    if (!_roofRendererStates.ContainsKey(renderer))
                        _roofRendererStates[renderer] = renderer.enabled;
            }
            _roofSnapshotTaken = true;
        }
        foreach (var pair in _roofRendererStates)
            if (pair.Key != null) pair.Key.enabled = false;
        _roofHidden = true;
    }

    private void RestoreRoof()
    {
        if (!_roofHidden && !_roofSnapshotTaken) return;

        var building = MainSystem.Instance == null ? null :
            MainSystem.Instance.GetSubSystem<IHouseBuildingView>(SubSystemType.Building);
        if (building != null)
        {
            building.SetRoofVisible(true);
            _roofHidden = false;
            return;
        }

        foreach (var pair in _roofRendererStates)
            if (pair.Key != null) pair.Key.enabled = pair.Value;
        foreach (var pair in _roofNodeStates)
            if (pair.Key != null) pair.Key.SetActive(pair.Value);
        _roofRendererStates.Clear();
        _roofNodeStates.Clear();
        _roofSnapshotTaken = false;
        _roofHidden = false;
    }

    private void OnDestroy()
    {
        Terminate();
        if (_registered && MainSystem.Instance != null)
            MainSystem.Instance.UnregisterSubSystem(this);
        if (Instance == this) Instance = null;
    }

#if UNITY_EDITOR
    internal sealed class DemostrateCatalogBuildProcessor : UnityEditor.Build.IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        public void OnProcessScene(UnityEngine.SceneManagement.Scene scene, UnityEditor.Build.Reporting.BuildReport report)
        {
            if (report == null) return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var system in root.GetComponentsInChildren<DemostrateSystem>(true))
                    system.CollectCatalogForBuild();
        }
    }
#endif
}
