using System.Collections.Generic;
using System.Globalization;
using Common;
using Cysharp.Threading.Tasks;
using Generated.Table;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Fx
{
    /// <summary>
    /// 연출 재생기(FxPlayer)를 만들고 쓸 에셋을 Addressables로 준비한다. GameController가 전투를 준비할 때 오브젝트가 생기기 전에 한 번 부른다.
    /// 카드(표), 이펙트 프리팹, 그림 트랙(카드가 쓰는 것만), 셰이더를 다 읽은 뒤에 재생기를 켠다. 오브젝트의 FxBridge는 다 만들어진 FxPlayer.Main을 쓴다.
    /// 읽은 에셋은 씬이 내려갈 때 Release로 놓는다
    /// </summary>
    public static class FxPlayerLoader
    {
        #region Fields
#if UNITY_EDITOR
        //킷이 내보낸 캐릭터 그림. 그림 트랙 폴더(Fx/Clips)로 아직 옮기지 않은 그림을 에디터에서 바로 보기 위해 찾아본다
        private const string EditorSpriteFolder = "Assets/Art/Sprite/Character/";
#endif
        #endregion

        #region Public
        /// <summary>재생기를 만들어 돌려준다. 카메라는 CameraDirector가 쥐고 있으므로 넘기지 않고, 흔들림과 시간 배율은 BattleFeel이 읽어서 쓴다</summary>
        public static async UniTask<FxPlayer> Create(AssetManager assets, TableManager tables)
        {
            FxCardTable.Load(tables);

            var go = new GameObject("FxPlayer");
            //프리팹과 그림을 다 넣은 뒤에 Awake(재생기 준비)가 돌게 꺼 둔 채로 붙인다
            go.SetActive(false);
            go.transform.localScale = Vector3.one * FxUnitScale;
            var player = go.AddComponent<FxPlayer>();
            player.cam = null;
            player.useTimeScale = false;
            player.unitScale = FxUnitScale;
            player.spritePpu = FxSpritePpu;
            player.sortingOrder = FxSortingOrder;

            var spriteShader = await assets.LoadAssetAsync<Shader>(AssetPathFxSpriteShader);
            if (spriteShader != null) player.addMaterial = new Material(spriteShader);
            FxMats.ErodeShader = await assets.LoadAssetAsync<Shader>(AssetPathFxErodeShader);

            foreach (var prefab in await assets.LoadAllAsync<GameObject>(AssetPathFxPrefabs))
                player.prefabs.Add(new FxPlayer.Prefab { name = prefab.name, prefab = prefab });
            await LoadClips(assets, player);
#if UNITY_EDITOR
            LoadEditorClips(player);
#endif
            go.SetActive(true);
            return player;
        }

        /// <summary>Create가 읽은 에셋을 모두 놓는다</summary>
        public static void Release(AssetManager assets) => assets.ReleaseFolder(AssetPathFx);
        #endregion

        #region Private
        //카드가 쓰는 그림 트랙: Fx/Clips/{이름}/ 의 스프라이트(이름순)와 _fps.txt(초당 장 수)
        private static async UniTask LoadClips(AssetManager assets, FxPlayer player)
        {
            foreach (var clipName in GetCardClipNames())
            {
                string folder = $"{AssetPathFxClips}{clipName}/";
                var sprites = await assets.LoadAllAsync<Sprite>(folder);
                if (sprites.Count == 0) continue;
                float fps = FxClipDefaultFps;
                var fpsText = await assets.LoadAssetAsync<TextAsset>(folder + AssetNameFxClipFps, false);
                if (fpsText != null && float.TryParse(fpsText.text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) && parsed > 0f)
                    fps = parsed;
                player.clips.Add(new FxPlayer.Clip { name = clipName, frames = sprites.ToArray(), fps = fps });
            }
        }

        //카드의 그림 트랙이 쓰는 이름들
        private static HashSet<string> GetCardClipNames()
        {
            var names = new HashSet<string>();
            foreach (var card in FxCards.All.Values)
            foreach (var track in card.tracks)
                if (track != null && !string.IsNullOrEmpty(track.anim)) names.Add(track.anim);
            return names;
        }
        #endregion

        #region Editor
#if UNITY_EDITOR
        //Fx/Clips에 없는 그림 트랙은 킷이 내보낸 캐릭터 그림 폴더에서 찾아 묶는다. 빌드에는 들어가지 않으므로 빌드에서 쓸 그림은 Fx/Clips로 옮긴다
        private static void LoadEditorClips(FxPlayer player)
        {
            foreach (var clipName in GetCardClipNames())
            {
                if (player.clips.Exists(clip => clip.name == clipName)) continue;
                string folder = EditorSpriteFolder + clipName;
                if (!UnityEditor.AssetDatabase.IsValidFolder(folder)) continue;
                var paths = new List<string>();
                foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:Sprite", new[] { folder }))
                    paths.Add(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                paths.Sort(System.StringComparer.Ordinal);
                var frames = new List<Sprite>();
                foreach (var path in paths)
                {
                    var sprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(path);
                    if (sprite != null) frames.Add(sprite);
                }
                if (frames.Count == 0) continue;
                player.clips.Add(new FxPlayer.Clip { name = clipName, frames = frames.ToArray(), fps = FxClipDefaultFps });
            }
        }
#endif
        #endregion
    }
}
