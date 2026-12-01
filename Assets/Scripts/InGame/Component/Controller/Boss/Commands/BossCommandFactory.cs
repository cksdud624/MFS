using System;
using System.Collections.Generic;
using Generated.Table;
using UnityEngine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// BossCommand 표의 Command 이름으로 커맨드를 만든다. 커맨드는 모든 보스가 같이 쓴다.
    /// 커맨드를 추가할 때는 BossCommand를 상속한 클래스를 Commands에 만들고 여기에 이름을 한 줄 등록한다
    /// </summary>
    public static class BossCommandFactory
    {
        #region Fields
        private static readonly Dictionary<string, Func<BossCommand>> Creators = new()
        {
            //움직임
            { "Approach", () => new BossApproachCommand() },
            { "Retreat", () => new BossRetreatCommand() },
            { "FaceTarget", () => new BossFaceTargetCommand() },

            //공격과 받아내기
            { "Attack", () => new BossAttackCommand() },
            { "Counter", () => new BossCounterCommand() },

            //예고와 간격
            { "Telegraph", () => new BossTelegraphCommand() },
            //기술의 공통 박자 틀 (예고 → 타격 → 후딜)과 갈림길 (결투자 직접 패턴 재설계)
            { "Windup", () => new BossWindupCommand() },
            { "Recover", () => new BossRecoverCommand() },
            { "Branch", () => new BossBranchCommand() },
            { "Wait", () => new BossWaitCommand() },
            //박 (음악의 박에 맞추기. 박은 BattleContext.Beat, 패턴의 0박은 ControllerBossAI.PatternOriginBeat)
            { "Sync", () => new BossSyncCommand() },
            { "UntilBeat", () => new BossUntilBeatCommand() },
            //몸이 움직이는 공격 (mori-kit 보스 1장)
            { "Leap", () => new BossLeapCommand() },
            { "Hover", () => new BossHoverCommand() },
            { "Dive", () => new BossDiveCommand() },
            { "Missile", () => new BossMissileCommand() },
            { "Spike", () => new BossSpikeCommand() },
            //지형이 움직이는 공격 (mori-kit 보스 1장 맵 패턴)
            { "Perch", () => new BossHoverCommand(perch: true) },
            { "Lift", () => new BossLiftCommand() },
            { "Launch", () => new BossLaunchCommand() },
            { "Squeeze", () => new BossSqueezeCommand() },
            { "Sweep", () => new BossSweepCommand() },
            { "Throw", () => new BossThrowCommand() },
            { "Piano", () => new BossPianoCommand() },
            //맵 패턴 (mori-kit 전역 공격: 유도 미사일 · 낙뢰 기둥 · 가로 레이저 · 충격파 장벽)
            { "Map", () => new BossMapCommand() },
            //에너지탄 (mori-kit 기본 패턴)
            { "Shot", () => new BossShotCommand() },
            //체력바 아래 패턴 이름 바꾸기 (mori-kit 페이크)
            { "Name", () => new BossNameCommand() },
            //거대 패턴 동작 (왕복 돌진 · 뒤로 뛰기 · 바닥 충격파)
            { "Rush", () => new BossRushCommand() },
            { "Hop", () => new BossHopCommand() },
            { "Quake", () => new BossQuakeCommand() },
            //큰 스킬 (보스전 타임아웃 퀘스트: 큰 스킬 게이지)
            { "Overdrive", () => new BossOverdriveCommand() },
            //리듬 프레이즈 (부르기 마디 + 받기 마디, 박에 맞춘 카운터로 받아넘기기)
            { "Phrase", () => new BossPhraseCommand() },
            //보스 전투 패턴 명세서 (2026/11/28): 1페이즈 P1-01 ~ P1-06, 2페이즈 P2-03 (P2-01 잔상은 베기 패턴 안, P2-02는 표의 조합)
            { "ChargeSlash", () => new BossChargeSlashCommand() },
            { "QuadSlash", () => new BossQuadSlashCommand() },
            { "SlideSlash", () => new BossSlideSlashCommand() },
            { "SkyStrike", () => new BossSkyStrikeCommand() },
            { "SpinCounter", () => new BossSpinCounterCommand() },
            { "CounterCharge", () => new BossCounterChargeCommand() },
            { "CompressCycles", () => new BossCompressCyclesCommand() },
        };
        #endregion

        #region Public
        /// <summary>커맨드를 만들고 칸을 해석한다. 없는 이름이거나 칸이 틀리면 에러를 남기고 false</summary>
        public static bool TryCreate(BossCommandData data, out BossCommand command)
        {
            command = null;
            if (!Creators.TryGetValue(data.Command, out var create))
            {
                Debug.LogError($"BossCommand {data.Id} : unknown Command '{data.Command}'.");
                return false;
            }

            command = create();
            return command.Init(data);
        }
        #endregion
    }
}
