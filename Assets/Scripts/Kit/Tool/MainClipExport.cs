#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Kit.Tool
{
    /// <summary>
    /// 킷 도트를 메인(MFS) 애니메이션 형식으로 내보낸다. 메인 AnimationPlayer 를 고치지 않고, 메인이 읽는 그대로 만들어 준다.
    ///  · 스프라이트: Assets/Art/Sprite/Character/(그림 이름)/(그림 이름)_00.png … — 도트 그대로(Point · 무압축), 발밑 가운데 기준(킷과 같다)
    ///  · 클립: Assets/AddressableAssets/Animation/(오브젝트 번호)/(Idle · Move · Jump · Fly · Attack1 … · Damage · Death).anim
    ///    — 메인이 찾는 이름(GameDefine.AnimationType + 공격 번호)으로 만든다. 컷마다 다른 길이(ms)를 키 시각으로 그대로 담고,
    ///      마지막 컷 길이도 남게 끝 시각에 마지막 그림을 한 번 더 찍는다(메인은 클립 길이로 ‘모션 끝’ 을 안다).
    ///    — 이미 있는 클립은 그 파일을 고쳐 쓴다(GUID · Addressables 주소 유지). 고치기 전에 킷 백업 폴더/메인클립 에 남긴다.
    ///  · 메인 슬롯이 없는 킷 그림(카운터 · 대쉬 · 착지 …)은 Animation/(번호)/Kit/ 에 같은 형식으로 둔다(나중에 메인이 쓸 때를 위한 것이다).
    /// 크기: 메인 1칸 = 킷 1U ÷ KitUnitScale(전투 거리 환산과 같다) → 메인 PPU = 킷 1U px × KitUnitScale.
    /// </summary>
    public static class MainClipExport
    {
        #region Fields
        //스프라이트 PNG 를 내보내는 폴더
        public const string SpriteRoot = "Assets/Art/Sprite/Character";
        //메인이 클립을 읽는 폴더. 그 아래 (오브젝트 번호)/(클립 이름).anim 으로 둔다
        public const string AnimRoot = "Assets/AddressableAssets/Animation";
        //클립의 초당 샘플 수. 컷 시각을 이 칸에 맞춘다
        public const float SampleRate = 60f;
        //킷 그림 hero-* 를 받는 메인 오브젝트(플레이어) 번호
        private const long ObjectIdHero = 1001;
        //킷 그림 foe-* 를 받는 메인 오브젝트(결투자) 번호
        private const long ObjectIdFoe = 1004;
        //컷 길이가 적혀 있지 않을 때 쓰는 길이(ms)
        private const float DefaultCutMs = 100f;
        //킷 1U를 메인 단위로 바꾸는 배율 (예전 킷 결투 코드의 FightUnit.S. 메인 GameDefine.KitFxUnitScale의 역수).
        //킷 결투 코드를 지우며 값만 남겼다
        private const float KitUnitScale = 0.64f / 3f;

        /// <summary>메인 클립 칸 ← 킷 그림(앞에 있는 것부터 찾는다).</summary>
        private static readonly (long id, string clip, string[] keys)[] Slots =
        {
            (ObjectIdHero, "Idle", new[] { "hero-idle" }), (ObjectIdHero, "Move", new[] { "hero-run" }), (ObjectIdHero, "Jump", new[] { "hero-jump" }),
            (ObjectIdHero, "Fly", new[] { "hero-air" }), (ObjectIdHero, "Attack1", new[] { "hero-attack1", "hero-attack" }),
            (ObjectIdHero, "Attack2", new[] { "hero-attack2" }), (ObjectIdHero, "Attack3", new[] { "hero-attack3" }),
            (ObjectIdHero, "Damage", new[] { "hero-hurt" }), (ObjectIdHero, "Death", new[] { "hero-down" }),
            (ObjectIdHero, "Fall", new[] { "hero-fall" }), (ObjectIdHero, "DoubleJump", new[] { "hero-doublejump" }), (ObjectIdHero, "Land", new[] { "hero-land" }),
            (ObjectIdHero, "Dash", new[] { "hero-dash" }), (ObjectIdHero, "Counter", new[] { "hero-counter" }), (ObjectIdHero, "CounterCrash", new[] { "hero-counter-crash" }),
            (ObjectIdHero, "Attack4", new[] { "hero-counter-hit" }),
            (ObjectIdHero, "Ready", new[] { "hero-ready" }), (ObjectIdHero, "ReadyEnd", new[] { "hero-ready-end" }), (ObjectIdHero, "IdleLong", new[] { "hero-idle-long" }),
            (ObjectIdHero, "ReadyAttack1", new[] { "hero-ready-attack1" }), (ObjectIdHero, "ReadyAttack2", new[] { "hero-ready-attack2" }), (ObjectIdHero, "ReadyAttack3", new[] { "hero-ready-attack3" }),
            (ObjectIdHero, "MoveStart", new[] { "hero-start" }), (ObjectIdHero, "MoveStop", new[] { "hero-stop" }),
            (ObjectIdFoe, "Counter", new[] { "foe-windup" }),
            (ObjectIdFoe, "Idle", new[] { "foe-idle" }), (ObjectIdFoe, "Move", new[] { "foe-walk" }), (ObjectIdFoe, "Jump", new[] { "foe-jump" }),
            (ObjectIdFoe, "Fly", new[] { "foe-air" }), (ObjectIdFoe, "Attack1", new[] { "foe-attack1", "foe-attack" }),
            (ObjectIdFoe, "Attack2", new[] { "foe-attack2", "foe-attack" }), (ObjectIdFoe, "Attack3", new[] { "foe-attack3", "foe-charge", "foe-attack" }),
            (ObjectIdFoe, "Damage", new[] { "foe-stun", "foe-hurt" }), (ObjectIdFoe, "Death", new[] { "foe-ko" }),
        };

        /// <summary>메인 PPU(메인 1칸 = 몇 px).</summary>
        public static float MainPpu => Mathf.Max(1f, KitSpriteSettings.Ppu * KitUnitScale);
        #endregion

        #region Public
        /// <summary>킷 그림을 스프라이트와 메인 클립으로 내보낸다. 결과를 알리는 글을 돌려준다.</summary>
        public static string Export()
        {
            var anims = ArtLib.AllAnims.Where(a => a != null && !string.IsNullOrEmpty(a.Key) && a.Frames != null && a.Frames.Length > 0)
                .GroupBy(a => a.Key).ToDictionary(g => g.Key, g => g.Last());
            if (anims.Count == 0) return "내보낼 그림이 없어요(그림 폴더가 비었거나 아직 읽는 중).";

            //1) 쓸 그림을 고른다: 메인 칸에 들어갈 것 + 칸 없는 hero- · foe- 그림
            var jobs = new List<(ArtLib.Anim a, string clipPath)>();
            var used = new HashSet<string>();
            foreach (var (id, clip, keys) in Slots)
            {
                var a = keys.Select(k => anims.TryGetValue(k, out var x) ? x : null).FirstOrDefault(x => x != null);
                if (a == null) continue;
                jobs.Add((a, $"{AnimRoot}/{id}/{clip}.anim"));
                used.Add(a.Key);
            }
            foreach (var a in anims.Values)
            {
                if (used.Contains(a.Key)) continue;
                long id = a.Key.StartsWith("hero-") ? ObjectIdHero : a.Key.StartsWith("foe-") ? ObjectIdFoe : 0;
                if (id == 0) continue;
                jobs.Add((a, $"{AnimRoot}/{id}/Kit/{Safe(a.Key)}.anim"));
            }
            if (jobs.Count == 0) return "메인 칸에 맞는 그림(hero- · foe-)이 없어요.";

            //1-2) 레이어 프리팹: ‘프리팹’ 레이어가 있는 그림은 본체 / 레이어로 나눈다 (모든 그림 공통 — KitLayerExport) (2026/12/02 레이어 프리팹 이식)
            var splits = new Dictionary<string, KitLayerExport.Split>();
            var notes = new List<string>();
            foreach (var a in jobs.Select(j => j.a).Distinct())
            {
                KitLayerExport.Split split;
                try { split = KitLayerExport.SplitLayers(a.Key); }
                catch (Exception e) { notes.Add($"{a.Key}: 레이어를 나누지 못함({e.Message})"); continue; }
                if (split == null) continue;
                if (split.Body.Count != a.Frames.Length) { notes.Add($"{a.Key}: 컷 수가 맞지 않아 레이어를 나누지 않음(저장 직후면 잠시 뒤 다시)"); continue; }
                splits[a.Key] = split;
            }

            //2) 스프라이트를 쓴다. 같은 파일에 덮어써서 GUID 를 유지한다
            var pngs = new Dictionary<string, List<string>>();
            var cutsOf = new Dictionary<string, List<int>>();
            foreach (var a in jobs.Select(j => j.a).Distinct())
            {
                string dir = $"{SpriteRoot}/{Safe(a.Key)}";
                Directory.CreateDirectory(Full(dir));
                var list = new List<string>();
                var cuts = new List<int>();
                splits.TryGetValue(a.Key, out var split);
                for (int i = 0; i < a.Frames.Length; i++)
                {
                    //프리팹 레이어를 뺀 본체만 쓴다
                    var png = split != null ? KitLayerExport.PngTopDown(split.Body[i], split.W, split.H) : KitPng.Png(a.Frames[i]);
                    if (png == null) continue;
                    string p = $"{dir}/{Safe(a.Key)}_{i:00}.png";
                    File.WriteAllBytes(Full(p), png);
                    list.Add(p);
                    cuts.Add(i);
                }
                pngs[a.Key] = list;
                cutsOf[a.Key] = cuts;
            }
            AssetDatabase.Refresh();
            float ppu = MainPpu;
            foreach (var a in jobs.Select(j => j.a).Distinct())
                foreach (var p in pngs[a.Key])
                {
                    if (!(AssetImporter.GetAtPath(p) is TextureImporter ti)) continue;
                    ti.textureType = TextureImporterType.Sprite;
                    ti.spriteImportMode = SpriteImportMode.Single;
                    ti.spritePixelsPerUnit = ppu;
                    ti.filterMode = FilterMode.Point;
                    ti.textureCompression = TextureImporterCompression.Uncompressed;
                    ti.mipmapEnabled = false;
                    ti.alphaIsTransparency = true;
                    var st = new TextureImporterSettings();
                    ti.ReadTextureSettings(st);
                    float fv = a.H > 0 ? a.Foot / (float)a.H : 0;
                    if (a.Center) st.spriteAlignment = (int)SpriteAlignment.Center;
                    else if (fv > 0) { st.spriteAlignment = (int)SpriteAlignment.Custom; st.spritePivot = new Vector2(0.5f, fv); }
                    else st.spriteAlignment = (int)SpriteAlignment.BottomCenter;      //메인과 같은 발밑 가운데 기준이다
                    st.spriteMeshType = SpriteMeshType.FullRect;
                    ti.SetTextureSettings(st);
                    ti.SaveAndReimport();
                }

            //3) 클립을 만들거나 고친다
            int made = 0, updated = 0;
            string backup = Path.Combine(KitBackup.Dir, "메인클립");
            foreach (var (a, clipPath) in jobs)
            {
                var sprites = pngs[a.Key].Select(p => AssetDatabase.LoadAssetAtPath<Sprite>(p)).ToArray();
                if (sprites.Length == 0 || sprites.Any(s => s == null)) continue;
                Directory.CreateDirectory(Full(Path.GetDirectoryName(clipPath)));
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
                bool isNew = clip == null;
                if (!isNew)
                {
                    try
                    {
                        Directory.CreateDirectory(backup);
                        File.Copy(Full(clipPath), Path.Combine(backup, clipPath.Replace('/', '_') + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss")), true);
                    }
                    catch (Exception e) { Debug.LogWarning("[모리 킷] 메인 클립 백업 실패: " + e.Message); }
                }
                else clip = new AnimationClip();
                //공중 몸통(Fly)은 메인에서 세로 속도로 프레임을 고르므로 컷 길이를 0.1초로 고르게 둔다 (GameDefine.FlyFrameStep)
                bool flyBody = clipPath.EndsWith("/Fly.anim");
                //도약 · 착지 · 쓰러짐은 메인에서 끝나야 다음 모션으로 넘어가므로 반복하지 않는 클립으로 만든다 (킷은 코드가 한 번만 재생한다)
                string slot = Path.GetFileNameWithoutExtension(clipPath);
                bool once = a.Once || slot == "Jump" || slot == "DoubleJump" || slot == "Land" || slot == "Death"
                    || slot == "Counter" || slot == "CounterCrash" || slot == "Attack4" || slot == "ReadyEnd" || slot == "IdleLong"
                    || slot.StartsWith("ReadyAttack") || slot == "MoveStart" || slot == "MoveStop";
                Fill(clip, sprites, flyBody ? null : a.Ms, once);
                if (isNew) { AssetDatabase.CreateAsset(clip, clipPath); made++; }
                else { EditorUtility.SetDirty(clip); updated++; }
            }
            AssetDatabase.SaveAssets();

            //4) 레이어 프리팹 (본체 PNG 를 가져온 뒤 — 같은 가져오기 설정으로 맞춘다. 프리팹 레이어가 없어진 그림은 컷 목록을 비운다)
            foreach (var a in jobs.Select(j => j.a).Distinct())
            {
                splits.TryGetValue(a.Key, out var split);
                try
                {
                    var n = KitLayerExport.Apply(a.Key, split, pngs[a.Key], cutsOf[a.Key]);
                    if (n.Length > 0) notes.Add(n);
                }
                catch (Exception e) { notes.Add($"{a.Key}: 레이어 프리팹 실패({e.Message})"); }
            }
            string layerNote = notes.Count > 0 ? string.Join("\n", notes) + "\n" : "";
            return layerNote + $"메인 클립 새로 {made}개 · 고침 {updated}개(원본은 킷 백업/메인클립) · 스프라이트 → {SpriteRoot} (PPU {ppu:0.##}). 새 클립을 게임에서 쓰려면 Addressables 주소(번호/이름 소문자)가 있어야 해요 — 이미 있던 클립은 그대로 연결돼요.";
        }
        #endregion

        #region Private
        /// <summary>프로젝트 기준 경로(Assets/…)를 디스크의 전체 경로로 바꾼다.</summary>
        private static string Full(string assetPath) => Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", assetPath);

        /// <summary>파일 이름에 쓸 수 없는 글자와 띄어쓰기를 _ 로 바꾼다.</summary>
        private static string Safe(string s) { foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_'); return s.Replace(' ', '_'); }

        /// <summary>컷마다 다른 길이(ms) 그대로 키를 찍는다. 끝 시각에 마지막 그림을 한 번 더 찍어서 마지막 컷 길이를 유지한다.</summary>
        private static void Fill(AnimationClip clip, Sprite[] sprites, float[] ms, bool once)
        {
            clip.frameRate = SampleRate;
            float step = 1f / SampleRate, t = 0f, prev = -1f;
            var keys = new List<ObjectReferenceKeyframe>();
            for (int i = 0; i < sprites.Length; i++)
            {
                //60분의 1초 칸에 맞추되 앞 컷과 겹치지 않게 한다
                float at = Mathf.Max(prev + step, Mathf.Round(t * SampleRate) / SampleRate);
                if (i == 0) at = 0f;
                keys.Add(new ObjectReferenceKeyframe { time = at, value = sprites[i] });
                prev = at;
                float d = ms != null && i < ms.Length ? ms[i] : DefaultCutMs;
                t += Mathf.Max(1f, d) / 1000f;
            }
            float end = Mathf.Max(prev + step, Mathf.Round(t * SampleRate) / SampleRate);
            keys.Add(new ObjectReferenceKeyframe { time = end, value = sprites[sprites.Length - 1] });
            var binding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
            AnimationUtility.SetObjectReferenceCurve(clip, binding, keys.ToArray());
            var st = AnimationUtility.GetAnimationClipSettings(clip);
            st.loopTime = !once;
            AnimationUtility.SetAnimationClipSettings(clip, st);
        }
        #endregion
    }
}
#endif
