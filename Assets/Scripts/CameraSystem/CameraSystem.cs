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
        private float savedFieldOfView;
        private string savedBindId;
        private bool savedPendingRoamBind;
        private bool registered;

        public SubSystemType SystemType { get { return SubSystemType.Camera; } }
        public bool IsScriptMode { get { return scriptMode; } }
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
            // Demo transitions are initialized and restored as a transaction by DemostrateSystem.
            // Do not overwrite the live camera state before its snapshot is captured.
            if (state == SystemState.Demostrate) return;

            ExitScript();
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
            return Move(position, rotation, duration, ease, 0f);
        }

        private bool Move(Vector3 position, Quaternion rotation, float duration, bool ease, float targetFieldOfView)
        {
            if (mainCamera == null || duration < 0f) return false;
            StopMotion();
            Unbind();
            pendingRoamBind = false;
            float startFieldOfView = mainCamera.fieldOfView;
            float targetFov = targetFieldOfView > 0f ? targetFieldOfView : startFieldOfView;
            if (duration == 0f)
            {
                mainCamera.transform.SetPositionAndRotation(position, rotation);
                mainCamera.fieldOfView = targetFov;
                return true;
            }
            motion = StartCoroutine(MoveRoutine(position, rotation, duration, ease, startFieldOfView, targetFov));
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
            if (!Resolve(table.camera, out _, out _) || !IsFieldOfViewValid(table.camera.fieldOfView, true))
            { error = "Invalid initial camera pose."; return false; }
            int last = int.MinValue;
            foreach (var step in script.steps)
            {
                if (step == null || step.command == null || step.index <= last ||
                    !Enum.IsDefined(typeof(CameraOperation), step.command.operation))
                { error = "Camera steps must be valid and strictly increasing."; return false; }
                last = step.index;
                if (!ValidateCommand(step.command, out error))
                {
                    error = "Invalid camera command at step " + step.index + ": " + error;
                    return false;
                }
            }
            initializeTable = table;
            cameraScript = script;
            error = null;
            return true;
        }

        private bool ValidateCommand(CameraCommand command, out string error)
        {
            error = null;
            if (command.duration < 0f) { error = "Duration cannot be negative."; return false; }
            switch (command.operation)
            {
                case CameraOperation.Bind:
                    if (string.IsNullOrEmpty(command.characterId)) { error = "Bind needs a character ID."; return false; }
                    return true;
                case CameraOperation.Unbind:
                case CameraOperation.Orbit:
                case CameraOperation.OrbitEase:
                    return true;
                case CameraOperation.Zoom:
                    if (!IsFieldOfViewValid(command.fieldOfView, false)) { error = "Zoom needs a field of view between 10 and 120."; return false; }
                    return true;
                case CameraOperation.Shake:
                    if (command.duration <= 0f || command.shakeAmplitude < 0f || command.shakeAmplitude > 45f ||
                        command.shakeFrequency < 0f || command.shakeFrequency > 60f)
                    { error = "Shake needs a positive duration and reasonable amplitude/frequency."; return false; }
                    return true;
                case CameraOperation.Set:
                case CameraOperation.Move:
                case CameraOperation.MoveEase:
                case CameraOperation.Arc:
                    if (!Resolve(command.pose, out _, out _)) { error = "Pose cannot be resolved."; return false; }
                    if (!IsFieldOfViewValid(command.pose.fieldOfView, true)) { error = "Pose field of view must be 0 or between 10 and 120."; return false; }
                    return true;
                default:
                    error = "Unknown operation.";
                    return false;
            }
        }

        private static bool IsFieldOfViewValid(float fieldOfView, bool allowKeepCurrent)
        {
            return (allowKeepCurrent && fieldOfView == 0f) || (fieldOfView >= 10f && fieldOfView <= 120f);
        }

        public bool InitAsScript(out string error)
        {
            if (scriptMode || mainCamera == null || initializeTable == null || cameraScript == null ||
                !Resolve(initializeTable.camera, out var position, out var rotation))
            { error = "Load a valid camera table and script first."; return false; }
            savedPosition = mainCamera.transform.position;
            savedRotation = mainCamera.transform.rotation;
            savedFieldOfView = mainCamera.fieldOfView;
            savedBindId = bindId ?? pendingRestoreId;
            savedPendingRoamBind = pendingRoamBind;
            Set(position, rotation);
            if (initializeTable.camera.fieldOfView > 0f) mainCamera.fieldOfView = initializeTable.camera.fieldOfView;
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
            if (mainCamera != null) mainCamera.fieldOfView = savedFieldOfView;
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
                case CameraOperation.OrbitEase: return OrbitEase(command.orbitCenter, command.orbitDegrees, command.duration);
                case CameraOperation.Zoom: return Zoom(command.fieldOfView, command.duration);
                case CameraOperation.Shake: return Shake(command.shakeAmplitude, command.shakeFrequency, command.duration);
            }
            if (!Resolve(command.pose, out var position, out var rotation)) return false;
            switch (command.operation)
            {
                case CameraOperation.Set:
                    Set(position, rotation);
                    if (command.pose.fieldOfView > 0f) mainCamera.fieldOfView = command.pose.fieldOfView;
                    return true;
                case CameraOperation.Move:
                    return Move(position, rotation, command.duration, false, command.pose.fieldOfView);
                case CameraOperation.MoveEase:
                    return Move(position, rotation, command.duration, true, command.pose.fieldOfView);
                case CameraOperation.Arc:
                    return Arc(position, rotation, command.controlPoint, command.duration, command.pose.fieldOfView);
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

        private IEnumerator MoveRoutine(Vector3 target, Quaternion targetRotation, float duration, bool ease,
            float startFieldOfView, float targetFieldOfView)
        {
            var source = mainCamera.transform.position;
            var sourceRotation = mainCamera.transform.rotation;
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
            {
                float t = Mathf.Clamp01(elapsed / duration);
                if (ease) t = t * t * (3f - 2f * t);
                mainCamera.transform.SetPositionAndRotation(Vector3.Lerp(source, target, t), Quaternion.Slerp(sourceRotation, targetRotation, t));
                mainCamera.fieldOfView = Mathf.Lerp(startFieldOfView, targetFieldOfView, t);
                yield return null;
            }
            mainCamera.transform.SetPositionAndRotation(target, targetRotation);
            mainCamera.fieldOfView = targetFieldOfView;
            motion = null;
        }

        private bool Arc(Vector3 target, Quaternion targetRotation, Vector3 controlPoint, float duration, float targetFieldOfView)
        {
            if (mainCamera == null || duration < 0f) return false;
            StopMotion();
            Unbind();
            pendingRoamBind = false;
            var source = mainCamera.transform.position;
            var sourceRotation = mainCamera.transform.rotation;
            float startFov = mainCamera.fieldOfView;
            float targetFov = targetFieldOfView > 0f ? targetFieldOfView : startFov;
            if (duration == 0f)
            {
                mainCamera.transform.SetPositionAndRotation(target, targetRotation);
                mainCamera.fieldOfView = targetFov;
                return true;
            }
            motion = StartCoroutine(ArcRoutine(source, target, controlPoint, sourceRotation, targetRotation, duration, startFov, targetFov));
            return true;
        }

        private IEnumerator ArcRoutine(Vector3 source, Vector3 target, Vector3 controlPoint, Quaternion sourceRotation,
            Quaternion targetRotation, float duration, float startFieldOfView, float targetFieldOfView)
        {
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
            {
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
                float inverse = 1f - t;
                Vector3 point = inverse * inverse * source + 2f * inverse * t * controlPoint + t * t * target;
                mainCamera.transform.SetPositionAndRotation(point, Quaternion.Slerp(sourceRotation, targetRotation, t));
                mainCamera.fieldOfView = Mathf.Lerp(startFieldOfView, targetFieldOfView, t);
                yield return null;
            }
            mainCamera.transform.SetPositionAndRotation(target, targetRotation);
            mainCamera.fieldOfView = targetFieldOfView;
            motion = null;
        }

        private bool OrbitEase(Vector3 center, float degrees, float duration)
        {
            if (mainCamera == null || duration < 0f) return false;
            StopMotion();
            Unbind();
            pendingRoamBind = false;
            if (duration == 0f)
            {
                Orbit(center, degrees, 0f);
                return true;
            }
            motion = StartCoroutine(OrbitEaseRoutine(center, degrees, duration));
            return true;
        }

        private IEnumerator OrbitEaseRoutine(Vector3 center, float degrees, float duration)
        {
            Vector3 start = mainCamera.transform.position - center;
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
            {
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
                mainCamera.transform.position = center + Quaternion.AngleAxis(degrees * t, Vector3.up) * start;
                mainCamera.transform.LookAt(center);
                yield return null;
            }
            mainCamera.transform.position = center + Quaternion.AngleAxis(degrees, Vector3.up) * start;
            mainCamera.transform.LookAt(center);
            motion = null;
        }

        private bool Zoom(float fieldOfView, float duration)
        {
            if (mainCamera == null || duration < 0f || !IsFieldOfViewValid(fieldOfView, false)) return false;
            StopMotion();
            Unbind();
            pendingRoamBind = false;
            if (duration == 0f)
            {
                mainCamera.fieldOfView = fieldOfView;
                return true;
            }
            motion = StartCoroutine(ZoomRoutine(mainCamera.fieldOfView, fieldOfView, duration));
            return true;
        }

        private IEnumerator ZoomRoutine(float startFieldOfView, float targetFieldOfView, float duration)
        {
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
            {
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
                mainCamera.fieldOfView = Mathf.Lerp(startFieldOfView, targetFieldOfView, t);
                yield return null;
            }
            mainCamera.fieldOfView = targetFieldOfView;
            motion = null;
        }

        private bool Shake(float amplitude, float frequency, float duration)
        {
            if (mainCamera == null || duration <= 0f || amplitude < 0f || amplitude > 45f || frequency < 0f || frequency > 60f)
                return false;
            StopMotion();
            Unbind();
            pendingRoamBind = false;
            motion = StartCoroutine(ShakeRoutine(mainCamera.transform.position, mainCamera.transform.rotation,
                amplitude, frequency, duration));
            return true;
        }

        private IEnumerator ShakeRoutine(Vector3 basePosition, Quaternion baseRotation, float amplitude, float frequency, float duration)
        {
            float seed = Time.unscaledTime * 0.173f + basePosition.sqrMagnitude * 0.01f;
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
            {
                float fade = 1f - Mathf.Clamp01(elapsed / duration);
                float phase = elapsed * frequency;
                float nx = (Mathf.PerlinNoise(seed + phase, 0.37f) - 0.5f) * 2f;
                float ny = (Mathf.PerlinNoise(0.71f, seed + phase) - 0.5f) * 2f;
                float nz = (Mathf.PerlinNoise(seed + phase, seed + phase) - 0.5f) * 2f;
                Quaternion offset = Quaternion.Euler(ny * amplitude * fade, nx * amplitude * fade, nz * amplitude * 0.4f * fade);
                Vector3 shift = baseRotation * new Vector3(nx, ny, 0f) * (amplitude * 0.01f * fade);
                mainCamera.transform.SetPositionAndRotation(basePosition + shift, baseRotation * offset);
                yield return null;
            }
            mainCamera.transform.SetPositionAndRotation(basePosition, baseRotation);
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
