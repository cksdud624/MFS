using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Mori.Core.Fight
{
    /// <summary>
    /// 결투자를 메인(MFS) 보스 표대로 움직인다 — 킷에서 메인 보스 패턴을 박자 위에 올려 실험하는 곳.
    ///
    /// 메인과 같게 한 것(메인 코드의 설명을 따름):
    ///   · 패턴 고르기 = 페이즈 · 가중치 · 쿨타임 · 거리(좌우) 통과 → 우선순위 가장 높은 것끼리 → 가중치로 뽑기, 후보가 둘 이상이면 바로 앞 패턴 빼기.
    ///   · 패턴 = 명령을 차례로 끝날 때까지. 끝까지 하면 RecoveryDuration 만큼 쉬고, 끊기면 Boss 표 IdleDuration 만큼 쉰다.
    ///   · Attack = 콤보 단계마다 AttackTime 뒤 다음 단계. 앞 공격이 끝난 뒤 콤보가 풀리는 시간(0.3초)이 지나야 새로 시작.
    ///   · Approach · Retreat = 좌우 거리 · 최대 시간 · 막힘에서 멈춤. 걸음 속도 = 결투자 이동 속도.
    /// 킷 것을 쓰는 것: 맞기 · 카운터 · 경직 · 예고 화면(색 · 원 · 위험 구역은 ‘타격 몇 박 전’ 규칙 그대로).
    ///
    /// 메인에 아직 없는 명령(참고 구현 — 메인으로 옮길 때 이 동작을 기준으로):
    ///   Sync g       : 다음 g박 격자(4 = 마디 첫 박)까지 기다린다. 그 박이 이 패턴의 0박.
    ///   UntilBeat n  : 패턴 0박부터 n박이 될 때까지 기다린다(다가가기가 일찍 끝나도 박에 맞춰 친다).
    ///   Leap h, s    : 플레이어 자리로 뛰어 s초 뒤 착지(최고 높이 h칸). 착지 = 다음 명령.
    ///   Shoot v, s   : 플레이어 쪽으로 탄 하나(속도 v칸/초, 수명 s초).
    /// </summary>
    public sealed partial class Duel
    {
        /// <summary>메인 보스 표. null = 기존 킷 패턴으로 움직임.</summary>
        public BossTables Script;
        public bool ScriptOn => Script != null && Script.Patterns.Count > 0;
        /// <summary>지금 하는 메인 패턴 이름 · 명령(화면 표시용). 없으면 null.</summary>
        public string ScriptNow => sCur == null ? null : $"{sCur.Name} · {(sIdx < sCur.Cmds.Count ? sCur.Cmds[sIdx].ToString() : "끝")}";

        const double ComboReset = 0.3;          // 메인 AttackCommandResetTime

        BossTables.Pat sCur, sLast;
        Pattern sPat;                           // 화면(예고 · 위험 구역)이 읽는 대리 패턴 — Steps = 앞으로 칠 타격
        int sIdx, sStage;
        bool sEntered, sCtr;
        double sUntil, sT0, sIdleUntil = double.NegativeInfinity, sLastAtkEnd = double.NegativeInfinity, sCounterBeat = -1;
        string sTell = "None";
        readonly List<BossTables.Atk> sStages = new List<BossTables.Atk>();
        readonly List<(double at, BossTables.Hit h, PatStep step, int id)> sPending = new List<(double, BossTables.Hit, PatStep, int)>();
        BossTables.Hit sChargeHit;
        int sChargeId;

        static double Num(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        static double U(double mfs) => mfs * FightUnit.S;          // 메인 칸 → 킷 U

        /// <summary>TickEnemy 에서 부른다. true = 이번 틱 결투자 행동을 여기서 처리함.</summary>
        bool ScriptTick(double dt, double t, double bt)
        {
            var e = E;
            if (e.Cur != null && e.Cur != sPat) { RunPattern(dt, t, bt); return true; }          // 킷 반응 패턴(추격 · 빈틈 찌르기 · 밀쳐내기)은 그대로
            if (sCur != null && e.Cur != sPat) ScriptStop(t, false);                              // 맞아서 끊김(경직 · 카운터당함)
            if (sCur == null)
            {
                if (e.InCounter || pendingReact >= 0) return true;
                if (t >= sIdleUntil && t >= Offset) ScriptPick(t, bt);
                if (sCur == null) { Face(); return true; }                                       // 쉬기 = 대상 쪽을 보고 서 있기(메인 BossIdleState)
            }
            ScriptRun(dt, t);
            return true;
        }

        void ScriptPick(double t, double bt)
        {
            double dist = Math.Abs(P.X - E.X) / FightUnit.S;
            int phase = PhaseNo + 1, top = int.MinValue;
            var cand = new List<BossTables.Pat>();
            foreach (var p in Script.Patterns)
            {
                if (p.Weight <= 0 || t < p.NextAvailable || p.Cmds.Count == 0) continue;
                if (p.Phases.Count > 0 && !p.Phases.Contains(phase)) continue;
                if (p.MinDistance > 0 && dist < p.MinDistance) continue;
                if (p.MaxDistance > 0 && dist > p.MaxDistance) continue;
                if (p.Priority > top) { top = p.Priority; cand.Clear(); }
                if (p.Priority == top) cand.Add(p);
            }
            if (cand.Count > 1) cand.Remove(sLast);
            if (cand.Count == 0) return;
            double tot = cand.Sum(c => c.Weight), r = Rnd() * tot;
            var pick = cand[cand.Count - 1];
            foreach (var c in cand) { if (r < c.Weight) { pick = c; break; } r -= c.Weight; }
            ScriptStart(pick, t, bt);
        }

        /// <summary>메인 패턴 하나를 바로 시작(튜닝 패널 ‘지금 해 보기’).</summary>
        public void ScriptForce(long id)
        {
            var p = Script?.Patterns.FirstOrDefault(x => x.Id == id);
            if (p == null) return;
            if (sCur != null) ScriptStop(SongT, false);
            E.Cur = null;
            ScriptStart(p, SongT, BeatOf(SongT));
        }

        void ScriptStart(BossTables.Pat p, double t, double bt)
        {
            var e = E;
            sCur = p; sLast = p; sIdx = 0; sEntered = false; sTell = "None";
            p.NextAvailable = t + p.Cooldown;
            sPat = new Pattern { Id = "mfs." + p.Id, Name = p.Name, Hint = "", ReachMul = 1, LungeMul = 1 };
            e.Cur = sPat;
            e.CurStart = bt;
            e.DoneSteps.Clear();
            stepHit.Clear();
            active.Clear();
            sStages.Clear(); sPending.Clear(); sChargeHit = null;
            ScriptPlan(t);
            Ev(DuelEv.PatternStart, e.X, e.Y + 2.4 * FightUnit.S, 0, 0, p.Name);
        }

        void ScriptStop(double t, bool finished)
        {
            if (E.Cur == sPat) E.Cur = null;
            E.ChargeLeft = 0;
            sIdleUntil = t + (finished ? sCur?.Recovery ?? 0 : Script.IdleDuration);
            sCur = null; sPat = null; sTell = "None"; sCounterBeat = -1;
            sStages.Clear(); sPending.Clear(); sChargeHit = null;
        }

        void ScriptRun(double dt, double t)
        {
            var e = E;
            var cmds = sCur.Cmds;
            int guard = 0;
            while (sIdx < cmds.Count && guard++ < 64)
            {
                var c = cmds[sIdx];
                if (!sEntered) { sEntered = true; ScriptEnter(c, t); if (e.Cur != sPat) return; }
                if (!ScriptStep(c, dt, t)) break;
                if (e.Cur != sPat) return;
                sIdx++; sEntered = false;
                ScriptPlan(t);
            }
            // 공격의 판정 · 돌진 진행(명령과 따로, 매 틱)
            for (int i = sPending.Count - 1; i >= 0; i--)
            {
                if (t < sPending[i].at) continue;
                var x = sPending[i]; sPending.RemoveAt(i);
                ScriptHitBox(x.h, x.step, x.id);
                if (e.Cur != sPat) return;
            }
            if (e.ChargeLeft > 0)
            {
                double step = Math.Min(e.ChargeLeft, e.ChargeSpeed * dt);
                double nx = Map.MoveX(e.X, e.Y, e.Facing * step, E.Half, E.Height, out bool wall);
                e.ChargeLeft = wall ? 0 : e.ChargeLeft - step;
                e.X = nx;
                if (sChargeHit != null && e.ChargeStep != null) { CheckHit(sChargeId, e.ChargeStep, ScriptBox(sChargeHit)); if (e.Cur != sPat) return; }
            }
            foreach (var a in active.ToList())
            {
                a.left -= dt;
                if (a.left <= 0) active.Remove(a);
                else { CheckHit(a.id, a.step, a.box); if (e.Cur != sPat) return; }
            }
            if (sIdx >= cmds.Count && e.ChargeLeft <= 0 && active.Count == 0 && sPending.Count == 0) ScriptStop(t, true);
        }

        void ScriptEnter(BossTables.Cmd c, double t)
        {
            var e = E;
            sT0 = t;
            switch (c.Command)
            {
                case "Sync":
                {
                    double g = Num(c.P1); if (g <= 0) g = BeatsPerBar;
                    double b = Math.Ceiling(BeatOf(t) / g - 1e-6) * g;
                    sUntil = TimeOfBeat(b);
                    e.CurStart = b;
                    break;
                }
                case "Telegraph": sTell = c.P1; break;
                case "FaceTarget": Face(); break;
                case "Wait": sUntil = t + Num(c.P1); break;
                case "UntilBeat": sUntil = TimeOfBeat(e.CurStart + Num(c.P1)); break;
                case "Attack":
                    sStages.Clear(); sStage = -1;
                    for (int n = 1; n <= c.P1.Length; n++) { if (!Script.Attacks.TryGetValue(c.P1.Substring(0, n), out var a)) break; sStages.Add(a); }
                    break;
                case "Counter":
                    sCtr = false;
                    if (e.CounterReady && !e.InCounter) { Face(); BeginEnemyCounter(t); sCtr = e.InCounter; }
                    sCounterBeat = -1;
                    break;
                case "Leap":
                    e.LeapFromX = e.X; e.LeapToX = P.X; e.LeapToY = Map.SupportBelow(P.X, P.Y + 0.1 * FightUnit.S, E.Half);
                    sPat.Leap = true;
                    Face();
                    break;
                case "Shoot":
                {
                    var s = new PatStep { Kind = HitKind.Projectile, Damage = 7, Speed = U(Num(c.P1) > 0 ? Num(c.P1) : 10) };
                    var keep = sPat.ShotLife;
                    if (Num(c.P2) > 0) sPat.ShotLife = Num(c.P2);
                    Face();
                    FireStep(-1, s);
                    sPat.ShotLife = keep;
                    break;
                }
            }
        }

        /// <summary>명령이 끝났으면 true.</summary>
        bool ScriptStep(BossTables.Cmd c, double dt, double t)
        {
            var e = E;
            switch (c.Command)
            {
                case "Sync": case "Wait": case "UntilBeat": return t >= sUntil;
                case "Approach":
                case "Retreat":
                {
                    bool back = c.Command == "Retreat";
                    double goal = U(Num(c.P1)), max = Num(c.P2), dist = Math.Abs(P.X - e.X);
                    if (t - sT0 >= max || (back ? dist >= goal : dist <= goal)) return true;
                    int dir = Math.Sign(P.X - e.X) * (back ? -1 : 1);
                    if (dir == 0) return true;
                    double x0 = e.X;
                    e.Facing = dir;
                    MoveEnemy(dt, dir * Speed);
                    return Math.Abs(e.X - x0) < 1e-6 && e.Grounded;        // 막혔으면 끝(메인: 벽 · 낭떠러지에서 멈춤)
                }
                case "Attack":
                {
                    if (sStages.Count == 0) return true;                    // 나갈 공격이 없음(메인도 그대로 끝)
                    if (sStage < 0)
                    {
                        if (t - sLastAtkEnd <= ComboReset) return false;    // 앞 공격의 콤보가 풀릴 때까지
                        sStage = 0; ScriptFireStage(0, t); sUntil = t + sStages[0].AttackTime;
                        return false;
                    }
                    if (t < sUntil || e.ChargeLeft > 0) return false;
                    if (sStage + 1 < sStages.Count) { sStage++; ScriptFireStage(sStage, t); sUntil = t + sStages[sStage].AttackTime; return false; }
                    sLastAtkEnd = t;
                    return true;
                }
                case "Counter":
                    if (!sCtr) return true;                                 // 카운터가 차지 않아 자세를 못 잡음
                    return !e.InCounter && e.CtrAtkT < 0;
                case "Leap":
                {
                    double dur = Math.Max(0.05, Num(c.P2)), h = U(Num(c.P1));
                    double k = Math.Min(1, (t - sT0) / dur);
                    e.X = e.LeapFromX + (e.LeapToX - e.LeapFromX) * k;
                    e.Y = e.LeapToY * k + Math.Sin(k * Math.PI) * h;
                    e.Grounded = false; e.Vy = 0;
                    if (k < 1) return false;
                    e.X = e.LeapToX; e.Y = e.LeapToY; e.Grounded = true; sPat.Leap = false;
                    Ev(DuelEv.Land, e.X, e.Y);
                    return true;
                }
                default: return true;                                       // Telegraph · FaceTarget · Shoot · 모르는 명령 = 바로 다음
            }
        }

        // ── 공격 한 단계: 전진(한 번에 / 시간 들여) + 판정(StartTime 뒤 Duration 동안) ──
        void ScriptFireStage(int si, double t)
        {
            var e = E;
            var a = sStages[si];
            int stepIdx = PlanIndexOfNextHit();
            if (stepIdx >= 0) e.DoneSteps.Add(stepIdx);
            double dmg = a.Damage / Math.Max(1e-6, Script.DamageMul);
            if (a.AdvanceTime > 0 && a.AdvanceDistance > 0)
            {
                var h = a.Hits.FirstOrDefault();
                e.ChargeLeft = U(a.AdvanceDistance);
                e.ChargeSpeed = U(a.AdvanceDistance) / a.AdvanceTime;
                e.ChargeStep = new PatStep { Kind = HitKind.Charge, Damage = dmg, Height = h != null ? U(h.Oy + h.H / 2 + Script.BodyCenterY) : 1.5 * FightUnit.S };
                sChargeHit = h; sChargeId = 900 + si;
                Ev(DuelEv.EnemyDash, e.X, e.Y);
                return;
            }
            if (a.AdvanceDistance > 0) e.X = Map.MoveX(e.X, e.Y, e.Facing * U(a.AdvanceDistance), E.Half, E.Height, out _);
            for (int i = 0; i < a.Hits.Count; i++)
            {
                var h = a.Hits[i];
                bool low = h.Oy - h.H / 2 + Script.BodyCenterY < 0.05;
                var s = new PatStep { Kind = low ? HitKind.Low : HitKind.Melee, Damage = dmg / Math.Max(1, a.Hits.Count) };
                sPending.Add((t + h.Start, h, s, 500 + si * 10 + i));
            }
        }

        Box ScriptBox(BossTables.Hit h)
        {
            var e = E;
            double cx = e.X + e.Facing * U(h.Ox), cy = e.Y + U(h.Oy + Script.BodyCenterY);
            return new Box(cx - U(h.W) / 2, cx + U(h.W) / 2, cy - U(h.H) / 2, cy + U(h.H) / 2);
        }

        void ScriptHitBox(BossTables.Hit h, PatStep s, int id)
        {
            var b = ScriptBox(h);
            active.Add(new Active { id = id, step = s, box = b, left = Math.Max(0.02, h.Duration) });
            Ev(DuelEv.Hit, (b.X0 + b.X1) / 2, (b.Y0 + b.Y1) / 2, b.X1 - b.X0, (int)s.Kind);
            CheckHit(id, s, b);
        }

        // ── 앞으로의 박 예상 → 대리 패턴 Steps(예고 원 · 위험 구역 · 예고음이 이것을 본다) ──
        void ScriptPlan(double t)
        {
            if (sCur == null || sPat == null) return;
            sPat.Steps.Clear();
            sCounterBeat = -1;
            double cur = BeatOf(t), origin = E.CurStart;
            for (int i = sIdx; i < sCur.Cmds.Count; i++)
            {
                var c = sCur.Cmds[i];
                bool now = i == sIdx && sEntered;
                switch (c.Command)
                {
                    case "Sync": { double g = Num(c.P1); if (g <= 0) g = BeatsPerBar; cur = now ? BeatOf(sUntil) : Math.Ceiling(cur / g - 1e-6) * g; origin = cur; break; }
                    case "Wait": cur = now ? BeatOf(sUntil) : cur + Num(c.P1) / Beat; break;
                    case "UntilBeat": cur = Math.Max(cur, origin + Num(c.P1)); break;
                    case "Approach": case "Retreat": cur += Math.Max(0, Num(c.P2) - (now ? t - sT0 : 0)) / Beat; break;
                    case "Leap": cur += Math.Max(0, Num(c.P2) - (now ? t - sT0 : 0)) / Beat; break;
                    case "Counter": if (sCounterBeat < 0) sCounterBeat = cur - E.CurStart; break;
                    case "Attack":
                    {
                        if (now) break;                                     // 이미 치는 중 — 남은 단계는 생략
                        for (int n = 1; n <= c.P1.Length; n++)
                        {
                            if (!Script.Attacks.TryGetValue(c.P1.Substring(0, n), out var a)) break;
                            var h = a.Hits.FirstOrDefault();
                            bool charge = a.AdvanceTime > 0;
                            bool low = h != null && h.Oy - h.H / 2 + Script.BodyCenterY < 0.05;
                            sPat.Steps.Add(new PatStep
                            {
                                Beat = cur - E.CurStart,
                                Kind = charge ? HitKind.Charge : low ? HitKind.Low : HitKind.Melee,
                                Reach = charge ? U(a.AdvanceDistance) : h != null ? U(Math.Abs(h.Ox) + h.W / 2) : 2 * FightUnit.S,
                                Lunge = charge ? 0 : U(a.AdvanceDistance),
                                Height = h != null ? U(h.Oy + h.H / 2 + Script.BodyCenterY) : 1.9 * FightUnit.S,
                                Damage = a.Damage / Math.Max(1e-6, Script.DamageMul),
                            });
                            cur += a.AttackTime / Beat;
                        }
                        break;
                    }
                }
            }
            E.DoneSteps.Clear();
        }

        int PlanIndexOfNextHit()
        {
            for (int i = 0; i < sPat.Steps.Count; i++) if (!E.DoneSteps.Contains(i)) return i;
            return -1;
        }

        /// <summary>NextThreat 용: 카운터 예고(Telegraph Counter) 뒤 자세까지 남은 박.</summary>
        bool ScriptCounterTell(out double beatsLeft)
        {
            beatsLeft = 0;
            if (sCur == null || E.Cur != sPat || E.InCounter || sTell != "Counter" || sCounterBeat < 0) return false;
            beatsLeft = Math.Max(0, sCounterBeat - (BeatOf(SongT) - E.CurStart));
            return true;
        }
    }
}
