#if UNITY_EDITOR
using System.Collections.Generic;
using Common;
using InGame.Component;
using InGame.Object;
using Kit.Tool;
using UnityEditor;
using UnityEngine;
using static Common.GameDefine;

namespace Kit.Overlay
{
    /// <summary>
    /// 킷 작업실 ‘순간 전체 미리보기’ (2026/11/30). 게임은 멈춰 둔 채, 연출 탭의 카드 시간에 맞춰
    /// 실제 게임이 그 순간에 보여 주는 것을 실제 플레이어 위에 그린다 → 되감기, 한 프레임, 개별 보기.
    ///  · 애니메이션: 메인 클립(Animation/(번호)/Attack1.anim …)을 그 시각으로 샘플한다. 공격 → 그 타의 준비(ReadyAttack) → 준비(Ready) 순서도 메인과 같다
    ///  · 메인 이펙트: 메인 프리팹(Effect/(번호)/Dash.prefab …)을 그 시각 모습으로 (플레이어 공격 이펙트는 게임처럼 숨김, UseKitSwingFx)
    ///  · 판정: AttackHitBox 표의 박스를 켜지는 시간에만 표시한다. 전진: AdvanceDistance나 대쉬 거리만큼 캐릭터를 밀어 보여 준다
    /// 끝나면(탭을 닫거나 게임을 진행하면) 자리와 그림을 원래대로 돌린다. 메인 데이터는 읽기만 한다
    /// </summary>
    public static class OverlayMoment
    {
        #region Types
        //판정 박스 하나 (AttackHitBox 표 한 줄)
        private sealed class Box { public float Start, Duration; public Vector2 Offset, Size; }

        //미리보기할 순간 하나. 카드 이름이 바뀔 때 메인 표와 에셋에서 한 번 만든다
        private sealed class Moment
        {
            public string Key;
            //공격, 대쉬 본체 클립, 그 타의 준비 클립, 이어지는 준비(반복) 클립
            public AnimationClip Main, After, Loop;
            //본체 클립이 끝나는 시각(행동 끝)
            public float ActionTime;
            //카드 0초가 순간의 몇 초인지 (적중 카드는 판정이 켜지는 때)
            public float CardOffset;
            public readonly List<Box> Boxes = new();
            //전진, 대쉬로 미는 거리와 시간
            public float MoveDistance, MoveTime;
            public GameObject FxPrefab;
            //이펙트가 나오는 시각, 뿜기를 멈추는 시각
            public float FxDelay, FxEmitTime;
            //이펙트가 캐릭터를 따라가는지
            public bool FxFollow;
            //자연스러운 길이(초)
            public float Length;
            //창에 띄울 메인 데이터 요약
            public string Info;
        }
        #endregion

        #region Fields
        //공격 순간 길이에 더하는 여유(초)
        private const float MomentTailSeconds = 0.3f;
        //대쉬 순간 길이의 범위(초)
        private const float DashLengthMin = 0.4f;
        private const float DashLengthMax = 2.5f;
        //파티클 길이를 모를 때 쓰는 이펙트 길이(초)
        private const float FxLengthFallback = 0.6f;
        //이펙트를 처음부터 다시 흘릴 때의 한 칸(초)
        private const float FxSimulateStep = 1f / 60f;
        //이펙트 파티클 난수 씨앗 (되감아도 같은 모습이 나오게 고정한다)
        private const uint FxSeedBase = 1234;
        private const uint FxSeedStride = 7919;
        //판정 박스를 공격 도형보다 위에 그리는 정렬 차이
        private const int BoxSortingOffset = 10;
        private static readonly Color BoxColor = new(1f, 0.25f, 0.3f, 0.35f);

        //지금 그리는 순간
        private static Moment _moment;
        //순간을 그리는 실제 플레이어
        private static ObjectBase _player;
        //움직이기 전 자리 (되돌릴 자리)
        private static Vector3 _startPosition;
        //바꾸기 전 플레이어 스프라이트
        private static Sprite _savedSprite;
        //플레이어 자리와 그림을 바꿔 둔 상태인지
        private static bool _applied;
        //그 시각 모습으로 만든 메인 이펙트
        private static GameObject _fx;
        private static ParticleSystem[] _fxSystems;
        //이펙트를 마지막으로 맞춘 시각. 같은 시각이면 다시 흘리지 않는다
        private static float _fxAge = -1f;
        //판정 박스를 그리는 렌더러 (다시 쓴다)
        private static readonly List<SpriteRenderer> BoxViews = new();
        //판정 박스용 흰 스프라이트
        private static Sprite _white;
        #endregion

        #region Public
        /// <summary>순간을 그리는 중이면 시작 자리(카드 위치 기준). 게임이 카드를 틀 때처럼 움직이기 전 자리를 쓴다</summary>
        public static bool TryStartPosition(ObjectBase who, out Vector2 position)
        {
            position = _startPosition;
            return _applied && who != null && who == _player;
        }

        /// <summary>DevOverlay.LateUpdate에서 (애니메이션이 쓴 뒤)</summary>
        public static void LateTick(bool covering)
        {
            string key = covering && RealFx.Enabled && RealFx.MomentOn ? RealFx.MomentKey : null;
            var player = key != null ? FindPlayer() : null;
            if (key == null || player == null)
            {
                Restore();
                return;
            }
            if (_moment == null || _moment.Key != key || _player != player)
            {
                Restore();
                _player = player;
                _moment = Build(key, player);
                RealFx.MomentInfo = _moment.Info;
                RealFx.MomentLength = _moment.Length;
            }
            if (!_applied)
            {
                _startPosition = player.transform.position;
                var renderer = player.GetComponent<SpriteRenderer>();
                _savedSprite = renderer != null ? renderer.sprite : null;
                _applied = true;
            }

            float t = Mathf.Max(0f, RealFx.MomentCharTime + _moment.CardOffset);
            int facing = player.Context.Direction == Direction.Left ? -1 : 1;

            //전진, 대쉬 이동
            float move = RealFx.ShowMove ? MoveAt(_moment, t) * facing : 0f;
            player.transform.position = _startPosition + new Vector3(move, 0f, 0f);

            //애니메이션
            if (RealFx.ShowAnim) SampleAnimation(_moment, player.gameObject, t);
            else RestoreSprite();

            //메인 이펙트
            if (RealFx.ShowMainFx && _moment.FxPrefab != null && t >= _moment.FxDelay) SyncFx(_moment, player, facing, t - _moment.FxDelay);
            else ClearFx();

            //판정
            SyncBoxes(_moment, player, facing, RealFx.ShowBoxes ? t : -1f);
        }

        /// <summary>오버레이가 사라질 때 (또는 캐릭터 자리를 바꾸기 전에) 원래대로 돌리고 판정 박스를 지운다</summary>
        public static void Shutdown()
        {
            Restore();
            foreach (var view in BoxViews) if (view != null) Object.Destroy(view.gameObject);
            BoxViews.Clear();
        }
        #endregion

        #region Private - Build
        private static Moment Build(string key, ObjectBase player)
        {
            var moment = new Moment { Key = key };
            long id = player.Context.ObjectData.Id;
            int step = AttackStep(key);
            if (step > 0) BuildAttack(moment, player, id, step, key.StartsWith("hero.hit."));
            else if (key == "hero.dash" || key == "hero.backdash") BuildDash(moment, id);
            else moment.Info = "이 순간은 아직 전체 미리보기가 없어요(지금은 검기 1~3타 · 적중 · 대쉬). 연출 카드만 보여요.";
            if (!RealFx.GameKeys.Contains(key))
                moment.Info = (moment.Info != null ? moment.Info + "\n" : "") + "※ 이 카드는 실제 게임에서 틀지 않아요.";
            return moment;
        }

        //공격 카드면 몇 타인지 (1~3), 아니면 0
        private static int AttackStep(string key)
        {
            bool attack = key.StartsWith("hero.slash") || key.StartsWith("hero.mech") || key.StartsWith("hero.hit.slash") || key.StartsWith("hero.hit.mech");
            if (!attack) return 0;
            char c = key[key.Length - 1];
            return c >= '1' && c <= '3' ? c - '0' : 0;
        }

        private static void BuildAttack(Moment moment, ObjectBase player, long id, int step, bool hit)
        {
            var tables = Global.Instance != null ? Global.Instance.TableManager : null;
            var commands = tables?.AttackCommandRecord.GetCommands(player.Context.ObjectData, new string((char)('0' + AttackButtonDefault), step));
            if (commands == null || commands.Count == 0)
            {
                moment.Info = $"메인 표(AttackCommand)에 {step}타 커맨드가 없어요.";
                return;
            }
            int animation = 0;
            float firstHit = -1f;
            foreach (var command in commands)
            {
                if (animation == 0 && command.Animation > 0) animation = command.Animation;
                moment.ActionTime = Mathf.Max(moment.ActionTime, command.AttackTime);
                if (moment.MoveTime <= 0f && command.AdvanceDistance != 0f)
                {
                    moment.MoveDistance = command.AdvanceDistance;
                    moment.MoveTime = Mathf.Max(0.001f, command.AdvanceTime);
                }
                foreach (long hitBoxId in command.AttackHitBox)
                {
                    var hitBox = tables.AttackHitBoxRecord.GetRecord(hitBoxId);
                    if (hitBox == null || hitBox.Duration <= 0f) continue;
                    moment.Boxes.Add(new Box { Start = hitBox.StartTime, Duration = hitBox.Duration, Offset = hitBox.HitBoxOffset, Size = hitBox.HitBoxSize });
                    if (firstHit < 0f || hitBox.StartTime < firstHit) firstHit = hitBox.StartTime;
                }
            }
            moment.Main = Clip(id, "Attack", animation);
            moment.After = Clip(id, "ReadyAttack", animation);
            moment.Loop = Clip(id, "Ready", 0);
            //적중 카드는 판정이 켜지는 순간에 나온다
            if (hit && firstHit > 0f) moment.CardOffset = firstHit;
            moment.Length = moment.ActionTime + (moment.After != null ? moment.After.length : 0f) + MomentTailSeconds - moment.CardOffset;
            //플레이어 공격 이펙트는 게임에서 그림을 숨긴다(연출 카드가 맡는다)
            string fxNote = UseKitSwingFx ? "메인 공격 이펙트는 게임에서도 숨김(카드가 그림)" : "메인 공격 이펙트 표시";
            moment.Info = $"메인: {Name(moment.Main, $"Attack{animation}")} → {Name(moment.After, "준비 없음")} · 행동 {moment.ActionTime:0.00}초" +
                          $" · 판정 {moment.Boxes.Count}개" + (firstHit >= 0f ? $"(첫 판정 {firstHit:0.00}초)" : "") +
                          (moment.MoveTime > 0f ? $" · 전진 {moment.MoveDistance:0.##}칸 / {moment.MoveTime:0.00}초" : "") + $" · {fxNote}" +
                          (moment.CardOffset > 0f ? $"\n적중 카드라 카드 0초 = 공격 {moment.CardOffset:0.00}초(그 앞은 안 보여요)" : "");
        }

        private static void BuildDash(Moment moment, long id)
        {
            //대쉬는 물리 스텝 단위로만 움직이므로 메인처럼 시간을 스텝 수로 맞춘다
            int steps = Mathf.Max(1, Mathf.RoundToInt(DashDuration / Time.fixedDeltaTime));
            float dashTime = steps * Time.fixedDeltaTime;
            moment.Main = Clip(id, "Dash", 0);
            moment.After = null;
            moment.Loop = Clip(id, "Ready", 0);
            moment.ActionTime = dashTime;
            moment.MoveDistance = DashDistance;
            moment.MoveTime = dashTime;
            moment.FxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{AssetPathEffect}{id}/Dash{AssetExtensionPrefab}");
            moment.FxDelay = 0f;
            moment.FxEmitTime = dashTime;
            moment.FxFollow = true;
            moment.Length = Mathf.Clamp(FxLength(moment.FxPrefab), DashLengthMin, DashLengthMax);
            moment.Info = $"메인: {Name(moment.Main, "Dash 클립 없음")} {dashTime:0.00}초 → 준비 · 이동 {DashDistance:0.##}칸 · 이펙트 {(moment.FxPrefab != null ? "Dash 프리팹(따라감)" : "Dash 프리팹 없음")}";
        }

        private static string Name(Object o, string fallback) => o != null ? o.name : fallback;

        private static AnimationClip Clip(long id, string type, int variant)
        {
            string name = variant > 0 ? $"{type}{variant}" : type;
            return AssetDatabase.LoadAssetAtPath<AnimationClip>($"{AssetPathAnimation}{id}/{name}{AssetExtensionAnimation}");
        }

        private static float FxLength(GameObject prefab)
        {
            if (prefab == null) return FxLengthFallback;
            float length = 0f;
            foreach (var ps in prefab.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                length = Mathf.Max(length, main.startDelay.constantMax + main.duration + main.startLifetime.constantMax);
            }
            return length > 0f ? length : FxLengthFallback;
        }
        #endregion

        #region Private - Draw
        private static float MoveAt(Moment moment, float t)
        {
            if (moment.MoveTime <= 0f) return 0f;
            return moment.MoveDistance * Mathf.Clamp01(t / moment.MoveTime);
        }

        //메인 흐름: 행동 동안 본체 클립 → 그 타의 준비(1회) → 준비(반복)
        private static void SampleAnimation(Moment moment, GameObject go, float t)
        {
            if (moment.Main == null) return;
            if (t < moment.ActionTime || (moment.After == null && moment.Loop == null))
            {
                moment.Main.SampleAnimation(go, Mathf.Min(t, moment.Main.isLooping ? t : moment.Main.length));
                return;
            }
            float u = t - moment.ActionTime;
            if (moment.After != null)
            {
                if (u < moment.After.length) { moment.After.SampleAnimation(go, u); return; }
                u -= moment.After.length;
            }
            if (moment.Loop != null) moment.Loop.SampleAnimation(go, moment.Loop.length > 0f ? Mathf.Repeat(u, moment.Loop.length) : 0f);
        }

        private static void SyncFx(Moment moment, ObjectBase player, int facing, float age)
        {
            if (_fx == null)
            {
                var direction = new Vector2(facing, 0f);
                var position = player.transform.position + (Vector3)(player.Context.ColliderOffset + direction * DashEffectDistance);
                _fx = Object.Instantiate(moment.FxPrefab, position, Quaternion.identity, moment.FxFollow ? player.transform : null);
                _fx.name = "Kit Moment Fx";
                var effectDirection = _fx.GetComponentInChildren<EffectDirection>(true);
                if (effectDirection != null) effectDirection.SetDirection(direction);
                _fxSystems = _fx.GetComponentsInChildren<ParticleSystem>(true);
                for (int i = 0; i < _fxSystems.Length; i++)
                {
                    var ps = _fxSystems[i];
                    ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                    ps.useAutoRandomSeed = false;
                    ps.randomSeed = FxSeedBase + (uint)i * FxSeedStride;
                    if (moment.FxFollow) { var main = ps.main; main.simulationSpace = ParticleSystemSimulationSpace.World; }
                }
                _fxAge = -1f;
            }
            if (Mathf.Abs(age - _fxAge) < 0.0005f) return;
            _fxAge = age;
            //처음부터 작은 칸으로 다시 흘린다. 따라가는 이펙트는 캐릭터가 그 시각에 있던 자리를 지나며 남게 한다(되감아도 같은 모습)
            foreach (var ps in _fxSystems) { var emission = ps.emission; emission.enabled = true; }
            foreach (var ps in _fxSystems) ps.Simulate(0f, false, true, true);
            float done = 0f;
            bool emitting = true;
            while (done < age - 0.00001f)
            {
                float dt = Mathf.Min(FxSimulateStep, age - done);
                done += dt;
                if (moment.FxFollow)
                {
                    float move = RealFx.ShowMove ? MoveAt(moment, moment.FxDelay + done) * facing : 0f;
                    player.transform.position = _startPosition + new Vector3(move, 0f, 0f);
                }
                if (emitting && done > moment.FxEmitTime && moment.FxEmitTime > 0f)
                {
                    emitting = false;
                    foreach (var ps in _fxSystems) { var emission = ps.emission; emission.enabled = false; }
                }
                foreach (var ps in _fxSystems) ps.Simulate(dt, false, false, true);
            }
            foreach (var ps in _fxSystems) { var emission = ps.emission; emission.enabled = true; }
            //캐릭터 자리는 이번 시각으로 다시
            float moveNow = RealFx.ShowMove ? MoveAt(moment, moment.FxDelay + age) * facing : 0f;
            player.transform.position = _startPosition + new Vector3(moveNow, 0f, 0f);
        }

        private static void SyncBoxes(Moment moment, ObjectBase player, int facing, float t)
        {
            int used = 0;
            if (t >= 0f)
            {
                Vector2 center = (Vector2)player.transform.position + player.Context.ColliderOffset;
                foreach (var box in moment.Boxes)
                {
                    if (t < box.Start || t >= box.Start + box.Duration) continue;
                    var view = BoxView(used++);
                    view.transform.position = new Vector3(center.x + box.Offset.x * facing, center.y + box.Offset.y, 0f);
                    view.transform.localScale = new Vector3(box.Size.x, box.Size.y, 1f);
                    view.enabled = true;
                }
            }
            for (int i = used; i < BoxViews.Count; i++) if (BoxViews[i] != null) BoxViews[i].enabled = false;
        }

        private static SpriteRenderer BoxView(int index)
        {
            while (BoxViews.Count <= index) BoxViews.Add(null);
            if (BoxViews[index] != null) return BoxViews[index];
            if (_white == null)
            {
                var tex = new Texture2D(4, 4) { filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
                var pixels = new Color[16];
                for (int i = 0; i < 16; i++) pixels[i] = Color.white;
                tex.SetPixels(pixels);
                tex.Apply();
                _white = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
            }
            var go = new GameObject("Kit Moment HitBox") { hideFlags = HideFlags.DontSave };
            Object.DontDestroyOnLoad(go);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = _white;
            renderer.color = BoxColor;
            renderer.sortingOrder = SortingOrderAttackShape + BoxSortingOffset;
            BoxViews[index] = renderer;
            return renderer;
        }
        #endregion

        #region Private - Restore
        private static void Restore()
        {
            ClearFx();
            for (int i = 0; i < BoxViews.Count; i++) if (BoxViews[i] != null) BoxViews[i].enabled = false;
            if (_applied && _player != null)
            {
                _player.transform.position = _startPosition;
                RestoreSprite();
            }
            _applied = false;
            _moment = null;
            _player = null;
            RealFx.MomentInfo = null;
            RealFx.MomentLength = 0f;
        }

        private static void RestoreSprite()
        {
            if (!_applied || _player == null) return;
            var renderer = _player.GetComponent<SpriteRenderer>();
            if (renderer != null && _savedSprite != null) renderer.sprite = _savedSprite;
        }

        private static void ClearFx()
        {
            if (_fx != null) Object.Destroy(_fx);
            _fx = null;
            _fxSystems = null;
            _fxAge = -1f;
        }

        private static ObjectBase FindPlayer()
        {
            OverlayFighters.FindPairObjects(out var player, out _);
            return player;
        }
        #endregion
    }
}
#endif
