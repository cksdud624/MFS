#if UNITY_EDITOR
using System.Collections.Generic;
using InGame.Component;
using InGame.Context;
using InGame.Object;
using UnityEngine;
using static Common.GameDefine;

namespace Mori.Overlay
{
    /// <summary>
    /// 킷 작업실 ‘실제로 해 보기’ (2026/11/30). 실제 플레이어의 입력 통로(InputContext)로 그 순간의 동작을 넣어
    /// 애니메이션 · 메인 이펙트 · 연출 카드 · 히트스톱 · 흔들림 · 글자 · 소리를 실제 플레이 그대로 보여 준다.
    ///  · 시간: 게임 시간으로 센다(느리게 · 히트스톱이 그대로 반영). 끝나면 다시 멈춘다(DevOverlay 가 멈춤을 맡는다)
    ///  · 시작 자리: 처음 해 볼 때의 플레이어 · 결투자 자리 · 방향을 기억해 두고, 다시 할 때마다 그 자리로 되돌린다
    ///  · 되감기는 없다(실제 게임 상태는 되돌릴 수 없음). 앞으로 · 멈춤 · 한 프레임 · 처음부터 다시
    /// 메인은 이 파일을 모른다(킷 → 메인만). 메인 쪽 연결: ObjectBase.ActionInput
    /// </summary>
    public sealed class OverlayRealRun : Mori.Client.RealFx.IRunner
    {
        private enum Act { Attack, Dash, Jump, Counter }

        private struct Place
        {
            public Vector2 Position;
            public Direction Direction;
        }

        private readonly List<(float at, Act act)> _script = new();
        private int _next;
        private string _key;
        private int _wantStep;           //공격 몇 타까지 (검기 2 · 3타)
        private float _nextAttackTry;
        private float _end;
        private bool _stepPending;
        private Place? _playerPlace, _bossPlace;

        public bool Active { get; private set; }
        public bool Paused { get; set; }
        public float Elapsed { get; private set; }
        public bool HasPlace => _playerPlace.HasValue;
        /// <summary>이번 프레임 게임을 진행시켜야 하는지 (멈춤 해제)</summary>
        public bool WantsRun => Active && (!Paused || _stepPending);
        /// <summary>이번 프레임의 게임 속도</summary>
        public float Speed => _stepPending ? 1f : Mathf.Clamp(Mori.Client.RealFx.RunSpeed, 0.05f, 1f);

        #region IRunner
        public string Why(string key)
        {
            if (Script(key, null) == null) return "이 순간은 아직 ‘실제로 해 보기’를 못 해요(지금은 플레이어 공격 · 대쉬 · 점프 · 카운터 자세만).";
            FindPair(out var player, out _);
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
            _key = key;
            _wantStep = WantStep(key);
            _next = 0;
            _nextAttackTry = 0f;
            Elapsed = 0f;
            float last = _script.Count > 0 ? _script[_script.Count - 1].at : 0f;
            if (_wantStep > 1) last += 0.35f * (_wantStep - 1);
            _end = Mathf.Max(cardSec + 0.2f, last + 1.2f);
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
            var player = PlayerBase();
            player?.ActionInput?.NotifyMove(Vector2.zero);
        }

        public void Step()
        {
            if (!Active) return;
            Paused = true;
            _stepPending = true;
        }

        public void MarkPlace()
        {
            FindPair(out var player, out var boss);
            _playerPlace = player != null ? Snap(player) : null;
            _bossPlace = boss != null ? Snap(boss) : null;
        }

        public void ResetPlace()
        {
            if (!HasPlace) { MarkPlace(); return; }
            FindPair(out var player, out var boss);
            if (player != null && _playerPlace.HasValue) Put(player, _playerPlace.Value);
            if (boss != null && _bossPlace.HasValue) Put(boss, _bossPlace.Value);
        }
        #endregion

        /// <summary>DevOverlay.Update 에서 (게임 시간으로) 진행</summary>
        public void Tick()
        {
            if (!Active) return;
            //게임 시간 그대로 센다(멈춰 있으면 0 · 느리게 · 히트스톱 반영). 한 프레임 진행은 DevOverlay 가 이번 프레임에 읽고 여기서 끝낸다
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
            //검기 2 · 3타: 원하는 타수가 될 때까지 짧게 이어 누른다 (실제 콤보 입력처럼)
            if (_wantStep > 1 && _next >= _script.Count && Elapsed >= _nextAttackTry)
            {
                int step = player.Context.IsAttacking ? player.Context.AnimationVariant : 0;
                if (step > 0 && step < _wantStep) { input.NotifyAttack(AttackButtonDefault); _nextAttackTry = Elapsed + 0.08f; }
                else if (step >= _wantStep) _wantStep = 0;
                else _nextAttackTry = Elapsed + 0.04f;
            }
            if (Elapsed >= _end) { Active = false; Paused = false; }
        }

        #region Private
        private static int WantStep(string key)
        {
            char c = key.Length > 0 ? key[key.Length - 1] : '1';
            bool attack = key.StartsWith("hero.slash") || key.StartsWith("hero.mech") || key.StartsWith("hero.hit.slash") || key.StartsWith("hero.hit.mech");
            return attack && c >= '2' && c <= '3' ? c - '0' : 0;
        }

        //순간 → 누를 동작과 시각(게임 초). 못 하는 순간이면 null
        private static List<(float, Act)> Script(string key, List<(float, Act)> list)
        {
            list ??= new List<(float, Act)>();
            const float t0 = 0.06f;
            switch (key)
            {
                case "hero.slash1": case "hero.slash2": case "hero.slash3":
                case "hero.mech1": case "hero.mech2": case "hero.mech3":
                case "hero.hit.slash1": case "hero.hit.slash2": case "hero.hit.slash3":
                case "hero.hit.mech1": case "hero.hit.mech2": case "hero.hit.mech3":
                    list.Add((t0, Act.Attack)); break;
                case "hero.dash": case "hero.backdash":
                    list.Add((t0, Act.Dash)); break;
                case "hero.jump": case "hero.land":
                    list.Add((t0, Act.Jump)); break;
                case "hero.djump":
                    list.Add((t0, Act.Jump)); list.Add((t0 + 0.3f, Act.Jump)); break;
                case "hero.counter": case "hero.counterAtk": case "hero.hit.counter":
                    list.Add((t0, Act.Counter)); break;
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

        private static void FindPair(out ObjectBase player, out ObjectBase boss)
        {
            player = null;
            boss = null;
            foreach (var bridge in KitFxBridge.All)
            {
                if (bridge == null || bridge.Context == null) continue;
                if (bridge.Context.Team == Team.Player) player = bridge.GetComponent<ObjectBase>();
                else if (bridge.Context.IsBoss) boss = bridge.GetComponent<ObjectBase>();
            }
        }

        private static ObjectBase PlayerBase()
        {
            FindPair(out var player, out _);
            return player;
        }

        private static Place Snap(ObjectBase who) => new Place { Position = who.transform.position, Direction = who.Context.Direction };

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
