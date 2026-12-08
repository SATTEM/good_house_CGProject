using UnityEngine;

namespace GoodHouse.Characters
{
    // Add this beside CharacterSystem in a scene to exercise the public API.
    public sealed class CharacterDemo : MonoBehaviour
    {
        [SerializeField] private CharacterSystem system;
        [SerializeField] private string modelId = "Demo";
        [SerializeField] private Vector3 firstPoint = new Vector3(0, 0, 0);
        [SerializeField] private Vector3 secondPoint = new Vector3(3, 0, 3);
        private string message = "Ready";

        private void Awake()
        {
            if (system == null) system = GetComponent<CharacterSystem>();
            if (system != null) system.StepFinished += OnStepFinished;
        }

        private void OnDestroy()
        {
            if (system != null) system.StepFinished -= OnStepFinished;
        }

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(12, 12, 315, 250), GUI.skin.box);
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
            demo.initialCharacters.Add(new CharacterSpawn { modelId = modelId, objectId = "Steve", position = firstPoint, visible = true });
            var step1 = new CharacterStep { index = 1 };
            step1.commands.Add(new CharacterCommand { objectId = "Steve", operation = CharacterOperation.Move, vector = secondPoint });
            var step2 = new CharacterStep { index = 2 };
            step2.commands.Add(new CharacterCommand { objectId = "Steve", operation = CharacterOperation.Face, vector = new Vector3(0, 90, 0) });
            demo.steps.Add(step1);
            demo.steps.Add(step2);
            message = system.LoadScript(demo, out var error) ? "Example loaded" : error;
        }

        private void OnStepFinished(int index, bool success)
        {
            message = "Step " + index + (success ? " completed" : " failed (check NavMesh / Animator)");
        }
    }
}
