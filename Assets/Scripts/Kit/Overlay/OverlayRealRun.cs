#if UNITY_EDITOR
using System.Collections.Generic;
using InGame.Context;
using InGame.Object;
using Kit.Tool;
using UnityEngine;
using static Common.GameDefine;

namespace Kit.Overlay
{
    /// <summary>
    /// 킷 작업실 ‘실제로 해 보기’ (2026/11/30). 실제 플레이어의 입력 통로(InputContext)로 그 순간의 동작을 넣어
    /// 애니메이션, 메인 이펙트, 연출 카드, 히트스톱, 흔들림, 글자, 소리를 실제 플레이 그대로 보여 준다.
    ///  · 시간: 게임 시간으로 센다(느리게, 히트스톱이 그대로 반영). 끝나면 다시 멈춘다(DevOverlay가 멈춤을 맡는다)
    ///  · 시작 자리: 처음 해 볼 때의 플레이어와 결투자 자리, 방향을 기억해 두고, 다시 할 때마다 그 자리로 되돌린다
    ///  · 되감기는 없다(실제 게임 상태는 되돌릴 수 없다). 앞으로, 멈춤, 한 프레임, 처음부터 다시
    /// 메인은 이 파일을 모른다(킷 → 메인만). 메인 쪽 연결: ObjectBase.ActionInput
    /// </summary>
    public sealed class OverlayRealRun : RealFx.IRunner
    {
        #region Types
        //입력 통로로 누를 동작
        private enum Act { Attack, Dash, Jump, Counter }

        //시작 자리 (위치와 보는 방향)
        private struct Place
        {
            public Vector2 Position;
            public Direction Direction;
        }
        #endregion

        #region Fields
        //첫 입력을 넣는 시각(게임 초)
        private const float FirstPressTime = 0.06f;
        //두 번째 점프(공중 점프)를 넣는 간격(초)
        private const float DoubleJumpGap = 0.3f;
        //공격 2, 3타를 이어 누를 때 한 타마다 더 기다리는 시간(초)
        private const float ExtraStepTime = 0.35f;
        //마지막 입력 뒤 진행하는 시간(초)과 카드 길이 뒤의 여유(초)
        private const float TailAfterLastPress = 1.2f;
        private const float TailAfterCard = 0.2f;
        //콤보를 이어 누른 뒤 다시 보는 간격(초)과, 아직 공격이 시작되지 않았을 때 다시 보는 간격(초)
        private const float ComboPressInterval = 0.08f;
        private const float ComboRetryInterval = 0.04f;
        //게임 속도의 하한 (0이면 게임이 멈춰 버린다)
        private const float MinRunSpeed = 0.05f;

        //누를 동작과 시각(게임 초)
        private readonly List<(float at, Act act)> _script = new();
        //다음에 누를 _script 번호
        private int _next;
        //공격 몇 타까지 이어 누를지 (검기 2, 3타). 0이면 이어 누르지 않는다
        private int _wantStep;
        //다음에 콤보를 이어 누를 수 있는 시각 (Elapsed 기준)
        private float _nextAttackTry;
        //끝나는 시각 (Elapsed 기준)
        private float _end;
        //멈춘 채로 한 프레임만 진행해 달라고 했는지
        private bool _stepPending;
        //시작 자리 (처음 해 볼 때 기억한다)
        private Place? _playerPlace, _bossPlace;

        public bool Active { get; private set; }
        public bool Paused { get; set; }
        public float Elapsed { get; private set; }
        public bool HasPlace => _playerPlace.HasValue;
        /// <summary>이번 프레임 게임을 진행시켜야 하는지 (멈춤 해제)</summary>
        public bool WantsRun => Active && (!Paused || _stepPending);
        /// <summary>이번 프레임의 게임 속도</summary>
        public float Speed => _stepPending ? 1f : Mathf.Clamp(RealFx.RunSpeed, MinRunSpeed, 1f);
        #endregion

        #region LifeCycle
        /// <summary>DevOverlay.Update에서 (게임 시간으로) 진행한다</summary>
        public void Tick()
        {
            if (!Active) return;
            //게임 시간 그대로 센다(멈춰 있으면 0, 느리게, 히트스톱 반영). 한 프레임 진행은 DevOverlay가 이번 프레임에 읽고 여기서 끝낸다
            _stepPending = false;
            Elapsed += Time.deltaTime;
            if (Time.deltaTime <= 0f) return;
            var player = PlayerBase();
            var input = player != null ? player.ActionInput : null;
            if (input == null) { Stop(); return; }
            while (_next < _script.Count && _script[_next].at <= Elapsed)
            {
                Press(input, _script[_next].act);
                _next++;
            }
            //검기 2, 3타: 원하는 타수가 될 때까지 짧게 이어 누른다 (실제 콤보 입력처럼)
            if (_wantStep > 1 && _next >= _script.Count && Elapsed >= _nextAttackTry)
            {
                int step = player.Context.IsAttacking ? player.Context.AnimationVariant : 0;
                if (step > 0 && step < _wantStep) { input.NotifyAttack(AttackButtonDefault); _nextAttackTry = Elapsed + ComboPressInterval; }
                else if (step >= _wantStep) _wantStep = 0;
                else _nextAttackTry = Elapsed + ComboRetryInterval;
            }
            if (Elapsed >= _end) { Active = false; Paused = false; }
        }
        #endregion

        #region Public
        public string Why(string key)
        {
            if (Script(key, null) == null) return "이 순간은 아직 ‘실제로 해 보기’를 못 해요(지금은 플레이어 공격 · 대쉬 · 점프 · 카운터 자세만).";
            var player = PlayerBase();
            if (player == null) return "실제 플레이어를 찾지 못했어요.";
            if (player.ActionInput == null) return "플레이어 입력 통로가 아직 준비되지 않았어요.";
            return null;
        }

        public string Start(string key, float cardSec)
        {
            string why = Why(key);
            if (why != null) return why;
            if (!HasPlace) MarkPlace();
            else ResetPlace();
            _script.Clear();
            Script(key, _script);
            _wantStep = WantStep(key);
            _next = 0;
            _nextAttackTry = 0f;
            Elapsed = 0f;
            float last = _script.Count > 0 ? _script[_script.Count - 1].at : 0f;
            if (_wantStep > 1) last += ExtraStepTime * (_wantStep - 1);
            _end = Mathf.Max(cardSec + TailAfterCard, last + TailAfterLastPress);
            Paused = false;
            _stepPending = false;
            Active = true;
            return null;
        }

        public void Stop()
        {
            Active = false;
            Paused = false;
            _stepPending = false;
            //누르고 있던 이동을 떼어 둔다
            PlayerBase()?.ActionInput?.NotifyMove(Vector2.zero);
        }

        public void Step()
        {
            if (!Active) return;
            Paused = true;
            _stepPending = true;
        }

        public void MarkPlace()
        {
            OverlayFighters.FindPairObjects(out var player, out var boss);
            _playerPlace = player != null ? Snap(player) : null;
            _bossPlace = boss != null ? Snap(boss) : null;
        }

        public void ResetPlace()
        {
            if (!HasPlace) { MarkPlace(); return; }
            OverlayFighters.FindPairObjects(out var player, out var boss);
            if (player != null && _playerPlace.HasValue) Put(player, _playerPlace.Value);
            if (boss != null && _bossPlace.HasValue) Put(boss, _bossPlace.Value);
        }
        #endregion

        #region Private
        //공격 카드면 몇 타까지 이어 누를지 (2, 3), 아니면 0
        private static int WantStep(string key)
        {
            char c = key.Length > 0 ? key[key.Length - 1] : '1';
            bool attack = key.StartsWith("hero.slash") || key.StartsWith("hero.mech") || key.StartsWith("hero.hit.slash") || key.StartsWith("hero.hit.mech");
            return attack && c >= '2' && c <= '3' ? c - '0' : 0;
        }

        //순간 → 누를 동작과 시각(게임 초). 못 하는 순간이면 null. list를 주면 거기에 채운다
        private static List<(float, Act)> Script(string key, List<(float, Act)> list)
        {
            list ??= new List<(float, Act)>();
            switch (key)
            {
                case "hero.slash1": case "hero.slash2": case "hero.slash3":
                case "hero.mech1": case "hero.mech2": case "hero.mech3":
                case "hero.hit.slash1": case "hero.hit.slash2": case "hero.hit.slash3":
                case "hero.hit.mech1": case "hero.hit.mech2": case "hero.hit.mech3":
                    list.Add((FirstPressTime, Act.Attack)); break;
                case "hero.dash": case "hero.backdash":
                    list.Add((FirstPressTime, Act.Dash)); break;
                case "hero.jump": case "hero.land":
                    list.Add((FirstPressTime, Act.Jump)); break;
                case "hero.djump":
                    list.Add((FirstPressTime, Act.Jump)); list.Add((FirstPressTime + DoubleJumpGap, Act.Jump)); break;
                case "hero.counter": case "hero.counterAtk": case "hero.hit.counter":
                    list.Add((FirstPressTime, Act.Counter)); break;
                default: return null;
            }
            return list;
        }

        private static void Press(InputContext input, Act act)
        {
            switch (act)
            {
                case Act.Attack: input.NotifyAttack(AttackButtonDefault); break;
                case Act.Dash: input.NotifyDash(); break;
                case Act.Jump: input.NotifyJump(); break;
                case Act.Counter: input.NotifyCounter(); break;
            }
        }

        private static ObjectBase PlayerBase()
        {
            OverlayFighters.FindPairObjects(out var player, out _);
            return player;
        }

        private static Place Snap(ObjectBase who) => new() { Position = who.transform.position, Direction = who.Context.Direction };

        private static void Put(ObjectBase who, Place place)
        {
            var body = who.GetComponent<Rigidbody2D>();
            if (body != null)
            {
                body.position = place.Position;
                body.linearVelocity = Vector2.zero;
            }
            var t = who.transform;
            t.position = new Vector3(place.Position.x, place.Position.y, t.position.z);
            who.Context.SetPosition(place.Position);
            who.Context.SetDirection(place.Direction);
        }
        #endregion
    }
}
#endif
