#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using InGame.Context;
using InGame.Object;
using static Common.GameDefine;

namespace Kit.Overlay
{
    /// <summary>
    /// 오버레이가 실제 전투에 나와 있는 오브젝트를 찾는 곳. 전투 등록부(BattleContext.Fighters)를 읽기만 한다.
    /// 등록부는 씬의 오브젝트(ObjectBase.Context.Battle)를 거쳐서만 닿으므로 하나를 붙잡아 두고, 사라지면 다시 찾는다
    /// </summary>
    internal static class OverlayFighters
    {
        #region Fields
        //전투 등록부에 닿으려고 붙잡아 둔 오브젝트. 씬이 바뀌거나 쓰러져 사라지면 다시 찾는다
        private static ObjectBase _anchor;

        /// <summary>지금 전투에 나와 있는 오브젝트들. 전투가 없으면 빈 목록</summary>
        public static IReadOnlyList<BattleFighter> All
        {
            get
            {
                if (_anchor == null) _anchor = UnityEngine.Object.FindAnyObjectByType<ObjectBase>();
                var battle = _anchor != null && _anchor.Context != null ? _anchor.Context.Battle : null;
                //아직 준비 전인 오브젝트를 잡았으면 다음에 다시 찾는다
                if (battle == null) _anchor = null;
                return battle != null ? battle.Fighters : Array.Empty<BattleFighter>();
            }
        }
        #endregion

        #region Public
        /// <summary>플레이어와 보스를 찾는다. 없으면 Context가 null인 빈 값</summary>
        public static void FindPair(out BattleFighter player, out BattleFighter boss)
        {
            player = default;
            boss = default;
            var fighters = All;
            for (int i = 0; i < fighters.Count; i++)
            {
                var fighter = fighters[i];
                if (fighter.Transform == null || fighter.Context == null) continue;
                if (fighter.Context.Team == Team.Player) player = fighter;
                else if (fighter.Context.IsBoss) boss = fighter;
            }
        }

        /// <summary>플레이어와 보스의 ObjectBase를 찾는다. 없으면 null</summary>
        public static void FindPairObjects(out ObjectBase player, out ObjectBase boss)
        {
            FindPair(out var playerFighter, out var bossFighter);
            player = ObjectOf(playerFighter);
            boss = ObjectOf(bossFighter);
        }

        /// <summary>등록부의 한 줄에서 오브젝트를 꺼낸다. 없으면 null</summary>
        public static ObjectBase ObjectOf(BattleFighter fighter) =>
            fighter.Transform != null ? fighter.Transform.GetComponent<ObjectBase>() : null;
        #endregion
    }
}
#endif
