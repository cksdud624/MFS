using System.Collections.Generic;
using InGame.Fx;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component
{
    /// <summary>
    /// 레이어 프리팹 따라가기. 그림을 보여 주는 SpriteRenderer(본체)와 같은 오브젝트에 붙는다. 캐릭터는 ObjectBase가, 압축 패턴 그림은 BossHiResSweep이 붙인다.
    /// 프레임 끝마다 본체가 지금 보여 주는 그림으로 레이어 프리팹(SpriteLayerSet)을 찾아 본체 밑에 띄우고, 같은 컷의 레이어 그림을 보여 준다.
    /// 동작이 바뀌거나 끊겨도(대시, 카운터), 좌우, 크기, 재생 속도가 바뀌어도 본체 그림만 보고 고르므로 그대로 맞는다. 찾을 곳이 없으면 아무것도 하지 않는다
    /// </summary>
    //애니메이션과 AnimationPlayer.LateUpdate(공중 몸통 프레임 고르기)가 그림을 정한 뒤에 본다
    [DefaultExecutionOrder(10000)]
    public sealed class SpriteLayerFollower : MonoBehaviour
    {
        #region Fields
        //다음에 붙는 본체에 줄 정렬 숫자 칸 번호
        private static int _nextBand;

        //따라갈 본체
        private SpriteRenderer _body;
        //이 본체의 정렬 숫자 칸. 같은 이펙트 레이어에서 두 캐릭터의 레이어가 같은 숫자로 겹쳐 깜빡이지 않게 띄운다
        private int _band;
        //프리팹마다 띄운 복제
        private readonly Dictionary<SpriteLayerSet, SpriteLayerSet> _instances = new();
        //없어진 프리팹(작업 도구가 바꾼 미리보기 틀)을 치울 때 쓰는 목록
        private readonly List<SpriteLayerSet> _gone = new();
        //지금 보이는 복제
        private SpriteLayerSet _active;
        #endregion

        #region Init
        public void Init()
        {
            if (!TryGetComponent(out _body)) Debug.LogError($"{name} has no SpriteRenderer to follow.");
            _band = _nextBand++ % SpriteLayerBandCount * SpriteLayerBandStep;
        }
        #endregion

        #region LifeCycle
        private void LateUpdate()
        {
            if (_body == null) return;
            if (!SpriteLayerLoader.HasAny)
            {
                SetActive(null);
                return;
            }
            RemoveGone();

            SpriteLayerLoader.TryFind(_body.sprite, out var prefab, out var entry);
            SpriteLayerSet instance = null;
            if (prefab != null && (!_instances.TryGetValue(prefab, out instance) || instance == null))
            {
                instance = Instantiate(prefab, _body.transform, false);
                instance.name = prefab.name;
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = Quaternion.identity;
                instance.transform.localScale = Vector3.one;
                _instances[prefab] = instance;
            }
            SetActive(instance);
            if (instance != null) Apply(instance, entry);
        }
        #endregion

        #region Private
        private void SetActive(SpriteLayerSet instance)
        {
            if (_active != null && _active != instance) _active.gameObject.SetActive(false);
            _active = instance;
            if (instance != null && !instance.gameObject.activeSelf) instance.gameObject.SetActive(true);
        }

        //작업 도구가 미리보기 틀을 바꾸면 예전 틀이 사라진다. 그 복제를 치운다
        private void RemoveGone()
        {
            if (_instances.Count == 0) return;
            _gone.Clear();
            foreach (var pair in _instances)
                if (pair.Key == null) _gone.Add(pair.Key);
            for (int i = 0; i < _gone.Count; i++)
            {
                if (_instances.TryGetValue(_gone[i], out var instance) && instance != null)
                {
                    if (_active == instance) _active = null;
                    Destroy(instance.gameObject);
                }
                _instances.Remove(_gone[i]);
            }
        }

        private void Apply(SpriteLayerSet instance, SpriteLayerSet.Entry entry)
        {
            bool shown = _body.enabled;
            for (int i = 0; i < instance.Layers.Count; i++)
            {
                var layer = instance.Layers[i];
                var renderer = layer?.Renderer;
                if (renderer == null) continue;
                var sprite = entry?.Layers != null && i < entry.Layers.Length ? entry.Layers[i] : null;
                if (renderer.sprite != sprite) renderer.sprite = sprite;
                renderer.enabled = shown && sprite != null;
                renderer.flipX = _body.flipX;
                renderer.flipY = _body.flipY;
                int effectLayer = EffectSortingLayer(layer.DrawOn);
                if (effectLayer != int.MinValue)
                {
                    //이펙트 레이어는 씬 조명을 받지 않으므로 자체 조명을 띄운다. 본체마다 숫자 칸을 띄워 다른 캐릭터 것과 겹쳐도 순서가 일정하다
                    SpriteLayerLoader.EnsureOwnLight();
                    renderer.sortingLayerID = effectLayer;
                    renderer.sortingOrder = _body.sortingOrder + _band + layer.SortOffset;
                }
                else
                {
                    renderer.sortingLayerID = _body.sortingLayerID;
                    renderer.sortingOrder = _body.sortingOrder + layer.SortOffset;
                }
                if (layer.FollowColor) renderer.color = _body.color;
            }
        }

        //그릴 곳 → 정렬 레이어 번호. Body이거나 프로젝트 설정에 없는 레이어면 int.MinValue(본체와 같은 곳에 그린다)
        private static int EffectSortingLayer(SpriteLayerSet.Depth depth)
        {
            int index = (int)depth - 1;
            if (index < 0 || index >= SortingLayerEffects.Length) return int.MinValue;
            int id = SortingLayer.NameToID(SortingLayerEffects[index]);
            return SortingLayer.IsValid(id) ? id : int.MinValue;
        }
        #endregion
    }
}
