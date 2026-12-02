using System.Collections.Generic;
using Common;
using Cysharp.Threading.Tasks;
using InGame.Component;
using InGame.Context;
using UnityEngine;
using UnityEngine.UIElements;
using static Common.GameDefine;
#if UNITY_EDITOR
using Common.Test;
using InGame.Battle.Beat;
#endif

namespace InGame.Battle.View
{
    /// <summary>
    /// 결투 화면 연출 · 정보 (mori-kit 결투 미리보기의 StageDraw · PreviewHud를 메인으로 옮긴 것). 게임 화면 위에 UI 툴킷 판 하나로 얹힌다.
    ///  · 표식 층: 스턴 · 경직 중 머리 위 도는 별, 카운터 자세 방패 고리, 결투자 예고(뒤 빛 · 머리 위 종류 표식 · 박 점 · 줄어드는 원),
    ///            크래시 타이밍 링, 무적 고리, 결투자 반격 횟수 마름모(발밑), 화면 아래 마디 박 점
    ///  · 이펙트 층(BattleFxField): 맞음 불꽃, 카운터 성공 고리 · 빛줄기, 크래시, 월 바운스, 반격당함 X …
    ///  · 글자 알림(데미지 숫자 · 피하는 법 · 카운터! …), 큰 알림(맵 패턴 · 페이즈 · K.O.), 맞을 때 화면 가장자리 붉게
    ///  · 화면 정보: HP 카드, 결투자 체력바 · 상태, 콤보, 대쉬 · 카운터 · 궁극기 행
    /// 모양은 코드가 직접 정하고 색은 GameDefine의 StageColor를 쓴다. 테마는 UI/BattleStageTheme(Unity 기본 테마)이고 Init에서 Addressables로 읽는다. 요청은 BattleContext로 받는다(RequestPop, RequestBanner, RequestRing ...). GameController가 만들고 Init한다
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
        private BattleContext _battle;
        //테마를 읽은 곳. 내려갈 때 놓는다
        private AssetManager _assets;
        private PanelSettings _panel;
        private UIDocument _document;
        private VisualElement _root, _marks, _pops, _hurtEdge, _banner, _hud;
        private BattleFxField _fx;
        private Label _bannerTitle, _bannerSub;
        private float _bannerAge = 99f, _bannerDuration = 2f, _hurtAlpha;
        private readonly List<PopItem> _popItems = new();
        //박 맞추기 수치 표시 (F9)
        private VisualElement _readoutBox;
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

        #region Init
        public async UniTask Init(BattleContext battle, AssetManager assets)
        {
            _battle = battle;
            _assets = assets;

            //1600 × 900 기준으로 맞춰 줄이고, 게임 화면은 지우지 않고 위에 얹는다
            _panel = ScriptableObject.CreateInstance<PanelSettings>();
            _panel.name = "Battle Stage Panel";
            var theme = await assets.LoadAssetAsync<ThemeStyleSheet>(AssetPathBattleStageTheme);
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

            _battle.OnStagePlayerChanged += HandleStagePlayerChanged;
            _battle.OnStageBossChanged += HandleStageBossChanged;
            _battle.OnPopRequested += Pop;
            _battle.OnBannerRequested += Banner;
            _battle.OnBannerHidden += HideBanner;
            _battle.OnHurtRequested += Hurt;
            _battle.OnComboHit += NoteHit;
            _battle.OnScreenFxRequested += HandleScreenFxRequested;
            _battle.SetStageViewReady(true);
#if UNITY_EDITOR
            EditorTestKeys.OnToggleBeatSync += OnTestToggleBeatSync;
            EditorTestKeys.OnToggleBeatSyncReadout += OnTestToggleBeatSyncReadout;
#endif
            //이 판보다 먼저 정해진 대상이 있으면 바로 따라간다
            if (_battle.StagePlayer != null) HandleStagePlayerChanged();
            if (_battle.StageBoss != null) HandleStageBossChanged();
        }
        #endregion

        #region LifeCycle
        private void Update()
        {
            //Init이 테마를 읽는 동안에는 판이 아직 없다
            if (_root == null) return;
            _root.style.display = BattleToolLink.HideBattleUi ? DisplayStyle.None : DisplayStyle.Flex;
            //작업 도구가 텍스처를 주면 화면 대신 그 텍스처에 그린다 (킷 작업실의 미리보기 칸)
            var toolTarget = BattleToolLink.Panel;
            if (_panel.targetTexture != toolTarget)
            {
                _panel.targetTexture = toolTarget;
                _panel.clearColor = toolTarget != null;
                _panel.colorClearValue = Color.clear;
            }
            float dt = Time.unscaledDeltaTime;
            UpdateReadout();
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
            _assets?.ReleaseAsset(AssetPathBattleStageTheme);
#if UNITY_EDITOR
            EditorTestKeys.OnToggleBeatSync -= OnTestToggleBeatSync;
            EditorTestKeys.OnToggleBeatSyncReadout -= OnTestToggleBeatSyncReadout;
#endif
            if (_battle != null)
            {
                _battle.OnStagePlayerChanged -= HandleStagePlayerChanged;
                _battle.OnStageBossChanged -= HandleStageBossChanged;
                _battle.OnPopRequested -= Pop;
                _battle.OnBannerRequested -= Banner;
                _battle.OnBannerHidden -= HideBanner;
                _battle.OnHurtRequested -= Hurt;
                _battle.OnComboHit -= NoteHit;
                _battle.OnScreenFxRequested -= HandleScreenFxRequested;
                _battle.SetStageViewReady(false);
            }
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
        //따라갈 플레이어가 정해졌다 (HP 카드 · 별 · 방패 · 맞은 숫자)
        private void HandleStagePlayerChanged()
        {
            if (_player != null) _player.OnHpChanged -= HandlePlayerHp;
            _player = _battle.StagePlayer;
            _playerTransform = _battle.StagePlayerTransform;
            _playerHp = _player.Hp;
            _player.OnHpChanged += HandlePlayerHp;
        }

        //따라갈 결투자가 정해졌다 (체력바 · 예고 · 별 · 데미지 숫자 · 페이즈 알림)
        private void HandleStageBossChanged()
        {
            if (_boss != null)
            {
                _boss.OnHpChanged -= HandleBossHp;
                _boss.OnPhaseChanged -= HandleBossPhase;
                _boss.OnDead -= HandleBossDead;
            }
            _boss = _battle.StageBoss;
            _bossTransform = _battle.StageBossTransform;
            _bossHp = _boss.Hp;
            _boss.OnHpChanged += HandleBossHp;
            _boss.OnPhaseChanged += HandleBossPhase;
            _boss.OnDead += HandleBossDead;
        }

        //화면 이펙트 요청 (월드 자리). 화면 밖(카메라 뒤)이면 그리지 않는다
        private void HandleScreenFxRequested(ScreenFxRequest request)
        {
            if (!TryPanel(request.World, out var at)) return;
            switch (request.Kind)
            {
                case ScreenFxKind.Sparks:
                    _fx.Sparks(at, request.Color, request.Count, request.Direction, request.Spread, request.From, request.To,
                        request.Duration, request.Size, request.Streak, request.Gravity);
                    break;
                case ScreenFxKind.Ring:
                    _fx.Ring(at, request.Color, request.From, request.To, request.Duration, request.Width);
                    break;
                case ScreenFxKind.Rays:
                    _fx.Rays(at, request.Color, request.Count, request.From, request.To, request.Duration, request.Width, request.Spin);
                    break;
                case ScreenFxKind.HLine:
                    _fx.HLine(at, request.Color, request.From, request.To, request.Duration, request.Width);
                    break;
                case ScreenFxKind.Cross:
                    _fx.Cross(at, request.Color, request.Size, request.Duration);
                    break;
            }
        }

        //플레이어가 맞았다: 붉은 숫자 · 불꽃 · 가장자리 (mori-kit PlayerHurt). 맞으면 콤보가 끊긴다
        private void HandlePlayerHp(int hp, int maxHp)
        {
            int lost = _playerHp - hp;
            _playerHp = hp;
            if (lost <= 0 || _playerTransform == null) return;
            var body = _playerTransform.position + Vector3.up * 1.2f;
            Pop(body + Vector3.up * 1.4f + Vector3.right * 0.5f, "−" + lost, StageColorHurt);
            Sparks(body, StageColorHurt, 16, 90f, 180f, 120f, 500f, 0.5f, 3f, false, 800f);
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
            var color = beat ? StageColorGold : _player != null && _player.ActionType is ActionType.Counter or ActionType.CounterAttack ? StageColorMagenta : new Color(0.3f, 0.9f, 1f);
            var body = _bossTransform.position + Vector3.up * 1.4f;
            Pop(body + new Vector3(Random.Range(-0.5f, 0.5f), 0.6f, 0f), lost + (beat ? " ♪" : ""), color);
            float facing = _player != null && _player.Direction == Direction.Left ? 180f : 0f;
            Sparks(body, color, beat ? 14 : 8, facing, 70f, 160f, 600f, 0.35f, 2.6f, true, 300f);
            if (beat) Ring(body, StageColorGold, 6f, 70f, 0.3f, 3f);
        }

        private void HandleBossPhase(int phase)
        {
            bool last = _boss != null && phase >= _boss.PhaseCount - 1;
            Banner($"PHASE {phase + 1}", last ? "마지막 페이즈 — 더 빠르고 더 세다. 쓰러뜨리면 끝" : "체력바가 다시 찼다 — 더 빠르고 더 세진다", 2.6f, last);
            _battle.RequestFlash(new Color(1f, 0.85f, 0.4f, 0.6f));
        }

        private void HandleBossDead()
        {
            Banner("K.O.", "결투자를 쓰러뜨렸다", 3f, false);
            _battle.RequestFlash(new Color(1f, 0.85f, 0.4f, 0.8f));
        }
        #endregion

        #region Private - Requests
        //그 자리(월드)에 글자를 띄워 올린다 (mori-kit Pop)
        private void Pop(Vector3 world, string text, Color color, float size = 1f)
        {
            if (string.IsNullOrEmpty(text) || !TryPanel(world, out var at)) return;
            AddPop(text, at, color, size);
        }

        //큰 알림 (mori-kit Banner): 맵 패턴 · 페이즈 · K.O.
        private void Banner(string title, string sub, float duration, bool warn)
        {
            if (_banner == null) return;
            _bannerTitle.text = title;
            _bannerSub.text = sub;
            _banner.EnableInClassList("sg-banner--warn", warn);
            LookBannerWarn(warn);
            _banner.style.display = DisplayStyle.Flex;
            _bannerAge = 0f;
            _bannerDuration = duration;
        }

        //큰 알림을 바로 걷는다 (다시 하기로 씬을 다시 열 때)
        private void HideBanner()
        {
            if (_banner == null) return;
            _bannerAge = _bannerDuration + 1f;
            _banner.style.display = DisplayStyle.None;
            _combo = 0;
        }

        //맞을 때 화면 가장자리를 붉게 (mori-kit hurt)
        private void Hurt(float alpha) => _hurtAlpha = Mathf.Max(_hurtAlpha, alpha);

        //플레이어 공격이 맞았다 (콤보를 올린다)
        private void NoteHit()
        {
            _combo++;
            _comboPop = 1f;
            _lastBossHitTime = Time.time;
        }

        //이 판이 스스로 내는 이펙트 (맞은 숫자 옆의 불꽃 · 고리)
        private void Sparks(Vector3 world, Color color, int count, float direction, float spread, float speedMin, float speedMax, float life, float size, bool streak, float gravity = 600f)
        {
            if (!TryPanel(world, out var at)) return;
            _fx.Sparks(at, color, count, direction, spread, speedMin, speedMax, life, size, streak, gravity);
        }

        private void Ring(Vector3 world, Color color, float r0, float r1, float duration, float width)
        {
            if (!TryPanel(world, out var at)) return;
            _fx.Ring(at, color, r0, r1, duration, width);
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
            if (!_battle.Phrase.Active || _battle.Phrase.Boss == null) return;
            if (!TryPanel(_battle.Phrase.Boss.position + Vector3.up * (CueThreatHeight + 1.7f), out var anchor)) return;
            string notes = _battle.Phrase.Notes;
            int cells = notes.Length;
            if (cells == 0) return;
            const float cellWidth = 16f, gap = 4f, height = 12f;
            float total = cells * cellWidth + (cells - 1) * gap;
            var left = new Vector2(anchor.x - total * 0.5f, anchor.y - height * 0.5f);
            float cell = _battle.Phrase.CellSeconds;
            bool responding = time >= _battle.Phrase.ResponseStart;
            float start = responding ? _battle.Phrase.ResponseStart : _battle.Phrase.CallStart;
            float progress = (time - start) / cell;
            var results = _battle.Phrase.Results;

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
                    'j' => StageColorJump,
                    'd' => StageColorDash,
                    'c' => StageColorGold,
                    'k' or 'K' => StageColorStance,
                    _ => StageColorCounter,
                };
                bool heavy = note == 'X' || note == 'K';
                float grow = heavy ? 4f : 0f;
                var result = i < results.Length ? results[i] : BossPhraseState.Result.Pending;
                float alpha;
                if (!responding) alpha = progress >= i ? 1f : 0.35f;
                else if (result != BossPhraseState.Result.Pending) alpha = 1f;
                else alpha = Mathf.Abs(progress - i) < 1.5f ? 0.75f + 0.25f * Mathf.Sin(time * 30f) : 0.55f;
                if (result == BossPhraseState.Result.Perfect || result == BossPhraseState.Result.Parried) color = result == BossPhraseState.Result.Perfect ? StageColorGold : Color.white;
                else if (result == BossPhraseState.Result.Hit) color = StageColorHurt;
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
                painter.strokeColor = responding ? StageColorGold : Color.white;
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
            var quest = _battle.OverdriveQuest;
            if (quest == null) return;
            //임시(2026/12/02): 큰 스킬이 꺼진 페이즈(OverdriveFromPhase 전)에는 게이지가 쓰이지 않으므로 빈 틀도 그리지 않는다
            if (_boss == null || _boss.Phase < OverdriveFromPhase) return;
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
            var color = gauge < 0.6f ? StageColorGold : gauge < 0.85f ? new Color(1f, 0.55f, 0.2f) : new Color(1f, 0.28f, 0.22f);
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
                StrokeCircle(painter, chest, 1.35f * unit, WithAlpha(StageColorCounter, 0.5f * pulse), 12f);
                StrokeCircle(painter, chest, 1.35f * unit, WithAlpha(Color.white, 0.9f), 2.5f);
            }
            //스턴 · 경직: 머리 위 도는 별
            if (_player.IsDamaged && TryPanel(_playerTransform.position + Vector3.up * 2.9f, out var head))
                Stars(painter, head, unit, time, StageColorHurt);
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
            if (!_battle.TryGetThreat(_bossTransform, out float left, out var kind)) return;
            if (kind is not (ThreatKind.Melee or ThreatKind.Low or ThreatKind.Charge)) return;

            float lead = BeatSeconds * CueThreatShowBeats;
            float k = Mathf.Clamp01(left / lead);
            float target = 1.35f * unit;
            float radius = target * (1f + 2.2f * k);
            bool press = left <= BeatSeconds * CueCounterPressBeats;
            var color = press ? StageColorGold : KindColor(kind);
            //목표 원 (몸 둘레)
            StrokeCircle(painter, chest, target, WithAlpha(color, press ? 0.6f : 0.3f), 2f);
            //누를 때: 목표 원이 금빛으로 빛난다
            if (press) StrokeCircle(painter, chest, target, WithAlpha(StageColorGold, 0.28f + 0.2f * (1f - Mathf.Clamp01(left / (BeatSeconds * CueCounterPressBeats)))), 12f);
            //줄어드는 고리
            if (left >= 0f) StrokeCircle(painter, chest, Mathf.Max(target, radius), WithAlpha(color, 0.95f), press ? 4f : 3f);
        }

        private void DrawBoss(Painter2D painter, float time)
        {
            if (!TryPanel(_bossTransform.position, out var feet) || !TryPanel(_bossTransform.position + Vector3.up * 1.4f, out var chest)) return;
            float unit = Mathf.Max(8f, Vector2.Distance(feet, chest) / 1.4f);
            DrawBossMove(painter, feet, chest, unit, time);

            //예고: 뒤 빛(종류 색) — 칠 때가 가까울수록 진하고 크다
            bool threat = _battle.TryGetThreat(_bossTransform, out float left, out var kind);
            float telegraph = BeatSeconds * CueThreatShowBeats;
            float wind = threat ? Mathf.Clamp01(1f - left / telegraph) : 0f;
            var color = KindColor(kind);
            if (_boss.IsCountering) { color = StageColorStance; wind = 1f; }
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
                StrokeCircle(painter, chest, 1.5f * unit, WithAlpha(StageColorStance, 0.55f * pulse), 14f);
                StrokeCircle(painter, chest, 1.5f * unit, WithAlpha(Color.white, 0.85f), 3f);
            }
            //경직: 머리 위 도는 금빛 별
            if (_boss.IsDamaged && TryPanel(_bossTransform.position + Vector3.up * 3.0f, out var head))
                Stars(painter, head, unit, time, new Color(1f, 0.9f, 0.4f));

            //예고 표식: 종류 표식 + 박 점(남은 박) + 박마다 줄어드는 원
            if ((threat || _boss.IsCountering) && !_boss.IsDamaged && TryPanel(_bossTransform.position + Vector3.up * CueThreatHeight, out var top))
            {
                bool stance = kind == ThreatKind.Counter || _boss.IsCountering;
                float size = 1f;
                Glyph(painter, top, kind, stance, color, 0.6f + 0.4f * wind, size);
                float leftBeats = threat ? left / BeatSeconds : 0f;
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
            if (_battle.TryGetCrashRing(_bossTransform, out float ringLeft))
            {
                float lead = CrashRingLeadBeats * BeatSeconds, window = CrashGoodBeats * BeatSeconds;
                if (ringLeft <= lead && ringLeft >= -window)
                {
                    float target = Mathf.Max(8f, 1.3f * unit);
                    float kk = Mathf.Clamp01(1f - ringLeft / lead);
                    float radius = Mathf.Lerp(target * CrashRingSize, target, kk);
                    bool inWindow = Mathf.Abs(ringLeft) <= window;
                    StrokeCircle(painter, chest, target, WithAlpha(StageColorStance, 0.35f), 2f);
                    if (inWindow) StrokeCircle(painter, chest, target, WithAlpha(StageColorGold, 0.35f), 10f);
                    StrokeCircle(painter, chest, Mathf.Max(target, radius), WithAlpha(inWindow ? StageColorGold : StageColorStance, 0.95f), inWindow ? 4f : 3f);
                }
            }

            //결투자 반격 횟수: 발밑 마름모 (채움 = 쓸 수 있음)
            int caps = CounterMaxStack;
            for (int i = 0; i < caps; i++)
            {
                var dot = feet + new Vector2((i - (caps - 1) * 0.5f) * 0.45f * unit, 0.35f * unit);
                bool on = _boss.CounterStack >= i + 1;
                painter.fillColor = on ? WithAlpha(StageColorStance, 0.9f) : WithAlpha(StageColorStance, 0.15f);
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
            double now = _battle.Beat.Now;
            float phase = (float)(now - System.Math.Floor(now));
            float pulse = Mathf.Pow(Mathf.Clamp01(1f - phase * 4f), 3f);
            int beatInBar = (((int)System.Math.Floor(now)) % 4 + 4) % 4;
            for (int i = 0; i < 4; i++)
            {
                var center = new Vector2(size.x * 0.5f + (i - 1.5f) * 26f, size.y - 78f);
                bool current = i == beatInBar;
                float radius = current ? 6f + 4f * pulse : 4f;
                var color = i == 0 ? StageColorGold : new Color(0.75f, 0.85f, 1f);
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
                painter.strokeColor = WithAlpha(StageColorHurt, _hurtAlpha * 0.22f * (1f - i / 6f));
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
                    painter.strokeColor = WithAlpha(StageColorGold, 0.25f);
                    painter.lineWidth = 6f;
                    painter.BeginPath();
                    painter.Arc(feet, 1.15f * unit, new Angle(0f, AngleUnit.Degree), new Angle(180f, AngleUnit.Degree));
                    painter.Stroke();
                    painter.strokeColor = WithAlpha(StageColorGold, 0.95f);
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
        private static void Glyph(Painter2D painter, Vector2 c, ThreatKind kind, bool stance, Color color, float alpha, float size)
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
                case ThreatKind.Charge:
                    painter.MoveTo(c + size * new Vector2(-16, -12)); painter.LineTo(c + size * new Vector2(-4, 0)); painter.LineTo(c + size * new Vector2(-16, 12));
                    painter.MoveTo(c + size * new Vector2(0, -12)); painter.LineTo(c + size * new Vector2(12, 0)); painter.LineTo(c + size * new Vector2(0, 12));
                    break;
                case ThreatKind.Projectile:
                    painter.Stroke();
                    painter.fillColor = WithAlpha(color, alpha);
                    for (int i = -1; i <= 1; i++) FillCircle(painter, c + size * new Vector2(i * 12, 0), 5f * size);
                    return;
                case ThreatKind.Low:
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
        public static Color KindColor(ThreatKind kind) => kind switch
        {
            ThreatKind.Low => StageColorJump,
            ThreatKind.Projectile => StageColorAttack,
            ThreatKind.Charge => StageColorDash,
            ThreatKind.Counter => StageColorStance,
            _ => StageColorCounter,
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
            Look(label, "sg-pop");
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
            Look(_banner, "sg-banner");
            _bannerTitle = new Label();
            _bannerTitle.AddToClassList("sg-banner-t");
            Look(_bannerTitle, "sg-banner-t");
            _bannerSub = new Label();
            _bannerSub.AddToClassList("sg-banner-s");
            Look(_bannerSub, "sg-banner-s");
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
        //박 맞추기 수치 표시 (에디터 테스트 키로 켠다): 마지막 타격 기록과 넉백 기록
        private void UpdateReadout()
        {
            bool show = _battle.BeatSync.ShowReadout && _playerTransform != null;
            _readoutBox.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (show) _readout.text = $"[F8 박 보정 {(_battle.BeatSync.Enabled ? "켜짐" : "꺼짐")}]  {_battle.BeatSync.LastReport}\n{_battle.KnockReport}";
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
            //임시(2026/12/02): 위 가운데 보스 체력바(BossView)와 이름 · 체력 · 페이즈가 겹쳐서 숨긴다
            foeTop.style.display = DisplayStyle.None;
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
            float gauge = _battle.UltimateGauge;
            bool ultCasting = _battle.IsUltimateCasting;
            bool ultReady = gauge >= UltCost - 0.001f;
            if (ultReady && !_lastUltReady) _ultFlash = 1f;
            _lastUltReady = ultReady;
            _ultFlash = Mathf.Max(0f, _ultFlash - dt * HudReadyFlashFade);
            _ultFill.style.width = Length.Percent(Mathf.Clamp01(gauge / Mathf.Max(1f, UltMax)) * 100f);
            _ultTime.text = ultCasting ? "폭격 중" : ultReady ? "C 준비" : $"{gauge / Mathf.Max(1f, UltMax) * 100f:0}%";
            _ultRow.EnableInClassList("sg-cd-row--ready", ultReady || ultCasting);
            _ultRow.style.opacity = ultReady || ultCasting ? 1f : CooldownDimOpacity;
            //궁극기는 쓸 수 있는 동안 게이지가 계속 은은하게 빛난다 (쓸 수 있다는 걸 놓치지 않게)
            float ultGlow = ultReady && !ultCasting ? 0.25f + 0.25f * Mathf.Sin(Time.unscaledTime * 6f) : 0f;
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
            row.style.opacity = stack > 0 ? 1f : CooldownDimOpacity;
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

        #region Private - HUD Look
        //임시(2026/12/02): 예전엔 HUD 모양(sg-*)을 킷 스타일 파일(MoriStage.uss)에서 빌려 썼다. 게임이 킷에 기대지 않게 같은 모양을 코드로 정한다.
        //클래스 이름은 그대로 두었으니, 나중에 게임 쪽 스타일 파일이나 새 HUD로 바꿀 때 이 부분만 걷어내면 된다
        private const float CooldownDimOpacity = 0.6f;
        private static readonly Color HudGold = new Color32(252, 213, 53, 255);
        private static readonly Color HudPanel = new(10f / 255f, 12f / 255f, 18f / 255f, 0.78f);
        private static readonly Color HudPanelDeep = new(10f / 255f, 12f / 255f, 18f / 255f, 0.84f);
        private static readonly Color HudTrack = new(1f, 1f, 1f, 0.10f);
        private static readonly Color HudSoft = new Color32(213, 217, 224, 255);

        private static void Look(VisualElement e, string className)
        {
            var s = e.style;
            switch (className)
            {
                case "sg-card": s.backgroundColor = HudPanel; Border(e, 1f, new Color(1f, 1f, 1f, 0.12f)); Radius(e, 12f); Pad(e, 10f, 14f); break;
                case "sg-hp": s.position = Position.Absolute; s.left = 18; s.top = 18; s.width = 300; break;
                case "sg-row": s.flexDirection = FlexDirection.Row; s.justifyContent = Justify.SpaceBetween; s.alignItems = Align.Center; break;
                case "sg-k": TextLook(e, 13, true, HudGold); s.letterSpacing = 3; break;
                case "sg-v": TextLook(e, 16, true, Color.white); break;
                case "sg-bar": Track(e, 12f, 6f); s.marginTop = 6; break;
                case "sg-bar-i": FillBar(e, new Color32(51, 217, 140, 255), 6f, 100f); break;
                case "sg-top": s.position = Position.Absolute; s.top = 16; s.left = Length.Percent(30); s.right = Length.Percent(30); s.alignItems = Align.Center; break;
                case "sg-wave": TextLook(e, 14, true, HudGold); s.marginTop = 6; s.letterSpacing = 2; break;
                case "sg-foe-k": TextLook(e, 13, true, new Color32(255, 138, 147, 255)); s.marginTop = 8; break;
                case "sg-foebar": Track(e, 10f, 5f); s.width = Length.Percent(100); s.marginTop = 4; break;
                case "sg-foebar-i": FillBar(e, new Color32(255, 90, 104, 255), 5f, 100f); break;
                case "sg-combo": s.position = Position.Absolute; s.right = 28; s.top = Length.Percent(22); s.alignItems = Align.Center; break;
                case "sg-combo-n": TextLook(e, 64, true, Color.white); Shadow(e, 4f, 14f); break;
                case "sg-combo-k": TextLook(e, 13, true, HudGold); s.letterSpacing = 6; break;
                case "sg-cd":
                    s.position = Position.Absolute; s.right = 18; s.bottom = 64; s.width = 250;
                    s.backgroundColor = HudPanelDeep; Border(e, 1f, new Color(1f, 1f, 1f, 0.14f)); Radius(e, 12f); Pad(e, 8f, 12f);
                    break;
                case "sg-cd-row": s.marginTop = 3; s.marginBottom = 3; s.opacity = CooldownDimOpacity; break;
                case "sg-cd-top": s.flexDirection = FlexDirection.Row; s.alignItems = Align.Center; break;
                case "sg-cd-k": TextLook(e, 14, true, new Color32(242, 244, 248, 255)); break;
                case "sg-cd-p": TextLook(e, 14, false, HudGold); s.marginLeft = 8; break;
                case "sg-cd-t": TextLook(e, 12, true, HudSoft); s.marginLeft = StyleKeyword.Auto; break;
                case "sg-cd-bar": Track(e, 6f, 3f); s.backgroundColor = new Color(1f, 1f, 1f, 0.12f); s.marginTop = 4; break;
                case "sg-cd-i": FillBar(e, HudGold, 3f, 0f); break;
                case "sg-banner":
                    s.position = Position.Absolute; s.left = 0; s.right = 0; s.top = Length.Percent(30); s.alignItems = Align.Center;
                    s.paddingTop = 18; s.paddingBottom = 18; s.borderTopWidth = 2; s.borderBottomWidth = 2; s.opacity = 0f;
                    break;
                case "sg-banner-t": TextLook(e, 54, true, Color.white); Shadow(e, 3f, 12f); break;
                case "sg-banner-s": TextLook(e, 18, true, HudSoft); s.marginTop = 4; break;
                case "sg-pop": s.position = Position.Absolute; s.width = 160; s.unityTextAlign = TextAnchor.MiddleCenter; TextLook(e, 24, true, Color.white); Shadow(e, 2f, 8f); break;
            }
        }

        //큰 알림: 보통은 금빛 줄, 경고(맵 패턴 등)는 주황 줄에 붉은 바탕
        private void LookBannerWarn(bool warn)
        {
            var line = warn ? (Color)new Color32(255, 106, 42, 255) : HudGold;
            _banner.style.borderTopColor = line;
            _banner.style.borderBottomColor = line;
            _banner.style.backgroundColor = warn ? new Color(40f / 255f, 6f / 255f, 4f / 255f, 0.78f) : new Color(5f / 255f, 6f / 255f, 10f / 255f, 0.72f);
            _bannerTitle.style.color = warn ? (Color)new Color32(255, 178, 122, 255) : Color.white;
        }

        private static void TextLook(VisualElement e, int size, bool bold, Color color)
        {
            e.style.fontSize = size;
            e.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
            e.style.color = color;
            e.style.whiteSpace = WhiteSpace.NoWrap;
        }

        private static void Shadow(VisualElement e, float y, float blur) =>
            e.style.textShadow = new TextShadow { offset = new Vector2(0f, y), blurRadius = blur, color = new Color(0f, 0f, 0f, 0.95f) };

        private static void Track(VisualElement e, float height, float radius)
        {
            e.style.height = height;
            e.style.backgroundColor = HudTrack;
            e.style.overflow = Overflow.Hidden;
            Radius(e, radius);
        }

        private static void FillBar(VisualElement e, Color color, float radius, float widthPercent)
        {
            e.style.height = Length.Percent(100);
            e.style.width = Length.Percent(widthPercent);
            e.style.backgroundColor = color;
            Radius(e, radius);
        }

        private static void Radius(VisualElement e, float r)
        {
            e.style.borderTopLeftRadius = r; e.style.borderTopRightRadius = r;
            e.style.borderBottomLeftRadius = r; e.style.borderBottomRightRadius = r;
        }

        private static void Pad(VisualElement e, float vertical, float horizontal)
        {
            e.style.paddingTop = vertical; e.style.paddingBottom = vertical;
            e.style.paddingLeft = horizontal; e.style.paddingRight = horizontal;
        }

        private static void Border(VisualElement e, float width, Color color)
        {
            e.style.borderTopWidth = width; e.style.borderBottomWidth = width; e.style.borderLeftWidth = width; e.style.borderRightWidth = width;
            e.style.borderTopColor = color; e.style.borderBottomColor = color; e.style.borderLeftColor = color; e.style.borderRightColor = color;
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
            foreach (var name in classes.Split(' ')) { element.AddToClassList(name); Look(element, name); }
            parent.Add(element);
            return element;
        }

        private static Label Text(VisualElement parent, string text, string className)
        {
            var label = new Label(text);
            label.AddToClassList(className);
            Look(label, className);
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

        #region Editor
#if UNITY_EDITOR
        //박 맞추기 테스트 키 (F8): 켜고 끄기. 켠 것과 끈 것을 비교한다
        private void OnTestToggleBeatSync()
        {
            _battle.BeatSync.SetEnabled(!_battle.BeatSync.Enabled);
            if (_playerTransform != null)
                Pop(_playerTransform.position + Vector3.up * 3.4f, _battle.BeatSync.Enabled ? "박 보정 켜짐" : "박 보정 꺼짐", _battle.BeatSync.Enabled ? StageColorGold : StageColorSoft, 0.9f);
        }

        //박 맞추기 테스트 키 (F9): 화면 아래 수치 표시
        private void OnTestToggleBeatSyncReadout() => _battle.BeatSync.SetShowReadout(!_battle.BeatSync.ShowReadout);
#endif
        #endregion
    }
}
