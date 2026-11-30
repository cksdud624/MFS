using System.Collections.Generic;
using InGame.Component;
using InGame.Context;
using UnityEngine;
using UnityEngine.UIElements;
using static Common.GameDefine;

namespace InGame.Battle
{
    /// <summary>
    /// 결투 화면 연출 · 정보 (mori-kit 결투 미리보기의 StageDraw · PreviewHud를 메인으로 옮긴 것). 게임 화면 위에 UI 툴킷 판 하나로 얹힌다.
    ///  · 표식 층: 스턴 · 경직 중 머리 위 도는 별, 카운터 자세 방패 고리, 결투자 예고(뒤 빛 · 머리 위 종류 표식 · 박 점 · 줄어드는 원),
    ///            크래시 타이밍 링, 무적 고리, 결투자 반격 횟수 마름모(발밑), 화면 아래 마디 박 점
    ///  · 이펙트 층(BattleFxField): 맞음 불꽃, 카운터 성공 고리 · 빛줄기, 크래시, 월 바운스, 반격당함 X …
    ///  · 글자 알림(데미지 숫자 · 피하는 법 · 카운터! …), 큰 알림(맵 패턴 · 페이즈 · K.O.), 맞을 때 화면 가장자리 붉게
    ///  · 화면 정보: HP 카드, 결투자 체력바 · 상태, 콤보, 대쉬 · 카운터 · 궁극기 행
    /// 모양 · 색은 킷 스타일시트(MoriStage.uss)와 킷 색 약속(StageLook)을 그대로 쓴다. 플레이어가 생길 때 만들어진다 (KitFxBridge)
    /// </summary>
    public class BattleStageView : MonoBehaviour
    {
        #region Types
        private struct PopItem
        {
            public Label Label;
            public float Age;
            public Vector2 At;
            public float Size;
        }
        #endregion

        #region Fields
        //mori-kit StageLook 색 약속
        public static readonly Color ColAttack = new(0.25f, 0.88f, 1f);
        public static readonly Color ColCounter = new(1f, 0.32f, 0.86f);
        public static readonly Color ColDash = new(1f, 0.80f, 0.22f);
        public static readonly Color ColJump = new(0.58f, 1f, 0.32f);
        public static readonly Color ColHurt = new(1f, 0.25f, 0.3f);
        public static readonly Color ColStance = new(0.56f, 0.52f, 1f);
        public static readonly Color ColGold = new(1f, 0.82f, 0.3f);
        public static readonly Color ColSoft = new(0.82f, 0.85f, 0.92f);
        public static readonly Color ColMagenta = new(1f, 0.32f, 0.86f);

        private static BattleStageView _instance;
        private PanelSettings _panel;
        private UIDocument _document;
        private VisualElement _root, _marks, _pops, _hurtEdge, _banner, _hud;
        private BattleFxField _fx;
        private Label _bannerTitle, _bannerSub;
        private float _bannerAge = 99f, _bannerDuration = 2f, _hurtAlpha;
        private readonly List<PopItem> _popItems = new();
        //박 맞추기 수치 표시 (F9)
        private VisualElement _readoutBox;
        //마지막 넉백 기록 (PhysicsController가 남긴다. F9 수치 표시에 같이 보인다)
        public static string KnockReport = "넉백 기록 없음";
        private Label _readout;

        //화면 정보
        private Label _hpValue, _foeName, _waveLabel, _comboNumber, _comboKey;
        private VisualElement _hpFill, _foeFill, _comboBox;
        private Label _dashPips, _dashTime, _counterPips, _counterTime, _ultTime;
        private VisualElement _dashRow, _counterRow, _ultRow, _dashFill, _counterFill, _ultFill;
        private int _combo;
        private float _comboPop;
        //대쉬 · 카운터 · 궁극기가 쓸 수 있게 차오른 순간의 번쩍임 (1 → 0). 지난 값과 비교해 차오른 순간을 잡는다
        private float _dashFlash, _counterFlash, _ultFlash;
        private int _lastDashStack = -1, _lastCounterStack = -1;
        private bool _lastUltReady;

        //따라가는 오브젝트
        private ObjectContext _player, _boss;
        private Transform _playerTransform, _bossTransform;
        private int _playerHp = -1, _bossHp = -1;
        private float _lastBossHitTime = -1f;
        //결투자 기술 단계가 바뀌는 순간을 잡는다 (타격 번쩍)
        private BossMovePhase _lastMovePhase;
        #endregion

        #region Public
        public static BattleStageView Instance => _instance;
        //2026/11/30 : 작업 도구(킷 작업실)가 화면을 덮는 동안 전투 화면 정보(체력바 · 배너 · 알림)와 IMGUI 표시를 숨긴다. 도구가 켜고 끈다
        public static bool HiddenForTools { get; set; }

        public static void Ensure()
        {
            if (_instance != null) return;
            var go = new GameObject("BattleStageView");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<BattleStageView>();
        }

        /// <summary>플레이어를 따라간다 (HP 카드 · 별 · 방패 · 맞은 숫자)</summary>
        public static void RegisterPlayer(ObjectContext context, Transform target)
        {
            if (_instance == null || context == null) return;
            if (_instance._player != null) _instance._player.OnHpChanged -= _instance.HandlePlayerHp;
            _instance._player = context;
            _instance._playerTransform = target;
            _instance._playerHp = context.Hp;
            context.OnHpChanged += _instance.HandlePlayerHp;
        }

        /// <summary>결투자를 따라간다 (체력바 · 예고 · 별 · 데미지 숫자 · 페이즈 알림)</summary>
        public static void RegisterBoss(ObjectContext context, Transform target)
        {
            if (_instance == null || context == null) return;
            if (_instance._boss != null)
            {
                _instance._boss.OnHpChanged -= _instance.HandleBossHp;
                _instance._boss.OnPhaseChanged -= _instance.HandleBossPhase;
                _instance._boss.OnDead -= _instance.HandleBossDead;
            }
            _instance._boss = context;
            _instance._bossTransform = target;
            _instance._bossHp = context.Hp;
            context.OnHpChanged += _instance.HandleBossHp;
            context.OnPhaseChanged += _instance.HandleBossPhase;
            context.OnDead += _instance.HandleBossDead;
        }

        /// <summary>그 자리(월드)에 글자를 띄워 올린다 (mori-kit Pop)</summary>
        public static void Pop(Vector3 world, string text, Color color, float size = 1f)
        {
            if (_instance == null || string.IsNullOrEmpty(text) || !_instance.TryPanel(world, out var at)) return;
            _instance.AddPop(text, at, color, size);
        }

        /// <summary>큰 알림 (mori-kit Banner): 맵 패턴 · 페이즈 · K.O.</summary>
        public static void Banner(string title, string sub, float duration, bool warn)
        {
            if (_instance == null || _instance._banner == null) return;
            _instance._bannerTitle.text = title;
            _instance._bannerSub.text = sub;
            _instance._banner.EnableInClassList("sg-banner--warn", warn);
            _instance._banner.style.display = DisplayStyle.Flex;
            _instance._bannerAge = 0f;
            _instance._bannerDuration = duration;
        }

        /// <summary>큰 알림을 바로 걷는다 (다시 하기로 씬을 다시 열 때)</summary>
        public static void HideBanner()
        {
            if (_instance == null || _instance._banner == null) return;
            _instance._bannerAge = _instance._bannerDuration + 1f;
            _instance._banner.style.display = DisplayStyle.None;
            _instance._combo = 0;
        }

        /// <summary>맞을 때 화면 가장자리를 붉게 (mori-kit hurt)</summary>
        public static void Hurt(float alpha)
        {
            if (_instance == null) return;
            _instance._hurtAlpha = Mathf.Max(_instance._hurtAlpha, alpha);
        }

        /// <summary>플레이어 공격이 맞았다 (콤보를 올린다)</summary>
        public static void NoteHit()
        {
            if (_instance == null) return;
            _instance._combo++;
            _instance._comboPop = 1f;
            _instance._lastBossHitTime = Time.time;
        }

        /// <summary>이펙트 (월드 자리)</summary>
        public static void Sparks(Vector3 world, Color color, int count, float direction, float spread, float speedMin, float speedMax, float life, float size, bool streak, float gravity = 600f)
        {
            if (_instance == null || !_instance.TryPanel(world, out var at)) return;
            _instance._fx.Sparks(at, color, count, direction, spread, speedMin, speedMax, life, size, streak, gravity);
        }

        public static void Ring(Vector3 world, Color color, float r0, float r1, float duration, float width)
        {
            if (_instance == null || !_instance.TryPanel(world, out var at)) return;
            _instance._fx.Ring(at, color, r0, r1, duration, width);
        }

        public static void Rays(Vector3 world, Color color, int count, float length0, float length1, float duration, float width, float spin)
        {
            if (_instance == null || !_instance.TryPanel(world, out var at)) return;
            _instance._fx.Rays(at, color, count, length0, length1, duration, width, spin);
        }

        public static void HLine(Vector3 world, Color color, float half0, float half1, float duration, float width)
        {
            if (_instance == null || !_instance.TryPanel(world, out var at)) return;
            _instance._fx.HLine(at, color, half0, half1, duration, width);
        }

        public static void Cross(Vector3 world, Color color, float size, float duration)
        {
            if (_instance == null || !_instance.TryPanel(world, out var at)) return;
            _instance._fx.Cross(at, color, size, duration);
        }
        #endregion

        #region LifeCycle
        private void Awake()
        {
            //킷과 같은 판 설정 (1600 × 900 기준으로 맞춰 줄임, 게임 화면은 지우지 않고 위에 얹힘)
            var asset = Resources.Load<PanelSettings>("MoriPanel");
            _panel = asset != null ? Instantiate(asset) : ScriptableObject.CreateInstance<PanelSettings>();
            _panel.name = "Battle Stage Panel";
            var theme = Resources.Load<ThemeStyleSheet>("MoriTheme");
            if (theme != null) _panel.themeStyleSheet = theme;
            _panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            _panel.referenceResolution = new Vector2Int(1600, 900);
            _panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            _panel.match = 0.5f;
            _panel.clearColor = false;
            _panel.sortingOrder = BattleStageSortingOrder;

            _document = gameObject.AddComponent<UIDocument>();
            _document.panelSettings = _panel;
            _root = _document.rootVisualElement;
            _root.pickingMode = PickingMode.Ignore;
            foreach (var sheetName in new[] { "MoriUI", "MoriStage" })
            {
                var sheet = Resources.Load<StyleSheet>(sheetName);
                if (sheet != null) _root.styleSheets.Add(sheet);
            }
            var font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Sans KR", "NanumGothic", "Arial Unicode MS", "Arial" }, 16);
            if (font != null) _root.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromFont(font));

            _marks = Layer("bs-marks");
            _marks.generateVisualContent += DrawMarks;
            _fx = new BattleFxField();
            Stretch(_fx);
            _root.Add(_fx);
            _pops = Layer("sg-pops");
            _hurtEdge = Layer("bs-hurt");
            _hurtEdge.generateVisualContent += DrawHurtEdge;
            BuildHud();
            BuildBanner();
            BuildReadout();
            SetPicking(_root);
        }

        private void Update()
        {
            if (_root != null) _root.style.display = HiddenForTools ? DisplayStyle.None : DisplayStyle.Flex;
            //작업 도구가 텍스처를 주면 화면 대신 그 텍스처에 그린다 (킷 미리보기 칸)
            var toolTarget = ToolScreenTarget.Panel;
            if (_panel != null && _panel.targetTexture != toolTarget)
            {
                _panel.targetTexture = toolTarget;
                _panel.clearColor = toolTarget != null;
                _panel.colorClearValue = Color.clear;
            }
            float dt = Time.unscaledDeltaTime;
            TickBeatSyncKeys();
            _fx.Tick(dt);
            TickPops(dt);
            TickBanner(dt);
            _hurtAlpha = Mathf.Max(0f, _hurtAlpha - dt * 1.6f);
            _comboPop = Mathf.Max(0f, _comboPop - dt * 4f);
            //공격이 한동안 안 맞으면 콤보가 끊긴다
            if (_combo > 0 && Time.time - _lastBossHitTime > BattleComboTimeout) _combo = 0;
            UpdateHud();
            TickBossMovePhase();
            _marks.MarkDirtyRepaint();
            _hurtEdge.MarkDirtyRepaint();
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
            if (_player != null) _player.OnHpChanged -= HandlePlayerHp;
            if (_boss != null)
            {
                _boss.OnHpChanged -= HandleBossHp;
                _boss.OnPhaseChanged -= HandleBossPhase;
                _boss.OnDead -= HandleBossDead;
            }
            if (_panel != null) Destroy(_panel);
        }
        #endregion

        #region Event Handlers
        //플레이어가 맞았다: 붉은 숫자 · 불꽃 · 가장자리 (mori-kit PlayerHurt). 맞으면 콤보가 끊긴다
        private void HandlePlayerHp(int hp, int maxHp)
        {
            int lost = _playerHp - hp;
            _playerHp = hp;
            if (lost <= 0 || _playerTransform == null) return;
            var body = _playerTransform.position + Vector3.up * 1.2f;
            Pop(body + Vector3.up * 1.4f + Vector3.right * 0.5f, "−" + lost, ColHurt);
            Sparks(body, ColHurt, 16, 90f, 180f, 120f, 500f, 0.5f, 3f, false, 800f);
            Hurt(0.7f);
            _combo = 0;
        }

        //결투자가 맞았다: 데미지 숫자 (정박이면 금빛 ♪) · 불꽃 (mori-kit Damage)
        private void HandleBossHp(int hp, int maxHp)
        {
            int lost = _bossHp - hp;
            _bossHp = hp;
            if (lost <= 0 || _bossTransform == null) return;
            bool beat = _player != null && _player.IsOnBeatAttack && _player.IsAttacking;
            var color = beat ? ColGold : _player != null && _player.ActionType is ActionType.Counter or ActionType.CounterAttack ? ColMagenta : new Color(0.3f, 0.9f, 1f);
            var body = _bossTransform.position + Vector3.up * 1.4f;
            Pop(body + new Vector3(Random.Range(-0.5f, 0.5f), 0.6f, 0f), lost + (beat ? " ♪" : ""), color);
            float facing = _player != null && _player.Direction == Direction.Left ? 180f : 0f;
            Sparks(body, color, beat ? 14 : 8, facing, 70f, 160f, 600f, 0.35f, 2.6f, true, 300f);
            if (beat) Ring(body, ColGold, 6f, 70f, 0.3f, 3f);
        }

        private void HandleBossPhase(int phase)
        {
            bool last = _boss != null && phase >= _boss.PhaseCount - 1;
            Banner($"PHASE {phase + 1}", last ? "마지막 페이즈 — 더 빠르고 더 세다. 쓰러뜨리면 끝" : "체력바가 다시 찼다 — 더 빠르고 더 세진다", 2.6f, last);
            BattleFeel.Flash(new Color(1f, 0.85f, 0.4f, 0.6f));
        }

        private void HandleBossDead()
        {
            Banner("K.O.", "결투자를 쓰러뜨렸다", 3f, false);
            BattleFeel.Flash(new Color(1f, 0.85f, 0.4f, 0.8f));
        }
        #endregion

        #region Private - Marks
        private void DrawMarks(MeshGenerationContext context)
        {
            var painter = context.painter2D;
            painter.lineCap = LineCap.Round;
            float time = Time.time;
            if (_boss != null && _bossTransform != null) DrawBoss(painter, time);
            if (_player != null && _playerTransform != null) DrawPlayer(painter, time);
            if (_player != null && _playerTransform != null) DrawMetronome(painter);
            DrawOverdrive(painter, time);
            DrawPhrase(painter, time);
        }

        //결투자 머리 위: 리듬 프레이즈 막대 (반박 칸, 음표 종류별 색). 부르기 땐 지나간 음표가 켜지고, 받기 땐 다가오는 음표가 밝고 결과(받아넘김 금빛 · 맞음 빨강)가 남는다.
        //지금 칸을 지나는 커서: 부르기 = 흰색, 받기 = 금빛. 두 마디면 가운데 마디 줄
        private void DrawPhrase(Painter2D painter, float time)
        {
            if (!BossPhraseState.Active || BossPhraseState.Boss == null) return;
            if (!TryPanel(BossPhraseState.Boss.position + Vector3.up * (CueThreatHeight + 1.7f), out var anchor)) return;
            string notes = BossPhraseState.Notes;
            int cells = notes.Length;
            if (cells == 0) return;
            const float cellWidth = 16f, gap = 4f, height = 12f;
            float total = cells * cellWidth + (cells - 1) * gap;
            var left = new Vector2(anchor.x - total * 0.5f, anchor.y - height * 0.5f);
            float cell = BossPhraseState.CellSeconds;
            bool responding = time >= BossPhraseState.ResponseStart;
            float start = responding ? BossPhraseState.ResponseStart : BossPhraseState.CallStart;
            float progress = (time - start) / cell;
            var results = BossPhraseState.Results;

            //바탕
            painter.fillColor = new Color(0f, 0f, 0f, 0.6f);
            FillRect(painter, left - new Vector2(6f, 5f), total + 12f, height + 10f);
            for (int i = 0; i < cells; i++)
            {
                var at = left + new Vector2(i * (cellWidth + gap), 0f);
                char note = notes[i];
                if (note == '.')
                {
                    painter.fillColor = new Color(1f, 1f, 1f, 0.12f);
                    FillRect(painter, at + new Vector2(cellWidth * 0.5f - 2f, height * 0.5f - 2f), 4f, 4f);
                    continue;
                }
                //명세서 패턴의 박 막대: c 차징(금빛) · s 회전 베기 · k/K 결투자 카운터 어택(보라)
                var color = note switch
                {
                    'j' => ColJump,
                    'd' => ColDash,
                    'c' => ColGold,
                    'k' or 'K' => ColStance,
                    _ => ColCounter,
                };
                bool heavy = note == 'X' || note == 'K';
                float grow = heavy ? 4f : 0f;
                var result = i < results.Length ? results[i] : BossPhraseState.Result.Pending;
                float alpha;
                if (!responding) alpha = progress >= i ? 1f : 0.35f;
                else if (result != BossPhraseState.Result.Pending) alpha = 1f;
                else alpha = Mathf.Abs(progress - i) < 1.5f ? 0.75f + 0.25f * Mathf.Sin(time * 30f) : 0.55f;
                if (result == BossPhraseState.Result.Perfect || result == BossPhraseState.Result.Parried) color = result == BossPhraseState.Result.Perfect ? ColGold : Color.white;
                else if (result == BossPhraseState.Result.Hit) color = ColHurt;
                painter.fillColor = WithAlpha(color, alpha);
                FillRect(painter, at - new Vector2(grow * 0.5f, grow * 0.5f), cellWidth + grow, height + grow);
            }
            //두 마디면 가운데 마디 줄
            if (cells > 8)
            {
                float x = left.x + 8 * (cellWidth + gap) - gap * 0.5f;
                painter.strokeColor = new Color(1f, 1f, 1f, 0.5f);
                painter.lineWidth = 1.5f;
                painter.BeginPath();
                painter.MoveTo(new Vector2(x, left.y - 4f));
                painter.LineTo(new Vector2(x, left.y + height + 4f));
                painter.Stroke();
            }
            //커서
            if (progress >= -0.5f && progress <= cells)
            {
                float x = left.x + Mathf.Clamp(progress, 0f, cells) * (cellWidth + gap) + cellWidth * 0.5f;
                painter.strokeColor = responding ? ColGold : Color.white;
                painter.lineWidth = 2.5f;
                painter.BeginPath();
                painter.MoveTo(new Vector2(x, left.y - 7f));
                painter.LineTo(new Vector2(x, left.y + height + 7f));
                painter.Stroke();
            }
        }

        //화면 아래 가운데(마디 박 점 위): 결투자의 큰 스킬 게이지. 다 차 갈수록 금빛 → 주황 → 빨강, 거의 다 차면 깜빡인다.
        //화면 밖에 떠 있는 결정 · 핵은 화면 가장자리에 그쪽을 가리키는 삼각형으로 알린다
        private void DrawOverdrive(Painter2D painter, float time)
        {
            var quest = BossOverdriveQuest.Instance;
            if (quest == null) return;
            var size = _root.layout.size;
            if (size.x <= 0f) return;

            const float width = 300f, height = 10f;
            var left = new Vector2(size.x * 0.5f - width * 0.5f, size.y - 112f);
            float gauge = Mathf.Clamp01(quest.Gauge);
            //바탕 (어두운 칸 + 밝은 테두리: 어떤 배경 위에서도 보이게)
            painter.fillColor = new Color(0f, 0f, 0f, 0.6f);
            FillRect(painter, left - new Vector2(2f, 2f), width + 4f, height + 4f);
            painter.strokeColor = new Color(1f, 1f, 1f, 0.35f);
            painter.lineWidth = 1.5f;
            StrokeRect(painter, left - new Vector2(2f, 2f), width + 4f, height + 4f);
            //채움
            var color = gauge < 0.6f ? ColGold : gauge < 0.85f ? new Color(1f, 0.55f, 0.2f) : new Color(1f, 0.28f, 0.22f);
            float blink = quest.IsCasting ? 0.6f + 0.4f * Mathf.Sin(time * 14f) : gauge >= 0.85f ? 0.65f + 0.35f * Mathf.Sin(time * 10f) : 1f;
            painter.fillColor = WithAlpha(color, blink);
            if (gauge > 0.001f) FillRect(painter, left, width * gauge, height);
            //4등분 눈금 (결정 하나 = 약 1칸)
            painter.strokeColor = new Color(0f, 0f, 0f, 0.5f);
            painter.lineWidth = 1f;
            for (int i = 1; i < 4; i++)
            {
                float x = left.x + width * i * 0.25f;
                painter.BeginPath();
                painter.MoveTo(new Vector2(x, left.y));
                painter.LineTo(new Vector2(x, left.y + height));
                painter.Stroke();
            }

            //화면 밖 결정 · 핵 방향
            const float margin = 28f;
            foreach (var shard in quest.Shards)
            {
                if (shard == null || !TryPanel(shard.Position, out var at)) continue;
                if (at.x >= margin && at.x <= size.x - margin && at.y >= margin && at.y <= size.y - margin) continue;
                var clamped = new Vector2(Mathf.Clamp(at.x, margin, size.x - margin), Mathf.Clamp(at.y, margin, size.y - margin));
                var direction = (at - clamped).normalized;
                if (direction.sqrMagnitude < 0.01f) continue;
                var normal = new Vector2(-direction.y, direction.x);
                var tip = clamped + direction * 12f;
                var shardColor = shard.IsCore ? OverdriveCoreColor : OverdriveShardColor;
                float pulse = 0.7f + 0.3f * Mathf.Sin(time * 8f);
                painter.fillColor = new Color(0f, 0f, 0f, 0.55f);
                FillCircle(painter, clamped, 11f);
                painter.fillColor = WithAlpha(shardColor, pulse);
                painter.BeginPath();
                painter.MoveTo(tip);
                painter.LineTo(clamped - direction * 6f + normal * 8f);
                painter.LineTo(clamped - direction * 6f - normal * 8f);
                painter.ClosePath();
                painter.Fill();
            }
        }

        private static void FillRect(Painter2D painter, Vector2 topLeft, float width, float height)
        {
            painter.BeginPath();
            painter.MoveTo(topLeft);
            painter.LineTo(topLeft + new Vector2(width, 0f));
            painter.LineTo(topLeft + new Vector2(width, height));
            painter.LineTo(topLeft + new Vector2(0f, height));
            painter.ClosePath();
            painter.Fill();
        }

        private static void StrokeRect(Painter2D painter, Vector2 topLeft, float width, float height)
        {
            painter.BeginPath();
            painter.MoveTo(topLeft);
            painter.LineTo(topLeft + new Vector2(width, 0f));
            painter.LineTo(topLeft + new Vector2(width, height));
            painter.LineTo(topLeft + new Vector2(0f, height));
            painter.ClosePath();
            painter.Stroke();
        }

        private void DrawPlayer(Painter2D painter, float time)
        {
            if (!TryPanel(_playerTransform.position, out var feet) || !TryPanel(_playerTransform.position + Vector3.up * 1.4f, out var chest)) return;
            float unit = Mathf.Max(8f, Vector2.Distance(feet, chest) / 1.4f);
            //카운터 자세: 자홍 방패 고리 (둘레 전체 — 카운터는 사방을 받는다)
            if (_player.IsCountering)
            {
                float pulse = 0.7f + 0.3f * Mathf.Sin(time * 40f);
                StrokeCircle(painter, chest, 1.35f * unit, WithAlpha(ColCounter, 0.5f * pulse), 12f);
                StrokeCircle(painter, chest, 1.35f * unit, WithAlpha(Color.white, 0.9f), 2.5f);
            }
            //스턴 · 경직: 머리 위 도는 별
            if (_player.IsDamaged && TryPanel(_playerTransform.position + Vector3.up * 2.9f, out var head))
                Stars(painter, head, unit, time, ColHurt);
            DrawCounterTiming(painter, chest, unit);
        }

        /// <summary>
        /// 카운터 타이밍 고리 (글자 없이): 결투자가 직접 치는 공격(근접 · 낮은 공격 · 돌진)이 오면 플레이어 둘레에 고리가 줄어들어
        /// 치는 순간 몸 둘레 목표 원에 딱 닿는다. 남은 시간이 CueCounterPressBeats 안이면 금빛으로 바뀐다 — 지금 카운터를 누르면 받아낸다.
        /// 탄 · 결투자 반격 자세는 카운터로 받는 공격이 아니므로 그리지 않는다
        /// </summary>
        private void DrawCounterTiming(Painter2D painter, Vector2 chest, float unit)
        {
            if (_player.IsDamaged || _bossTransform == null) return;
            if (!BattleCues.TryGetThreat(_bossTransform, out float left, out var kind)) return;
            if (kind is not (BattleCues.ThreatKind.Melee or BattleCues.ThreatKind.Low or BattleCues.ThreatKind.Charge)) return;

            float lead = BattleBeat.BeatSeconds * CueThreatShowBeats;
            float k = Mathf.Clamp01(left / lead);
            float target = 1.35f * unit;
            float radius = target * (1f + 2.2f * k);
            bool press = left <= BattleBeat.BeatSeconds * CueCounterPressBeats;
            var color = press ? ColGold : KindColor(kind);
            //목표 원 (몸 둘레)
            StrokeCircle(painter, chest, target, WithAlpha(color, press ? 0.6f : 0.3f), 2f);
            //누를 때: 목표 원이 금빛으로 빛난다
            if (press) StrokeCircle(painter, chest, target, WithAlpha(ColGold, 0.28f + 0.2f * (1f - Mathf.Clamp01(left / (BattleBeat.BeatSeconds * CueCounterPressBeats)))), 12f);
            //줄어드는 고리
            if (left >= 0f) StrokeCircle(painter, chest, Mathf.Max(target, radius), WithAlpha(color, 0.95f), press ? 4f : 3f);
        }

        private void DrawBoss(Painter2D painter, float time)
        {
            if (!TryPanel(_bossTransform.position, out var feet) || !TryPanel(_bossTransform.position + Vector3.up * 1.4f, out var chest)) return;
            float unit = Mathf.Max(8f, Vector2.Distance(feet, chest) / 1.4f);
            DrawBossMove(painter, feet, chest, unit, time);

            //예고: 뒤 빛(종류 색) — 칠 때가 가까울수록 진하고 크다
            bool threat = BattleCues.TryGetThreat(_bossTransform, out float left, out var kind);
            float telegraph = BattleBeat.BeatSeconds * CueThreatShowBeats;
            float wind = threat ? Mathf.Clamp01(1f - left / telegraph) : 0f;
            var color = KindColor(kind);
            if (_boss.IsCountering) { color = ColStance; wind = 1f; }
            if (wind > 0f)
            {
                painter.fillColor = WithAlpha(color, 0.10f + 0.22f * wind);
                FillEllipse(painter, chest, 1.2f * unit * (0.8f + 0.3f * wind), 1.4f * unit * (0.8f + 0.3f * wind));
            }

            //무적: 금빛 고리 두 겹이 맥동 (맵 패턴 체공)
            if (_boss.IsInvincible)
            {
                float pulse = 0.6f + 0.4f * Mathf.Sin(time * 6f);
                StrokeCircle(painter, chest, 1.6f * unit, new Color(1f, 0.85f, 0.4f, 0.35f * pulse), 16f);
                StrokeCircle(painter, chest, 1.6f * unit, WithAlpha(Color.white, 0.8f), 2.5f);
            }
            //카운터 자세: 보라 방패 고리가 맥동 (때리면 반격당함)
            if (_boss.IsCountering)
            {
                float pulse = 0.6f + 0.4f * Mathf.Sin(time * 18f);
                StrokeCircle(painter, chest, 1.5f * unit, WithAlpha(ColStance, 0.55f * pulse), 14f);
                StrokeCircle(painter, chest, 1.5f * unit, WithAlpha(Color.white, 0.85f), 3f);
            }
            //경직: 머리 위 도는 금빛 별
            if (_boss.IsDamaged && TryPanel(_bossTransform.position + Vector3.up * 3.0f, out var head))
                Stars(painter, head, unit, time, new Color(1f, 0.9f, 0.4f));

            //예고 표식: 종류 표식 + 박 점(남은 박) + 박마다 줄어드는 원
            if ((threat || _boss.IsCountering) && !_boss.IsDamaged && TryPanel(_bossTransform.position + Vector3.up * CueThreatHeight, out var top))
            {
                bool stance = kind == BattleCues.ThreatKind.Counter || _boss.IsCountering;
                float size = 1f;
                Glyph(painter, top, kind, stance, color, 0.6f + 0.4f * wind, size);
                float leftBeats = threat ? left / BattleBeat.BeatSeconds : 0f;
                int total = Mathf.Clamp(Mathf.CeilToInt(leftBeats - 1e-4f), 2, 8);
                int lit = Mathf.Clamp(total - Mathf.CeilToInt(leftBeats - 1e-4f), 0, total);
                for (int i = 0; i < total; i++)
                {
                    bool on = lit > i;
                    var dot = top + new Vector2((i - (total - 1) * 0.5f) * 18f * size, -36f * size);
                    painter.fillColor = on ? color : WithAlpha(color, 0.25f);
                    FillCircle(painter, dot, (on ? 6f : 5f) * size);
                }
                float k = Mathf.Clamp01(leftBeats / Mathf.Max(total, CueThreatShowBeats));
                StrokeCircle(painter, top, (26f + 84f * k) * size, WithAlpha(color, 0.4f + 0.6f * wind), 2f + 3f * wind);
                StrokeCircle(painter, top, 26f * size, WithAlpha(Color.white, 0.35f + 0.5f * wind), 2f);
            }

            //크래시 타이밍 링: 결투자 카운터 공격 순간에 몸 둘레 목표 원에 딱 닿게 좁혀 온다 (굿 창 동안 금빛)
            if (BattleCues.TryGetCrashRing(_bossTransform, out float ringLeft))
            {
                float lead = CrashRingLeadBeats * BattleBeat.BeatSeconds, window = CrashGoodBeats * BattleBeat.BeatSeconds;
                if (ringLeft <= lead && ringLeft >= -window)
                {
                    float target = Mathf.Max(8f, 1.3f * unit);
                    float kk = Mathf.Clamp01(1f - ringLeft / lead);
                    float radius = Mathf.Lerp(target * CrashRingSize, target, kk);
                    bool inWindow = Mathf.Abs(ringLeft) <= window;
                    StrokeCircle(painter, chest, target, WithAlpha(ColStance, 0.35f), 2f);
                    if (inWindow) StrokeCircle(painter, chest, target, WithAlpha(ColGold, 0.35f), 10f);
                    StrokeCircle(painter, chest, Mathf.Max(target, radius), WithAlpha(inWindow ? ColGold : ColStance, 0.95f), inWindow ? 4f : 3f);
                }
            }

            //결투자 반격 횟수: 발밑 마름모 (채움 = 쓸 수 있음)
            int caps = CounterMaxStack;
            for (int i = 0; i < caps; i++)
            {
                var dot = feet + new Vector2((i - (caps - 1) * 0.5f) * 0.45f * unit, 0.35f * unit);
                bool on = _boss.CounterStack >= i + 1;
                painter.fillColor = on ? WithAlpha(ColStance, 0.9f) : WithAlpha(ColStance, 0.15f);
                painter.BeginPath();
                painter.MoveTo(dot + new Vector2(0f, -6f)); painter.LineTo(dot + new Vector2(5f, 0f));
                painter.LineTo(dot + new Vector2(0f, 6f)); painter.LineTo(dot + new Vector2(-5f, 0f)); painter.ClosePath();
                painter.Fill();
            }
        }

        //화면 아래 가운데: 마디 박 점. 지금 박이 켜지고, 박이 오는 순간 크게 (박에 맞춘 공격 = 추가 데미지)
        private void DrawMetronome(Painter2D painter)
        {
            var size = _root.layout.size;
            if (size.x <= 0f) return;
            double now = BattleBeat.Now;
            float phase = (float)(now - System.Math.Floor(now));
            float pulse = Mathf.Pow(Mathf.Clamp01(1f - phase * 4f), 3f);
            int beatInBar = (((int)System.Math.Floor(now)) % 4 + 4) % 4;
            for (int i = 0; i < 4; i++)
            {
                var center = new Vector2(size.x * 0.5f + (i - 1.5f) * 26f, size.y - 78f);
                bool current = i == beatInBar;
                float radius = current ? 6f + 4f * pulse : 4f;
                var color = i == 0 ? ColGold : new Color(0.75f, 0.85f, 1f);
                painter.fillColor = WithAlpha(color, current ? 0.6f + 0.4f * pulse : 0.25f);
                FillCircle(painter, center, radius);
            }
        }

        private void DrawHurtEdge(MeshGenerationContext context)
        {
            if (_hurtAlpha <= 0.01f) return;
            var painter = context.painter2D;
            var size = _root.layout.size;
            float band = Mathf.Min(size.x, size.y) * 0.12f;
            for (int i = 0; i < 6; i++)
            {
                float inset = band * i / 6f;
                painter.strokeColor = WithAlpha(ColHurt, _hurtAlpha * 0.22f * (1f - i / 6f));
                painter.lineWidth = band / 6f + 1f;
                painter.BeginPath();
                painter.MoveTo(new Vector2(inset, inset)); painter.LineTo(new Vector2(size.x - inset, inset));
                painter.LineTo(new Vector2(size.x - inset, size.y - inset)); painter.LineTo(new Vector2(inset, size.y - inset));
                painter.ClosePath();
                painter.Stroke();
            }
        }

        /// <summary>
        /// 결투자 기술 단계 표시 (애니메이션이 생길 때까지 임시. 글자 없이):
        ///  · 예고: 몸에 대응법 색이 0 → 100% 차오른다 (몸 위 타원), 차오르는 끝이 위로 올라간다
        ///  · 타격: 흰 번쩍 (TickBossMovePhase)
        ///  · 후딜(틈): 몸이 어둡게 가라앉고, 발밑 금빛 반원이 남은 틈만큼 줄어든다. 이때 때리면 더 들어간다
        /// </summary>
        private void DrawBossMove(Painter2D painter, Vector2 feet, Vector2 chest, float unit, float time)
        {
            var phase = _boss.MovePhase;
            float span = Mathf.Max(0.01f, _boss.MovePhaseEnd - _boss.MovePhaseStart);
            float k = Mathf.Clamp01((time - _boss.MovePhaseStart) / span);
            var body = new Vector2(chest.x, (feet.y + chest.y) * 0.5f - 0.3f * unit);
            float rx = 0.85f * unit, ry = 1.45f * unit;
            switch (phase)
            {
                case BossMovePhase.Windup:
                {
                    var color = KindColor(_boss.MoveKind);
                    //몸 전체에 옅게 + 아래부터 차오르는 진한 부분 (차오른 높이 = 예고가 지난 만큼)
                    painter.fillColor = WithAlpha(color, 0.12f + 0.2f * k);
                    FillEllipse(painter, body, rx, ry);
                    float level = body.y + ry - 2f * ry * k;
                    painter.fillColor = WithAlpha(color, 0.35f + 0.25f * k);
                    FillEllipseBelow(painter, body, rx, ry, level);
                    //차오르는 끝 선
                    painter.strokeColor = WithAlpha(Color.white, 0.5f + 0.4f * k);
                    painter.lineWidth = 2f;
                    float half = rx * Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow((level - body.y) / ry, 2f)));
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(body.x - half, level));
                    painter.LineTo(new Vector2(body.x + half, level));
                    painter.Stroke();
                    break;
                }
                case BossMovePhase.Strike:
                {
                    painter.fillColor = WithAlpha(Color.white, 0.55f * (1f - k));
                    FillEllipse(painter, body, rx * (1f + 0.25f * k), ry * (1f + 0.1f * k));
                    break;
                }
                case BossMovePhase.Recovery:
                {
                    if (time >= _boss.MovePhaseEnd) break;
                    //몸이 어둡게 가라앉는다
                    painter.fillColor = new Color(0.02f, 0.02f, 0.05f, 0.42f);
                    FillEllipse(painter, body + new Vector2(0f, 0.15f * unit), rx, ry * 0.92f);
                    //발밑 금빛 반원: 남은 틈만큼
                    float left = 1f - k;
                    painter.strokeColor = WithAlpha(ColGold, 0.25f);
                    painter.lineWidth = 6f;
                    painter.BeginPath();
                    painter.Arc(feet, 1.15f * unit, new Angle(0f, AngleUnit.Degree), new Angle(180f, AngleUnit.Degree));
                    painter.Stroke();
                    painter.strokeColor = WithAlpha(ColGold, 0.95f);
                    painter.lineWidth = 4f;
                    painter.BeginPath();
                    painter.Arc(feet, 1.15f * unit, new Angle(90f - 90f * left, AngleUnit.Degree), new Angle(90f + 90f * left, AngleUnit.Degree));
                    painter.Stroke();
                    break;
                }
            }
        }

        //타원의 level 아래 부분만 채운다 (화면 좌표: 아래가 +y)
        private static void FillEllipseBelow(Painter2D painter, Vector2 center, float radiusX, float radiusY, float level)
        {
            float t = Mathf.Clamp((level - center.y) / radiusY, -1f, 1f);
            float a0 = Mathf.Asin(t);
            float a1 = Mathf.PI - a0;
            painter.BeginPath();
            for (int i = 0; i <= 24; i++)
            {
                float angle = Mathf.Lerp(a0, a1, i / 24f);
                var point = center + new Vector2(Mathf.Cos(angle) * radiusX, Mathf.Sin(angle) * radiusY);
                if (i == 0) painter.MoveTo(point); else painter.LineTo(point);
            }
            painter.ClosePath();
            painter.Fill();
        }

        //결투자 기술이 치는 순간: 흰 고리 + 불꽃 한 번
        private void TickBossMovePhase()
        {
            if (_boss == null || _bossTransform == null) return;
            var phase = _boss.MovePhase;
            if (phase == BossMovePhase.Strike && _lastMovePhase != BossMovePhase.Strike)
            {
                var chestWorld = _bossTransform.position + Vector3.up * 1.4f;
                Ring(chestWorld, Color.white, 10f, 80f, 0.2f, 4f);
                Sparks(chestWorld, KindColor(_boss.MoveKind), 10, _boss.Direction == Direction.Left ? 180f : 0f, 50f, 250f, 600f, 0.25f, 2.5f, true, 0f);
            }
            _lastMovePhase = phase;
        }

        //mori-kit Stars: 머리 위를 도는 점 셋
        private static void Stars(Painter2D painter, Vector2 head, float unit, float time, Color color)
        {
            float sc = unit / 40f;
            for (int i = 0; i < 3; i++)
            {
                float angle = time * 6f + i * 2.09f;
                var point = head + new Vector2(Mathf.Cos(angle) * 22f * sc * 1.6f, Mathf.Sin(angle) * 6f * sc * 1.6f);
                painter.fillColor = color;
                FillCircle(painter, point, Mathf.Max(3f, 4f * sc * 1.4f));
            }
        }

        //mori-kit Glyph: 근접 = 마름모(카운터) · 낮은 공격 = 물결(점프) · 탄 = 점 셋(무빙) · 돌진 = 겹화살(대쉬) · 반격 자세 = ✕(때리지 말기)
        private static void Glyph(Painter2D painter, Vector2 c, BattleCues.ThreatKind kind, bool stance, Color color, float alpha, float size)
        {
            painter.strokeColor = WithAlpha(color, alpha);
            painter.fillColor = WithAlpha(color, alpha * 0.3f);
            painter.lineWidth = 4f * Mathf.Max(0.6f, size);
            painter.BeginPath();
            if (stance)
            {
                painter.MoveTo(c + size * new Vector2(-12, -12)); painter.LineTo(c + size * new Vector2(12, 12));
                painter.MoveTo(c + size * new Vector2(12, -12)); painter.LineTo(c + size * new Vector2(-12, 12));
                painter.Stroke();
                return;
            }
            switch (kind)
            {
                case BattleCues.ThreatKind.Charge:
                    painter.MoveTo(c + size * new Vector2(-16, -12)); painter.LineTo(c + size * new Vector2(-4, 0)); painter.LineTo(c + size * new Vector2(-16, 12));
                    painter.MoveTo(c + size * new Vector2(0, -12)); painter.LineTo(c + size * new Vector2(12, 0)); painter.LineTo(c + size * new Vector2(0, 12));
                    break;
                case BattleCues.ThreatKind.Projectile:
                    painter.Stroke();
                    painter.fillColor = WithAlpha(color, alpha);
                    for (int i = -1; i <= 1; i++) FillCircle(painter, c + size * new Vector2(i * 12, 0), 5f * size);
                    return;
                case BattleCues.ThreatKind.Low:
                    painter.MoveTo(c + size * new Vector2(-18, 4));
                    for (int i = 1; i <= 6; i++) painter.LineTo(c + size * new Vector2(-18 + i * 6, i % 2 == 0 ? 4 : -6));
                    break;
                default:
                    painter.MoveTo(c + size * new Vector2(0, -16)); painter.LineTo(c + size * new Vector2(14, 0));
                    painter.LineTo(c + size * new Vector2(0, 16)); painter.LineTo(c + size * new Vector2(-14, 0)); painter.ClosePath();
                    painter.Fill();
                    break;
            }
            painter.Stroke();
        }

        //타격 종류 색 = 대응 방법 (mori-kit KindColor): 근접(카운터) 자홍 · 낮은 공격(점프) 연두 · 탄(무빙) 청록 · 돌진(대쉬) 금빛
        public static Color KindColor(BattleCues.ThreatKind kind) => kind switch
        {
            BattleCues.ThreatKind.Low => ColJump,
            BattleCues.ThreatKind.Projectile => ColAttack,
            BattleCues.ThreatKind.Charge => ColDash,
            BattleCues.ThreatKind.Counter => ColStance,
            _ => ColCounter,
        };

        private static void StrokeCircle(Painter2D painter, Vector2 center, float radius, Color color, float width)
        {
            painter.strokeColor = color;
            painter.lineWidth = width;
            painter.BeginPath();
            painter.Arc(center, radius, new Angle(0f, AngleUnit.Degree), new Angle(360f, AngleUnit.Degree));
            painter.Stroke();
        }

        private static void FillCircle(Painter2D painter, Vector2 center, float radius)
        {
            painter.BeginPath();
            painter.Arc(center, radius, new Angle(0f, AngleUnit.Degree), new Angle(360f, AngleUnit.Degree));
            painter.Fill();
        }

        private static void FillEllipse(Painter2D painter, Vector2 center, float radiusX, float radiusY)
        {
            painter.BeginPath();
            for (int i = 0; i <= 32; i++)
            {
                float angle = i * Mathf.PI * 2f / 32f;
                var point = center + new Vector2(Mathf.Cos(angle) * radiusX, Mathf.Sin(angle) * radiusY);
                if (i == 0) painter.MoveTo(point); else painter.LineTo(point);
            }
            painter.ClosePath();
            painter.Fill();
        }

        private static Color WithAlpha(Color color, float alpha) => new(color.r, color.g, color.b, color.a * alpha);
        #endregion

        #region Private - Pops · Banner
        private void AddPop(string text, Vector2 at, Color color, float size)
        {
            var label = new Label(text);
            label.AddToClassList("sg-pop");
            label.style.color = color;
            label.pickingMode = PickingMode.Ignore;
            _pops.Add(label);
            _popItems.Add(new PopItem { Label = label, Age = 0f, At = at, Size = size });
        }

        //mori-kit PopsTick: 0.8초 동안 떠오르며 사라진다. 처음엔 크게 튀어나왔다 줄어든다
        private void TickPops(float dt)
        {
            for (int i = _popItems.Count - 1; i >= 0; i--)
            {
                var item = _popItems[i];
                item.Age += dt;
                if (item.Age > 0.8f)
                {
                    item.Label.RemoveFromHierarchy();
                    _popItems.RemoveAt(i);
                    continue;
                }
                _popItems[i] = item;
                float t = item.Age / 0.8f;
                float scale = (item.Age < 0.1f ? Mathf.Lerp(1.6f, 1f, item.Age / 0.1f) : 1f) * item.Size;
                item.Label.style.left = item.At.x - 80f;
                item.Label.style.top = item.At.y - 40f * EaseOut(t);
                item.Label.style.opacity = 1f - t * t;
                item.Label.style.scale = new Scale(new Vector2(scale, scale));
            }
        }

        private void BuildBanner()
        {
            _banner = new VisualElement();
            _banner.AddToClassList("sg-banner");
            _bannerTitle = new Label();
            _bannerTitle.AddToClassList("sg-banner-t");
            _bannerSub = new Label();
            _bannerSub.AddToClassList("sg-banner-s");
            _banner.Add(_bannerTitle);
            _banner.Add(_bannerSub);
            _banner.style.display = DisplayStyle.None;
            _root.Add(_banner);
        }

        private void TickBanner(float dt)
        {
            if (_bannerAge > _bannerDuration + 0.5f) return;
            _bannerAge += dt;
            float alpha = _bannerAge < 0.2f ? _bannerAge / 0.2f : _bannerAge > _bannerDuration ? 1f - (_bannerAge - _bannerDuration) / 0.5f : 1f;
            _banner.style.opacity = Mathf.Clamp01(alpha);
            float sx = _bannerAge < 0.25f ? Mathf.Lerp(1.5f, 1f, EaseOut(_bannerAge / 0.25f)) : 1f;
            _banner.style.scale = new Scale(new Vector2(sx, 1f));
            if (_bannerAge > _bannerDuration + 0.5f) _banner.style.display = DisplayStyle.None;
        }
        #endregion

        #region Private - Beat Sync
        //박 맞추기 테스트 키: F8 = 켜고 끄기(비교), F9 = 수치 표시
        private void TickBeatSyncKeys()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard[BeatSyncToggleKey].wasPressedThisFrame)
                {
                    BeatSync.Enabled = !BeatSync.Enabled;
                    if (_playerTransform != null)
                        Pop(_playerTransform.position + Vector3.up * 3.4f, BeatSync.Enabled ? "박 보정 켜짐" : "박 보정 꺼짐", BeatSync.Enabled ? ColGold : ColSoft, 0.9f);
                }
                if (keyboard[BeatSyncReadoutKey].wasPressedThisFrame) BeatSync.ShowReadout = !BeatSync.ShowReadout;
            }
            bool show = BeatSync.ShowReadout && _playerTransform != null;
            _readoutBox.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (show) _readout.text = $"[F8 박 보정 {(BeatSync.Enabled ? "켜짐" : "꺼짐")}]  {BeatSync.LastReport}\n{KnockReport}";
        }

        //화면 아래 가운데(박 점 위): 어두운 바탕에 밝은 글씨, 글자가 잘리지 않게 줄바꿈 없이 넉넉히
        private void BuildReadout()
        {
            _readoutBox = new VisualElement();
            _readoutBox.style.position = Position.Absolute;
            _readoutBox.style.left = 0;
            _readoutBox.style.right = 0;
            //큰 스킬 게이지(아래에서 100 ~ 116) 위로 비켜 둔다
            _readoutBox.style.bottom = 128;
            _readoutBox.style.alignItems = Align.Center;
            _readout = new Label();
            _readout.style.minHeight = 28;
            _readout.style.paddingLeft = 12;
            _readout.style.paddingRight = 12;
            _readout.style.paddingTop = 4;
            _readout.style.paddingBottom = 4;
            _readout.style.fontSize = 14;
            _readout.style.color = new Color(0.93f, 0.95f, 0.98f);
            _readout.style.backgroundColor = new Color(0.04f, 0.05f, 0.07f, 0.85f);
            _readout.style.borderTopLeftRadius = 6;
            _readout.style.borderTopRightRadius = 6;
            _readout.style.borderBottomLeftRadius = 6;
            _readout.style.borderBottomRightRadius = 6;
            _readout.style.whiteSpace = WhiteSpace.NoWrap;
            _readout.style.unityTextAlign = TextAnchor.MiddleCenter;
            _readout.pickingMode = PickingMode.Ignore;
            _readoutBox.pickingMode = PickingMode.Ignore;
            _readoutBox.Add(_readout);
            _readoutBox.style.display = DisplayStyle.None;
            _root.Add(_readoutBox);
        }
        #endregion

        #region Private - HUD
        //mori-kit PreviewHud 구성: 왼쪽 위 HP 카드 · 위 가운데 결투자 · 오른쪽 콤보 · 오른쪽 아래 대쉬 · 카운터 · 궁극기
        private void BuildHud()
        {
            _hud = Layer("sg-hud");
            var hpCard = Element(_hud, "sg-card sg-hp");
            var row = Element(hpCard, "sg-row");
            Text(row, "HP", "sg-k");
            _hpValue = Text(row, "100", "sg-v");
            var bar = Element(hpCard, "sg-bar");
            _hpFill = Element(bar, "sg-bar-i");

            var top = Element(_hud, "sg-top");
            _waveLabel = Text(top, "", "sg-wave");
            _foeName = Text(top, "결투자", "sg-foe-k");
            var foeBar = Element(top, "sg-foebar");
            _foeFill = Element(foeBar, "sg-foebar-i");

            _comboBox = Element(_hud, "sg-combo");
            _comboNumber = Text(_comboBox, "", "sg-combo-n");
            _comboKey = Text(_comboBox, "COMBO", "sg-combo-k");

            var cd = Element(_hud, "sg-cd");
            _dashRow = CooldownRow(cd, "대쉬", out _dashPips, out _dashFill, out _dashTime);
            _counterRow = CooldownRow(cd, "카운터", out _counterPips, out _counterFill, out _counterTime);
            _ultRow = CooldownRow(cd, "궁극기", out _, out _ultFill, out _ultTime);
        }

        private void UpdateHud()
        {
            bool fighting = _boss != null && _bossTransform != null && !_boss.IsDead;
            bool hasPlayer = _player != null && _playerTransform != null;
            _hud.style.display = hasPlayer ? DisplayStyle.Flex : DisplayStyle.None;
            if (!hasPlayer) return;

            int maxHp = Mathf.Max(1, _player.MaxHp);
            _hpValue.text = _player.Hp.ToString();
            _hpFill.style.width = Length.Percent(_player.Hp * 100f / maxHp);
            _hpFill.style.backgroundColor = _player.Hp * 2 > maxHp ? new Color(0.2f, 0.85f, 0.55f) : _player.Hp * 4 > maxHp ? new Color(1f, 0.75f, 0.2f) : new Color(1f, 0.3f, 0.35f);

            var foeTop = _foeName.parent;
            foeTop.style.display = fighting ? DisplayStyle.Flex : DisplayStyle.None;
            if (fighting)
            {
                _foeFill.style.width = Length.Percent(_boss.Hp * 100f / Mathf.Max(1, _boss.MaxHp));
                _foeName.text = _boss.IsInvincible ? "결투자  무적" : _boss.IsDamaged ? "결투자  경직!" : _boss.IsCountering ? "결투자  카운터!" : "결투자";
                _waveLabel.text = $"PHASE {_boss.Phase + 1}/{_boss.PhaseCount}";
            }

            _comboNumber.text = _combo >= 2 ? _combo.ToString() : "";
            _comboKey.style.opacity = _combo >= 2 ? 1f : 0f;
            float pop = 1f + _comboPop * 0.35f;
            _comboNumber.style.scale = new Scale(new Vector2(pop, pop));

            //충전 게이지: 찬 횟수 + 다음 1회가 차오르는 만큼 이어서 차오른다. 1회가 다 차서 쓸 수 있게 되면 그 줄이 번쩍인다
            float dt = Time.unscaledDeltaTime;
            if (_lastDashStack >= 0 && _player.DashStack > _lastDashStack) _dashFlash = 1f;
            if (_lastCounterStack >= 0 && _player.CounterStack > _lastCounterStack) _counterFlash = 1f;
            _lastDashStack = _player.DashStack;
            _lastCounterStack = _player.CounterStack;
            _dashFlash = Mathf.Max(0f, _dashFlash - dt * HudReadyFlashFade);
            _counterFlash = Mathf.Max(0f, _counterFlash - dt * HudReadyFlashFade);
            SetRow(_dashRow, _dashPips, _dashFill, _dashTime, _player.DashStack, DashMaxStack, _player.DashCharge01, DashChargeInterval, _dashFlash);
            SetRow(_counterRow, _counterPips, _counterFill, _counterTime, _player.CounterStack, CounterMaxStack, _player.CounterCharge01, CounterChargeInterval, _counterFlash);
            var ult = PlayerUltimate.Current;
            float gauge = ult != null ? ult.Gauge : 0f;
            bool ultReady = gauge >= UltCost - 0.001f;
            if (ultReady && !_lastUltReady) _ultFlash = 1f;
            _lastUltReady = ultReady;
            _ultFlash = Mathf.Max(0f, _ultFlash - dt * HudReadyFlashFade);
            _ultFill.style.width = Length.Percent(Mathf.Clamp01(gauge / Mathf.Max(1f, UltMax)) * 100f);
            _ultTime.text = ult != null && ult.IsCasting ? "폭격 중" : ultReady ? "C 준비" : $"{gauge / Mathf.Max(1f, UltMax) * 100f:0}%";
            _ultRow.EnableInClassList("sg-cd-row--ready", ultReady || (ult != null && ult.IsCasting));
            //궁극기는 쓸 수 있는 동안 게이지가 계속 은은하게 빛난다 (쓸 수 있다는 걸 놓치지 않게)
            float ultGlow = ultReady && (ult == null || !ult.IsCasting) ? 0.25f + 0.25f * Mathf.Sin(Time.unscaledTime * 6f) : 0f;
            ApplyFlash(_ultRow, _ultFill, Mathf.Max(_ultFlash, ultGlow), _ultFlash);
        }

        private static void SetRow(VisualElement row, Label pips, VisualElement fill, Label time, int stack, int cap, float charge01, float interval, float flash)
        {
            var builder = new System.Text.StringBuilder();
            for (int i = 0; i < cap; i++) builder.Append(i < stack ? "●" : "○");
            pips.text = builder.ToString();
            float progress = stack >= cap ? cap : stack + Mathf.Clamp01(charge01);
            fill.style.width = Length.Percent(Mathf.Clamp01(progress / Mathf.Max(1, cap)) * 100f);
            //다 차지 않았으면 다음 1회까지 남은 초
            time.text = stack >= cap ? "준비" : $"{(1f - Mathf.Clamp01(charge01)) * interval:0.0}초";
            row.EnableInClassList("sg-cd-row--ready", stack > 0);
            ApplyFlash(row, fill, flash, flash);
        }

        //번쩍임: 줄 바탕이 금빛으로 빛났다 사라지고, 게이지가 하얗게 달아오르고, 줄이 살짝 커진다. 글자는 흰색 그대로 (어두운 판 위 금빛 반투명이라 읽힌다)
        private static void ApplyFlash(VisualElement row, VisualElement fill, float glow, float pop)
        {
            row.style.backgroundColor = new Color(1f, 0.84f, 0.21f, 0.32f * glow);
            row.style.borderTopLeftRadius = row.style.borderTopRightRadius = row.style.borderBottomLeftRadius = row.style.borderBottomRightRadius = 6f;
            row.style.paddingLeft = row.style.paddingRight = 4f;
            float scale = 1f + 0.07f * pop;
            row.style.scale = new Scale(new Vector2(scale, scale));
            fill.style.backgroundColor = Color.Lerp(new Color(0.988f, 0.835f, 0.208f), Color.white, glow);
        }

        private static VisualElement CooldownRow(VisualElement parent, string name, out Label pips, out VisualElement fill, out Label time)
        {
            var row = Element(parent, "sg-cd-row");
            var top = Element(row, "sg-cd-top");
            Text(top, name, "sg-cd-k");
            pips = Text(top, "", "sg-cd-p");
            time = Text(top, "", "sg-cd-t");
            var bar = Element(row, "sg-cd-bar");
            fill = Element(bar, "sg-cd-i");
            return row;
        }
        #endregion

        #region Private - Helpers
        private VisualElement Layer(string className)
        {
            var layer = new VisualElement();
            layer.AddToClassList(className);
            Stretch(layer);
            _root.Add(layer);
            return layer;
        }

        private static void Stretch(VisualElement element)
        {
            element.style.position = Position.Absolute;
            element.style.left = 0; element.style.top = 0; element.style.right = 0; element.style.bottom = 0;
            element.pickingMode = PickingMode.Ignore;
        }

        private static VisualElement Element(VisualElement parent, string classes)
        {
            var element = new VisualElement();
            foreach (var name in classes.Split(' ')) element.AddToClassList(name);
            parent.Add(element);
            return element;
        }

        private static Label Text(VisualElement parent, string text, string className)
        {
            var label = new Label(text);
            label.AddToClassList(className);
            parent.Add(label);
            return label;
        }

        private static void SetPicking(VisualElement element)
        {
            element.pickingMode = PickingMode.Ignore;
            foreach (var child in element.Children()) SetPicking(child);
        }

        //월드 자리 → 판 자리
        private bool TryPanel(Vector3 world, out Vector2 at)
        {
            at = default;
            var camera = Camera.main;
            if (camera == null || _root?.panel == null) return false;
            var screen = camera.WorldToScreenPoint(world);
            if (screen.z <= 0f) return false;
            at = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(screen.x, Screen.height - screen.y));
            return true;
        }

        private static float EaseOut(float t) => 1f - (1f - t) * (1f - t) * (1f - t);
        #endregion
    }
}
