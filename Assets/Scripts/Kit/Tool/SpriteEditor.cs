#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Kit.Core.Art;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kit.Tool
{
    /// <summary>
    /// 게임 안 도트 애니메이션 편집기(클립 스튜디오 · Aseprite 식 타임라인).
    ///  · 타임라인 = 가로 프레임 × 세로 레이어(헤어 · 몸통 · 무기 …). 칸 하나 = 셀(그 프레임 그 레이어의 그림).
    ///    셀은 ‘새 그림(●)’ · ‘앞 그림 유지(―, 같은 그림을 이어 씀 — 고치면 이어진 프레임 모두 바뀜)’ · ‘비움’ 중 하나.
    ///  · 프레임 길이는 프레임 단위(기준 fps, 기본 60) — ms 도 같이 보인다.
    ///  · 파일 = PSD(Assets/.Kit/Fight): 프레임 하나 = 폴더 하나(이름 ‘03 · 3f’), 그 안에 레이어. 포토샵 · 클립 스튜디오와 같은 파일.
    ///  · 그리는 즉시 결투 · 작업실 미리보기의 캐릭터에 반영(ArtLib.SetLive). 저장 Ctrl+S(닫을 때 자동).
    /// 결투 화면 F3(왼쪽에 붙음) · 타이틀 ‘작업실’(화면 전체).
    /// </summary>
    public sealed partial class SpriteEditor
    {
        #region Types
        private enum Tool { Pen, Eraser, Picker, Fill, Line, Rect, SelRect, Lasso, Poly, Hand, LassoFill, LassoErase, Blend }

        //문서 모델
        private sealed class Row
        {
            public string Name = "레이어";
            public bool Visible = true, Locked, Clip;
            public double Opacity = 1;
            public string Blend = "norm";
            public Row Clone() => (Row)MemberwiseClone();
        }

        private sealed class Cel { public TileImage Img; }
        private sealed class Frame { public int Dur = 6; public List<Cel> Cels = new(); }

        //실행 취소
        private sealed class Snap
        {
            public List<Row> Rows;
            public List<(int dur, List<Cel> cels)> Frames;
            public int Fi, Ri;
            public Cel PxCel;
            public byte[][] Tiles;
            public List<(Cel cel, byte[][] tiles)> Many;     //여러 칸을 한 번에(이동 · 정렬)
        }

        //레이어 통째 복사 · 붙여넣기(모든 프레임 포함, 다른 동작으로 옮기기)
        //Ctrl+Alt+C = 고른 레이어들(타임라인에서 Ctrl · Shift+누르기로 여럿) 을 모든 프레임 그림까지 복사
        //Ctrl+Alt+V = 지금 레이어 위에 그대로 끼워 넣기 — 프레임이 모자라면 원본 길이로 프레임을 보탬, 이어 쓰던 칸(앞 그림 유지)도 그대로.
        //캔버스 크기가 다르면 아래 · 가운데를 맞춰서(발밑 기준).
        private sealed class LayerClip
        {
            public string From;
            public int W, H;
            public readonly List<int> Durs = new();
            public readonly List<(Row row, List<(int l, int t, int w, int h, byte[] px)> imgs, int[] map)> Layers = new List<(Row, List<(int, int, int, int, byte[])>, int[])>();
        }

        //자유 변형(Ctrl+T) — 포토샵 · 클립 스튜디오처럼
        //대상: 고른 프레임 × 고른 레이어의 칸(하나만 골랐으면 지금 칸). 선택 영역이 있으면 그 안의 그림만.
        //상자 안 끌기 = 옮기기 · 모서리 = 크기(비율 유지, Shift = 자유) · 변 = 한쪽만 · Alt = 가운데 기준 · 반대편 너머로 끌면 뒤집기.
        //방향키 1px · Shift 10px · 아래 칸에 가로 · 세로 % · Enter / Ctrl+T 확정 · Esc / Ctrl+Z 취소.
        //여러 칸은 같은 상자로 함께 변형(서로 위치 관계 그대로). 끄는 동안은 지금 프레임만 그리고, 놓으면 나머지.
        private sealed class FreeTransformItem { public Cel Cel; public TileImage Orig, Base, Flt; public byte[] Px; public bool Stale; }

        private sealed class FreeTransform
        {
            public List<FreeTransformItem> Items = new();
            public bool[] Sel;
            public int L, T, R, B;                 //원래 상자(끝 다음)
            public float X0, Y0, X1, Y1;           //그려진 상자(X0 = 원래 왼쪽 변이 간 곳 — X1 보다 크면 좌우 뒤집힘)
            public int Fi, Ri;
            public Snap Snap;
            public bool Pasted;                    //붙여넣기로 시작(안 옮겨도 기록 남김)
            public int Sw => R - L;
            public int Sh => B - T;
        }
        #endregion

        #region Fields
        public readonly VisualElement Root;
        public bool Open { get; private set; }
        //‘캐릭터가 이 동작 고정’: 작업실 미리보기의 실제 플레이어가 지금 고른 프레임을 보여 준다
        public bool Pin = true;
        /// <summary>지금 고른 색.</summary>
        public Color32 PickColor => _colors.Main;
        public string Key => _key;
        public Action OnClosed;
        /// <summary>편집기를 누름(작업실: 미리보기에서 제어권을 가져옴).</summary>
        public Action OnFocus;

        internal static readonly string[] States =
        {
            "hero-idle", "hero-run", "hero-jump", "hero-fall", "hero-dash", "hero-attack1", "hero-attack2", "hero-attack3", "hero-counter", "hero-counter-hit", "hero-counter-crash", "hero-ult", "hero-hurt", "hero-down",
            "hero-doublejump", "hero-air", "hero-ready", "hero-ready-attack1", "hero-ready-attack2", "hero-ready-attack3", "hero-ready-end", "hero-idle-long", "hero-land", "hero-stop", "hero-start",
            "foe-idle", "foe-walk", "foe-walk-back", "foe-dash", "foe-jump", "foe-turn", "foe-windup", "foe-attack", "foe-charge", "foe-air", "foe-stance", "foe-stun", "foe-ko",
            "foe-ready", "foe-ready-end", "foe-idle-long", "foe-land", "foe-stop", "foe-start",
            "ally-idle", "ally-walk", "ally-walk-back", "ally-run", "ally-jump", "ally-fly", "ally-shoot", "ally-shoot-strong", "ally-turn", "ally-ult", "ally-cutin",
        };

        private string _key, _path;
        private bool _once, _readOnly, _dirty;
        private int _canvasW = 64, _canvasH = 64, _fps = 60;
        /// <summary>발밑 선: 캔버스 맨 아래에서 몇 px 위가 바닥인지(그 아래 = 바닥을 뚫는 자리). 파일 이름 ‘발밑N’ 으로 저장.</summary>
        private int _foot;
        /// <summary>캔버스 기준 = 가운데(이펙트용 그림). 파일 이름 ‘가운데’ 로 저장. 아니면 발밑(캐릭터) 기준.</summary>
        private bool _centerPivot;
        private Button _pivotBtn;
        private IntegerField _footField;
        private List<Row> _rows = new();              //아래 → 위
        private List<Frame> _frames = new();
        private int _frameIndex, _rowIndex;                                     //고른 프레임 · 레이어
        private readonly List<Texture2D> _frameTex = new();

        private Frame CurFrame => _frames[Mathf.Clamp(_frameIndex, 0, _frames.Count - 1)];
        private Row CurRow => _rows.Count == 0 ? null : _rows[Mathf.Clamp(_rowIndex, 0, _rows.Count - 1)];
        private Cel CurCel => _frames.Count == 0 || _rows.Count == 0 ? null : CurFrame.Cels[Mathf.Clamp(_rowIndex, 0, _rows.Count - 1)];

        /// <summary>지금 고른 프레임이 시작하는 시각(ms). ‘캐릭터가 이 동작 고정’을 작업실의 실제 플레이어에 입힐 때 쓴다.</summary>
        public float FrameStartMs { get { float ms = 0; for (int i = 0; i < _frameIndex && i < _frames.Count; i++) ms += MsOf(i); return ms; } }

        //도구 상태
        private Tool _tool = Tool.Pen;
        private int _brush = 1;
        private Button _toneModeBtn, _toneAmtBtn, _toneHueBtn, _toneSnapBtn;
        //어니언 설정(기억함)
        private int _onionPrev = Mathf.Clamp(PlayerPrefs.GetInt("mori.editor.onionPrev", 1), 0, 3), _onionNext = Mathf.Clamp(PlayerPrefs.GetInt("mori.editor.onionNext", 1), 0, 3);
        private int _onionStyle = Mathf.Clamp(PlayerPrefs.GetInt("mori.editor.onionStyle", 0), 0, 4), _onionAlpha = Mathf.Clamp(PlayerPrefs.GetInt("mori.editor.onionAlpha", 70), 10, 100);
        private bool _onionOver = PlayerPrefs.GetInt("mori.editor.onionOver", 1) == 1;
        private static readonly string[] OnionStyleNames = { "윤곽선", "실루엣", "단색 명암", "예전 합성", "명암 경계선" };
        private static readonly int[] OnionStyleOrder = { 0, 4, 1, 2, 3 };   //버튼 · 단축키로 넘기는 순서(윤곽선 → 명암 경계선 → 실루엣 → 단색 명암 → 예전 합성)
        private const float ShadeStep = 0.06f;                                  //명암 경계선: 옆 픽셀과 밝기가 이만큼(0 ~ 1) 넘게 다르면 선
        private static readonly Color OnionPrevColorDefault = new(1f, 0.30f, 0.38f), OnionNextColorDefault = new(0.25f, 0.62f, 1f);   //기본 색
        private Color _onionPrevCol = LoadCol("mori.editor.onionPrevCol", OnionPrevColorDefault), _onionNextCol = LoadCol("mori.editor.onionNextCol", OnionNextColorDefault);
        private VisualElement _onionPrevSwatch, _onionNextSwatch, _onionPick;
        private int _onionPickSide;                  //0 = 닫힘 · 1 = 이전 색 고르는 중 · 2 = 다음 색

        //고르기 쉬운 진한 색(체크무늬 · 어두운 화면에서 잘 보이는 것)
        private static readonly (string name, Color c)[] OnionColors =
        {
            ("빨강", new Color(1f, 0.30f, 0.38f)), ("주황", new Color(1f, 0.55f, 0.15f)), ("노랑", new Color(1f, 0.88f, 0.2f)), ("연두", new Color(0.6f, 1f, 0.25f)),
            ("초록", new Color(0.2f, 0.85f, 0.45f)), ("청록", new Color(0.2f, 0.95f, 0.95f)), ("파랑", new Color(0.25f, 0.62f, 1f)), ("남보라", new Color(0.5f, 0.45f, 1f)),
            ("보라", new Color(0.8f, 0.4f, 1f)), ("분홍", new Color(1f, 0.4f, 0.8f)), ("흰색", Color.white),
        };

        private static readonly Color OnionOldPrev = new(1f, 0.4f, 0.4f), OnionOldNext = new(0.4f, 1f, 0.55f);   //예전 합성(빨강 · 초록)
        private IntegerField _onionPrevField, _onionAlphaField;
        private Button _onionStyleBtn, _onionPosBtn, _onionSoloPrevBtn, _onionSoloNextBtn, _onionHoldBtn;
        private int _onionSolo;                      //0 = 둘 다 · 1 = 이전만 · 2 = 다음만
        //어니언 보기 키(3 이전 · 4 다음 · 5 전부): 누르고 보기 = 누르는 동안만 보이고 떼면 원래대로 · 계속 보기 = 누를 때마다 켜고 끔(6 으로 바꿈)
        private bool _onionHold = PlayerPrefs.GetInt("mori.editor.onionHold", 1) == 1;
        private KeyCode _onionHoldKey = KeyCode.None;
        private bool _holdSavedOn; private int _holdSavedSolo;
        private readonly List<Texture2D> _silTex = new();       //어니언용(윤곽선 · 실루엣 — 흰색, 색은 칠할 때 입힘)
        private readonly List<bool> _silStale = new();
        private byte[] _silBuf = new byte[0];
        private bool _mirror, _grid = PlayerPrefs.GetInt("mori.editor.grid", 1) == 1, _onion = true, _play, _loop = true, _spaceHeld, _spaceUsed;
        private float _zoom = 8, _playMs;
        //작업 창 배경: 0 어두운 체크 · 1 밝은 체크 · 2 흰색 · 3 검정
        private int _bgMode = Mathf.Clamp(PlayerPrefs.GetInt("mori.editor.bg", 0), 0, 3);
        private static readonly string[] BgNames = { "어두운 체크", "밝은 체크", "흰색", "검정" };
        private Button _gridBtn2, _bgBtn;
        //기준점 표시를 켜고 끄는 단추 (보기 메뉴, 재생 줄)
        private Button _pivotMarkBtn, _pivotMarkBtn2;
        //기준점 표시를 그릴지 (기억함)
        private bool _pivotMark = PlayerPrefs.GetInt(PrefPivotMark, 1) == 1;
        private Vector2 _pan;
        private readonly List<Snap> _undo = new(), _redo = new();
        private const int UndoMax = 80;

        //화면
        private readonly VisualElement _view, _canvasHost, _checker, _img, _gridEl, _overlay, _toolCol, _timeline, _helpBox, _rowProps;
        private readonly List<VisualElement> _onionEls = new();
        private readonly Label _title, _status, _info, _timeInfo, _brushLabel;
        private readonly TextField _rowName;
        private readonly IntegerField _durField, _fpsField, _rowOpacityField, _onionNextField;
        //파일 열기 창(_wField, _hField, _keyField)과 그림 설정 창(_rwField, _rhField)을 만드는 함수가 채운다
        private IntegerField _wField, _hField, _rwField, _rhField;
        //지금 연 동작 이름. 화면에는 숨겨 두고 가져오기와 저장 실패 때 되돌리는 데 쓴다
        private TextField _keyField;
        private readonly Dictionary<Tool, Button> _toolBtns = new();
        private readonly Button _mirrorBtn, _gridBtn, _onionBtn, _playBtn, _loopBtn, _pinBtn, _clipBtn, _visBtn, _lockBtn;
        //레이어 프리팹을 켜고 끄는 단추와 그릴 곳(정렬 레이어) 메뉴 단추
        private readonly Button _prefabBtn, _depthBtn;
        private readonly ColorPanel _colors;
        private readonly VisualElement _importList;
        private IntegerField _cellW, _cellH;
        private Button _fitBtn, _lockCanvasBtn, _lockCanvasBtn2;
        //캔버스 크기 잠금(기본 켬): 가져오기가 캔버스를 키우지 않음 · ‘바꾸기’ 도 막음. 맞추기: 0 그대로 · 1 알맞게(칸이 크면 줄임) · 2 꽉 차게(늘리기도)
        private bool _canvasLock = PlayerPrefs.GetInt("mori.editor.canvasLock", 1) == 1;
        private int _fitMode = Mathf.Clamp(PlayerPrefs.GetInt("mori.editor.fitMode", 1), 0, 2);
        private static readonly string[] FitNames = { "그대로", "알맞게", "꽉 차게" };
        private Button _alignBtn, _alignBtn2;
        private VisualElement _selEl;
        private static readonly string[] AlignNames = { "원본", "발밑", "몸통" };
        private SpriteSheet.Align _alignMode = SpriteSheet.Align.Body;

        private static readonly string[] HelpLines =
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
            "■ 선택: 사각선택(R) · 올가미(A) · 꺾은선(Q, 점 찍고 처음 점 · 두 번 누르기 · Enter 로 닫기). 선택은 할 때마다 더해지고(겹쳐 선택) Alt 를 누르고 하면 그 부분이 빠져요 · 그냥 누르면 해제 · Ctrl+A 전체 · Ctrl+D 해제 · Ctrl+Shift+I 반전 · Delete 지우기. 선택 안에만 칠해져요.",
            "■ 복사 · 붙여넣기: Ctrl+C(고른 영역, 없으면 칸 전체) · Ctrl+X 잘라내기 · Ctrl+V 지금 레이어에 · Ctrl+Shift+V 새 레이어에. 붙인 그림은 바로 변형 상태 — 끌어서 맞추고 Enter. 다른 레이어 · 프레임 · 동작으로도.",
            "■ 레이어 통째로: 타임라인 레이어 이름을 Ctrl+누르기(하나씩) · Shift+누르기(범위)로 여럿 고르고 Ctrl+Alt+C → 다른 동작을 열고 Ctrl+Alt+V. 모든 프레임 그림 · 이어 쓰는 칸 · 레이어 속성까지 그대로.",
            "■ 좌우 반전: Shift+H = 고른 칸(타임라인에서 여러 프레임 · 레이어를 고르면 전부, 선택 영역이 있으면 그 안만) · Ctrl+Shift+H = 동작 전체(모든 프레임 · 레이어). 캔버스 가운데(기준점) 기준이라 발밑이 그대로예요. Ctrl+Z 로 되돌려요.",
            "■ 자유 변형(Ctrl+T): 선택한 그림(없으면 고른 칸 전부). 상자 안 = 옮기기 · 모서리 = 크기(비율 유지, Shift = 자유) · 변 = 한쪽만 · Alt = 가운데 기준 · 반대편 너머로 끌면 뒤집기 · 방향키(Shift = 10px). 아래 칸에서 % 입력 · 또렷하게/부드럽게. Enter · Ctrl+T 확정 · Esc 취소.",
            "■ 레이어 이름: 타임라인의 이름을 두 번 누르면 바꾸기(Enter 확정 · Esc 취소). 저장 폴더: 머리의 ‘저장 폴더’.",
            "■ 캔버스는 최대 4096×4096(4K) — ‘파일’ 아래 크기 버튼(64 … FHD · 4K). 1배보다 작게 보려면 휠 · Ctrl+−(50% · 25% …).",
            "■ 길이는 프레임 단위(기준 60fps → 1f ≈ 17ms). 파일의 폴더 이름 ‘03 · 3f’ — 포토샵에서 ‘100ms’ 로 적어도 읽혀요.",
        };

        /// <summary>지금 글 입력 칸(이름 · 숫자 · 검색 등 어디든)에 키가 가 있는지 — 그동안 단축키는 전부 쉼.</summary>
        public bool TextFocus => IsTypingEl(Root.focusController?.focusedElement as VisualElement);

        //자유 프리셋(Fight/custom-states.txt — 한 줄에 하나)
        private static string CustomPath => Path.Combine(ArtLib.Dir, "custom-states.txt");

        private const int CanvasMax = 4096;          //캔버스 최대(4K)

        /// <summary>자동 저장: 마지막으로 바꾼 뒤 이만큼(초) 손을 떼면 저장(그리는 중 · 변형 중엔 기다림).</summary>
        private const float AutosaveDelay = 1.2f;
        private float _dirtyAt = -1, _saveFailAt = -10;
        private bool _lastSaveFailed;
        private static bool AutoSave { get => PlayerPrefs.GetInt("mori.editor.autosave", 1) == 1; set => PlayerPrefs.SetInt("mori.editor.autosave", value ? 1 : 0); }

        //합치기 · 텍스처
        //· 그림은 128×128 조각(TileImage). 펜이 지나간 조각만 다시 합쳐, 그 조각만 그래픽 카드로 올린다(CopyTexture).
        //· 한 화면 갱신에 한 번만(Tick → Flush). 임시 버퍼는 재사용(끊김 없음).
        //· 전체 다시 합치기는 조각을 여러 코어로 나눠(Parallel). 큰 그림이면 지금 프레임만 바로, 나머지는 조금씩.
        private static bool CanCopy => SystemInfo.copyTextureSupport != UnityEngine.Rendering.CopyTextureSupport.None;
        private readonly List<bool> _stale = new();
        private readonly HashSet<int> _dirtyTiles = new(), _strokeTiles = new();
        private Cel _dirtyCel;
        private byte[] _pickBuf = new byte[0];
        private byte[] _fullBuf = new byte[0];
        private readonly TileComp.Scratch _mainScratch = new();
        private TileComp.Layer[] _mainLayers = new TileComp.Layer[0];
        private readonly Dictionary<int, List<(Texture2D tex, byte[] buf)>> _stagePool = new Dictionary<int, List<(Texture2D, byte[])>>();
        private readonly Dictionary<int, int> _stageUsed = new();
        private const long BigPixelCount = 1024L * 1024;     //이보다 큰 그림(픽셀 수 × 프레임 수)이면 나머지 프레임은 조금씩 합침

        private int TilesX => (_canvasW + TileImage.T - 1) / TileImage.T;
        private int TilesY => (_canvasH + TileImage.T - 1) / TileImage.T;

        //어니언을 그림 앞 · 뒤에 놓는 기준점(빈 칸)
        private VisualElement _rigBackEl, _rigFrontEl;

        //여러 프레임 · 레이어 고르기
        //누르기 = 하나만 · Ctrl+누르기 = 더하기/빼기 · Shift+누르기 = 범위. 지금 프레임 · 레이어는 늘 포함.
        //길이 · 삭제 · 복제 · 옮김 · 칸(새 그림 · 유지 · 연결 끊기 · 비우기) · 레이어 속성(보임 · 잠금 · 클리핑 · 불투명도) · 삭제 · 옮김 = 고른 것 전부.
        private readonly HashSet<Frame> _frameSel = new();
        private readonly HashSet<Row> _rowSel = new();
        private int _frameAnchor = -1, _rowAnchor = -1;

        //그리기
        private bool _drawing, _panning, _picking, _lassoDraw;
        private bool _pickToPen = PlayerPrefs.GetInt("mori.editor.pickToPen", 0) == 1;
        private Button _pickPenBtn;
        private Vector2Int _downPx, _lastPx, _hoverPx = new(-1, -1);
        private Vector2 _panStart, _panMouse;
        private Cel _strokeCel;

        //보기
        private const float ZoomMin = 1f / 16;
        //확대 배율의 최대값
        private const float ZoomMax = 64f;
        //Ctrl + Space를 누른 채 끌어 확대하고 축소할 때, 이만큼(px) 끌면 2배나 ½배가 된다
        private const float ZoomDragPixels = 80f;
        //끌어서 바꾼 배율이 이보다 작게 달라지면 그대로 둔다
        private const float ZoomDragEpsilon = 0.0005f;
        //머리 줄 파일 칩이 줄어드는 최소 폭(px)
        private const float FileChipMinWidth = 60f;
        //저장 상태를 길게 보일 때 파일 칩에 남겨 둘 폭(px)
        private const float FileChipRoom = 160f;
        //저장 상태 글의 폭을 잴 때 더하는 여유(px)
        private const float SaveStateSlack = 8f;
        //자리가 가장 모자랄 때 저장 상태에 남기는 점
        private const string SaveStateDot = "●";
        //기준점 표시 원의 최소 반지름(px)과 캔버스 짧은 변에 대한 비율, 십자선 길이(반지름 배)
        private const float PivotMarkMinRadius = 6f;
        private const float PivotMarkRadiusRatio = 0.04f;
        private const float PivotMarkCrossScale = 1.6f;
        //기준점 표시를 켰는지 기억하는 PlayerPrefs 키
        private const string PrefPivotMark = "mori.editor.pivotMark";
        //끌어서 확대하고 축소하는 중인지
        private bool _zoomDragging;
        //끌기 시작한 자리(보기 좌표). 이 자리를 기준으로 확대한다
        private Vector2 _zoomDragAt;
        //끌기 시작한 포인터 x와 그때의 배율
        private float _zoomDragX, _zoomDragStart;
        private string ZoomText => _zoom >= 1 ? $"{_zoom:0}×" : $"{_zoom * 100:0}%";

        private static Texture2D _checkerTex, _checkerLightTex;

        /// <summary>밝은 배경(밝은 체크 · 흰색)이면 격자 · 테두리를 어두운 선으로.</summary>
        private bool LightBg => _bgMode == 1 || _bgMode == 2;

        //타임라인
        private const int TimelineCell = 30;
        //레이어 이름 옆에 불투명도(%)를 붙이는 기준. 이 값 이상은 반올림하면 100%라 붙이지 않는다
        private const double OpacityLabelMax = 0.995;

        //타임라인 스크롤: 가로 · 세로 모두
        private ScrollView _tlScroll;
        private bool _tlPan; private Vector2 _tlPanMouse, _tlPanStart; private int _tlPanId = -1;
        private VisualElement _tlCurHead;

        private int _followFi = -1, _followRi = -1;
        private VisualElement _tlCurCell;

        /// <summary>
        /// 스크롤 자리 지키기 + 따라가기: 타임라인을 다시 만들어도 보던 자리 그대로.
        /// 지금 프레임 · 레이어가 바뀌었을 때만(단축키 이동 등) 그 칸이 화면 밖이면 가로 · 세로로 따라감.
        /// </summary>
        private Vector2 _tlKeep;
        private bool _tlKeepPending, _tlFollowPending;

        //가져오기
        private static string ImportDir => Path.Combine(ArtLib.Dir, "import");

        //가져오기 창: 미리보기 + 잘릴 칸 + 넣는 방식 · 칸 · 맞추기 · 정렬 → 가져오기
        private VisualElement _impDlg, _impPrev, _impGrid, _impOpts, _impCellRow, _impAlignRow, _impModeRow, _impFitBox;
        private Label _impTitle, _impInfo;
        private readonly List<Button> _fitSeg = new(), _alignSeg = new(), _impModeBtns = new();
        private string _impPath;
        private bool _impPsd;
        private int _impMode, _impW, _impH, _impCols, _impRows, _impLayers, _impGroups;
        private double _impCw, _impCh;
        private float _impScale = 1;
        private byte[] _impPx;
        private Texture2D _impTex;
        private static readonly string[] ImpPng = { "새 레이어로", "칸 자동 → 프레임", "칸 크기 → 프레임" };
        private static readonly string[] ImpPngTip = { "지금 프레임의 새 레이어로(밑그림 · 참고용)", "칸 수를 스스로 찾아 등분 → 뒤에 새 프레임들로(빈 칸 건너뜀)", "아래 ‘칸’ 크기로 잘라 → 뒤에 새 프레임들로(빈 칸 건너뜀)" };
        private static readonly string[] ImpPsd = { "한 장 → 레이어", "레이어째 → 레이어", "컷 폴더째 → 프레임", "새 동작으로 열기" };
        private static readonly string[] ImpPsdTip = { "PSD 전체를 합쳐 지금 프레임의 새 레이어로", "PSD 레이어 하나하나를 지금 프레임의 새 레이어로", "PSD 컷 폴더(없으면 레이어) 하나하나를 뒤에 새 프레임으로", "이 PSD 를 위 ‘파일’ 이름 칸의 동작으로 복사해서 열기" };

        //목록에서 뺀 파일 이름들(import 폴더의 숨김 파일 한 줄에 하나) — 파일 자체는 그대로
        private static string HiddenFile => Path.Combine(ImportDir, ".목록에서-뺀-파일.txt");
        private bool _showHidden;
        private Button _hiddenBtn;

        //선택 영역(사각 · 올가미 · 꺾은선)
        //기본은 더하기, Alt는 빼기다. Ctrl+A 전체, Ctrl+D 해제, Ctrl+Shift+I 반전, Delete 지우기.
        //선택이 있으면 그림 도구는 선택 안에만 칠해짐.
        private bool[] _sel;                                  //W×H, null = 선택 없음(전체)
        private int _selL, _selT, _selR, _selB;                  //선택 영역 상자(끝 다음)
        private readonly List<(Vector2 a, Vector2 b)> _selSegs = new List<(Vector2, Vector2)>();
        private int _selMode;                                 //0 새로 · 1 더하기 · 2 빼기
        //꾸밈키 없이 눌렀는지. 끌지 않고 그냥 누르면 선택을 해제한다
        private bool _selPlain;
        private bool _selecting;
        private Vector2Int _selDragFrom, _selDragTo;
        private readonly List<Vector2> _lasso = new();
        private List<Vector2> _poly;                          //꺾은선 선택 중인 점들
        private Vector2 _hoverF;

        /// <summary>선택 영역(없으면 칸 전체)의 그림 지우기.</summary>
        //복사 · 잘라내기 · 붙여넣기
        //Ctrl+C = 고른 영역(없으면 이 칸 전체) 복사 · Ctrl+X = 잘라내기 · Ctrl+V = 지금 레이어에 붙여넣기 · Ctrl+Shift+V = 새 레이어에.
        //붙여넣은 그림은 바로 자유 변형 상태(끌기 · 방향키 · 모서리 = 크기) — Enter 확정 · Esc 취소. 다른 레이어 · 프레임 · 동작(파일)으로도.
        private static byte[] _clipPx;
        private static int _clipL, _clipT, _clipW, _clipH, _clipCanvasW, _clipCanvasH;
        private static string _clipFrom;
        private static LayerClip _layerClip;
        private FreeTransform _transform;
        private float _wantX0, _wantY0, _wantX1, _wantY1;                  //바라는 상자(Tick 에서 반영)
        private bool _moving, _moveDirty, _transformSmooth, _transformLock = true;
        private int _dragHx, _dragHy;                        //잡은 곳: −1 = 원래 왼쪽/위 변, +1 = 오른쪽/아래, 0 = 아님(둘 다 0 = 옮기기)
        private Vector2 _dragStart;
        private float _startX0, _startY0, _startX1, _startY1;
        private VisualElement _transformBar;
        private IntegerField _transformWidthPct, _transformHeightPct;
        private Label _transformInfo;
        private Button _transformSmoothBtn, _transformLockBtn;

        //레이어 이름 바꾸기(타임라인에서 두 번 누르기)
        private TextField _renameTf;
        private bool _renameReq;                              //단축키로 이름 바꾸기 — 타임라인을 다시 만들 때 그 줄에서 시작
        private Action _cancelRename;

        //시트 내보내기(PNG + json · 프레임별 PNG) — PSD 저장과 따로
        //· 레이어를 합친 한 장(칸 = 캔버스 크기, 발밑 위치 그대로). 숨긴 레이어는 뺌.
        //· json = 칸 크기 · 배치 · 프레임별 길이(f · ms) · fps · 반복 — 다시 가져오거나 다른 툴로 옮길 때 타이밍 그대로.
        //· 내보내는 곳: 사용자 데이터 폴더/sprite-export (빌드에 들어가지 않음).
        private VisualElement _exportOpts;
        private static readonly string[] ExpLayoutNames = { "자동", "가로 한 줄", "세로 한 줄", "격자" };
        private int _expLayout = Mathf.Clamp(PlayerPrefs.GetInt("mori.export.layout", 0), 0, 3);
        private int _expCols = Mathf.Clamp(PlayerPrefs.GetInt("mori.export.cols", 8), 1, 64);
        private int _expPad = Mathf.Clamp(PlayerPrefs.GetInt("mori.export.pad", 0), 0, 64);
        private int _expFormat = Mathf.Clamp(PlayerPrefs.GetInt("mori.export.format", 0), 0, 1);      //0 PNG(합친 한 장) · 1 PSD(레이어 살림)
        private int _expScale = ScaleOk(PlayerPrefs.GetInt("mori.export.scale", 1));
        private bool _expFrames = PlayerPrefs.GetInt("mori.export.frames", 0) == 1;

        public static string ExportDir => Path.Combine(KitPaths.Data, "sprite-export");

        //내보내기 창: 저장 방식 · 배치 · 여백 · 배율 · 넣기 → 미리보기 → 내보내기
        private VisualElement _expDlg, _expPrev, _expGrid, _expColsRow, _expFramesRow;
        private Label _expTitle, _expInfo;
        private IntegerField _expColsField, _expPadField;
        private readonly List<Button> _expFormatBtns = new(), _expLayoutBtns = new(), _expPadBtns = new(), _expScaleBtns = new();
        private Button _expFramesOnBtn, _expFramesOffBtn;
        private Texture2D _expTex;
        private float _expPrevScale = 1;
        private int _pvCols, _pvRows, _pvCw, _pvCh, _pvPad;

        private bool ExportOpen => _expDlg != null && _expDlg.style.display == DisplayStyle.Flex;

        //저장 창: 작업 원본(PSD) 미리보기(프레임 재생) · 구성(프레임 = 폴더 · 레이어) · 저장 위치 → 저장
        private VisualElement _saveDlg, _savePrev;
        private Label _saveTitle, _saveInfo, _saveTree, _savePathLabel;
        private float _saveMs;
        private bool SaveOpen => _saveDlg != null && _saveDlg.style.display == DisplayStyle.Flex;

        //화면 전체 키 듣기 · 방향키 연속 이동
        /// <summary>작업실 미리보기를 조작하는 중이면 true — 그동안 편집기는 키를 하나도 받지 않음(스페이스 = 대쉬가 편집기 재생이 되지 않게).</summary>
        public bool KeysOff
        {
            get => _keysOff;
            set
            {
                if (_keysOff == value) return;
                _keysOff = value;
                _spaceHeld = false; _spaceUsed = true; _heldArrows.Clear(); _arrowPollOk.Clear();     //누르던 키 상태도 버림
                if (_onionHoldKey != KeyCode.None) EndOnionHold();
            }
        }

        private bool _keysOff;
        private IPanel _hookedPanel;
        private readonly HashSet<KeyCode> _heldArrows = new();
        private bool _shiftDown;
        private float _arrowRep;
        private readonly Dictionary<KeyCode, float> _arrowSeen = new();     //마지막으로 그 방향키 이벤트(반복 포함)가 온 때
        private readonly HashSet<KeyCode> _arrowPollOk = new();                       //직접 읽기로 눌림이 확인된 키
        private readonly List<KeyCode> _arrowGone = new();

        private static readonly (KeyCode, Keys.K)[] Arrows = { (KeyCode.LeftArrow, Keys.K.Left), (KeyCode.RightArrow, Keys.K.Right), (KeyCode.UpArrow, Keys.K.Up), (KeyCode.DownArrow, Keys.K.Down) };

        //키보드 직접 읽기(보조)
        //한글 입력기가 켜져 있거나 포커스가 잠깐 비면 화면 키 이벤트가 빠지거나 키 이름 없이 와서(ㄴ · ㅇ 처럼) 단축키가 안 먹음.
        //그래서 실제 키보드에서 이번 프레임에 눌린 키를 한 번 더 확인 — 화면 이벤트와 같은 누름은 0.15초 안에 한 번만 실행.
        private readonly Dictionary<KeyCode, float> _eventAt = new(), _polledAt = new();
        private readonly List<(string combo, string id, KeyCode code)> _lookupList = new List<(string, string, KeyCode)>();

        //단축키 설정(작업실 · 편집기 공통)
        /// <summary>(id, 이름, 기본 키 1, 기본 키 2). 키 = ‘Ctrl+Shift+Alt+KeyCode’ 이름.</summary>
        private static readonly (string id, string name, string k1, string k2)[] Actions =
        {
            ("#", "파일 · 창", null, null),
            ("save", "저장", "Ctrl+S", null), ("saveFolder", "저장 폴더 열기", null, null), ("exportSheet", "시트 내보내기(PNG + json)", null, null), ("exportPanel", "내보내기 칸 열기 · 닫기", null, null), ("keysPanel", "단축키 창 열기 · 닫기", null, null),
            ("help", "도움말", null, null), ("importRefresh", "가져오기 목록 새로 고침", null, null),
            ("undo", "되돌리기", "Ctrl+Z", null), ("redo", "다시", "Ctrl+Y", "Ctrl+Shift+Z"),
            ("#", "그리기 도구", null, null),
            ("pen", "펜", "B", null), ("eraser", "지우개", "E", null), ("picker", "스포이드", "I", null), ("fill", "채우기", "G", null),
            ("line", "직선", "L", null), ("rect", "사각", "U", null), ("hand", "손", "H", null),
            ("lassoFill", "올가미 칠하기", "Shift+A", null), ("lassoErase", "올가미 지우기", "Shift+E", null), ("blend", "톤 잇기", "Shift+B", null),
            ("toolNext", "아래 도구로", "S", null), ("toolPrev", "위 도구로", "D", null),
            ("brushDown", "굵기 −", "Z", "LeftBracket"), ("brushUp", "굵기 +", "X", "RightBracket"), ("mirror", "좌우 대칭", "M", null),
            ("#", "선택 · 옮기기", null, null),
            ("selRect", "사각 선택", "R", null), ("lasso", "올가미", "A", null), ("polyLasso", "꺾은선 선택", "Q", null),
            ("selAll", "전체 선택", "Ctrl+A", null), ("deselect", "선택 해제", "Ctrl+D", null), ("selInvert", "선택 반전", "Ctrl+Shift+I", null),
            ("transform", "자유 변형(옮기기 · 크기 — 고른 칸 전부)", "Ctrl+T", null), ("delSel", "선택 영역 지우기", "Delete", null),
            ("flipH", "좌우 반전(고른 칸 — 선택 영역이 있으면 그 안만)", "Shift+H", null), ("flipHAll", "좌우 반전(동작 전체 — 모든 프레임 · 레이어)", "Ctrl+Shift+H", null),
            ("copy", "복사(고른 영역 · 없으면 칸 전체)", "Ctrl+C", null), ("cut", "잘라내기", "Ctrl+X", null),
            ("paste", "붙여넣기(지금 레이어)", "Ctrl+V", null), ("pasteNew", "새 레이어로 붙여넣기", "Ctrl+Shift+V", null),
            ("copyLayers", "레이어 통째 복사(고른 레이어들 · 모든 프레임)", "Ctrl+Alt+C", null), ("pasteLayers", "레이어 통째 끼워 넣기(다른 동작에도)", "Ctrl+Alt+V", null),
            ("#", "색", null, null),
            ("black", "색 = 검정", "F", null), ("white", "색 = 흰색", null, null), ("swapColor", "메인 · 서브 바꾸기", null, null), ("clearColor", "투명색 켜기 · 끄기", null, null),
            ("#", "보기", null, null),
            ("zoomIn", "확대", "Ctrl+Equals", "Ctrl+KeypadPlus"), ("zoomOut", "축소", "Ctrl+Minus", "Ctrl+KeypadMinus"), ("fit", "화면에 맞추기", null, null),
            ("grid", "격자", null, null), ("onion", "어니언 켜기 · 끄기", "O", null), ("onionMore", "어니언 장 수 +(이전 · 다음)", null, null), ("onionLess", "어니언 장 수 −(이전 · 다음)", null, null),
            ("onionStyle", "어니언 보기 방식(윤곽선 · 명암 경계선 · 실루엣 · 단색 명암 · 예전 합성)", null, null), ("onionPos", "어니언 위에 · 아래에", null, null),
            ("onionViewPrev", "어니언 이전(빨강)만 보기", "Alpha3", null), ("onionViewNext", "어니언 다음(파랑)만 보기", "Alpha4", null),
            ("onionViewAll", "어니언 전부 보기", "Alpha5", null), ("onionHoldMode", "어니언 보기 키: 누르고 보기 · 계속 보기", "Alpha6", null),
            ("#", "재생 · 프레임", null, null),
            ("play", "재생 · 정지(누른 채 끌면 손)", "Space", null), ("loop", "반복 · 한 번만", null, null),
            ("prevFrame", "이전 프레임", "LeftArrow", "Comma"), ("nextFrame", "다음 프레임", "RightArrow", "Period"), ("firstFrame", "첫 프레임", null, null), ("lastFrame", "마지막 프레임", null, null),
            ("durDown", "길이 −1f(고른 프레임)", null, null), ("durUp", "길이 +1f(고른 프레임)", null, null),
            ("addFrameEnd", "끝에 빈 프레임", null, null), ("addFrame", "지금 뒤에 빈 프레임 삽입", null, null), ("dupFrame", "프레임 복제(고른 것)", null, null), ("delFrame", "프레임 삭제(고른 것)", null, null),
            ("frameLeft", "프레임 앞으로 옮김", null, null), ("frameRight", "프레임 뒤로 옮김", null, null),
            ("selAllFrames", "프레임 모두 고르기", null, null), ("tlSelClear", "고른 프레임 · 레이어 풀기", null, null),
            ("#", "칸", null, null),
            ("celNew", "칸 = 새 그림", null, null), ("celHold", "앞 그림 유지", null, null), ("celUnlink", "연결 끊기", null, null), ("celClear", "칸 비우기", null, null),
            ("shareAll", "모든 프레임 같은 그림", null, null),
            ("#", "레이어", null, null),
            ("rowUp", "위 레이어 고르기", "UpArrow", null), ("rowDown", "아래 레이어 고르기", "DownArrow", null),
            ("addLayer", "레이어 추가", null, null), ("delLayer", "레이어 삭제(고른 것)", null, null),
            ("layerUp", "레이어 위로 옮김", null, null), ("layerDown", "레이어 아래로 옮김", null, null), ("selAllRows", "레이어 모두 고르기", null, null),
            ("layerVis", "보임 · 숨김(고른 것)", null, null), ("layerLock", "잠금(고른 것)", null, null), ("layerClip", "클리핑(고른 것)", null, null),
            ("renameLayer", "레이어 이름 바꾸기", null, null), ("splitLayers", "레이어 → 프레임 나누기", null, null),
            ("alignLayer", "레이어 자동 정렬", null, null), ("cycleAlign", "정렬 방식 바꾸기(원본 · 발밑 · 몸통)", null, null),
            ("#", "결투 · 미리보기", null, null),
            ("pin", "캐릭터가 이 동작 고정", null, null),
        };

        private static readonly string[] ModNames = { "Alt", "Ctrl", "Shift" };

        private readonly Dictionary<string, string[]> _keys = new();
        private readonly Dictionary<string, string> _lookup = new();
        private string _pickMod = "Alt", _selMod = "Ctrl";
        private string _capId; private int _capSlot;
        private KeyCode _playKey = KeyCode.Space;
        private VisualElement _keyPanel, _keyList, _presetList;
        private TextField _presetName;

        private static string KeyDir => Path.Combine(KitPaths.Data, "editor-keys");
        private static string KeyFile => Path.Combine(KeyDir, "current.txt");

        //단축키 파일 판. 새 기본 키를 예전 저장 파일에도 넣어 줄 때 올림(그 키가 다른 동작에 안 쓰였을 때만, 빈 칸에)
        private const int KeysVer = 7;

        private static readonly (int ver, string id, string key)[] KeyMigrate =
        {
            (2, "prevFrame", "LeftArrow"), (2, "nextFrame", "RightArrow"),
            (3, "onion", "O"),
            (6, "lassoFill", "Shift+A"), (6, "lassoErase", "Shift+E"),
            (7, "blend", "Shift+B"),
            (5, "onionViewPrev", "Alpha3"), (5, "onionViewNext", "Alpha4"), (5, "onionViewAll", "Alpha5"), (5, "onionHoldMode", "Alpha6"),
        };

        private static readonly Tool[] ToolOrder = { Tool.Pen, Tool.Eraser, Tool.Picker, Tool.Fill, Tool.Blend, Tool.LassoFill, Tool.LassoErase, Tool.Line, Tool.Rect, Tool.SelRect, Tool.Lasso, Tool.Poly, Tool.Hand };

        //작업실 안(true)인지, 따로 뜬 편집기(false)인지. 머리 줄 제목이 달라진다
        private readonly bool _workshopMode;

        //머리 줄: 펼침 메뉴 · 지금 그림 칩 · 저장 상태
        //메뉴 단추와 펼쳐지는 칸. 메뉴 밖을 누르면 모두 닫는다
        private readonly List<(Button trigger, VisualElement panel)> _menus = new();
        //메뉴 밖 누르기를 듣는 콜백을 한 번만 걸었는지
        private bool _menuHooked;
        //지금 그림(분류 › 이름 · 크기 · fps · 기준). 누르면 파일 열기 창
        private Button _fileChip;
        //저장 상태(바뀜 · 자동 저장됨 시각)
        private Label _saveState;
        //머리 줄. 되도록 한 줄로 두려고 저장 상태 글의 길이를 맞춘다 (FitSaveState)
        private VisualElement _hdBar;
        //저장 상태의 긴 문구
        private string _saveFull = "";
        //저장 상태의 짧은 문구
        private string _saveShort = "";
        //마지막으로 저장한 시각(HH:mm). 아직 저장하지 않았으면 null
        private string _savedAt;
        //뒤에서 하는 자동 저장. 끝나면 결과가 오류이고 성공했으면 null이다
        private System.Threading.Tasks.Task<Exception> _saveTask;
        //뒤에서 저장 중인 일
        private SaveJob _saveJob;

        //창(파일 열기 · 그림 설정 · 가져오기)
        //파일 열기 창. 왼쪽 분류 · 오른쪽 미리 그림 카드 · 아래 새 동작 줄
        private VisualElement _fileDlg;
        //그림 설정 창(캔버스 크기 · 발밑 선 · 기준점)
        private VisualElement _canvasDlg;
        //가져오기 창(import 폴더의 파일 목록)
        private VisualElement _importListDlg;
        //파일 열기 창의 카드(펼침 목록이 이 안에 뜬다)와 지금 펼친 목록(없으면 null)
        private VisualElement _fileCard, _filePop;
        //파일 열기 창 왼쪽의 분류 칸
        private VisualElement _fileCatCol;
        //미리 그림 카드 · 이름 단추가 들어가는 칸
        private VisualElement _fileList;
        //이름으로 찾기. 비우면 분류별로 보여 준다
        private TextField _searchField;
        //파일 열기 창에서 고른 분류(recent · hero · foe · boss · etc · custom · ally). 다음 실행에도 기억한다
        private string _fileCat = PlayerPrefs.GetString(PrefFileCat, "hero");
        private const string PrefFileCat = "mori.kit.fileCat";
        //최근에 연 동작 이름들(| 로 잇는다)
        private const string PrefRecent = "mori.kit.recent";
        //최근 목록에 남기는 최대 수
        private const int RecentMax = 12;
        //파일 목록을 미리 그림 카드로(true) 보일지, 이름 단추로(false) 보일지
        private const string PrefFileCards = "mori.kit.fileCards";
        private bool _fileCards = PlayerPrefs.GetInt(PrefFileCards, 1) == 1;
        //사람 동작 분류(플레이어 · 결투자 · 동료)를 묶어 보여 주는 동작 묶음. 이 순서로 보인다
        private static readonly string[] FileGroups = { "기본 · 준비", "이동", "공중 · 착지", "공격", "카운터", "궁극기", "피격 · 쓰러짐", "기타" };

        //파일 열기 창: 새 동작 줄
        private Button _newCatBtn, _newSizeBtn;
        private TextField _newName;
        //‘직접 적기’ 일 때만 보이는 × 글자
        private Label _newSizeX;
        //새 동작 이름 앞에 붙는 말(hero- · foe- · boss- · ally- · 빈칸 = 이펙트 그림)
        private string _newPrefix = "hero-";
        private int _newW = 64, _newH = 64;
        //크기를 목록에서 고르지 않고 직접 적는지
        private bool _newCustomSize;
        private static readonly (string name, string prefix)[] NewCats = { ("플레이어", "hero-"), ("결투자", "foe-"), ("보스 연출", "boss-"), ("화면 연출", CutPrefix), ("이펙트 그림", ""), ("동료", "ally-") };
        private static readonly (string name, int w, int h)[] NewSizes = { ("64 × 64", 64, 64), ("128 × 128", 128, 128), ("256 × 256", 256, 256), ("512 × 512", 512, 512), ("1920 × 1080 (FHD)", 1920, 1080), ("3840 × 2160 (4K)", 3840, 2160) };

        //파일 열기 창: 미리 그림
        //카드의 그림. 마우스를 올린 카드와 지금 연 그림만 움직이고 나머지는 첫 컷이다
        private readonly List<(Image img, string key, VisualElement tile)> _thumbs = new();
        //마우스를 올린 카드
        private VisualElement _hoverTile;
        //카드를 만들 때의 ArtLib.Version. 뒤에서 그림을 더 읽으면 달라져서 카드를 다시 만든다
        private int _fileBuiltVer = -1;
        //미리 그림을 넘기는 간격(ms)
        private const int ThumbTickMs = 70;

        //그림 칸 아래 줄
        //타임라인과 그 위 오른쪽 구석의 ‘캐릭터가 이 동작 고정’ 단추를 함께 담는다
        private VisualElement _tlBox;
        //좌표 줄. 왼쪽 = 좌표 · 확대, 오른쪽 = 알림 꼬리표
        private VisualElement _infoRow;

        //떠 있는 컬러 창
        //자리와 접힘은 이번 플레이 동안만 기억한다(정적 값. 플레이를 끝내면 ResetColorWindowState가 처음 자리로 돌린다)
        private static Vector2? _colorPos;
        private static bool _colorMin;
        private VisualElement _colorWin, _colorBody, _colorHost;
        //몸통을 담는 칸. 창이 화면보다 높으면 이 안에서 휠로 굴린다
        private VisualElement _colorScroll;
        //몸통을 굴린 양(px)
        private float _colorOff;
        private Button _colorMinBtn;
        //처음 자리(호스트 안 좌표 · 폭). 없으면 왼쪽 아래
        private Func<Rect> _colorHome;
        //머리 줄을 끌고 있는지와 잡은 자리(창 왼쪽 위에서)
        private bool _colorDrag;
        private Vector2 _colorGrab;
        //휠 한 칸에 몸통을 굴리는 양(px)
        private const float ColorWheelStep = 24f;
        #endregion

        #region Init
        public SpriteEditor(VisualElement parent, bool full)
        {
            _workshopMode = full;
            Root = new VisualElement { focusable = true };
            Root.AddToClassList("ae");
            Root.AddToClassList(full ? "ae--full" : "ae--dock");
            parent.Add(Root);
            Root.style.display = DisplayStyle.None;
            Root.RegisterCallback<KeyDownEvent>(HandleKeyDown, TrickleDown.TrickleDown);
            Root.RegisterCallback<KeyUpEvent>(HandleKeyUp, TrickleDown.TrickleDown);
            //누르면 키를 편집기로(단축키용) — 단, 글 입력 칸을 누른 거면 그 칸이 키를 받게 그대로 둠
            Root.RegisterCallback<PointerDownEvent>(e => { OnFocus?.Invoke(); if (!IsTypingEl(e.target as VisualElement)) Root.Focus(); }, TrickleDown.TrickleDown);
            //방향키가 버튼 사이로 포커스를 옮기지 않게(옮기는 중 멈춤 방지)
            Root.RegisterCallback<NavigationMoveEvent>(e => { if (Open) e.StopImmediatePropagation(); }, TrickleDown.TrickleDown);
            //스페이스 · Enter 가 포커스된 편집기 버튼(재생 등)을 누르지 않게 — 버튼은 마우스로만
            Root.RegisterCallback<NavigationSubmitEvent>(e => { if (Open) e.StopImmediatePropagation(); }, TrickleDown.TrickleDown);
            //포커스가 편집기 밖(또는 아무 데도 없음)이어도 단축키가 먹게 — 화면 전체에서 듣는다
            Root.RegisterCallback<AttachToPanelEvent>(e => HookPanel(e.destinationPanel));
            Root.RegisterCallback<DetachFromPanelEvent>(_ => UnhookPanel());

            //머리 줄: 메뉴(파일 · 편집 · 캔버스 · 보기) · 지금 그림 칩 · 저장 상태 · 오른쪽에 도움말 · 게임에 넣기 · 저장
            var hd = El(Root, "ae-hd");
            hd.AddToClassList("wb-bar");                        //작업실 미리보기 머리 줄과 같은 높이 · 간격
            _title = Lbl(hd, full ? "작업실" : "도트 편집기", "ae-title");
            var fileMenu = Menu(hd, "파일");
            MenuItem(fileMenu, "열기 · 새로 만들기…", OpenFiles, "분류(플레이어 · 결투자 · 보스 연출 …) · 찾기 · 새 동작");
            MenuItem(fileMenu, "가져오기…", ShowImportList, "import 폴더의 PNG · JPG · PSD 가져오기");
            MenuItem(fileMenu, "내보내기…", ToggleExport, "한 장짜리 스프라이트 시트(PNG + json) · 프레임별 PNG 로 내보내기 — PSD 저장과 따로");
            MenuItem(fileMenu, "게임에 넣기", GameExport, "캐릭터 동작은 메인 애니메이션 클립으로, 압축 패턴 그림은 고화질 그림 폴더로");
            MenuItem(fileMenu, "저장 폴더 열기", OpenSaveFolder, "Assets/.Kit/Fight");
            var editMenu = Menu(hd, "편집");
            MenuItem(editMenu, "되돌리기 (Ctrl+Z)", Undo, "한 단계 되돌리기");
            MenuItem(editMenu, "다시하기 (Ctrl+Y)", Redo, "되돌린 것 다시");
            //좌우 반전: 반대 방향으로 그린 그림을 한 번에 돌려놓는다
            MenuItem(editMenu, "좌우 반전 — 고른 칸 (Shift+H)", () => FlipH(false), "지금 칸(타임라인에서 Ctrl · Shift+누르기로 여러 프레임 · 레이어를 고르면 그 칸 전부)을 좌우로 뒤집기 — 선택 영역이 있으면 그 안의 그림만, 선택 상자 가운데 기준");
            MenuItem(editMenu, "좌우 반전 — 동작 전체 (Ctrl+Shift+H)", () => FlipH(true), "이 동작의 모든 프레임 · 모든 레이어를 캔버스 가운데(기준점) 기준으로 좌우로 뒤집기 — 잠긴 레이어는 빼요");
            MenuItem(editMenu, "단축키 바꾸기…", ToggleKeys, "단축키 바꾸기 · 초기값 · 프리셋");
            var canvasMenu = Menu(hd, "캔버스");
            MenuItem(canvasMenu, "그림 설정…", () => ShowDlg(_canvasDlg), "캔버스 크기 · 발밑 선 · 기준점(발밑 · 가운데)");
            var viewMenu = Menu(hd, "보기");
            _gridBtn2 = MenuItem(viewMenu, "격자 켬", ToggleGrid, "픽셀 격자 켜기 · 끄기(확대했을 때 보이는 칸 선)");
            _pivotMarkBtn = MenuItem(viewMenu, "기준점 켬", TogglePivotMark, "그림을 놓는 기준점 표시 켜기 · 끄기 — 분홍 = 가운데 기준, 초록 = 발밑 기준");
            //화면 연출(cut-) 그림의 화면 비율 가이드
            _cutGuideBtn = MenuItem(viewMenu, "화면 가이드 켬", ToggleCutGuide, "화면 연출 그림의 화면 비율 가이드 보이기 · 숨기기 — 흰 = 화면 100F(16:9), 하늘 = 16:10, 주황 = 21:9, 캔버스 끝 = 110F(흐르기 · 흔들림 여유)");
            _bgBtn = MenuItem(viewMenu, "배경: 어두운 체크", CycleBg, "작업 창 배경 바꾸기 — 어두운 체크 · 밝은 체크 · 흰색 · 검정");
            var sep = new VisualElement(); sep.AddToClassList("wb-sep"); hd.Add(sep);
            _fileChip = Btn(hd, "", OpenFiles, "눌러서 다른 그림 열기 · 새로 만들기");
            _fileChip.AddToClassList("wb-chip");
            _saveState = Lbl(hd, "", "wb-state");
            var hdGap = new VisualElement(); hdGap.style.flexGrow = 1; hd.Add(hdGap);
            Btn(hd, "? 도움말", () => _helpBox.style.display = _helpBox.resolvedStyle.display == DisplayStyle.None ? DisplayStyle.Flex : DisplayStyle.None, "단축키 · 작업 순서");
            var gameExportBtn = Btn(hd, "게임에 넣기", GameExport, "지금 그림을 게임에 넣기 — 캐릭터 동작은 메인 애니메이션 클립으로, 압축 패턴 그림은 고화질 그림 폴더로");
            gameExportBtn.AddToClassList("wb-blue");
            Btn(hd, "저장", OpenSaveDlg, "작업 원본(PSD) 저장 — 창에서 미리 보고 저장 · 저장 폴더 열기(Ctrl+S = 창 없이 바로 저장)", "ae-btn--main");
            if (!full) Btn(hd, "닫기 (F3)", Hide, "닫기(자동 저장)");
            //머리 줄은 되도록 한 줄로 둔다. 자리가 모자라면 파일 칩(… 줄임)과 저장 상태(긴 문구, 짧은 문구, 점만 순)만 줄어든다.
            //점만 남겨도 안 들어갈 만큼 좁을 때만 단추가 잘리지 않게 두 줄로 접는다. 계산은 FitSaveState가 한다
            hd.style.flexWrap = Wrap.NoWrap;
            foreach (var c in hd.Children()) c.style.flexShrink = 0;
            hdGap.style.flexShrink = 1;
            _fileChip.style.flexShrink = 1;
            _fileChip.style.minWidth = FileChipMinWidth;
            _fileChip.style.overflow = Overflow.Hidden;
            _fileChip.style.whiteSpace = WhiteSpace.NoWrap;
            _fileChip.style.textOverflow = TextOverflow.Ellipsis;
            _saveState.style.overflow = Overflow.Hidden;
            _saveState.style.whiteSpace = WhiteSpace.NoWrap;
            _hdBar = hd;
            hd.RegisterCallback<GeometryChangedEvent>(_ => FitSaveState());
            _helpBox = El(Root, "ae-help");
            _helpBox.style.display = DisplayStyle.None;
            foreach (var line in HelpLines) Lbl(_helpBox, line, "ae-help-l");

            var body = El(Root, "ae-body");

            var toolSv = new ScrollView(ScrollViewMode.Vertical) { verticalScrollerVisibility = ScrollerVisibility.Hidden, horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            toolSv.AddToClassList("ae-tools");
            body.Add(toolSv);
            _toolCol = toolSv;                              //도구가 많아 세로가 모자라면 휠로 내림
            foreach (var (t, n, tip) in new[] {
                (Tool.Pen, "펜", "펜 (B) · Alt 누른 채 클릭 = 스포이드 · S/D = 도구 위아래"), (Tool.Eraser, "지우개", "지우개 (E)"), (Tool.Picker, "스포이드", "스포이드 (I)"),
                (Tool.Fill, "채우기", "채우기 (G)"),
                (Tool.Blend, "톤 잇기", "톤 잇기 (Shift+B) · 두 톤의 경계를 문지르면 중간색(또는 디더)으로 이어 줌 — 흐리게가 아니라 또렷한 픽셀로 · 브러시 안에서 가장 많은 두 색을 알아서 찾음"),
                (Tool.LassoFill, "올가미 칠", "올가미 칠하기 (Shift+A) · 끌어서 그린 모양을 지금 색으로 채움 · Alt 누른 채 클릭 = 스포이드"),
                (Tool.LassoErase, "올가미 지움", "올가미 지우기 (Shift+E) · 끌어서 그린 모양 안을 지움"),
                (Tool.Line, "직선", "직선 (L)"), (Tool.Rect, "사각", "사각 (U) · Shift = 채운 사각"),
                (Tool.SelRect, "사각선택", "사각 선택 (R) · 끌 때마다 더해짐(겹쳐 선택) · Alt+끌기 = 그 부분 빼기 · 그냥 누르면 해제"),
                (Tool.Lasso, "올가미", "올가미 (A) · 끌어서 그린 모양대로 선택 · 끌 때마다 더해짐 · Alt+끌기 = 그 부분 빼기 · 그냥 누르면 해제"),
                (Tool.Poly, "꺾은선", "꺾은선 선택 (Q) · 닫을 때마다 더해짐 · Alt+첫 점 = 빼기 · 누를 때마다 꼭짓점 · 처음 점 · 두 번 누르기 · Enter = 닫기 · Backspace = 점 하나 빼기"),
                (Tool.Hand, "손", "손 (H) · Space+드래그 · 오른쪽 드래그") })
            {
                var tt = t;
                _toolBtns[t] = Btn(_toolCol, n, () => SetTool(tt), tip, "ae-tool");
            }
            Btn(_toolCol, "변형", BeginTransform, "자유 변형 (Ctrl+T) — 선택한 그림(없으면 고른 칸 전체) · 안 = 옮기기 · 모서리 = 크기(Shift = 자유) · 변 = 한쪽 · Alt = 가운데 기준 · Enter 확정 · Esc 취소", "ae-tool");
            Lbl(_toolCol, "굵기", "ae-k");
            var br = El(_toolCol, "ae-tool-pair");
            Btn(br, "−", () => { _brush = Math.Max(1, _brush - 1); Refresh(); }, "굵기 줄이기 (Z)");
            Btn(br, "+", () => { _brush = Math.Min(16, _brush + 1); Refresh(); }, "굵기 늘리기 (X)");
            _brushLabel = Lbl(_toolCol, "1px", "ae-k");
            //톤 잇기 설정
            Lbl(_toolCol, "톤 잇기", "ae-k");
            _toneModeBtn = Btn(_toolCol, "", () => { ToneMix.Mode = ToneMix.Mode + 1; ToneUi(); }, "중간색(계단) → 디더(점 섞기) → 명도 잇기(색은 그대로 · 밝기만 넓게)", "ae-tool");
            _toneAmtBtn = Btn(_toolCol, "", () =>
            {
                if (ToneMix.Mode == 0) ToneMix.Steps = ToneMix.Steps % 3 + 1;
                else if (ToneMix.Mode == 1) ToneMix.Dither = ToneMix.Dither == 25 ? 50 : ToneMix.Dither == 50 ? 75 : 25;
                else ToneMix.LumLevels = ToneMix.LumLevels >= 5 ? 3 : ToneMix.LumLevels + 1;
                ToneUi();
            }, "중간색 단계(1 · 2 · 3) · 디더 농도(25 · 50 · 75%) · 명도 단계(3 · 4 · 5)", "ae-tool");
            _toneHueBtn = Btn(_toolCol, "", () =>
            {
                if (ToneMix.Mode == 2) ToneMix.LumDither = !ToneMix.LumDither;
                else ToneMix.HueShift = ToneMix.HueShift > 0 ? 0 : 12;
                ToneUi();
            }, "중간색 · 디더: 색조 이동(어두운 쪽 차갑게 · 밝은 쪽 따뜻하게) / 명도 잇기: 단계 사이 4×4 점 섞기", "ae-tool");
            _toneSnapBtn = Btn(_toolCol, "", () =>
            {
                if (ToneMix.Mode == 2) ToneMix.LumChroma = !ToneMix.LumChroma;
                else ToneMix.Snap = !ToneMix.Snap;
                ToneUi();
            }, "중간색 · 디더: 팔레트에 맞추기 / 명도 잇기: 중간 톤 채도 살리기", "ae-tool");
            ToneUi();
            _mirrorBtn = Btn(_toolCol, "대칭", () => { _mirror = !_mirror; Refresh(); }, "좌우 대칭 (M)", "ae-tool");
            _gridBtn = Btn(_toolCol, "격자", ToggleGrid, "픽셀 격자 켜기 · 끄기", "ae-tool");
            _pickPenBtn = Btn(_toolCol, "찍고→펜", () => { _pickToPen = !_pickToPen; PlayerPrefs.SetInt("mori.editor.pickToPen", _pickToPen ? 1 : 0); Refresh(); },
                "켜면: 스포이드로 색을 찍거나 색을 고르면 펜으로 바뀜 · 끄면(기본): 쓰던 도구 그대로", "ae-tool");
            var zm = El(_toolCol, "ae-tool-pair");
            Btn(zm, "−", () => Zoom(-1, null), "축소 (Ctrl+− · 휠)");
            Btn(zm, "+", () => Zoom(1, null), "확대 (Ctrl+= · 휠)");
            Btn(_toolCol, "맞춤", () => { FitZoom(); Layout(); }, "화면에 맞추기", "ae-tool");
            Btn(_toolCol, "되돌리기", Undo, "Ctrl+Z", "ae-tool");
            Btn(_toolCol, "다시", Redo, "Ctrl+Y · Ctrl+Shift+Z", "ae-tool");

            var main = El(body, "ae-main");
            _view = El(main, "ae-view");
            _view.RegisterCallback<WheelEvent>(e => { Zoom(e.delta.y < 0 ? 1 : -1, e.localMousePosition); e.StopPropagation(); });
            _view.RegisterCallback<PointerDownEvent>(HandlePointerDown);
            _view.RegisterCallback<PointerMoveEvent>(HandlePointerMove);
            _view.RegisterCallback<PointerUpEvent>(HandlePointerUp);
            _view.RegisterCallback<GeometryChangedEvent>(_ => { if (Open) Layout(); });
            _canvasHost = new VisualElement { pickingMode = PickingMode.Ignore };
            _canvasHost.style.position = Position.Absolute;
            _view.Add(_canvasHost);
            _checker = Abs(_canvasHost);
            _checker.style.backgroundRepeat = new BackgroundRepeat(Repeat.Repeat, Repeat.Repeat);
            _checker.style.backgroundSize = new BackgroundSize(new Length(128, LengthUnit.Pixel), new Length(128, LengthUnit.Pixel));
            _checker.style.backgroundPositionX = new BackgroundPosition(BackgroundPositionKeyword.Left);
            _checker.style.backgroundPositionY = new BackgroundPosition(BackgroundPositionKeyword.Top);
            ApplyBg();
            for (int i = 0; i < 6; i++) _onionEls.Add(Abs(_canvasHost));
            _rigBackEl = Abs(_canvasHost);
            _img = Abs(_canvasHost);
            _rigFrontEl = Abs(_canvasHost);
            foreach (var v in new[] { _rigBackEl, _rigFrontEl }) v.pickingMode = PickingMode.Ignore;      //빈 칸 — 어니언을 그림 앞 · 뒤에 놓는 기준점
            ApplyOnionOrder();
            _gridEl = Abs(_canvasHost); _gridEl.generateVisualContent += DrawGrid;
            _selEl = Abs(_canvasHost); _selEl.generateVisualContent += DrawSel;
            _overlay = Abs(_canvasHost); _overlay.generateVisualContent += DrawOverlay;
            foreach (var v in new[] { _checker, _img, _gridEl, _selEl, _overlay }.Concat(_onionEls)) v.pickingMode = PickingMode.Ignore;
            //좌표 줄: 왼쪽 = 좌표 · 확대 …, 오른쪽 = 알림(그림 칸 바깥 아래에 붙은 꼬리표. 생성자 끝에서 넣는다)
            _infoRow = new VisualElement();
            _infoRow.AddToClassList("ae-info-row");
            main.Add(_infoRow);
            _view.style.marginBottom = 0;
            _info = Lbl(_infoRow, "", "ae-note");
            _info.AddToClassList("ae-info");
            BuildTransformBar(main);

            //타임라인 조작
            var pc = El(main, "ae-wrap");
            Btn(pc, "|◀", () => GoToFrame(0), "첫 프레임");
            Btn(pc, "◀", () => GoToFrame(_frameIndex - 1), "이전 프레임 ( , )");
            _playBtn = Btn(pc, "▶ 재생", TogglePlay, "재생 · 정지 (Space)");
            Btn(pc, "▶", () => GoToFrame(_frameIndex + 1), "다음 프레임 ( . )");
            Btn(pc, "▶|", () => GoToFrame(_frames.Count - 1), "마지막 프레임");
            //보기 메뉴와 같은 단추를 바로 누를 수 있게 재생 줄에도 둔다
            _pivotMarkBtn2 = Btn(pc, "기준점", TogglePivotMark, "기준점 표시 켜기 · 끄기 — 분홍 = 가운데 기준, 초록 = 발밑 기준 (보기 메뉴와 같음)");
            _loopBtn = Btn(pc, "반복", () => { _loop = !_loop; _once = !_loop; _dirty = true; PushLive(); Refresh(); }, "반복 재생 / 한 번만(마지막에서 멈춤) — 게임에도 그대로");
            Lbl(pc, "길이", "ae-k");
            _durField = Int(pc, 6);
            _durField.tooltip = "이 프레임 길이(프레임 수)";
            _durField.RegisterValueChangedCallback(e => { int v = e.newValue; SetDur(_ => v); });          //고른 프레임 모두
            Lbl(pc, "f", "ae-k");
            Lbl(pc, "기준", "ae-k");
            _fpsField = Int(pc, 60);
            _fpsField.tooltip = "기준 fps — 1f 의 길이(60 = 1f ≈ 17ms)";
            _fpsField.RegisterValueChangedCallback(e => { _fps = Mathf.Clamp(e.newValue, 1, 240); _dirty = true; PushLive(); RefreshTime(); RebuildTimeline(); });
            Lbl(pc, "fps", "ae-k");
            _timeInfo = Lbl(pc, "", "ae-time");

            var fc = El(main, "ae-wrap");
            Lbl(fc, "프레임", "ae-k");
            Btn(fc, "+ 프레임", () => AddFrame(_frames.Count - 1, false), "끝에 빈 프레임 추가");
            Btn(fc, "삽입", () => AddFrame(_frameIndex, false), "지금 프레임 뒤에 빈 프레임");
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
            _alignBtn2 = Btn(lc, "몸통 정렬", AlignLayer, "이 레이어의 모든 프레임을 자동 정렬(지금 프레임 기준) — 방식(발밑 · 몸통)은 가져오기 칸의 ‘정렬:’ 버튼으로 고름 · 되돌리기 가능");
            //어니언(이전 · 다음 프레임 비쳐 보기) — 이전 = 빨강 · 다음 = 파랑, 멀수록 옅게
            var oc = El(main, "ae-wrap");
            Lbl(oc, "어니언", "ae-k");
            _onionBtn = Btn(oc, "켬", () => { _onion = !_onion; OnionChanged(); }, "이전 프레임(빨강) · 다음 프레임(파랑) 비쳐 보기");
            _onionPrevSwatch = Swatch(oc, 1); Lbl(oc, "이전", "ae-k"); _onionPrevField = Int(oc, _onionPrev);
            _onionPrevField.tooltip = "이전 프레임 몇 장(0 ~ 3) — 빨강";
            _onionPrevField.RegisterValueChangedCallback(e => { _onionPrev = Mathf.Clamp(e.newValue, 0, 3); OnionChanged(); });
            _onionNextSwatch = Swatch(oc, 2); Lbl(oc, "다음", "ae-k"); _onionNextField = Int(oc, _onionNext);
            _onionNextField.tooltip = "다음 프레임 몇 장(0 ~ 3) — 파랑";
            _onionNextField.RegisterValueChangedCallback(e => { _onionNext = Mathf.Clamp(e.newValue, 0, 3); OnionChanged(); });
            _onionStyleBtn = Btn(oc, "윤곽선", NextOnionStyle,
                "보기 방식 — 윤곽선(테두리만 · 지금 그림을 거의 안 가림) · 명암 경계선(테두리 + 밝고 어두운 면이 나뉘는 곳의 선) · 실루엣(한 색으로 채움) · 단색 명암(원래 색 대신 빨강 · 파랑 한 색의 밝고 어두움 — 형태 · 명암은 보이고 지금 그림과 안 섞임) · 예전 합성(원래 색에 빨강 · 초록, 지금 그림 아래 — 처음 고르면 ‘아래에’ 로)");
            _onionSoloPrevBtn = Btn(oc, "이전만", () => { _onionSolo = _onionSolo == 1 ? 0 : 1; OnionChanged(); }, "이전 프레임(빨강)만 보기 — 다시 누르면 둘 다");
            _onionSoloNextBtn = Btn(oc, "다음만", () => { _onionSolo = _onionSolo == 2 ? 0 : 2; OnionChanged(); }, "다음 프레임(파랑)만 보기 — 다시 누르면 둘 다");
            _onionHoldBtn = Btn(oc, "누르고 보기", ToggleOnionHold,
                "어니언 보기 키(기본 3 이전 · 4 다음 · 5 전부)의 방식 — 누르고 보기 = 누르는 동안만 보이고 떼면 원래대로 · 계속 보기 = 누를 때마다 켜고 끔. 단축키 기본 6");
            _onionPosBtn = Btn(oc, "위에", () => { _onionOver = !_onionOver; OnionChanged(); }, "위에 = 지금 그림 위에 겹쳐(칠해도 안 가려짐) · 아래에 = 지금 그림 밑에 깔림");
            Lbl(oc, "진하기 %", "ae-k"); _onionAlphaField = Int(oc, _onionAlpha);
            _onionAlphaField.tooltip = "가장 가까운 프레임의 진하기(10 ~ 100) — 멀수록 옅어져요";
            _onionAlphaField.RegisterValueChangedCallback(e => { _onionAlpha = Mathf.Clamp(e.newValue, 10, 100); OnionChanged(); });
            //색 고르기 줄(색 견본을 누르면 열림)
            _onionPick = El(main, "ae-wrap");
            _onionPick.style.display = DisplayStyle.None;
            BuildOnionPick();

            _tlScroll = new ScrollView(ScrollViewMode.VerticalAndHorizontal)
            {
                horizontalScrollerVisibility = ScrollerVisibility.Auto,
                verticalScrollerVisibility = ScrollerVisibility.Auto,
            };
            _tlScroll.AddToClassList("ae-tl-sv");
            main.Add(_tlScroll);
            _timeline = new VisualElement();
            _timeline.AddToClassList("ae-tl");
            _tlScroll.Add(_timeline);
            HookTimelinePan();

            //‘캐릭터가 이 동작 고정’ 단추는 줄을 따로 차지하지 않게 타임라인 칸 바로 위 오른쪽 구석에 얹는다.
            //타임라인 오른쪽에 빈자리를 두어, 프레임이 많아도 옆으로 굴리면 단추 밑에서 빠져나온다
            _tlBox = new VisualElement();
            _tlBox.style.flexShrink = 0;
            main.Insert(main.IndexOf(_tlScroll), _tlBox);
            _tlBox.Add(_tlScroll);
            var opt = El(_tlBox, "ae-row");          //아래에서 레이어 속성 줄 오른쪽 끝으로 옮긴다
            opt.style.marginBottom = 0;
            _pinBtn = Btn(opt, "캐릭터가 이 동작 고정", () => { Pin = !Pin; Refresh(); }, "실제 플레이어가 이 동작(고른 프레임)을 보여 줘요 · 연출 탭 순간 미리보기 중엔 그쪽이 우선");

            //색: 떠 있는 ‘컬러’ 창. 어디든 옮기고 접을 수 있고, 작업실에서는 오른쪽 아래가 처음 자리다(FloatColorsIn).
            //옆 칸이 없어진 만큼 그림 칸이 넓어진다(높은 해상도 그림용)
            BuildColorWindow();
            _colors = new ColorPanel(_colorBody);
            //색을 바꾸면 펜으로 — ‘찍고→펜’ 을 켰을 때만(기본 끔: 고른 도구 그대로)
            ToneUi();                                   //색 패널이 생긴 뒤 색 계단 색조 이동을 맞춤
            _colors.OnChanged += () => { if (_pickToPen && (_tool == Tool.Eraser || _tool == Tool.Picker || _tool == Tool.Hand || _tool == Tool.LassoErase || IsSelTool(_tool))) SetTool(Tool.Pen); };

            //레이어 속성: 타임라인 바로 위 한 줄(클립 스튜디오의 레이어 팔레트 머리처럼)
            _rowProps = new VisualElement(); _rowProps.AddToClassList("ae-wrap"); main.Insert(main.IndexOf(_tlBox), _rowProps);
            PackControlRows(main);
            Lbl(_rowProps, "레이어", "ae-k");
            //안쪽 묶음 없이 한 줄에 바로 늘어놓는다. 묶음으로 두면 접히며 아래가 타임라인에 가려진다
            _rowName = new TextField(); _rowName.AddToClassList("ae-text"); _rowProps.Add(_rowName);
            _rowName.style.flexGrow = 0; _rowName.style.width = 96; _rowName.style.minWidth = 60;
            //이름 칸은 표시(프리팹, 그릴 곳)를 뺀 이름만 보이고 고친다. 고쳐도 표시는 그대로 남는다
            _rowName.RegisterCallback<FocusOutEvent>(_ => { if (CurRow != null && !_readOnly && _rowName.value.Trim() != KitLayerExport.LayerName(CurRow.Name) && _rowName.value.Trim().Length > 0) { SnapStruct(); CurRow.Name = UniqueRowName(KitLayerExport.RenameKeepingTags(CurRow.Name, _rowName.value.Trim()), CurRow); _rowName.SetValueWithoutNotify(KitLayerExport.LayerName(CurRow.Name)); _dirty = true; RebuildTimeline(); } });
            _visBtn = Btn(_rowProps, "보임", () => { if (CurRow == null) return; bool v = !CurRow.Visible; RowProp(r => r.Visible = v); }, "보이기 · 숨기기(고른 레이어 모두)");
            _lockBtn = Btn(_rowProps, "잠금", () => { if (CurRow == null) return; bool v = !CurRow.Locked; RowProp(r => r.Locked = v); }, "잠그면 그려지지 않음(고른 레이어 모두)");
            _clipBtn = Btn(_rowProps, "클리핑", () => { if (CurRow == null) return; bool v = !CurRow.Clip; RowProp(r => r.Clip = v); }, "아래 레이어에 클리핑(고른 레이어 모두)");
            //이 레이어를 본체와 따로(레이어 프리팹) 게임에 넣어서 레이어마다 라이트와 볼륨을 고를 수 있게 한다. 표시는 이름 끝에 ‘· 프리팹’으로 저장해서 포토샵에서도 남는다
            _prefabBtn = Btn(_rowProps, "프리팹", () => { if (CurRow == null) return; bool v = !KitLayerExport.IsPrefabLayer(CurRow.Name); RowProp(r => r.Name = UniqueRowName(KitLayerExport.WithPrefabTag(r.Name, v), r)); RebuildTimeline(); }, "켜면 이 레이어는 본체 클립에서 빠지고 ‘레이어 프리팹’ 으로 따로 게임에 들어가요 — 프리팹에서 레이어마다 라이트 · 볼륨을 고를 수 있어요(고른 레이어 모두)");
            //그릴 곳(정렬 레이어)은 본체, 이펙트 뒤(Effect Back, _1, _2), 이펙트 앞(Effect, _1, _2) 중에서 고른다. 이펙트를 고르면 씬 조명 대신 자체 조명만 받고(공격 이펙트와 같이 쓰는 Effect는 씬 조명) ‘프리팹’도 켜진다
            var depthMenu = Menu(_rowProps, "그릴 곳");
            _depthBtn = _menus[_menus.Count - 1].trigger;
            _depthBtn.tooltip = "이 레이어를 게임에서 어느 정렬 레이어에 그릴지(고른 레이어 모두) — 이펙트 레이어는 씬 조명(글로벌 라이트) 대신 자체 조명만 받아요. Effect는 공격 이펙트와 같이 써서 씬 조명을 받아요";
            for (int di = 0; di < DepthLabels.Length; di++)
            {
                var depth = (InGame.Fx.SpriteLayerSet.Depth)di;
                MenuItem(depthMenu, DepthLabels[di], () => { if (CurRow == null) return; RowProp(r => r.Name = UniqueRowName(KitLayerExport.WithDepth(r.Name, depth), r)); RebuildTimeline(); }, di == 0 ? "본체와 같은 곳(씬 조명을 받음)" : "이 정렬 레이어에 그리고 자체 조명만 받아요");
            }
            Lbl(_rowProps, "불투명도", "ae-k");
            _rowOpacityField = Int(_rowProps, 100);
            _rowOpacityField.RegisterValueChangedCallback(e => { if (CurRow == null || _readOnly) return; double v = Mathf.Clamp(e.newValue, 0, 100) / 100.0; RowProp(r => r.Opacity = v); });
            Lbl(_rowProps, "%", "ae-k");
            //레이어 통째 복사 · 끼워 넣기
            Btn(_rowProps, "레이어 복사", CopyLayers, "고른 레이어들을 모든 프레임 그림까지 통째로 복사(Ctrl+Alt+C) — 여러 개는 타임라인 레이어 이름을 Ctrl · Shift+누르기");
            Btn(_rowProps, "레이어 붙여넣기", PasteLayers, "복사한 레이어들을 지금 레이어 위에 끼워 넣기(Ctrl+Alt+V) — 다른 동작에도. 프레임이 모자라면 보탬 · 이어 쓰던 칸도 그대로");
            //‘캐릭터가 이 동작 고정’: 타임라인 칸 바깥, 바로 위 줄의 오른쪽 끝
            _rowProps.style.flexGrow = 1;
            _rowProps.style.alignSelf = Align.Stretch;
            _rowProps.style.alignContent = Align.FlexEnd;
            _rowProps.Add(opt);
            _rowProps.style.marginBottom = 0;
            opt.style.marginLeft = StyleKeyword.Auto;
            opt.style.alignSelf = Align.FlexEnd;
            //타임라인 칸 위 테두리에 붙은 꼬리표 모양(아래 테두리 · 아래 모서리 없음. 모양은 KitStage.uss)
            opt.AddToClassList("ae-pin-tab");

            BuildFileDialog();
            BuildCanvasDialog();

            //가져오기: 창으로(파일 ▸ 가져오기). Fight/import 폴더의 PNG · JPG · PSD
            _importListDlg = Dlg("가져오기", 680, out var importCard);
            Sec(importCard, "가져오기", "import 폴더에 그림(PNG · JPG · PSD)을 넣고 ‘가져오기…’ — 창에서 넣는 방식 · 칸 · 맞추기 · 정렬을 고르고 미리 보며 가져와요. PNG 를 폴더째 넣으면 한 장씩 새 프레임으로 들어가요");
            var ib = El(importCard, "ae-wrap");
            Btn(ib, "폴더 열기", () => { Directory.CreateDirectory(ImportDir); Application.OpenURL("file:///" + ImportDir.Replace('\\', '/')); BuildImports(); }, "탐색기에서 import 폴더 열기 — 여기에 파일을 넣으세요");
            Btn(ib, "새로 고침", BuildImports, "목록 다시 읽기");
            _hiddenBtn = Btn(ib, "뺀 것 보기", () => { _showHidden = !_showHidden; BuildImports(); }, "목록에서 뺀 파일도 보기(다시 넣기)");
            Btn(ib, "파일 고르기…", PickFile, "다른 곳의 파일을 골라 import 폴더로 복사(에디터에서만)");
            var importScroll = new ScrollView(ScrollViewMode.Vertical); importScroll.style.maxHeight = 520; importCard.Add(importScroll);
            _importList = El(importScroll, "ae-col");
            BuildImportDialog();
            BuildExportDialog();
            BuildSaveDialog();

            //파일 · 프레임 · 레이어 · 크기 알림: 좌표 줄 오른쪽, 그림 칸 아래에 붙은 꼬리표(한 줄 · 오른쪽 정렬. 모양은 KitStage.uss)
            _status = Lbl(_infoRow, "", "ae-status");
            _status.AddToClassList("ae-status--tag");
            LoadKeys();
        }
        #endregion

        #region Public
        /// <summary>흐름 그림(준비 · 긴 대기 · 연결)은 한 번만 재생이 기본.</summary>
        internal static bool FlowOnce(string k) =>
            k.Contains("-ready") || k.Contains("-idle-long") || k.EndsWith("-land") || k.EndsWith("-stop") || k.EndsWith("-start") || k == "hero-doublejump" || k == "hero-counter-hit" || k == "hero-counter-crash" || k == "ally-shoot" || k == "ally-shoot-strong"
            || FlowTable.Rows.Any(r => r.Anim == k);

        /// <summary>파일 목록에 보일 모든 이름(기본 상태 + 자유 프리셋 + 연결 표의 그림).</summary>
        internal static IEnumerable<string> KnownNames() =>
            States.Concat(LoadCustom()).Concat(FlowTable.Rows.Select(r => r.Anim)).Concat(ArtLib.Files().Select(f => f.key)).Distinct();

        public void Show()
        {
            Open = true;
            Root.style.display = DisplayStyle.Flex;
            Root.BringToFront();
            BuildFiles();
            BuildImports();
            if (_key == null) OpenKey("hero-idle");
            else { PushLive(); Refresh(); }
            Root.Focus();
        }

        public void Hide()
        {
            if (_dirty) Save();
            _play = false;
            Open = false;
            Root.style.display = DisplayStyle.None;
            ArtLib.ClearLive(_key);
            OnClosed?.Invoke();
        }

        public void Toggle() { if (Open) Hide(); else Show(); }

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

        /// <summary>바뀐 게 있으면 저장(킷을 닫거나 플레이를 멈출 때).</summary>
        public void SaveIfDirty() { WaitSave(); if (_dirty && _key != null && !_readOnly) Save(); }

        public void Tick(float dt)
        {
            if (SaveOpen) SaveDlgTick(dt);
            //뒤에서 하던 자동 저장이 끝났으면 마무리한다
            PollSave();
            if (!Open) return;
            Flush();                 //이번 화면에 그린 조각들을 한 번에
            TickAutoSave();          //손을 떼고 잠깐 뒤 자동 저장
            TickArrows(dt);          //방향키 연속 이동
            PollKeys();              //화면 키 이벤트가 빠졌을 때(한글 입력기 등) 단축키 보조
            //스페이스를 뗀 소식을 놓쳐 ‘손’ 상태로 굳으면 클릭이 전부 화면 이동이 됨 → 실제 키 상태로 바로잡음
            if (_spaceHeld && Keys.CanPoll && !Keys.Held(Keys.K.Space)) _spaceHeld = false;
            //버튼을 눌러 타임라인을 다시 만들면 포커스가 사라짐 → 편집기로 되돌림(미리보기 조작 · 글 입력 중이 아닐 때)
            if (!KeysOff && Root.panel != null && Root.resolvedStyle.display != DisplayStyle.None)
            {
                var fe = Root.panel.focusController?.focusedElement as VisualElement;
                if (fe == null || fe.panel == null) Root.Focus();
            }
            TickTransform();                //옮기기(한 화면에 한 번)
            TickOnion();             //어니언 윤곽선 · 실루엣
            CatchUp();               //미뤄 둔 프레임
            if (_play && _frameTex.Count > 0)
            {
                _playMs += dt * 1000f;
                float total = 0; for (int i = 0; i < _frames.Count; i++) total += MsOf(i);
                float t = _loop ? Mathf.Repeat(_playMs, Mathf.Max(1, total)) : Mathf.Min(_playMs, total - 0.001f);
                int f = 0;
                for (; f < _frames.Count - 1; f++) { if (t < MsOf(f)) break; t -= MsOf(f); }
                if (f != _frameIndex) { _frameIndex = f; if (_frameIndex < _stale.Count && _stale[_frameIndex]) ComposeFrame(_frameIndex); ShowTex(_img, _frameTex[_frameIndex], 1, Color.white); RefreshTime(); RebuildTimeline(); }
                if (!_loop && _playMs >= total) { _play = false; Refresh(); }
            }
        }

        /// <summary>Esc 처리: 단축키 바꾸는 중이면 취소, 단축키 창이 열려 있으면 닫기. 처리했으면 true.</summary>
        public bool BackHandled()
        {
            if (_renameTf != null) { _cancelRename?.Invoke(); return true; }
            if (_transform != null) { CancelTransform(); return true; }
            if (_poly != null) { _poly = null; _overlay.MarkDirtyRepaint(); return true; }
            if (_selecting) { _selecting = false; _lasso.Clear(); _overlay.MarkDirtyRepaint(); return true; }
            if (_capId != null) { _capId = null; BuildKeys(); Say("단축키 바꾸기 취소"); return true; }
            if (_keyPanel != null && _keyPanel.style.display == DisplayStyle.Flex) { _keyPanel.style.display = DisplayStyle.None; return true; }
            if (_impDlg != null && _impDlg.style.display == DisplayStyle.Flex) { CloseImport(); return true; }
            if (ExportOpen) { CloseExport(); return true; }
            if (SaveOpen) { CloseSaveDlg(); return true; }
            return false;
        }
        #endregion

        #region Private - UI Helper
        private static VisualElement El(VisualElement p, string cls) { var v = new VisualElement(); v.AddToClassList(cls); p.Add(v); return v; }
        private static Label Lbl(VisualElement p, string t, string cls) { var l = new Label(t); l.AddToClassList(cls); p.Add(l); return l; }

        private static Button Btn(VisualElement p, string t, Action a, string tip = null, string extra = null)
        {
            var b = new Button(a) { text = t };
            if (tip != null) b.tooltip = tip;
            b.AddToClassList("ae-btn");
            if (extra != null) b.AddToClassList(extra);
            p.Add(b);
            return b;
        }

        private static IntegerField Int(VisualElement p, int v) { var f = new IntegerField { value = v }; f.AddToClassList("ae-int"); p.Add(f); return f; }

        private static VisualElement Abs(VisualElement p)
        {
            var v = new VisualElement();
            v.style.position = Position.Absolute;
            v.style.left = 0; v.style.top = 0; v.style.right = 0; v.style.bottom = 0;
            p.Add(v);
            return v;
        }

        private static void Sec(VisualElement p, string t, string d) { Lbl(p, t, "ae-sec"); if (d != null) Lbl(p, d, "ae-note"); }
        private void Say(string s) { _status.text = s; }
        #endregion
    }
}
#endif
