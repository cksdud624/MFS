using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Mori.Core.Art;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mori.Client
{
    /// <summary>
    /// 게임 안 도트 애니메이션 편집기(클립 스튜디오 · Aseprite 식 타임라인).
    ///  · 타임라인 = 가로 프레임 × 세로 레이어(헤어 · 몸통 · 무기 …). 칸 하나 = 셀(그 프레임 그 레이어의 그림).
    ///    셀은 ‘새 그림(●)’ · ‘앞 그림 유지(―, 같은 그림을 이어 씀 — 고치면 이어진 프레임 모두 바뀜)’ · ‘비움’ 중 하나.
    ///  · 프레임 길이는 프레임 단위(기준 fps, 기본 60) — ms 도 같이 보인다.
    ///  · 파일 = PSD(StreamingAssets/Fight): 프레임 하나 = 폴더 하나(이름 ‘03 · 3f’), 그 안에 레이어. 포토샵 · 클립 스튜디오와 같은 파일.
    ///  · 그리는 즉시 결투 · 작업실 미리보기의 캐릭터에 반영(ArtLib.SetLive). 저장 Ctrl+S(닫을 때 자동).
    /// 결투 화면 F3(왼쪽에 붙음) · 타이틀 ‘작업실’(화면 전체).
    /// </summary>
    public sealed partial class SpriteEditor
    {
        public readonly VisualElement Root;
        public bool Open { get; private set; }
        public bool Pin = true;
        /// <summary>지금 고른 색.</summary>
        public Color32 PickColor => colors.Main;
        public string Key => key;
        public Action OnClosed;
        /// <summary>편집기를 누름(작업실: 미리보기에서 제어권을 가져옴).</summary>
        public Action OnFocus;

        internal static readonly string[] STATES =
        {
            "hero-idle", "hero-run", "hero-jump", "hero-fall", "hero-dash", "hero-attack1", "hero-attack2", "hero-attack3", "hero-counter", "hero-counter-hit", "hero-counter-crash", "hero-ult", "hero-hurt", "hero-down",
            "hero-doublejump", "hero-air", "hero-ready", "hero-ready-attack1", "hero-ready-attack2", "hero-ready-attack3", "hero-ready-end", "hero-idle-long", "hero-land", "hero-stop", "hero-start",
            "foe-idle", "foe-walk", "foe-walk-back", "foe-dash", "foe-jump", "foe-turn", "foe-windup", "foe-attack", "foe-charge", "foe-air", "foe-stance", "foe-stun", "foe-ko",
            "foe-ready", "foe-ready-end", "foe-idle-long", "foe-land", "foe-stop", "foe-start",
            "ally-idle", "ally-walk", "ally-walk-back", "ally-run", "ally-jump", "ally-fly", "ally-shoot", "ally-shoot-strong", "ally-turn", "ally-ult", "ally-cutin",
        };

        /// <summary>흐름 그림(준비 · 긴 대기 · 연결)은 한 번만 재생이 기본.</summary>
        internal static bool FlowOnce(string k) =>
            k.Contains("-ready") || k.Contains("-idle-long") || k.EndsWith("-land") || k.EndsWith("-stop") || k.EndsWith("-start") || k == "hero-doublejump" || k == "hero-counter-hit" || k == "hero-counter-crash" || k == "ally-shoot" || k == "ally-shoot-strong"
            || FlowTable.Rows.Any(r => r.Anim == k);

        /// <summary>흐름 그림 프리셋 설명(파일 목록 툴팁).</summary>
        static string FlowTip(string k) =>
            k == "hero-air" ? "공중 몸통 — ‘오름 → 정점 → 낙하’ 순서로 그리면 세로 속도로 프레임을 골라요(시간으로 재생 안 함). 그리면 점프 · 더블 점프는 도약 모션으로만 쓰여요"
            : k == "hero-jump" ? "점프 — hero-air 를 그렸으면 땅에서 박차는 짧은 도약(1회), 안 그렸으면 예전처럼 올라가는 동안"
            : k == "hero-counter" ? "카운터 — 누른 순간의 한 번 휘두름. 그 뒤 배리어 동안은 달리기 · 공격 등 실제 행동 그림(배리어는 둘레 효과)"
            : k == "hero-counter-hit" ? "카운터 성공 — 배리어 안에서 받아쳤을 때 1회, 끝까지 재생(맞음 · 다운만 끊음)"
            : k == "hero-counter-crash" ? "카운터 크래시 — 결투자 카운터 자세를 깼을 때 1회, 끝까지 재생 · 성공보다 우선"
            : k == "hero-ult" ? "궁극기 — 궤도 폭격을 요청하는 자세(시전 7초 동안 고정 · 반복). 없으면 대기 그림"
            : k == "ally-idle" ? "동료(여주인공) 서 있기 — 반복. 플레이어처럼 발 기준 · 발밑 선 적용. 없으면 코드 사람 그림"
            : k == "ally-walk" ? "동료 걷기 — 자리가 가까울 때(속도에 맞춰 빠르기가 바뀜) · 없으면 ally-idle"
            : k == "ally-run" ? "동료 뛰기 — 엄호 자리를 멀리 옮길 때(돌아서서 뜀) · 없으면 ally-walk"
            : k == "ally-walk-back" ? "동료 뒷걸음 — 적을 보면서 적 반대쪽으로 물러날 때(없으면 ally-walk 를 거꾸로)"
            : k == "ally-fly" ? "동료 드론 비행 — 작은 드론에 매달려 날아가 자리를 다시 잡는 동안(반복). 드론까지 같이 그리면 코드 드론은 안 나옴 · 없으면 ally-jump + 코드 드론"
            : k == "ally-jump" ? "동료 공중 — 기둥을 뛰어넘거나 발판으로 올라가는 · 떨어지는 동안(없으면 걷기 · 서 있기)"
            : k == "ally-shoot" ? "동료 사격 — 기계 공격 순간 1회, 플레이어 뒤에 서서 결투자 쪽으로 엄호(없으면 ally-idle)"
            : k == "ally-shoot-strong" ? "동료 강한 사격 — 3타 · 카운터 성공 · 크래시 때 뒤에서 버티고 서서 굵은 한 방(반동으로 살짝 밀림) · 없으면 ally-shoot"
            : k == "ally-turn" ? "동료 돌아서기 — 바라보는 쪽이 바뀔 때 짧게(F2 › 동료 › 돌아서기 시간) · 없으면 바로 뒤집힘"
            : k == "ally-ult" ? "동료 궁극기 — 위성 레이저를 부르는 자세(플레이어 궁극기 위치 고정 동안 반복) · 없으면 ally-shoot"
            : k == "ally-cutin" ? "동료 컷인 — 여주인공 얼굴 · 상반신. 카운터 크래시 · 궁극기 시작 때 화면 띠 위에(없으면 글자 띠)"
            : k == "foe-dash" ? "결투자 대쉬 · 백대쉬(자연 이동) — 없으면 걷기"
            : k == "foe-jump" ? "결투자 점프 오름 — 없으면 foe-air"
            : k == "foe-turn" ? "결투자 돌아서기 — 시선이 바뀔 때 짧게(F2 › 결투자 › 시선 › 돌아서기 그림 시간) · 없으면 바로 뒤집힘"
            : k == "foe-walk-back" ? "결투자 뒷걸음 — 플레이어를 보면서 멀어질 때(없으면 foe-walk 를 거꾸로 재생)"
            : k == "hero-fall" ? "낙하 — hero-air 를 그렸으면 오래 떨어질 때만 도는 긴 낙하 루프(펄럭임 2~4프레임), 안 그렸으면 예전처럼 떨어지는 동안"
            : k == "hero-doublejump" ? "더블 점프 도약(1회) — 낙하가 시작돼도 끝까지 재생한 뒤 공중 몸통으로. 없으면 hero-jump"
            : k.EndsWith("-ready-end") ? "연결: 준비 → 대기 — 준비 루프가 끝나면 대기(-idle)로 자연스럽게 넘어가는 동작(1회, 입력 오면 즉시 끊김). 연결 표의 ‘-ready > -idle’ 줄로 준비별 그림도 지정 가능"
            : k.StartsWith("hero-ready-attack") ? "공격 마무리 — 휘두른 뒤 무기를 거두는 여운(길이 제한 없음). 다음 공격 · 이동을 누르면 즉시 끊김. 타별(-attack1 ~ 3)이 없으면 hero-ready-attack → hero-ready"
            : k.EndsWith("-ready") ? "준비 — 행동이 끝나고 입력이 없을 때 정한 시간 동안 루프(F2 › 캐릭터 흐름 › 준비 시간), 그 뒤 -ready-end 로 대기에. 입력 오면 즉시 끊김. -ready-attack 처럼 이전 행동별로도 그릴 수 있어요"
            : k.EndsWith("-idle-long") ? "긴 대기 — 대기가 오래가면 한 번 재생(-idle-long2 … 로 여러 개)"
            : k.EndsWith("-land") ? "연결: 착지(공중 → 땅)"
            : k.EndsWith("-stop") ? "연결: 멈춤(이동 → 대기)"
            : k.EndsWith("-start") ? "연결: 출발(대기 → 이동)" : null;

        /// <summary>파일 목록에 보일 모든 이름(기본 상태 + 자유 프리셋 + 연결 표의 그림).</summary>
        internal static IEnumerable<string> KnownNames() =>
            STATES.Concat(LoadCustom()).Concat(FlowTable.Rows.Select(r => r.Anim)).Concat(ArtLib.Files().Select(f => f.key)).Distinct();

        enum Tool { Pen, Eraser, Picker, Fill, Line, Rect, SelRect, Lasso, Poly, Hand, LassoFill, LassoErase, Blend }

        // ───────── 문서 모델 ─────────
        sealed class Row
        {
            public string Name = "레이어";
            public bool Visible = true, Locked, Clip;
            public double Opacity = 1;
            public string Blend = "norm";
            public Row Clone() => (Row)MemberwiseClone();
        }
        sealed class Cel { public TileImage Img; }
        sealed class Frame { public int Dur = 6; public List<Cel> Cels = new List<Cel>(); }

        string key, path;
        bool once, readOnly, dirty;
        int W = 64, H = 64, fps = 60;
        /// <summary>발밑 선: 캔버스 맨 아래에서 몇 px 위가 바닥인지(그 아래 = 바닥을 뚫는 자리). 파일 이름 ‘발밑N’ 으로 저장.</summary>
        int foot;
        /// <summary>캔버스 기준 = 가운데(이펙트용 그림). 파일 이름 ‘가운데’ 로 저장. 아니면 발밑(캐릭터) 기준.</summary>
        bool centerPivot;
        Button pivotBtn;
        IntegerField footField;
        List<Row> rows = new List<Row>();              // 아래 → 위
        List<Frame> frames = new List<Frame>();
        int fi, ri;                                     // 고른 프레임 · 레이어
        readonly List<Texture2D> frameTex = new List<Texture2D>();

        Frame F => frames[Mathf.Clamp(fi, 0, frames.Count - 1)];
        Row R => rows.Count == 0 ? null : rows[Mathf.Clamp(ri, 0, rows.Count - 1)];
        Cel CurCel => frames.Count == 0 || rows.Count == 0 ? null : F.Cels[Mathf.Clamp(ri, 0, rows.Count - 1)];
        float MsOf(int f) => frames[f].Dur * 1000f / fps;
        // 2026/11/30 : 작업실 미리보기가 실제 전투 화면일 때 쓰는 것
        /// <summary>지금 고른 프레임이 시작하는 시각(ms) — ‘캐릭터가 이 동작 고정’ 을 실제 플레이어에 입힐 때</summary>
        public float FrameStartMs { get { float ms = 0; for (int i = 0; i < fi && i < frames.Count; i++) ms += MsOf(i); return ms; } }
        /// <summary>숨겨 둔 킷 결투장에만 듣는 단추를 숨긴다(판정 보기 → 작업 오버레이 ‘판정 보기’ 를 쓴다)</summary>
        public void HideStageOnlyButtons()
        {
            if (pinBtn != null) pinBtn.tooltip = "실제 플레이어가 이 동작(고른 프레임)을 보여 줘요 · 연출 탭 순간 미리보기 중엔 그쪽이 우선";
        }

        // ───────── 도구 상태 ─────────
        Tool tool = Tool.Pen;
        int brush = 1;
        Button toneModeBtn, toneAmtBtn, toneHueBtn, toneSnapBtn;
        // 어니언 설정(기억함)
        int onionPrev = Mathf.Clamp(PlayerPrefs.GetInt("mori.editor.onionPrev", 1), 0, 3), onionNext = Mathf.Clamp(PlayerPrefs.GetInt("mori.editor.onionNext", 1), 0, 3);
        int onionStyle = Mathf.Clamp(PlayerPrefs.GetInt("mori.editor.onionStyle", 0), 0, 4), onionAlpha = Mathf.Clamp(PlayerPrefs.GetInt("mori.editor.onionAlpha", 70), 10, 100);
        bool onionOver = PlayerPrefs.GetInt("mori.editor.onionOver", 1) == 1;
        static readonly string[] ONION_STYLE = { "윤곽선", "실루엣", "단색 명암", "예전 합성", "명암 경계선" };
        static readonly int[] ONION_STYLE_ORDER = { 0, 4, 1, 2, 3 };   // 버튼 · 단축키로 넘기는 순서(윤곽선 → 명암 경계선 → 실루엣 → 단색 명암 → 예전 합성)
        const float SHADE_STEP = 0.06f;                                  // 명암 경계선: 옆 픽셀과 밝기가 이만큼(0 ~ 1) 넘게 다르면 선
        static readonly Color ONION_PREV = new Color(1f, 0.30f, 0.38f), ONION_NEXT = new Color(0.25f, 0.62f, 1f);   // 기본 색
        Color onionPrevCol = LoadCol("mori.editor.onionPrevCol", ONION_PREV), onionNextCol = LoadCol("mori.editor.onionNextCol", ONION_NEXT);
        VisualElement onionPrevSw, onionNextSw, onionPick;
        int onionPickSide;                  // 0 = 닫힘 · 1 = 이전 색 고르는 중 · 2 = 다음 색
        // 고르기 쉬운 진한 색(체크무늬 · 어두운 화면에서 잘 보이는 것)
        static readonly (string name, Color c)[] ONION_COLORS =
        {
            ("빨강", new Color(1f, 0.30f, 0.38f)), ("주황", new Color(1f, 0.55f, 0.15f)), ("노랑", new Color(1f, 0.88f, 0.2f)), ("연두", new Color(0.6f, 1f, 0.25f)),
            ("초록", new Color(0.2f, 0.85f, 0.45f)), ("청록", new Color(0.2f, 0.95f, 0.95f)), ("파랑", new Color(0.25f, 0.62f, 1f)), ("남보라", new Color(0.5f, 0.45f, 1f)),
            ("보라", new Color(0.8f, 0.4f, 1f)), ("분홍", new Color(1f, 0.4f, 0.8f)), ("흰색", Color.white),
        };

        static Color LoadCol(string key, Color def)
        {
            var hex = PlayerPrefs.GetString(key, "");
            return hex.Length > 0 && ColorUtility.TryParseHtmlString("#" + hex, out var c) ? c : def;
        }
        static readonly Color ONION_OLD_PREV = new Color(1f, 0.4f, 0.4f), ONION_OLD_NEXT = new Color(0.4f, 1f, 0.55f);   // 예전 합성(빨강 · 초록)
        IntegerField onionPrevField, onionAlphaField;
        Button onionStyleBtn, onionPosBtn, onionSoloPrevBtn, onionSoloNextBtn, onionHoldBtn;
        int onionSolo;                      // 0 = 둘 다 · 1 = 이전만 · 2 = 다음만
        // 어니언 보기 키(3 이전 · 4 다음 · 5 전부): 누르고 보기 = 누르는 동안만 보이고 떼면 원래대로 · 계속 보기 = 누를 때마다 켜고 끔(6 으로 바꿈)
        bool onionHold = PlayerPrefs.GetInt("mori.editor.onionHold", 1) == 1;
        KeyCode onionHoldKey = KeyCode.None;
        bool holdSavedOn; int holdSavedSolo;
        readonly List<Texture2D> silTex = new List<Texture2D>();       // 어니언용(윤곽선 · 실루엣 — 흰색, 색은 칠할 때 입힘)
        readonly List<bool> silStale = new List<bool>();
        byte[] silBuf = new byte[0];
        bool mirror, grid = PlayerPrefs.GetInt("mori.editor.grid", 1) == 1, onion = true, play, loop = true, spaceHeld, spaceUsed;
        float zoom = 8, playMs;
        // 작업 창 배경: 0 어두운 체크 · 1 밝은 체크 · 2 흰색 · 3 검정
        int bgMode = Mathf.Clamp(PlayerPrefs.GetInt("mori.editor.bg", 0), 0, 3);
        static readonly string[] BG = { "어두운 체크", "밝은 체크", "흰색", "검정" };
        Button gridBtn2, bgBtn;
        Vector2 pan;

        // ───────── 실행 취소 ─────────
        sealed class Snap
        {
            public List<Row> Rows;
            public List<(int dur, List<Cel> cels)> Frames;
            public int Fi, Ri;
            public Cel PxCel;
            public byte[][] Tiles;
            public List<(Cel cel, byte[][] tiles)> Many;     // 여러 칸을 한 번에(이동 · 정렬)
        }
        readonly List<Snap> undo = new List<Snap>(), redo = new List<Snap>();
        const int UNDO_MAX = 80;

        // ───────── 화면 ─────────
        readonly VisualElement view, canvasHost, checker, img, gridEl, overlay, toolCol, timeline, fileList, helpBox, rowProps;
        readonly List<VisualElement> onionEls = new List<VisualElement>();
        readonly Label title, status, info, timeInfo, brushL;
        readonly TextField keyField, rowName;
        readonly IntegerField durField, fpsField, wField, hField, rwField, rhField, rowOp, onionField;
        readonly Dictionary<Tool, Button> toolBtns = new Dictionary<Tool, Button>();
        readonly Button mirrorBtn, gridBtn, onionBtn, playBtn, loopBtn, pinBtn, clipBtn, visBtn, lockBtn;
        readonly ColorPanel colors;
        readonly VisualElement importList;
        IntegerField cellW, cellH;
        Button fitBtn, lockCanvasBtn, lockCanvasBtn2;
        // 캔버스 크기 잠금(기본 켬): 가져오기가 캔버스를 키우지 않음 · ‘바꾸기’ 도 막음. 맞추기: 0 그대로 · 1 알맞게(칸이 크면 줄임) · 2 꽉 차게(늘리기도)
        bool canvasLock = PlayerPrefs.GetInt("mori.editor.canvasLock", 1) == 1;
        int fitMode = Mathf.Clamp(PlayerPrefs.GetInt("mori.editor.fitMode", 1), 0, 2);
        static readonly string[] FIT = { "그대로", "알맞게", "꽉 차게" };
        Button alignBtn, alignBtn2;
        VisualElement selEl;
        static readonly string[] ALIGN = { "원본", "발밑", "몸통" };
        SpriteSheet.Align alignMode = SpriteSheet.Align.Body;

        readonly bool workshopMode;          // 작업실 안(true) · 따로 뜬 편집기(false)
        public SpriteEditor(VisualElement parent, bool full)
        {
            workshopMode = full;
            Root = new VisualElement { focusable = true };
            Root.AddToClassList("ae");
            Root.AddToClassList(full ? "ae--full" : "ae--dock");
            parent.Add(Root);
            Root.style.display = DisplayStyle.None;
            Root.RegisterCallback<KeyDownEvent>(OnKey, TrickleDown.TrickleDown);
            Root.RegisterCallback<KeyUpEvent>(OnKeyUp, TrickleDown.TrickleDown);
            // 누르면 키를 편집기로(단축키용) — 단, 글 입력 칸을 누른 거면 그 칸이 키를 받게 그대로 둠
            Root.RegisterCallback<PointerDownEvent>(e => { OnFocus?.Invoke(); if (!IsTypingEl(e.target as VisualElement)) Root.Focus(); }, TrickleDown.TrickleDown);
            // 방향키가 버튼 사이로 포커스를 옮기지 않게(옮기는 중 멈춤 방지)
            Root.RegisterCallback<NavigationMoveEvent>(e => { if (Open) e.StopImmediatePropagation(); }, TrickleDown.TrickleDown);
            // 스페이스 · Enter 가 포커스된 편집기 버튼(재생 등)을 누르지 않게 — 버튼은 마우스로만
            Root.RegisterCallback<NavigationSubmitEvent>(e => { if (Open) e.StopImmediatePropagation(); }, TrickleDown.TrickleDown);
            // 포커스가 편집기 밖(또는 아무 데도 없음)이어도 단축키가 먹게 — 화면 전체에서 듣는다
            Root.RegisterCallback<AttachToPanelEvent>(e => HookPanel(e.destinationPanel));
            Root.RegisterCallback<DetachFromPanelEvent>(_ => UnhookPanel());

            // ── 머리
            var hd = El(Root, "ae-hd");
            hd.AddToClassList("wb-bar");                        // 2026/11/30 : 작업실 머리 줄 — 미리보기 머리 줄과 같은 높이 · 간격(iOS 처럼 촘촘하고 고르게)
            title = Lbl(hd, full ? "작업실" : "도트 편집기", "ae-title");
            // 2026/11/30 UI 정리(시안 그대로): 메뉴(파일 · 편집 · 캔버스 · 보기) · 지금 그림 칩 · 저장 상태 · 오른쪽에 도움말 · 게임에 넣기 · 저장
            var mFile = Menu(hd, "파일");
            MenuItem(mFile, "열기 · 새로 만들기…", OpenFiles, "분류(플레이어 · 결투자 · 보스 연출 …) · 찾기 · 새 동작");
            MenuItem(mFile, "가져오기…", () => { ShowDlg(imDlg); BuildImports(); }, "import 폴더의 PNG · JPG · PSD 가져오기");
            MenuItem(mFile, "내보내기…", ToggleExport, "한 장짜리 스프라이트 시트(PNG + json) · 프레임별 PNG 로 내보내기 — PSD 저장과 따로");
            MenuItem(mFile, "게임에 넣기", GameExport, "캐릭터 동작은 메인 애니메이션 클립으로, 압축 패턴 그림은 고화질 그림 폴더로");
            MenuItem(mFile, "저장 폴더 열기", OpenSaveFolder, "Assets/MoriKit/Data~/Fight");
            var mEdit = Menu(hd, "편집");
            MenuItem(mEdit, "되돌리기 (Ctrl+Z)", Undo, "한 단계 되돌리기");
            MenuItem(mEdit, "다시하기 (Ctrl+Y)", Redo, "되돌린 것 다시");
            MenuItem(mEdit, "단축키 바꾸기…", ToggleKeys, "단축키 바꾸기 · 초기값 · 프리셋");
            var mCanvas = Menu(hd, "캔버스");
            MenuItem(mCanvas, "그림 설정…", () => ShowDlg(cvDlg), "캔버스 크기 · 발밑 선 · 기준점(발밑 · 가운데)");
            var mView = Menu(hd, "보기");
            gridBtn2 = MenuItem(mView, "격자 켬", ToggleGrid, "픽셀 격자 켜기 · 끄기(확대했을 때 보이는 칸 선)");
            bgBtn = MenuItem(mView, "배경: 어두운 체크", CycleBg, "작업 창 배경 바꾸기 — 어두운 체크 · 밝은 체크 · 흰색 · 검정");
            var sep = new VisualElement(); sep.AddToClassList("wb-sep"); hd.Add(sep);
            // 지금 그림 칩: 분류 › 이름 · 크기 · fps · 기준 ▾ (누르면 파일 열기)
            fileChip = Btn(hd, "", OpenFiles, "눌러서 다른 그림 열기 · 새로 만들기");
            fileChip.AddToClassList("wb-chip");
            saveState = Lbl(hd, "", "wb-state");
            var hdGap = new VisualElement(); hdGap.style.flexGrow = 1; hd.Add(hdGap);
            Btn(hd, "? 도움말", () => helpBox.style.display = helpBox.resolvedStyle.display == DisplayStyle.None ? DisplayStyle.Flex : DisplayStyle.None, "단축키 · 작업 순서");
            var ge = Btn(hd, "게임에 넣기", GameExport, "지금 그림을 게임에 넣기 — 캐릭터 동작은 메인 애니메이션 클립으로, 압축 패턴 그림은 고화질 그림 폴더로");
            ge.AddToClassList("wb-blue");
            Btn(hd, "저장", OpenSaveDlg, "작업 원본(PSD) 저장 — 창에서 미리 보고 저장 · 저장 폴더 열기(Ctrl+S = 창 없이 바로 저장)", "ae-btn--main");
            if (!full) Btn(hd, "닫기 (F3)", Hide, "닫기(자동 저장)");
            helpBox = El(Root, "ae-help");
            helpBox.style.display = DisplayStyle.None;
            foreach (var line in HELP) Lbl(helpBox, line, "ae-help-l");

            var body = El(Root, "ae-body");

            // ── 왼쪽 세로 도구
            var toolSv = new ScrollView(ScrollViewMode.Vertical) { verticalScrollerVisibility = ScrollerVisibility.Hidden, horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            toolSv.AddToClassList("ae-tools");
            body.Add(toolSv);
            toolCol = toolSv;                              // 도구가 많아 세로가 모자라면 휠로 내림
            foreach (var (t, n, tip) in new[] {
                (Tool.Pen, "펜", "펜 (B) · Alt 누른 채 클릭 = 스포이드 · S/D = 도구 위아래"), (Tool.Eraser, "지우개", "지우개 (E)"), (Tool.Picker, "스포이드", "스포이드 (I)"),
                (Tool.Fill, "채우기", "채우기 (G)"),
                (Tool.Blend, "톤 잇기", "톤 잇기 (Shift+B) · 두 톤의 경계를 문지르면 중간색(또는 디더)으로 이어 줌 — 흐리게가 아니라 또렷한 픽셀로 · 브러시 안에서 가장 많은 두 색을 알아서 찾음"),
                (Tool.LassoFill, "올가미 칠", "올가미 칠하기 (Shift+A) · 끌어서 그린 모양을 지금 색으로 채움 · Alt 누른 채 클릭 = 스포이드"),
                (Tool.LassoErase, "올가미 지움", "올가미 지우기 (Shift+E) · 끌어서 그린 모양 안을 지움"),
                (Tool.Line, "직선", "직선 (L)"), (Tool.Rect, "사각", "사각 (U) · Shift = 채운 사각"),
                (Tool.SelRect, "사각선택", "사각 선택 (R) · Shift = 더하기 · Alt = 빼기 · 그냥 누르면 해제"),
                (Tool.Lasso, "올가미", "올가미 (A) · 끌어서 그린 모양대로 선택"),
                (Tool.Poly, "꺾은선", "꺾은선 선택 (Q) · 누를 때마다 꼭짓점 · 처음 점 · 두 번 누르기 · Enter = 닫기 · Backspace = 점 하나 빼기"),
                (Tool.Hand, "손", "손 (H) · Space+드래그 · 오른쪽 드래그") })
            {
                var tt = t;
                toolBtns[t] = Btn(toolCol, n, () => SetTool(tt), tip, "ae-tool");
            }
            Btn(toolCol, "변형", BeginTransform, "자유 변형 (Ctrl+T) — 선택한 그림(없으면 고른 칸 전체) · 안 = 옮기기 · 모서리 = 크기(Shift = 자유) · 변 = 한쪽 · Alt = 가운데 기준 · Enter 확정 · Esc 취소", "ae-tool");
            Lbl(toolCol, "굵기", "ae-k");
            var br = El(toolCol, "ae-tool-pair");
            Btn(br, "−", () => { brush = Math.Max(1, brush - 1); Refresh(); }, "굵기 줄이기 (Z)");
            Btn(br, "+", () => { brush = Math.Min(16, brush + 1); Refresh(); }, "굵기 늘리기 (X)");
            brushL = Lbl(toolCol, "1px", "ae-k");
            // 톤 잇기 설정
            Lbl(toolCol, "톤 잇기", "ae-k");
            toneModeBtn = Btn(toolCol, "", () => { ToneMix.Mode = ToneMix.Mode + 1; ToneUi(); }, "중간색(계단) → 디더(점 섞기) → 명도 잇기(색은 그대로 · 밝기만 넓게)", "ae-tool");
            toneAmtBtn = Btn(toolCol, "", () =>
            {
                if (ToneMix.Mode == 0) ToneMix.Steps = ToneMix.Steps % 3 + 1;
                else if (ToneMix.Mode == 1) ToneMix.Dither = ToneMix.Dither == 25 ? 50 : ToneMix.Dither == 50 ? 75 : 25;
                else ToneMix.LumLevels = ToneMix.LumLevels >= 5 ? 3 : ToneMix.LumLevels + 1;
                ToneUi();
            }, "중간색 단계(1 · 2 · 3) · 디더 농도(25 · 50 · 75%) · 명도 단계(3 · 4 · 5)", "ae-tool");
            toneHueBtn = Btn(toolCol, "", () =>
            {
                if (ToneMix.Mode == 2) ToneMix.LumDither = !ToneMix.LumDither;
                else ToneMix.HueShift = ToneMix.HueShift > 0 ? 0 : 12;
                ToneUi();
            }, "중간색 · 디더: 색조 이동(어두운 쪽 차갑게 · 밝은 쪽 따뜻하게) / 명도 잇기: 단계 사이 4×4 점 섞기", "ae-tool");
            toneSnapBtn = Btn(toolCol, "", () =>
            {
                if (ToneMix.Mode == 2) ToneMix.LumChroma = !ToneMix.LumChroma;
                else ToneMix.Snap = !ToneMix.Snap;
                ToneUi();
            }, "중간색 · 디더: 팔레트에 맞추기 / 명도 잇기: 중간 톤 채도 살리기", "ae-tool");
            ToneUi();
            mirrorBtn = Btn(toolCol, "대칭", () => { mirror = !mirror; Refresh(); }, "좌우 대칭 (M)", "ae-tool");
            gridBtn = Btn(toolCol, "격자", ToggleGrid, "픽셀 격자 켜기 · 끄기", "ae-tool");
            pickPenBtn = Btn(toolCol, "찍고→펜", () => { pickToPen = !pickToPen; PlayerPrefs.SetInt("mori.editor.pickToPen", pickToPen ? 1 : 0); Refresh(); },
                "켜면: 스포이드로 색을 찍거나 색을 고르면 펜으로 바뀜 · 끄면(기본): 쓰던 도구 그대로", "ae-tool");
            var zm = El(toolCol, "ae-tool-pair");
            Btn(zm, "−", () => Zoom(-1, null), "축소 (Ctrl+− · 휠)");
            Btn(zm, "+", () => Zoom(1, null), "확대 (Ctrl+= · 휠)");
            Btn(toolCol, "맞춤", () => { FitZoom(); Layout(); }, "화면에 맞추기", "ae-tool");
            Btn(toolCol, "되돌리기", Undo, "Ctrl+Z", "ae-tool");
            Btn(toolCol, "다시", Redo, "Ctrl+Y · Ctrl+Shift+Z", "ae-tool");

            // ── 가운데: 캔버스 + 타임라인
            var main = El(body, "ae-main");
            view = El(main, "ae-view");
            view.RegisterCallback<WheelEvent>(e => { Zoom(e.delta.y < 0 ? 1 : -1, e.localMousePosition); e.StopPropagation(); });
            view.RegisterCallback<PointerDownEvent>(OnDown);
            view.RegisterCallback<PointerMoveEvent>(OnMove);
            view.RegisterCallback<PointerUpEvent>(OnUp);
            view.RegisterCallback<GeometryChangedEvent>(_ => { if (Open) Layout(); });
            canvasHost = new VisualElement { pickingMode = PickingMode.Ignore };
            canvasHost.style.position = Position.Absolute;
            view.Add(canvasHost);
            checker = Abs(canvasHost);
            checker.style.backgroundRepeat = new BackgroundRepeat(Repeat.Repeat, Repeat.Repeat);
            checker.style.backgroundSize = new BackgroundSize(new Length(128, LengthUnit.Pixel), new Length(128, LengthUnit.Pixel));
            checker.style.backgroundPositionX = new BackgroundPosition(BackgroundPositionKeyword.Left);
            checker.style.backgroundPositionY = new BackgroundPosition(BackgroundPositionKeyword.Top);
            ApplyBg();
            for (int i = 0; i < 6; i++) onionEls.Add(Abs(canvasHost));
            rigBackEl = Abs(canvasHost);
            img = Abs(canvasHost);
            rigFrontEl = Abs(canvasHost);
            foreach (var v in new[] { rigBackEl, rigFrontEl }) v.pickingMode = PickingMode.Ignore;      // 빈 칸 — 어니언을 그림 앞 · 뒤에 놓는 기준점
            ApplyOnionOrder();
            gridEl = Abs(canvasHost); gridEl.generateVisualContent += DrawGrid;
            selEl = Abs(canvasHost); selEl.generateVisualContent += DrawSel;
            overlay = Abs(canvasHost); overlay.generateVisualContent += DrawOverlay;
            foreach (var v in new[] { checker, img, gridEl, selEl, overlay }.Concat(onionEls)) v.pickingMode = PickingMode.Ignore;
            // 좌표 줄: 왼쪽 = 좌표 · 확대 …, 오른쪽 = 파일 알림(그림 칸 바깥 아래에 빨판상어처럼 붙은 꼬리표)
            infoRow = new VisualElement();
            infoRow.style.flexDirection = FlexDirection.Row; infoRow.style.alignItems = Align.FlexStart; infoRow.style.flexShrink = 0;
            main.Add(infoRow);
            view.style.marginBottom = 0;
            info = Lbl(infoRow, "", "ae-note");
            info.style.flexGrow = 1; info.style.flexShrink = 1; info.style.marginTop = 3; info.style.marginBottom = 2;
            BuildXfBar(main);

            // 타임라인 조작
            var pc = El(main, "ae-wrap");
            Btn(pc, "|◀", () => Go(0), "첫 프레임");
            Btn(pc, "◀", () => Go(fi - 1), "이전 프레임 ( , )");
            playBtn = Btn(pc, "▶ 재생", TogglePlay, "재생 · 정지 (Space)");
            Btn(pc, "▶", () => Go(fi + 1), "다음 프레임 ( . )");
            Btn(pc, "▶|", () => Go(frames.Count - 1), "마지막 프레임");
            loopBtn = Btn(pc, "반복", () => { loop = !loop; once = !loop; dirty = true; PushLive(); Refresh(); }, "반복 재생 / 한 번만(마지막에서 멈춤) — 게임에도 그대로");
            Lbl(pc, "길이", "ae-k");
            durField = Int(pc, 6);
            durField.tooltip = "이 프레임 길이(프레임 수)";
            durField.RegisterValueChangedCallback(e => { int v = e.newValue; SetDur(_ => v); });          // 고른 프레임 모두
            Lbl(pc, "f", "ae-k");
            Lbl(pc, "기준", "ae-k");
            fpsField = Int(pc, 60);
            fpsField.tooltip = "기준 fps — 1f 의 길이(60 = 1f ≈ 17ms)";
            fpsField.RegisterValueChangedCallback(e => { fps = Mathf.Clamp(e.newValue, 1, 240); dirty = true; PushLive(); RefreshTime(); RebuildTimeline(); });
            Lbl(pc, "fps", "ae-k");
            timeInfo = Lbl(pc, "", "ae-time");

            var fc = El(main, "ae-wrap");
            Lbl(fc, "프레임", "ae-k");
            Btn(fc, "+ 프레임", () => AddFrame(frames.Count - 1, false), "끝에 빈 프레임 추가");
            Btn(fc, "삽입", () => AddFrame(fi, false), "지금 프레임 뒤에 빈 프레임");
            Btn(fc, "복제", DupFrames, "고른 프레임을 복사해 뒤에");
            Btn(fc, "삭제", DelFrame, "고른 프레임 지우기");
            Btn(fc, "◀ 옮김", () => MoveFrame(-1), "고른 프레임을 앞으로");
            Btn(fc, "옮김 ▶", () => MoveFrame(1), "고른 프레임을 뒤로");
            Lbl(fc, "셀", "ae-k");
            Btn(fc, "새 그림", CelNew, "이 칸을 빈 새 그림으로(유지 연결 끊고 비움)");
            Btn(fc, "앞 그림 유지", CelHold, "앞 프레임 그림을 이어 씀(―) — 고치면 이어진 프레임 모두 바뀜");
            Btn(fc, "연결 끊기", CelUnlink, "이어 쓰던 그림을 이 프레임만의 복사본으로");
            Btn(fc, "비우기", CelClear, "이 칸 비우기");

            var lc = El(main, "ae-wrap");
            Lbl(lc, "레이어", "ae-k");
            Btn(lc, "+ 레이어", AddRow, "고른 레이어 위에 새 레이어(모든 프레임)");
            Btn(lc, "삭제", DelRow, "고른 레이어 지우기(모든 프레임) — 여러 개는 타임라인에서 Ctrl · Shift+누르기");
            Btn(lc, "▲", () => MoveRow(1), "위로(앞으로)");
            Btn(lc, "▼", () => MoveRow(-1), "아래로(뒤로)");
            Btn(lc, "모든 프레임 같은 그림", CelShareAll, "이 레이어를 모든 프레임에서 지금 그림으로(그림자 · 고정 부위)");
            Btn(lc, "레이어 → 프레임 나누기", SplitLayersToFrames, "프레임이 하나일 때: 레이어 하나하나를 프레임으로");
            alignBtn2 = Btn(lc, "몸통 정렬", AlignLayer, "이 레이어의 모든 프레임을 자동 정렬(지금 프레임 기준) — 방식(발밑 · 몸통)은 가져오기 칸의 ‘정렬:’ 버튼으로 고름 · 되돌리기 가능");
            // 어니언(이전 · 다음 프레임 비쳐 보기) — 이전 = 빨강 · 다음 = 파랑, 멀수록 옅게
            var oc = El(main, "ae-wrap");
            Lbl(oc, "어니언", "ae-k");
            onionBtn = Btn(oc, "켬", () => { onion = !onion; OnionChanged(); }, "이전 프레임(빨강) · 다음 프레임(파랑) 비쳐 보기");
            onionPrevSw = Swatch(oc, 1); Lbl(oc, "이전", "ae-k"); onionPrevField = Int(oc, onionPrev);
            onionPrevField.tooltip = "이전 프레임 몇 장(0 ~ 3) — 빨강";
            onionPrevField.RegisterValueChangedCallback(e => { onionPrev = Mathf.Clamp(e.newValue, 0, 3); OnionChanged(); });
            onionNextSw = Swatch(oc, 2); Lbl(oc, "다음", "ae-k"); onionField = Int(oc, onionNext);
            onionField.tooltip = "다음 프레임 몇 장(0 ~ 3) — 파랑";
            onionField.RegisterValueChangedCallback(e => { onionNext = Mathf.Clamp(e.newValue, 0, 3); OnionChanged(); });
            onionStyleBtn = Btn(oc, "윤곽선", NextOnionStyle,
                "보기 방식 — 윤곽선(테두리만 · 지금 그림을 거의 안 가림) · 명암 경계선(테두리 + 밝고 어두운 면이 나뉘는 곳의 선) · 실루엣(한 색으로 채움) · 단색 명암(원래 색 대신 빨강 · 파랑 한 색의 밝고 어두움 — 형태 · 명암은 보이고 지금 그림과 안 섞임) · 예전 합성(원래 색에 빨강 · 초록, 지금 그림 아래 — 처음 고르면 ‘아래에’ 로)");
            onionSoloPrevBtn = Btn(oc, "이전만", () => { onionSolo = onionSolo == 1 ? 0 : 1; OnionChanged(); }, "이전 프레임(빨강)만 보기 — 다시 누르면 둘 다");
            onionSoloNextBtn = Btn(oc, "다음만", () => { onionSolo = onionSolo == 2 ? 0 : 2; OnionChanged(); }, "다음 프레임(파랑)만 보기 — 다시 누르면 둘 다");
            onionHoldBtn = Btn(oc, "누르고 보기", ToggleOnionHold,
                "어니언 보기 키(기본 3 이전 · 4 다음 · 5 전부)의 방식 — 누르고 보기 = 누르는 동안만 보이고 떼면 원래대로 · 계속 보기 = 누를 때마다 켜고 끔. 단축키 기본 6");
            onionPosBtn = Btn(oc, "위에", () => { onionOver = !onionOver; OnionChanged(); }, "위에 = 지금 그림 위에 겹쳐(칠해도 안 가려짐) · 아래에 = 지금 그림 밑에 깔림");
            Lbl(oc, "진하기 %", "ae-k"); onionAlphaField = Int(oc, onionAlpha);
            onionAlphaField.tooltip = "가장 가까운 프레임의 진하기(10 ~ 100) — 멀수록 옅어져요";
            onionAlphaField.RegisterValueChangedCallback(e => { onionAlpha = Mathf.Clamp(e.newValue, 10, 100); OnionChanged(); });
            // 색 고르기 줄(색 견본을 누르면 열림)
            onionPick = El(main, "ae-wrap");
            onionPick.style.display = DisplayStyle.None;
            BuildOnionPick();

            tlScroll = new ScrollView(ScrollViewMode.VerticalAndHorizontal)
            {
                horizontalScrollerVisibility = ScrollerVisibility.Auto,
                verticalScrollerVisibility = ScrollerVisibility.Auto,
            };
            tlScroll.AddToClassList("ae-tl-sv");
            main.Add(tlScroll);
            timeline = new VisualElement();
            timeline.AddToClassList("ae-tl");
            tlScroll.Add(timeline);
            HookTimelinePan();

            // 2026/11/30 : ‘캐릭터가 이 동작 고정’ 등은 레이어 · 프레임 칸 오른쪽 위 구석에 얹음(줄 하나 차지하지 않게)
            //   타임라인 오른쪽에 빈자리를 두어, 프레임이 많아도 옆으로 굴리면 단추 밑에서 빠져나옴
            tlBox = new VisualElement();
            tlBox.style.flexShrink = 0;
            main.Insert(main.IndexOf(tlScroll), tlBox);
            tlBox.Add(tlScroll);
            var opt = El(tlBox, "ae-row");          // 아래에서 레이어 속성 줄 오른쪽 끝(타임라인 칸 바깥 위 · 오른쪽)으로 옮김
            opt.style.marginBottom = 0;
            pinBtn = Btn(opt, "캐릭터가 이 동작 고정", () => { Pin = !Pin; Refresh(); }, "결투 · 미리보기 캐릭터가 이 동작을 계속 재생");

            // ── 색: 떠 있는 ‘컬러’ 창(2026/11/30) — 어디든 옮기고 접을 수 있음. 작업실에선 오른쪽 아래가 처음 자리(FloatColorsIn)
            //    옆 칸이 없어진 만큼 그림 칸이 넓어진다(높은 해상도 그림용)
            BuildColorWindow();
            colors = new ColorPanel(colorBody);
            // 색을 바꾸면 펜으로 — ‘찍고→펜’ 을 켰을 때만(기본 끔: 고른 도구 그대로)
            ToneUi();                                   // 색 패널이 생긴 뒤 색 계단 색조 이동을 맞춤
            colors.Changed += () => { if (pickToPen && (tool == Tool.Eraser || tool == Tool.Picker || tool == Tool.Hand || tool == Tool.LassoErase || IsSelTool(tool))) SetTool(Tool.Pen); };

            // 2026/11/30 UI 정리(클립 스튜디오처럼): 레이어 속성은 타임라인 바로 위 한 줄(레이어 팔레트 머리)
            rowProps = new VisualElement(); rowProps.AddToClassList("ae-wrap"); main.Insert(main.IndexOf(tlBox), rowProps);
            PackControlRows(main);
            Lbl(rowProps, "레이어", "ae-k");
            // 한 줄에 바로 늘어놓음(안쪽 묶음 없이) — 묶음이 접히며 아래가 타임라인에 가려지던 것 고침
            var rn = rowProps;
            rowName = new TextField(); rowName.AddToClassList("ae-text"); rn.Add(rowName);
            rowName.style.flexGrow = 0; rowName.style.width = 96; rowName.style.minWidth = 60;
            rowName.RegisterCallback<FocusOutEvent>(_ => { if (R != null && !readOnly && rowName.value != R.Name && rowName.value.Trim().Length > 0) { SnapStruct(); R.Name = UniqueRowName(rowName.value.Trim(), R); rowName.SetValueWithoutNotify(R.Name); dirty = true; RebuildTimeline(); } });
            var rp = rowProps;
            visBtn = Btn(rp, "보임", () => { if (R == null) return; bool v = !R.Visible; RowProp(r => r.Visible = v); }, "보이기 · 숨기기(고른 레이어 모두)");
            lockBtn = Btn(rp, "잠금", () => { if (R == null) return; bool v = !R.Locked; RowProp(r => r.Locked = v); }, "잠그면 그려지지 않음(고른 레이어 모두)");
            clipBtn = Btn(rp, "클리핑", () => { if (R == null) return; bool v = !R.Clip; RowProp(r => r.Clip = v); }, "아래 레이어에 클리핑(고른 레이어 모두)");
            Lbl(rp, "불투명도", "ae-k");
            rowOp = Int(rp, 100);
            rowOp.RegisterValueChangedCallback(e => { if (R == null || readOnly) return; double v = Mathf.Clamp(e.newValue, 0, 100) / 100.0; RowProp(r => r.Opacity = v); });
            Lbl(rp, "%", "ae-k");
            // 레이어 통째 복사 · 끼워 넣기(오른쪽 칸 — 가운데 버튼 줄이 늘어나 화면이 눌리지 않게 여기에)
            var lcp = rowProps;
            Btn(lcp, "레이어 복사", CopyLayers, "고른 레이어들을 모든 프레임 그림까지 통째로 복사(Ctrl+Alt+C) — 여러 개는 타임라인 레이어 이름을 Ctrl · Shift+누르기");
            Btn(lcp, "레이어 붙여넣기", PasteLayers, "복사한 레이어들을 지금 레이어 위에 끼워 넣기(Ctrl+Alt+V) — 다른 동작에도. 프레임이 모자라면 보탬 · 이어 쓰던 칸도 그대로");
            // ‘캐릭터가 이 동작 고정’ 등: 타임라인 칸 바깥, 바로 위 줄의 오른쪽 끝(따로 줄을 차지하지 않게)
            rowProps.style.flexGrow = 1;
            rowProps.style.alignSelf = Align.Stretch;
            rowProps.style.alignContent = Align.FlexEnd;
            rowProps.Add(opt);
            rowProps.style.marginBottom = 0;
            opt.style.marginLeft = StyleKeyword.Auto;
            opt.style.alignSelf = Align.FlexEnd;
            // 타임라인 칸 위 테두리에 빨판상어처럼 붙은 꼬리표 모양(아래 테두리 · 아래 모서리 없음)
            foreach (var b in opt.Children())
            {
                var bs = b.style;
                bs.marginBottom = 0;
                bs.borderBottomWidth = 0;
                bs.borderBottomLeftRadius = bs.borderBottomRightRadius = 0;
                bs.borderTopLeftRadius = bs.borderTopRightRadius = 6;
            }


            // ── 파일 열기 창(2026/11/30 — 시안 FileOpen 그대로): 머리 줄(제목 · 찾기 · 가져오기 · 폴더 열기 · 닫기)
            //    · 왼쪽 분류(개수) · 오른쪽 미리 그림 카드(마우스를 올리면 재생) · 아래 새 동작 줄
            fdDlg = El(Root, "ae-dlg");
            fdDlg.style.display = DisplayStyle.None;
            fdDlg.RegisterCallback<PointerDownEvent>(e => { if (e.target == fdDlg) fdDlg.style.display = DisplayStyle.None; });
            fdCard = El(fdDlg, "fd-card");
            // 펼침 목록은 바깥을 누르면 닫힘
            fdCard.RegisterCallback<PointerDownEvent>(e =>
            {
                if (fdPop == null) return;
                if (e.target is VisualElement fdT && (fdT == fdPop || fdPop.Contains(fdT))) return;
                if (e.target is VisualElement fdT2 && fdPop.userData is VisualElement fdAn && (fdT2 == fdAn || fdAn.Contains(fdT2))) return;   // 펼친 단추를 다시 누르면 그 단추가 닫음
                FdPopClose();
            }, TrickleDown.TrickleDown);
            var fhd = El(fdCard, "fd-hd");
            Lbl(fhd, "파일 열기", "fd-title");
            searchField = new TextField { value = "" };
            searchField.AddToClassList("ae-text"); searchField.AddToClassList("fd-search");
            searchField.textEdition.placeholder = "이름으로 찾기 (예: attack, compress)";
            searchField.tooltip = "이름으로 찾기(예: attack · compress) — 비우면 분류별로";
            searchField.RegisterValueChangedCallback(_ => BuildFiles());
            fhd.Add(searchField);
            Btn(fhd, "가져오기…", () => { ShowDlg(imDlg); BuildImports(); }, "import 폴더의 PNG · JPG · PSD 가져오기");
            Btn(fhd, "폴더 열기", OpenSaveFolder, "저장 폴더 열기(Assets/MoriKit/Data~/Fight)");
            Btn(fhd, "×", () => fdDlg.style.display = DisplayStyle.None, "닫기 · 창 바깥을 눌러도 닫혀요", "fd-x");
            var fbody = El(fdCard, "fd-body");
            catCol = El(fbody, "fd-side");
            var fmain = El(fbody, "fd-main");
            var fscroll = new ScrollView(ScrollViewMode.Vertical);
            fscroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            fscroll.AddToClassList("fd-scroll");
            fmain.Add(fscroll);
            fileList = El(fscroll, "fd-list");
            // 새 동작: 분류 ▾ · 이름 · 크기 ▾ → 만들고 열기(이미 있으면 그냥 열기)
            var nk = El(fmain, "fd-new");
            Lbl(nk, "+ 새 동작", "fd-new-t");
            Lbl(nk, "분류", "fd-k");
            newCatBtn = Btn(nk, "", null, "새 동작의 분류(이름 앞에 붙는 말)", "fd-dd");
            newCatBtn.clicked += () => FdPopOpen(newCatBtn, NEW_CATS.Select(c => (c.name, c.pfx == newPfx, (Action)(() => { newPfx = c.pfx; FdNewUi(); }))).ToList());
            Lbl(nk, "이름", "fd-k");
            newName = new TextField { value = "slash" };
            newName.AddToClassList("ae-text");
            newName.tooltip = "영문 · 숫자 · - 권장(예: slash · uppercut) — 띄어쓰기는 - 로 바뀌어요. Enter = 만들고 열기";
            newName.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) FdCreate(); });
            nk.Add(newName);
            Lbl(nk, "크기", "fd-k");
            newSizeBtn = Btn(nk, "", null, $"새 그림 크기(최대 {MAX})", "fd-dd");
            newSizeBtn.clicked += () => FdPopOpen(newSizeBtn, NEW_SIZES.Select(s => (s.name, s.w == newW && s.h == newH && !newCustomSize, (Action)(() => { newCustomSize = false; newW = s.w; newH = s.h; FdNewUi(); })))
                .Concat(new[] { ("직접 적기", newCustomSize, (Action)(() => { newCustomSize = true; FdNewUi(); })) }).ToList());
            wField = Int(nk, 64); newX = Lbl(nk, "×", "fd-k"); hField = Int(nk, 64);
            El(nk, "fd-gap");
            Btn(nk, "만들고 열기", FdCreate, "이 이름으로 열기 — 파일이 없으면 고른 크기의 새 그림(목록에 없는 이름은 ‘내 동작’ 에 추가)", "ae-btn--main");
            // 지금 연 동작 이름(숨김 — 가져오기 · 내부용)
            keyField = new TextField { value = "hero-idle" };
            keyField.style.display = DisplayStyle.None;
            nk.Add(keyField);
            fileList.schedule.Execute(TickThumbs).Every(70);
            FdNewUi();

            // ── 그림 설정: 창으로(캔버스 ▸ 그림 설정) — 캔버스 크기 · 발밑 선 · 기준점
            cvDlg = Dlg("그림 설정 — 캔버스 · 발밑 선 · 기준점", 620, out var cvCard);
            Sec(cvCard, "캔버스", "캔버스만 = 그림 크기 그대로 판만 넓히거나 자름(아래 가운데 = 발 기준) · 그림째 = 그림도 같이 늘이거나 줄임");
            var cs = El(cvCard, "ae-row");
            rwField = Int(cs, 64); Lbl(cs, "×", "ae-k"); rhField = Int(cs, 64);
            lockCanvasBtn2 = Btn(cs, "잠금", ToggleCanvasLock, "캔버스 크기 잠금 켜기 · 끄기");
            var cs2 = El(cvCard, "ae-wrap");
            Btn(cs2, "캔버스만 바꾸기", () => { if (CanvasLocked()) return; int w = rwField.value, h = rhField.value; AskCanvas($"캔버스만 {W}×{H} → {w}×{h}", () => Resize(w, h)); },
                "그림은 그대로 두고 판 크기만(넓히면 빈칸 · 줄이면 잘림) — 아래 가운데(발) 기준 · 잠금을 끈 뒤");
            Btn(cs2, "그림째 늘이기 · 줄이기", () => { if (CanvasLocked()) return; int w = rwField.value, h = rhField.value; AskCanvas($"그림째 {W}×{H} → {w}×{h}", () => ScaleCanvas(w, h)); },
                "그림을 새 크기에 맞게 같이 늘이거나 줄임(도트 그대로 — 가장 가까운 점) · 잠금을 끈 뒤");
            Btn(cs2, "½", () => { if (CanvasLocked()) return; int w = Math.Max(1, W / 2), h = Math.Max(1, H / 2); AskCanvas($"그림째 {W}×{H} → {w}×{h}", () => ScaleCanvas(w, h)); }, "그림째 반으로(예: 256 → 128)");
            Btn(cs2, "¼", () => { if (CanvasLocked()) return; int w = Math.Max(1, W / 4), h = Math.Max(1, H / 4); AskCanvas($"그림째 {W}×{H} → {w}×{h}", () => ScaleCanvas(w, h)); }, "그림째 4분의 1로(예: 256 → 64)");
            Btn(cs2, "×2", () => { if (CanvasLocked()) return; int w = W * 2, h = H * 2; AskCanvas($"그림째 {W}×{H} → {w}×{h}", () => ScaleCanvas(w, h)); }, "그림째 두 배로");

            Sec(cvCard, "발밑 선", "발이 닿는 바닥 줄(캔버스 맨 아래에서 px). 그 아래 = 바닥을 뚫고 나가는 자리(참격 등) — 결투 · MFS 내보내기도 이 선을 바닥에 맞춤");
            var fr = El(cvCard, "ae-row");
            Lbl(fr, "아래에서", "ae-k");
            footField = Int(fr, 0);
            footField.tooltip = "0 = 캔버스 맨 아래가 바닥(예전과 같음)";
            footField.RegisterValueChangedCallback(e => SetFoot(e.newValue));
            Lbl(fr, "px", "ae-k");
            var fr2 = El(cvCard, "ae-wrap");
            Btn(fr2, "아래로 +16", () => ExtendDownAsk(16), "캔버스를 아래로만 16px 늘리고 발밑 선도 16 올림 — 캐릭터는 제자리, 밑에 빈 공간");
            Btn(fr2, "아래로 +32", () => ExtendDownAsk(32), "캔버스를 아래로만 32px 늘리고 발밑 선도 32 올림");
            Btn(fr2, "캐릭터 전체에 맞추기", ApplyFootAll, "같은 캐릭터(hero- 또는 foe-)의 모든 그림 파일을 이 발밑 선으로(파일 이름만 바뀜 — 상태가 바뀔 때 발이 흔들리지 않게)");
            // 캔버스 기준점: 발밑(캐릭터 — 기본) · 가운데(이펙트용 — 폭발 · 참격 · 섬광처럼 한 점에서 퍼지는 그림)
            Sec(cvCard, "캔버스 기준", "이 그림의 기준점. 발밑 = 캐릭터(캔버스 아래 가운데 · 발밑 선) · 가운데 = 이펙트용(캔버스 정가운데). 이펙트 카드에 넣으면 기준이 자동으로 맞춰지고, MFS 내보내기 피벗도 같아요.");
            var pv = El(cvCard, "ae-wrap");
            pivotBtn = Btn(pv, "기준: 발밑(캐릭터)", TogglePivot, "누를 때마다 발밑(캐릭터) ↔ 가운데(이펙트용) — 파일 이름에 ‘가운데’ 로 저장");


            // ── 가져오기: 창으로(파일 ▸ 가져오기)
            imDlg = Dlg("가져오기", 680, out var imCard);
            // ── 가져오기: Fight/import 폴더의 PNG · JPG · PSD
            Sec(imCard, "가져오기", "import 폴더에 그림(PNG · JPG · PSD)을 넣고 ‘가져오기…’ — 창에서 넣는 방식 · 칸 · 맞추기 · 정렬을 고르고 미리 보며 가져와요");
            var ib = El(imCard, "ae-wrap");
            Btn(ib, "폴더 열기", () => { Directory.CreateDirectory(ImportDir); Application.OpenURL("file:///" + ImportDir.Replace('\\', '/')); BuildImports(); }, "탐색기에서 import 폴더 열기 — 여기에 파일을 넣으세요");
            Btn(ib, "새로 고침", BuildImports, "목록 다시 읽기");
            hiddenBtn = Btn(ib, "뺀 것 보기", () => { showHidden = !showHidden; BuildImports(); }, "목록에서 뺀 파일도 보기(다시 넣기)");
#if UNITY_EDITOR
            Btn(ib, "파일 고르기…", PickFile, "다른 곳의 파일을 골라 import 폴더로 복사(에디터에서만)");
#endif
            var isv = new ScrollView(ScrollViewMode.Vertical); isv.style.maxHeight = 520; imCard.Add(isv);
            importList = El(isv, "ae-col");
            BuildImportDialog();
            BuildExportDialog();
            BuildSaveDialog();

            // 2026/11/30 : 파일 · 프레임 · 레이어 · 크기 알림은 그림 칸 오른쪽 아래 구석에 얹음(줄 하나 차지하지 않게)
            // 2026/11/30 : 파일 · 프레임 · 레이어 · 크기 알림은 도트 편집기 바깥 테두리 쪽 맨 아래 · 오른쪽 정렬(한 줄)
            status = Lbl(infoRow, "", "ae-status");
            {
                var ss = status.style;
                ss.flexShrink = 1; ss.maxWidth = Length.Percent(70);
                ss.marginTop = 0; ss.marginLeft = 8; ss.marginRight = 6; ss.minHeight = 0;
                ss.paddingLeft = ss.paddingRight = 8; ss.paddingTop = 2; ss.paddingBottom = 3;
                ss.backgroundColor = new Color(0.039f, 0.043f, 0.063f);     // 그림 칸과 같은 바탕 — 이어 붙은 꼬리표
                ss.borderBottomLeftRadius = ss.borderBottomRightRadius = 6;
                ss.whiteSpace = WhiteSpace.NoWrap; ss.overflow = Overflow.Hidden; ss.textOverflow = TextOverflow.Ellipsis;
                ss.unityTextAlign = TextAnchor.MiddleRight;
            }
            LoadKeys();
        }

        static readonly string[] HELP =
        {
            "■ 순서: 오른쪽 ‘파일’ 에서 상태(hero-idle …)를 고름 → 가운데에 그림 → 아래 타임라인에서 프레임 추가 · 길이(f) → ▶ 재생 → Ctrl+S 저장",
            "■ 타임라인: 가로 = 프레임, 세로 = 레이어(헤어 · 몸통 · 무기 …). 칸을 누르면 그 프레임 · 레이어로 가서 그 칸에 그려요.",
            "   ● = 이 프레임의 그림 · ― = 앞 그림 유지(이어 씀, 고치면 함께 바뀜) · 빈 칸 = 그림 없음(그리면 새로 생김)",
            "■ 아래는 처음 단축키예요 — 머리의 ‘단축키’ 에서 모두 바꿀 수 있어요(초기값 · 프리셋 저장 · 불러오기).",
            "■ Ctrl+클릭 = 그 자리에 그려진 맨 위 레이어로 이동",
            "■ 도구: S 아래 · D 위로 도구 바꾸기 · 펜 B · 지우개 E · 스포이드 I(그리면서 Alt 누른 채 클릭) · 채우기 G · 직선 L · 사각 U(Shift = 채움) · 손 H(Space+드래그 · 오른쪽 드래그)",
            "   굵기 Z − · X + · F = 색을 검정으로 · 대칭 M · 확대 휠 · Ctrl+= / Ctrl+− · 메인/서브 색 바꾸기는 색 패널 ⇄",
            "■ 프레임: , 이전 · . 다음 · ↑↓ 레이어 고르기 · Space 재생 · 되돌리기 Ctrl+Z · 다시 Ctrl+Y · 저장 Ctrl+S",
            "■ 시트 가져오기: ‘자동 나눠 프레임’ = 칸 수를 스스로 찾아 등분(빈 줄 또는 잔상이 옅어지는 골짜기 · 443.5 같은 칸도 정확히). 발끝처럼 조금 넘친 건 원래 컷에, 잔상처럼 크게 이어진 건 칸 경계로. ‘정렬:’ = 원본 · 발밑 · 몸통.",
            "■ 캔버스 잠금(기본 켬): 가져와도 캔버스 크기가 안 바뀜. ‘맞추기:’ 그대로 · 알맞게(칸이 캔버스보다 크면 줄임 — 512 칸 → 512 캔버스 = 1:1) · 꽉 차게. 잠금을 끄면 넘치는 그림에 맞춰 캔버스를 키움.",
            "■ 여러 개 고르기: 타임라인의 프레임 번호 · 레이어 이름을 Ctrl+누르기(더하기/빼기) · Shift+누르기(범위). 칸을 Ctrl/Shift+누르면 같은 레이어에서 프레임 여러 개. 길이 · 삭제 · 복제 · 옮김 · 칸 버튼 · 레이어 속성이 고른 것 전부에.",
            "■ 단축키: 머리의 ‘단축키’ 에서 편집기의 모든 동작(도구 · 선택 · 프레임 · 칸 · 레이어 · 보기)을 바꿀 수 있어요. 가져오기 목록의 ✕ = 목록에서 빼기(파일은 그대로).",
            "■ 선택: 사각선택(R) · 올가미(A) · 꺾은선(Q, 점 찍고 처음 점 · 두 번 누르기 · Enter 로 닫기). Shift = 더하기 · Alt = 빼기 · Ctrl+A 전체 · Ctrl+D 해제 · Ctrl+Shift+I 반전 · Delete 지우기. 선택 안에만 칠해져요.",
            "■ 복사 · 붙여넣기: Ctrl+C(고른 영역, 없으면 칸 전체) · Ctrl+X 잘라내기 · Ctrl+V 지금 레이어에 · Ctrl+Shift+V 새 레이어에. 붙인 그림은 바로 변형 상태 — 끌어서 맞추고 Enter. 다른 레이어 · 프레임 · 동작으로도.",
            "■ 레이어 통째로: 타임라인 레이어 이름을 Ctrl+누르기(하나씩) · Shift+누르기(범위)로 여럿 고르고 Ctrl+Alt+C → 다른 동작을 열고 Ctrl+Alt+V. 모든 프레임 그림 · 이어 쓰는 칸 · 레이어 속성까지 그대로.",
            "■ 자유 변형(Ctrl+T): 선택한 그림(없으면 고른 칸 전부). 상자 안 = 옮기기 · 모서리 = 크기(비율 유지, Shift = 자유) · 변 = 한쪽만 · Alt = 가운데 기준 · 반대편 너머로 끌면 뒤집기 · 방향키(Shift = 10px). 아래 칸에서 % 입력 · 또렷하게/부드럽게. Enter · Ctrl+T 확정 · Esc 취소.",
            "■ 레이어 이름: 타임라인의 이름을 두 번 누르면 바꾸기(Enter 확정 · Esc 취소). 저장 폴더: 머리의 ‘저장 폴더’.",
            "■ 캔버스는 최대 4096×4096(4K) — ‘파일’ 아래 크기 버튼(64 … FHD · 4K). 1배보다 작게 보려면 휠 · Ctrl+−(50% · 25% …).",
            "■ 길이는 프레임 단위(기준 60fps → 1f ≈ 17ms). 파일의 폴더 이름 ‘03 · 3f’ — 포토샵에서 ‘100ms’ 로 적어도 읽혀요.",
        };

        // ───────── UI 도우미 ─────────
        static VisualElement El(VisualElement p, string cls) { var v = new VisualElement(); v.AddToClassList(cls); p.Add(v); return v; }
        static Label Lbl(VisualElement p, string t, string cls) { var l = new Label(t); l.AddToClassList(cls); p.Add(l); return l; }
        static Button Btn(VisualElement p, string t, Action a, string tip = null, string extra = null)
        {
            var b = new Button(a) { text = t };
            if (tip != null) b.tooltip = tip;
            b.AddToClassList("ae-btn");
            if (extra != null) b.AddToClassList(extra);
            p.Add(b);
            return b;
        }
        static IntegerField Int(VisualElement p, int v) { var f = new IntegerField { value = v }; f.AddToClassList("ae-int"); p.Add(f); return f; }
        static VisualElement Abs(VisualElement p)
        {
            var v = new VisualElement();
            v.style.position = Position.Absolute;
            v.style.left = 0; v.style.top = 0; v.style.right = 0; v.style.bottom = 0;
            p.Add(v);
            return v;
        }
        static void Sec(VisualElement p, string t, string d) { Lbl(p, t, "ae-sec"); if (d != null) Lbl(p, d, "ae-note"); }
        void Say(string s) { status.text = s; }

        /// <summary>2026/11/30 : 게임에 넣기 — 그림 종류에 따라 알맞은 곳으로 (저장 안 한 것도 화면 그대로)</summary>
        void GameExport()
        {
            if (xf != null) CommitTransform();
            if (dirty) Save();
            try { Say(BossArtExport.IsSweepKey(key) ? BossArtExport.Export(BossArtExport.SweepFps) : MainClipExport.Export()); }
            catch (Exception e) { Say("게임에 넣기 실패: " + e.Message); }
        }

        // ───────── 열기 · 닫기 ─────────
        public void Show()
        {
            Open = true;
            Root.style.display = DisplayStyle.Flex;
            Root.BringToFront();
            BuildFiles();
            BuildImports();
            if (key == null) OpenKey("hero-idle");
            else { PushLive(); Refresh(); }
            Root.Focus();
        }

        public void Hide()
        {
            if (dirty) Save();
            play = false;
            Open = false;
            Root.style.display = DisplayStyle.None;
            ArtLib.ClearLive(key);
            OnClosed?.Invoke();
        }

        public void Toggle() { if (Open) Hide(); else Show(); }

        /// <summary>지금 글 입력 칸(이름 · 숫자 · 검색 등 어디든)에 키가 가 있는지 — 그동안 단축키는 전부 쉼.</summary>
        public bool TextFocus => IsTypingEl(Root.focusController?.focusedElement as VisualElement);

        /// <summary>글을 적는 칸(또는 그 안쪽)인지: TextField · 숫자 칸 · 모든 글 입력 칸(unity-base-text-field).</summary>
        public static bool IsTypingEl(VisualElement v)
        {
            for (var x = v; x != null; x = x.parent)
            {
                if (x is TextField || x is IntegerField || x is FloatField || x is DoubleField || x is LongField) return true;
                if (x.ClassListContains("unity-base-text-field") || x.ClassListContains("unity-text-input") || x.ClassListContains("unity-base-text-field__input")) return true;
            }
            return false;
        }

        // ───────── 자유 프리셋(Fight/custom-states.txt — 한 줄에 하나) ─────────
        static string CustomPath => Path.Combine(ArtLib.Dir, "custom-states.txt");

        // ───────── 파일 창 (2026/11/30 UI 정리 — 클립 스튜디오처럼 파일은 창에서) ─────────
        VisualElement fdDlg, cvDlg, imDlg, catCol;
        TextField searchField;
        string fileCat = PlayerPrefs.GetString("mori.kit.fileCat", "hero");
        const string PREF_RECENT = "mori.kit.recent";
        bool menuHooked;

        // ───────── 컬러 창 (2026/11/30 — 클립 스튜디오처럼 따로 떠 있는 창) ─────────
        // 자리는 이번 플레이 동안만 기억(정적 값) — 유니티 플레이를 끝내면 처음 자리로
        static Vector2? colorPos;
        static bool colorMin;

        VisualElement colorWin, colorBody, colorHost;
        VisualElement colorScroll;
        VisualElement tlBox, infoRow;             // 타임라인 + 오른쪽 위 단추(캐릭터가 이 동작 고정)
        float colorOff;
        Button colorMinBtn;
        Func<Rect> colorHome;            // 처음 자리(호스트 안 좌표). 없으면 왼쪽 아래
        bool colorDrag;
        Vector2 colorGrab;

        static readonly string[] GROUPS = { "기본 · 준비", "이동", "공중 · 착지", "공격", "카운터", "궁극기", "피격 · 쓰러짐", "기타" };

        // ───────── 파일 열기 창 (2026/11/30 — 시안 FileOpen) ─────────
        VisualElement fdCard, fdPop;
        Button newCatBtn, newSizeBtn;
        TextField newName;
        Label newX;
        string newPfx = "hero-";
        int newW = 64, newH = 64;
        bool newCustomSize;
        bool fileCards = PlayerPrefs.GetInt("mori.kit.fileCards", 1) == 1;     // 미리 그림 카드 · 이름만
        VisualElement hoverTile;
        int fdBuiltVer = -1;

        const int MAX = 4096;          // 캔버스 최대(4K)

        /// <summary>자동 저장: 마지막으로 바꾼 뒤 이만큼(초) 손을 떼면 저장(그리는 중 · 변형 중엔 기다림).</summary>
        const float AUTOSAVE_DELAY = 1.2f;
        float dirtyAt = -1, saveFailAt = -10;
        bool lastSaveFailed;
        readonly List<bool> stale = new List<bool>();
        readonly HashSet<int> dirtyTiles = new HashSet<int>(), strokeTiles = new HashSet<int>();
        Cel dirtyCel;
        byte[] pickBuf = new byte[0];
        byte[] fullBuf = new byte[0];
        readonly TileComp.Scratch mainScratch = new TileComp.Scratch();
        TileComp.Layer[] mainLayers = new TileComp.Layer[0];
        readonly Dictionary<int, int> stageUsed = new Dictionary<int, int>();
        const long BIG = 1024L * 1024;     // 이보다 큰 그림(픽셀 수 × 프레임 수)이면 나머지 프레임은 조금씩 합침

        // 어니언을 그림 앞 · 뒤에 놓는 기준점(빈 칸)
        VisualElement rigBackEl, rigFrontEl;

        // ───────── 여러 프레임 · 레이어 고르기 ─────────
        //  누르기 = 하나만 · Ctrl+누르기 = 더하기/빼기 · Shift+누르기 = 범위. 지금 프레임 · 레이어는 늘 포함.
        //  길이 · 삭제 · 복제 · 옮김 · 칸(새 그림 · 유지 · 연결 끊기 · 비우기) · 레이어 속성(보임 · 잠금 · 클리핑 · 불투명도) · 삭제 · 옮김 = 고른 것 전부.
        readonly HashSet<Frame> fSel = new HashSet<Frame>();
        readonly HashSet<Row> rSel = new HashSet<Row>();
        int fAnchor = -1, rAnchor = -1;

        // ───────── 그리기 ─────────
        bool drawing, panning, picking, lassoDraw;
        bool pickToPen = PlayerPrefs.GetInt("mori.editor.pickToPen", 0) == 1;
        Button pickPenBtn;
        Vector2Int downPx, lastPx, hoverPx = new Vector2Int(-1, -1);
        Vector2 panStart, panMouse;
        Cel strokeCel;

        // ───────── 보기 ─────────
        const float ZMIN = 1f / 16;

        static Texture2D checkerTex, checkerLightTex;

        // ───────── 타임라인 ─────────
        const int CELL = 30;

        // ───────── 타임라인 스크롤: 가로 · 세로 모두 ─────────
        ScrollView tlScroll;
        bool tlPan; Vector2 tlPanMouse, tlPanStart; int tlPanId = -1;
        VisualElement tlCurHead;

        int followFi = -1, followRi = -1;
        VisualElement tlCurCell;

        /// <summary>
        /// 스크롤 자리 지키기 + 따라가기: 타임라인을 다시 만들어도 보던 자리 그대로.
        /// 지금 프레임 · 레이어가 바뀌었을 때만(단축키 이동 등) 그 칸이 화면 밖이면 가로 · 세로로 따라감.
        /// </summary>
        Vector2 tlKeep;
        bool tlKeepPending, tlFollowPending;

        // ───────── 갱신 ─────────
        Button fileChip;
        Label saveState;
        string savedAt;

        // ───────── 가져오기 창: 미리보기 + 잘릴 칸 + 넣는 방식 · 칸 · 맞추기 · 정렬 → 가져오기 ─────────
        VisualElement impDlg, impPrev, impGrid, impOpts, impCellRow, impAlignRow, impModeRow, impFitBox;
        Label impTitle, impInfo;
        readonly List<Button> fitSeg = new List<Button>(), alignSeg = new List<Button>(), impModeBtns = new List<Button>();
        string impPath;
        bool impPsd;
        int impMode, impW, impH, impCols, impRows, impLayers, impGroups;
        double impCw, impCh;
        float impScale = 1;
        byte[] impPx;
        Texture2D impTex;
        static readonly string[] IMP_PNG = { "새 레이어로", "칸 자동 → 프레임", "칸 크기 → 프레임" };
        static readonly string[] IMP_PNG_TIP = { "지금 프레임의 새 레이어로(밑그림 · 참고용)", "칸 수를 스스로 찾아 등분 → 뒤에 새 프레임들로(빈 칸 건너뜀)", "아래 ‘칸’ 크기로 잘라 → 뒤에 새 프레임들로(빈 칸 건너뜀)" };
        static readonly string[] IMP_PSD = { "한 장 → 레이어", "레이어째 → 레이어", "컷 폴더째 → 프레임", "새 동작으로 열기" };
        static readonly string[] IMP_PSD_TIP = { "PSD 전체를 합쳐 지금 프레임의 새 레이어로", "PSD 레이어 하나하나를 지금 프레임의 새 레이어로", "PSD 컷 폴더(없으면 레이어) 하나하나를 뒤에 새 프레임으로", "이 PSD 를 위 ‘파일’ 이름 칸의 동작으로 복사해서 열기" };
        bool showHidden;
        Button hiddenBtn;

        // ───────── 선택 영역(사각 · 올가미 · 꺾은선) ─────────
        //  Shift = 더하기 · Alt = 빼기. Ctrl+A 전체 · Ctrl+D 해제 · Ctrl+Shift+I 반전 · Delete 지우기.
        //  선택이 있으면 그림 도구는 선택 안에만 칠해짐.
        bool[] sel;                                  // W×H, null = 선택 없음(전체)
        int selL, selT, selR, selB;                  // 선택 영역 상자(끝 다음)
        int selMode;                                 // 0 새로 · 1 더하기 · 2 빼기
        bool selecting;
        Vector2Int selA, selB2;
        readonly List<Vector2> lasso = new List<Vector2>();
        List<Vector2> poly;                          // 꺾은선 선택 중인 점들
        Vector2 hoverF;

        /// <summary>선택 영역(없으면 칸 전체)의 그림 지우기.</summary>
        // ───────── 복사 · 잘라내기 · 붙여넣기 ─────────
        //  Ctrl+C = 고른 영역(없으면 이 칸 전체) 복사 · Ctrl+X = 잘라내기 · Ctrl+V = 지금 레이어에 붙여넣기 · Ctrl+Shift+V = 새 레이어에.
        //  붙여넣은 그림은 바로 자유 변형 상태(끌기 · 방향키 · 모서리 = 크기) — Enter 확정 · Esc 취소. 다른 레이어 · 프레임 · 동작(파일)으로도.
        static byte[] clipPx;
        static int clipL, clipT, clipW, clipH, clipCanvasW, clipCanvasH;
        static string clipFrom;
        static LayerClip layerClip;
        Xf xf;
        float pX0, pY0, pX1, pY1;                  // 바라는 상자(Tick 에서 반영)
        bool moving, moveDirty, xfSmooth, xfLock = true;
        int dragHx, dragHy;                        // 잡은 곳: −1 = 원래 왼쪽/위 변, +1 = 오른쪽/아래, 0 = 아님(둘 다 0 = 옮기기)
        Vector2 dragStart;
        float sX0, sY0, sX1, sY1;
        VisualElement xfBar;
        IntegerField xfWp, xfHp;
        Label xfInfo;
        Button xfSmoothBtn, xfLockBtn;

        // ───────── 레이어 이름 바꾸기(타임라인에서 두 번 누르기) ─────────
        TextField renameTf;
        bool renameReq;                              // 단축키로 이름 바꾸기 — 타임라인을 다시 만들 때 그 줄에서 시작
        Action cancelRename;

        // ───────── 저장 폴더 열기 ─────────
        // ───────── 시트 내보내기(PNG + json · 프레임별 PNG) — PSD 저장과 따로 ─────────
        //  · 레이어를 합친 한 장(칸 = 캔버스 크기, 발밑 위치 그대로). 숨긴 레이어는 뺌.
        //  · json = 칸 크기 · 배치 · 프레임별 길이(f · ms) · fps · 반복 — 다시 가져오거나 다른 툴로 옮길 때 타이밍 그대로.
        //  · 내보내는 곳: 사용자 데이터 폴더/sprite-export (빌드에 들어가지 않음).
        VisualElement exportOpts;
        static readonly string[] EXP_LAYOUT = { "자동", "가로 한 줄", "세로 한 줄", "격자" };
        int expLayout = Mathf.Clamp(PlayerPrefs.GetInt("mori.export.layout", 0), 0, 3);
        int expCols = Mathf.Clamp(PlayerPrefs.GetInt("mori.export.cols", 8), 1, 64);
        int expPad = Mathf.Clamp(PlayerPrefs.GetInt("mori.export.pad", 0), 0, 64);
        int expFormat = Mathf.Clamp(PlayerPrefs.GetInt("mori.export.format", 0), 0, 1);      // 0 PNG(합친 한 장) · 1 PSD(레이어 살림)
        int expScale = ScaleOk(PlayerPrefs.GetInt("mori.export.scale", 1));
        bool expFrames = PlayerPrefs.GetInt("mori.export.frames", 0) == 1;

        // ───────── 내보내기 창: 저장 방식 · 배치 · 여백 · 배율 · 넣기 → 미리보기 → 내보내기 ─────────
        VisualElement expDlg, expPrev, expGrid, expColsRow, expFramesRow;
        Label expTitle, expInfo;
        IntegerField expColsF, expPadF;
        readonly List<Button> expFmtB = new List<Button>(), expLayB = new List<Button>(), expPadB = new List<Button>(), expScaleB = new List<Button>();
        Button expFrOn, expFrOff;
        Texture2D expTex;
        float expPrevK = 1;
        int pvCols, pvRows, pvCw, pvCh, pvPad;

        // ───────── 저장 창: 작업 원본(PSD) 미리보기(프레임 재생) · 구성(프레임 = 폴더 · 레이어) · 저장 위치 → 저장 ─────────
        VisualElement svDlg, svPrev;
        Label svTitle, svInfo, svTree, svPath;
        float svMs;
        bool keysOff;
        IPanel hookedPanel;
        readonly HashSet<KeyCode> heldArrows = new HashSet<KeyCode>();
        bool shiftDown;
        float arrowRep;
        readonly Dictionary<KeyCode, float> arrowSeen = new Dictionary<KeyCode, float>();     // 마지막으로 그 방향키 이벤트(반복 포함)가 온 때
        readonly HashSet<KeyCode> arrowPollOk = new HashSet<KeyCode>();                       // 직접 읽기로 눌림이 확인된 키
        readonly List<KeyCode> arrowGone = new List<KeyCode>();

        // ───────── 키보드 직접 읽기(보조) ─────────
        // 한글 입력기가 켜져 있거나 포커스가 잠깐 비면 화면 키 이벤트가 빠지거나 키 이름 없이 와서(ㄴ · ㅇ 처럼) 단축키가 안 먹음.
        // 그래서 실제 키보드에서 이번 프레임에 눌린 키를 한 번 더 확인 — 화면 이벤트와 같은 누름은 0.15초 안에 한 번만 실행.
        readonly Dictionary<KeyCode, float> eventAt = new Dictionary<KeyCode, float>(), polledAt = new Dictionary<KeyCode, float>();
        static readonly string[] MODS = { "Alt", "Ctrl", "Shift" };

        readonly Dictionary<string, string[]> keys = new Dictionary<string, string[]>();
        readonly Dictionary<string, string> lookup = new Dictionary<string, string>();
        string pickMod = "Alt", selMod = "Ctrl";
        string capId; int capSlot;
        KeyCode playKey = KeyCode.Space;
        VisualElement keyPanel, keyList, presetList;
        TextField presetName;

        // 단축키 파일 판. 새 기본 키를 예전 저장 파일에도 넣어 줄 때 올림(그 키가 다른 동작에 안 쓰였을 때만, 빈 칸에)
        const int KEYS_VER = 7;

        static readonly Tool[] TOOL_ORDER = { Tool.Pen, Tool.Eraser, Tool.Picker, Tool.Fill, Tool.Blend, Tool.LassoFill, Tool.LassoErase, Tool.Line, Tool.Rect, Tool.SelRect, Tool.Lasso, Tool.Poly, Tool.Hand };
    }
}
