#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using InGame.Battle;
using InGame.Fx;
using UnityEngine;

namespace Kit.Tool
{
    /// <summary>
    /// 작업실 미리보기가 실제 전투 화면일 때, 연출 카드, 빠른 조율, 캐릭터 그림 띠를 실제 게임 위에서 보여 주는 연결이다.
    ///  · 재생기: 실제 게임의 연출 재생기(BattleToolLink.Battle.Fx. GameController가 만든다)를 그대로 쓴다
    ///  · 위치: 실제 플레이어와 결투자 자리로 만든 FxCtx는 작업 오버레이(Kit.Overlay)가 Provider로 넣어 준다. 메인 전투를 들여다보는 일은 오버레이가 한 곳에서 맡는다
    ///  · 그림 띠: 카드 미리보기 동안 보여 줄 킷 그림(HeroArt, HeroMs)을 여기 적어 두면 오버레이가 실제 플레이어 스프라이트에 입힌다
    ///  · 빠른 조율: 실제 재생기가 프리팹을 만들 때(FxPlayer.Spawned) 빠른 조율 표(FxTweak) 값을 입힌다 (에디터에서 킷이 있을 때만)
    /// 작업실과 오버레이가 서로 모르고도 주고받도록 값과 콜백을 static으로 둔다
    /// </summary>
    public static class RealFx
    {
        #region Types
        public delegate bool CtxProvider(string key, out FxCtx ctx);

        /// <summary>
        /// 실제 플레이어가 그 순간의 동작을 하게 한다(입력 통로로 키를 누른 것처럼) → 애니메이션, 메인 이펙트, 연출 카드, 히트스톱, 소리까지 실제 플레이 그대로.
        /// 메인을 다뤄야 하므로 작업 오버레이가 만들어 넣는다
        /// </summary>
        public interface IRunner
        {
            /// <summary>이 순간을 실제로 해 볼 수 있는지 (안 되면 이유, 되면 null)</summary>
            string Why(string key);
            /// <summary>시작(시작 자리로 되돌린 뒤 동작). 안 되면 이유, 되면 null</summary>
            string Start(string key, float cardSec);
            void Stop();
            bool Active { get; }
            bool Paused { get; set; }
            /// <summary>멈춘 채로 한 프레임만 진행</summary>
            void Step();
            /// <summary>플레이어와 결투자를 시작 자리로 (시작 자리가 없으면 지금 자리를 시작 자리로)</summary>
            void ResetPlace();
            /// <summary>지금 자리를 시작 자리로 잡는다</summary>
            void MarkPlace();
            bool HasPlace { get; }
            /// <summary>진행한 게임 시간(초)</summary>
            float Elapsed { get; }
        }
        #endregion

        #region Fields
        /// <summary>실제 캐릭터 자리로 카드 상황을 만든다 (작업 오버레이가 넣는다)</summary>
        public static CtxProvider Provider;
        /// <summary>작업실이 열려 있고 미리보기가 실제 전투 화면인지 (작업실이 매 프레임 넣는다)</summary>
        public static bool Enabled;

        //순간 전체 미리보기: 게임은 멈춰 둔 채, 그 순간에 실제 게임이 보여 주는 것(메인 애니메이션, 메인 이펙트, 연출 카드, 판정, 전진)을
        //카드 시간에 맞춰 실제 캐릭터 위에 그린다 → 되감기, 한 프레임, 개별 보기가 된다. 그리는 일은 작업 오버레이(OverlayMoment)가 한다
        /// <summary>연출 탭이 지금 순간을 미리보기 중인지 (작업실이 매 프레임 넣는다)</summary>
        public static bool MomentOn;
        /// <summary>미리보기 중인 순간의 카드 이름</summary>
        public static string MomentKey;
        /// <summary>카드 시간(초)</summary>
        public static float MomentTime;
        /// <summary>캐릭터 시간(초). 카드의 히트스톱 느려짐을 반영한 시간이다</summary>
        public static float MomentCharTime;
        /// <summary>그 순간의 자연스러운 길이(초): 애니메이션이 준비 자세까지 끝나는 때 (오버레이가 넣는다, 0 = 모름)</summary>
        public static float MomentLength;
        /// <summary>그 순간의 메인 데이터 요약 (오버레이가 넣는다)</summary>
        public static string MomentInfo;

        //순간 미리보기의 개별 보기 (애니메이션, 메인 이펙트, 연출 카드, 판정, 전진)
        public static bool ShowAnim = true, ShowMainFx = true, ShowCard = true, ShowBoxes = true, ShowMove = true;

        /// <summary>실제 게임(메인 FxBridge, CounterRules)이 트는 연출 카드</summary>
        public static readonly HashSet<string> GameKeys = new()
        {
            "hero.slash1", "hero.slash2", "hero.slash3", "hero.hit.slash1", "hero.hit.slash2", "hero.hit.slash3", "hero.hit.counter",
            "foe.damage", "hero.hurt", "hero.countered", "hero.wallbounce", "foe.wallbounce",
            "counter.success", "counter.crash", "counter.crash.good", "counter.crash.perfect", "counter.bounce",
        };

        //작업실 단추 → 실제 게임 (작업 오버레이가 넣는다)
        /// <summary>실제 플레이어 ↔ 결투자 자리 맞바꾸기</summary>
        public static Action SwapSides;
        /// <summary>실제 결투자 AI를 멈춰 두었는지</summary>
        public static Func<bool> FoeFrozen;
        /// <summary>실제 결투자 AI 멈추기/풀기</summary>
        public static Action<bool> SetFoeFrozen;

        //압축 패턴 그림 (작업실에서 그리며 바로 보기). 메인 압축 그림 설정과 미리보기는 작업 오버레이가 넣는다
        /// <summary>(근경인지, 지나가는 쪽 +1, -1) 그 그림만 한 번 지나가게</summary>
        public static Action<bool, float> SweepPreview;
        /// <summary>(근경인지) 지나가는 시간(박) 읽기</summary>
        public static Func<bool, float> GetSweepBeats;
        /// <summary>(근경인지, 박) 지나가는 시간 쓰기</summary>
        public static Action<bool, float> SetSweepBeats;
        /// <summary>압축 그림 초당 프레임 읽기</summary>
        public static Func<float> GetSweepFps;
        /// <summary>압축 그림 초당 프레임 쓰기</summary>
        public static Action<float> SetSweepFps;
        /// <summary>(근경인지, 프리셋 번호 0 일정, 1 점점 빠르게, 2 점점 느리게, 3 부드럽게, 4 가운데서 느리게)</summary>
        public static Action<bool, int> SetSweepEase;
        /// <summary>(근경인지) 고른 빠르기 변화 프리셋 번호</summary>
        public static Func<bool, int> GetSweepEase;
        /// <summary>(초) 작업실이 게임을 멈춰 두었어도 그동안 게임을 돌린다 (화면 연출 미리보기)</summary>
        public static Action<float> RunGameFor;
        /// <summary>(근경인지) 압축 패턴의 화면 연출 (그림 이름, 규칙 이름). 비어 있으면 고화질 그림</summary>
        public static Func<bool, (string art, string rule)> GetCompressCut;
        /// <summary>(근경인지, 그림 이름, 규칙 이름) 압축 패턴의 화면 연출을 정한다. null이면 해제(고화질 그림으로)</summary>
        public static Action<bool, string, string> SetCompressCut;

        /// <summary>실제로 해 보기를 맡은 쪽 (작업 오버레이가 넣는다)</summary>
        public static IRunner Runner;
        /// <summary>실제로 해 보기 게임 속도 (0.1 ~ 1)</summary>
        public static float RunSpeed = 1f;

        /// <summary>카드 미리보기 동안 실제 플레이어에 입힐 킷 그림 이름 (null = 입히지 않음)</summary>
        public static string HeroArt;
        /// <summary>그 그림의 시각(ms)</summary>
        public static float HeroMs;

        //킷 그림 컷마다 만든 스프라이트. 같은 컷을 매 프레임 다시 만들지 않게 둔다
        private static readonly Dictionary<Texture2D, Sprite> Sprites = new();
        //Sprites를 만들 때의 ArtLib 판. 그림을 다시 읽으면 비운다
        private static int _spriteArtVersion = -1;

        //인스턴스마다 처음 값(조율을 곱하기 전)을 기억한다. 재생기가 풀에 넣었다 다시 쓰는 같은 오브젝트는 처음 값을 그대로 쓴다
        private static readonly Dictionary<GameObject, List<(string path, ParticleSystem ps, FxTweaks.Orig orig)>> Origs = new();

        /// <summary>실제 게임 재생기로 미리보기할 수 있는지</summary>
        public static bool Live => Enabled && Provider != null && GamePlayer != null && GamePlayer.Director != null;
        /// <summary>실제 게임 재생기의 연출 감독. 미리보기할 수 없으면 null</summary>
        public static FxDirector Director => Live ? GamePlayer.Director : null;
        /// <summary>지금 전투의 연출 재생기. 전투가 없으면 null</summary>
        public static FxPlayer GamePlayer => BattleToolLink.Battle?.Fx;
        /// <summary>실제로 해 보기가 진행 중인지</summary>
        public static bool RunActive => Runner != null && Runner.Active;
        #endregion

        #region Public
        /// <summary>실제 캐릭터 자리로 그 카드의 상황을 만든다. 오버레이가 없거나 실패하면 false</summary>
        public static bool TryCtx(string key, out FxCtx ctx)
        {
            ctx = default;
            try { return Provider != null && Provider(key, out ctx); }
            catch (Exception e) { Debug.LogWarning("[킷] 실제 캐릭터 자리 읽기 실패: " + e.Message); return false; }
        }

        /// <summary>지금 입힐 스프라이트 (메인 클립 내보내기와 같은 크기, 발밑 기준). 없으면 null</summary>
        public static Sprite HeroSprite()
        {
            if (string.IsNullOrEmpty(HeroArt)) return null;
            var a = ArtLib.Get(HeroArt);
            if (a == null || a.Frames == null || a.Frames.Length == 0) return null;
            if (_spriteArtVersion != ArtLib.Version) { ClearSprites(); _spriteArtVersion = ArtLib.Version; }
            var tex = a.At(Mathf.Max(0f, HeroMs));
            if (tex == null) return null;
            float fv = a.H > 0 ? a.Foot / (float)a.H : 0f;
            var pivot = a.Center ? new Vector2(0.5f, 0.5f) : new Vector2(0.5f, Mathf.Max(0f, fv));
            //프리팹 레이어가 있으면 본체만 입히고, 레이어는 작업실 미리보기 레이어(KitLayerLive)로 게임과 같이 따로 그린다
            var body = KitLayerLive.BodySprites(HeroArt, pivot, MainClipExport.MainPpu);
            int cut = body != null ? Array.IndexOf(a.Frames, tex) : -1;
            if (cut >= 0 && cut < body.Length && body[cut] != null) return body[cut];
            if (Sprites.TryGetValue(tex, out var s) && s != null) return s;
            s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), pivot, MainClipExport.MainPpu, 0, SpriteMeshType.FullRect);
            s.name = "Kit Preview " + HeroArt;
            Sprites[tex] = s;
            return s;
        }

        /// <summary>실제 게임 재생기가 프리팹을 만들 때 빠른 조율 값을 입히게 건다 (킷이 생길 때)</summary>
        public static void Install()
        {
            FxPlayer.Spawned -= ApplyTweak;
            FxPlayer.Spawned += ApplyTweak;
        }

        /// <summary>킷이 사라질 때 연결을 푼다</summary>
        public static void Uninstall()
        {
            FxPlayer.Spawned -= ApplyTweak;
            Enabled = false;
            HeroArt = null;
            MomentOn = false;
            Runner?.Stop();
            Origs.Clear();
            ClearSprites();
        }
        #endregion

        #region Event Handlers
        //실제 재생기가 프리팹을 만들 때마다 (FxPlayer.Spawned)
        private static void ApplyTweak(string prefab, GameObject go)
        {
            if (go == null) return;
            try
            {
                if (!Origs.TryGetValue(go, out var list))
                {
                    //죽은 오브젝트는 정리한다
                    foreach (var dead in Origs.Keys.Where(k => k == null).ToList()) Origs.Remove(dead);
                    list = FxTweaks.Systems(go).Select(x => (x.path, x.ps, FxTweaks.Capture(x.ps))).ToList();
                    Origs[go] = list;
                }
                var t = FxTweaks.Find(prefab);
                var all = t?.Get("", false);
                foreach (var (path, ps, orig) in list)
                {
                    if (ps == null) continue;
                    FxTweaks.Apply(ps, orig, all, t?.Get(path, false));
                }
            }
            catch (Exception e) { Debug.LogWarning($"[킷] 실제 게임 프리팹 조율 적용 실패({prefab}): " + e.Message); }
        }
        #endregion

        #region Private
        private static void ClearSprites()
        {
            foreach (var s in Sprites.Values) if (s != null) UnityEngine.Object.Destroy(s);
            Sprites.Clear();
        }
        #endregion
    }
}
#endif
