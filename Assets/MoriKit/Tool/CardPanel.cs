using System;
using System.Collections.Generic;
using System.Linq;
using MoriFx;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mori.Client
{
    /// <summary>
    /// 작업실 ‘연출’ 칸: 순간(공격 · 대쉬 · 카운터 …)마다 연출 카드(시간표)를 만든다.
    ///  · 위: 순간 고르기 · 재생 단추(처음 · 한 칸 · 재생/멈춤 · 되풀이 · 속도)
    ///  · 가운데: 시간표 — 눈금(프레임) · 캐릭터 그림 띠(컷 경계) · 트랙 막대(끌어서 옮기기 · 끝을 끌어 길이) · 빨간 재생선(눈금을 눌러 끌기)
    ///  · 아래: 트랙 더하기 · 고른 트랙의 수치(− / + · 숫자 입력, Shift+누르기 = 10배)
    /// 바꾸면 바로 StreamingAssets/Fight/fx-cards/&lt;순간&gt;.json 에 저장, 되돌리기 · 다시하기 100번.
    /// </summary>
    public sealed partial class CardPanel
    {
        readonly VisualElement root, head, keyList, transport, body;
        readonly Timeline tl;
        readonly Func<bool> playing;
        string key = FxKeys.ALL[0].key;
        FxCard card;
        bool saved;                 // 파일로 있는 카드인지(처음 바꿀 때 만들어짐)
        int sel = -1;
        bool showKeys;
        FxRun run;
        FxDirector runDir;          // run 을 튼 재생기(실제 게임 · 킷 결투장)
        readonly Label realLbl;     // 실제 전투 화면 미리보기 상태
        readonly VisualElement realRow;     // 실제로 해 보기 단추 줄
        readonly VisualElement momentRow;   // 순간 전체 미리보기: 보이기 단추
        readonly Label momentLbl;
        string momentShown;
        Button runPauseBtn;
        Label runLbl;
        string runMsg;              // 실제로 해 보기를 못 할 때 이유
        string realMsg;
        bool running;               // 재생 중(멈춤 아님)
        bool loop = true;
        float speed = 1;
        float t;                    // 카드 시간(초)
        // 되돌리기 사진: 카드 json + (고른 이펙트 트랙의) 프리팹 조율 json — 둘 다 같은 되돌리기로
        readonly List<(string card, string tp, string tj)> undo = new List<(string, string, string)>(), redo = new List<(string, string, string)>();
        string tweakSys = "";       // 빠른 조율: 고른 파티클 시스템("" = 전체)
        static string clipCard, clipTrack;      // 복사 · 붙여넣기(순간 사이)
        bool showPresets;
        string presetName = "";
        (string card, string tp, string tj)? abA, abB;
        bool showA;
        bool bakeArm;               // ‘프리팹에 적용’ 한 번 더 누르면 실행
        string bakeMsg;
        Label timeLbl;
        Button playBtn;
        int seenStore = -1, seenLib = -1, seenArt = -1;
        bool active;

        static readonly (string type, string name, string color)[] TYPES =
        {
            (FxTrack.EFFECT, "이펙트", "7FD6FF"), (FxTrack.SPRITE, "그림", "FFB86B"), (FxTrack.HITSTOP, "히트스톱", "FF6B8A"),
            (FxTrack.SHAKE, "흔들림", "C9A0FF"), (FxTrack.ZOOM, "줌", "6FD08C"), (FxTrack.FLASH, "섬광", "FCE9A0"),
            (FxTrack.GHOST, "잔상", "9FE8FF"), (FxTrack.BODY, "몸 효과", "FF9A7A"), (FxTrack.GLOW, "빛 번짐", "FFD27A"),
            (FxTrack.CHROMA, "색수차", "FF7AD9"), (FxTrack.BLUR, "방사 블러", "8FB8FF"), (FxTrack.WAVE, "충격파", "7AF0D0"),
            (FxTrack.GRADE, "색 보정", "E0A0FF"), (FxTrack.TILT, "기울기", "A0C4FF"),
            (FxTrack.SHATTER, "조각내기", "C8F07A"), (FxTrack.LIGHT, "빛(주변)", "FFF0A0"), (FxTrack.HAZE, "일렁임", "9AD0C0"),
        };
        public static string TypeName(string t) { foreach (var x in TYPES) if (x.type == t) return x.name; return t; }
        public static Color TypeColor(string t) { foreach (var x in TYPES) if (x.type == t) { ColorUtility.TryParseHtmlString("#" + x.color, out var c); return c; } return Color.gray; }

        static readonly (string id, string name)[] ANCHORS = { ("self", "쓰는 쪽"), ("target", "맞는 쪽"), ("hit", "타격 · 피격 지점"), ("mid", "둘 사이") };
        // 미리보기 방향(움직이는 · 치는 방향): 대쉬 8방향 등을 작업실에서 시험
        static readonly (string name, Vector2 d)[] DIRS =
        {
            ("→", new Vector2(1, 0)), ("↗", new Vector2(1, 1)), ("↑", new Vector2(0, 1)), ("↖", new Vector2(-1, 1)),
            ("←", new Vector2(-1, 0)), ("↙", new Vector2(-1, -1)), ("↓", new Vector2(0, -1)), ("↘", new Vector2(1, -1)),
        };
        Vector2 previewDir = Vector2.zero;      // 0 = 순간마다 기본(바라보는 쪽)
        static readonly string[] COLORS = { "FFFFFF", "FFE27A", "FF9A3C", "FF5A5A", "FF7AD9", "B07CFF", "7FD6FF", "6FD08C", "000000" };

        public CardPanel(VisualElement parent, Func<bool> playing)
        {
            this.playing = playing;
            root = new VisualElement(); root.AddToClassList("ws-chain"); parent.Add(root);
            // 2026/11/30 : 실제 전투 화면 미리보기 상태(어디서 끊겼는지) 한 줄
            realLbl = new Label(""); realLbl.AddToClassList("ae-note"); realLbl.style.whiteSpace = WhiteSpace.Normal;
            realLbl.AddToClassList("fx-real-msg"); realLbl.style.display = DisplayStyle.None; root.Add(realLbl);
            head = new VisualElement(); head.AddToClassList("ae-wrap"); root.Add(head);
            keyList = new VisualElement(); keyList.AddToClassList("ae-wrap"); root.Add(keyList);
            transport = new VisualElement(); transport.AddToClassList("ae-wrap"); root.Add(transport);
            // 2026/11/30 : ‘실제로 해 보기’ 줄 (실제 전투 화면일 때만)
            realRow = new VisualElement(); realRow.AddToClassList("ae-wrap"); realRow.style.display = DisplayStyle.None; root.Add(realRow);
            // 2026/11/30 : 순간 전체 미리보기 — 개별 보기 단추 · 메인 데이터 요약
            momentRow = new VisualElement(); momentRow.AddToClassList("ae-wrap"); momentRow.style.display = DisplayStyle.None; root.Add(momentRow);
            momentLbl = new Label(""); momentLbl.AddToClassList("ae-note"); momentLbl.style.whiteSpace = WhiteSpace.Normal; momentLbl.style.display = DisplayStyle.None; root.Add(momentLbl);
            BuildMomentRow();
            tl = new Timeline(this); root.Add(tl);
            body = new VisualElement(); body.AddToClassList("ws-tune"); root.Add(body);
            Load(key);
        }

        // ───────── 카드 고르기 · 저장 · 되돌리기 ─────────
        void Load(string k)
        {
            key = k;
            FxCardStore.EnsureLoaded();
            var c = FxCardStore.Get(k);
            saved = c != null;
            card = c != null ? c.Clone() : new FxCard { key = k, name = FxKeys.NameOf(k), length = 40, preview = GuessPreview(k) };
            sel = card.tracks.Count > 0 ? 0 : -1;
            undo.Clear(); redo.Clear();
            abA = abB = null; showA = false;
            t = 0; running = false;
            StopRun();
            Rebuild();
        }

        static string GuessPreview(string k)
        {
            string p = k switch
            {
                "hero.slash1" or "hero.mech1" or "hero.hit.slash1" or "hero.hit.mech1" => "hero-attack1",
                "hero.slash2" or "hero.mech2" or "hero.hit.slash2" or "hero.hit.mech2" => "hero-attack2",
                "hero.slash3" or "hero.mech3" or "hero.hit.slash3" or "hero.hit.mech3" => "hero-attack3",
                "hero.counter" or "hero.counterAtk" or "hero.hit.counter" or "counter.success" or "counter.crash" => "hero-counter",
                "hero.dash" or "hero.backdash" => "hero-dash",
                "hero.jump" or "hero.djump" => "hero-jump",
                "hero.hurt" or "hero.countered" => "hero-hurt",
                "hero.wallbounce" => "hero-down",
                _ => "",
            };
            if (p.StartsWith("hero-attack") && ArtLib.Get(p) == null && ArtLib.Get("hero-attack") != null) p = "hero-attack";
            return p;
        }

        /// <summary>바꾸기 전에 부름(되돌리기용 사진).</summary>
        void Snap()
        {
            undo.Add(Shot());
            if (undo.Count > 100) undo.RemoveAt(0);
            redo.Clear();
        }

        /// <summary>바꾼 뒤에 부름: 저장 · 미리보기 다시 맞추기 · 화면 갱신(full = 아래 칸까지).</summary>
        void Commit(bool full = true)
        {
            if (FxCardStore.Save(card.Clone())) saved = true;
            seenStore = FxCardStore.Version;
            if (run != null) { run.card = card; Dir()?.Refresh(run); }
            if (full) Rebuild(); else { tl.Rebuild(); UpdateTime(); }
        }

        string SelPrefab => sel >= 0 && sel < card.tracks.Count && card.tracks[sel].type == FxTrack.EFFECT && !string.IsNullOrEmpty(card.tracks[sel].prefab) ? card.tracks[sel].prefab : null;

        (string card, string tp, string tj) Shot()
        {
            string tp = SelPrefab;
            return (card.ToJson(), tp, tp != null ? JsonUtility.ToJson(FxTweaks.Find(tp) ?? new FxTweak { prefab = tp }) : null);
        }

        void Restore((string card, string tp, string tj) s)
        {
            card = FxCard.FromJson(s.card);
            if (s.tp != null && s.tj != null)
            {
                var t = JsonUtility.FromJson<FxTweak>(s.tj) ?? new FxTweak();
                t.prefab = s.tp;
                FxTweaks.Set(t);
            }
        }

        void Undo()
        {
            if (undo.Count == 0) return;
            redo.Add(Shot());
            Restore(undo[undo.Count - 1]); undo.RemoveAt(undo.Count - 1);
            sel = Mathf.Min(sel, card.tracks.Count - 1);
            Commit();
        }

        void Redo()
        {
            if (redo.Count == 0) return;
            undo.Add(Shot());
            Restore(redo[redo.Count - 1]); redo.RemoveAt(redo.Count - 1);
            sel = Mathf.Min(sel, card.tracks.Count - 1);
            Commit();
        }

        // ───────── 매 프레임 ─────────
        /// <summary>on = 이 칸이 보이는 중. 보일 때만 미리보기 재생 · 캐릭터 시간 맞추기.</summary>
        public void Tick(bool on, float dt)
        {
            // 2026/11/30 : 미리보기가 실제 전투 화면이면 실제 게임 연출 재생기 · 실제 캐릭터 자리로 재생한다(RealFx)
            bool real = RealFx.Enabled;
            var d = Dir();
            if (run != null && d != runDir) { runDir?.Stop(run); run = null; }      // 재생기가 바뀌면(실제 ↔ 킷) 새로 튼다
            runDir = d;
            MoriFx.FxCtx ctx = default;
            bool hasCtx = real && RealFx.TryCtx(key, out ctx);     // 2026/11/30 정리 2묶음: 미리보기는 늘 실제 게임(킷 결투장 없음)
            bool runActive = real && RealFx.RunActive;
            bool live = on && d != null && hasCtx && !playing() && !runActive;
            realRow.style.display = real && on && RealFx.Runner != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (real && on) TickRunRow();
            if (real && on && runActive) SetRealMsg("실제로 해 보기 중 — 실제 플레이 그대로 보여요(되감기는 없어요). 끝나면 다시 멈춰요.");
            else if (real && on)
            {
                string msg = MoriFx.MoriFxPlayer.Main == null ? "실제 게임 연출 재생기가 아직 없어요 — 전투가 시작되어 캐릭터가 생겨야 만들어져요."
                    : RealFx.Provider == null ? "작업 오버레이 연결이 없어요(MFS Dev Overlay 가 만들어지지 않음)."
                    : !hasCtx ? "실제 플레이어 · 결투자를 찾지 못했어요(KitFxBridge 없음)."
                    : playing() ? "게임 진행 중에는 카드 미리보기를 쉬어요 — 편집기를 누르면 다시 보여요."
                    : "실제 전투 화면에서 미리보기 중 · " + FxKeys.NameOf(key);
                SetRealMsg(msg);
            }
            else SetRealMsg(null);
            if (!live)
            {
                if (active) { StopRun(); RealFx.HeroArt = null; }
                RealFx.MomentOn = false;
                momentRow.style.display = DisplayStyle.None;
                momentLbl.style.display = DisplayStyle.None;
                momentShown = null;
                active = false;
                return;
            }
            if (!active) { active = true; Rebuild(); }
            if (seenLib != PrefabLib.Version || seenArt != ArtLib.Version) Rebuild();
            if (seenStore != FxCardStore.Version && !saved) { var c = FxCardStore.Get(key); if (c != null) Load(key); else seenStore = FxCardStore.Version; }

            if (previewDir != Vector2.zero)
            {
                ctx.dir = previewDir;
                if (Mathf.Abs(previewDir.x) > 0.01f) ctx.facing = previewDir.x > 0 ? 1 : -1;
            }
            // 2026/11/30 : 실제 전투 화면에선 ‘연출 카드’ 를 개별로 끄고 켤 수 있다(애니메이션 · 메인 이펙트 · 판정만 보기)
            bool cardOn = !real || RealFx.ShowCard;
            if (!cardOn && run != null) StopRun();
            if (cardOn && (run == null || run.Done)) { run = d.Play(card, ctx); if (run != null) { run.hold = true; run.paused = true; d.Seek(run, t); } }
            if (run == null && running && real)
            {
                // 카드를 끈 채 재생: 시간만 흘린다(애니메이션 · 메인 이펙트는 오버레이가 이 시간으로 그림)
                float end = EndSec();
                t += dt * speed;
                if (t >= end)
                {
                    if (loop && end > 0f) t = Mathf.Repeat(t, end);
                    else { t = end; running = false; RefreshPlayBtn(); }
                }
            }
            if (run != null)
            {
                run.ctx = ctx;
                run.speed = speed;
                run.loop = loop;
                run.hold = true;
                if (running && real)
                {
                    // 실제 재생기: 편집 중엔 게임 시간이 멈춰 있어 파티클이 스스로 흐르지 않는다 → 카드 시간을 여기서 흘리고 매 프레임 정확히 맞춘다
                    float end = EndSec();
                    t += dt * speed;
                    if (t >= end)
                    {
                        if (loop && end > 0f) t = Mathf.Repeat(t, end);
                        else { t = end; running = false; RefreshPlayBtn(); }
                    }
                    run.paused = true;
                    d.Seek(run, t);
                }
                else if (running)
                {
                    // 재생 중: 시간은 감독이 진행(파티클은 자연스럽게 흐름). 끝에 닿아 멈추면 재생 끝
                    if (run.paused) { running = false; RefreshPlayBtn(); }
                    t = run.t;
                }
                else
                {
                    run.paused = true;
                    if (Mathf.Abs(run.t - t) > 0.0001f) d.Seek(run, t);
                }
            }
            // 캐릭터 그림: 카드의 미리보기 애니메이션을 카드 시간(히트스톱 반영)에 맞춰
            RealFx.HeroArt = null;      // 실제 전투 화면은 ‘순간 전체 미리보기’ 가 메인 클립으로 그린다(OverlayMoment)
            // 순간 전체 미리보기: 메인 애니메이션 · 메인 이펙트 · 판정 · 전진을 카드 시간(히트스톱 반영)에 맞춰 실제 캐릭터 위에
            RealFx.MomentOn = real;
            RealFx.MomentKey = key;
            RealFx.MomentTime = t;
            RealFx.MomentCharTime = cardOn ? FxDirector.SlowedTime(card, t, HeroOwner) : t;
            if (real) TickMomentRow();
            UpdateTime();
        }

        /// <summary>작업실을 나갈 때: 미리보기로 띄워 둔 것을 모두 지움(결투 화면에 남지 않게).</summary>
        public void Close()
        {
            StopRun();
            running = false;
            active = false;
            RealFx.HeroArt = null;
            RealFx.MomentOn = false;
        }

        void StopRun()
        {
            var d = runDir ?? Dir();
            if (run != null && d != null) d.Stop(run);
            run = null;
        }

        // ───────── 순간 고르기: 실제 게임 기준으로 묶기 (2026/11/30) ─────────
        // 실제 게임(메인 KitFxBridge · CounterRules)이 카드를 트는 순간을 위로, 틀지 않는 순간은 이유와 함께 아래로. 지우지 않는다
        static readonly HashSet<string> MomentPreviewKeys = new HashSet<string>
        {
            "hero.slash1", "hero.slash2", "hero.slash3", "hero.hit.slash1", "hero.hit.slash2", "hero.hit.slash3",
            "hero.mech1", "hero.mech2", "hero.mech3", "hero.hit.mech1", "hero.hit.mech2", "hero.hit.mech3", "hero.dash", "hero.backdash",
        };
    }
}
