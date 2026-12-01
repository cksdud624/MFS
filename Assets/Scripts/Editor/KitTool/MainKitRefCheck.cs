using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace KitTool
{
    /// <summary>
    /// 의존 방향 검사: 게임 코드 → 킷 금지. 스크립트가 다시 컴파일될 때마다 게임 코드(Assets/Scripts 중 Kit, Editor 폴더 밖)를 훑어
    /// 킷 작업 도구(Kit.Tool · Kit.Core · Kit.Overlay · KitTool 네임스페이스, 오버레이 클래스)를 쓰는 줄이 있으면 콘솔에 오류로 알린다.
    /// 킷은 게임 코드와 같은 Assembly-CSharp에 들어가서 컴파일러가 막아 주지 못하므로 이 검사로 지킨다.
    /// 킷 파일은 #if UNITY_EDITOR로 감싸져 있어서, 게임 코드가 킷을 쓰면 에디터에서는 되다가 빌드에서만 깨진다.
    /// 예외: InGame.Fx(연출 재생기)는 게임 런타임 모듈이라 게임 코드가 써도 된다.
    /// </summary>
    [InitializeOnLoad]
    internal static class MainKitRefCheck
    {
        #region Fields
        //훑는 게임 코드 폴더
        private const string MainFolder = "Assets/Scripts";
        //게임 코드가 아니라서 건너뛰는 폴더 (킷 자체, 에디터 툴)
        private static readonly string[] SkipFolders = { "Assets/Scripts/Kit/", "Assets/Scripts/Editor/" };
        //킷을 가리키는 코드. KitFxBridge처럼 Kit로 시작하는 게임 쪽 이름은 걸리지 않게 네임스페이스 점까지 본다
        private static readonly Regex KitRef = new(@"\bKit\.(Tool|Core|Overlay)\b|\busing\s+Kit\b|\bKitTool\b|\b(DevOverlay|OverlayPanel|OverlayWindow|OverlayUi)\b", RegexOptions.Compiled);
        #endregion

        #region Init
        static MainKitRefCheck()
        {
            EditorApplication.delayCall += () => Run();
        }
        #endregion

        #region Event Handlers
        [MenuItem("Kit/의존 방향 검사 (메인 → 킷 금지)")]
        private static void RunFromMenu()
        {
            int found = Run();
            if (found == 0) Debug.Log("[의존 검사] 메인 스크립트에서 킷 작업 도구를 쓰는 곳이 없어요.");
        }
        #endregion

        #region Private
        /// <summary>게임 코드를 훑어 킷을 쓰는 줄마다 오류를 남기고, 찾은 줄 수를 돌려준다. 주석(//) 뒤는 보지 않는다.</summary>
        private static int Run()
        {
            if (!Directory.Exists(MainFolder)) return 0;
            int found = 0;
            foreach (var path in Directory.GetFiles(MainFolder, "*.cs", SearchOption.AllDirectories))
            {
                string assetPath = path.Replace('\\', '/');
                if (IsSkipped(assetPath)) continue;
                string[] lines;
                try { lines = File.ReadAllLines(path); }
                catch (IOException) { continue; }
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    int comment = line.IndexOf("//", System.StringComparison.Ordinal);
                    string code = comment >= 0 ? line.Substring(0, comment) : line;
                    if (!KitRef.IsMatch(code)) continue;
                    found++;
                    Debug.LogError($"[의존 검사] 메인 스크립트가 킷 작업 도구를 써요 (메인 → 킷 금지): {assetPath}:{i + 1}  {line.Trim()}",
                        AssetDatabase.LoadAssetAtPath<Object>(assetPath));
                }
            }
            return found;
        }

        private static bool IsSkipped(string assetPath)
        {
            for (int i = 0; i < SkipFolders.Length; i++)
                if (assetPath.StartsWith(SkipFolders[i], System.StringComparison.Ordinal)) return true;
            return false;
        }
        #endregion
    }
}
