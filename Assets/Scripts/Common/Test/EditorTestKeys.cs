#if UNITY_EDITOR
using System;
using Common.Template.Interface;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Common.Test
{
    /// <summary>
    /// 에디터 전용 테스트 키. 테스트용 단축키는 다른 곳에 흩어두지 않고 전부 여기에 모은다.
    /// Global이 만들어서 Update에 묶어주므로 씬에 따로 배치하지 않고, 빌드에는 들어가지 않는다.
    /// 프로젝트가 새 Input System 전용이라 예전 Input은 쓸 수 없으므로 InputAction 없이 키보드를 직접 읽는다.
    /// 테스트 키는 게임 조작 키(PlayerInputAction)와 겹치지 않게 고른다. 겹치면 테스트 키를 누를 때 게임 동작도 같이 나간다
    /// </summary>
    public class EditorTestKeys : IUpdateable
    {
        #region Fields
        //테스트 키가 눌렸다는 신호. 반응할 쪽이 직접 구독하고, 사라질 때 해제한다

        //AI 공격 (카운터 테스트). AI 오브젝트(ObjectBase)가 구독하고, 인스펙터에서 체크한 AI만 반응한다
        public static event Action OnAIAttack;
        //플레이어 이동 속도 빠르게 켜기/끄기 (넓은 맵을 빨리 오가며 Zone 컬링을 볼 때). 플레이어 컨트롤러가 구독한다
        public static event Action OnToggleFastMove;
        //퀵이동 키를 누르거나(true) 뗐다(false). 누르고 있는 동안만 아주 빠르게 간다. 플레이어 컨트롤러가 구독한다
        public static event Action<bool> OnQuickMoveChanged;
        //경직 면역 켜기/끄기. 싸움에 끼는 캐릭터(CharacterBase)가 모두 구독해서 플레이어와 적이 같이 바뀐다
        public static event Action OnToggleStaggerImmune;
        //공격력 증가 걸기. 캐릭터가 구독하고 플레이어만 반응한다. 누를 때마다 겹친다
        public static event Action OnAddAttackBuff;
        //박 맞추기(BeatSync) 켜기/끄기 (켠 것과 끈 것의 손맛을 비교할 때). 전투 화면(BattleStageView)이 구독한다
        public static event Action OnToggleBeatSync;
        //박 맞추기 수치(마지막 타격과 넉백 기록)를 화면 아래에 띄우기/숨기기. 전투 화면(BattleStageView)이 구독한다
        public static event Action OnToggleBeatSyncReadout;
        //보스 패턴 바로 실행. ` (숫자 1 왼쪽 키)를 누른 채 숫자 1~9 · 0 = 그 보스 패턴의 1~10번째 (표 번호순, 페이즈와 상관없이 늘 같은 번호). 보스(ControllerBossAI)가 구독한다.
        //Alt는 게임의 점프 키라 같이 점프가 나가고, Ctrl은 에디터 단축키(Ctrl+숫자, Ctrl+N)와 겹쳐서 `를 쓴다. 패턴은 표에서 읽으므로 다른 보스도 그대로 쓴다
        public static event Action<int> OnForceBossPattern;
        //보스 패턴 번호표를 콘솔에 찍기 (` + L). 보스가 구독한다
        public static event Action OnListBossPatterns;
        //보스를 다음 페이즈로 넘기기 (` + N). 체력바 하나를 비워 평소처럼 페이즈 전환이 일어난다. 보스가 구독한다
        public static event Action OnSkipBossPhase;
        //압축 패턴 그림 조절 창 열기/닫기 (` + C). 작업 오버레이가 구독한다
        public static event Action OnToggleCompressPanel;

        //테스트 키를 잠시 멈췄는지. 다른 도구가 키보드로 글을 입력받는 동안(작업 오버레이의 입력 칸 등) 켜고, 끝나면 끈다
        public static bool Suspended { get; set; }

        //빠르게 켰을 때의 이동 속도 배율
        public const float FastMoveMultiplier = 10f;
        //퀵이동 키를 누르고 있는 동안의 이동 속도 배율
        public const float QuickMoveMultiplier = 100f;
        //테스트 키가 거는 상태 효과 (StatusEffect 표의 번호)
        public const long StaggerImmuneEffectId = 1;
        public const long AttackBuffEffectId = 2;

        //누를 때 한 번 반응하는 테스트 키 목록. 키를 늘릴 때는 위에 이벤트를 하나 만들고 여기에 한 줄 추가한다
        private static readonly (Key key, string description, Action action)[] TestKeys =
        {
            (Key.Digit1, "AI 공격 (카운터 테스트)", () => OnAIAttack?.Invoke()),
            (Key.Digit2, "플레이어 이동 속도 빠르게 켜기/끄기", () => OnToggleFastMove?.Invoke()),
            (Key.Digit3, "경직 면역 켜기/끄기 (플레이어와 적 모두)", () => OnToggleStaggerImmune?.Invoke()),
            (Key.Digit4, "플레이어 공격력 증가 걸기 (10초, 3번까지 겹침)", () => OnAddAttackBuff?.Invoke()),
            (Key.F8, "박 맞추기 켜기/끄기", () => OnToggleBeatSync?.Invoke()),
            (Key.F9, "박 맞추기 수치 표시 켜기/끄기", () => OnToggleBeatSyncReadout?.Invoke()),
        };

        //`와 같이 누르는 보스 패턴 키. 0은 10번째다
        private static readonly Key[] BossPatternKeys =
        {
            Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9, Key.Digit0,
        };

        //누르고 있는 동안만 켜지는 테스트 키 목록. 누를 때 true, 뗄 때 false를 보낸다
        private static readonly (Key key, string description, Action<bool> action)[] HoldKeys =
        {
            //스페이스와 Shift는 둘 다 대시가 쓴다. 이동 키(WASD) 옆이라 누른 채로 움직이기 쉬운 Q에 둔다
            (Key.Q, "플레이어 퀵이동", held => OnQuickMoveChanged?.Invoke(held)),
        };
        #endregion

        #region LifeCycle
        public void OnUpdate()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            //멈춘 동안에도 누르고 있던 키를 뗀 것은 알린다. 알리지 않으면 퀵이동이 켜진 채 남는다
            if (Suspended)
            {
                foreach (var holdKey in HoldKeys)
                    if (keyboard[holdKey.key].wasReleasedThisFrame) holdKey.action(false);
                return;
            }

            //`를 누른 동안은 숫자, L, N, C가 보스 테스트 키다. 숫자 테스트 키는 같이 나가지 않는다
            if (keyboard.backquoteKey.isPressed)
            {
                HandleBossKeys(keyboard);
                return;
            }

            foreach (var testKey in TestKeys)
            {
                if (!keyboard[testKey.key].wasPressedThisFrame) continue;

                Debug.Log($"[테스트 키] {testKey.key} : {testKey.description}");
                testKey.action();
            }

            foreach (var holdKey in HoldKeys)
            {
                var control = keyboard[holdKey.key];
                if (control.wasPressedThisFrame)
                {
                    Debug.Log($"[테스트 키] {holdKey.key} : {holdKey.description} 켜짐");
                    holdKey.action(true);
                }
                else if (control.wasReleasedThisFrame)
                {
                    Debug.Log($"[테스트 키] {holdKey.key} : {holdKey.description} 꺼짐");
                    holdKey.action(false);
                }
            }
        }
        #endregion

        #region Private
        private static void HandleBossKeys(Keyboard keyboard)
        {
            for (int i = 0; i < BossPatternKeys.Length; i++)
            {
                if (!keyboard[BossPatternKeys[i]].wasPressedThisFrame) continue;
                Debug.Log($"[테스트 키] `+{(i + 1) % 10} : 보스 패턴 {i + 1}번째 바로 실행");
                OnForceBossPattern?.Invoke(i);
            }
            if (keyboard.lKey.wasPressedThisFrame) OnListBossPatterns?.Invoke();
            if (keyboard.nKey.wasPressedThisFrame)
            {
                Debug.Log("[테스트 키] `+N : 보스 다음 페이즈로");
                OnSkipBossPhase?.Invoke();
            }
            if (keyboard.cKey.wasPressedThisFrame) OnToggleCompressPanel?.Invoke();
        }
        #endregion
    }
}
#endif
