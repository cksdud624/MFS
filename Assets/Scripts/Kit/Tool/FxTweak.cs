#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Kit.Tool
{
    /// <summary>파티클 시스템 하나(또는 전체)에 거는 배율. 1 = 그대로.</summary>
    [Serializable]
    public sealed class FxTweakSys
    {
        public string path = "";           //프리팹 안 경로("" = 전체, "." = 맨 위, "Arc/Spark" …)
        public float size = 1, speed = 1, life = 1, count = 1, glow = 1, gravity = 1;
        public string color = "FFFFFF";    //색 곱하기
        public bool IsDefault => size == 1 && speed == 1 && life == 1 && count == 1 && glow == 1 && gravity == 1 && string.Equals(color, "FFFFFF", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>프리팹 하나의 빠른 조율. 표 FxTweak에 시스템 하나당 한 줄로 둔다. ‘프리팹에 적용’ 전까지는 표에만 있다.</summary>
    [Serializable]
    public sealed class FxTweak
    {
        public string prefab = "";
        public List<FxTweakSys> systems = new();

        public FxTweakSys Get(string path, bool make)
        {
            var s = systems.FirstOrDefault(x => x.path == path);
            if (s == null && make) { s = new FxTweakSys { path = path }; systems.Add(s); }
            return s;
        }

        public bool IsDefault => systems.All(x => x.IsDefault);
    }

    /// <summary>
    /// 빠른 조율 보관 · 적용. 파티클의 원래 값을 기억해 두고 배율만 곱한다(몇 번을 바꿔도 원래 값에서 다시 계산).
    /// </summary>
    public static class FxTweaks
    {
        #region Types
        //───────── 원래 값 ─────────
        public sealed class Orig
        {
            public ParticleSystem.MinMaxCurve size, speed, life, rate, gravity;
            public ParticleSystem.MinMaxGradient color;
            public ParticleSystem.Burst[] bursts;
        }
        #endregion

        #region Fields
        //빠른 조율을 두는 표. 줄 하나가 파티클 시스템 하나의 배율이다
        public const string Table = "FxTweak";
        //표의 칸이 되는 필드 (칸 이름은 첫 글자를 대문자로)
        private static readonly System.Reflection.FieldInfo[] SystemFields = typeof(FxTweakSys).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        private static readonly Dictionary<string, FxTweak> Map = new(StringComparer.OrdinalIgnoreCase);
        private static bool _loaded;
        public static int Version { get; private set; }
        #endregion

        #region Public
        public static FxTweak Find(string prefab) { Ensure(); return prefab != null && Map.TryGetValue(prefab, out var t) ? t : null; }

        public static FxTweak Get(string prefab)
        {
            var t = Find(prefab);
            if (t == null) { t = new FxTweak { prefab = prefab }; Map[prefab] = t; }
            return t;
        }

        public static void Save(FxTweak t)
        {
            Version++;
            t.systems.RemoveAll(x => x.IsDefault);
            try { WriteTable(); }
            catch (Exception e) { Debug.LogWarning("[킷] 빠른 조율 표 저장 실패: " + e.Message); }
        }

        public static void Set(FxTweak t) { Map[t.prefab] = t; Save(t); }

        //───────── 경로 ─────────
        /// <summary>프리팹(인스턴스) 맨 위에서 이 오브젝트까지의 경로(맨 위 = ".").</summary>
        public static string PathOf(Transform root, Transform t)
        {
            if (t == root) return ".";
            var parts = new List<string>();
            for (var x = t; x != null && x != root; x = x.parent) parts.Add(x.name);
            parts.Reverse();
            return string.Join("/", parts);
        }

        public static List<(string path, ParticleSystem ps)> Systems(GameObject go)
        {
            var o = new List<(string, ParticleSystem)>();
            if (go == null) return o;
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true)) o.Add((PathOf(go.transform, ps.transform), ps));
            return o;
        }

        public static Orig Capture(ParticleSystem ps)
        {
            var m = ps.main; var e = ps.emission;
            var o = new Orig { size = m.startSize, speed = m.startSpeed, life = m.startLifetime, rate = e.rateOverTime, gravity = m.gravityModifier, color = m.startColor };
            o.bursts = new ParticleSystem.Burst[e.burstCount];
            e.GetBursts(o.bursts);
            return o;
        }

        /// <summary>원래 값 × (전체 배율 × 이 시스템 배율)을 파티클 시스템에 넣음.</summary>
        public static void Apply(ParticleSystem ps, Orig o, FxTweakSys all, FxTweakSys one)
        {
            float K(Func<FxTweakSys, float> f) => (all != null ? f(all) : 1) * (one != null ? f(one) : 1);
            var m = ps.main; var e = ps.emission;
            m.startSize = Mul(o.size, K(x => x.size));
            m.startSpeed = Mul(o.speed, K(x => x.speed));
            m.startLifetime = Mul(o.life, K(x => x.life));
            m.gravityModifier = Mul(o.gravity, K(x => x.gravity));
            float cnt = K(x => x.count);
            e.rateOverTime = Mul(o.rate, cnt);
            if (o.bursts.Length > 0)
            {
                var b = (ParticleSystem.Burst[])o.bursts.Clone();
                for (int i = 0; i < b.Length; i++) b[i].count = Mul(b[i].count, cnt);
                e.SetBursts(b);
            }
            var tint = Col(all) * Col(one);
            float glow = K(x => x.glow);
            tint = new Color(tint.r * glow, tint.g * glow, tint.b * glow, tint.a);
            m.startColor = Tint(o.color, tint);
        }

        public static ParticleSystem.MinMaxCurve Mul(ParticleSystem.MinMaxCurve c, float k)
        {
            if (Mathf.Approximately(k, 1)) return c;
            switch (c.mode)
            {
                case ParticleSystemCurveMode.Constant: return new ParticleSystem.MinMaxCurve(c.constant * k);
                case ParticleSystemCurveMode.TwoConstants: return new ParticleSystem.MinMaxCurve(c.constantMin * k, c.constantMax * k);
                default: c.curveMultiplier *= k; return c;
            }
        }

        /// <summary>
        /// 조율 값을 프리팹 파일에 써 넣음(에디터 전용). 먼저 킷 백업 폴더(프로젝트 밖, KitBackup.Dir/프리팹)에 원본을 복사. 성공하면 조율 파일은 비움(이제 프리팹이 그 값).
        /// 백업을 Assets 안에 두면 메인 폴더에 킷 파일이 생기고, 복사본 프리팹이 같은 스크립트 · 에셋을 참조하는 에셋으로 프로젝트에 잡힌다.
        /// </summary>
        public static string BakeToPrefab(string prefab)
        {
            var t = Find(prefab);
            var src = PrefabLib.Get(prefab);
            if (t == null || t.IsDefault) return "바꾼 값이 없어요.";
            if (src == null) return "프리팹을 찾지 못했어요.";
            string path = UnityEditor.AssetDatabase.GetAssetPath(src);
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)) return "프리팹 파일이 아니에요(" + path + ").";
            try
            {
                string bkDir = Path.Combine(KitBackup.Dir, "프리팹");
                Directory.CreateDirectory(bkDir);
                string bk = Path.Combine(bkDir, $"{Path.GetFileNameWithoutExtension(path)}__{DateTime.Now:yyyyMMdd-HHmmss}.prefab");
                string srcFile = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", path);
                try { File.Copy(srcFile, bk, true); }
                catch (Exception be) { return "백업에 실패해서 적용하지 않았어요: " + be.Message; }
                var root = UnityEditor.PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var all = t.Get("", false);
                    foreach (var (p, ps) in Systems(root)) Apply(ps, Capture(ps), all, t.Get(p, false));
                    UnityEditor.PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                finally { UnityEditor.PrefabUtility.UnloadPrefabContents(root); }
                t.systems.Clear();
                Save(t);
                return "적용했어요 · 백업: " + bk;
            }
            catch (Exception e) { return "적용 실패: " + e.Message; }
        }
        #endregion

        #region Private
        private static void Ensure()
        {
            if (_loaded) return;
            _loaded = true;
            if (!KitTableFile.TryRead(Table, out var rows)) return;
            foreach (var row in rows)
            {
                string prefab = row.TryGetValue("Prefab", out var name) ? name : "";
                if (string.IsNullOrEmpty(prefab)) continue;
                var system = new FxTweakSys();
                foreach (var field in SystemFields)
                    field.SetValue(system, KitTableFile.Parse(row.TryGetValue(char.ToUpperInvariant(field.Name[0]) + field.Name.Substring(1), out var cell) ? cell : "", field.FieldType));
                if (!Map.TryGetValue(prefab, out var tweak)) Map[prefab] = tweak = new FxTweak { prefab = prefab };
                tweak.systems.Add(system);
            }
        }

        //모든 프리팹의 조율을 표에 다시 쓴다. 기본값만 남은 프리팹은 줄이 없다
        private static void WriteTable()
        {
            var columns = new List<string> { "Id", "Prefab" };
            var types = new List<string> { "string", "string" };
            foreach (var field in SystemFields)
            {
                columns.Add(char.ToUpperInvariant(field.Name[0]) + field.Name.Substring(1));
                types.Add(KitTableFile.TypeName(field.FieldType));
            }
            var rows = new List<string[]>();
            foreach (var tweak in Map.Values.OrderBy(x => x.prefab, StringComparer.Ordinal))
            {
                for (int i = 0; i < tweak.systems.Count; i++)
                {
                    var cells = new List<string> { $"{tweak.prefab}#{i:D2}", tweak.prefab };
                    foreach (var field in SystemFields) cells.Add(KitTableFile.Format(field.GetValue(tweak.systems[i])));
                    rows.Add(cells.ToArray());
                }
            }
            KitTableFile.Write(Table, columns, types, rows);
        }

        private static Color Col(FxTweakSys s)
        {
            if (s == null || string.IsNullOrEmpty(s.color)) return Color.white;
            return ColorUtility.TryParseHtmlString("#" + s.color.TrimStart('#'), out var c) ? c : Color.white;
        }

        private static ParticleSystem.MinMaxGradient Tint(ParticleSystem.MinMaxGradient g, Color t)
        {
            if (t == Color.white) return g;
            switch (g.mode)
            {
                case ParticleSystemGradientMode.Color: return new ParticleSystem.MinMaxGradient(g.color * t);
                case ParticleSystemGradientMode.TwoColors: return new ParticleSystem.MinMaxGradient(g.colorMin * t, g.colorMax * t);
                case ParticleSystemGradientMode.TwoGradients: return new ParticleSystem.MinMaxGradient(TintG(g.gradientMin, t), TintG(g.gradientMax, t));
                default:
                {
                    var r = new ParticleSystem.MinMaxGradient(TintG(g.gradient, t));
                    r.mode = g.mode;
                    return r;
                }
            }
        }

        private static Gradient TintG(Gradient g, Color t)
        {
            if (g == null) return null;
            var n = new Gradient { mode = g.mode };
            n.SetKeys(g.colorKeys.Select(k => new GradientColorKey(k.color * new Color(t.r, t.g, t.b, 1), k.time)).ToArray(), g.alphaKeys);
            return n;
        }
        #endregion
    }
}
#endif
