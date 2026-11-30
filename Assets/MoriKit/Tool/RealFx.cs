using System;
using System.Collections.Generic;
using System.Linq;
using MoriFx;
using UnityEngine;

namespace Mori.Client
{
    /// <summary>
    /// 작업실 미리보기 = 실제 전투 화면일 때, 연출 카드 · 빠른 조율 · 캐릭터 그림 띠를 실제 게임 위에서 보여 주는 연결 (2026/11/30).
    ///  · 재생기: 실제 게임의 연출 재생기(MoriFxPlayer.Main — 메인 KitFxBridge 가 만든다)를 그대로 쓴다
    ///  · 위치: 이 어셈블리는 메인을 볼 수 없으므로, 실제 플레이어 · 결투자 자리로 만든 FxCtx 는 작업 오버레이가 Provider 로 넣어 준다
    ///  · 그림 띠: 카드 미리보기 동안 보여 줄 킷 그림(HeroArt · HeroMs)을 여기 적어 두면 오버레이가 실제 플레이어 스프라이트에 입힌다
    ///  · 빠른 조율: 실제 재생기가 프리팹을 만들 때(MoriFxPlayer.Spawned) fx-tweaks 값을 입힌다 (에디터 · 킷이 있을 때만)
    /// </summary>
    public static class RealFx
    {
        public delegate bool CtxProvider(string key, out FxCtx ctx);

        /// <summary>실제 캐릭터 자리로 카드 상황을 만든다 (작업 오버레이가 넣는다)</summary>
        public static CtxProvider Provider;
        /// <summary>작업실이 열려 있고 미리보기가 실제 전투 화면인지 (작업실이 매 프레임 넣는다)</summary>
        public static bool Enabled;

        /// <summary>실제 게임 재생기로 미리보기할 수 있는지</summary>
        public static bool Live => Enabled && Provider != null && MoriFxPlayer.Main != null && MoriFxPlayer.Main.Director != null;
        public static FxDirector Director => Live ? MoriFxPlayer.Main.Director : null;

        public static bool TryCtx(string key, out FxCtx ctx)
        {
            ctx = default;
            try { return Provider != null && Provider(key, out ctx); }
            catch (Exception e) { Debug.LogWarning("[Mori 킷] 실제 캐릭터 자리 읽기 실패: " + e.Message); return false; }
        }

        #region 순간 전체 미리보기
        // 게임은 멈춰 둔 채, 그 순간에 실제 게임이 보여 주는 것(메인 애니메이션 · 메인 이펙트 · 연출 카드 · 판정 · 전진)을
        // 카드 시간에 맞춰 실제 캐릭터 위에 그린다 → 되감기 · 한 프레임 · 개별 보기가 된다. 그리는 일은 작업 오버레이(OverlayMoment)가 한다
        /// <summary>연출 탭이 지금 순간을 미리보기 중인지 (작업실이 매 프레임 넣는다)</summary>
        public static bool MomentOn;
        public static string MomentKey;
        /// <summary>카드 시간(초)</summary>
        public static float MomentTime;
        /// <summary>캐릭터 시간(초) — 카드의 히트스톱 느려짐을 반영한 시간</summary>
        public static float MomentCharTime;
        /// <summary>그 순간의 자연스러운 길이(초): 애니메이션이 준비 자세까지 끝나는 때 (오버레이가 넣는다, 0 = 모름)</summary>
        public static float MomentLength;
        /// <summary>그 순간의 메인 데이터 요약 (오버레이가 넣는다)</summary>
        public static string MomentInfo;

        //개별 보기
        public static bool ShowAnim = true, ShowMainFx = true, ShowCard = true, ShowBoxes = true, ShowMove = true;

        /// <summary>실제 게임(메인 KitFxBridge · CounterRules)이 트는 연출 카드</summary>
        public static readonly HashSet<string> GameKeys = new HashSet<string>
        {
            "hero.slash1", "hero.slash2", "hero.slash3", "hero.hit.slash1", "hero.hit.slash2", "hero.hit.slash3", "hero.hit.counter",
            "foe.damage", "hero.hurt", "hero.countered", "hero.wallbounce", "foe.wallbounce",
            "counter.success", "counter.crash", "counter.crash.good", "counter.crash.perfect", "counter.bounce",
        };
        #endregion

        #region 작업실 단추 → 실제 게임 (정리 1단계)
        /// <summary>실제 플레이어 ↔ 결투자 자리 맞바꾸기 (오버레이가 넣는다)</summary>
        public static Action SwapSides;
        /// <summary>실제 결투자 AI 를 멈춰 두었는지 · 멈추기/풀기 (오버레이가 넣는다)</summary>
        public static Func<bool> FoeFrozen;
        public static Action<bool> SetFoeFrozen;
        #endregion

        #region 압축 패턴 그림 (작업실에서 그리며 바로 보기 · 2026/11/30)
        // 메인 압축 그림 설정 · 미리보기는 작업 오버레이가 넣는다(킷 → 메인은 오버레이가 잇는다)
        /// <summary>(근경인지, 지나가는 쪽 +1 · -1) 그 그림만 한 번 지나가게</summary>
        public static Action<bool, float> SweepPreview;
        public static Func<bool, float> GetSweepBeats;
        public static Action<bool, float> SetSweepBeats;
        public static Func<float> GetSweepFps;
        public static Action<float> SetSweepFps;
        /// <summary>(근경인지, 프리셋 번호 0 일정 · 1 점점 빠르게 · 2 점점 느리게 · 3 부드럽게 · 4 가운데서 느리게)</summary>
        public static Action<bool, int> SetSweepEase;
        public static Func<bool, int> GetSweepEase;
        #endregion

        #region 실제로 해 보기
        /// <summary>
        /// 실제 플레이어가 그 순간의 동작을 하게 한다(입력 통로로 키를 누른 것처럼) → 애니메이션 · 메인 이펙트 · 연출 카드 · 히트스톱 · 소리까지 실제 플레이 그대로.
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
            /// <summary>플레이어 · 결투자를 시작 자리로 (시작 자리가 없으면 지금 자리를 시작 자리로)</summary>
            void ResetPlace();
            /// <summary>지금 자리를 시작 자리로 잡는다</summary>
            void MarkPlace();
            bool HasPlace { get; }
            /// <summary>진행한 게임 시간(초)</summary>
            float Elapsed { get; }
        }

        public static IRunner Runner;
        /// <summary>실제로 해 보기 게임 속도 (0.1 ~ 1)</summary>
        public static float RunSpeed = 1f;
        public static bool RunActive => Runner != null && Runner.Active;
        #endregion

        #region 캐릭터 그림 띠
        /// <summary>카드 미리보기 동안 실제 플레이어에 입힐 킷 그림 이름 (null = 입히지 않음)</summary>
        public static string HeroArt;
        /// <summary>그 그림의 시각(ms)</summary>
        public static float HeroMs;

        static readonly Dictionary<Texture2D, Sprite> sprites = new Dictionary<Texture2D, Sprite>();
        static int spriteArtVersion = -1;

        /// <summary>지금 입힐 스프라이트 (메인 클립 내보내기와 같은 크기 · 발밑 기준). 없으면 null</summary>
        public static Sprite HeroSprite()
        {
            if (string.IsNullOrEmpty(HeroArt)) return null;
            var a = ArtLib.Get(HeroArt);
            if (a == null || a.Frames == null || a.Frames.Length == 0) return null;
            if (spriteArtVersion != ArtLib.Version) { ClearSprites(); spriteArtVersion = ArtLib.Version; }
            var tex = a.At(Mathf.Max(0f, HeroMs));
            if (tex == null) return null;
            if (sprites.TryGetValue(tex, out var s) && s != null) return s;
            float fv = a.H > 0 ? a.Foot / (float)a.H : 0f;
            var pivot = a.Center ? new Vector2(0.5f, 0.5f) : new Vector2(0.5f, Mathf.Max(0f, fv));
            s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), pivot, MainClipExport.MainPpu, 0, SpriteMeshType.FullRect);
            s.name = "Mori Kit Preview " + HeroArt;
            sprites[tex] = s;
            return s;
        }

        static void ClearSprites()
        {
            foreach (var s in sprites.Values) if (s != null) UnityEngine.Object.Destroy(s);
            sprites.Clear();
        }
        #endregion

        #region 빠른 조율
        //인스턴스마다 처음 값(조율을 곱하기 전)을 기억한다. 재생기가 풀에 넣었다 다시 쓰는 같은 오브젝트는 처음 값을 그대로 쓴다
        static readonly Dictionary<GameObject, List<(string path, ParticleSystem ps, FxTweaks.Orig orig)>> origs =
            new Dictionary<GameObject, List<(string, ParticleSystem, FxTweaks.Orig)>>();

        /// <summary>실제 게임 재생기가 프리팹을 만들 때 빠른 조율 값을 입히게 건다 (킷이 생길 때)</summary>
        public static void Install()
        {
            MoriFxPlayer.Spawned -= ApplyTweak;
            MoriFxPlayer.Spawned += ApplyTweak;
        }

        /// <summary>킷이 사라질 때 연결을 푼다</summary>
        public static void Uninstall()
        {
            MoriFxPlayer.Spawned -= ApplyTweak;
            Enabled = false;
            HeroArt = null;
            MomentOn = false;
            Runner?.Stop();
            origs.Clear();
            ClearSprites();
        }

        static void ApplyTweak(string prefab, GameObject go)
        {
            if (go == null) return;
            try
            {
                if (!origs.TryGetValue(go, out var list))
                {
                    //죽은 오브젝트는 정리한다
                    foreach (var dead in origs.Keys.Where(k => k == null).ToList()) origs.Remove(dead);
                    list = FxTweaks.Systems(go).Select(x => (x.path, x.ps, FxTweaks.Capture(x.ps))).ToList();
                    origs[go] = list;
                }
                var t = FxTweaks.Find(prefab);
                var all = t?.Get("", false);
                foreach (var (path, ps, orig) in list)
                {
                    if (ps == null) continue;
                    FxTweaks.Apply(ps, orig, all, t?.Get(path, false));
                }
            }
            catch (Exception e) { Debug.LogWarning($"[Mori 킷] 실제 게임 프리팹 조율 적용 실패({prefab}): " + e.Message); }
        }
        #endregion
    }
}
