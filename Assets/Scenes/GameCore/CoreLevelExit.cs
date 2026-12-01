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
    }
}
