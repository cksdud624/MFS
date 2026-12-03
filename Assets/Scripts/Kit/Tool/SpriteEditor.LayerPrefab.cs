#if UNITY_EDITOR
using InGame.Fx;

namespace Kit.Tool
{
    //SpriteEditor의 레이어 프리팹 표시. 레이어 이름 낱말(‘프리팹’, ‘→Effect_1’)의 규칙은 모든 그림이 같이 쓰므로 KitLayerExport가 정한다
    public sealed partial class SpriteEditor
    {
        #region Fields
        //그릴 곳 메뉴 이름 (SpriteLayerSet.Depth 순서)
        private static readonly string[] DepthLabels = { "본체", "뒤 · Effect Back", "뒤 · Effect Back_1", "뒤 · Effect Back_2", "앞 · Effect", "앞 · Effect_1", "앞 · Effect_2" };
        #endregion

        #region Private
        //그릴 곳 단추 글자. 메뉴 이름에서 앞뒤 표시(‘뒤 · ’, ‘앞 · ’)는 뺀다
        private static string DepthLabel(string name) => "그릴 곳: " + DepthLabels[(int)KitLayerExport.DepthOf(name)].Replace("뒤 · ", "").Replace("앞 · ", "") + " ▾";
        #endregion
    }
}
#endif
