#if UNITY_EDITOR
using InGame.Fx;
using Kit.Tool;

namespace Kit.Overlay
{
    /// <summary>
    /// 레이어 프리팹을 킷 작업실과 잇는다. 작업실이 그리는 중인 그림의 프리팹 레이어(KitLayerLive)를 게임의 레이어 따라가기가 먼저 보게 한다
    /// (메인 통로 SpriteLayerLibrary.ToolLayers). 오버레이가 켜질 때 잇고 꺼질 때 끊는다.
    /// </summary>
    internal static class KitLayerLink
    {
        public static void Install() => SpriteLayerLibrary.ToolLayers = KitLayerLive.TryFind;

        public static void Uninstall() => SpriteLayerLibrary.ToolLayers = null;
    }
}
#endif
