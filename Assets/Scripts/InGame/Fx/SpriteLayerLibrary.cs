using System.Collections.Generic;
using Common;
using Cysharp.Threading.Tasks;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Fx
{
    /// <summary>
    /// 레이어 프리팹(SpriteLayerSet) 사전. Fx/Layers/의 프리팹을 Addressables로 읽어 '본체 그림 → 레이어 그림'을 찾게 한다.
    /// GameController가 만들어 오브젝트보다 먼저 Init하고 BattleContext에 넣는다(SetFx). 씬이 내려갈 때 Dispose한다.
    /// 프리팹은 폴더째 읽으므로 목록 에셋이 없다. 폴더에 넣으면 그대로 쓰인다.
    /// 이펙트 정렬 레이어를 쓰는 레이어가 처음 보이면 그 레이어들만 비추는 조명(Fx/OwnLight.prefab)을 한 번 띄운다
    /// </summary>
    public sealed class SpriteLayerLibrary
    {
        #region Fields
        //본체 그림 → 그 그림이 든 레이어 프리팹과 그 컷
        private readonly Dictionary<Sprite, (SpriteLayerSet set, SpriteLayerSet.Entry entry)> _entries = new();
        //이펙트 정렬 레이어 조명의 프리팹과 씬에 띄운 것
        private GameObject _ownLightPrefab;
        private GameObject _ownLight;
        //다음에 붙는 본체에 줄 정렬 숫자 칸 번호
        private int _nextBand;

        /// <summary>찾아볼 레이어가 있는지. 없으면 SpriteLayerFollower가 아무것도 하지 않는다</summary>
        public bool HasAny
        {
            get
            {
#if UNITY_EDITOR
                if (ToolLayers != null) return true;
#endif
                return _entries.Count > 0;
            }
        }
        #endregion

        #region Init
        /// <summary>Fx/Layers/의 프리팹과 이펙트 정렬 레이어 조명을 읽는다. 에셋은 Fx 폴더째 놓으므로 FxPlayerLoader.Release가 같이 놓는다</summary>
        public async UniTask Init(AssetManager assets)
        {
            foreach (var prefab in await assets.LoadAllAsync<GameObject>(AssetPathFxLayers))
            {
                if (prefab == null || !prefab.TryGetComponent(out SpriteLayerSet set)) continue;
                foreach (var entry in set.Entries)
                    if (entry != null && entry.Body != null) _entries[entry.Body] = (set, entry);
            }
            //조명은 없어도 된다. 없으면 이펙트 정렬 레이어는 레이어 프리팹 안의 조명만 받는다
            _ownLightPrefab = await assets.LoadAssetAsync<GameObject>(AssetPathFxOwnLight, false);
        }
        #endregion

        #region Public
        /// <summary>사전과 띄운 조명을 거둔다. Fx 에셋을 놓기 전에 부른다</summary>
        public void Dispose()
        {
            _entries.Clear();
            if (_ownLight != null) UnityEngine.Object.Destroy(_ownLight);
            _ownLight = null;
            _ownLightPrefab = null;
        }

        /// <summary>본체 그림의 레이어 프리팹과 컷을 찾는다. 에디터에서는 작업 도구가 넣은 것을 먼저 본다</summary>
        public bool TryFind(Sprite body, out SpriteLayerSet set, out SpriteLayerSet.Entry entry)
        {
            set = null;
            entry = null;
            if (body == null) return false;
#if UNITY_EDITOR
            if (ToolLayers != null && ToolLayers(body, out set, out entry) && set != null) return true;
#endif
            if (!_entries.TryGetValue(body, out var found)) return false;

            set = found.set;
            entry = found.entry;
            return set != null;
        }

        /// <summary>
        /// 본체 하나에 정렬 숫자 칸을 하나 내준다. 같은 이펙트 정렬 레이어에서 두 본체의 레이어가 같은 숫자로 겹쳐 깜빡이지 않게 본체마다 띄운다.
        /// 칸이 다 차면 처음으로 돌아간다
        /// </summary>
        public int AllocateBand() => _nextBand++ % SpriteLayerBandCount * SpriteLayerBandStep;

        /// <summary>이펙트 정렬 레이어 조명을 한 번만 띄운다. 프리팹이 없으면 아무것도 하지 않는다</summary>
        public void EnsureOwnLight()
        {
            if (_ownLight != null || _ownLightPrefab == null) return;

            _ownLight = UnityEngine.Object.Instantiate(_ownLightPrefab);
            _ownLight.name = _ownLightPrefab.name;
        }
        #endregion

        #region Editor
#if UNITY_EDITOR
        /// <summary>작업 도구가 그리는 중인 그림의 레이어를 먼저 내준다(내보내기 전 미리보기). 찾으면 true</summary>
        public delegate bool ToolLookup(Sprite body, out SpriteLayerSet set, out SpriteLayerSet.Entry entry);

        //작업 오버레이(KitLayerLink)가 켜질 때 넣고 꺼질 때 비운다. 전투보다 먼저 켜지고 씬을 넘어도 남는 도구가 넣으므로 static이다.
        //아무도 넣지 않으면 읽어 둔 프리팹만 쓴다
        public static ToolLookup ToolLayers;
#endif
        #endregion
    }
}
