using System;
using System.Collections.Generic;
using UnityEngine;

namespace InGame.Fx
{
    /// <summary>
    /// 레이어 프리팹 하나. 킷 작업실 그림 하나(Key = 그림 이름)에서, 본체 그림과 따로 그릴 레이어들(모양, 무기, 도트 이펙트 등)을 든다.
    /// 자식 하나가 레이어 하나(SpriteRenderer)이고, 레이어마다 머티리얼(조명을 받을지)과 게임오브젝트 레이어(볼륨을 받을지)를 프리팹에서 고른다.
    /// 에셋은 Fx/Layers/(그림 이름).prefab이고 킷의 '게임에 넣기'가 만들고 고친다. 다시 내보내도 프리팹에서 고른 머티리얼, 레이어, 색은 남는다.
    /// 캐릭터 동작이든 압축 패턴 그림이든 같은 형식이고, 게임에서는 SpriteLayerFollower가 본체 그림을 보고 띄운다
    /// </summary>
    public sealed class SpriteLayerSet : MonoBehaviour
    {
        #region Types
        /// <summary>
        /// 레이어를 그릴 곳. Body는 본체와 같은 정렬 레이어(씬 조명을 받는다)이고, 나머지는 GameDefine.SortingLayerEffects를 같은 순서로 가리킨다.
        /// 킷이 레이어 이름 끝의 낱말(→Effect_1 등)을 이 이름으로 읽으므로 이름을 바꾸지 않는다
        /// </summary>
        public enum Depth { Body, EffectBack, EffectBack_1, EffectBack_2, Effect, Effect_1, Effect_2 }

        /// <summary>따로 그릴 레이어 하나. 킷이 내보낼 때 채우고, 머티리얼과 색은 프리팹에서 고친다</summary>
        [Serializable]
        public sealed class Layer
        {
            //작업실 레이어 이름 (그릴 곳 낱말을 뺀 것)
            public string Name;
            //이 레이어를 그리는 자식
            public SpriteRenderer Renderer;
            //본체보다 몇 칸 위(+)나 아래(-)에 그릴지. 작업실의 레이어 순서에서 정해진다
            public int SortOffset = 1;
            //본체 색(밝기, 깜빡임, 예고 색)을 따라갈지
            public bool FollowColor = true;
            //어느 정렬 레이어에 그릴지
            [Tooltip("Body는 본체와 같은 곳(씬 조명)이다. Effect 쪽을 고르면 그 정렬 레이어에 그리고 씬 조명 대신 이펙트 조명만 받는다(공격 이펙트와 같이 쓰는 Effect는 씬 조명)")]
            public Depth DrawOn = Depth.Body;
        }

        /// <summary>본체 그림 한 장과 그때 레이어마다 보여줄 그림</summary>
        [Serializable]
        public sealed class Entry
        {
            //본체가 보여주는 그림
            public Sprite Body;
            //레이어마다 보여줄 그림. Layers와 같은 순서이고, 비어 있으면 그 레이어는 숨긴다
            public Sprite[] Layers;
        }
        #endregion

        #region Fields
        //작업실 그림 이름
        public string Key;
        //레이어들 (자식 순서와 같다)
        public List<Layer> Layers = new();
        //본체 그림마다 레이어 그림
        public List<Entry> Entries = new();
        #endregion
    }
}
