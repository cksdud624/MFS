using System.Threading;
using Common;
using Common.Scene.Parameter;
using Cysharp.Threading.Tasks;
using Generated.Table;
using InGame.Battle;
using InGame.Battle.Feel;
using InGame.Battle.View;
using InGame.Context;
using InGame.Fx;
using InGame.Object;
using InGame.World;
using UnityEngine;
using static Common.AssetKeys;
using static Common.GameDefine;

namespace InGame
{
    /// <summary>
    /// Main 씬의 게임을 준비한다. 지금은 이야기(Quest 표)를 거치지 않고, 들어오자마자 보스전을 벌인다.
    /// 여기서는 맵과 카메라를 만들고 시작 Zone에 플레이어를 세운다. 그 플레이어를 BossBattleController에 넘기면,
    /// 플레이어가 선 Zone이 보스 스테이지가 되고 보스를 세우는 것부터 끝까지는 BossBattleController가 맡는다
    /// </summary>
    public class GameController : MonoBehaviour
    {
        #region Fields
        private InGameContext _inGameContext;
        private ObjectSpawner _objectSpawner;
        //플레이어 주변 Zone만 불러둔다. 매 프레임 갱신 등록을 씬이 내려갈 때 해제한다
        private ZoneStreamer _zoneStreamer;
        //플레이어를 따라가는 카메라. 매 프레임 갱신 등록을 씬이 내려갈 때 해제한다. 메인 카메라가 없으면 null
        private CameraDirector _cameraDirector;
        //보스전. 이벤트 구독과 Zone 잠금, 체력바 프리팹을 씬이 내려갈 때 거둔다
        private BossBattleController _bossBattle;
        //보스나 플레이어가 쓰러져서 다시 하기(R)를 받을 수 있는지
        private bool _canRestart;
        //레이어 프리팹 사전. 띄운 이펙트 조명을 씬이 내려갈 때 거둔다
        private SpriteLayerLibrary _spriteLayers;
        //전투 화면 판 프리팹을 읽었는지. 읽었으면 씬이 내려갈 때 놓는다
        private bool _isBattleStageViewLoaded;
        #endregion

        #region Init
        public async UniTask Init(SceneParameterMain sceneParameterMain)
        {
            _inGameContext = new();
            //보스나 플레이어가 쓰러지면 다시 하기를 받는다
            _inGameContext.OnObjectDefeated += HandleObjectDefeated;
            _inGameContext.OnRestart += HandleRestart;
            _objectSpawner = gameObject.AddComponent<ObjectSpawner>();
            _objectSpawner.Init(_inGameContext);

            var tableManager = Global.Instance.TableManager;
            var cancellationToken = this.GetCancellationTokenOnDestroy();
            var assets = Global.Instance.AssetManager;
            //전투 수치는 GameDefine의 상수 자리에서 바로 읽히므로 무엇보다 먼저 건다
            CombatTuning.SetCurrent(await assets.LoadAssetAsync<CombatTuning>(AssetPathCombatTuning));

            //맵은 Zone 프리팹을 격자에 이어 붙여 만든다. 표가 틀리면 에러만 남기고 맞는 Zone으로 진행한다
            ZoneLayout.TryBuild(tableManager.MapRecord.GetAllRecord(), tableManager.ZoneRecord.GetAllRecord(), out var zoneLayout);
            var zoneRoot = new GameObject("Zones").transform;
            _zoneStreamer = new ZoneStreamer(zoneLayout, new PrefabZoneLoader(Global.Instance.AssetManager, zoneRoot),
                _inGameContext, Camera.main, cancellationToken);
            //카메라는 Zone 끝을 넘어 보여주지 않으므로 Zone 배치와 지금 맵을 받는다
            _cameraDirector = CreateCameraDirector(zoneLayout);
            //전투의 화면, 소리, 타격감. 플레이어와 보스가 Init하면서 내는 요청(화면이 따라갈 대상 등)을 놓치지 않게 그보다 먼저 만든다
            await CreateBattleViews(assets, tableManager);

            //플레이어와 보스가 선 뒤에 Init을 끝낸다. Init이 끝나면 로딩 화면이 걷히므로, 먼저 끝내면 아무도 없는 맵이 보인다
            var player = await SpawnPlayer(zoneLayout, tableManager, cancellationToken);
            if (player == null) return;
            //플레이어는 쓰러져도 사라지지 않고 Hp가 0이 된 것만 알린다. 그때 다시 하기를 받는다
            player.Context.OnHpDepleted += HandlePlayerDown;

            _bossBattle = new BossBattleController();
            await _bossBattle.Init(_inGameContext, zoneLayout, _zoneStreamer);
            await _bossBattle.StartStage(player, _objectSpawner, tableManager);
        }
        #endregion

        #region LifeCycle
        private void OnDestroy()
        {
            if (_inGameContext != null)
            {
                _inGameContext.OnObjectDefeated -= HandleObjectDefeated;
                _inGameContext.OnRestart -= HandleRestart;
                if (_inGameContext.Player != null) _inGameContext.Player.Context.OnHpDepleted -= HandlePlayerDown;
            }
            //잠근 Zone을 풀어야 하므로 Zone보다 먼저 거둔다
            _bossBattle?.Dispose();
            _zoneStreamer?.Dispose();
            _cameraDirector?.Dispose();
            if (Global.Instance != null)
            {
                //레이어 사전이 Fx 폴더의 프리팹을 들고 있으므로 Fx 에셋을 놓기 전에 거둔다
                _spriteLayers?.Dispose();
                _inGameContext?.Battle.SetFx(null, null);
#if UNITY_EDITOR
                BattleToolLink.SetBattle(null);
#endif
                FxPlayerLoader.Release(Global.Instance.AssetManager);
                if (_isBattleStageViewLoaded) Global.Instance.AssetManager.ReleaseAsset<GameObject>(LoadTarget.UI, UIBattleStageView);
                Global.Instance.AssetManager.ReleaseAsset(AssetPathCombatTuning);
            }
        }
        #endregion

        #region Event Handlers
        //다시 하기 입력(R. ControllerPlayer가 읽어서 넘긴다). 보스나 플레이어가 쓰러진 뒤에만 받아서 씬을 처음부터 다시 연다
        //(플레이어 · 보스 · 맵이 모두 처음 상태로)
        private void HandleRestart()
        {
            if (!_canRestart) return;
            _canRestart = false;
            _inGameContext.Battle.HideBanner();
            Global.Instance.SceneLoader.ReloadScene();
        }

        //쓰러지는 모션이 끝난 뒤에 온다. 보스를 쓰러뜨리면 다시 하기 안내를 띄운다
        private void HandleObjectDefeated(ObjectBase target)
        {
            if (ReferenceEquals(target, null) || _canRestart) return;
            if (target.IsPlayer || target.Context == null || !target.Context.IsBoss) return;
            _canRestart = true;
            _inGameContext.Battle.RequestBanner("K.O.", "R 키를 누르면 다시 시작", RestartBannerDuration, false);
        }

        private void HandlePlayerDown()
        {
            if (_canRestart) return;
            _canRestart = true;
            _inGameContext.Battle.RequestBanner("패배", "R 키를 누르면 다시 시작", RestartBannerDuration, true);
        }
        #endregion

        #region Private
        /// <summary>
        /// 시작 Zone(PlayerStartZoneId)에 플레이어를 세운다. 그 Zone을 다 불러온 뒤에 세운다. 바닥이 생기기 전에 세우면 떨어진다.
        /// Zone이 없거나 세우지 못하면 null
        /// </summary>
        private async UniTask<ObjectBase> SpawnPlayer(ZoneLayout zoneLayout, TableManager tableManager, CancellationToken cancellationToken)
        {
            if (zoneLayout == null || !zoneLayout.HasZone(PlayerStartZoneId))
            {
                Debug.LogError($"Player start zone {PlayerStartZoneId} is not defined in Zone table.");
                return null;
            }

            //플레이어가 서기 전에는 컬링 기준이 없어서 고정해야 올라온다. 고정은 풀지 않는다.
            //풀면 플레이어를 기준으로 한 컬링이 돌기 전에(기준 Zone이 없는 채로) 그 Zone이 내려간다
            await _zoneStreamer.Pin(new[] { PlayerStartZoneId }, cancellationToken);
            await _objectSpawner.SpawnPlayer(tableManager.ObjectRecord.GetRecord(PlayerObjectId),
                zoneLayout.ToWorld(PlayerStartZoneId, PlayerStartPosition));

            if (_inGameContext.Player == null)
                Debug.LogError($"Player ({PlayerObjectId}) could not be spawned.");
            return _inGameContext.Player;
        }

        /// <summary>
        /// 전투의 요청(BattleContext)을 받아서 그리고 트는 쪽을 만든다. 이 오브젝트의 자식으로 두어서 씬과 같이 내려간다.
        /// 연출 재생기와 레이어 프리팹 사전도 여기서 만들어 전투에 넣는다.
        /// 오브젝트의 FxBridge와 SpriteLayerFollower가 Init에서 전투의 것을 받아 가므로 플레이어와 보스보다 먼저 만든다
        /// </summary>
        private async UniTask CreateBattleViews(AssetManager assets, TableManager tableManager)
        {
            var battle = _inGameContext.Battle;
            var fx = await FxPlayerLoader.Create(assets, tableManager);
            _spriteLayers = new SpriteLayerLibrary();
            await _spriteLayers.Init(assets);
            battle.SetFx(fx, _spriteLayers);
#if UNITY_EDITOR
            //작업 도구는 전투보다 먼저 켜져 있어서 지금 전투를 이 통로로 들여다본다
            BattleToolLink.SetBattle(battle);
#endif
            //전투 빠르기(Time.timeScale)를 쥐고 있어서 가장 먼저 만든다
            CreateChild<BattleFeel>("BattleFeel").Init(battle);
            CreateChild<BattleSfx>("BattleSfx").Init(battle);
            //화면 판이 떠 있으면 예고와 글자, 박 점을 그 판이 그린다. BattleCues와 BattleHud가 그것을 보고 자기 그림을 건너뛰므로 판을 먼저 만든다
            var stageView = await CreateBattleStageView(assets);
            if (stageView != null) stageView.Init(battle);
            CreateChild<BattleCues>("BattleCues").Init(battle);
            CreateChild<BattleHud>("BattleHud").Init(battle);
        }

        /// <summary>전투 화면 판 프리팹을 받아 이 오브젝트 아래에 띄운다. 프리팹이 없어도 전투는 돌아야 하므로 에러만 남기고 null을 돌려준다</summary>
        private async UniTask<BattleStageView> CreateBattleStageView(AssetManager assets)
        {
            var prefab = await assets.LoadAssetAsync<GameObject>(LoadTarget.UI, UIBattleStageView);
            if (prefab == null)
            {
                Debug.LogError($"{UIBattleStageView} is missing. Build it with the editor menu UI > Build All UI.");
                return null;
            }
            _isBattleStageViewLoaded = true;

            if (Instantiate(prefab, transform).TryGetComponent(out BattleStageView view)) return view;

            Debug.LogError($"{UIBattleStageView} has no {nameof(BattleStageView)}.");
            return null;
        }

        private T CreateChild<T>(string childName) where T : MonoBehaviour
        {
            var child = new GameObject(childName);
            child.transform.SetParent(transform, false);
            return child.AddComponent<T>();
        }

        private CameraDirector CreateCameraDirector(ZoneLayout zoneLayout)
        {
            var camera = Camera.main;
            if (camera != null) return new CameraDirector(camera, _inGameContext, zoneLayout, _zoneStreamer);

            Debug.LogError("Main camera is missing. Tag the scene camera as MainCamera.");
            return null;
        }
        #endregion
    }
}
