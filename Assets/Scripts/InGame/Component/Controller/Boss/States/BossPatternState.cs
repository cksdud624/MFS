using System;
using System.Threading;
using Common.Template.FSM;
using Cysharp.Threading.Tasks;
using InGame.Component.Controller.Boss.Commands;
using InGame.Component.Controller.Boss.Patterns;
using InGame.Component.Controller.Boss.Planning;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.States
{
    /// <summary>
    /// 지금 페이즈에서 패턴 하나를 골라 끝까지 한다. 패턴이 끝나거나 고를 패턴이 없으면 다음 상태(쉬기)로 넘어간다.
    /// 패턴은 커맨드를 차례로 기다리는 비동기 작업이라 상태 머신 밖에서 돈다. 다른 상태로 넘어가면 OnExit에서 취소한다
    /// </summary>
    public class BossPatternState : BossStateBase
    {
        #region Fields
        private readonly BossState _finishedState;
        //지금 패턴의 취소 토큰. 만든 이 상태가 취소하고 버린다. 실행하는 쪽은 버리지 않는다
        private CancellationTokenSource _patternCts;
        //작전 (패턴 2 ~ 4개를 엮은 흐름)
        private readonly BossTacticPlanner _tactics = new();
        //결투자 마디 (페이즈 테마 + 정해진 순서. BossBarEnabled면 작전 대신 쓴다)
        private readonly BossBarPlanner _bar = new();

        //지금 하는 패턴. 하는 중이 아니면 null이다
        public BossPattern CurrentPattern { get; private set; }
        #endregion

        #region Init
        public BossPatternState(StateMachine<BossState> stateMachine, ControllerBossAI controller, BossState finishedState)
            : base(stateMachine, controller)
        {
            _finishedState = finishedState;
        }
        #endregion

        #region LifeCycle
        public override void OnEnter()
        {
            base.OnEnter();

            var selector = Controller.PatternSelector;
            //결투자 마디: 강제로 정해진 패턴(큰 스킬 등)이 없으면 마디의 지금 자리에 맞는 패턴을 정한다
            if (BossBarEnabled && !selector.HasForcedPattern && _bar.TryPick(Controller, out var barPattern))
                selector.ForceNextPattern(barPattern);
            var context = Controller.CreatePatternContext();
            if (!selector.TrySelect(in context, out var pattern))
            {
                StateMachine.ChangeState(_finishedState);
                return;
            }

            selector.MarkStarted(pattern, context.Time);
            CurrentPattern = pattern;
            //맵 패턴이 도는 동안은 다른 맵 기믹(떨어지는 기둥 · 게이지 결정)을 쉰다
            Controller.Battle.SetMapPatternPlaying(BossPatternSelector.IsHazard(pattern));
            Controller.CurrentPatternId = pattern is BossCommandPattern commandPattern ? commandPattern.Id : 0;
            Controller.Context.SetPatternName(pattern.Name);
            //패턴 이름을 머리 위에 띄운다 (mori-kit 패턴 시작 글자). 페이크는 자기 커맨드가 가짜 이름을 띄운다
            if (pattern is not BossCommandPattern { HidesName: true })
            {
                bool stance = pattern is BossCommandPattern { UsesCounter: true };
                Controller.Battle.ShowCueAbove(Controller.transform, CueThreatHeight + 1.4f, pattern.Name, stance ? CueStanceColor : CueInfoColor, 0.85f);
            }
            _patternCts = new CancellationTokenSource();
            RunPattern(pattern, _patternCts).Forget();
        }

        public override void OnExit()
        {
            //패턴이 걸어둔 것을 거둔다. 끊긴 패턴은 자기가 누르던 이동 입력과 예고를 되돌리지 못한다
            CurrentPattern = null;
            Controller.Battle.SetMapPatternPlaying(false);
            Controller.CurrentPatternId = 0;
            Controller.StopMove();
            Controller.Context.SetTelegraph(AttackTelegraph.None);
            Controller.Context.SetPatternName(string.Empty);
            Controller.Context.SetMovePhase(BossMovePhase.None, 0f, 0f, ThreatKind.None);
            //체공 · 도약으로 띄운 몸을 내려놓는다 (Hover · Perch가 마지막 줄이어도 공중에 남지 않게)
            Controller.Context.EndScriptedMotion();

            if (_patternCts == null)
            {
                //콤보가 끊기면 다음 맵 패턴은 끝을 새로 고른다
                if (Controller.ComboCount == 0) Controller.PerchSide = 0;
                return;
            }

            //끊긴 패턴은 콤보 · 작전을 잇지 않는다
            Controller.ComboCount = 0;
            _tactics.Clear();
            Controller.PerchSide = 0;
            var cts = _patternCts;
            _patternCts = null;
            cts.Cancel();
            cts.Dispose();
        }
        #endregion

        #region Private
        /// <summary>
        /// 떼어 놓고 돌린 패턴이 어떻게 끝났는지 보는 곳이다. 끼어들기로 취소되었으면 넘긴 쪽이 이미 다음 상태를 정했다.
        /// 패턴이 예외를 던지면 로그를 남기고 다음 상태로 넘긴다. 넘기지 않으면 보스가 패턴 상태에 멈춘 채로 남는다
        /// </summary>
        private async UniTaskVoid RunPattern(BossPattern pattern, CancellationTokenSource cts)
        {
            var token = cts.Token;
            try
            {
                await pattern.Run(token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, Controller);
            }

            //이미 다른 상태로 넘어간 뒤에 끝났으면 손대지 않는다
            if (_patternCts != cts) return;

            _patternCts = null;
            cts.Dispose();
            //결투자 마디: 마디 안이면 바로 다음 자리로(맵 패턴 뒤에는 숨을 조금), 마디가 끝났으면 짧게 쉰다. 다음 패턴은 쉬기 뒤 OnEnter에서 마디가 고른다
            if (BossBarEnabled)
            {
                bool barEnd = _bar.IsBarEnd(pattern);
                if (barEnd)
                {
                    Controller.ComboCount = 0;
                    Controller.RequestNextIdleDuration(BossBarRestSeconds);
                }
                else if (_bar.IsMap(pattern))
                {
                    Controller.ComboCount++;
                    Controller.RequestNextIdleDuration(BossBarAfterMapRest);
                }
                else
                {
                    Controller.ComboCount++;
                    Controller.RequestImmediatePattern();
                    Controller.RequestNextIdleDuration(BossComboIdleDuration);
                }
                Controller.Brain?.OnPatternFinished(!barEnd);
                StateMachine.ChangeState(_finishedState);
                return;
            }
            //작전: 흐름 안이면 쉬지 않고 다음 단계로, 흐름이 끝났으면 짧게 숨을 고르고 상황을 보고 다음 흐름을 고른다
            if (BossTacticsEnabled)
            {
                if (_tactics.TryNext(Controller, pattern, out var step))
                {
                    Controller.PatternSelector.ForceNextPattern(step);
                    Controller.RequestImmediatePattern();
                    Controller.ComboCount++;
                    Controller.RequestNextIdleDuration(BossComboIdleDuration);
                    Controller.Brain?.OnPatternFinished(true);
                }
                else
                {
                    Controller.ComboCount = 0;
                    if (_tactics.TryBegin(Controller, pattern, out var first)) Controller.PatternSelector.ForceNextPattern(first);
                    //거대 패턴을 이어 가면 숨을 짧게만 고른다 (끝난 패턴의 후딜이 이미 틈이었다)
                    Controller.RequestNextIdleDuration(_tactics.IsLink ? BossGrandLinkRest : pattern.RecoveryDuration * BossTacticRestMultiplier);
                    Controller.Brain?.OnPatternFinished(false);
                }
                StateMachine.ChangeState(_finishedState);
                return;
            }
            //맵을 좁혀 둔 동안은 다음 패턴을 반드시 기둥 패턴으로 바로 잇는다 (좁힌 이유가 살게)
            //쉬지 않고 바로 잇지는 않는다: 맵 패턴(레이저 · 장벽 등)이 돌고 있는 위에 곧바로 다른 공격이 겹치면 피할 수 없다. 평소처럼 숨을 고른 뒤 그 패턴이 나온다
            //피하기 패턴 뒤에는 붙어 치는 패턴이 먼저 온다 (좁힌 동안에도 피하기 → 붙어 치기 → 피하기로 번갈아)
            if (Controller.Battle.IsSqueezed && !Controller.Battle.IsMapEventActive && !BossPatternSelector.IsHazard(pattern) && TryPickSqueezeFollow(pattern, out var pillar))
            {
                Controller.PatternSelector.ForceNextPattern(pillar);
                Controller.ComboCount++;
                Controller.Brain?.OnPatternFinished(true);
                StateMachine.ChangeState(_finishedState);
                return;
            }
            //콤보 이어 쓰기 (mori-kit): 보스 1장 패턴을 끝까지 했으면 확률로 쉬지 않고 바로 다음 패턴으로. 다음 패턴의 Sync가 박을 맞춘다.
            //다음 패턴은 보스 1장 묶음에서 고르고, 끝난 패턴의 짝(BossComboLinks)은 더 잘 뽑힌다
            if (Controller.ComboCount < BossComboMax && UnityEngine.Random.value < BossComboChance && TryPickCombo(pattern, out var next))
            {
                Controller.PatternSelector.ForceNextPattern(next);
                Controller.RequestImmediatePattern();
                Controller.ComboCount++;
                Controller.RequestNextIdleDuration(BossComboIdleDuration);
                Controller.Brain?.OnPatternFinished(true);
            }
            else
            {
                Controller.ComboCount = 0;
                Controller.RequestNextIdleDuration(pattern.RecoveryDuration);
                Controller.Brain?.OnPatternFinished(false);
            }
            StateMachine.ChangeState(_finishedState);
        }

        /// <summary>
        /// 콤보로 이어 쓸 패턴을 고른다 (mori-kit BossChain). 끝난 패턴이 보스 1장 · 맵 패턴일 때만.
        /// 후보는 지금 단계에 등록된 보스 1장 패턴 중 끝난 패턴이 아니고 지금 시작할 수 있는 것(거리 · 쿨타임 · 카운터 · 좁힘). 짝은 BossComboLinkWeight배
        /// </summary>
        private bool TryPickCombo(BossPattern ended, out BossPattern next)
        {
            next = null;
            if (ended is not BossCommandPattern endedPattern || !BossChapterOnePatterns.Contains(endedPattern.Id)) return false;
            BossComboLinks.TryGetValue(endedPattern.Id, out var links);
            var context = Controller.CreatePatternContext();
            float total = 0f;
            _comboCandidates.Clear();
            //피하기 패턴 뒤에는 붙어 치는 패턴만 잇는다
            bool afterHazard = BossPatternSelector.IsHazard(ended);
            foreach (long id in BossChapterOnePatterns)
            {
                if (id == endedPattern.Id || !Controller.TryGetPattern(id, out var candidate)) continue;
                if (afterHazard && BossPatternSelector.IsHazard(candidate)) continue;
                if (!Controller.IsPatternInPhase(candidate, context.Phase) || !candidate.CanStart(in context)) continue;
                float weight = candidate.Weight * (links != null && System.Array.IndexOf(links, id) >= 0 ? BossComboLinkWeight : 1f);
                _comboCandidates.Add((candidate, weight));
                total += weight;
            }
            if (total <= 0f) return false;
            float pick = UnityEngine.Random.value * total;
            foreach (var (candidate, weight) in _comboCandidates)
            {
                pick -= weight;
                if (pick > 0f) continue;
                next = candidate;
                break;
            }
            next ??= _comboCandidates[^1].Pattern;
            _comboCandidates.Clear();
            return true;
        }

        /// <summary>좁힌 맵에서 이을 기둥 패턴을 고른다 (BossSqueezeFollowPatterns 중 지금 단계에서 시작할 수 있는 것, 무게대로)</summary>
        private bool TryPickSqueezeFollow(BossPattern ended, out BossPattern next)
        {
            next = null;
            var context = Controller.CreatePatternContext();
            float total = 0f;
            _comboCandidates.Clear();
            //천장이 내려와 있으면 아래쪽에서 피하기 힘든 패턴, 바닥만 올라왔으면 기둥 패턴
            foreach (long id in Controller.Battle.IsCeilingSqueezed ? BossCeilingSqueezeFollowPatterns : BossSqueezeFollowPatterns)
            {
                if (!Controller.TryGetPattern(id, out var candidate) || ReferenceEquals(candidate, ended)) continue;
                if (!Controller.IsPatternInPhase(candidate, context.Phase) || !candidate.CanStart(in context)) continue;
                _comboCandidates.Add((candidate, candidate.Weight));
                total += candidate.Weight;
            }
            if (total <= 0f) return false;
            float pick = UnityEngine.Random.value * total;
            foreach (var (candidate, weight) in _comboCandidates)
            {
                pick -= weight;
                if (pick > 0f) continue;
                next = candidate;
                break;
            }
            next ??= _comboCandidates[^1].Pattern;
            _comboCandidates.Clear();
            return true;
        }

        private readonly System.Collections.Generic.List<(BossPattern Pattern, float Weight)> _comboCandidates = new();
        #endregion
    }
}
