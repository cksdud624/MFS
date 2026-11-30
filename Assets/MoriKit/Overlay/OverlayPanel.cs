#if UNITY_EDITOR || MFS_DEVTOOLS
using UnityEngine;
using UnityEngine.UIElements;

namespace Mori.Overlay
{
    /// <summary>
    /// 작업 오버레이의 창 하나 (2026/11/30). 이 클래스를 상속해서 Overlay 폴더에 두면 오버레이가 저절로 찾아 위 막대에 버튼을 만든다.
    /// 메인 코드는 이 클래스를 모른다(메인 → 킷 금지). 창은 메인이 열어 둔 연결 지점(이벤트 · 공개 함수 · 설정 에셋)만 쓴다.
    /// </summary>
    public abstract class OverlayPanel
    {
        /// <summary>저장 키에 쓰는 고유 이름 (영문, 바꾸면 저장된 창 위치가 초기화된다)</summary>
        public abstract string Id { get; }
        /// <summary>창 제목 · 위 막대 버튼 글자</summary>
        public abstract string Title { get; }
        /// <summary>위 막대에서의 순서 (작을수록 왼쪽)</summary>
        public virtual int Order => 100;
        /// <summary>처음 열 때의 위치 · 크기 (1600×900 기준 화면 좌표)</summary>
        public virtual Rect DefaultRect => new Rect(40f, 72f, 420f, 360f);

        /// <summary>창 안 내용을 만든다 (처음 열 때 한 번)</summary>
        public abstract void Build(VisualElement body);
        /// <summary>창이 열려 있는 동안 매 프레임 (실제 시간 기준 dt)</summary>
        public virtual void Tick(float dt) { }
        public virtual void OnOpened() { }
        public virtual void OnClosed() { }
        /// <summary>오버레이 전체를 닫을 때 (창이 열려 있든 아니든). 게임에 걸어 둔 것(빠르기 등)을 되돌린다</summary>
        public virtual void OnOverlayHidden() { }
    }
}
#endif
