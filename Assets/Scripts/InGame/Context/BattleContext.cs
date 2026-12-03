using System;
using System.Collections.Generic;
using InGame.Battle.Beat;
using InGame.Battle.Hazard;
using InGame.Fx;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Context
{
    /// <summary>
    /// 전투 전체가 같이 쓰는 상태와 이벤트. ObjectContext가 오브젝트 하나의 컴포넌트들을 잇듯이,
    /// 전투에 걸친 것들(보스 커맨드, 위험물, 타격감, 소리, 화면)을 잇는다.
    /// InGameContext가 만들어서 든다(Battle). 오브젝트의 컴포넌트는 ObjectContext.Battle로, 보스 커맨드는 ControllerBossAI.Battle로 닿는다.
    /// 요청하는 쪽(RequestXxx, PlayXxx, ShowXxx)은 누가 그리고 트는지 모른다. 받는 쪽(BattleFeel, BattleSfx, BattleCues, BattleStageView)이 이벤트를 구독한다.
    /// 받는 쪽이 없으면 요청은 버려진다. 그래서 화면과 소리 없이도 전투는 그대로 돈다
    /// </summary>
    public class BattleContext
    {
        #region Init
        public BattleContext()
        {
            //박 맞추기는 전투의 박을 기준으로 재므로 박자 시계를 넘겨받는다
            BeatSync = new BeatSync(Beat);
        }
        #endregion

        #region Beat
        //전투의 박자 시계. 보스의 박 커맨드와 플레이어의 정박 판정이 같은 박을 본다
        public BattleBeat Beat { get; } = new();
        //박 맞추기. 플레이어의 공격이 맞는 순간을 박 격자에 살짝 붙인다
        public BeatSync BeatSync { get; }
        #endregion

        #region Phrase
        //지금 도는 결투자 리듬 프레이즈 (머리 위 박 막대). 한 번에 하나만 돈다
        public BossPhraseState Phrase { get; } = new();
        #endregion

        #region Fx
        //연출 재생기. GameController가 오브젝트를 만들기 전에 넣고, 오브젝트의 FxBridge와 BattleFeel이 쓴다. 넣기 전에는 null이라 연출 없이 돈다
        public FxPlayer Fx { get; private set; }
        //레이어 프리팹 사전. 본체 그림을 따라 레이어를 띄우는 SpriteLayerFollower가 쓴다
        public SpriteLayerLibrary SpriteLayers { get; private set; }

        /// <summary>전투가 쓸 연출 재생기와 레이어 프리팹 사전을 넣는다. 씬이 내려갈 때 null로 비운다</summary>
        public void SetFx(FxPlayer fx, SpriteLayerLibrary spriteLayers)
        {
            Fx = fx;
            SpriteLayers = spriteLayers;
        }
        #endregion

        #region Fighter
        //전투에 나와 있는 오브젝트들. 궁극기나 카운터 공격처럼 판정 콜라이더 없이 범위 안의 상대를 찾는 쪽이 쓴다.
        //몸의 Transform을 같이 드는 것은 ObjectContext.Position이 물리 스텝마다만 갱신되어 화면의 자리와 어긋날 수 있어서다
        private readonly List<BattleFighter> _fighters = new();
        //등록할 때 매기는 번호. 연출 재생기(FxPlayer)가 따라갈 대상을 이 번호로 가리킨다. 0은 "대상 없음"이라 1부터 센다
        private int _nextFighterId;

        public IReadOnlyList<BattleFighter> Fighters => _fighters;

        /// <summary>오브젝트를 전투에 등록하고 그 번호를 돌려준다. 사라질 때 UnregisterFighter로 뺀다</summary>
        public int RegisterFighter(ObjectContext context, Transform transform)
        {
            int id = ++_nextFighterId;
            _fighters.Add(new BattleFighter(context, transform, id));
            return id;
        }

        public void UnregisterFighter(ObjectContext context)
        {
            for (int i = _fighters.Count - 1; i >= 0; i--)
            {
                if (_fighters[i].Context == context) _fighters.RemoveAt(i);
            }
        }

        public bool TryGetFighter(ObjectContext context, out BattleFighter fighter)
        {
            for (int i = 0; i < _fighters.Count; i++)
            {
                if (_fighters[i].Context != context) continue;
                fighter = _fighters[i];
                return true;
            }
            fighter = default;
            return false;
        }
        #endregion

        #region Feel
        //타격감 요청 (히트스톱 초, 흔들림 px). BattleFeel이 받는다
        public event Action<float, float> OnFeelRequested;
        //화면 섬광 요청. 색의 알파가 진하기다. BattleFeel이 받는다
        public event Action<Color> OnFlashRequested;
        //이번 프레임의 화면 흔들림 (1080p 기준 px). BattleFeel이 매 프레임 정하고, 카메라(CameraDirector)가 읽어서 월드 거리로 바꿔 더한다
        public Vector2 ShakePixels { get; private set; }

        /// <summary>히트스톱(초)과 흔들림(px)을 건다. 이미 더 큰 값이 걸려 있으면 그쪽이 남는다</summary>
        public void RequestFeel(float hitStop, float shake) => OnFeelRequested?.Invoke(hitStop, shake);

        public void RequestFlash(Color color) => OnFlashRequested?.Invoke(color);

        public void SetShakePixels(Vector2 pixels) => ShakePixels = pixels;
        #endregion

        #region Sound
        //효과음 요청 (클립, 크기, 높이). BattleSfx가 받는다
        public event Action<AudioClip, float, float> OnSoundRequested;
        //정한 시각(Time.time)에 정확히 울릴 효과음 요청 (클립, 크기, 높이, 시각)
        public event Action<AudioClip, float, float, float> OnSoundAtRequested;
        //플레이어 동작 드럼 요청 (동작, 박에 맞았는지)
        public event Action<DrumAction, bool> OnDrumRequested;

        public void PlaySound(AudioClip clip, float volume = 1f, float pitch = 1f) => OnSoundRequested?.Invoke(clip, volume, pitch);

        /// <summary>그 시각(Time.time)에 정확히 울린다. 이미 지났으면 바로 튼다. 박 맞추기의 맞는 소리에 쓴다</summary>
        public void PlaySoundAt(AudioClip clip, float volume, float pitch, float gameTime) => OnSoundAtRequested?.Invoke(clip, volume, pitch, gameTime);

        /// <summary>플레이어 동작 드럼. 박에 맞으면 또렷하게, 엇박이면 작고 먹먹하게 난다</summary>
        public void PlayDrum(DrumAction action, bool onBeat) => OnDrumRequested?.Invoke(action, onBeat);
        #endregion

        #region Cue
        //다음 타격: 누가(결투자), 언제(Time.time. 음수면 없음), 어떤 종류
        public Transform ThreatOwner { get; private set; }
        public float ThreatTime { get; private set; } = -1f;
        public ThreatKind ThreatKind { get; private set; }
        //크래시 타이밍 고리: 결투자와 그 카운터 공격 시각 (Time.time. 음수면 없음)
        public Transform CrashRingOwner { get; private set; }
        public float CrashRingTime { get; private set; } = -1f;
        //지금 카운터 자세인 결투자들 (머리 위 × 표식)
        private readonly List<Transform> _stances = new();
        public IReadOnlyList<Transform> Stances => _stances;
        //그 자리(월드)에 띄워 올릴 글자 요청 (자리, 글자, 색, 크기 배율). BattleCues가 받는다
        public event Action<Vector3, string, Color, float> OnCueRequested;

        /// <summary>다음 타격을 알린다. time은 맞는 순간(Time.time)</summary>
        public void SetThreat(Transform owner, float time, ThreatKind kind)
        {
            ThreatOwner = owner;
            ThreatTime = time;
            ThreatKind = kind;
        }

        /// <summary>그 결투자가 알린 다음 타격을 지운다. 다른 결투자가 알린 것은 건드리지 않는다</summary>
        public void ClearThreat(Transform owner)
        {
            if (ThreatOwner != owner) return;
            ThreatTime = -1f;
        }

        /// <summary>그 결투자의 다음 타격까지 남은 시간(초)과 종류. 예고를 보일 때(CueThreatShowBeats 박 전부터)만 true</summary>
        public bool TryGetThreat(Transform owner, out float left, out ThreatKind kind)
        {
            left = 0f;
            kind = ThreatKind.None;
            if (owner == null || ThreatOwner != owner || ThreatTime < 0f) return false;
            left = ThreatTime - Time.time;
            kind = ThreatKind;
            return left <= BeatSeconds * CueThreatShowBeats && left >= -0.15f;
        }

        /// <summary>크래시 타이밍 고리를 건다 (결투자 카운터 공격 시각). 음수면 끈다. 다른 결투자가 건 고리는 끄지 않는다</summary>
        public void SetCrashRing(Transform owner, float attackTime)
        {
            if (attackTime < 0f && CrashRingOwner != owner) return;
            CrashRingOwner = owner;
            CrashRingTime = attackTime;
        }

        /// <summary>그 결투자의 크래시 타이밍 고리: 카운터 공격까지 남은 시간(초)</summary>
        public bool TryGetCrashRing(Transform owner, out float left)
        {
            left = 0f;
            if (owner == null || CrashRingOwner != owner || CrashRingTime < 0f) return false;
            left = CrashRingTime - Time.time;
            return true;
        }

        /// <summary>카운터 자세 표식(×)을 켜고 끈다</summary>
        public void SetStance(Transform owner, bool on)
        {
            if (owner == null) return;
            _stances.Remove(owner);
            if (on) _stances.Add(owner);
        }

        /// <summary>사라진 결투자의 카운터 자세 표식을 지운다. 표식을 그리는 쪽이 매 프레임 부른다</summary>
        public void RemoveDestroyedStances()
        {
            for (int i = _stances.Count - 1; i >= 0; i--)
            {
                if (_stances[i] == null) _stances.RemoveAt(i);
            }
        }

        /// <summary>그 자리에 글자를 띄워 올린다 (카운터!, 피하는 법 등)</summary>
        public void ShowCue(Vector3 world, string text, Color color, float scale = 1f) => OnCueRequested?.Invoke(world, text, color, scale);

        /// <summary>그 대상의 머리 위에 글자를 띄워 올린다</summary>
        public void ShowCueAbove(Transform target, float height, string text, Color color, float scale = 1f)
        {
            if (target == null) return;
            ShowCue(target.position + Vector3.up * height, text, color, scale);
        }
        #endregion

        #region Screen
        //전투 화면 판(BattleStageView)이 떠 있는지. 떠 있으면 예고와 글자, 박 점을 그 판이 그리므로 BattleCues와 BattleHud는 자기 그림을 건너뛴다
        public bool IsStageViewReady { get; private set; }
        //화면이 따라가는 플레이어와 결투자 (HP 카드, 체력바, 머리 위 표식, 맞은 숫자)
        public ObjectContext StagePlayer { get; private set; }
        public Transform StagePlayerTransform { get; private set; }
        public ObjectContext StageBoss { get; private set; }
        public Transform StageBossTransform { get; private set; }
        //마지막 넉백 기록. PhysicsController가 남기고 박 맞추기 수치 표시(테스트 키)가 같이 보여준다
        public string KnockReport { get; private set; } = "넉백 기록 없음";

        public event Action OnStagePlayerChanged;
        public event Action OnStageBossChanged;
        //그 자리(월드)에 띄워 올릴 글자 알림 (자리, 글자, 색, 크기 배율)
        public event Action<Vector3, string, Color, float> OnPopRequested;
        //큰 알림 (제목, 설명, 띄워 두는 초, 경고 모양인지)
        public event Action<string, string, float, bool> OnBannerRequested;
        public event Action OnBannerHidden;
        //맞을 때 화면 가장자리를 붉게 (진하기)
        public event Action<float> OnHurtRequested;
        //플레이어의 공격이 맞았다 (콤보를 올린다)
        public event Action OnComboHit;
        //화면 이펙트 (불꽃, 고리, 빛줄기, 가로 충격파, X 표시)
        public event Action<ScreenFxRequest> OnScreenFxRequested;

        public void SetStageViewReady(bool ready) => IsStageViewReady = ready;

        /// <summary>화면이 따라갈 플레이어를 정한다 (HP 카드, 별, 방패, 맞은 숫자)</summary>
        public void SetStagePlayer(ObjectContext context, Transform transform)
        {
            if (context == null) return;
            StagePlayer = context;
            StagePlayerTransform = transform;
            OnStagePlayerChanged?.Invoke();
        }

        /// <summary>화면이 따라갈 결투자를 정한다 (체력바, 예고, 별, 데미지 숫자, 페이즈 알림)</summary>
        public void SetStageBoss(ObjectContext context, Transform transform)
        {
            if (context == null) return;
            StageBoss = context;
            StageBossTransform = transform;
            OnStageBossChanged?.Invoke();
        }

        public void SetKnockReport(string report) => KnockReport = report;

        /// <summary>그 자리(월드)에 글자를 띄워 올린다. 같은 글자의 중복을 거르려면 ShowCue를 쓴다</summary>
        public void RequestPop(Vector3 world, string text, Color color, float size = 1f) => OnPopRequested?.Invoke(world, text, color, size);

        /// <summary>큰 알림을 띄운다 (맵 패턴, 페이즈, K.O.)</summary>
        public void RequestBanner(string title, string sub, float duration, bool warn) => OnBannerRequested?.Invoke(title, sub, duration, warn);

        /// <summary>큰 알림을 바로 걷는다 (다시 하기로 씬을 다시 열 때)</summary>
        public void HideBanner() => OnBannerHidden?.Invoke();

        /// <summary>맞을 때 화면 가장자리를 붉게 한다</summary>
        public void RequestHurt(float alpha) => OnHurtRequested?.Invoke(alpha);

        /// <summary>플레이어의 공격이 맞았다고 알린다 (콤보)</summary>
        public void NotifyComboHit() => OnComboHit?.Invoke();

        /// <summary>불꽃을 뿌린다. direction과 spread는 도, 속도와 크기는 화면 판 기준이다</summary>
        public void RequestSparks(Vector3 world, Color color, int count, float direction, float spread, float speedMin, float speedMax, float life, float size, bool streak, float gravity = 600f)
            => OnScreenFxRequested?.Invoke(new ScreenFxRequest
            {
                Kind = ScreenFxKind.Sparks, World = world, Color = color, Count = count, Direction = direction, Spread = spread,
                From = speedMin, To = speedMax, Duration = life, Size = size, Streak = streak, Gravity = gravity,
            });

        /// <summary>고리가 r0에서 r1로 퍼진다</summary>
        public void RequestRing(Vector3 world, Color color, float r0, float r1, float duration, float width)
            => OnScreenFxRequested?.Invoke(new ScreenFxRequest
                { Kind = ScreenFxKind.Ring, World = world, Color = color, From = r0, To = r1, Duration = duration, Width = width });

        /// <summary>빛줄기 count개가 length0에서 length1로 뻗으며 돈다</summary>
        public void RequestRays(Vector3 world, Color color, int count, float length0, float length1, float duration, float width, float spin)
            => OnScreenFxRequested?.Invoke(new ScreenFxRequest
            {
                Kind = ScreenFxKind.Rays, World = world, Color = color, Count = count, From = length0, To = length1,
                Duration = duration, Width = width, Spin = spin,
            });

        /// <summary>가로 충격파가 반폭 half0에서 half1로 퍼진다</summary>
        public void RequestHLine(Vector3 world, Color color, float half0, float half1, float duration, float width)
            => OnScreenFxRequested?.Invoke(new ScreenFxRequest
                { Kind = ScreenFxKind.HLine, World = world, Color = color, From = half0, To = half1, Duration = duration, Width = width });

        /// <summary>X 표시를 띄운다</summary>
        public void RequestCross(Vector3 world, Color color, float size, float duration)
            => OnScreenFxRequested?.Invoke(new ScreenFxRequest
                { Kind = ScreenFxKind.Cross, World = world, Color = color, Size = size, Duration = duration });
        #endregion

        #region Arena
        //결투장을 좁혀 둔 것(Squeeze 커맨드)이 다 돌아오는 시각 (Time.time). 그 전에는 좁혀져 있다
        private float _squeezedUntil = -1f;
        //천장이 내려와 있는 좁히기인지 (아래쪽 패턴으로 몰아붙인다)
        private bool _isCeilingSqueeze;

        public bool IsSqueezed => Time.time < _squeezedUntil;
        public bool IsCeilingSqueezed => IsSqueezed && _isCeilingSqueeze;
        //마지막 좁히기가 다 됐을 때의 바닥 윗면과 천장 아랫면. 데미지 기둥이 이 공간 안에서만 나오게 그대로 쓴다
        public float SqueezedFloorTop { get; private set; }
        public float SqueezedCeilingBottom { get; private set; }

        //마지막 좁히기로 세운 덩어리들. 압축 패턴이 길어지면 이것들의 유지를 늘린다
        private readonly List<BossTerrainBlock> _squeezeBlocks = new();

        //솟아 있는 지형 덩어리들 (좁히기, 대지 올리기, 피아노 건반). 다른 패턴이 바뀐 바닥과 천장 높이를 물을 때 쓴다
        private readonly List<BossTerrainBlock> _terrainBlocks = new();

        /// <summary>
        /// 결투장을 좁혔다고 알린다. until은 다 돌아오는 시각(Time.time)이고, 이미 더 늦게까지 좁혀져 있으면 그쪽이 남는다.
        /// 좁혀져 있는 동안은 다른 좁히기를 고르지 않는다
        /// </summary>
        public void SetSqueeze(float until, float floorTop, float ceilingBottom, bool isCeilingSqueeze)
        {
            _squeezedUntil = Mathf.Max(_squeezedUntil, until);
            SqueezedFloorTop = floorTop;
            SqueezedCeilingBottom = ceilingBottom;
            _isCeilingSqueeze = isCeilingSqueeze;
            _squeezeBlocks.Clear();
        }

        /// <summary>좁히기로 세운 덩어리를 남긴다. SetSqueeze 뒤에 부른다</summary>
        public void AddSqueezeBlock(BossTerrainBlock block) => _squeezeBlocks.Add(block);

        /// <summary>
        /// 지금 좁혀져 있으면 좁힌 덩어리의 유지를 holdEnd(Time.time)까지 늘린다. 압축 패턴의 고화질 그림이 길게 지나가
        /// 사이클이 표의 유지 박보다 늦게 끝날 때 맵이 먼저 풀리지 않게 한다. 표의 유지가 더 길면 그대로 둔다. lowerTime은 다시 내려가는 데 걸리는 초다
        /// </summary>
        public void ExtendSqueezeHold(float holdEnd, float lowerTime)
        {
            if (!IsSqueezed) return;
            bool extended = false;
            for (int i = 0; i < _squeezeBlocks.Count; i++)
                if (_squeezeBlocks[i] != null && _squeezeBlocks[i].ExtendHold(holdEnd)) extended = true;
            if (extended) _squeezedUntil = Mathf.Max(_squeezedUntil, holdEnd + lowerTime);
        }

        public void RegisterTerrainBlock(BossTerrainBlock block) => _terrainBlocks.Add(block);
        public void UnregisterTerrainBlock(BossTerrainBlock block) => _terrainBlocks.Remove(block);

        /// <summary>
        /// 그 x에서 지금 밟을 바닥 높이: 원래 바닥(baseFloorY)과 그 위로 솟아 있는 바닥 덩어리의 윗면 중 높은 쪽.
        /// 맵이 바뀐 동안 다른 패턴(피아노, 기둥, 쓸기 등)이 바뀐 크기에 맞춰 나오게 한다
        /// </summary>
        public float GetFloorTop(float x, float baseFloorY)
        {
            float floor = baseFloorY;
            for (int i = 0; i < _terrainBlocks.Count; i++)
            {
                var block = _terrainBlocks[i];
                if (block != null && block.TryGetTop(x, out float top) && top > floor) floor = top;
            }
            return floor;
        }

        /// <summary>그 x에서 지금 천장 높이: 원래 천장(baseCeilingY)과 내려와 있는 천장 덩어리의 아랫면 중 낮은 쪽</summary>
        public float GetCeilingBottom(float x, float baseCeilingY)
        {
            float ceiling = baseCeilingY;
            for (int i = 0; i < _terrainBlocks.Count; i++)
            {
                var block = _terrainBlocks[i];
                if (block != null && block.TryGetBottom(x, out float bottom) && bottom < ceiling) ceiling = bottom;
            }
            return ceiling;
        }
        #endregion

        #region Hazard
        //결투장에 있는 떨어지는 기둥들 (떨어지는 중인 것과 박혀 있는 것). 다음 기둥 자리를 고르거나, 결투자가 기둥을 통과하고 부술 때 쓴다
        private readonly List<BossFallingPillar> _fallingPillars = new();
        public IReadOnlyList<BossFallingPillar> FallingPillars => _fallingPillars;

        //결투자가 맵 패턴(장애물)을 하는 중인지. 그동안 기둥과 큰 스킬 게이지가 쉰다
        public bool IsMapPatternPlaying { get; private set; }
        //지금 도는 맵 패턴 (미사일, 낙뢰, 레이저, 장벽). 한 번에 하나만 돈다. 없으면 null
        public BossMapEvent MapEvent { get; private set; }
        public bool IsMapEventActive => MapEvent != null;
        //지금 도는 피아노 건반. 한 번에 하나만 돌고, 도는 중에 또 부르면 그 건반의 시간을 늘린다. 없으면 null
        public BossPianoField PianoField { get; private set; }
        //결투자의 큰 스킬 게이지 (결정을 부수며 막는 퀘스트). 싸우는 동안만 있다. 없으면 null
        public BossOverdriveQuest OverdriveQuest { get; private set; }

        public void RegisterFallingPillar(BossFallingPillar pillar) => _fallingPillars.Add(pillar);
        public void UnregisterFallingPillar(BossFallingPillar pillar) => _fallingPillars.Remove(pillar);

        /// <summary>발이 어느 박힌 기둥 윗면 위에 있는지</summary>
        public bool IsStandingOnPillar(Vector2 feet)
        {
            for (int i = 0; i < _fallingPillars.Count; i++)
            {
                var pillar = _fallingPillars[i];
                if (pillar != null && pillar.IsTopUnder(feet)) return true;
            }
            return false;
        }

        public void SetMapPatternPlaying(bool playing) => IsMapPatternPlaying = playing;
        public void SetMapEvent(BossMapEvent mapEvent) => MapEvent = mapEvent;
        public void SetPianoField(BossPianoField pianoField) => PianoField = pianoField;
        public void SetOverdriveQuest(BossOverdriveQuest quest) => OverdriveQuest = quest;
        #endregion

        #region Counter
        //마지막으로 카운터 결과를 적용한 쌍과 그 프레임. 같은 순간에 같은 결과가 두 번 적용되지 않게 한다 (마법과 기계 판정이 한 번에 닿는 등)
        private ObjectContext _lastCounterAttacker, _lastCounterer;
        private int _lastCounterFrame = -1;

        /// <summary>이 프레임에 이 쌍의 카운터 결과를 처음 적용하는지. 처음이면 기록하고 true, 이미 적용했으면 false</summary>
        public bool TryBeginCounterResult(ObjectContext attacker, ObjectContext counterer)
        {
            if (_lastCounterFrame == Time.frameCount && _lastCounterAttacker == attacker && _lastCounterer == counterer) return false;
            _lastCounterFrame = Time.frameCount;
            _lastCounterAttacker = attacker;
            _lastCounterer = counterer;
            return true;
        }
        #endregion

        #region Ultimate
        //플레이어 궁극기의 상태. PlayerUltimate가 바꾸고 화면(BattleHud, BattleStageView)이 읽는다
        //궁극기를 가진 플레이어가 있는지
        public bool HasUltimate { get; private set; }
        //지금 게이지 (0 ~ UltMax)
        public float UltimateGauge { get; private set; }
        //시전을 시작한 시각 (Time.time). 음수면 시전 중이 아니다
        public float UltimateCastTime { get; private set; } = -1f;
        public bool IsUltimateCasting => UltimateCastTime >= 0f;
        //시전 앞부분의 컷씬 중인지. 그동안 화면을 어둡게 덮는다
        public bool IsUltimateCutscene => IsUltimateCasting && Time.time - UltimateCastTime < UltCutscene;

        public void SetHasUltimate(bool hasUltimate) => HasUltimate = hasUltimate;
        public void SetUltimateGauge(float gauge) => UltimateGauge = Mathf.Clamp(gauge, 0f, UltMax);
        public void SetUltimateCastTime(float castTime) => UltimateCastTime = castTime;
        #endregion
    }
}
