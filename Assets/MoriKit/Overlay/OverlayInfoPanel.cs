#if UNITY_EDITOR || MFS_DEVTOOLS
using UnityEngine;
using UnityEngine.UIElements;

namespace Mori.Overlay
{
    /// <summary>
    /// 오버레이 안내 창 (2026/11/30): 단축키 · 입력 규칙과 테스트 메모(플레이를 끝내도 남는다).
    /// 메모 칸은 글 입력 중 게임 조작 · 테스트 키가 멈추는지 확인하는 용도도 겸한다
    /// </summary>
    public sealed class OverlayInfoPanel : OverlayPanel
    {
        private const string PrefMemo = "MFS.Overlay.Memo";

        public override string Id => "info";
        public override string Title => "안내 · 메모";
        public override int Order => 0;
        public override Rect DefaultRect => new Rect(40f, 72f, 460f, 470f);

        public override void Build(VisualElement body)
        {
            var keys = OverlayUi.Section(body, "단축키");
            keys.Add(OverlayUi.Row("` + O", "오버레이 열기 · 닫기"));
            keys.Add(OverlayUi.Row("` + 1 ~ 0", "보스 패턴 바로 실행 (` + L 번호표)"));
            keys.Add(OverlayUi.Row("` + N", "보스 다음 페이즈로"));
            keys.Add(OverlayUi.Row("` + C", "압축 그림 창 열기 · 닫기"));
            keys.Add(OverlayUi.Row("Esc", "입력 칸에서 나오기"));

            var rules = OverlayUi.Section(body, "입력 규칙");
            rules.Add(OverlayUi.Label("오버레이가 열려 있으면 마우스가 풀려요. 닫으면 게임 상태로 돌아가요.", "mo-text mo-text--wrap"));
            rules.Add(OverlayUi.Label("입력 칸에 글을 쓰는 동안은 게임 조작과 테스트 키가 멈춰요. 칸 밖을 누르거나 Esc 를 누르면 다시 움직여요.", "mo-text mo-text--wrap"));
            rules.Add(OverlayUi.Label("창은 제목 막대를 끌어 옮기고, 오른쪽 아래 ◢ 를 끌어 크기를 바꿔요. 위치는 저장돼요.", "mo-text mo-text--wrap"));

            var memo = OverlayUi.Section(body, "테스트 메모");
            memo.Add(OverlayUi.TextField(PlayerPrefs.GetString(PrefMemo, ""), true, value => PlayerPrefs.SetString(PrefMemo, value)));
        }

        public override void OnClosed() => PlayerPrefs.Save();
    }
}
#endif
