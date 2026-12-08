using System;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;

namespace GoodHouse.Characters
{
    [RequireComponent(typeof(NavMeshAgent))]
    public sealed class CharacterActor : MonoBehaviour
    {
        public string ObjectId { get; private set; }
        public string ModelId { get; private set; }
        public bool IsBusy { get { return currentAction != null; } }
        public bool IsVisible { get; private set; }

        private CharacterCatalog.Model model;
        private NavMeshAgent agent;
        private Animator animator;
        private Transform head;
        private Renderer[] renderers;
        private Coroutine currentAction;
        private Action<bool> completion;
        private int actionVersion;
        private string locomotionState;
        private Collider[] doorHits = new Collider[12];

        public void Initialize(string objectId, CharacterCatalog.Model definition, Vector3 position, Quaternion rotation, bool visible)
        {
            ObjectId = objectId;
            ModelId = definition.modelId;
            model = definition;
            transform.SetPositionAndRotation(position, rotation);
            agent = GetComponent<NavMeshAgent>();
            animator = GetComponentInChildren<Animator>();
            if (animator != null && animator.isHuman)
                head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (head == null)
            {
                foreach (var bone in GetComponentsInChildren<Transform>(true))
                    if (bone.name == "Bip01 Head") { head = bone; break; }
            }
            renderers = GetComponentsInChildren<Renderer>(true);
            agent.speed = model.walkSpeed;
            agent.updateRotation = true;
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

        // World-space head pose for the camera subsystem. Returns false when
        // the configured model has no discoverable head bone.
        public bool TryGetHeadPose(out Vector3 position, out Quaternion rotation)
        {
            position = head != null ? head.position : Vector3.zero;
            rotation = head != null ? head.rotation : Quaternion.identity;
            return head != null;
        }

        public bool TryMoveTo(Vector3 destination, bool run, Action<bool> onComplete = null)
        {
            if (!agent.isOnNavMesh) return false;
            var path = new NavMeshPath();
            if (!agent.CalculatePath(destination, path) || path.status != NavMeshPathStatus.PathComplete) return false;
            CancelAction();
            agent.speed = run ? model.runSpeed : model.walkSpeed;
            if (!agent.SetPath(path)) return false;
            if (animator != null) animator.speed = run ? Mathf.Max(1f, model.runSpeed / Mathf.Max(0.1f, model.walkSpeed)) : 1f;
            locomotionState = run && HasState(model.runState) ? model.runState : model.walkState;
            completion = onComplete;
            currentAction = StartCoroutine(WaitForArrival(++actionVersion));
            return true;
        }

        public bool TryPlayAnimation(string animationId, Action<bool> onComplete = null)
        {
            if (!SupportsAnimation(animationId)) return false;
            var action = model.FindAnimation(animationId);
            CancelAction();
            // Animation clips control the pose only. Root motion is disabled, and the
            // previous locomotion state is restored on completion or interruption.
            completion = onComplete;
            animator.speed = 1f;
            PlayState(action.stateName);
            currentAction = StartCoroutine(WaitForAnimation(++actionVersion, action.duration));
            return true;
        }

        public void Face(Vector3 eulerAngles)
        {
            CancelAction();
            transform.rotation = Quaternion.Euler(eulerAngles);
        }

        public void CancelAction()
        {
            ++actionVersion;
            if (currentAction != null) StopCoroutine(currentAction);
            currentAction = null;
            if (agent != null && agent.isOnNavMesh) agent.ResetPath();
            locomotionState = model != null ? model.idleState : null;
            if (animator != null) animator.speed = 1f;
            PlayState(locomotionState);
            var callback = completion;
            completion = null;
            if (callback != null) callback(false);
        }

        private IEnumerator WaitForArrival(int version)
        {
            // SetPath may not report hasPath until the next NavMesh update.
            yield return null;
            float elapsed = 0f;
            while (version == actionVersion)
            {
                elapsed += Time.deltaTime;
                if (!agent.pathPending && agent.pathStatus == NavMeshPathStatus.PathComplete &&
                    agent.remainingDistance <= agent.stoppingDistance + 0.05f && agent.velocity.sqrMagnitude < 0.01f)
                {
                    Finish(true);
                    yield break;
                }
                if ((!agent.pathPending && agent.pathStatus == NavMeshPathStatus.PathInvalid) || elapsed > 60f)
                {
                    Finish(false);
                    yield break;
                }
                OpenNearbyDoors();
                PlayState(agent.velocity.magnitude > 0.05f ? locomotionState : model.idleState);
                yield return null;
            }
        }

        private IEnumerator WaitForAnimation(int version, float duration)
        {
            float elapsed = 0f;
            while (version == actionVersion && elapsed < duration)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }
            if (version == actionVersion) Finish(true);
        }

        private void Finish(bool succeeded)
        {
            currentAction = null;
            if (agent.isOnNavMesh) agent.ResetPath();
            locomotionState = model.idleState;
            if (animator != null) animator.speed = 1f;
            PlayState(locomotionState);
            var callback = completion;
            completion = null;
            if (callback != null) callback(succeeded);
        }

        private void OpenNearbyDoors()
        {
            int count = Physics.OverlapSphereNonAlloc(transform.position, 1.2f, doorHits);
            for (int i = 0; i < count; ++i)
            {
                var behaviours = doorHits[i].GetComponents<MonoBehaviour>();
                foreach (var behaviour in behaviours)
                    if (behaviour is ICharacterDoor door) door.OpenForCharacter(this);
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
            if (currentAction != null) CancelAction();
        }
    }
}
