using System;
using Platformer;
using UnityEngine;

namespace GameCore
{
    /// <summary>玩家进入静态出口时只报告事件；下一关与卸载由 CoreSceneController 决定。</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider2D))]
    public sealed class CoreLevelExit : MonoBehaviour
    {
        bool _consumed;

        public event Action<CoreLevelExit> Reached;

        void OnEnable()
        {
            _consumed = false;
        }

        void Reset()
        {
            GetComponent<BoxCollider2D>().isTrigger = true;
        }

        void OnTriggerEnter2D(Collider2D other)
        {
            if (_consumed || other.attachedRigidbody == null) return;
            if (other.attachedRigidbody.GetComponent<PlayerController2D>() == null) return;

            _consumed = true;
            Reached?.Invoke(this);
        }

        void OnDrawGizmos()
        {
            var box = GetComponent<BoxCollider2D>();
            if (box == null) return;

            Matrix4x4 previousMatrix = Gizmos.matrix;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.2f, 0.95f, 0.55f, 0.14f);
            Gizmos.DrawCube(box.offset, box.size);
            Gizmos.color = new Color(0.2f, 0.95f, 0.55f, 0.95f);
            Gizmos.DrawWireCube(box.offset, box.size);
            Gizmos.matrix = previousMatrix;
        }
    }
}
