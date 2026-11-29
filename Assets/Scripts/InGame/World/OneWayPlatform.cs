using System.Collections.Generic;
using UnityEngine;

namespace InGame.World
{
    /// <summary>
    /// 한쪽 발판 (mori-kit 결투장 발판). 아래에서 뛰어오르거나 옆으로 지나가면 통과하고, 위에서 내려오면 올라선다.
    /// 위에서 아래 + 점프를 누르면 내려간다. 통과는 몸마다 PhysicsController가 정한다 (발이 윗면보다 아래면 통과).
    /// 같은 오브젝트에 콜라이더(BoxCollider2D 등)를 두고 Map 태그를 단다
    /// </summary>
    public class OneWayPlatform : MonoBehaviour
    {
        #region Fields
        private static readonly List<OneWayPlatform> Active = new();
        public static IReadOnlyList<OneWayPlatform> All => Active;
        public Collider2D Collider { get; private set; }
        #endregion

        #region LifeCycle
        private void Awake() => Collider = GetComponent<Collider2D>();

        private void OnEnable() => Active.Add(this);

        private void OnDisable() => Active.Remove(this);
        #endregion
    }
}
