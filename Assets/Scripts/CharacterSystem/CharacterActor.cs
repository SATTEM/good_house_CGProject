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
            internal float requestedYaw, currentYaw, viewYaw, viewPitch, runPhase;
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
        private bool manualMove, followAfterMove;
        private int lastLookFrame = -1;
        private float runPhase;
        private RunSide left, right;
        private Transform spine;

        // Generic Rocketbox rigs do not expose Humanoid IK. Aim each segment
        // using its actual child direction, independent of FBX local axes.
        private sealed class RunSide
        {
            private Transform thigh, calf, foot, upperArm, forearm, hand;

            public RunSide(Transform[] bones, string prefix)
            {
                Transform Find(string part) => Array.Find(bones, b => b.name == prefix + part);
                thigh = Find("Thigh"); calf = Find("Calf"); foot = Find("Foot");
                upperArm = Find("UpperArm"); forearm = Find("Forearm"); hand = Find("Hand");
            }

            private static void Aim(Transform joint, Transform child, Vector3 direction)
            {
                if (joint == null || child == null) return;
                Vector3 from = child.position - joint.position;
                if (from.sqrMagnitude > .000001f)
                    joint.rotation = Quaternion.FromToRotation(from, direction) * joint.rotation;
            }

            public void Pose(Transform body, float phase)
            {
                float swing = Mathf.Sin(phase);
                float recovery = Mathf.Max(0f, Mathf.Cos(phase));
                Vector3 Segment(float degrees) =>
                    body.rotation * Quaternion.Euler(-degrees, 0f, 0f) * Vector3.down;
                float thighAngle = 16f + 35f * swing;
                float knee = 27f + 59f * recovery + 12f * swing;
                Quaternion footRotation = foot != null ? foot.rotation : Quaternion.identity;
                Aim(thigh, calf, Segment(thighAngle));
                Aim(calf, foot, Segment(thighAngle - knee));
                if (foot != null) foot.rotation = Quaternion.AngleAxis(32f * recovery, body.right) * footRotation;
                float arm = -15f - 32f * swing;
                Aim(upperArm, forearm, Segment(arm));
                Aim(forearm, hand, Segment(arm + 82f));
            }
        }

        public Quaternion ViewRotation => Quaternion.Euler(viewPitch, viewYaw, 0f);

        // Mouse deltas in degrees. Looking around never cancels a click-to-move path.
        public void RotateView(float yawDelta, float pitchDelta)
        {
            viewYaw = Mathf.Repeat(viewYaw + yawDelta, 360f);
            viewPitch = Mathf.Clamp(viewPitch + pitchDelta, -30f, 55f);
            lastLookFrame = Time.frameCount;
            if (!IsBusy && !manualMove && !followAfterMove)
                SetHeadAndBodyFacing(Quaternion.Euler(0f, viewYaw, 0f) * Vector3.forward);
        }

        private void AlignBodyToView()
        {
            hasRequestedHeadRotation = false;
            currentHeadYaw = 0f;
            transform.rotation = Quaternion.RotateTowards(transform.rotation,
                Quaternion.Euler(0f, viewYaw, 0f), 360f * Time.deltaTime);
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
            var rig = GetComponentsInChildren<Transform>(true);
            left = new RunSide(rig, "Bip01 L ");
            right = new RunSide(rig, "Bip01 R ");
            spine = Array.Find(rig, b => b.name == "Bip01 Spine");
            foreach (var bone in rig)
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

        // Camera axes differ from the imported bone axes. Keep the raw pose API
        // intact for animation consumers and remove the bind-pose offset here.
        public bool TryGetEyePose(out Vector3 position, out Quaternion rotation)
        {
            if (!TryGetHeadPose(out position, out rotation)) return false;
            Vector3 forward = rotation * Quaternion.Inverse(staticHeadRelativeRotation) * Vector3.forward;
            Vector3 flat = Vector3.ProjectOnPlane(forward, Vector3.up);
            float yaw = flat.sqrMagnitude > .0001f ? Quaternion.LookRotation(flat).eulerAngles.y : transform.eulerAngles.y;
            float pitch = -Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            rotation = Quaternion.Euler(Mathf.Clamp(pitch, -60f, 70f), yaw, 0f);
            return true;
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

        internal bool MoveManually(Vector2 input, bool is_running = false)
        {
            if (!TryEnableNavMeshAgent()) return false;
            if (IsBusy) CancelAction();

            run = is_running;
            followAfterMove = false;
            manualMove = true;
            AlignBodyToView();

            float speed = run ? model.runSpeed : model.walkSpeed;
            var direction = Quaternion.Euler(0f, viewYaw, 0f) * new Vector3(input.x, 0f, input.y);

            OpenNearbyDoors();
            agent.Move(direction * (speed * Time.deltaTime));

            bool hasRunState = run && HasState(model.runState);
            locomotionState = hasRunState ? model.runState : model.walkState;
            PlayState(locomotionState);

            if (animator != null)
            {
                if (hasRunState)
                    animator.speed = 1f; // Run 有自己的 clip，不加速
                else if (run)
                    animator.speed = Mathf.Max(1f, model.runSpeed / Mathf.Max(0.1f, model.walkSpeed));
                else
                    animator.speed = 1f;
            }

            return true;
        }

        internal void EndManualMove()
        {
            manualMove = false;
            run = false;
            if (animator != null) animator.speed = 1f;
            if (!IsBusy) PlayState(model.idleState);
        }

        public void Face(Vector3 eulerAngles)
        {
            CancelAction();
            followAfterMove = false;
            viewYaw = eulerAngles.y;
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
            followAfterMove = false;
            viewYaw = desired.eulerAngles.y;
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
            // Follow path turns unless the user is actively orbiting. Never apply
            // an old camera yaw to the body when the agent finishes turning.
            if (followAfterMove && !IsBusy && !manualMove)
            {
                viewYaw = Mathf.MoveTowardsAngle(viewYaw, transform.eulerAngles.y, 240f * Time.deltaTime);
                followAfterMove = Mathf.Abs(Mathf.DeltaAngle(viewYaw, transform.eulerAngles.y)) > 1f;
            }
            if (kind == ActionKind.Move && lastLookFrame != Time.frameCount)
                viewYaw = Mathf.MoveTowardsAngle(viewYaw, transform.eulerAngles.y, 240f * Time.deltaTime);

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
                    if ((kind == ActionKind.Move || manualMove) && run && model.runState == "Run" &&
                            hash == Animator.StringToHash(model.runState) && spine != null)
                    {
                        float phaseSpeed = manualMove
                            ? (run ? model.runSpeed : model.walkSpeed)
                            : agent.velocity.magnitude;
                        // Run uses the idle clip as a neutral pose, not a sped-up walk.
                        runPhase = Mathf.Repeat(runPhase + phaseSpeed * Time.deltaTime *
                            (2f * Mathf.PI / 2.05f), 2f * Mathf.PI);
                        motionRoot.position += Vector3.up * (.045f * Mathf.Cos(2f * runPhase) - .065f);
                        spine.rotation = Quaternion.AngleAxis(10f, transform.right) * spine.rotation;
                        left.Pose(transform, runPhase);
                        right.Pose(transform, runPhase + Mathf.PI);
                    }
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
            manualMove = followAfterMove = false;
            hasRequestedHeadRotation = false;
            currentHeadYaw = 0f;
            destination = target;
            run = shouldRun;
            completion = callback;
            kind = ActionKind.Move;
            agent.speed = shouldRun ? model.runSpeed : model.walkSpeed;
            locomotionState = shouldRun && HasState(model.runState) ? model.runState : model.walkState;
            if (animator != null) animator.speed = 1f;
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
                OpenNearbyDoors();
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
            // Keep the view direction. Small mouse deltas after a path must not snap the body.
            if (Mathf.Abs(Mathf.DeltaAngle(viewYaw, transform.eulerAngles.y)) > 55f)
                followAfterMove = true;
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
                viewYaw = viewYaw, viewPitch = viewPitch, runPhase = runPhase,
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
            viewYaw = state.viewYaw;
            viewPitch = state.viewPitch;
            runPhase = state.runPhase;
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

        private void OpenDoors(int count)
        {
            for (int i = 0; i < count; ++i)
            {
                var hit = doorHits[i];
                if (hit == null) continue;
                var adapter = hit.GetComponentInParent<ICharacterDoor>();
                var item = hit.GetComponentInParent<InteractableBase>();
                if (adapter == null && !(item is Door) && !(item is Gate)) continue;
                Vector3 origin = transform.position + Vector3.up;
                Vector3 delta = (hit is MeshCollider mesh && !mesh.convex
                    ? hit.bounds.ClosestPoint(origin) : hit.ClosestPoint(origin)) - origin;
                if (delta.sqrMagnitude > 1.2f * 1.2f) continue;
                if (delta.sqrMagnitude > .001f && Physics.Raycast(origin, delta.normalized, out var obstruction,
                    delta.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                    obstruction.collider != hit && !obstruction.transform.IsChildOf(hit.transform)) continue;
                if (adapter != null) { adapter.OpenForCharacter(this); continue; }
                var service = InteractSystem.Instance;
                if (service == null) continue;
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
