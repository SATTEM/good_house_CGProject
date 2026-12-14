using UnityEngine;

public class DemoSystemTester : MonoBehaviour
{
    private bool _isLoaded = false;

    void Start()
    {
        // 第一步：先切入演示模式
        MainSystem.Instance.SwitchTo(SystemState.Demostrate);
    }

    void Update()
    {
        // 第二步：等 DemostrationSystem 扫描完（字典里有东西了），再加载 Demo01
        if (!_isLoaded && DemostrationSystem.Instance != null)
        {
            if (DemostrationSystem.Instance.GetScriptInfos().Count > 0)
            {
                DemostrationSystem.Instance.LoadScript("Demo01");
                _isLoaded = true;
            }
        }

        // 按空格推进
        if (Input.GetKeyDown(KeyCode.Space))
        {
            DemostrationSystem.Instance.Next();
        }
        
        // 按 Esc 退出
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            MainSystem.Instance.SwitchTo(SystemState.Overview);
        }
    }
}