using System.Threading;
using Common;
using Cysharp.Threading.Tasks;
using InGame.Component.Controller.Boss.Commands;

namespace InGame.Component.Controller.Boss.Patterns
{
    /// <summary>
    /// 표에서 만든 패턴(BossPatternDefinition)을 실행한다. 커맨드를 위에서 아래로(Id 순) 하나씩 끝나기를 기다리며 실행한다.
    /// 쿨타임은 이 객체가 보스마다 따로 들고, 설계와 커맨드는 같은 보스끼리 같이 쓴다
    /// </summary>
    public class BossCommandPattern : BossPattern
    {
        #region Fields
        private readonly ControllerBossAI _owner;
        private readonly BossPatternDefinition _definition;

        //지금 실행 중인 커맨드. 실행 중이 아니면 null이다
        public BossCommand CurrentCommand { get; private set; }
        //BossPattern 표의 번호. 콤보 짝 · 반응 패턴을 찾을 때 쓴다
        public long Id => _definition.Id;
        //쓰는 단계 (0부터. 비어 있으면 모든 단계)
        public System.Collections.Generic.IReadOnlyList<int> Phases => _definition.Phases;
        //카운터 자세를 잡는 패턴인지 / 맵을 좁히는 패턴인지 (mori-kit 고르기 조건)
        private readonly bool _usesCounter;
        private readonly bool _usesSqueeze;
        private readonly bool _usesMap;
        //이름을 숨기는 패턴인지 (페이크: 처음엔 다른 패턴 이름을 띄운다)
        public bool HidesName { get; }
        //카운터 자세를 잡는 패턴인지 (패턴 이름을 보라로 띄운다)
        public bool UsesCounter => _usesCounter;
        #endregion

        #region Init
        public BossCommandPattern(ControllerBossAI owner, BossPatternDefinition definition)
            : base(definition.Name, definition.Settings)
        {
            _owner = owner;
            _definition = definition;
            foreach (var command in definition.Commands)
            {
                if (command is BossCounterCommand) _usesCounter = true;
                if (command is BossSqueezeCommand) _usesSqueeze = true;
                if (command is BossMapCommand) _usesMap = true;
                if (command is BossNameCommand) HidesName = true;
                //리듬 프레이즈는 머리 위에 리듬 막대를 띄우므로 패턴 이름 글자를 띄우지 않는다 (겹치지 않게)
                //명세서 패턴도 머리 위에 박 막대를 띄운다
                if (command is BossPhraseCommand or BossChargeSlashCommand or BossQuadSlashCommand or BossSlideSlashCommand
                    or BossSkyStrikeCommand or BossSpinCounterCommand or BossCounterChargeCommand) HidesName = true;
            }
        }
        #endregion

        #region Public
        /// <summary>
        /// mori-kit 고르기 조건을 더 본다: 카운터 자세를 잡는 패턴은 카운터가 차 있을 때만, 좁히는 패턴은 이미 좁혀져 있지 않을 때만, 맵 패턴은 다른 맵 패턴이 돌지 않을 때만
        /// </summary>
        public override bool CanStart(in BossPatternContext context)
        {
            //반응 · 맵 패턴은 결투자가 끼워 넣을 때만 한다 (스스로 고르지 않는다)
            if (Common.GameDefine.BossForcedOnlyPatterns.Contains(Id)) return false;
            if (_usesCounter && _owner.Context.CounterStack <= 0) return false;
            if (_usesSqueeze && BossSqueezeCommand.IsSqueezed) return false;
            //맵 패턴은 한 번에 하나만 돈다
            if (_usesMap && InGame.Battle.BossMapEvent.IsActive) return false;
            //맵을 좁힌 동안은 배경 맵 패턴(폭풍)을, 배경 맵 패턴이 도는 동안은 좁히기(협곡)를 시작하지 않는다 (좁은 공간 + 레이저 · 장벽이 겹치면 피할 수 없다)
            if (_usesMap && BossSqueezeCommand.IsSqueezed) return false;
            if (_usesSqueeze && InGame.Battle.BossMapEvent.IsActive) return false;
            return base.CanStart(in context);
        }

        public override async UniTask Run(CancellationToken cancellationToken)
        {
            var commands = _definition.Commands;
            _owner.PendingSkip = 0;
            try
            {
                for (int i = 0; i < commands.Count; i++)
                {
                    CurrentCommand = commands[i];
                    Announce(i);
                    await CurrentCommand.Run(_owner, cancellationToken);
                    //갈림길이 정한 줄 수만큼 건너뛴다
                    if (_owner.PendingSkip > 0)
                    {
                        i += _owner.PendingSkip;
                        _owner.PendingSkip = 0;
                    }
                }
            }
            finally
            {
                //끝까지 했든 끊겼든 실행 중인 커맨드가 남지 않게 한다
                CurrentCommand = null;
                //보스가 먼저 사라졌으면(플레이 종료 · 쓰러짐) 거둘 것이 없다
                if (_owner != null)
                {
                    _owner.Context?.SetAttackPreview(null);
                    _owner.Context?.SetMovePhase(Common.GameDefine.BossMovePhase.None, 0f, 0f, InGame.Battle.BattleCues.ThreatKind.None);
                    InGame.Battle.BattleCues.ClearThreat(_owner.transform);
                }
            }
        }
        #endregion

        #region Private
        /// <summary>
        /// 커맨드를 실행하기 전에 다음 타격을 알린다 (mori-kit 예고): 예고(Telegraph)를 걸면 뒤따를 공격의 판정 자리를 옅게 보여 주고(AttackShapeView),
        /// 박을 기다린 뒤 치는 줄(UntilBeat → Attack · Counter · Leap · Dive)이면 맞는 순간을 머리 위 표식과 예고음으로 알린다(BattleCues). 공격이 나가면 판정 예고를 거둔다
        /// </summary>
        private void Announce(int index)
        {
            var commands = _definition.Commands;
            var command = commands[index];
            var context = _owner.Context;
            switch (command)
            {
                case BossTelegraphCommand:
                    for (int j = index + 1; j < commands.Count; j++)
                    {
                        //몸으로 치는 동작(왕복 돌진)의 예고면 뒤 공격의 판정 자리를 미리 보여 주지 않는다
                        if (commands[j] is BossRushCommand) break;
                        if (commands[j] is not BossAttackCommand attack || string.IsNullOrEmpty(attack.Command)) continue;
                        var preview = Global.Instance.TableManager.AttackCommandRecord.GetCommands(context.ObjectData, attack.Command.Substring(0, 1));
                        context.SetAttackPreview(preview);
                        break;
                    }
                    break;
                case BossAttackCommand:
                    context.SetAttackPreview(null);
                    break;
                case BossUntilBeatCommand untilBeat when index + 1 < commands.Count:
                {
                    float strike = BossBeatClock.TimeOf(_owner, BossBeatClock.GetPatternOrigin(_owner) + untilBeat.Beat);
                    var next = commands[index + 1];
                    InGame.Battle.BattleCues.ThreatKind kind;
                    if (next is BossCounterCommand) kind = InGame.Battle.BattleCues.ThreatKind.Counter;
                    else if (next is BossAttackCommand) kind = InGame.Battle.BattleCues.FromTelegraph(context.Telegraph);
                    else if (next is BossLeapCommand leap) { kind = InGame.Battle.BattleCues.ThreatKind.Melee; strike += leap.Beats * InGame.Battle.BattleBeat.BeatSeconds; }
                    else if (next is BossDiveCommand dive) { kind = InGame.Battle.BattleCues.ThreatKind.Melee; strike += dive.Beats * InGame.Battle.BattleBeat.BeatSeconds; }
                    else if (next is BossMissileCommand or BossShotCommand) kind = InGame.Battle.BattleCues.ThreatKind.Projectile;
                    else break;
                    InGame.Battle.BattleCues.SetThreat(_owner.transform, strike, kind);
                    break;
                }
            }
        }
        #endregion
    }
}
