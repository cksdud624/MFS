using System.Collections.Generic;
using InGame.Component.Controller.Boss.Commands;
using InGame.Component.Controller.Boss.Patterns;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Planning
{
    /// <summary>
    /// 결투자 작전. 패턴을 하나씩 따로 뽑지 않고 2 ~ 4개를 엮은 흐름(GameDefine.BossTactics)으로 싸운다.
    ///  · 흐름을 고를 때 플레이어를 본다: 멀다(돌파) · 붙었다(연타) · 공중(대공) · 카운터를 헛씀(미끼) · 구석(몰기) · 맵이 좁혀짐(좁힌 맵 압박)
    ///  · 흐름 안에서는 쉬지 않고 다음 패턴으로 잇는다. 흐름이 끝나야 숨을 고르고 다음 흐름을 고른다
    ///  · 지금 시작할 수 없는 단계(쿨타임 · 거리 · 페이즈 · 맵 패턴이 도는 중)는 건너뛴다. 피하기 패턴 둘이 붙으면 뒤의 것도 건너뛴다
    ///  · 패턴이 끊기면(맞음 · 굳음 · 반응) 흐름도 버린다
    /// BossPatternState가 패턴이 끝날 때마다 부른다
    /// </summary>
    public class BossTacticPlanner
    {
        #region Fields
        //남은 단계 (단계마다 고를 패턴 번호들. 하나면 그대로, 여럿이면 그중 시작할 수 있는 것 하나)
        private readonly Queue<long[]> _steps = new();
        private readonly List<BossCommandPattern> _options = new();
        private readonly List<(int Index, float Weight)> _scores = new();
        private int _lastTactic = -1;
        #endregion

        #region Public
        /// <summary>지금 하는 작전 이름 (없으면 빈 글자)</summary>
        public string CurrentName { get; private set; } = string.Empty;
        /// <summary>방금 고른 흐름이 끝난 거대 패턴에서 바로 이어 가는 것(BossGrandLinks)인지. 이으면 숨을 짧게만 고른다</summary>
        public bool IsLink { get; private set; }

        /// <summary>흐름을 버린다 (패턴이 끊겼을 때)</summary>
        public void Clear()
        {
            _steps.Clear();
            CurrentName = string.Empty;
            IsLink = false;
        }

        /// <summary>
        /// 흐름의 다음 패턴. 시작할 수 없는 단계 · 피하기 뒤의 피하기는 건너뛴다. 남은 단계가 없으면 false (흐름 끝)
        /// </summary>
        public bool TryNext(ControllerBossAI controller, BossPattern ended, out BossPattern next)
        {
            next = null;
            bool afterHazard = BossPatternSelector.IsHazard(ended);
            var context = controller.CreatePatternContext();
            while (_steps.Count > 0)
            {
                var step = _steps.Dequeue();
                if (!TryPickStep(controller, in context, step, afterHazard, out var picked)) continue;
                next = picked;
                return true;
            }
            CurrentName = string.Empty;
            return false;
        }

        /// <summary>
        /// 상황을 보고 새 흐름을 고른다. 첫 패턴을 돌려주고 나머지 단계를 쌓는다. 고를 흐름이 없으면 false (평소처럼 뽑는다)
        /// </summary>
        public bool TryBegin(ControllerBossAI controller, BossPattern ended, out BossPattern first)
        {
            first = null;
            Clear();
            var context = controller.CreatePatternContext();
            bool afterHazard = BossPatternSelector.IsHazard(ended);
            //거대 패턴 잇기: 끝난 거대 패턴의 끝 상태에서 자연스럽게 이어지는 다음 거대 패턴으로 (확률)
            if (ended is BossCommandPattern endedPattern && BossGrandLinks.TryGetValue(endedPattern.Id, out var links)
                && Random.value < BossGrandLinkChance && TryPickStep(controller, in context, links, afterHazard, out var linked))
            {
                CurrentName = "잇기";
                IsLink = true;
                Debug.Log($"[결투자 작전] 잇기 {endedPattern.Id} → {linked.Name}");
                first = linked;
                return true;
            }
            ReadSituation(controller, out bool far, out bool close, out bool air, out bool counter, out bool corner, out bool squeeze);

            //후보 작전과 무게: 상황이 맞으면 크게, Any는 그대로, 상황 작전은 맞을 때만. 바로 앞 작전은 되도록 빼고, 첫 단계를 시작할 수 없으면 뺀다
            _scores.Clear();
            float total = 0f;
            for (int i = 0; i < BossTactics.Length; i++)
            {
                var tactic = BossTactics[i];
                bool match = tactic.When switch
                {
                    "Far" => far,
                    "Close" => close,
                    "Air" => air,
                    "Counter" => counter,
                    "Corner" => corner,
                    "Squeeze" => squeeze,
                    _ => false,
                };
                if (tactic.When != "Any" && !match) continue;
                var steps = Parse(tactic.Steps, controller.Battle.IsCeilingSqueezed);
                if (steps.Count == 0 || !TryPickStep(controller, in context, steps[0], afterHazard, out _)) continue;
                float weight = tactic.Weight * (match ? BossTacticMatchBonus : 1f) * (i == _lastTactic ? 0.25f : 1f);
                _scores.Add((i, weight));
                total += weight;
            }
            if (total <= 0f) return false;

            float pick = Random.value * total;
            int chosen = _scores[^1].Index;
            foreach (var (index, weight) in _scores)
            {
                pick -= weight;
                if (pick > 0f) continue;
                chosen = index;
                break;
            }
            _scores.Clear();

            var chosenSteps = Parse(BossTactics[chosen].Steps, controller.Battle.IsCeilingSqueezed);
            for (int i = 0; i < chosenSteps.Count; i++) _steps.Enqueue(chosenSteps[i]);
            _lastTactic = chosen;
            CurrentName = BossTactics[chosen].Name;
            Debug.Log($"[결투자 작전] {CurrentName}");
            //첫 단계는 고를 때 이미 확인했다
            var step = _steps.Dequeue();
            if (!TryPickStep(controller, in context, step, afterHazard, out var picked))
            {
                Clear();
                return false;
            }
            first = picked;
            return true;
        }
        #endregion

        #region Private
        //지금 상황: 거리 · 공중 · 카운터 헛씀 · 구석 · 맵 좁힘
        private static void ReadSituation(ControllerBossAI controller, out bool far, out bool close, out bool air, out bool counter, out bool corner, out bool squeeze)
        {
            far = close = air = counter = corner = false;
            squeeze = controller.Battle.IsSqueezed;
            var target = controller.Target;
            if (target == null) return;
            float distance = Mathf.Abs(target.position.x - controller.transform.position.x);
            far = distance > BossTacticFarDistance;
            close = distance < BossTacticCloseDistance;
            var brain = controller.Brain;
            var player = brain != null ? brain.PlayerContext : null;
            air = player != null && !player.IsGrounded;
            counter = brain != null && brain.CountRecentCounterWhiffs(BossTacticCounterWindow) >= BossTacticCounterWhiffs;
            var arena = controller.Arena;
            if (arena.width > 1f)
                corner = target.position.x - arena.xMin < BossTacticCornerDistance || arena.xMax - target.position.x < BossTacticCornerDistance;
        }

        /// <summary>단계에서 지금 시작할 수 있는 패턴 하나를 고른다 (여럿이면 무게대로). 피하기 뒤에는 피하기를 고르지 않는다</summary>
        private bool TryPickStep(ControllerBossAI controller, in BossPatternContext context, long[] step, bool afterHazard, out BossPattern picked)
        {
            picked = null;
            _options.Clear();
            float total = 0f;
            foreach (long id in step)
            {
                if (!controller.TryGetPattern(id, out var pattern)) continue;
                if (!controller.IsPatternInPhase(pattern, context.Phase) || !pattern.CanStart(in context)) continue;
                if (afterHazard && BossPatternSelector.IsHazard(pattern)) continue;
                _options.Add(pattern);
                total += Mathf.Max(0.01f, pattern.Weight);
            }
            if (_options.Count == 0) return false;
            float pick = Random.value * total;
            foreach (var pattern in _options)
            {
                pick -= Mathf.Max(0.01f, pattern.Weight);
                if (pick > 0f) continue;
                picked = pattern;
                break;
            }
            picked ??= _options[^1];
            _options.Clear();
            return true;
        }

        //"110,109|113,S" → 단계 목록. S는 좁힌 맵에 맞는 압박 패턴 목록
        private static List<long[]> Parse(string steps, bool isCeilingSqueezed)
        {
            var result = new List<long[]>();
            foreach (string raw in steps.Split(','))
            {
                string token = raw.Trim();
                if (token.Length == 0) continue;
                if (token == "S")
                {
                    result.Add(isCeilingSqueezed ? BossCeilingSqueezeFollowPatterns : BossSqueezeFollowPatterns);
                    continue;
                }
                var ids = new List<long>();
                foreach (string part in token.Split('|'))
                    if (long.TryParse(part.Trim(), out long id)) ids.Add(id);
                if (ids.Count > 0) result.Add(ids.ToArray());
            }
            return result;
        }
        #endregion
    }
}
