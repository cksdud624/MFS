using UnityEngine;

namespace Common
{
    /// <summary>
    /// 플레이 중에 바꿔 보며 맞추는 전투 수치. Assets/AddressableAssets/Setting/CombatTuning.asset 하나를 게임 전체가 읽는다. GameController가 전투를 준비할 때 읽어 SetCurrent로 건다.
    /// GameDefine의 같은 이름(GameDefine.NearCounterDistance 등)이 이 에셋 값을 돌려주므로 쓰는 쪽은 GameDefine만 본다.
    /// 플레이 중에 바꾸면(작업 오버레이의 수치 조절 창, 인스펙터) 다음에 읽을 때 바로 반영된다. 에셋이 없으면 아래 기본값을 쓴다.
    /// 테이블로 차후 관리해야하는 부분
    /// </summary>
    [CreateAssetMenu(menuName = "MFS/전투 수치", fileName = "CombatTuning")]
    public class CombatTuning : ScriptableObject
    {
        #region Fields
        //칸 이름이 GameDefine의 이름과 같아야 한다. 조절 창이 리플렉션으로 칸을 읽고, 에셋도 이 이름으로 저장된다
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
        public float KnockSpeed = 30f;
        [Tuning("넉백", "넉백 거리 배율 (두 몸 중심 거리 ×)", 0.5f, 6f, 0.1f)]
        public float KnockDistanceMultiplier = 2.8f;
        [Tuning("넉백", "넉백 최소 거리 (칸)", 0f, 30f, 0.5f)]
        public float KnockMinDistance = 6f;
        [Tuning("넉백", "넉백 최대 거리 (칸)", 1f, 40f, 0.5f)]
        public float KnockMaxDistance = 16f;
        [Tuning("넉백", "근접 월바운스 거리 (칸, 넉백 시작부터)", 0f, 30f, 0.5f)]
        public float NearWallBounceDistance = 10f;

        [Header("플레이어")]
        [Tuning("플레이어", "맞은 뒤 무적 시간 (초)", 0f, 2f, 0.05f)]
        public float PlayerHurtInvincibleTime = 0.3f;

        [Header("보스 공격력")]
        [Tuning("보스 공격력", "낙뢰 위력 (방어력 5를 빼고 들어간다)", 0f, 60f, 1f)]
        public int SpecLightningPower = 15;
        [Tuning("보스 공격력", "회전 레이저 위력", 0f, 60f, 1f)]
        public int BossSweepLaserPower = 20;

        //지금 쓰는 에셋. GameDefine의 상수 자리에서 읽혀서 Init으로 넘길 곳이 없으므로 static으로 둔다
        private static CombatTuning _current;

        /// <summary>
        /// 게임이 쓰는 전투 수치. 전투가 준비되기 전(타이틀에서 작업 도구가 볼 때 등)에는 에디터에서는 에셋을 바로 읽고, 빌드에서는 기본값을 쓴다
        /// </summary>
        public static CombatTuning Current
        {
            get
            {
                if (_current != null) return _current;
#if UNITY_EDITOR
                _current = UnityEditor.AssetDatabase.LoadAssetAtPath<CombatTuning>(GameDefine.AssetPathCombatTuning);
#endif
                if (_current == null) _current = CreateInstance<CombatTuning>();
                return _current;
            }
        }
        #endregion

        #region Public
        /// <summary>Addressables로 읽은 에셋을 건다. null이면 지금 값을 그대로 둔다</summary>
        public static void SetCurrent(CombatTuning tuning)
        {
            if (tuning != null) _current = tuning;
        }
        #endregion
    }
}
