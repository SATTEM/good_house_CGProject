using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace GoodHouse.Characters
{
    // Isolated demonstration floor; production scenes should use their baked NavMesh.
    [DefaultExecutionOrder(-50)]
    public sealed class RuntimeDemoNavMesh : MonoBehaviour
    {
        private NavMeshDataInstance instance;

        private void Awake()
        {
            var filter = GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null || NavMesh.GetSettingsCount() == 0) return;
            var source = new NavMeshBuildSource
            {
                shape = NavMeshBuildSourceShape.Mesh,
                sourceObject = filter.sharedMesh,
                transform = transform.localToWorldMatrix,
                area = 0
            };
            var bounds = new Bounds(transform.position, Vector3.Scale(filter.sharedMesh.bounds.size, transform.lossyScale) + Vector3.one * 4f);
            var data = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByIndex(0),
                new List<NavMeshBuildSource> { source }, bounds, Vector3.zero, Quaternion.identity);
            if (data != null) instance = NavMesh.AddNavMeshData(data);
        }

        private void OnDestroy()
        {
            if (instance.valid) instance.Remove();
        }
    }
}
