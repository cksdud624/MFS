using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Mori.Client
{
    /// <summary>
    /// 킷 도트 → 메인(MFS) 애니메이션 형식. 메인 AnimationPlayer 를 고치지 않고, 메인이 읽는 그대로 만들어 준다.
    ///  · 스프라이트: Assets/Art/Sprite/MoriKit/(그림 이름)/(그림 이름)_00.png … — 도트 그대로(Point · 무압축), 발밑 가운데 기준(킷과 같음)
    ///  · 클립: Assets/AddressableAssets/Animation/(오브젝트 번호)/(Idle · Move · Jump · Fly · Attack1 … · Damage · Death).anim
    ///    — 메인이 찾는 이름(GameDefine.AnimationType + 공격 번호). 컷마다 다른 길이(ms)를 키 시각으로 그대로 담고,
    ///      마지막 컷 길이도 남게 끝 시각에 마지막 그림을 한 번 더 찍는다(메인은 클립 길이로 ‘모션 끝’ 을 안다).
    ///    — 이미 있는 클립은 그 파일을 고쳐 쓴다(GUID · Addressables 주소 유지). 고치기 전에 킷 백업 폴더/메인클립 에 남긴다.
    ///  · 메인 슬롯이 없는 킷 그림(카운터 · 대쉬 · 착지 …)은 Animation/(번호)/Kit/ 에 같은 형식으로(나중에 메인이 쓸 때).
    /// 크기: 메인 1칸 = 킷 1U ÷ FightUnit.S(전투 거리 환산과 같음) → 메인 PPU = 킷 1U px × FightUnit.S.
    /// </summary>
    public static class MainClipExport
    {
        public const string SpriteRoot = "Assets/Art/Sprite/MoriKit", AnimRoot = "Assets/AddressableAssets/Animation";
        public const float SampleRate = 60f;

        /// <summary>메인 클립 칸 ← 킷 그림(앞에 있는 것부터 찾음).</summary>
        static readonly (long id, string clip, string[] keys)[] Slots =
        {
            (1001, "Idle", new[] { "hero-idle" }), (1001, "Move", new[] { "hero-run" }), (1001, "Jump", new[] { "hero-jump" }),
            (1001, "Fly", new[] { "hero-air" }), (1001, "Attack1", new[] { "hero-attack1", "hero-attack" }),
            (1001, "Attack2", new[] { "hero-attack2" }), (1001, "Attack3", new[] { "hero-attack3" }),
            (1001, "Damage", new[] { "hero-hurt" }), (1001, "Death", new[] { "hero-down" }),
            (1001, "Fall", new[] { "hero-fall" }), (1001, "DoubleJump", new[] { "hero-doublejump" }), (1001, "Land", new[] { "hero-land" }),
            (1001, "Dash", new[] { "hero-dash" }), (1001, "Counter", new[] { "hero-counter" }), (1001, "CounterCrash", new[] { "hero-counter-crash" }),
            (1001, "Attack4", new[] { "hero-counter-hit" }),
            (1001, "Ready", new[] { "hero-ready" }), (1001, "ReadyEnd", new[] { "hero-ready-end" }), (1001, "IdleLong", new[] { "hero-idle-long" }),
            (1001, "ReadyAttack1", new[] { "hero-ready-attack1" }), (1001, "ReadyAttack2", new[] { "hero-ready-attack2" }), (1001, "ReadyAttack3", new[] { "hero-ready-attack3" }),
            (1001, "MoveStart", new[] { "hero-start" }), (1001, "MoveStop", new[] { "hero-stop" }),
            (1004, "Counter", new[] { "foe-windup" }),
            (1004, "Idle", new[] { "foe-idle" }), (1004, "Move", new[] { "foe-walk" }), (1004, "Jump", new[] { "foe-jump" }),
            (1004, "Fly", new[] { "foe-air" }), (1004, "Attack1", new[] { "foe-attack1", "foe-attack" }),
            (1004, "Attack2", new[] { "foe-attack2", "foe-attack" }), (1004, "Attack3", new[] { "foe-attack3", "foe-charge", "foe-attack" }),
            (1004, "Damage", new[] { "foe-stun", "foe-hurt" }), (1004, "Death", new[] { "foe-ko" }),
        };

        /// <summary>메인 PPU(메인 1칸 = 몇 px).</summary>
        // 킷 1U 를 메인 단위로(예전 FightUnit.S = 0.64 / 3 — 메인 GameDefine.KitFxUnitScale 의 역수). 2026/11/30 정리 2묶음: 킷 결투 코드를 지우며 값만 남김
        const float KIT_UNIT_S = 0.64f / 3f;
        public static float MainPpu => Mathf.Max(1f, PostSettings.Ppu * KIT_UNIT_S);

        static string Full(string assetPath) => Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", assetPath);
        static string Safe(string s) { foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_'); return s.Replace(' ', '_'); }

        public static string Export()
        {
            var anims = ArtLib.AllAnims.Where(a => a != null && !string.IsNullOrEmpty(a.Key) && a.Frames != null && a.Frames.Length > 0)
                .GroupBy(a => a.Key).ToDictionary(g => g.Key, g => g.Last());
            if (anims.Count == 0) return "내보낼 그림이 없어요(그림 폴더가 비었거나 아직 읽는 중).";

            // 1) 쓸 그림 고르기: 메인 칸에 들어갈 것 + 칸 없는 hero- · foe- 그림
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
                long id = a.Key.StartsWith("hero-") ? 1001 : a.Key.StartsWith("foe-") ? 1004 : 0;
                if (id == 0) continue;
                jobs.Add((a, $"{AnimRoot}/{id}/Kit/{Safe(a.Key)}.anim"));
            }
            if (jobs.Count == 0) return "메인 칸에 맞는 그림(hero- · foe-)이 없어요.";

            // 2) 스프라이트(같은 파일에 덮어써서 GUID 유지)
            var pngs = new Dictionary<string, List<string>>();
            foreach (var a in jobs.Select(j => j.a).Distinct())
            {
                string dir = $"{SpriteRoot}/{Safe(a.Key)}";
                Directory.CreateDirectory(Full(dir));
                var list = new List<string>();
                for (int i = 0; i < a.Frames.Length; i++)
                {
                    var png = KitExport.Png(a.Frames[i]);
                    if (png == null) continue;
                    string p = $"{dir}/{Safe(a.Key)}_{i:00}.png";
                    File.WriteAllBytes(Full(p), png);
                    list.Add(p);
                }
                pngs[a.Key] = list;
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
                    else st.spriteAlignment = (int)SpriteAlignment.BottomCenter;      // 메인과 같은 발밑 가운데
                    st.spriteMeshType = SpriteMeshType.FullRect;
                    ti.SetTextureSettings(st);
                    ti.SaveAndReimport();
                }

            // 3) 클립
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
                // 공중 몸통(Fly)은 메인에서 세로 속도로 프레임을 고르므로 컷 길이를 0.1초로 고르게 (GameDefine.FlyFrameStep)
                bool flyBody = clipPath.EndsWith("/Fly.anim");
                // 도약 · 착지 · 쓰러짐은 메인에서 끝나야 다음 모션으로 넘어가므로 반복하지 않는 클립으로 (킷은 코드가 한 번만 재생)
                string slot = Path.GetFileNameWithoutExtension(clipPath);
                bool once = a.Once || slot == "Jump" || slot == "DoubleJump" || slot == "Land" || slot == "Death"
                    || slot == "Counter" || slot == "CounterCrash" || slot == "Attack4" || slot == "ReadyEnd" || slot == "IdleLong"
                    || slot.StartsWith("ReadyAttack") || slot == "MoveStart" || slot == "MoveStop";
                Fill(clip, sprites, flyBody ? null : a.Ms, once);
                if (isNew) { AssetDatabase.CreateAsset(clip, clipPath); made++; }
                else { EditorUtility.SetDirty(clip); updated++; }
            }
            AssetDatabase.SaveAssets();
            return $"메인 클립 새로 {made}개 · 고침 {updated}개(원본은 킷 백업/메인클립) · 스프라이트 → {SpriteRoot} (PPU {ppu:0.##}). 새 클립을 게임에서 쓰려면 Addressables 주소(번호/이름 소문자)가 있어야 해요 — 이미 있던 클립은 그대로 연결돼요.";
        }

        /// <summary>컷마다 다른 길이(ms) 그대로 키를 찍는다. 끝 시각에 마지막 그림을 한 번 더 — 마지막 컷 길이 유지.</summary>
        static void Fill(AnimationClip clip, Sprite[] sprites, float[] ms, bool once)
        {
            clip.frameRate = SampleRate;
            float step = 1f / SampleRate, t = 0f, prev = -1f;
            var keys = new List<ObjectReferenceKeyframe>();
            for (int i = 0; i < sprites.Length; i++)
            {
                float at = Mathf.Max(prev + step, Mathf.Round(t * SampleRate) / SampleRate);   // 60분의 1초 칸에 맞추되 겹치지 않게
                if (i == 0) at = 0f;
                keys.Add(new ObjectReferenceKeyframe { time = at, value = sprites[i] });
                prev = at;
                float d = ms != null && i < ms.Length ? ms[i] : 100f;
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
    }
}
