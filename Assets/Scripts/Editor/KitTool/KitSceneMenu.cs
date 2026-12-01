using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KitTool
{
    /// <summary>메뉴 Kit ▸ 킷 장면 열기: Assets/Scenes/Kit.unity 를 열고(없으면 만들고) — 이 장면에서 Play 를 누르면 킷이 뜬다.</summary>
    public static class KitSceneMenu
    {
        #region Fields
        private const string Path = "Assets/Scenes/Kit.unity";

        private const string PrefPlay = "Kit.PlayWithKit", PrefBlock = "Kit.BlockGameInput";
        #endregion

        #region Private
        /// <summary>켜 두면 어느 장면에서 Play 하든 킷이 게임 위에 뜬다(MFS 처럼 늘 Main 으로 가는 게임에서도).</summary>
        [MenuItem("Kit/킷 켜고 플레이", false, 0)]
        private static void TogglePlay() => EditorPrefs.SetBool(PrefPlay, !EditorPrefs.GetBool(PrefPlay, false));

        [MenuItem("Kit/킷 켜고 플레이", true)]
        private static bool TogglePlayCheck() { Menu.SetChecked("Kit/킷 켜고 플레이", EditorPrefs.GetBool(PrefPlay, false)); return !EditorApplication.isPlaying; }

        /// <summary>킷이 떠 있는 동안 게임 입력(InputAction) 막기 — 기본 끔(켜면 게임의 입력 흐름과 어긋날 수 있음 · MFS 로딩 멈춤).</summary>
        [MenuItem("Kit/킷: 게임 입력 막기", false, 1)]
        private static void ToggleBlock() => EditorPrefs.SetBool(PrefBlock, !EditorPrefs.GetBool(PrefBlock, false));

        [MenuItem("Kit/킷: 게임 입력 막기", true)]
        private static bool ToggleBlockCheck() { Menu.SetChecked("Kit/킷: 게임 입력 막기", EditorPrefs.GetBool(PrefBlock, false)); return true; }

        /// <summary>킷을 켜고 바로 Play.</summary>
        [MenuItem("Kit/킷으로 바로 플레이 %#k", false, 2)]
        private static void PlayNow()
        {
            if (EditorApplication.isPlaying) { Debug.Log("[킷] 이미 플레이 중이에요."); return; }
            EditorPrefs.SetBool(PrefPlay, true);
            EditorApplication.EnterPlaymode();
        }

        [MenuItem("Kit/킷 장면 열기", false, 20)]
        private static void Open()
        {
            if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("킷", "플레이 중에는 장면을 열 수 없어요. 플레이를 멈추고 다시 눌러 주세요.", "확인"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (File.Exists(Path)) { EditorSceneManager.OpenScene(Path); return; }
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("Kit Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.043f, 0.055f, 0.067f, 1f);
            cam.orthographic = true;
            cam.transform.position = new Vector3(0, 0, -10);
            EditorSceneManager.SaveScene(scene, Path);
            AssetDatabase.Refresh();
            Debug.Log("[킷] 킷 장면을 만들었습니다: " + Path + " — Play 를 누르면 킷이 뜹니다.");
        }
        #endregion
    }
}
