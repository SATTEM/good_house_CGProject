using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace GoodHouse.Characters.Editor
{
    public static class RocketboxCharacterBuilder
    {
        private const string Root = "Assets/Scripts/CharacterSystem";
        private const string Source = "Assets/Arts/Characters";
        private const string Generated = Root + "/RocketboxGenerated";
        private const string Scenes = Root + "/Scenes";

        [MenuItem("Good House/Characters/Build Rocketbox Demo")]
        public static void Build()
        {
            EnsureFolder(Generated, "RocketboxGenerated");
            EnsureFolder(Scenes, "Scenes");
            // Reimport models after textures so the scoped Rocketbox importer can bind materials.
            foreach (var texture in AssetDatabase.FindAssets("t:Texture2D", new[] { Source }))
                AssetDatabase.ImportAsset(AssetDatabase.GUIDToAssetPath(texture), ImportAssetOptions.ForceSynchronousImport);

            var male = BuildModel("Male", "Character_CasualMale_Rocketbox", "Male");
            var female = BuildModel("Female", "Character_CasualFemale_Rocketbox", "Female");
            var catalog = AssetDatabase.LoadAssetAtPath<CharacterCatalog>(Generated + "/RocketboxCatalog.asset");
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<CharacterCatalog>();
                AssetDatabase.CreateAsset(catalog, Generated + "/RocketboxCatalog.asset");
            }
            catalog.models = new List<CharacterCatalog.Model> { male, female };
            EditorUtility.SetDirty(catalog);
            BuildScene(catalog);
            AssetDatabase.SaveAssets();
            if (!catalog.Validate(out var error) ||
                AssetDatabase.LoadAssetAtPath<SceneAsset>(Scenes + "/RocketboxDemo.unity") == null)
                throw new InvalidOperationException("Rocketbox demo validation failed: " + error);
            Debug.Log("Rocketbox character demo ready: " + Scenes + "/RocketboxDemo.unity");
        }

        private static CharacterCatalog.Model BuildModel(string id, string fileStem, string animationFolder)
        {
            string modelPath = Source + "/Models/" + fileStem + "/" + fileStem + ".fbx";
            AssetDatabase.ImportAsset(modelPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (modelAsset == null) throw new InvalidOperationException("Missing Rocketbox model: " + modelPath);

            string controllerPath = Generated + "/" + id + ".controller";
            var old = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (old != null) AssetDatabase.DeleteAsset(controllerPath);
            var controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            var actions = new List<CharacterCatalog.AnimationAction>();
            string[] names = { "Idle", "Walk", "SitIdle", "SitDown", "StandUp", "PresentationLeft_PointCandidate", "PresentationRight_PointCandidate" };
            foreach (var name in names)
            {
                string animationPath = Source + "/Animations/" + animationFolder + "/Animation_" + animationFolder + "_" + name + "_Rocketbox.fbx";
                AssetDatabase.ImportAsset(animationPath, ImportAssetOptions.ForceSynchronousImport);
                var clip = AssetDatabase.LoadAllAssetsAtPath(animationPath).OfType<AnimationClip>()
                    .FirstOrDefault(x => !x.name.StartsWith("__preview__", StringComparison.OrdinalIgnoreCase));
                if (clip == null) throw new InvalidOperationException("Missing animation clip: " + animationPath);
                var state = controller.layers[0].stateMachine.AddState(name);
                state.motion = clip;
                if (name == "Idle")
                {
                    controller.layers[0].stateMachine.defaultState = state;
                    controller.layers[0].stateMachine.AddState("Run").motion = clip;
                }
                if (name != "Idle" && name != "Walk")
                    actions.Add(new CharacterCatalog.AnimationAction { id = name, stateName = name, clip = clip, duration = clip.length });
            }

            var root = new GameObject(id + " Character");
            root.SetActive(false);
            var child = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
            child.transform.SetParent(root.transform, false);
            child.transform.localPosition = Vector3.zero;
            BindMaterials(child, id == "Male" ? "m002" : "f001");
            var agent = root.AddComponent<UnityEngine.AI.NavMeshAgent>();
            agent.radius = 0.3f;
            agent.height = 1.8f;
            agent.enabled = false;
            root.AddComponent<CharacterActor>();
            root.SetActive(true);
            string prefabPath = Generated + "/" + id + ".prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
           
            Object.DestroyImmediate(root);
            return new CharacterCatalog.Model
            {
                modelId = id, prefab = prefab, animatorController = controller,
                idleState = "Idle", walkState = "Walk", runState = "Run",
                walkSpeed = 1.5f, runSpeed = 3f, animations = actions
            };
        }

        private static void BindMaterials(GameObject model, string prefix)
        {
            var bound = new HashSet<string>();
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] == null) continue;
                    foreach (var part in new[] { "body", "head", "opacity" })
                    {
                        if (slots[i].name.IndexOf(prefix + "_" + part, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        var path = Source + "/Materials/" + prefix + "_" + part + ".mat";
                        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                        if (material == null) throw new InvalidOperationException("Missing material: " + path);
                        slots[i] = material;
                        bound.Add(part);
                        break;
                    }
                }
                renderer.sharedMaterials = slots;
            }
            if (!bound.SetEquals(new[] { "body", "head", "opacity" }))
                throw new InvalidOperationException("Missing body/head/opacity material slots for " + prefix);
        }

        private static void BuildScene(CharacterCatalog catalog)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Navigation Floor";
            floor.transform.position = new Vector3(0, -0.1f, 0);
            floor.transform.localScale = new Vector3(12, 0.2f, 12);
            floor.AddComponent<RuntimeDemoNavMesh>();

            var door = GameObject.CreatePrimitive(PrimitiveType.Cube);
            door.name = "Auto Opening Door";
            door.transform.position = new Vector3(0, 1, 0);
            door.transform.localScale = new Vector3(1.2f, 2f, 0.08f);
            door.GetComponent<Collider>().isTrigger = true;
            var doorObstacle = door.AddComponent<UnityEngine.AI.NavMeshObstacle>();
            doorObstacle.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
            doorObstacle.size = Vector3.one;
            doorObstacle.carving = true;
            door.AddComponent<CharacterSwingDoor>();

            var camera = new GameObject("Main Camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.transform.position = new Vector3(0, 10, -12);
            camera.transform.LookAt(Vector3.zero);
            new GameObject("Sun").AddComponent<UnityEngine.Light>().type = UnityEngine.LightType.Directional;

            new GameObject("Main System").AddComponent<MainSystem>();

            var manager = new GameObject("Character System");
            var system = manager.AddComponent<CharacterSystem>();
            var serialized = new SerializedObject(system);
            serialized.FindProperty("catalog").objectReferenceValue = catalog;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            manager.AddComponent<CharacterDemo>();
            EditorSceneManager.SaveScene(scene, Scenes + "/RocketboxDemo.unity");
        }

        private static void EnsureFolder(string path, string folder)
        {
            if (!AssetDatabase.IsValidFolder(path)) AssetDatabase.CreateFolder(Root, folder);
        }
    }
}
