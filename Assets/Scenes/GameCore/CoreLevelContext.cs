using UnityEngine;
using UnityEngine.Tilemaps;

namespace GameCore
{
    /// <summary>纯关卡场景的静态配置，不包含关卡加载逻辑。</summary>
    [DisallowMultipleComponent]
    public sealed class CoreLevelContext : MonoBehaviour
    {
        [Header("出生点")]
        [InspectorName("玩家出生点")]
        [Tooltip("进入本关时玩家全量重置的位置，相机按转场前的相对偏移一并移动")]
        [SerializeField] Transform spawnPoint;
        [InspectorName("玩家坠落下限 Y")]
        [Tooltip("玩家低于此世界高度时触发重生，按本关地形设置")]
        [SerializeField] float fallLimitY = -12f;

        [Header("地形")]
        [InspectorName("传送门地形")]
        [Tooltip("供传送门开洞使用的关卡地形；留空时由总控在本关卡场景内查找")]
        [SerializeField] Tilemap terrain;

        public Transform SpawnPoint => spawnPoint;
        public Tilemap Terrain => terrain;
        public float FallLimitY => fallLimitY;

        void OnDrawGizmos()
        {
            if (spawnPoint == null) return;

            Vector3 position = spawnPoint.position;
            Gizmos.color = new Color(0.15f, 0.85f, 1f, 0.95f);
            Gizmos.DrawWireSphere(position, 0.32f);
            Gizmos.DrawSphere(position, 0.07f);
            Gizmos.DrawLine(position + Vector3.down * 0.45f, position + Vector3.up * 0.65f);
        }
    }
}
