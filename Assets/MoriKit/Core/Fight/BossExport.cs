using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Mori.Core.Fight
{
    /// <summary>
    /// 킷 결투자 패턴 → 메인(MFS) 보스 표 줄(BossPattern · BossCommand · AttackCommand · AttackHitBox).
    /// 메인 표에 직접 쓰지 않는다 — 글(TSV)만 만들어 주고, 옮기는 건 사람이 한다.
    ///
    /// 환산 규칙(프로그래머님이 결투를 옮길 때 쓴 것과 같다):
    ///   메인 거리 = 킷 U ÷ FightUnit.S, 근접 사거리 · 거리 × 사거리 배율, 앞으로 나가기 × 돌진 배율, 근접 최대 거리 + 여유.
    ///   박 → 초 = 박 × (60 ÷ BPM).
    /// 메인에 아직 없는 명령(Sync · UntilBeat · Leap · Shoot)은 그대로 적고 Note 에 ‘새 명령’ 이라고 표시한다.
    /// </summary>
    public static class BossExport
    {
        /// <summary>킷에 없는 메인 값(경직 · 데미지 배율 · 몸 중심 높이)의 기본. 지금 메인 표(결투자 1004)에 맞춘 값.</summary>
        public sealed class Options
        {
            public double Bpm = 170;
            public long ObjectId = 1004;
            public string Boss = "Duelist";
            public double DamageMul = 0.5;          // 킷 데미지 × (메인 체력 스케일이 다름)
            public double Stagger = 0.3, StaggerLast = 0.5;
            public double BodyCenterY = 1.15;       // Object 표 ColliderOffset.y — 판정 위치의 기준
            public int AttackType = 2;              // 2 = 기계(결투자는 지금 기계만)
            public bool IncludeReactive = false;    // 추격 · 빈틈 찌르기 · 밀쳐내기(반응 패턴)도 넣을지
        }

        public sealed class Result
        {
            public string BossPattern, BossCommand, AttackCommand, AttackHitBox;
            public int Patterns, Commands, NewCommands;
            public string All => "# BossPattern.tsv\n" + BossPattern + "\n# BossCommand.tsv\n" + BossCommand + "\n# AttackCommand.tsv (결투자 줄만 — 반격 C 줄은 그대로)\n" + AttackCommand + "\n# AttackHitBox.tsv (결투자 줄만)\n" + AttackHitBox;
        }

        /// <summary>메인의 공격 버튼 번호 — 지금 메인 표와 같은 번호를 쓴다(1 베기 · 2 2연격 · 3 3연격 · 4 쓸기 · 5 돌진 · 6 밀쳐내기).</summary>
        static readonly Dictionary<string, int> BUTTON = new Dictionary<string, int>
        {
            ["slash"] = 1, ["double"] = 2, ["triple"] = 3, ["sweep"] = 4, ["charge"] = 5, ["shove"] = 6, ["leap"] = 7, ["jab"] = 8, ["punish"] = 9,
        };

        public static IEnumerable<Pattern> Source(bool reactive)
        {
            foreach (var p in Pattern.BASIC) yield return p;
            if (!reactive) yield break;
            yield return Pattern.PUNISH; yield return Pattern.JAB; yield return Pattern.SHOVE;
        }

        // ── 한 패턴의 명령 줄 ──────────────────────────────────────

        public struct Cmd { public string Command, P1, P2, Note; public bool New; }

        static double O(double v, double common) => v >= 0 ? v : common;
        static double M(double u) => u / FightUnit.S;
        static string F(double v) => Math.Round(v, 3).ToString("0.###", CultureInfo.InvariantCulture);

        /// <summary>타격을 박으로 묶는다(같은 박 = 한 단계, 판정 여러 개).</summary>
        static List<List<PatStep>> Stages(Pattern p) =>
            p.Steps.Where(s => s.Kind != HitKind.Projectile).GroupBy(s => Math.Round(s.Beat, 4)).OrderBy(g => g.Key).Select(g => g.ToList()).ToList();

        public static List<Cmd> Commands(Pattern p, FightTune T, double bpm)
        {
            double beat = 60.0 / Math.Max(1, bpm);
            string Sec(double beats) => F(beats * beat);
            string Bt(double beats) => F(beats) + "박";
            double rm = O(p.ReachMul, T.EnemyReachMul);
            double stop = O(p.ApproachStop, T.ApproachStopBeats);
            var c = new List<Cmd>();
            void Add(string cmd, string p1 = "", string p2 = "", string note = "", bool isNew = false) => c.Add(new Cmd { Command = cmd, P1 = p1, P2 = p2, Note = note, New = isNew });

            Add("Sync", "4", "", "새 명령 — 다음 마디 첫 박까지 기다렸다 시작(이 박이 패턴의 0박)", true);
            if (p.Counter)
            {
                double stance = T.CounterStanceBeats;
                Add("Telegraph", "Counter");
                Add("Approach", F(M(p.Pref * rm)), Sec(Math.Max(0.05, stance - stop)), $"{Bt(stance - stop)}까지만 다가감");
                Add("FaceTarget");
                Add("UntilBeat", F(stance), "", $"새 명령 — {Bt(stance)}에 카운터 자세(지금 명령으로는 Wait {Sec(stop)})", true);
                Add("Counter", "", "", $"반격까지 {Bt(T.EnemyCtrAtkBeats)}");
                return c;
            }
            var stages = Stages(p);
            var shots = p.Steps.Where(s => s.Kind == HitKind.Projectile).OrderBy(s => s.Beat).ToList();
            double first = p.Steps.Count > 0 ? p.Steps.Min(s => s.Beat) : 1;
            var k0 = p.Steps.Count > 0 ? p.Steps.OrderBy(s => s.Beat).First().Kind : HitKind.Melee;
            Add("Telegraph", p.Leap ? "Melee" : k0 == HitKind.Low ? "Low" : k0 == HitKind.Charge ? "Charge" : k0 == HitKind.Projectile ? "Projectile" : "Melee",
                "", k0 == HitKind.Projectile ? "새 예고 종류(원거리)" : "", k0 == HitKind.Projectile);
            if (p.Leap)
            {
                double lb = O(p.LeapBeats, T.LeapBeats);
                Add("FaceTarget");
                Add("UntilBeat", F(first - lb), "", "새 명령 — 뛰어오르는 박", true);
                Add("Leap", F(M(O(p.LeapHeight, T.LeapHeight))), Sec(lb), $"새 명령 — 플레이어 자리로 뛰어 {Bt(lb)} 뒤 착지(높이, 체공 초)", true);
            }
            else if (!p.Charge && !p.Ranged)
            {
                double pref = p.Far ? p.Pref : p.Pref * (p == Pattern.PUNISH ? 1 : rm);
                Add("Approach", F(M(pref)), Sec(Math.Max(0.05, first - stop)), $"{Bt(first - stop)}까지만 다가감");
            }
            if (!p.Leap) Add("FaceTarget");
            if (stages.Count > 0)
            {
                if (!p.Leap) Add("UntilBeat", F(first), "", $"새 명령 — {Bt(first)}에 친다(지금 명령으로는 Wait {Sec(p.Charge ? first : stop)})", true);
                int btn = Button(p);
                Add("Attack", new string((char)('0' + btn), stages.Count), "", stages.Count > 1 ? "콤보 간격 = AttackCommand 의 AttackTime(박에 맞춤)" : "");
            }
            foreach (var s in shots)
            {
                Add("UntilBeat", F(s.Beat), "", "새 명령", true);
                Add("Shoot", F(M(s.Speed)), F(O(p.ShotLife, T.ShotLife)), $"새 명령 — 탄 하나(속도, 수명 초) · 데미지 {F(s.Damage * 0.5)}", true);
            }
            return c;
        }

        static int Button(Pattern p)
        {
            if (BUTTON.TryGetValue(p.Id ?? "", out int b)) return b;
            int i = Pattern.BASIC.IndexOf(p);
            return Math.Max(1, Math.Min(9, i + 1));
        }

        /// <summary>튜닝 패널 미리보기용: 한 패턴의 명령을 한 줄씩.</summary>
        public static string Describe(Pattern p, FightTune T, double bpm)
        {
            var sb = new StringBuilder();
            foreach (var x in Commands(p, T, bpm))
            {
                sb.Append(x.New ? "★ " : "· ").Append(x.Command);
                if (x.P1 != "") sb.Append(' ').Append(x.P1);
                if (x.P2 != "") sb.Append(", ").Append(x.P2);
                if (x.Note != "") sb.Append("   — ").Append(x.Note.Replace("새 명령 — ", "").Replace("새 명령", ""));
                sb.Append('\n');
            }
            return sb.ToString().TrimEnd('\n');
        }

        // ── 표 전체 ──────────────────────────────────────────────

        public static Result Build(FightTune T, Options o)
        {
            o = o ?? new Options();
            double beat = 60.0 / Math.Max(1, o.Bpm);
            var bp = new StringBuilder("Id\tBoss\tName\tPhases\tWeight\tPriority\tCooldown\tMinDistance\tMaxDistance\tRecoveryDuration\tNote\nlong\tstring\tstring\tList<int>\tfloat\tint\tfloat\tfloat\tfloat\tfloat\tstring\n");
            var bc = new StringBuilder("Id\tPattern\tCommand\tParam1\tParam2\tNote\nlong\tlong\tstring\tstring\tstring\tstring\n");
            var ac = new StringBuilder("Id\tObjectId\tCommand\tType\tDamage\tStagger\tAnimation\tEffect\tEffectOffset\tEffectDuration\tIsHitRequired\tAttackTime\tAdvanceDistance\tAdvanceTime\tAttackHitBox\nlong\tlong\tstring\tint\tint\tfloat\tint\tint\tVector2\tfloat\tbool\tfloat\tfloat\tfloat\tList<long>\n");
            var hb = new StringBuilder("Id\tHitBoxOffset\tHitBoxSize\tStartTime\tDuration\tShape\nlong\tVector2\tVector2\tfloat\tfloat\tstring\n");
            var r = new Result();
            int pid = 101, acSeq = 1;
            foreach (var p in Source(o.IncludeReactive))
            {
                double rm = O(p.ReachMul, T.EnemyReachMul);
                double minD = p.Far ? p.MinD : p.MinD * rm, maxD = p.Far ? p.MaxD : p.MaxD * rm + T.MeleeMaxExtra;
                string phases = p.MinPhase <= 0 ? "" : string.Join(",", Enumerable.Range(p.MinPhase + 1, Math.Max(0, 3 - p.MinPhase)));
                double rec = O(p.EndPad, T.PatternEndPad) * beat;
                bp.Append($"{pid}\t{o.Boss}\t{p.Name}\t{phases}\t{F(p.Weight)}\t\t\t{(minD > 0 ? F(M(minD)) : "")}\t{F(M(maxD))}\t{F(rec)}\t{p.Hint}\n");
                int seq = 1;
                foreach (var x in Commands(p, T, o.Bpm))
                {
                    bc.Append($"{pid * 1000 + seq * 10}\t{pid}\t{x.Command}\t{x.P1}\t{x.P2}\t{x.Note}\n");
                    seq++; r.Commands++; if (x.New) r.NewCommands++;
                }
                // 공격 단계 → AttackCommand · AttackHitBox
                var stages = Stages(p);
                int btn = Button(p);
                for (int si = 0; si < stages.Count; si++)
                {
                    var st = stages[si];
                    var s0 = st[0];
                    string code = new string((char)('0' + btn), si + 1);
                    bool last = si == stages.Count - 1;
                    double gap = last ? O(p.EndPad, T.PatternEndPad) : stages[si + 1][0].Beat - s0.Beat;
                    double atkTime = Math.Max(0.05, gap * beat);
                    double dmg = st.Sum(s => s.Damage) * o.DamageMul;
                    string adv = "", advT = "";
                    var ids = new List<long>();
                    for (int hi = 0; hi < st.Count; hi++)
                    {
                        var s = st[hi];
                        long hid = o.ObjectId * 10000 + btn * 100 + (si + 1) + hi * 10;
                        ids.Add(hid);
                        double x0, w, y0, y1, dur = O(p.MeleeActive, T.MeleeActive);
                        string shape;
                        if (s.Kind == HitKind.Charge)
                        {
                            double half = O(p.ChargeHalf, T.ChargeHalf);
                            w = 2 * half; x0 = 0; y0 = 0; y1 = s.Height; shape = "Triangle";
                            adv = F(M(s.Reach)); advT = F(s.Reach / Math.Max(1e-6, s.Speed)); dur = s.Reach / Math.Max(1e-6, s.Speed);
                        }
                        else
                        {
                            double reach = s.Reach * rm;
                            bool low = s.Kind == HitKind.Low;
                            y0 = low ? 0 : O(p.BoxBottom, T.MeleeBoxBottom); y1 = s.Height;
                            if (p.Leap) { w = 2 * reach; x0 = 0; shape = low ? "Square" : "Circle"; }
                            else { w = reach; x0 = reach / 2; shape = low ? "Square" : "Triangle"; }
                            if (hi == 0 && s.Lunge > 0) adv = F(M(s.Lunge * O(p.LungeMul, T.EnemyLungeMul)));
                        }
                        double cy = M((y0 + y1) / 2) - o.BodyCenterY;
                        hb.Append($"{hid}\t{F(M(x0))},{F(cy)}\t{F(M(w))},{F(M(y1 - y0))}\t0\t{F(dur)}\t{shape}\n");
                    }
                    double stag = last ? o.StaggerLast : o.Stagger;
                    ac.Append($"{o.ObjectId * 100 + acSeq}\t{o.ObjectId}\t{code}\t{o.AttackType}\t{(int)Math.Round(dmg)}\t{F(stag)}\t{Math.Min(3, si + 1)}\t\t\t\tfalse\t{F(atkTime)}\t{adv}\t{advT}\t{string.Join(",", ids)}\n");
                    acSeq++;
                }
                pid++; r.Patterns++;
            }
            r.BossPattern = bp.ToString(); r.BossCommand = bc.ToString(); r.AttackCommand = ac.ToString(); r.AttackHitBox = hb.ToString();
            return r;
        }
    }
}
