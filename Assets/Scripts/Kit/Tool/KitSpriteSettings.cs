#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace Kit.Tool
{
    /// <summary>
    /// 도트 그림 크기 설정. 그림 1U가 몇 px인지(PPU)를 정한다. 작업실의 "이 그림" 탭에서 바꾸고, 메인 클립 내보내기가 스프라이트 PPU로 쓴다.
    /// 킷 화면의 다른 설정처럼 EditorPrefs에 둔다(이 PC에만 남는다). 내보낸 스프라이트에는 그때의 PPU가 들어가므로 레포에는 결과만 남는다
    /// </summary>
    public static class KitSpriteSettings
    {
        #region Fields
        //PPU를 저장하는 EditorPrefs 키
        private const string PrefPpu = "Kit.SpritePpu";
        //MFS 스프라이트의 기본 PPU
        public const float DefaultPpu = 100f;

        /// <summary>그림 크기(1U = 몇 px). 1보다 작아지지 않는다</summary>
        public static float Ppu
        {
            get => Mathf.Max(1f, EditorPrefs.GetFloat(PrefPpu, DefaultPpu));
            set => EditorPrefs.SetFloat(PrefPpu, Mathf.Max(1f, value));
        }
        #endregion
    }
}
#endif
