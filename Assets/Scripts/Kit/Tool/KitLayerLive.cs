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
    /// 레이어 프리팹 — 작업실 미리보기용 (2026/12/02 이식, 예전 Copy 의 같은 이름 파일).
    /// 작업실이 떠 있는 동안 게임(미리보기 칸 · F4)은 내보낸 그림 대신 작업실 그림을 바로 쓴다(압축 패턴 · 연출 카드의 캐릭터 그림).
    /// 그 그림은 레이어를 다 합친 한 장이라, 여기서 같은 그림의 PSD 를 ‘게임에 넣기’ 와 똑같이 나눠(KitLayerExport.SplitLayers)
    ///  · 본체 그림(프리팹 레이어를 뺀 것)을 돌려주고
    ///  · 프리팹 레이어는 미리보기 표에 올린다. 게임의 SpriteLayerLoader.ToolLayers 통로(작업 오버레이의 KitLayerLink 가 잇는다)가 이 표를 먼저 본다.
    /// 레이어별 머티리얼 · 색 · 로컬 라이트는 내보낸 레이어 프리팹(AddressableAssets/Fx/Layers/(그림 이름))이 있으면 그것을 본떠 쓴다.
    /// PSD 가 저장될 때(자동 저장 포함) 다시 나눈다 — 그리는 중의 획은 저장된 뒤에 레이어에 반영된다.
    /// </summary>
    public static class KitLayerLive
    {
        #region Types
        private sealed class Entry
        {
            public string File;
            public DateTime Time;
            public Vector2 Pivot;
            public float Ppu;
            public float NextCheck;
            public Sprite[] Body;
            public readonly List<Sprite> Bodies = new();
            public readonly List<UnityEngine.Object> Owned = new();
        }
        #endregion

        #region Fields
        //PSD 를 다시 나눌지 보는 간격(초)
        private const float CheckInterval = 0.5f;
        //그림(키)마다 나눈 결과
        private static readonly Dictionary<string, Entry> Cache = new();
        //본체 그림 → 미리보기 틀과 그 컷 (게임이 ToolLayers 로 찾는다)
        private static readonly Dictionary<Sprite, (SpriteLayerSet set, SpriteLayerSet.Entry entry)> Live = new();
        #endregion

        #region Public
        /// <summary>게임의 SpriteLayerLoader.ToolLayers 에 넣는 찾기. 미리보기 표에 있으면 true</summary>
        public static bool TryFind(Sprite body, out SpriteLayerSet set, out SpriteLayerSet.Entry entry)
        {
            set = null;
            entry = null;
            if (body == null || !Live.TryGetValue(body, out var hit) || hit.set == null) return false;
            set = hit.set;
            entry = hit.entry;
            return true;
        }

        /// <summary>
        /// 그림(키)의 컷마다 본체 그림. 프리팹 레이어가 없거나 나눌 수 없으면 null (그때는 예전처럼 합친 그림을 쓰면 된다)
        /// </summary>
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
        //내보낸 레이어 프리팹이 있으면 본떠(머티리얼 · 색 · 로컬 라이트), 레이어 · 그릴 곳은 지금 PSD 대로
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

        //그 그림의 미리보기를 거둔다. 틀을 지우면 게임의 SpriteLayerFollower 가 그 복제를 치운다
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
