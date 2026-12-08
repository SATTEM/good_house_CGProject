using System;
using System.Collections.Generic;
using UnityEngine;

namespace GoodHouse.Characters
{
    [CreateAssetMenu(menuName = "Good House/Character Catalog")]
    public sealed class CharacterCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class Model
        {
            public string modelId;
            public GameObject prefab;
            public RuntimeAnimatorController animatorController;
            public string idleState = "Idle";
            public string walkState = "Walk";
            public string runState = "Run";
            public float walkSpeed = 1.5f;
            public float runSpeed = 3.5f;
            public List<AnimationAction> animations = new List<AnimationAction>();

            public AnimationAction FindAnimation(string id)
            {
                return animations.Find(x => x != null && x.id == id);
            }
        }

        [Serializable]
        public sealed class AnimationAction
        {
            public string id;
            public string stateName;
            public AnimationClip clip;
            [Min(0.01f)] public float duration = 1f;
        }

        public List<Model> models = new List<Model>();

        public Model Find(string modelId)
        {
            return models.Find(x => x != null && x.modelId == modelId);
        }

        public bool Validate(out string error)
        {
            var ids = new HashSet<string>();
            foreach (var model in models)
            {
                if (model == null || string.IsNullOrWhiteSpace(model.modelId) || !ids.Add(model.modelId) ||
                    model.prefab == null || model.animatorController == null || model.animations == null ||
                    model.walkSpeed <= 0f || model.runSpeed <= 0f)
                {
                    error = "Catalog contains an empty, duplicate, or unassigned model ID.";
                    return false;
                }
                var actions = new HashSet<string>();
                foreach (var action in model.animations)
                {
                    if (action == null || string.IsNullOrWhiteSpace(action.id) || string.IsNullOrWhiteSpace(action.stateName) || !actions.Add(action.id))
                    {
                        error = "Invalid animation action in model " + model.modelId;
                        return false;
                    }
                    if (model.animatorController == null || action.clip == null ||
                        Array.IndexOf(model.animatorController.animationClips, action.clip) < 0)
                    {
                        error = "Animation " + action.id + " is not included in the controller for " + model.modelId;
                        return false;
                    }
                }
            }
            error = null;
            return true;
        }
    }
}
