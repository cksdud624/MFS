using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Mori.EditorTools
{
    /// <summary>
    /// 의존 방향 검사 (2026/11/30): 메인 → 킷 금지. 스크립트가 다시 컴파일될 때마다 메인 스크립트(Assets/Scripts)를 훑어
    /// 킷 작업 도구(Mori.Overlay · Mori.Client · Mori.Core · Mori.EditorTools)를 쓰는 줄이 있으면 콘솔에 오류로 알린다.
    /// 오버레이(Assets/MoriKit/Overlay)는 메인과 같은 Assembly-CSharp 에 들어가서(A안) 컴파일러가 막아 주지 못하므로 이 검사로 지킨다.
    /// 예외: MoriFx(연출 재생기)는 게임 런타임 모듈이라 메인이 써도 된다
    /// </summary>
    [InitializeOnLoad]
    internal static class MainKitRefCheck
    {
        private const string MainFolder = "Assets/Scripts";
        private static readonly Regex KitRef = new Regex(@"\bMori\.(Overlay|Client|Core|EditorTools)\b|\b(DevOverlay|OverlayPanel|OverlayWindow|OverlayUi)\b", RegexOptions.Compiled);

        static MainKitRefCheck()
        {
            EditorApplication.delayCall += () => Run();
        }

        [MenuItem("Mori/의존 방향 검사 (메인 → 킷 금지)")]
        private static void RunFromMenu()
        {
            int found = Run();
            if (found == 0) Debug.Log("[의존 검사] 메인 스크립트에서 킷 작업 도구를 쓰는 곳이 없어요.");
        }

        private static int Run()
        {
            if (!Directory.Exists(MainFolder)) return 0;
            int found = 0;
            foreach (var path in Directory.GetFiles(MainFolder, "*.cs", SearchOption.AllDirectories))
            {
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
                    string assetPath = path.Replace('\\', '/');
                    Debug.LogError($"[의존 검사] 메인 스크립트가 킷 작업 도구를 써요 (메인 → 킷 금지): {assetPath}:{i + 1}  {line.Trim()}",
                        AssetDatabase.LoadAssetAtPath<Object>(assetPath));
                }
            }
            return found;
        }
    }
}
