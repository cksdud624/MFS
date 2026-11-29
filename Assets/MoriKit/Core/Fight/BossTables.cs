using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Mori.Core.Fight
{
    /// <summary>
    /// 메인(MFS) 보스 표를 킷이 읽은 것 — Boss · BossPattern · BossCommand · AttackCommand · AttackHitBox.
    /// 칸 이름 · 뜻 · 단위는 메인 표와 같다(거리 = 메인 칸, 시간 = 초). 킷 결투(Duel)가 이 표대로 결투자를 움직인다(DuelScript.cs).
    /// 읽기만 한다 — 메인 표에 쓰지 않는다.
    /// </summary>
    public sealed class BossTables
    {
        public sealed class Cmd
        {
            public long Id;
            public string Command = "", P1 = "", P2 = "";
            public override string ToString() => Command + (P1 != "" ? " " + P1 : "") + (P2 != "" ? ", " + P2 : "");
        }

        public sealed class Pat
        {
            public long Id;
            public string Name = "";
            public List<int> Phases = new List<int>();     // 1부터. 비면 모든 페이즈
            public double Weight = 1, Cooldown, MinDistance, MaxDistance, Recovery;
            public int Priority;
            public readonly List<Cmd> Cmds = new List<Cmd>();
            internal double NextAvailable = double.NegativeInfinity;
        }

        /// <summary>AttackCommand 한 단계(같은 Command 의 줄들 = 마법 · 기계 타입을 합친 것).</summary>
        public sealed class Atk
        {
            public string Code = "";
            public double Damage, Stagger, AttackTime, AdvanceDistance, AdvanceTime;
            public readonly List<Hit> Hits = new List<Hit>();
        }

        public sealed class Hit
        {
            public long Id;
            public double Ox, Oy, W, H, Start, Duration;
            public string Shape = "";
        }

        public string Name = "Duelist", Source = "";
        public long ObjectId = 1004;
        public int PhaseCount = 3;
        public double IdleDuration = 1, PhaseTransition = 2;
        /// <summary>메인 몸 중심 높이(Object 표 ColliderOffset.y) — 판정 위치의 기준.</summary>
        public double BodyCenterY = 1.15;
        /// <summary>메인 데미지 → 킷 데미지: ÷ 이 값(킷 → 메인 내보낼 때 곱한 값과 같음).</summary>
        public double DamageMul = 0.5;
        public readonly List<Pat> Patterns = new List<Pat>();
        public readonly Dictionary<string, Atk> Attacks = new Dictionary<string, Atk>();
        public readonly List<string> Warnings = new List<string>();

        // ── TSV 읽기(메인 표 형식: 1줄 = 칸 이름, 2줄 = 타입, 그 뒤 = 값. # 으로 시작하는 줄은 건너뜀) ──

        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

        public static List<Dictionary<string, string>> Rows(string tsv)
        {
            var rows = new List<Dictionary<string, string>>();
            if (string.IsNullOrEmpty(tsv)) return rows;
            var lines = tsv.Replace("\r", "").Split('\n').Where(l => l.Length > 0 && !l.StartsWith("#")).ToList();
            if (lines.Count < 2) return rows;
            var head = lines[0].Split('\t');
            for (int i = 2; i < lines.Count; i++)
            {
                var c = lines[i].Split('\t');
                var d = new Dictionary<string, string>();
                for (int k = 0; k < head.Length; k++) d[head[k].Trim()] = k < c.Length ? c[k].Trim() : "";
                rows.Add(d);
            }
            return rows;
        }

        static string S(Dictionary<string, string> r, string k) => r.TryGetValue(k, out var v) ? v ?? "" : "";
        static double D(Dictionary<string, string> r, string k) => double.TryParse(S(r, k), NumberStyles.Float, Ci, out var v) ? v : 0;
        static long L(Dictionary<string, string> r, string k) => long.TryParse(S(r, k), NumberStyles.Integer, Ci, out var v) ? v : 0;
        static void V2(string s, out double x, out double y)
        {
            x = y = 0;
            var p = (s ?? "").Split(',');
            if (p.Length > 0) double.TryParse(p[0], NumberStyles.Float, Ci, out x);
            if (p.Length > 1) double.TryParse(p[1], NumberStyles.Float, Ci, out y);
        }

        /// <summary>표 글로 만든다. boss = 쓸 보스 이름(Boss 칸), objectId = 그 보스의 Object 번호(공격 표에서 고를 줄). boss 표는 없어도 된다.</summary>
        public static BossTables Parse(string bossTsv, string patternTsv, string commandTsv, string attackTsv, string hitTsv, string boss = "Duelist", long objectId = 1004, string source = "")
        {
            var t = new BossTables { Name = boss, ObjectId = objectId, Source = source };
            foreach (var r in Rows(bossTsv))
            {
                if (S(r, "Id") != boss) continue;
                t.PhaseCount = Math.Max(1, (int)L(r, "PhaseCount"));
                t.IdleDuration = D(r, "IdleDuration");
                t.PhaseTransition = D(r, "PhaseTransitionDuration");
            }
            var byId = new Dictionary<long, Pat>();
            foreach (var r in Rows(patternTsv))
            {
                if (S(r, "Boss") != boss) continue;
                var p = new Pat
                {
                    Id = L(r, "Id"), Name = S(r, "Name"), Weight = D(r, "Weight"), Priority = (int)L(r, "Priority"), Cooldown = D(r, "Cooldown"),
                    MinDistance = D(r, "MinDistance"), MaxDistance = D(r, "MaxDistance"), Recovery = D(r, "RecoveryDuration"),
                };
                foreach (var s in S(r, "Phases").Split(',')) if (int.TryParse(s.Trim(), out int ph) && ph > 0) p.Phases.Add(ph);
                if (p.Weight <= 0) { t.Warnings.Add($"패턴 {p.Id} ({p.Name}) 가중치가 0 — 뽑히지 않아요."); }
                byId[p.Id] = p;
                t.Patterns.Add(p);
            }
            foreach (var r in Rows(commandTsv).OrderBy(x => L(x, "Id")))
            {
                if (!byId.TryGetValue(L(r, "Pattern"), out var p)) continue;
                p.Cmds.Add(new Cmd { Id = L(r, "Id"), Command = S(r, "Command"), P1 = S(r, "Param1"), P2 = S(r, "Param2") });
            }
            var hits = new Dictionary<long, Hit>();
            foreach (var r in Rows(hitTsv))
            {
                var h = new Hit { Id = L(r, "Id"), Start = D(r, "StartTime"), Duration = D(r, "Duration"), Shape = S(r, "Shape") };
                V2(S(r, "HitBoxOffset"), out h.Ox, out h.Oy);
                V2(S(r, "HitBoxSize"), out h.W, out h.H);
                hits[h.Id] = h;
            }
            foreach (var r in Rows(attackTsv))
            {
                if (L(r, "ObjectId") != objectId) continue;
                string code = S(r, "Command");
                if (!t.Attacks.TryGetValue(code, out var a)) t.Attacks[code] = a = new Atk { Code = code };
                a.Damage += D(r, "Damage");
                a.Stagger = Math.Max(a.Stagger, D(r, "Stagger"));
                a.AttackTime = Math.Max(a.AttackTime, D(r, "AttackTime"));
                if (a.AdvanceDistance <= 0) { a.AdvanceDistance = D(r, "AdvanceDistance"); a.AdvanceTime = D(r, "AdvanceTime"); }   // 전진은 거리를 적어 둔 첫 줄(메인 ActionState 와 같음)
                foreach (var s in S(r, "AttackHitBox").Split(','))
                    if (long.TryParse(s.Trim(), out long hid) && hits.TryGetValue(hid, out var h) && !a.Hits.Contains(h)) a.Hits.Add(h);
            }
            foreach (var p in t.Patterns)
            {
                if (p.Cmds.Count == 0) t.Warnings.Add($"패턴 {p.Id} ({p.Name}) 명령이 없어요.");
                foreach (var c in p.Cmds.Where(c => c.Command == "Attack"))
                    for (int n = 1; n <= c.P1.Length; n++)
                        if (!t.Attacks.ContainsKey(c.P1.Substring(0, n))) t.Warnings.Add($"명령 {c.Id}: 공격 '{c.P1.Substring(0, n)}' 가 AttackCommand 표에 없어요(Object {objectId}).");
            }
            return t;
        }
    }
}
