using UnityEngine;

namespace GoodHouse.Characters
{
    // Add this beside CharacterSystem in a scene to exercise the public API.
    public sealed class CharacterDemo : MonoBehaviour
    {
        [SerializeField] private CharacterSystem system;
        [SerializeField] private Vector3 firstPoint = new Vector3(-3, 0, -2);
        [SerializeField] private Vector3 secondPoint = new Vector3(3, 0, 2);
        private string message = "Ready";

        private void Awake()
        {
            if (system == null) system = GetComponent<CharacterSystem>();
            if (system != null) system.StepFinished += OnStepFinished;
        }

        private void Start()
        {
            if (system == null) return;
            system.TryCreate(new CharacterSpawn
            {
                modelId = "Female", objectId = "Original",
                position = new Vector3(-4, 0, 2), visible = true
            }, out _, out _);
        }

        private void OnDestroy()
        {
            if (system != null) system.StepFinished -= OnStepFinished;
        }

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(12, 12, 340, 250), GUI.skin.box);
            GUILayout.Label("Good House - Character System");
            GUILayout.Label(message);
            if (GUILayout.Button("Load example script")) LoadExample();
            if (GUILayout.Button("Enter script mode"))
                message = system.InitAsScript(out var error) ? "Script mode ready" : error;
            if (GUILayout.Button("Next time step"))
                message = system.PerformScript() ? "Step queued" : "No remaining step / not in script mode";
            if (GUILayout.Button("Exit and restore")) { system.ExitScript(); message = "Original objects restored"; }
            GUILayout.EndArea();
        }

        private void LoadExample()
        {
            var demo = new CharacterScript();
            demo.initialCharacters.Add(new CharacterSpawn { modelId = "Male", objectId = "Steve", position = firstPoint, visible = true });
            demo.initialCharacters.Add(new CharacterSpawn { modelId = "Female", objectId = "Alice", position = secondPoint, visible = true });
            var step1 = new CharacterStep { index = 1 };
            step1.commands.Add(new CharacterCommand { objectId = "Steve", operation = CharacterOperation.Move, vector = secondPoint });
            step1.commands.Add(new CharacterCommand { objectId = "Alice", operation = CharacterOperation.Move, vector = firstPoint, run = true });
            var step2 = new CharacterStep { index = 2 };
            step2.commands.Add(new CharacterCommand { objectId = "Steve", operation = CharacterOperation.PlayAnimation, animationId = "PresentationRight_PointCandidate" });
            step2.commands.Add(new CharacterCommand { objectId = "Alice", operation = CharacterOperation.PlayAnimation, animationId = "PresentationLeft_PointCandidate" });
            var step3 = new CharacterStep { index = 3 };
            step3.commands.Add(new CharacterCommand { objectId = "Steve", operation = CharacterOperation.Face, vector = new Vector3(0, 90, 0) });
            step3.commands.Add(new CharacterCommand { objectId = "Alice", operation = CharacterOperation.SetVisible, visible = false });
            demo.steps.Add(step1);
            demo.steps.Add(step2);
            demo.steps.Add(step3);
            message = system.LoadScript(demo, out var error) ? "Example loaded" : error;
        }

        private void OnStepFinished(int index, bool success)
        {
            message = "Step " + index + (success ? " completed" : " failed (check NavMesh / Animator)");
        }
    }
}
