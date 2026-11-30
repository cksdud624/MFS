using System;
using UnityEngine;

namespace Common
{
    /// <summary>
    /// 조절 항목 표시 (2026/11/30): 작업 도구(수치 조절 창)가 읽는 한국어 이름 · 묶음 · 범위. 게임 동작에는 쓰이지 않는다
    /// </summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class TuningAttribute : Attribute
    {
        public readonly string Group, Label;
        public readonly float Min, Max, Step;

        public TuningAttribute(string group, string label, float min, float max, float step = 0f)
        {
            Group = group;
            Label = label;
            Min = min;
            Max = max;
            Step = step;
        }
    }

    /// <summary>
    /// 전투 수치 (2026/11/30, GameDefine 상수에서 옮김): Assets/Resources/Tuning/CombatTuning.asset 하나를 게임 전체가 읽는다.
    /// GameDefine의 같은 이름(예: GameDefine.NearCounterDistance)이 이 에셋 값을 돌려주므로 쓰는 코드는 그대로다.
    /// 플레이 중에 바꾸면 다음에 읽을 때 바로 반영된다(작업 오버레이의 수치 조절 창 · 인스펙터). 에셋이 없으면 아래 기본값을 쓴다.
    /// 테이블로 차후 관리해야하는 부분
    /// </summary>
    [CreateAssetMenu(menuName = "MFS/전투 수치", fileName = "CombatTuning")]
    public class CombatTuning : ScriptableObject
    {
        #region Fields
        public const string ResourcePath = "Tuning/CombatTuning";

        [Header("카운터")]
        [Tuning("카운터", "근접 카운터 거리 (칸, 몸 가장자리 사이)", 0f, 12f, 0.5f)]
        public float NearCounterDistance = 4f;
        [Tuning("카운터", "카운터 성공 경직 (초)", 0f, 6f, 0.1f)]
        public float CounterSuccessStun = 2f;
        [Tuning("카운터", "근접 카운터 추가 경직 (초)", 0f, 6f, 0.1f)]
        public float NearCounterStunBonus = 2f;
        [Tuning("카운터", "명세서 패턴 카운터 받는 시간 (박, 치기 직전)", 0.2f, 4f, 0.1f)]
        public float SpecCounterAcceptBeats = 1.2f;

        [Header("넉백")]
        [Tuning("넉백", "넉백 속도 (칸/초)", 5f, 80f, 1f)]
        public float KitKnockSpeed = 30f;
        [Tuning("넉백", "넉백 거리 배율 (두 몸 중심 거리 ×)", 0.5f, 6f, 0.1f)]
        public float KitKnockDistanceMultiplier = 2.8f;
        [Tuning("넉백", "넉백 최소 거리 (칸)", 0f, 30f, 0.5f)]
        public float KitKnockMinDistance = 6f;
        [Tuning("넉백", "넉백 최대 거리 (칸)", 1f, 40f, 0.5f)]
        public float KitKnockMaxDistance = 16f;
        [Tuning("넉백", "근접 월바운스 거리 (칸, 넉백 시작부터)", 0f, 30f, 0.5f)]
        public float KitNearWallBounceDistance = 10f;

        [Header("플레이어")]
        [Tuning("플레이어", "맞은 뒤 무적 시간 (초)", 0f, 2f, 0.05f)]
        public float PlayerHurtInvincibleTime = 0.3f;

        [Header("보스 공격력")]
        [Tuning("보스 공격력", "낙뢰 위력 (방어력 5를 빼고 들어간다)", 0f, 60f, 1f)]
        public int SpecLightningPower = 15;
        [Tuning("보스 공격력", "회전 레이저 위력", 0f, 60f, 1f)]
        public int BossSweepLaserPower = 20;

        private static CombatTuning _current;
        #endregion

        #region Public
        /// <summary>게임이 쓰는 전투 수치 (처음 한 번 읽어 둔다)</summary>
        public static CombatTuning Current
        {
            get
            {
                if (_current != null) return _current;
                _current = Resources.Load<CombatTuning>(ResourcePath);
                if (_current == null) _current = CreateInstance<CombatTuning>();
                return _current;
            }
        }
        #endregion
    }
}
