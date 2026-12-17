using UnityEngine;

public class DemoSystemTester : MonoBehaviour
{
    private void Start()
    {
        var demo = DemostrateSystem.Instance;
        if (demo == null) return;
        demo.FetchScriptInfos();
        MainSystem.Instance?.SwitchTo(SystemState.Demostrate);
        if (!demo.LoadScript("Demo01", out string error) || !demo.InitScript(out error))
            Debug.LogWarning(error);
    }

    private void Update()
    {
        var demo = DemostrateSystem.Instance;
        if (demo == null) return;

        if (Input.GetKeyDown(KeyCode.Space)) demo.Next();
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            demo.Terminate();
            MainSystem.Instance?.SwitchTo(SystemState.Overview);
        }
    }
}
