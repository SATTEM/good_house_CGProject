using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace GoodHouse.Characters
{
    public sealed class CharacterSystem : MonoBehaviour, ISubSystem
    {
        [SerializeField] private CharacterCatalog catalog;
        [SerializeField] private CharacterSpawn roamingPlayer;
        private readonly Dictionary<string, CharacterActor> actors = new Dictionary<string, CharacterActor>();
        private readonly Dictionary<string, CharacterActor> savedActors = new Dictionary<string, CharacterActor>();
        private readonly Dictionary<string, bool> savedActive = new Dictionary<string, bool>();
        private readonly Dictionary<string, CharacterActor.State> savedStates = new Dictionary<string, CharacterActor.State>();
        private CharacterScript script;
        private Coroutine scriptRunner;
        private int nextStep;
        private int queuedSteps;
        private bool scriptMode;
        private bool registered;
        private NavMeshData runtimeMesh;
        private NavMeshDataInstance runtimeInstance;
        private bool walkingManually;

        // HouseMain provides terrain and static colliders but may not have a baked mesh.
        private void EnsureNavigation()
        {
            if (runtimeMesh != null || roamingPlayer == null || string.IsNullOrEmpty(roamingPlayer.objectId) ||
                NavMesh.GetSettingsCount() == 0 || NavMesh.CalculateTriangulation().vertices.Length != 0) return;
            var layer = LayerMask.GetMask("StaticCollider");
            if (layer == 0) return;
            var bounds = new Bounds(roamingPlayer.position, new Vector3(64f, 12f, 64f));
            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(bounds, layer, NavMeshCollectGeometry.PhysicsColliders, 0,
                new List<NavMeshBuildMarkup>(), sources);
            sources.RemoveAll(source => source.component != null &&
                (source.component.GetComponentInParent<Door>() != null ||
                 source.component.GetComponentInParent<Gate>() != null));
            if (sources.Count == 0) return;
            var settings = NavMesh.GetSettingsByIndex(0);
            settings.agentRadius = 0.3f;
            settings.agentHeight = 1.8f;
            settings.overrideVoxelSize = true;
            settings.voxelSize = 0.08f;
            runtimeMesh = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            if (runtimeMesh != null) runtimeInstance = NavMesh.AddNavMeshData(runtimeMesh);
        }

        private void Update()
        {
            if (!registered || scriptMode || MainSystem.Instance == null ||
                MainSystem.Instance.GetCurrentState() != SystemState.Wander ||
                InputSystem.Instance == null || roamingPlayer == null || string.IsNullOrEmpty(roamingPlayer.objectId) ||
                !TryGet(roamingPlayer.objectId, out var player) || player == null) return;
            var input = InputSystem.Instance.GetMoveInput();
            if (input.sqrMagnitude > 0.001f)
                walkingManually = player.MoveManually(input, InputSystem.Instance.IsRunPressed());
            else if (walkingManually)
            {
                player.EndManualMove();
                walkingManually = false;
            }
        }

        public bool IsScriptMode { get { return scriptMode; } }
        public bool IsStepRunning { get { return scriptRunner != null; } }
        public int RemainingSteps { get { return script == null ? 0 : script.steps.Count - nextStep; } }
        public event Action<int, bool> StepFinished;

        public CharacterCatalog Catalog { get { return catalog; } set { catalog = value; } }
        public SubSystemType SystemType { get { return SubSystemType.Character; } }

        private void Start()
        {
            if (MainSystem.Instance != null &&
                MainSystem.Instance.GetSubSystem<CharacterSystem>(SubSystemType.Character) == null)
            {
                EnsureNavigation();
                MainSystem.Instance.RegisterSubSystem(this);
                registered = true;
            }
        }

        public void ResetToDefault(SystemState newState)
        {
            ExitScript();
        }

        public void OnSystemStateChange(SystemState newState)
        {
            // Entering a demo must not mutate roaming actors before InitAsScript captures them.
            if (newState == SystemState.Demostrate) return;
            if (scriptMode) ExitScript();
            if (roamingPlayer == null || string.IsNullOrEmpty(roamingPlayer.objectId)) return;
            if (TryGet(roamingPlayer.objectId, out var player))
            {
                if (scriptMode || player == null) return;
                if (newState == SystemState.Wander) player.SetVisible(roamingPlayer.visible);
                else
                {
                    player.CancelAction();
                    player.EndManualMove();
                    player.SetVisible(false);
                    walkingManually = false;
                }
                return;
            }
            if (newState != SystemState.Wander) return;
            if (!TryCreate(roamingPlayer, out _, out var error))
                Debug.LogWarning("Could not create roaming player: " + error, this);
        }

        public bool TryGet(string objectId, out CharacterActor actor)
        {
            return actors.TryGetValue(objectId, out actor);
        }

        // Camera system: the head bone pose is in world space.
        public bool TryGetHeadPose(string objectId, out Vector3 position, out Quaternion facing)
        {
            position = Vector3.zero;
            facing = Quaternion.identity;
            return TryGet(objectId, out var actor) && actor != null &&
                   actor.TryGetHeadPose(out position, out facing);
        }

        // Input system: direction is a world-space direction on the horizontal plane.
        public bool TrySetFacing(string objectId, Vector3 direction)
        {
            return TryGet(objectId, out var actor) && actor != null &&
                   actor.SetHeadAndBodyFacing(direction);
        }

        // Input system: a raycast may hit a child mesh or collider of the actor.
        public bool TryGetFromHit(GameObject hitObject, out CharacterActor actor)
        {
            actor = hitObject == null ? null : hitObject.GetComponentInParent<CharacterActor>();
            return actor != null && actor.ObjectId != null &&
                   actors.TryGetValue(actor.ObjectId, out var current) && current == actor;
        }

        public bool TryCreate(CharacterSpawn spawn, out CharacterActor actor, out string error)
        {
            actor = null;
            if (catalog == null) { error = "Character catalog is not assigned."; return false; }
            if (!catalog.Validate(out error)) return false;
            if (spawn == null || string.IsNullOrWhiteSpace(spawn.objectId) || actors.ContainsKey(spawn.objectId))
            {
                error = "Empty or duplicate object ID.";
                return false;
            }
            var model = catalog.Find(spawn.modelId);
            if (model == null)
            {
                error = "Unknown model ID: " + spawn.modelId;
                return false;
            }
            var instance = Instantiate(model.prefab, spawn.position, Quaternion.Euler(spawn.eulerAngles), transform);
            instance.name = spawn.objectId;
            actor = instance.GetComponent<CharacterActor>();
            if (actor == null) actor = instance.AddComponent<CharacterActor>();
            actor.Initialize(spawn.objectId, model, spawn.position, Quaternion.Euler(spawn.eulerAngles), spawn.visible);
            actors.Add(spawn.objectId, actor);
            error = null;
            return true;
        }

        public bool TryRemove(string objectId)
        {
            if (!actors.TryGetValue(objectId, out var actor)) return false;
            actors.Remove(objectId);
            actor.CancelAction();
            Destroy(actor.gameObject);
            return true;
        }

        public bool TryCreateBatch(IList<CharacterSpawn> spawns, out string error)
        {
            if (spawns == null) { error = "Spawn list is null."; return false; }
            if (!ValidateSpawns(spawns, false, out error)) return false;
            var created = new List<string>();
            foreach (var spawn in spawns)
            {
                if (TryCreate(spawn, out _, out error)) { created.Add(spawn.objectId); continue; }
                foreach (var id in created) TryRemove(id);
                return false;
            }
            return true;
        }

        public bool LoadScript(CharacterScript value, out string error)
        {
            if (scriptMode) { error = "Exit script mode before replacing the script."; return false; }
            if (value == null || value.initialCharacters == null || value.steps == null)
            {
                error = "Script or its lists are null.";
                return false;
            }
            if (!ValidateSpawns(value.initialCharacters, true, out error)) return false;
            var ids = new Dictionary<string, CharacterCatalog.Model>();
            foreach (var spawn in value.initialCharacters) ids.Add(spawn.objectId, catalog.Find(spawn.modelId));
            int lastIndex = int.MinValue;
            foreach (var step in value.steps)
            {
                if (step == null || step.commands == null || step.index <= lastIndex)
                {
                    error = "Time step indices must be strictly increasing.";
                    return false;
                }
                lastIndex = step.index;
                var used = new HashSet<string>();
                foreach (var command in step.commands)
                {
                    CharacterCatalog.Model model;
                    if (command == null || !ids.TryGetValue(command.objectId ?? "", out model) || !used.Add(command.objectId))
                    {
                        error = "Unknown or repeated object ID in step " + step.index;
                        return false;
                    }
                    if (!Enum.IsDefined(typeof(CharacterOperation), command.operation))
                    {
                        error = "Unknown operation in step " + step.index;
                        return false;
                    }
                    if (command.operation == CharacterOperation.PlayAnimation &&
                        (model.animatorController == null || model.FindAnimation(command.animationId) == null))
                    {
                        error = "Model " + model.modelId + " has no animation ID " + command.animationId;
                        return false;
                    }
                }
            }
            // Keep an owned copy: callers may reuse or edit their input after loading.
            script = JsonUtility.FromJson<CharacterScript>(JsonUtility.ToJson(value));
            error = null;
            return true;
        }

        // The demonstration folder stores the initialization table and script as
        // separate .asset files; this overload joins them for the existing runner.
        public bool LoadScript(CharacterInitializeTable table, CharacterScriptAsset asset, out string error)
        {
            if (table == null || asset == null)
            { error = "Character table or script asset is missing."; return false; }
            return LoadScript(new CharacterScript
            {
                initialCharacters = table.initialCharacters,
                steps = asset.steps
            }, out error);
        }

        public bool InitAsScript(out string error)
        {
            if (scriptMode || script == null) { error = "No loaded script, or already in script mode."; return false; }
            foreach (var pair in actors)
            {
                savedStates.Add(pair.Key, pair.Value.PauseForScript());
                savedActors.Add(pair.Key, pair.Value);
                savedActive.Add(pair.Key, pair.Value.gameObject.activeSelf);
                pair.Value.gameObject.SetActive(false);
            }
            actors.Clear();
            scriptMode = true;
            nextStep = 0;
            queuedSteps = 0;
            if (TryCreateBatch(script.initialCharacters, out error))
            {
                foreach (var step in script.steps)
                    foreach (var command in step.commands)
                        if (command.operation == CharacterOperation.PlayAnimation &&
                            !actors[command.objectId].SupportsAnimation(command.animationId))
                        {
                            error = "Animator has no state for animation ID " + command.animationId;
                            ExitScript();
                            return false;
                        }
                return true;
            }
            ExitScript();
            return false;
        }

        // Each call queues exactly one time step. The runner waits until every
        // asynchronous command in a step finishes before starting the next.
        public bool PerformScript()
        {
            if (!scriptMode || nextStep + queuedSteps >= script.steps.Count) return false;
            ++queuedSteps;
            if (scriptRunner == null) scriptRunner = StartCoroutine(RunSteps());
            return true;
        }

        public void ExitScript()
        {
            if (!scriptMode) return;
            if (scriptRunner != null) StopCoroutine(scriptRunner);
            scriptRunner = null;
            queuedSteps = 0;
            foreach (var actor in actors.Values)
            {
                actor.CancelAction();
                Destroy(actor.gameObject);
            }
            actors.Clear();
            foreach (var pair in savedActors)
            {
                pair.Value.gameObject.SetActive(savedActive[pair.Key]);
                pair.Value.RestoreAfterScript(savedStates[pair.Key]);
                actors.Add(pair.Key, pair.Value);
            }
            savedActors.Clear();
            savedActive.Clear();
            savedStates.Clear();
            scriptMode = false;
        }

        private IEnumerator RunSteps()
        {
            // Ensure StartCoroutine returns and assigns scriptRunner before any
            // step can complete synchronously (Face / SetVisible only).
            yield return null;
            while (queuedSteps > 0 && scriptMode)
            {
                --queuedSteps;
                var step = script.steps[nextStep++];
                int pending = 0;
                bool succeeded = true;
                foreach (var command in step.commands)
                {
                    if (!actors.TryGetValue(command.objectId, out var actor) || actor == null)
                    {
                        succeeded = false;
                        continue;
                    }
                    switch (command.operation)
                    {
                        case CharacterOperation.Move:
                            ++pending;
                            if (!actor.TryMoveTo(command.vector, command.run, ok => { if (!ok) succeeded = false; --pending; }))
                            { --pending; succeeded = false; }
                            break;
                        case CharacterOperation.PlayAnimation:
                            ++pending;
                            if (!actor.TryPlayAnimation(command.animationId, ok => { if (!ok) succeeded = false; --pending; }))
                            { --pending; succeeded = false; }
                            break;
                        case CharacterOperation.Face:
                            actor.Face(command.vector);
                            break;
                        case CharacterOperation.SetVisible:
                            actor.SetVisible(command.visible);
                            break;
                    }
                }
                while (pending > 0 && scriptMode) yield return null;
                if (scriptMode && StepFinished != null) StepFinished(step.index, succeeded);
            }
            scriptRunner = null;
        }

        private bool ValidateSpawns(IList<CharacterSpawn> spawns, bool ignoreCurrentActors, out string error)
        {
            if (catalog == null) { error = "Character catalog is not assigned."; return false; }
            if (!catalog.Validate(out error)) return false;
            var ids = new HashSet<string>();
            foreach (var spawn in spawns)
            {
                if (spawn == null || string.IsNullOrWhiteSpace(spawn.objectId) || !ids.Add(spawn.objectId) ||
                    (!ignoreCurrentActors && actors.ContainsKey(spawn.objectId)))
                { error = "Empty or duplicate object ID."; return false; }
                if (catalog.Find(spawn.modelId) == null)
                { error = "Unknown model ID: " + spawn.modelId; return false; }
            }
            error = null;
            return true;
        }

        private void OnDestroy()
        {
            if (scriptMode) ExitScript();
            if (registered && MainSystem.Instance != null) MainSystem.Instance.UnregisterSubSystem(this);
            if (runtimeInstance.valid) runtimeInstance.Remove();
            if (runtimeMesh != null) Destroy(runtimeMesh);
        }
    }
}
