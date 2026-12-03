#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using InGame.Fx;
using UnityEditor;
using UnityEngine;

namespace Kit.Tool
{
    /// <summary>
    /// 작업실 미리보기에 레이어 프리팹을 보여준다.
    /// 작업실이 떠 있는 동안 게임(미리보기 칸, F4)은 내보낸 그림 대신 작업실 그림을 바로 쓴다(압축 패턴, 연출 카드의 캐릭터 그림).
    /// 그 그림은 레이어를 다 합친 한 장이라서, 같은 그림의 PSD를 ‘게임에 넣기’와 똑같이 나눈다(KitLayerExport.SplitLayers).
    /// 본체 그림(프리팹 레이어를 뺀 것)은 돌려주고, 프리팹 레이어는 미리보기 표에 올린다.
    /// 게임의 SpriteLayerLibrary.ToolLayers 통로(작업 오버레이의 KitLayerLink가 잇는다)가 이 표를 먼저 본다.
    /// 레이어별 머티리얼, 색, 로컬 라이트는 내보낸 레이어 프리팹(AddressableAssets/Fx/Layers/(그림 이름))이 있으면 그것을 본떠 쓴다.
    /// PSD가 저장될 때(자동 저장 포함) 다시 나누므로, 그리는 중의 획은 저장된 뒤에 레이어에 반영된다.
    /// </summary>
    public static class KitLayerLive
    {
        #region Types
        //그림(키) 하나를 나눈 결과
        private sealed class Entry
        {
            //나눈 PSD 파일 경로
            public string File;
            //나눌 때의 파일 수정 시각
            public DateTime Time;
            //본체 스프라이트의 기준점
            public Vector2 Pivot;
            //본체 스프라이트의 Pixels Per Unit
            public float Ppu;
            //다음에 파일이 바뀌었는지 볼 시각 (unscaledTime)
            public float NextCheck;
            //[컷] 본체 그림
            public Sprite[] Body;
            //미리보기 표(Live)에 올린 본체 그림. 거둘 때 표에서 뺀다
            public readonly List<Sprite> Bodies = new();
            //이 결과가 만든 텍스처, 스프라이트, 틀. 거둘 때 지운다
            public readonly List<UnityEngine.Object> Owned = new();
        }
        #endregion

        #region Fields
        //PSD를 다시 나눌지 보는 간격(초)
        private const float CheckInterval = 0.5f;
        //그림(키)마다 나눈 결과
        private static readonly Dictionary<string, Entry> Cache = new();
        //본체 그림마다 미리보기 틀과 그 컷 (게임이 ToolLayers로 찾는다)
        private static readonly Dictionary<Sprite, (SpriteLayerSet set, SpriteLayerSet.Entry entry)> Live = new();
        #endregion

        #region Public
        /// <summary>게임의 SpriteLayerLibrary.ToolLayers에 넣는 찾기다. 미리보기 표에 있으면 true를 돌려준다.</summary>
        public static bool TryFind(Sprite body, out SpriteLayerSet set, out SpriteLayerSet.Entry entry)
        {
            set = null;
            entry = null;
            if (body == null || !Live.TryGetValue(body, out var hit) || hit.set == null) return false;
            set = hit.set;
            entry = hit.entry;
            return true;
        }

        /// <summary>그림(키)의 컷마다 본체 그림이다. 프리팹 레이어가 없거나 나눌 수 없으면 null이고, 그때는 예전처럼 합친 그림을 쓰면 된다.</summary>
        public static Sprite[] BodySprites(string key, Vector2 pivot, float ppu)
        {
            if (!Application.isPlaying || string.IsNullOrEmpty(key)) return null;
            Cache.TryGetValue(key, out var e);
            if (e != null && Time.unscaledTime < e.NextCheck && e.Pivot == pivot && Mathf.Approximately(e.Ppu, ppu)) return e.Body;

            var file = ArtLib.Files().Where(f => f.key == key && !f.sheet).Select(f => f.path).FirstOrDefault();
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) { Drop(key); return null; }
            var time = File.GetLastWriteTimeUtc(file);
            if (e != null && e.File == file && e.Time == time && e.Pivot == pivot && Mathf.Approximately(e.Ppu, ppu))
            {
                e.NextCheck = Time.unscaledTime + CheckInterval;
                return e.Body;
            }

            Drop(key);
            e = new Entry { File = file, Time = time, Pivot = pivot, Ppu = ppu, NextCheck = Time.unscaledTime + CheckInterval };
            Cache[key] = e;
            KitLayerExport.Split split;
            try { split = KitLayerExport.SplitLayers(key); }
            catch (Exception ex) { Debug.LogWarning($"[킷] 미리보기 레이어를 나누지 못함({key}): {ex.Message}"); split = null; }
            if (split == null) return null;

            //위에서 아래로 쌓인 RGBA로 이 결과가 소유하는 스프라이트를 만든다
            Sprite Make(byte[] rgba, string name)
            {
                if (rgba == null) return null;
                var flip = new byte[rgba.Length];
                int row = split.W * 4;
                for (int y = 0; y < split.H; y++) Buffer.BlockCopy(rgba, y * row, flip, (split.H - 1 - y) * row, row);
                var t = new Texture2D(split.W, split.H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = name, hideFlags = HideFlags.DontSave };
                t.SetPixelData(flip, 0);
                t.Apply(false, true);
                var s = Sprite.Create(t, new Rect(0, 0, split.W, split.H), pivot, ppu, 0, SpriteMeshType.FullRect);
                s.name = name;
                s.hideFlags = HideFlags.DontSave;
                e.Owned.Add(t);
                e.Owned.Add(s);
                return s;
            }

            int cuts = split.Body.Count;
            e.Body = new Sprite[cuts];
            var template = BuildTemplate(key, split);
            e.Owned.Add(template.gameObject);
            for (int c = 0; c < cuts; c++)
            {
                e.Body[c] = Make(split.Body[c], $"kit live {key} {c:00}");
                var row = new Sprite[split.Names.Count];
                for (int li = 0; li < split.Names.Count; li++) row[li] = Make(split.Layers[li][c], $"kit live {key} {split.Names[li]} {c:00}");
                if (e.Body[c] == null) continue;
                Live[e.Body[c]] = (template, new SpriteLayerSet.Entry { Body = e.Body[c], Layers = row });
                e.Bodies.Add(e.Body[c]);
            }
            return e.Body;
        }
        #endregion

        #region Private
        //미리보기 틀을 만든다. 내보낸 레이어 프리팹이 있으면 머티리얼, 색, 로컬 라이트를 본뜨고, 레이어와 그릴 곳은 지금 PSD를 따른다
        private static SpriteLayerSet BuildTemplate(string key, KitLayerExport.Split split)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<SpriteLayerSet>($"{KitLayerExport.Dir}/{KitLayerExport.SafeName(key)}.prefab");
            var go = prefab != null ? UnityEngine.Object.Instantiate(prefab.gameObject) : new GameObject();
            go.SetActive(false);
            go.name = $"Layers_{key} (미리보기)";
            go.hideFlags = HideFlags.DontSave;
            UnityEngine.Object.DontDestroyOnLoad(go);
            var set = go.GetComponent<SpriteLayerSet>();
            if (set == null) set = go.AddComponent<SpriteLayerSet>();
            set.Key = key;
            var old = set.Layers ?? new List<SpriteLayerSet.Layer>();
            var layers = new List<SpriteLayerSet.Layer>();
            for (int li = 0; li < split.Names.Count; li++)
            {
                string n = split.Names[li];
                var child = go.transform.Find(n);
                if (child == null) { child = new GameObject(n).transform; child.SetParent(go.transform, false); }
                child.gameObject.SetActive(true);
                var renderer = child.GetComponent<SpriteRenderer>();
                if (renderer == null) renderer = child.gameObject.AddComponent<SpriteRenderer>();
                renderer.sprite = null;
                var keep = old.FirstOrDefault(x => x != null && x.Name == n);
                layers.Add(new SpriteLayerSet.Layer { Name = n, Renderer = renderer, SortOffset = split.Order[li], FollowColor = keep?.FollowColor ?? true, DrawOn = split.Depths[li] });
            }
            set.Layers = layers;
            set.Entries = new List<SpriteLayerSet.Entry>();
            return set;
        }

        //그 그림의 미리보기를 거둔다. 틀을 지우면 게임의 SpriteLayerFollower가 그 복제를 치운다
        private static void Drop(string key)
        {
            if (!Cache.TryGetValue(key, out var e)) return;
            foreach (var body in e.Bodies) if (body != null) Live.Remove(body);
            foreach (var o in e.Owned) if (o != null) UnityEngine.Object.Destroy(o);
            Cache.Remove(key);
        }
        #endregion
    }
}
#endif
