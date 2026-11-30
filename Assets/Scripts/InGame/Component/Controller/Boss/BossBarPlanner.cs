using InGame.Battle;
using InGame.Component.Controller.Boss.Patterns;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss
{
    /// <summary>
    /// 결투자 마디 (2026/11/28 패턴 구조 정리: 예측할 수 있고 테마가 묶인 흐름). 확률 작전(BossTacticPlanner)을 대신한다.
    ///  · 페이즈마다 테마가 있고 그 페이즈의 묶음(BossPhaseGrandPatterns · BossPhaseMapPatterns)만 쓴다
    ///  · 한 마디 = 거대 패턴 → 맵 패턴 → 거대 패턴 → 짧은 쉼(BossBarRestSeconds). 이것을 되풀이한다
    ///  · 거대 패턴은 묶음 안에서 상황을 보고 고른다 (카운터를 헛씀 = 함정 · 공중 = 하늘 낙하 · 구석 = 몰아붙이기 · 멀다 = 돌격 · 붙었다 = 검무). 바로 앞 거대 패턴은 되도록 빼고
    ///  · 맵 패턴은 페이즈 안에서 정해진 순서로 돌아가며 낸다 (지금 시작할 수 없으면 다음 것, 다 안 되면 건너뛴다)
    ///  · 큰 스킬은 게이지가 다 찼을 때 마디 처음(쉼 바로 뒤)에만 낸다. 하던 패턴을 끊지 않는다
    ///  · 패턴이 끊겨도(맞음 · 굳음) 마디 자리는 그대로 이어 간다. 페이즈가 바뀌면 마디를 처음부터 센다
    /// BossPatternState가 패턴을 고를 때(강제로 정해진 패턴이 없을 때)와 패턴이 끝날 때 부른다
    /// </summary>
    public class BossBarPlanner
    {
        #region Fields
        //마디 안 자리 (0 거대 · 1 맵 · 2 거대)
        private int _slot;
        private int _phase = -1;
        private readonly int[] _mapIndex = new int[8];
        private long _lastGrand;
        //2026/11/30 : 페이즈 첫 패턴(BossPhaseOpeningPatterns) 중 몇 번째까지 냈는지
        private int _opening;
        //방금 고른 패턴과 그 패턴이 마디의 끝인지 · 맵 패턴인지
        private BossPattern _picked;
        private bool _pickedBarEnd, _pickedMap;
        #endregion

        #region Properties
        /// <summary>맵 패턴(피하기 패턴)이 돌고 있는지. 그동안 떨어지는 기둥 · 게이지 결정은 새로 나오지 않는다 (한 번에 주인공 하나)</summary>
        public static bool MapPlaying { get; set; }
        #endregion

        #region Public
        /// <summary>마디의 지금 자리에 맞는 패턴을 고른다. 고르면 자리를 한 칸 넘긴다. 고를 것이 없으면 false</summary>
        public bool TryPick(ControllerBossAI controller, out BossPattern pattern)
        {
            pattern = null;
            int phase = Mathf.Clamp(controller.Phase, 0, BossPhaseGrandPatterns.Length - 1);
            if (phase != _phase)
            {
                _phase = phase;
                _slot = 0;
                _opening = 0;
            }
            var context = controller.CreatePatternContext();

            //2026/11/30 : 페이즈에 들어가면 정해진 첫 패턴을 무조건 차례대로 낸다 (상황 · 거리와 상관없이). 다 내면 마디를 처음부터 센다
            if (TryPickOpening(controller, phase, out pattern)) return true;

            //후속 공격 (명세서 P1-05): 정한 패턴이 끝난 뒤 BossFollowUpChance 확률로 회전 베기 후 카운터 어택이 이어진다. 마디 자리는 넘기지 않는다
            if (_picked is BossCommandPattern previous && BossFollowUpSources.Contains(previous.Id) && Random.value < BossFollowUpChance
                && controller.TryGetPattern(BossFollowUpPatternId, out var followUp) && controller.IsPatternInPhase(followUp, context.Phase))
            {
                Remember(followUp, false, false);
                pattern = followUp;
                Debug.Log("[결투자 마디] 후속 공격");
                return true;
            }

            //마디 처음: 큰 스킬 게이지가 다 찼으면 큰 스킬
            var quest = BossOverdriveQuest.Instance;
            if (_slot == 0 && quest != null && quest.IsReady && controller.TryGetPattern(OverdrivePatternId, out var overdrive))
            {
                Remember(overdrive, true, false);
                pattern = overdrive;
                Debug.Log("[결투자 마디] 큰 스킬");
                return true;
            }

            for (int guard = 0; guard < 3; guard++)
            {
                int slot = _slot;
                _slot = (_slot + 1) % 3;
                bool map = slot == 1;
                bool picked = map ? TryPickMap(controller, in context, phase, out pattern) : TryPickGrand(controller, in context, phase, out pattern);
                if (!picked) continue;
                Remember(pattern, slot == 2, map);
                if (!map && pattern is BossCommandPattern grand) _lastGrand = grand.Id;
                Debug.Log($"[결투자 마디] {phase + 1}페이즈 · 자리 {slot} · {pattern.Name}");
                return true;
            }
            return false;
        }

        /// <summary>끝난 패턴이 마디의 끝인지 (그 뒤에 짧게 쉰다)</summary>
        public bool IsBarEnd(BossPattern pattern) => ReferenceEquals(pattern, _picked) && _pickedBarEnd;

        /// <summary>끝난 패턴이 마디의 맵 패턴인지 (그 뒤 거대 패턴 전에 숨을 조금 고른다)</summary>
        public bool IsMap(BossPattern pattern) => ReferenceEquals(pattern, _picked) && _pickedMap;
        #endregion

        #region Private
        private bool TryPickOpening(ControllerBossAI controller, int phase, out BossPattern pattern)
        {
            pattern = null;
            if (phase >= BossPhaseOpeningPatterns.Length) return false;
            var ids = BossPhaseOpeningPatterns[phase];
            while (_opening < ids.Length)
            {
                long id = ids[_opening++];
                if (!controller.TryGetPattern(id, out var opening)) continue;
                //마지막 첫 패턴 뒤에 마디 끝처럼 짧게 쉰다
                Remember(opening, _opening >= ids.Length, false);
                _lastGrand = id;
                pattern = opening;
                Debug.Log($"[결투자 마디] {phase + 1}페이즈 첫 패턴 · {opening.Name}");
                return true;
            }
            return false;
        }

        private void Remember(BossPattern pattern, bool barEnd, bool map)
        {
            _picked = pattern;
            _pickedBarEnd = barEnd;
            _pickedMap = map;
        }

        //거대 패턴: 상황에 맞는 것을 먼저, 없으면 묶음 안에서 바로 앞 것을 빼고 무작위
        private bool TryPickGrand(ControllerBossAI controller, in BossPatternContext context, int phase, out BossPattern pattern)
        {
            pattern = null;
            var ids = BossPhaseGrandPatterns[phase];
            long preferred = PreferredGrand(controller);
            if (preferred != 0 && preferred != _lastGrand && System.Array.IndexOf(ids, preferred) >= 0 && TryGet(controller, in context, preferred, out pattern)) return true;

            int count = 0;
            BossPattern fallback = null;
            foreach (long id in ids)
            {
                if (!TryGet(controller, in context, id, out var candidate)) continue;
                if (id == _lastGrand)
                {
                    fallback = candidate;
                    continue;
                }
                //고르게 뽑는다 (저수지 뽑기)
                count++;
                if (Random.Range(0, count) == 0) pattern = candidate;
            }
            pattern ??= fallback;
            return pattern != null;
        }

        //맵 패턴: 페이즈 안에서 정해진 순서로 돌아가며
        private bool TryPickMap(ControllerBossAI controller, in BossPatternContext context, int phase, out BossPattern pattern)
        {
            pattern = null;
            var ids = BossPhaseMapPatterns[phase];
            if (ids.Length == 0) return false;
            for (int k = 0; k < ids.Length; k++)
            {
                int index = (_mapIndex[phase] + k) % ids.Length;
                if (!TryGet(controller, in context, ids[index], out pattern)) continue;
                _mapIndex[phase] = index + 1;
                return true;
            }
            return false;
        }

        private static bool TryGet(ControllerBossAI controller, in BossPatternContext context, long id, out BossPattern pattern)
        {
            pattern = null;
            //압축이 진행 중이거나 남아 있으면 레이저 패턴은 고르지 않는다 (명세서 P2-02 또또또 추가: 겹치면 피할 수 없다)
            if (Commands.BossSqueezeCommand.IsSqueezed && BossSqueezeBlockedPatterns.Contains(id)) return false;
            if (!controller.TryGetPattern(id, out var commandPattern)) return false;
            if (!controller.IsPatternInPhase(commandPattern, context.Phase) || !commandPattern.CanStart(in context)) return false;
            pattern = commandPattern;
            return true;
        }

        //상황에 맞는 거대 패턴 (카운터를 헛씀 → 공중 → 구석 → 멀다 → 붙었다 순으로 본다)
        private static long PreferredGrand(ControllerBossAI controller)
        {
            var target = controller.Target;
            if (target == null) return 0;
            var brain = controller.Brain;
            if (brain != null && brain.CountRecentCounterWhiffs(BossTacticCounterWindow) >= BossTacticCounterWhiffs) return 203;
            var player = brain != null ? brain.PlayerContext : null;
            if (player != null && !player.IsGrounded) return 205;
            var arena = controller.Arena;
            if (arena.width > 1f && (target.position.x - arena.xMin < BossTacticCornerDistance || arena.xMax - target.position.x < BossTacticCornerDistance)) return 204;
            float distance = Mathf.Abs(target.position.x - controller.transform.position.x);
            if (distance > BossTacticFarDistance) return 202;
            if (distance < BossTacticCloseDistance) return 201;
            return 0;
        }
        #endregion
    }
}
