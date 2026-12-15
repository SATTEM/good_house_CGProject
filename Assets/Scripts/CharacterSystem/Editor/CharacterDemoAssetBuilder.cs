using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace GoodHouse.Characters.Editor
{
    public static class CharacterDemoAssetBuilder
    {
        private const string Root = "Assets/Scripts/CharacterSystem";
        private const string Generated = Root + "/Generated";

        [MenuItem("Good House/Characters/Create Demo Assets")]
        public static void Create()
        {
            if (!AssetDatabase.IsValidFolder(Generated)) AssetDatabase.CreateFolder(Root, "Generated");
            if (AssetDatabase.LoadAssetAtPath<CharacterCatalog>(Generated + "/DemoCatalog.asset") != null)
            {
                Selection.activeObject = AssetDatabase.LoadAssetAtPath<CharacterCatalog>(Generated + "/DemoCatalog.asset");
                Debug.Log("Demo assets already exist in " + Generated);
                return;
            }

            var source = new GameObject("Demo Character");
            source.SetActive(false);
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(source.transform, false);
            body.transform.localPosition = Vector3.up;
            Object.DestroyImmediate(body.GetComponent<Collider>());
            var arm = GameObject.CreatePrimitive(PrimitiveType.Cube);
            arm.name = "Arm";
            arm.transform.SetParent(source.transform, false);
            arm.transform.localPosition = new Vector3(0.65f, 1.2f, 0);
            arm.transform.localScale = new Vector3(0.25f, 0.8f, 0.25f);
            Object.DestroyImmediate(arm.GetComponent<Collider>());
            source.AddComponent<Animator>();
            source.AddComponent<UnityEngine.AI.NavMeshAgent>().enabled = false;
            source.AddComponent<CharacterActor>();
            source.SetActive(true);
            var prefab = PrefabUtility.SaveAsPrefabAsset(source, Generated + "/DemoCharacter.prefab");
            Object.DestroyImmediate(source);

            var controller = AnimatorController.CreateAnimatorControllerAtPath(Generated + "/Demo.controller");
            controller.layers[0].stateMachine.defaultState = AddState(controller, "Idle", 0f, 0f, true);
            AddState(controller, "Walk", 0.12f, 0f, true);
            AddState(controller, "Run", 0.2f, 0f, true);
            AddState(controller, "Wave", 0f, -70f, false);

            var catalog = AssetDatabase.LoadAssetAtPath<CharacterCatalog>(Generated + "/DemoCatalog.asset");
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<CharacterCatalog>();
                AssetDatabase.CreateAsset(catalog, Generated + "/DemoCatalog.asset");
            }
            catalog.models = new List<CharacterCatalog.Model>
            {
                new CharacterCatalog.Model
                {
                    modelId = "Demo", prefab = prefab, animatorController = controller,
                    idleState = "Idle", walkState = "Walk", runState = "Run",
                    animations = new List<CharacterCatalog.AnimationAction>
                    {
                        new CharacterCatalog.AnimationAction { id = "Wave", stateName = "Wave",
                            clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(Generated + "/Wave.anim"), duration = 1f }
                    }
                }
            };
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Selection.activeObject = catalog;
            Debug.Log("Created Good House character prefab, controller, and catalog in " + Generated);
        }

        private static AnimatorState AddState(AnimatorController controller, string name, float bounce, float armAngle, bool loop)
        {
            string path = Generated + "/" + name + ".anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null)
            {
                clip = new AnimationClip { name = name, frameRate = 30 };
                AssetDatabase.CreateAsset(clip, path);
            }
            var bounceCurve = new AnimationCurve(new Keyframe(0, 1), new Keyframe(0.25f, 1 + bounce), new Keyframe(0.5f, 1), new Keyframe(0.75f, 1 + bounce), new Keyframe(1, 1));
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("Body", typeof(Transform), "m_LocalPosition.y"), bounceCurve);
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("Arm", typeof(Transform), "localEulerAnglesRaw.z"), AnimationCurve.Constant(0, 1, armAngle));
            AnimationUtility.SetAnimationClipSettings(clip, new AnimationClipSettings { startTime = 0f, stopTime = 1f, loopTime = loop });
            var state = controller.layers[0].stateMachine.AddState(name);
            state.motion = clip;
            return state;
        }
    }
}
