using System.Collections.Generic;
using UnityEngine;

namespace InGame.Battle
{
    /// <summary>
    /// 보스전 결투장의 범위 (Zone 프리팹 안에 둔다). Zone 전체가 아니라 이 범위를 결투장으로 쓴다 (mori-kit 결투장처럼 좁게).
    ///  · 범위는 이 오브젝트의 위치(가운데)와 크기(Scale x · y)다. 아래 변이 바닥 윗면, 위 변이 천장 아랫면이다
    ///  · 보스가 이 범위 안에 서 있으면, 플레이어가 범위 안으로 들어왔을 때 보스전이 시작되고 보스 AI는 이 범위를 결투장으로 쓴다
    ///  · battleOnly에 넣은 오브젝트(끝 벽 등)는 싸우는 동안만 켠다. 들어올 때는 열려 있다가 시작하면 닫힌다
    /// 씬 뷰에서 노란 테두리로 보인다
    /// </summary>
    public class BattleArenaBounds : MonoBehaviour
    {
        #region Fields
        //지금 켜져 있는 결투장 범위들. 보스전이 시작될 때 보스가 선 자리로 찾는다 (TryFind).
        //Zone 프리팹에 붙어 있다가 Zone과 같이 올라오고 내려가서 Init을 불러 줄 곳이 없다. 그래서 Context에 등록하지 못하고
        //켜지고 꺼질 때 스스로 여기에 넣고 뺀다. 씬이 내려가면 범위가 꺼지면서 모두 빠진다
        private static readonly List<BattleArenaBounds> Active = new();
        //싸우는 동안만 켤 오브젝트 (끝 벽)
        [SerializeField] private GameObject[] _battleOnly;
        #endregion

        #region Public
        /// <summary>결투장 범위 (월드)</summary>
        public Rect Rect
        {
            get
            {
                Vector2 center = transform.position;
                Vector2 size = new(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.y));
                return new Rect(center - size * 0.5f, size);
            }
        }

        /// <summary>그 자리를 품은 결투장 범위를 찾는다</summary>
        public static bool TryFind(Vector2 point, out BattleArenaBounds bounds)
        {
            foreach (var candidate in Active)
            {
                if (candidate == null || !candidate.Rect.Contains(point)) continue;
                bounds = candidate;
                return true;
            }
            bounds = null;
            return false;
        }

        /// <summary>그 자리가 범위 안쪽(가장자리에서 margin만큼 안)인지</summary>
        public bool ContainsInside(Vector2 point, float margin)
        {
            var rect = Rect;
            return point.x >= rect.xMin + margin && point.x <= rect.xMax - margin && point.y >= rect.yMin - 0.5f && point.y <= rect.yMax;
        }

        /// <summary>싸우는 동안만 켤 오브젝트(끝 벽)를 켜고 끈다</summary>
        public void SetBattle(bool battle)
        {
            if (_battleOnly == null) return;
            foreach (var target in _battleOnly)
                if (target != null) target.SetActive(battle);
        }
        #endregion

        #region LifeCycle
        private void OnEnable() => Active.Add(this);

        private void OnDisable()
        {
            Active.Remove(this);
            SetBattle(false);
        }

        private void OnDrawGizmos()
        {
            var rect = Rect;
            Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.9f);
            Gizmos.DrawWireCube(rect.center, rect.size);
        }
        #endregion
    }
}
