using System;
using Cysharp.Threading.Tasks;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using static Common.AssetKeys;
using static Common.GameDefine;
using Object = UnityEngine.Object;

namespace Common
{
    public class AssetManager : MonoBehaviour
    {
        #region Fields
        private readonly Dictionary<string, List<AsyncOperationHandle>> _addressableCache = new ();
        #endregion

        #region Public
        public UniTask<T> LoadAssetAsync<T>(LoadTarget target, string assetName, bool logOnMissing = true) where T : Object
            => LoadAssetAsync<T>(GetAddressableKey(target, assetName), logOnMissing);

        /// <summary>주소(Assets/AddressableAssets/... 전체 경로)로 하나를 읽는다. 없으면 null</summary>
        public async UniTask<T> LoadAssetAsync<T>(string key, bool logOnMissing = true) where T : Object
        {
            var locationHandle = Addressables.LoadResourceLocationsAsync(key, typeof(T));
            var locations = await locationHandle.ToUniTask();
            Addressables.Release(locationHandle);
            if (locations == null || locations.Count == 0)
            {
                if (logOnMissing) Debug.LogError($"{key} not found");
                return null;
            }

            var handle = Addressables.LoadAssetAsync<T>(key);
            T asset = await handle.ToUniTask();
            if (!_addressableCache.ContainsKey(key))
                _addressableCache[key] = new List<AsyncOperationHandle>();
            _addressableCache[key].Add(handle);
            return asset;
        }

        /// <summary>
        /// 그 폴더(주소의 앞부분, 끝은 /) 아래에 있는 T를 모두 읽는다. 하위 폴더도 들어가고, 주소 이름순으로 돌려준다.
        /// Addressables에는 폴더를 한 번에 읽는 기능이 없어서 등록된 주소에서 그 폴더로 시작하는 것을 골라 하나씩 읽는다
        /// </summary>
        public async UniTask<List<T>> LoadAllAsync<T>(string folder) where T : Object
        {
            var keys = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var locator in Addressables.ResourceLocators)
            foreach (var locatorKey in locator.Keys)
            {
                if (locatorKey is not string key || !key.StartsWith(folder, StringComparison.Ordinal)) continue;
                if (locator.Locate(key, typeof(T), out var locations) && locations.Count > 0) keys.Add(key);
            }

            var assets = new List<T>();
            foreach (var key in keys)
            {
                var asset = await LoadAssetAsync<T>(key, false);
                if (asset != null) assets.Add(asset);
            }
            return assets;
        }

        public void ReleaseAsset<T>(LoadTarget target, string assetName) where T : Object => ReleaseAsset(GetAddressableKey(target, assetName));

        /// <summary>그 주소로 읽은 것을 하나 놓는다 (읽은 횟수만큼 놓아야 메모리에서 내려간다)</summary>
        public void ReleaseAsset(string key)
        {
            if (_addressableCache.TryGetValue(key, out var list) && list.Count > 0)
            {
                var handle = list[^1];
                Addressables.Release(handle);
                list.RemoveAt(list.Count - 1);
                if(list.Count == 0)
                    _addressableCache.Remove(key);
            }
            else
                Debug.LogError($"{key} not found to release");
        }
        /// <summary>그 폴더(주소의 앞부분) 아래에서 읽은 것을 모두 놓는다. 씬이 내려갈 때 그 씬이 읽은 묶음을 한 번에 거둔다</summary>
        public void ReleaseFolder(string folder)
        {
            var keys = new List<string>();
            foreach (var key in _addressableCache.Keys)
                if (key.StartsWith(folder, StringComparison.Ordinal)) keys.Add(key);
            foreach (var key in keys)
            {
                foreach (var handle in _addressableCache[key]) Addressables.Release(handle);
                _addressableCache.Remove(key);
            }
        }
        #endregion
    }

    public static class AssetKeys
    {
        public enum LoadTarget
        {
            Effect,
            Animation,
            UI,
            Zone,
        }

        public static string GetAddressableKey(LoadTarget target, string assetName)
        {
            string key;
            switch (target)
            {
                case LoadTarget.Effect:
                    key = AssetPathEffect + assetName + AssetExtensionPrefab;
                    break;
                case LoadTarget.Animation:
                    key = AssetPathAnimation + assetName + AssetExtensionAnimation;
                    break;
                case LoadTarget.UI:
                    key = AssetPathUI + assetName + AssetExtensionPrefab;
                    break;
                case LoadTarget.Zone:
                    key = AssetPathZone + assetName + AssetExtensionPrefab;
                    break;
                default:
                    key = string.Empty;
                    break;
            }

            return key;
        }
    }
}