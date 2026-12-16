using System.Text;
using UnityEngine;

public class SolarAnchorDebug : MonoBehaviour
{
    private void Start()
    {
        var sb = new StringBuilder();
        sb.AppendLine("AC_ANCHORS_START");

        foreach (var ac in FindObjectsOfType<AirConditioner>())
        {
            string path = ac.transform.name;
            Transform t = ac.transform.parent;
            while (t != null)
            {
                path = t.name + "/" + path;
                t = t.parent;
            }

            sb.AppendLine($"AC | path={path} | pos={ac.transform.position.x:F2},{ac.transform.position.y:F2},{ac.transform.position.z:F2} | rot={ac.transform.eulerAngles.x:F0},{ac.transform.eulerAngles.y:F0},{ac.transform.eulerAngles.z:F0}");

            foreach (var r in ac.GetComponentsInChildren<Renderer>())
            {
                var b = r.bounds;
                sb.AppendLine($"  Renderer | {r.name} | center={b.center.x:F2},{b.center.y:F2},{b.center.z:F2} | min={b.min.x:F2},{b.min.y:F2},{b.min.z:F2} | max={b.max.x:F2},{b.max.y:F2},{b.max.z:F2} | size={b.size.x:F2},{b.size.y:F2},{b.size.z:F2}");
            }
        }

        sb.AppendLine("AC_ANCHORS_END");
        Debug.Log(sb.ToString());
    }
}