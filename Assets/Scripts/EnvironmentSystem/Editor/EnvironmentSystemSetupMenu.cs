#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;


/// <summary>
/// 环境系统编辑器工具菜单：一键生成配置文件、示例演示脚本资产并装配当前场景。
/// </summary>
public static class EnvironmentSystemSetupMenu
{
    public const string CONFIG_DIRECTORY = "Assets/Configs/Environment";
    public const string MAIN_CONFIG_PATH = "Assets/Configs/Environment/MainEnvironmentConfig.asset";
    public const string SOLAR_SCRIPT_PATH = "Assets/Configs/Environment/SolarCycleDemoScript.asset";
    public const string RAIN_SCRIPT_PATH = "Assets/Configs/Environment/RainDemoScript.asset";


    [MenuItem("Good House/Environment/1. Create Default Config Asset")]
    public static EnvironmentConfig CreateDefaultConfigAsset()
    {
        EnsureConfigDirectory();

        EnvironmentConfig existing = AssetDatabase.LoadAssetAtPath<EnvironmentConfig>(MAIN_CONFIG_PATH);
        if (existing != null)
        {
            Selection.activeObject = existing;
            Debug.Log($"[EnvironmentSystem] 配置文件已存在：{MAIN_CONFIG_PATH}");
            return existing;
        }

        EnvironmentConfig asset = EnvironmentConfig.CreateRuntimeDefault();
        AssetDatabase.CreateAsset(asset, MAIN_CONFIG_PATH);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Selection.activeObject = asset;
        Debug.Log($"[EnvironmentSystem] 已生成默认配置文件：{MAIN_CONFIG_PATH}");
        return asset;
    }


    [MenuItem("Good House/Environment/2. Create Demo Script Assets")]
    public static void CreateDemoScriptAssets()
    {
        EnsureConfigDirectory();

        if (AssetDatabase.LoadAssetAtPath<EnvironmentScriptAsset>(SOLAR_SCRIPT_PATH) == null)
        {
            EnvironmentScriptAsset solar = ScriptableObject.CreateInstance<EnvironmentScriptAsset>();
            solar.script = EnvironmentScript.CreateSolarCycleDemoScript();
            AssetDatabase.CreateAsset(solar, SOLAR_SCRIPT_PATH);
        }

        if (AssetDatabase.LoadAssetAtPath<EnvironmentScriptAsset>(RAIN_SCRIPT_PATH) == null)
        {
            EnvironmentScriptAsset rain = ScriptableObject.CreateInstance<EnvironmentScriptAsset>();
            rain.script = EnvironmentScript.CreateRainDemoScript();
            AssetDatabase.CreateAsset(rain, RAIN_SCRIPT_PATH);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[EnvironmentSystem] 已在 Assets/Configs/Environment 下生成日照与降雨演示脚本资产。");
    }


    [MenuItem("Good House/Environment/3. Setup Current Scene")]
    public static void SetupCurrentScene()
    {
        EnvironmentConfig config = CreateDefaultConfigAsset();

        // 1. 确保 ScriptInstances/EnvironmentSystem 存在
        GameObject scriptInstances = GameObject.Find("ScriptInstances");
        if (scriptInstances == null)
        {
            scriptInstances = new GameObject("ScriptInstances");
        }

        Transform envSysTransform = scriptInstances.transform.Find("EnvironmentSystem");
        GameObject envSysObj = envSysTransform != null ? envSysTransform.gameObject : new GameObject("EnvironmentSystem");
        envSysObj.transform.SetParent(scriptInstances.transform, false);

        EnvironmentSystem envSystem = envSysObj.GetComponent<EnvironmentSystem>();
        if (envSystem == null)
        {
            envSystem = envSysObj.AddComponent<EnvironmentSystem>();
        }

        envSystem.environmentConfig = config;

        if (envSysObj.GetComponent<EnvironmentSystemTester>() == null)
        {
            envSysObj.AddComponent<EnvironmentSystemTester>();
        }

        // 2. 确保 Environment/DirectionalLight 与 Environment/Weather 存在并挂载对应脚本
        GameObject envRoot = GameObject.Find(EnvironmentObjectIDUtility.ENVIRONMENT_ROOT_NAME);
        if (envRoot == null)
        {
            envRoot = new GameObject(EnvironmentObjectIDUtility.ENVIRONMENT_ROOT_NAME);
        }

        Transform lightChild = envRoot.transform.Find(EnvironmentObjectIDUtility.DIRECTIONAL_LIGHT_ID_NAME);
        if (lightChild != null)
        {
            DirectionalLightObject lightObj = lightChild.GetComponent<DirectionalLightObject>();
            if (lightObj == null)
            {
                lightObj = lightChild.gameObject.AddComponent<DirectionalLightObject>();
            }

            lightObj.targetLight = lightChild.GetComponent<UnityEngine.Light>();
        }

        Transform weatherChild = envRoot.transform.Find(EnvironmentObjectIDUtility.WEATHER_ID_NAME);
        GameObject weatherGo = weatherChild != null ? weatherChild.gameObject : new GameObject(EnvironmentObjectIDUtility.WEATHER_ID_NAME);
        weatherGo.transform.SetParent(envRoot.transform, false);
        if (weatherGo.GetComponent<WeatherObject>() == null)
        {
            weatherGo.AddComponent<WeatherObject>();
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Selection.activeObject = envSysObj;
        Debug.Log("[EnvironmentSystem] 当前场景环境系统节点与配置绑定完成，请按 Ctrl+S 保存场景。");
    }


    private static void EnsureConfigDirectory()
    {
        if (!Directory.Exists(CONFIG_DIRECTORY))
        {
            Directory.CreateDirectory(CONFIG_DIRECTORY);
        }
    }
}
#endif
