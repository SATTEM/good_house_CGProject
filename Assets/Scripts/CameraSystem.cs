using System;
using System.Collections;
using System.Collections.Generic;
using GoodHouse.Characters;
using UnityEngine;

namespace GoodHouse.Cameras
{
    [DefaultExecutionOrder(100)]
    public sealed class CameraSystem : MonoBehaviour, ISubSystem
    {
        [SerializeField] private Camera mainCamera;
        [SerializeField] private CameraStand[] stands = new CameraStand[0];
        [SerializeField] private CameraInitializeTable initializeTable;
        [SerializeField] private CameraScript cameraScript;
        private readonly Dictionary<string, CameraStand> standById = new Dictionary<string, CameraStand>();
        private Coroutine motion;
        private Coroutine scriptRunner;
        private string bindId;
        private string pendingRestoreId;
        private readonly RaycastHit[] obstacles = new RaycastHit[32];
        private readonly List<Renderer> suppressed = new List<Renderer>();
        private CharacterActor hiddenActor;
        private bool pendingRoamBind;
        private bool scriptMode;
        private int nextStep;
        private int queuedSteps;
        private Vector3 savedPosition;
        private Quaternion savedRotation;
        private string savedBindId;
        private bool savedPendingRoamBind;
        private bool registered;

        public SubSystemType SystemType { get { return SubSystemType.Camera; } }
        public string BindId { get { return bindId; } }
        public int RemainingSteps { get { return cameraScript == null ? 0 : cameraScript.steps.Count - nextStep; } }
        public event Action<int, bool> StepFinished;

        private void Awake()
        {
            if (mainCamera == null) mainCamera = Camera.main;
            foreach (var stand in stands)
                if (stand != null && !string.IsNullOrEmpty(stand.standId)) standById[stand.standId] = stand;
        }

        private void Start()
        {
            if (MainSystem.Instance != null &&
                MainSystem.Instance.GetSubSystem<CameraSystem>(SubSystemType.Camera) == null)
            {
                MainSystem.Instance.RegisterSubSystem(this);
                registered = true;
            }
        }

        private void LateUpdate()
        {
            if (mainCamera == null || (bindId == null && pendingRestoreId == null && !pendingRoamBind)) return;
            var characters = MainSystem.Instance == null ? null :
                MainSystem.Instance.GetSubSystem<CharacterSystem>(SubSystemType.Character);
            if (!scriptMode && (pendingRestoreId != null || pendingRoamBind))
            {
                // Never bind the temporary script actor with the same object ID.
                if (characters == null || characters.IsScriptMode) return;
                string requested = pendingRestoreId ?? "Player";
                if (!Bind(requested) && !pendingRoamBind) pendingRestoreId = null;
                return;
            }
            if (bindId == null) return;
            if (characters == null || !TryGetBindingPose(characters, bindId, out var position, out var rotation))
            {
                Unbind();
                pendingRoamBind = !scriptMode && MainSystem.Instance != null &&
                                  MainSystem.Instance.GetCurrentState() == SystemState.Wander;
                return;
            }
            mainCamera.transform.SetPositionAndRotation(position, rotation);
        }

        public void OnSystemStateChange(SystemState state)
        {
            if (state != SystemState.Demostrate) ExitScript();
            else if (scriptMode) return;

            StopMotion();
            Unbind();
            if (state == SystemState.Wander)
                pendingRoamBind = !Bind("Player");
            else if (!Set("Overview"))
                Set(new Vector3(0f, 18f, 0f), Quaternion.Euler(90f, 180f, 0f));
        }

        public void ResetToDefault(SystemState state)
        {
            ExitScript();
            OnSystemStateChange(state);
        }

        public bool Load(string standId, out Vector3 position, out Quaternion rotation, out string description)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            description = null;
            if (string.IsNullOrEmpty(standId) || !standById.TryGetValue(standId, out var stand)) return false;
            position = stand.position;
            rotation = Quaternion.Euler(stand.eulerAngles);
            description = stand.description;
            return true;
        }

        public void Set(Vector3 position, Quaternion rotation)
        {
            StopMotion();
            Unbind();
            pendingRoamBind = false;
            if (mainCamera != null) mainCamera.transform.SetPositionAndRotation(position, rotation);
        }

        public bool Set(string standId)
        {
            if (!Load(standId, out var position, out var rotation, out _)) return false;
            Set(position, rotation);
            return true;
        }

        public bool Move(Vector3 position, Quaternion rotation, float duration = 1f, bool ease = false)
        {
            if (mainCamera == null || duration < 0f) return false;
            StopMotion();
            Unbind();
            pendingRoamBind = false;
            if (duration == 0f)
            {
                mainCamera.transform.SetPositionAndRotation(position, rotation);
                return true;
            }
            motion = StartCoroutine(MoveRoutine(position, rotation, duration, ease));
            return true;
        }

        public bool Move(string standId, float duration = 1f, bool ease = false)
        {
            return Load(standId, out var position, out var rotation, out _) && Move(position, rotation, duration, ease);
        }

        public bool Orbit(Vector3 center, float degrees, float duration)
        {
            if (mainCamera == null || duration < 0f) return false;
            StopMotion();
            Unbind();
            pendingRoamBind = false;
            if (duration == 0f)
            {
                mainCamera.transform.position = center +
                    Quaternion.AngleAxis(degrees, Vector3.up) * (mainCamera.transform.position - center);
                if (mainCamera.transform.position != center) mainCamera.transform.LookAt(center);
                return true;
            }
            motion = StartCoroutine(OrbitRoutine(center, degrees, duration));
            return true;
        }

        public bool Bind(string characterId)
        {
            var characters = MainSystem.Instance == null ? null :
                MainSystem.Instance.GetSubSystem<CharacterSystem>(SubSystemType.Character);
            if (mainCamera == null || characters == null || string.IsNullOrEmpty(characterId) ||
                (!scriptMode && characters.IsScriptMode) ||
                !TryGetBindingPose(characters, characterId, out var position, out var rotation)) return false;
            StopMotion();
            pendingRoamBind = false;
            pendingRestoreId = null;
            bindId = characterId;
            mainCamera.transform.SetPositionAndRotation(position, rotation);
            return true;
        }

        private bool TryGetBindingPose(CharacterSystem characters, string id, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (!characters.TryGet(id, out var actor) || actor == null) return false;
            if (scriptMode || MainSystem.Instance.GetCurrentState() != SystemState.Wander)
            {
                if (!actor.TryGetEyePose(out position, out rotation)) return false;
                SuppressActor(actor);
                return true;
            }
            // Keep the pivot independent of animated head roll and footfall.
            Vector3 pivot = actor.transform.position + Vector3.up * 1.48f;
            rotation = actor.ViewRotation;
            Vector3 offset = rotation * new Vector3(.48f, .16f, -2.35f);
            float distance = offset.magnitude;
            Vector3 direction = offset / distance;
            float near = mainCamera.nearClipPlane;
            float height = near * Mathf.Tan(mainCamera.fieldOfView * Mathf.Deg2Rad * .5f);
            float radius = Mathf.Max(.14f, height * Mathf.Sqrt(1f + mainCamera.aspect * mainCamera.aspect));
            int count = Physics.SphereCastNonAlloc(pivot, radius, direction, obstacles, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (obstacles[i].collider.transform.IsChildOf(actor.transform)) continue;
                distance = Mathf.Min(distance, Mathf.Max(0f, obstacles[i].distance - .04f));
            }
            position = pivot + direction * distance;

            // A wall can push the near plane into the avatar. Only undo our own overrides.
            if (hiddenActor != actor || distance > near + .55f) RestoreRenderers();
            if (distance < near + .45f) SuppressActor(actor);
            return true;
        }

        private void SuppressActor(CharacterActor actor)
        {
            if (hiddenActor == actor) return;
            RestoreRenderers();
            hiddenActor = actor;
            foreach (var renderer in actor.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.forceRenderingOff) continue;
                suppressed.Add(renderer);
                renderer.forceRenderingOff = true;
            }
        }

        private void RestoreRenderers()
        {
            foreach (var renderer in suppressed)
                if (renderer != null) renderer.forceRenderingOff = false;
            suppressed.Clear();
            hiddenActor = null;
        }

        private void OnDisable() => RestoreRenderers();

        public void Unbind()
        {
            RestoreRenderers();
            bindId = pendingRestoreId = null;
            pendingRoamBind = false;
        }

        public bool LoadScript(CameraInitializeTable table, CameraScript script, out string error)
        {
            if (scriptMode) { error = "Exit camera script mode first."; return false; }
            if (table == null || table.camera == null || script == null || script.steps == null)
            { error = "Camera initialize table or script is missing."; return false; }
            if (!Resolve(table.camera, out _, out _)) { error = "Invalid initial camera pose."; return false; }
            int last = int.MinValue;
            foreach (var step in script.steps)
            {
                if (step == null || step.command == null || step.index <= last ||
                    !Enum.IsDefined(typeof(CameraOperation), step.command.operation))
                { error = "Camera steps must be valid and strictly increasing."; return false; }
                last = step.index;
                var command = step.command;
                if (command.duration < 0f ||
                    (command.operation != CameraOperation.Bind && command.operation != CameraOperation.Unbind &&
                     command.operation != CameraOperation.Orbit && !Resolve(command.pose, out _, out _)) ||
                    (command.operation == CameraOperation.Bind && string.IsNullOrEmpty(command.characterId)))
                { error = "Invalid camera command at step " + step.index; return false; }
            }
            initializeTable = table;
            cameraScript = script;
            error = null;
            return true;
        }

        public bool InitAsScript(out string error)
        {
            if (scriptMode || mainCamera == null || initializeTable == null || cameraScript == null ||
                !Resolve(initializeTable.camera, out var position, out var rotation))
            { error = "Load a valid camera table and script first."; return false; }
            savedPosition = mainCamera.transform.position;
            savedRotation = mainCamera.transform.rotation;
            savedBindId = bindId ?? pendingRestoreId;
            savedPendingRoamBind = pendingRoamBind;
            Set(position, rotation);
            scriptMode = true;
            nextStep = queuedSteps = 0;
            error = null;
            return true;
        }

        public bool PerformScript()
        {
            if (!scriptMode || nextStep + queuedSteps >= cameraScript.steps.Count) return false;
            ++queuedSteps;
            if (scriptRunner == null) scriptRunner = StartCoroutine(RunSteps());
            return true;
        }

        public void ExitScript()
        {
            if (!scriptMode) return;
            scriptMode = false;
            if (scriptRunner != null) StopCoroutine(scriptRunner);
            scriptRunner = null;
            queuedSteps = 0;
            Set(savedPosition, savedRotation);
            if (savedBindId != null)
            {
                if (!Bind(savedBindId)) pendingRestoreId = savedBindId;
            }
            else pendingRoamBind = savedPendingRoamBind;
        }

        private IEnumerator RunSteps()
        {
            yield return null;
            while (scriptMode && queuedSteps > 0)
            {
                --queuedSteps;
                var step = cameraScript.steps[nextStep++];
                bool ok = Execute(step.command);
                while (scriptMode && motion != null) yield return null;
                if (scriptMode) StepFinished?.Invoke(step.index, ok);
            }
            scriptRunner = null;
        }

        private bool Execute(CameraCommand command)
        {
            switch (command.operation)
            {
                case CameraOperation.Bind: return Bind(command.characterId);
                case CameraOperation.Unbind: Unbind(); return true;
                case CameraOperation.Orbit: return Orbit(command.orbitCenter, command.orbitDegrees, command.duration);
            }
            if (!Resolve(command.pose, out var position, out var rotation)) return false;
            switch (command.operation)
            {
                case CameraOperation.Set: Set(position, rotation); return true;
                case CameraOperation.Move: return Move(position, rotation, command.duration);
                case CameraOperation.MoveEase: return Move(position, rotation, command.duration, true);
                default: return false;
            }
        }

        private bool Resolve(CameraPose pose, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (pose == null) return false;
            if (!string.IsNullOrEmpty(pose.standId)) return Load(pose.standId, out position, out rotation, out _);
            position = pose.position;
            rotation = Quaternion.Euler(pose.eulerAngles);
            return true;
        }

        private IEnumerator MoveRoutine(Vector3 target, Quaternion targetRotation, float duration, bool ease)
        {
            var source = mainCamera.transform.position;
            var sourceRotation = mainCamera.transform.rotation;
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
            {
                float t = Mathf.Clamp01(elapsed / duration);
                if (ease) t = t * t * (3f - 2f * t);
                mainCamera.transform.SetPositionAndRotation(Vector3.Lerp(source, target, t), Quaternion.Slerp(sourceRotation, targetRotation, t));
                yield return null;
            }
            mainCamera.transform.SetPositionAndRotation(target, targetRotation);
            motion = null;
        }

        private IEnumerator OrbitRoutine(Vector3 center, float degrees, float duration)
        {
            var start = mainCamera.transform.position - center;
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
            {
                var offset = Quaternion.AngleAxis(degrees * Mathf.Clamp01(elapsed / duration), Vector3.up) * start;
                mainCamera.transform.position = center + offset;
                mainCamera.transform.LookAt(center);
                yield return null;
            }
            mainCamera.transform.position = center + Quaternion.AngleAxis(degrees, Vector3.up) * start;
            mainCamera.transform.LookAt(center);
            motion = null;
        }

        private void StopMotion()
        {
            if (motion != null) StopCoroutine(motion);
            motion = null;
        }

        private void OnDestroy()
        {
            ExitScript();
            Unbind();
            if (registered && MainSystem.Instance != null) MainSystem.Instance.UnregisterSubSystem(this);
        }
    }
}
