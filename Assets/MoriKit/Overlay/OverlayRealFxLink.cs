#if UNITY_EDITOR
using InGame.Component;
using InGame.Object;
using MoriFx;
using UnityEngine;
using static Common.GameDefine;

namespace Mori.Overlay
{
    /// <summary>
    /// 킷 작업실(MoriKit.Tool) ↔ 실제 전투 연결 (2026/11/30). 킷 어셈블리는 메인을 볼 수 없어서 오버레이가 대신 이어 준다.
    ///  · 연출 카드 미리보기가 쓸 상황(FxCtx)을 실제 플레이어 · 결투자 자리로 만든다 (메인 KitFxBridge.Play 와 같은 단위 · 기준)
    ///  · 카드 미리보기 동안 킷 그림 띠(RealFx.HeroArt)를 실제 플레이어 스프라이트에 입히고, 끝나면 원래 그림으로 돌린다
    /// 메인은 이 파일을 모른다(킷 → 메인만)
    /// </summary>
    public static class OverlayRealFxLink
    {
        private static SpriteRenderer _renderer;
        private static Sprite _savedSprite;
        private static bool _applied;

        public static void Install() => Mori.Client.RealFx.Provider = Ctx;

        public static void Uninstall()
        {
            if (Mori.Client.RealFx.Provider == (Mori.Client.RealFx.CtxProvider)Ctx) Mori.Client.RealFx.Provider = null;
            Restore();
        }

        /// <summary>LateUpdate 에서: 작업실이 덮고 있고 카드 미리보기가 그림 띠를 원하면 실제 플레이어 스프라이트를 바꿔 둔다 (애니메이션이 쓴 뒤라 이긴다)</summary>
        public static void LateTick(bool covering)
        {
            var sprite = covering ? Mori.Client.RealFx.HeroSprite() : null;
            var renderer = sprite != null ? PlayerRenderer() : null;
            if (sprite == null || renderer == null)
            {
                Restore();
                return;
            }
            if (!_applied || _renderer != renderer)
            {
                Restore();
                _renderer = renderer;
                _savedSprite = renderer.sprite;
                _applied = true;
            }
            renderer.sprite = sprite;
        }

        private static void Restore()
        {
            if (_applied && _renderer != null) _renderer.sprite = _savedSprite;
            _applied = false;
            _renderer = null;
            _savedSprite = null;
        }

        private static void FindPair(out KitFxBridge player, out KitFxBridge boss)
        {
            player = null;
            boss = null;
            foreach (var bridge in KitFxBridge.All)
            {
                if (bridge == null || bridge.Context == null) continue;
                if (bridge.Context.Team == Team.Player) player = bridge;
                else if (bridge.Context.IsBoss) boss = bridge;
            }
        }

        private static SpriteRenderer PlayerRenderer()
        {
            FindPair(out var player, out _);
            return player != null ? player.GetComponentInChildren<SpriteRenderer>() : null;
        }

        //킷 FxTest.Ctx 와 같은 규칙으로 쓰는 쪽 · 맞는 쪽 · 타격 지점을 고른다. 위치는 카드 단위(메인 위치 ÷ KitFxUnitScale)
        private static bool Ctx(string key, out FxCtx ctx)
        {
            ctx = default;
            FindPair(out var player, out var boss);
            bool heroSide = Mori.Client.PrefabFx.HeroSide(key);
            var self = heroSide ? player : boss;
            var other = heroSide ? boss : player;
            if (self == null) return false;

            float toCard = 1f / KitFxUnitScale;
            int facing = self.Context.Direction == Direction.Left ? -1 : 1;
            Vector2 selfFeet = self.transform.position;
            //순간 전체 미리보기가 캐릭터를 밀어 보여 주는 중이면, 게임이 카드를 틀 때처럼 움직이기 전 자리를 쓴다
            if (OverlayMoment.TryStartPosition(self.GetComponent<ObjectBase>(), out var startFeet)) selfFeet = startFeet;
            Vector2 selfBody = selfFeet + self.Context.ColliderOffset;
            //맞는 쪽이 없으면 바라보는 쪽 앞에 둔다
            Vector2 otherFeet = other != null ? (Vector2)other.transform.position : selfFeet + new Vector2(facing * 2f, 0f);
            Vector2 otherBody = other != null ? otherFeet + other.Context.ColliderOffset : selfBody + new Vector2(facing * 2f, 0f);

            Vector2 hit;
            if (key.StartsWith("hero.hit.")) hit = otherBody;                                                    //적중: 맞는 쪽 몸 가운데
            else if (key.StartsWith("hero.slash") || key.StartsWith("hero.mech")) hit = selfBody;                //휘두름: 메인과 같은 몸 가운데
            else if (key.StartsWith("counter.") || key.StartsWith("foe.hit") || key == "map.strike") hit = (selfBody + otherBody) * 0.5f;
            else hit = selfFeet;

            ctx = new FxCtx
            {
                self = selfFeet * toCard, target = otherFeet * toCard, hit = hit * toCard,
                selfBody = selfBody * toCard, targetBody = otherBody * toCard, hasBody = true,
                facing = facing,
                owner = self.Owner, targetOwner = other != null ? other.Owner : 0,
            };
            return true;
        }
    }
}
#endif
