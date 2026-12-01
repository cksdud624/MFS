#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kit.Tool
{
    /// <summary>
    /// 프리팹 등록부: 다른 프로젝트에서 가져온 3D · 파티클 프리팹을 이름으로 쓰게 한다.
    /// 만들기: Project 창의 아무 폴더(예: Assets/.Kit)에서 오른쪽 클릭 ▸ Create ▸ Kit ▸ 프리팹 등록부 → 목록에 프리팹을 끌어다 넣기(원래 폴더에서 옮기지 않아도 됨).
    /// 또는 프리팹을 AddressableAssets/Fx/Prefabs 폴더에 넣어도 자동으로 등록된다. 이름이 비면 프리팹 파일 이름.
    /// </summary>
    [CreateAssetMenu(menuName = "Kit/프리팹 등록부", fileName = "KitPrefabs")]
    public sealed class PrefabLib : ScriptableObject
    {
        #region Types
        [Serializable]
        public sealed class Entry
        {
            public string Name;
            public GameObject Prefab;
        }
        #endregion

        #region Fields
        public List<Entry> Entries = new();

        private static Dictionary<string, GameObject> _map;
        public static int Version { get; private set; }

        /// <summary>등록된 프리팹(이름 → 프리팹). 처음 부를 때 등록부와 연출 프리팹 폴더에서 모은다.</summary>
        public static IReadOnlyDictionary<string, GameObject> All
        {
            get
            {
                if (_map == null) Refresh();
                return _map;
            }
        }
        #endregion

        #region Public
        /// <summary>등록부와 연출 프리팹 폴더(AddressableAssets/Fx/Prefabs)를 다시 읽는다(작업실 ‘다시 읽기’).</summary>
        public static void Refresh()
        {
            _map = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var libs = new List<PrefabLib>();
                //프로젝트 어디에 둔 등록부든 찾는다 (킷은 에디터 전용이라 AssetDatabase로 읽는다)
                foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:PrefabLib"))
                {
                    var l = UnityEditor.AssetDatabase.LoadAssetAtPath<PrefabLib>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                    if (l != null && !libs.Contains(l)) libs.Add(l);
                }
                foreach (var lib in libs)
                    foreach (var e in lib.Entries)
                    {
                        if (e == null || e.Prefab == null) continue;
                        string n = string.IsNullOrWhiteSpace(e.Name) ? e.Prefab.name : e.Name.Trim();
                        if (!_map.ContainsKey(n)) _map[n] = e.Prefab;
                    }
                foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:Prefab", new[] { Common.GameDefine.AssetPathFxPrefabs.TrimEnd('/') }))
                {
                    var go = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                    if (go != null && !_map.ContainsKey(go.name)) _map[go.name] = go;
                }
            }
            catch (Exception ex) { Debug.LogWarning("[킷] 프리팹 등록부를 읽지 못했습니다: " + ex.Message); }
            Version++;
        }

        public static GameObject Get(string name) => string.IsNullOrEmpty(name) ? null : All.TryGetValue(name, out var g) ? g : null;
        #endregion
    }
}
#endif
