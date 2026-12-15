using System;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;

namespace GoodHouse.Characters
{
    [RequireComponent(typeof(NavMeshAgent))]
    public sealed class CharacterActor : MonoBehaviour
    {
        internal enum ActionKind { None, Move, Animation }

        internal struct BonePose
        {
            public Transform bone;
            public Vector3 position;
            public Quaternion rotation;
            public Vector3 scale;
        }

        public sealed class State
        {
            internal Vector3 position;
            internal Quaternion rotation;
            internal bool visible;
            internal BonePose[] pose;
            internal int animatorHash;
            internal float animatorTime;
            internal float animatorSpeed;
            internal ActionKind kind;
            internal Vector3 destination;
            internal bool run;
            internal string animationId;
            internal float animationRemaining;
            internal Action<bool> callback;
            internal State beforeAnimation;
            internal float requestedYaw, currentYaw;
            internal bool turningHead;
        }

        public string ObjectId { get; private set; }
        public string ModelId { get; private set; }
        public bool IsBusy { get { return kind != ActionKind.None; } }
        public bool IsVisible { get; private set; }

        private CharacterCatalog.Model model;
        private NavMeshAgent agent;
        private Animator animator;
        private Transform head, motionRoot;
        private Vector3 rootAnchor;
        private float viewYaw, viewPitch = 10f;

        public Quaternion ViewRotation => Quaternion.Euler(viewPitch, viewYaw, 0f);

        // Mouse deltas in degrees. Looking around never cancels a click-to-move path.
        public void RotateView(float yawDelta, float pitchDelta)
        {
            viewYaw = Mathf.Repeat(viewYaw + yawDelta, 360f);
            viewPitch = Mathf.Clamp(viewPitch + pitchDelta, -30f, 55f);
            if (!IsBusy) AlignBodyToView();
        }

        private void AlignBodyToView()
        {
            hasRequestedHeadRotation = false;
            currentHeadYaw = 0f;
            transform.rotation = Quaternion.Euler(0f, viewYaw, 0f);
        }
        private Renderer[] renderers;
        private Coroutine currentAction;
        private Action<bool> completion;
        private ActionKind kind;
        private int actionVersion;
        private string locomotionState;
        private string animationId;
        private float animationRemaining;
        private State beforeAnimation;
        private Vector3 destination;
        private bool run;
        private float requestedHeadYaw;
        private float currentHeadYaw;
        private Quaternion staticHeadRelativeRotation;
        private bool hasRequestedHeadRotation;
        private readonly Collider[] doorHits = new Collider[64];

        public void Initialize(string objectId, CharacterCatalog.Model definition, Vector3 position, Quaternion rotation, bool visible)
        {
            ObjectId = objectId;
            ModelId = definition.modelId;
            model = definition;
            transform.SetPositionAndRotation(position, rotation);
            agent = GetComponent<NavMeshAgent>();
            animator = GetComponentInChildren<Animator>();
            if (animator != null && animator.isHuman) head = animator.GetBoneTransform(HumanBodyBones.Head);
            viewYaw = rotation.eulerAngles.y;
            foreach (var bone in GetComponentsInChildren<Transform>(true))
            {
                if (head == null && bone.name == "Bip01 Head") head = bone;
                if (bone.name == "Bip01" && bone != transform) motionRoot = bone;
            }
            if (motionRoot != null) rootAnchor = transform.InverseTransformPoint(motionRoot.position);
            if (head != null) staticHeadRelativeRotation = Quaternion.Inverse(transform.rotation) * head.rotation;
            renderers = GetComponentsInChildren<Renderer>(true);
            agent.speed = model.walkSpeed;
            agent.updateRotation = true;
            TryEnableNavMeshAgent();
            if (animator != null)
            {
                if (model.animatorController != null) animator.runtimeAnimatorController = model.animatorController;
                animator.applyRootMotion = false;
            }
            locomotionState = model.idleState;
            SetVisible(visible);
            PlayState(locomotionState);
        }

        public void SetVisible(bool visible)
        {
            IsVisible = visible;
            if (renderers != null)
                foreach (var item in renderers) item.enabled = visible;
        }

        public bool SupportsAnimation(string id)
        {
            var action = model.FindAnimation(id);
            return action != null && animator != null && animator.runtimeAnimatorController != null &&
                   animator.HasState(0, Animator.StringToHash(action.stateName));
        }

        public bool TryGetHeadPose(out Vector3 position, out Quaternion rotation)
        {
            position = head != null ? head.position : Vector3.zero;
            rotation = head != null ? head.rotation : Quaternion.identity;
            return head != null;
        }

        // Returns true when the move was accepted; completion reports whether a
        // complete path was found and reached after doors had time to open.
        public bool TryMoveTo(Vector3 target, bool shouldRun, Action<bool> onComplete = null)
        {
            if (!TryEnableNavMeshAgent()) return false;
            CancelAction();
            StartMove(target, shouldRun, onComplete);
            return true;
        }

        private bool TryEnableNavMeshAgent()
        {
            if (agent == null) return false;
            if (agent.enabled) return agent.isOnNavMesh;

            var filter = new NavMeshQueryFilter
            {
                agentTypeID = agent.agentTypeID,
                areaMask = agent.areaMask
            };
            if (!NavMesh.SamplePosition(transform.position, out var hit, 0.5f, filter)) return false;

            transform.position = hit.position;
            agent.enabled = true;
            if (agent.isOnNavMesh) return true;
            agent.enabled = false;
            return false;
        }

        public bool TryPlayAnimation(string id, Action<bool> onComplete = null)
        {
            if (!SupportsAnimation(id)) return false;
            if (kind == ActionKind.Animation) FinishAnimation(false);
            var prior = CaptureState();
            PauseWithoutCallback();
            StartAnimation(id, model.FindAnimation(id).duration, prior, onComplete, 0f);
            return true;
        }

        internal bool MoveManually(Vector2 input)
        {
            if (!TryEnableNavMeshAgent()) return false;
            if (IsBusy) CancelAction();
            AlignBodyToView();
            var direction = transform.rotation * new Vector3(input.x, 0f, input.y);
            OpenNearbyDoors();
            agent.Move(direction * (model.walkSpeed * Time.deltaTime));
            PlayState(model.walkState);
            return true;
        }

        internal void EndManualMove()
        {
            if (!IsBusy) PlayState(model.idleState);
        }

        public void Face(Vector3 eulerAngles)
        {
            viewYaw = eulerAngles.y;
            CancelAction();
            hasRequestedHeadRotation = false;
            currentHeadYaw = 0f;
            transform.rotation = Quaternion.Euler(eulerAngles);
        }

        // A small turn uses the head bone; a larger turn rotates the whole actor.
        // This does not cancel navigation or an in-progress animation.
        public bool SetHeadAndBodyFacing(Vector3 worldDirection)
        {
            worldDirection.y = 0f;
            if (worldDirection.sqrMagnitude < 0.0001f) return false;
            var desired = Quaternion.LookRotation(worldDirection.normalized, Vector3.up);
            float angle = Quaternion.Angle(transform.rotation, desired);
            if (angle > 55f || head == null)
            {
                hasRequestedHeadRotation = false;
                currentHeadYaw = 0f;
                transform.rotation = desired;
            }
            else
            {
                requestedHeadYaw = Vector3.SignedAngle(transform.forward, worldDirection.normalized, Vector3.up);
                hasRequestedHeadRotation = true;
            }
            return true;
        }

        private void LateUpdate()
        {
            // Rocketbox walk clips translate Bip01 over each cycle. Keep the agent
            // as the only horizontal driver while retaining vertical gait motion.
            if (motionRoot != null && kind != ActionKind.Animation && animator != null &&
                animator.isActiveAndEnabled && animator.runtimeAnimatorController != null)
            {
                int hash = animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
                if (hash == Animator.StringToHash(model.walkState) ||
                    (!string.IsNullOrEmpty(model.runState) && hash == Animator.StringToHash(model.runState)))
                {
                    Vector3 anchor = transform.TransformPoint(rootAnchor);
                    anchor.y = motionRoot.position.y;
                    motionRoot.position = anchor;
                }
            }
            if (hasRequestedHeadRotation && head != null)
            {
                currentHeadYaw = Mathf.MoveTowards(currentHeadYaw, requestedHeadYaw, 180f * Time.deltaTime);
                var baseRotation = animator != null && animator.enabled && animator.runtimeAnimatorController != null
                    ? head.rotation
                    : transform.rotation * staticHeadRelativeRotation;
                head.rotation = Quaternion.AngleAxis(currentHeadYaw, Vector3.up) * baseRotation;
            }
        }

        public void CancelAction()
        {
            if (kind == ActionKind.Animation) FinishAnimation(false);
            if (kind == ActionKind.Move) FinishMove(false);
        }

        // Script mode pauses actions without reporting failure to their callers.
        public State PauseForScript()
        {
            var state = CaptureState();
            PauseWithoutCallback();
            return state;
        }

        public void RestoreAfterScript(State state)
        {
            if (state == null) return;
            PauseWithoutCallback();
            RestoreState(state);
        }

        private void StartMove(Vector3 target, bool shouldRun, Action<bool> callback)
        {
            destination = target;
            run = shouldRun;
            completion = callback;
            kind = ActionKind.Move;
            agent.speed = shouldRun ? model.runSpeed : model.walkSpeed;
            locomotionState = shouldRun && HasState(model.runState) ? model.runState : model.walkState;
            if (animator != null) animator.speed = shouldRun ? Mathf.Max(1f, model.runSpeed / Mathf.Max(0.1f, model.walkSpeed)) : 1f;
            int version = ++actionVersion;
            currentAction = StartCoroutine(MoveRoutine(version));
        }

        private IEnumerator MoveRoutine(int version)
        {
            yield return null;
            var path = new NavMeshPath();
            float elapsed = 0f;
            while (version == actionVersion)
            {
                if (agent.CalculatePath(destination, path) && path.status == NavMeshPathStatus.PathComplete && agent.SetPath(path)) break;
                OpenDoorsAlongRoute(destination);
                elapsed += Time.deltaTime;
                if (elapsed > 3f) { FinishMove(false); yield break; }
                yield return null;
            }
            elapsed = 0f;
            while (version == actionVersion)
            {
                elapsed += Time.deltaTime;
                if (!agent.pathPending && agent.pathStatus == NavMeshPathStatus.PathComplete &&
                    agent.remainingDistance <= agent.stoppingDistance + 0.05f && agent.velocity.sqrMagnitude < 0.01f)
                { FinishMove(true); yield break; }
                if ((!agent.pathPending && agent.pathStatus == NavMeshPathStatus.PathInvalid) || elapsed > 60f)
                { FinishMove(false); yield break; }
                OpenNearbyDoors();
                PlayState(agent.velocity.magnitude > 0.05f ? locomotionState : model.idleState);
                yield return null;
            }
        }

        private void StartAnimation(string id, float remaining, State prior, Action<bool> callback, float normalizedTime)
        {
            animationId = id;
            animationRemaining = remaining;
            beforeAnimation = prior;
            completion = callback;
            kind = ActionKind.Animation;
            animator.speed = 1f;
            animator.Play(model.FindAnimation(id).stateName, 0, normalizedTime);
            int version = ++actionVersion;
            currentAction = StartCoroutine(AnimationRoutine(version));
        }

        private IEnumerator AnimationRoutine(int version)
        {
            while (version == actionVersion && animationRemaining > 0f)
            {
                animationRemaining -= Time.deltaTime;
                yield return null;
            }
            if (version == actionVersion) FinishAnimation(true);
        }

        private void FinishAnimation(bool success)
        {
            var callback = completion;
            var prior = beforeAnimation;
            PauseWithoutCallback();
            RestoreState(prior);
            if (callback != null) callback(success);
        }

        private void FinishMove(bool success)
        {
            var callback = completion;
            PauseWithoutCallback();
            locomotionState = model.idleState;
            if (animator != null) animator.speed = 1f;
            PlayState(locomotionState);
            if (callback != null) callback(success);
        }

        private void PauseWithoutCallback()
        {
            ++actionVersion;
            if (currentAction != null) StopCoroutine(currentAction);
            currentAction = null;
            if (agent != null && agent.isOnNavMesh) agent.ResetPath();
            kind = ActionKind.None;
            completion = null;
            beforeAnimation = null;
        }

        private State CaptureState()
        {
            var state = new State
            {
                position = transform.position, rotation = transform.rotation,
                visible = IsVisible, kind = kind, destination = destination,
                run = run, animationId = animationId, animationRemaining = animationRemaining,
                callback = completion, beforeAnimation = beforeAnimation,
                requestedYaw = requestedHeadYaw, currentYaw = currentHeadYaw, turningHead = hasRequestedHeadRotation,
                animatorSpeed = animator != null ? animator.speed : 1f
            };
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                var info = animator.GetCurrentAnimatorStateInfo(0);
                state.animatorHash = info.fullPathHash;
                state.animatorTime = info.normalizedTime;
            }
            var bones = GetComponentsInChildren<Transform>(true);
            state.pose = new BonePose[bones.Length];
            for (int i = 0; i < bones.Length; ++i)
                state.pose[i] = new BonePose { bone = bones[i], position = bones[i].localPosition,
                    rotation = bones[i].localRotation, scale = bones[i].localScale };
            return state;
        }

        private void RestoreState(State state)
        {
            if (state == null) return;
            hasRequestedHeadRotation = state.turningHead;
            currentHeadYaw = state.currentYaw;
            requestedHeadYaw = state.requestedYaw;
            if (agent != null && agent.isOnNavMesh) agent.Warp(state.position);
            transform.SetPositionAndRotation(state.position, state.rotation);
            SetVisible(state.visible);
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                animator.speed = state.animatorSpeed;
                if (state.animatorHash != 0) animator.Play(state.animatorHash, 0, state.animatorTime);
                else PlayState(model.idleState);
                animator.Update(0f);
            }
            if (state.pose != null)
                foreach (var bone in state.pose)
                    if (bone.bone != null && bone.bone != transform)
                    {
                        bone.bone.localPosition = bone.position;
                        bone.bone.localRotation = bone.rotation;
                        bone.bone.localScale = bone.scale;
                    }
            transform.SetPositionAndRotation(state.position, state.rotation);
            if (state.kind == ActionKind.Move && agent != null && agent.isOnNavMesh)
                StartMove(state.destination, state.run, state.callback);
            else if (state.kind == ActionKind.Animation && SupportsAnimation(state.animationId))
                StartAnimation(state.animationId, state.animationRemaining, state.beforeAnimation,
                    state.callback, state.animatorTime);
        }

        private void OpenNearbyDoors()
        {
            OpenDoors(Physics.OverlapSphereNonAlloc(transform.position, 1.2f, doorHits, -1, QueryTriggerInteraction.Collide));
        }

        private void OpenDoorsAlongRoute(Vector3 target)
        {
            OpenDoors(Physics.OverlapCapsuleNonAlloc(transform.position + Vector3.up, target + Vector3.up,
                1.2f, doorHits, -1, QueryTriggerInteraction.Collide));
        }

        private void OpenDoors(int count)
        {
            for (int i = 0; i < count; ++i)
            {
                var hit = doorHits[i];
                var adapter = hit.GetComponentInParent<ICharacterDoor>();
                if (adapter != null) { adapter.OpenForCharacter(this); continue; }
                var service = InteractSystem.Instance;
                var item = hit.GetComponentInParent<InteractableBase>();
                if (service == null || (!(item is Door) && !(item is Gate))) continue;
                var id = item.GetID();
                if (string.IsNullOrEmpty(id)) continue;
                var state = service.GetItemState(id);
                if (state != null && state.TryGetValue("switch_state", out var opened) && opened == 0f)
                    service.Apply(Command.Switch, new System.Collections.Generic.List<string> { id });
            }
        }

        private bool HasState(string state)
        {
            return animator != null && !string.IsNullOrEmpty(state) && animator.runtimeAnimatorController != null &&
                   animator.HasState(0, Animator.StringToHash(state));
        }

        private void PlayState(string state)
        {
            if (!HasState(state)) return;
            if (animator.GetCurrentAnimatorStateInfo(0).shortNameHash != Animator.StringToHash(state))
                animator.Play(state, 0, 0f);
        }

        private void OnDestroy()
        {
            if (kind != ActionKind.None) PauseWithoutCallback();
        }
    }
}
