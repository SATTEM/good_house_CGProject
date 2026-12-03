using UnityEngine;

public class VFXTestManager : MonoBehaviour 
{
    private void Update() 
    {
        // 1键：生成火焰
        if (Input.GetKeyDown(KeyCode.Alpha1)) 
        {
            VFXDescription desc = ScriptableObject.CreateInstance<VFXDescription>();
            desc.vfxID = VFXID.Fire;
            desc.position = new Vector3(-2f, 0f, 0f); // 放在左边
            desc.mainColor = Color.white; 
            desc.playbackSpeed = 1f;
            desc.playOnCreate = true;
            VFXSystem.Instance.CreateVFX(desc);
            Destroy(desc);
            Debug.Log("生成火焰");
        }

        // 2键：生成烟雾
        if (Input.GetKeyDown(KeyCode.Alpha2)) 
        {
            VFXDescription desc = ScriptableObject.CreateInstance<VFXDescription>();
            desc.vfxID = VFXID.Smoke;
            desc.position = new Vector3(2f, 0f, 0f); // 放在右边
            desc.mainColor = Color.white;
            desc.playbackSpeed = 1f;
            desc.playOnCreate = true;
            VFXSystem.Instance.CreateVFX(desc);
            Destroy(desc);
            Debug.Log("生成烟雾");
        }
                // 3键：生成发光线（需要传入 point 数组）
        if (Input.GetKeyDown(KeyCode.Alpha3)) 
        {
            VFXDescription desc = ScriptableObject.CreateInstance<VFXDescription>();
            desc.vfxID = VFXID.GlowLine;
            desc.position = Vector3.zero; // 因为我们传了绝对点位，所以根节点位置无所谓
            desc.mainColor = Color.white; // 传白色，保留材质原本的青色
            
            // 核心：给线段设置几个折点坐标，形成折线路径
            desc.points = new System.Collections.Generic.List<Vector3>() {
                new Vector3(-3f, 1f, 2f), // 起点
                new Vector3(-1f, 3f, 2f), // 拐点1
                new Vector3(1f, 1f, 2f),  // 拐点2
                new Vector3(3f, 4f, 2f)   // 终点
            };
            
            desc.playOnCreate = true;
            VFXSystem.Instance.CreateVFX(desc);
            Destroy(desc);
            Debug.Log("生成发光线");
        }
                // 4键：生成风（气流）
        if (Input.GetKeyDown(KeyCode.Alpha4)) 
        {
            VFXDescription desc = ScriptableObject.CreateInstance<VFXDescription>();
            desc.vfxID = VFXID.Wind; // 换成 Wind
            desc.position = new Vector3(-3f, 1.5f, 2f); 
            desc.playOnCreate = true;
            VFXSystem.Instance.CreateVFX(desc);
            Destroy(desc);
            Debug.Log("生成风特效");
        }

        // 5键：生成水（水流）
        if (Input.GetKeyDown(KeyCode.Alpha5)) 
        {
            VFXDescription desc = ScriptableObject.CreateInstance<VFXDescription>();
            desc.vfxID = VFXID.Water; // 换成 Water
            desc.position = new Vector3(3f, 1.5f, 2f); 
            desc.playOnCreate = true;
            VFXSystem.Instance.CreateVFX(desc);
            Destroy(desc);
            Debug.Log("生成水特效");
        }

        // S键：保存
        if (Input.GetKeyDown(KeyCode.S)) VFXSystem.Instance.SaveToFile();
        
        // C键：清空
        if (Input.GetKeyDown(KeyCode.C)) VFXSystem.Instance.ClearAllActiveVFX();
        
        // L键：读取
        if (Input.GetKeyDown(KeyCode.L)) VFXSystem.Instance.LoadFromFile();
        
        // D键：删档
        if (Input.GetKeyDown(KeyCode.D)) VFXSystem.Instance.DeleteSaveFile();
    }
}