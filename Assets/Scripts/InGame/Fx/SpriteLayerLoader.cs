using System;
using System.Collections.Generic;
using Common;
using Cysharp.Threading.Tasks;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Fx
{
    /// <summary>
    /// 레이어 프리팹(SpriteLayerSet)을 Addressables로 읽어 ‘본체 그림 → 레이어 그림’ 사전을 만든다. GameController가 전투를 준비할 때 오브젝트가 생기기 전에 한 번 부른다.
    /// 프리팹은 Fx/Layers/ 폴더째 읽으므로 목록 에셋이 없다(폴더에 넣으면 그대로 쓰인다). 같은 Fx 폴더라서 에셋은 FxPlayerLoader.Release가 같이 놓는다.
    /// 이펙트 정렬 레이어를 쓰는 레이어가 처음 나오면 자체 조명(Fx/OwnLight.prefab)을 한 번 띄운다
    /// </summary>
    public static class SpriteLayerLoader
    {
        #region Fields
        //본체 그림 → 그 그림의 레이어 프리팹과 컷
        private static readonly Dictionary<Sprite, (SpriteLayerSet set, SpriteLayerSet.Entry entry)> Map = new();
        //자체 조명 프리팹과 씬에 띄운 것. 씬이 내려가면 같이 사라진다
        private static GameObject _ownLightPrefab;
        private static GameObject _ownLight;

#if UNITY_EDITOR
        /// <summary>
        /// 작업 도구가 그리는 중인 그림의 레이어를 먼저 내 준다(내보내기 전 미리보기). 찾으면 true.
        /// 아무도 넣지 않으면 평소처럼 읽어 둔 프리팹만 쓴다
        /// </summary>
        public delegate bool ToolLookup(Sprite body, out SpriteLayerSet set, out SpriteLayerSet.Entry entry);
        public static ToolLookup ToolLayers;
#endif

        /// <summary>레이어를 찾을 곳이 있는지. 없으면 SpriteLayerFollower가 아무것도 하지 않는다</summary>
        public static bool HasAny
        {
            get
            {
#if UNITY_EDITOR
                if (ToolLayers != null) return true;
#endif
                return Map.Count > 0;
            }
        }
        #endregion

        #region Public
        public static async UniTask Load(AssetManager assets)
        {
            Map.Clear();
            foreach (var prefab in await assets.LoadAllAsync<GameObject>(AssetPathFxLayers))
            {
                if (prefab == null || !prefab.TryGetComponent(out SpriteLayerSet set)) continue;
                foreach (var entry in set.Entries)
                    if (entry != null && entry.Body != null) Map[entry.Body] = (set, entry);
            }
            _ownLightPrefab = await assets.LoadAssetAsync<GameObject>(AssetPathFxOwnLight, false);
        }

        /// <summary>사전과 자체 조명을 거둔다. 에셋은 FxPlayerLoader.Release가 Fx 폴더째 놓는다</summary>
        public static void Release()
        {
            Map.Clear();
            if (_ownLight != null) UnityEngine.Object.Destroy(_ownLight);
            _ownLight = null;
            _ownLightPrefab = null;
        }

        /// <summary>본체 그림의 레이어 프리팹과 컷. 작업 도구가 넣은 것이 먼저다</summary>
        public static bool TryFind(Sprite body, out SpriteLayerSet set, out SpriteLayerSet.Entry entry)
        {
            set = null;
            entry = null;
            if (body == null) return false;
#if UNITY_EDITOR
            if (ToolLayers != null && ToolLayers(body, out set, out entry) && set != null) return true;
#endif
            if (!Map.TryGetValue(body, out var hit)) return false;
            set = hit.set;
            entry = hit.entry;
            return set != null;
        }

        /// <summary>이펙트 정렬 레이어를 쓰는 레이어가 처음 보일 때 자체 조명을 한 번 띄운다 (프리팹이 없으면 아무것도 안 한다)</summary>
        public static void EnsureOwnLight()
        {
            if (_ownLight != null || _ownLightPrefab == null) return;
            _ownLight = UnityEngine.Object.Instantiate(_ownLightPrefab);
            _ownLight.name = _ownLightPrefab.name;
        }
        #endregion
    }
}
