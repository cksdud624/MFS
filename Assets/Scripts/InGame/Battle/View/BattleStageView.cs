using System.Collections.Generic;
using InGame.Component;
using InGame.Context;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Common.GameDefine;
#if UNITY_EDITOR
using Common.Test;
#endif

namespace InGame.Battle.View
{
    /// <summary>
    /// 결투 화면 연출과 정보 (mori-kit 결투 미리보기의 StageDraw, PreviewHud를 메인으로 옮긴 것). 게임 화면 위에 uGUI 캔버스 하나로 얹힌다.
    ///  · 표식 층(.Marks): 스턴과 경직 중 머리 위 도는 별, 카운터 자세 방패 고리, 결투자 예고(뒤 빛, 머리 위 종류 표식, 박 점, 줄어드는 원),
    ///    크래시 타이밍 링, 무적 고리, 결투자 반격 횟수 마름모(발밑), 화면 아래 마디 박 점, 큰 스킬 게이지, 리듬 프레이즈 막대
    ///  · 이펙트 층(BattleFxField): 맞음 불꽃, 카운터 성공 고리와 빛줄기, 크래시, 월 바운스, 반격당함 X
    ///  · 글자 알림(데미지 숫자, 피하는 법, 카운터! 등), 큰 알림(맵 패턴, 페이즈, K.O.), 맞을 때 화면 가장자리 붉게(.Hud)
    ///  · 화면 정보(.Hud): HP 카드, 콤보, 대쉬, 카운터, 궁극기 줄
    /// 선과 원은 코드가 그리는 그래픽(UIVectorGraphic)에, 글과 칸은 프리팹에 있다. 프리팹은 UIPrefabBuilder가 만들고 GameController가 읽어서 Init한다.
    /// 요청은 BattleContext로 받는다(RequestPop, RequestBanner, RequestRing 등)
    /// </summary>
    public partial class BattleStageView : MonoBehaviour
    {
        #region Types
        //떠오르는 글자 하나
        private struct PopItem
        {
            public TMP_Text Label;
            public float Age;
            public Vector2 At;
            public float Size;
            public Color Color;
        }
        #endregion

        #region Fields
        [SerializeField] private Canvas _canvas;
        //표식 층, 이펙트 층, 화면 가장자리. 그리는 순서대로 놓여 있다
        [SerializeField] private UIVectorGraphic _marks;
        [SerializeField] private UIVectorGraphic _fxGraphic;
        [SerializeField] private UIVectorGraphic _hurtEdge;
        //글자 알림을 띄우는 곳과 그 원본. 원본을 복사해서 쓰고 다 쓰면 모아 둔다
        [SerializeField] private RectTransform _popRoot;
        [SerializeField] private TMP_Text _popTemplate;
        //화면 정보 전체. 따라갈 플레이어가 없으면 숨긴다
        [SerializeField] private GameObject _hud;
        [SerializeField] private TMP_Text _hpValue;
        [SerializeField] private RectTransform _hpFill;
        [SerializeField] private Image _hpFillImage;
        [SerializeField] private TMP_Text _comboNumber;
        [SerializeField] private TMP_Text _comboKey;
        [SerializeField] private BattleCooldownRow _dashRow;
        [SerializeField] private BattleCooldownRow _counterRow;
        [SerializeField] private BattleCooldownRow _ultRow;
        //큰 알림
        [SerializeField] private RectTransform _banner;
        [SerializeField] private CanvasGroup _bannerGroup;
        [SerializeField] private Image _bannerBack;
        [SerializeField] private Image _bannerTopLine;
        [SerializeField] private Image _bannerBottomLine;
        [SerializeField] private TMP_Text _bannerTitle;
        [SerializeField] private TMP_Text _bannerSub;
        //박 맞추기 수치 표시 (F9)
        [SerializeField] private GameObject _readoutBox;
        [SerializeField] private TMP_Text _readout;

        private BattleContext _battle;
        private BattleFxField _fx;
        //떠 있는 글자와 다 쓰고 돌려받은 글자
        private readonly List<PopItem> _popItems = new();
        private readonly Stack<TMP_Text> _popPool = new();
        private float _bannerAge = 99f, _bannerDuration = 2f, _hurtAlpha;
        private int _combo;
        private float _comboPop;
        //대쉬, 카운터, 궁극기가 쓸 수 있게 차오른 순간의 번쩍임 (1 → 0). 지난 값과 비교해 차오른 순간을 잡는다
        private float _dashFlash, _counterFlash, _ultFlash;
        private int _lastDashStack = -1, _lastCounterStack = -1;
        private bool _lastUltReady;
        //충전 점(●○)을 만들 때 쓰는 버퍼
        private readonly System.Text.StringBuilder _pipBuilder = new();

        //따라가는 오브젝트
        private ObjectContext _player, _boss;
        private Transform _playerTransform, _bossTransform;
        private int _playerHp = -1, _bossHp = -1;
        private float _lastBossHitTime = -1f;
        //결투자 기술 단계가 바뀌는 순간을 잡는다 (타격 번쩍)
        private BossMovePhase _lastMovePhase;

        //작업 도구가 판을 텍스처에 그리게 할 때 쓰는 카메라와 지금 그리는 텍스처. 처음 필요할 때 만든다
        private Camera _toolCamera;
        private RenderTexture _toolTarget;

        //캔버스의 크기(px). 표식과 이펙트, 글자는 이 칸의 왼쪽 위를 0, 0으로 보는 화면 좌표로 잰다
        private Vector2 CanvasSize => ((RectTransform)_canvas.transform).rect.size;
        #endregion

        #region Init
        public void Init(BattleContext battle)
        {
            _battle = battle;

            _fx = new BattleFxField();
            _popTemplate.gameObject.SetActive(false);
            _banner.gameObject.SetActive(false);
            _readoutBox.SetActive(false);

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
            //Init 전에는 따라갈 전투가 없다
            if (_battle == null) return;
            _canvas.enabled = !BattleToolLink.HideBattleUi;
            //작업 도구가 텍스처를 주면 화면 대신 그 텍스처에 그린다 (킷 작업실의 미리보기 칸)
            if (BattleToolLink.Panel != _toolTarget) ApplyToolTarget(BattleToolLink.Panel);

            float deltaTime = Time.unscaledDeltaTime;
            UpdateReadout();
            _fx.Tick(deltaTime);
            TickPops(deltaTime);
            TickBanner(deltaTime);
            _hurtAlpha = Mathf.Max(0f, _hurtAlpha - deltaTime * StageHurtFadeSpeed);
            _comboPop = Mathf.Max(0f, _comboPop - deltaTime * StageComboPopDecay);
            //공격이 한동안 안 맞으면 콤보가 끊긴다
            if (_combo > 0 && Time.time - _lastBossHitTime > BattleComboTimeout) _combo = 0;
            UpdateHud();
            TickBossMovePhase();
            DrawMarks();
            DrawFx();
            DrawHurtEdge();
        }

        private void OnDestroy()
        {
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
            if (_toolCamera != null) Destroy(_toolCamera.gameObject);
        }
        #endregion

        #region Event Handlers
        //따라갈 플레이어가 정해졌다 (HP 카드, 별, 방패, 맞은 숫자)
        private void HandleStagePlayerChanged()
        {
            if (_player != null) _player.OnHpChanged -= HandlePlayerHp;
            _player = _battle.StagePlayer;
            _playerTransform = _battle.StagePlayerTransform;
            _playerHp = _player.Hp;
            _player.OnHpChanged += HandlePlayerHp;
        }

        //따라갈 결투자가 정해졌다 (예고, 별, 데미지 숫자, 페이즈 알림)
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
            if (!TryGetScreenPoint(request.World, out var at)) return;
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

        //플레이어가 맞았다: 붉은 숫자, 불꽃, 가장자리 (mori-kit PlayerHurt). 맞으면 콤보가 끊긴다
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

        //결투자가 맞았다: 데미지 숫자(정박이면 금빛 ♪), 불꽃 (mori-kit Damage)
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
            if (string.IsNullOrEmpty(text) || !TryGetScreenPoint(world, out var at)) return;
            AddPop(text, at, color, size);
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

        //이 판이 스스로 내는 이펙트 (맞은 숫자 옆의 불꽃, 고리)
        private void Sparks(Vector3 world, Color color, int count, float direction, float spread, float minSpeed, float maxSpeed, float life, float size, bool streak, float gravity = 600f)
        {
            if (!TryGetScreenPoint(world, out var at)) return;
            _fx.Sparks(at, color, count, direction, spread, minSpeed, maxSpeed, life, size, streak, gravity);
        }

        private void Ring(Vector3 world, Color color, float startRadius, float endRadius, float duration, float width)
        {
            if (!TryGetScreenPoint(world, out var at)) return;
            _fx.Ring(at, color, startRadius, endRadius, duration, width);
        }

        private void DrawFx()
        {
            _fxGraphic.Clear();
            _fx.Draw(_fxGraphic);
            _fxGraphic.Commit();
        }
        #endregion

        #region Private - Tool Target
        /// <summary>
        /// 작업 도구가 준 텍스처가 있으면 전용 카메라로 그 텍스처에 그리고, 없으면 다시 화면 위에 바로 그린다.
        /// 화면 위(Overlay)는 텍스처에 그릴 수 없어서, 그리는 동안만 카메라를 쓰는 방식(ScreenSpaceCamera)으로 바꾼다
        /// </summary>
        private void ApplyToolTarget(RenderTexture target)
        {
            _toolTarget = target;
            if (target == null)
            {
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _canvas.worldCamera = null;
                if (_toolCamera != null)
                {
                    _toolCamera.targetTexture = null;
                    _toolCamera.enabled = false;
                }
                return;
            }

            if (_toolCamera == null) _toolCamera = CreateToolCamera();
            _toolCamera.targetTexture = target;
            _toolCamera.enabled = true;
            _canvas.renderMode = RenderMode.ScreenSpaceCamera;
            _canvas.worldCamera = _toolCamera;
            _canvas.planeDistance = 1f;
        }

        //이 캔버스만 보는 카메라. 바탕은 투명하게 지워서 도구가 게임 화면 위에 겹쳐 놓을 수 있게 한다
        private Camera CreateToolCamera()
        {
            var go = new GameObject("Battle Stage Tool Camera");
            go.transform.SetPositionAndRotation(BattleStageToolCameraPosition, Quaternion.identity);
            var toolCamera = go.AddComponent<Camera>();
            toolCamera.orthographic = true;
            toolCamera.clearFlags = CameraClearFlags.SolidColor;
            toolCamera.backgroundColor = Color.clear;
            toolCamera.cullingMask = 1 << gameObject.layer;
            toolCamera.nearClipPlane = 0.01f;
            toolCamera.farClipPlane = 10f;
            return toolCamera;
        }
        #endregion

        #region Private - Helpers
        //월드 자리 → 화면 좌표(캔버스 왼쪽 위 0, 0, 아래로 +y, px). 카메라 뒤면 false.
        //뷰포트 비율로 옮겨서, 화면에 그릴 때와 도구의 텍스처에 그릴 때(캔버스 크기가 다를 수 있다) 같은 식을 쓴다
        private bool TryGetScreenPoint(Vector3 world, out Vector2 at)
        {
            at = default;
            var camera = Camera.main;
            if (camera == null) return false;
            var viewport = camera.WorldToViewportPoint(world);
            if (viewport.z <= 0f) return false;
            var size = CanvasSize;
            at = new Vector2(viewport.x * size.x, (1f - viewport.y) * size.y);
            return true;
        }

        private static float EaseOut(float t) => 1f - (1f - t) * (1f - t) * (1f - t);

        private static Color WithAlpha(Color color, float alpha) => new(color.r, color.g, color.b, color.a * alpha);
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
