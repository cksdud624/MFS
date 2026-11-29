using System;
using System.Collections.Generic;
using System.Linq;

namespace Mori.Core.Fight
{
    /// <summary>
    /// 보스 기획 1장의 맵 패턴 — 결투자가 지형을 움직인다(DuelBoss.cs 의 StepDo 확장).
    ///   Lift    대지 올리기: 플레이어가 선 칸의 바닥이 Lead 박 동안 솟아 Beat 에 다 올라옴 → Hold 박 유지 → 내려감. 위에 선 몸은 같이 올라감
    ///   Crush   찍어 누르기: 천장에서 그 칸 바닥(솟은 높이)까지 기둥이 Lead 박 예고 → Beat 에 내리꽂힘(C 관통)
    ///   Launch  팅겨내기: 플레이어 발밑 바닥이 Beat 에 '통' 하고 순간 솟아 플레이어를 띄움(Speed = 띄우는 속도)
    ///   Squeeze 좁히기: Side 0 = 바닥 · 1 = 천장 · 2 = 둘 다. Lead 박 동안 좁혀 Hold 박 유지 → 원래대로. 그동안 다른 패턴과 겹쳐 씀
    ///   Sweep   움직이는 데미지 기둥: 결투자 쪽 끝에서 Beat 에 나와 가로로 쓸고 감. Top = 천장에서 내려온 기둥(아래로 피함), 아니면 바닥 기둥(점프)
    ///   Throw   맵 뽑아 던지기: Lead 박 동안 뽑아 들고 Beat 에 플레이어 쪽으로 빠르게. 배리어 안 통함, 닿는 순간(직전) 카운터를 누르면 파괴(D — 성공 아님)
    /// 값(폭 · 높이 · 박)은 기획서에 없어서 시작값 — 튜닝 패널에서 정한다.
    /// </summary>
    public sealed partial class PatStep
    {
        /// <summary>유지(박) — 대지 · 좁히기.</summary>
        public double Hold;
        /// <summary>좁히기 쪽(0 바닥 · 1 천장 · 2 둘 다) / 쓸기 기둥 위치(1 = 천장).</summary>
        public int Side;
        /// <summary>연속 대지: 처음 칸에서 결투자 반대쪽으로 몇 칸째(−1 = 플레이어 발밑).</summary>
        public int Wave = -1;
        /// <summary>맵 전체(연속 팅겨내기).</summary>
        public bool Full;
    }

    public sealed partial class Hazard
    {
        /// <summary>쓸기 기둥이 천장에서 내려옴(아래 끝 = Ceil − HalfH).</summary>
        public bool Top;
        /// <summary>바닥 기둥 · 던진 맵의 아래 끝 높이(U).</summary>
        public double Base;
        /// <summary>닿기 직전 카운터를 누르면 부서짐(던진 맵 — D).</summary>
        public bool Break;
        /// <summary>찌르는 기둥: Base(바닥 또는 천장)에서 Len 만큼 순식간에 뻗었다 들어감. Up = 바닥에서 위로.</summary>
        public bool Spike, Up;
        public double Len;
        /// <summary>쓸기 기둥이 솟아나는 시간(초) — 0 = 처음부터 다 나와 있음.</summary>
        public double Grow;
        /// <summary>유도탄 선회력 배율(0 = 1).</summary>
        public double TurnMul;
    }

    public sealed partial class Duel
    {
        sealed class Lift
        {
            public double X0, X1, H, T0, T1, T2, T3, LaunchV, Bounce, CeilRef;
            public bool Launch, Launched, Has, Pull;
            /// <summary>천장 쪽: 천장에서 아래로 내려오는 덩어리(CeilRef − H ~ CeilRef).</summary>
            public bool Top;
            public Box Cur;
        }

        readonly List<Lift> lifts = new List<Lift>();
        // 천장 좁히기
        bool ceilOn, ceilOpen0;
        double ceil0, ceilTo, ceilT0, ceilT1, ceilT2, ceilT3;
        // 연속 대지: 패턴마다 처음 칸 · 방향
        Pattern waveFor; double waveStart = double.NaN, waveX0; int waveDir = 1;
        /// <summary>마지막 팅겨내기가 천장 쪽이었는지 — 뒤따르는 찌르기는 그 반대쪽(천장이면 바닥, 바닥이면 천장)에서.</summary>
        bool lastLaunchTop;

        /// <summary>천장이 내려와 있는지(화면에 천장 띠를 그림).</summary>
        public bool CeilShown => ceilOn;
        public bool Squeezed => ceilOn || lifts.Any(l => !l.Top && !l.Launch && l.X1 - l.X0 >= Map.HalfW * 1.9);

        /// <summary>좁히기가 이미 걸려 있으면 또 고르지 않는다(PickPattern).</summary>
        bool BossPickOk(Pattern p) => !(Squeezed && p.Steps.Any(s => s.Do == StepDo.Squeeze));

        double Seg(PatStep s, out double half)
        {
            half = Math.Max(0.3 * FightUnit.S, s.Reach / 2);
            if (s.Wave < 0) return Math.Max(-Map.HalfW + half, Math.Min(Map.HalfW - half, P.X));
            var e = E;
            if (waveFor != e.Cur || waveStart != e.CurStart)
            {
                waveFor = e.Cur; waveStart = e.CurStart;
                waveX0 = P.X; waveDir = P.X >= e.X ? 1 : -1;
            }
            return Math.Max(-Map.HalfW + half, Math.Min(Map.HalfW - half, waveX0 + waveDir * s.Wave * half * 2));
        }

        bool FireMapStep(int i, PatStep s)
        {
            var e = E;
            double at = TimeOfBeat(e.CurStart + s.Beat), now = SongT;
            switch (s.Do)
            {
                case StepDo.Lift:
                {
                    double cx = Seg(s, out double half);
                    lifts.Add(new Lift { X0 = cx - half, X1 = cx + half, H = s.Height, T0 = now, T1 = Math.Max(now + 0.02, at), T2 = at + s.Hold * Beat, T3 = at + s.Hold * Beat + Math.Max(0.1, Beat), Bounce = T.LiftBounce, Pull = true });
                    Ev(DuelEv.MapStrike, cx, 0, (int)MapKind.Walls, s.Off ? 1 : 0);
                    return true;
                }
                case StepDo.Launch:
                {
                    // 바닥이 ‘통’ 솟아 띄움(Side 0) 또는 천장이 ‘쿵’ 내려와 바닥으로 내리누름(Side 1) · −1 = 무작위. Full = 맵 전체
                    bool top = s.Side < 0 ? Rnd() < 0.5 : s.Side == 1;
                    double x0, x1;
                    if (s.Full) { x0 = -Map.HalfW; x1 = Map.HalfW; }
                    else { double cx = Seg(s, out double half); x0 = cx - half; x1 = cx + half; }
                    double hh = s.Height;
                    if (top) hh = Math.Max(1 * FightUnit.S, Map.Ceil - (LandY(P.X, P.Y) + 2.4 * FightUnit.S));     // 천장 덩어리: 바닥 위 2.4칸까지 내려옴
                    double up = Math.Max(now + 0.02, at);
                    lastLaunchTop = top;
                    lifts.Add(new Lift { X0 = x0, X1 = x1, H = hh, Top = top, CeilRef = Map.Ceil, T0 = Math.Max(now, up - 0.08), T1 = up, T2 = up + Math.Max(0.1, s.Hold * Beat), T3 = up + Math.Max(0.1, s.Hold * Beat) + 0.25, Launch = true, LaunchV = s.Speed, Pull = !top });
                    return true;
                }
                case StepDo.Crush:
                {
                    double cx = Seg(s, out double half);
                    double y0 = Math.Min(Map.Ceil - 0.5 * FightUnit.S, LiftTopAt(cx, at));
                    AddSpike(cx, half, Map.Ceil, Map.Ceil - y0, false, now, at, s.Off, StepDamage(s));       // 천장에서 솟은 바닥까지 찍어 누름
                    return true;
                }
                case StepDo.Squeeze:
                {
                    double hold = Math.Max(1, s.Hold) * Beat, rise = Math.Max(0.1, at - now);
                    if (s.Side == 0 || s.Side == 2)
                        lifts.Add(new Lift { X0 = -Map.HalfW, X1 = Map.HalfW, H = s.Height, T0 = now, T1 = now + rise, T2 = now + rise + hold, T3 = now + rise + hold + rise });
                    if (s.Side == 1 || s.Side == 2)
                    {
                        if (!ceilOn) { ceil0 = Map.Ceil; ceilOpen0 = Map.OpenTop; }
                        ceilOn = true;
                        Map.OpenTop = false;
                        double floorH = s.Side == 2 ? s.Height : 0, drop = s.Side == 1 ? s.Height : s.Lunge;     // 둘 다: Height = 바닥, Lunge = 천장
                        ceilTo = Math.Max(floorH + P.Height * 2.2, ceil0 - drop);                                 // 몸 두 배 남짓은 남긴다
                        ceilT0 = now; ceilT1 = now + rise; ceilT2 = now + rise + hold; ceilT3 = now + rise + hold + rise;
                    }
                    Ev(DuelEv.Evade, e.X, e.Y + 2.4 * FightUnit.S, 0, 0, s.Side == 0 ? "바닥이 올라온다" : s.Side == 1 ? "천장이 내려온다" : "좁혀진다");
                    return true;
                }
                case StepDo.Sweep:
                {
                    int side = e.X >= P.X ? 1 : -1;
                    bool top = s.Side < 0 ? Rnd() < 0.5 : s.Side == 1;                        // −1 = 위 · 아래 무작위
                    double floorH = FloorH(at);                                              // 바닥이 올라와 있으면 그 위 기준
                    double topLen = Map.Ceil - (floorH + 2.8 * FightUnit.S);                // 천장 기둥 아래 끝 = 바닥 + 2.8칸(서 있으면 지나감)
                    if (top && topLen < 0.5 * FightUnit.S) top = false;                     // 너무 좁으면 바닥 기둥으로
                    var h = new Hazard
                    {
                        Kind = MapKind.Walls, SpawnT = now, ArmT = at, Dir = -side, X = side * Map.HalfW, Vx = -side * s.Speed,
                        Half = Math.Max(0.2 * FightUnit.S, s.Reach / 2), HalfH = top ? topLen : Math.Min(s.Height, 1.4 * FightUnit.S), Top = top, Base = top ? 0 : floorH, Off = s.Off, Dmg = StepDamage(s), Grow = 0.08,
                    };
                    Hazards.Add(h);
                    return true;
                }
                case StepDo.Throw:
                {
                    Face();
                    int dir = e.Facing;
                    var h = new Hazard
                    {
                        Kind = MapKind.Walls, SpawnT = now, ArmT = at, Dir = dir, X = e.X + dir * (E.Half + s.Reach / 2), Vx = dir * s.Speed,
                        Half = Math.Max(0.2 * FightUnit.S, s.Reach / 2), HalfH = s.Height, Base = FloorH(at) + 0.15 * FightUnit.S, Break = true, Off = s.Off, Dmg = StepDamage(s),
                    };
                    Hazards.Add(h);
                    Ev(DuelEv.Evade, e.X, e.Y + 2.4 * FightUnit.S, 0, 0, "맵을 뽑는다!");
                    return true;
                }
            }
            return false;
        }

        /// <summary>바닥 전체가 올라온 높이(대지 좁히기).</summary>
        double FloorH(double t)
        {
            double best = 0;
            foreach (var l in lifts) if (!l.Top && !l.Launch && l.X1 - l.X0 >= Map.HalfW * 1.9) best = Math.Max(best, LiftH(l, t));
            return best;
        }

        /// <summary>지형이 바뀐 뒤 몸이 솟은 바닥 안에 묻히거나 결투장 밖으로 나가지 않게(넉백 · 카운터 뒤 포함).</summary>
        void KeepInside(Fighter f)
        {
            f.X = Math.Max(-Map.HalfW + f.Half, Math.Min(Map.HalfW - f.Half, f.X));
            if (f.Y < 0) f.Y = 0;
            foreach (var l in lifts)
            {
                if (!l.Has) continue;
                var b = l.Cur;
                if (f.X + f.Half > b.X0 && f.X - f.Half < b.X1 && f.Y < b.Y1 - 1e-4 && f.Y + f.Height > b.Y0)
                {
                    if (l.Top) { f.Y = Math.Max(0, b.Y0 - f.Height); if (f.Vy > 0) f.Vy = 0; continue; }     // 천장 덩어리에 끼면 아래로
                    f.Y = b.Y1;                                     // 묻혔으면 윗면으로
                    if (f.Vy < 0) f.Vy = 0;
                    f.Grounded = true;
                }
            }
            if (!Map.OpenTop && f.Y + f.Height > Map.Ceil) { f.Y = Math.Max(0, Map.Ceil - f.Height); if (f.Vy > 0) f.Vy = 0; }
        }

        double LiftTopAt(double x, double t)
        {
            double best = 0;
            foreach (var l in lifts) if (!l.Top && x > l.X0 && x < l.X1) best = Math.Max(best, LiftH(l, t));
            return best;
        }

        static double LiftH(Lift l, double t)
        {
            if (t <= l.T0 || t >= l.T3) return 0;
            if (t < l.T1) return l.H * (t - l.T0) / Math.Max(1e-4, l.T1 - l.T0);
            if (t <= l.T2) return l.H;
            return l.H * (1 - (t - l.T2) / Math.Max(1e-4, l.T3 - l.T2));
        }

        /// <summary>Tick 에서 매 틱: 솟는 바닥(Solids 에 넣었다 뺌) · 위에 선 몸 같이 올리기 · 팅겨내기 · 천장.</summary>
        void TickTerrain(double dt, double t)
        {
            for (int i = lifts.Count - 1; i >= 0; i--)
            {
                var l = lifts[i];
                double oldH = l.Has ? (l.Top ? l.CeilRef - l.Cur.Y0 : l.Cur.Y1) : 0, h = LiftH(l, t);
                if (l.Has) { Map.Solids.Remove(l.Cur); l.Has = false; }
                if (t >= l.T3) { lifts.RemoveAt(i); continue; }
                if (h > 1e-4)
                {
                    l.Cur = l.Top ? new Box(l.X0, l.X1, l.CeilRef - h, l.CeilRef) : new Box(l.X0, l.X1, 0, h);
                    Map.Solids.Add(l.Cur);
                    l.Has = true;
                }
                bool rising = h > oldH + 1e-6, falling = h < oldH - 1e-6;
                if (!l.Top)
                {
                    if (rising)
                    {
                        if (l.Pull) PullDown(P, l, h);              // 솟는 동안 위에 떠 있던 몸을 바닥 쪽으로 끌어당김(점프로 못 피함)
                        Carry(P, l, oldH, h);
                        Carry(E, l, oldH, h);
                    }
                    else if (falling) StickDown(P, l, oldH, h);     // 내려갈 때도 붙어서 같이 끌려 내려감
                }
                else if (rising) { Press(P, l, h); Press(E, l, h); }  // 천장 덩어리가 내리누름
                if (!l.Launched && t >= l.T1 && (l.Launch || l.Bounce > 0))
                {
                    l.Launched = true;
                    Ev(DuelEv.MapStrike, (l.X0 + l.X1) / 2, l.Top ? l.CeilRef - h : h, (int)MapKind.Walls, 0);
                    bool inX = P.X + P.Half > l.X0 && P.X - P.Half < l.X1 && !P.EventLock;
                    if (inX && !l.Top && Math.Abs(P.Y - h) < 0.3 * FightUnit.S)
                    {
                        P.Vy = l.Launch ? l.LaunchV : l.Bounce; P.Grounded = false;     // ‘통’ 하고 튀어오름
                        Ev(DuelEv.Evade, P.X, P.Y + 2 * FightUnit.S, 0, 0, "튕겨졌다!");
                    }
                    else if (inX && l.Top)
                    {
                        P.Vy = -Math.Abs(l.LaunchV); P.Grounded = false;               // ‘쿵’ 하고 바닥으로 내리꽂힘
                        Ev(DuelEv.Evade, P.X, P.Y + 2 * FightUnit.S, 0, 0, "눌렸다!");
                    }
                }
            }
            if (lifts.Count > 0 || ceilOn) { KeepInside(P); if (!(E.Cur != null && (E.Cur.Air || E.Cur.Leap) && !E.Grounded)) KeepInside(E); }
            if (ceilOn)
            {
                double k = t < ceilT1 ? (t - ceilT0) / Math.Max(1e-4, ceilT1 - ceilT0) : t <= ceilT2 ? 1 : 1 - (t - ceilT2) / Math.Max(1e-4, ceilT3 - ceilT2);
                k = Math.Max(0, Math.Min(1, k));
                Map.Ceil = ceil0 + (ceilTo - ceil0) * k;
                if (t >= ceilT3) { ceilOn = false; Map.Ceil = ceil0; Map.OpenTop = ceilOpen0; }
                else { Squash(P); Squash(E); }
            }
        }

        void Carry(Fighter f, Lift l, double oldH, double h)
        {
            if (!(f.X + f.Half > l.X0 && f.X - f.Half < l.X1)) return;
            if (f.Y < oldH - 0.2 * FightUnit.S || f.Y >= h) return;
            f.Y = h;
            if (f.Vy < 0) f.Vy = 0;
            f.Grounded = true;
        }

        void PullDown(Fighter f, Lift l, double h)
        {
            if ((f == P && P.EventLock) || !(f.X + f.Half > l.X0 && f.X - f.Half < l.X1)) return;
            if (f.Y <= h + 1e-4 || f.Y > h + 6 * FightUnit.S) return;
            f.Vy = Math.Min(f.Vy, -Math.Abs(T.LiftPull));
            f.Grounded = false;
        }

        void StickDown(Fighter f, Lift l, double oldH, double h)
        {
            if (!(f.X + f.Half > l.X0 && f.X - f.Half < l.X1)) return;
            if (Math.Abs(f.Y - oldH) > 0.05 * FightUnit.S || f.Vy > 0) return;
            f.Y = h; f.Vy = 0; f.Grounded = true;
        }

        void Press(Fighter f, Lift l, double h)
        {
            if (!(f.X + f.Half > l.X0 && f.X - f.Half < l.X1)) return;
            double bottom = l.CeilRef - h;
            if (f.Y + f.Height <= bottom) return;
            f.Y = Math.Max(Map.SupportBelow(f.X, f.Y, f.Half), bottom - f.Height);
            if (f.Vy > 0) f.Vy = 0;
        }

        void Squash(Fighter f)
        {
            if (f.Y + f.Height <= Map.Ceil) return;
            f.Y = Math.Max(Map.SupportBelow(f.X, f.Y, f.Half), Map.Ceil - f.Height);
            if (f.Vy > 0) f.Vy = 0;
        }

        // ── 찌르는 데미지 기둥 ──
        const double SpikeOut = 0.06, SpikeIn = 0.12;

        void AddSpike(double x, double half, double baseY, double len, bool up, double spawn, double at, bool off, double dmg)
        {
            // 무빙으로 피할 시간 보장: 기둥 폭 밖으로 걸어 나갈 시간보다 예고가 짧으면 다음 반박으로 미룬다
            double need = (half + P.Half + 0.3 * FightUnit.S) / Math.Max(0.1 * FightUnit.S, T.MoveSpeed) + 0.08;
            if (at - spawn < need) at = TimeOfBeat(Math.Ceiling(BeatOf(spawn + need) * 2 - 1e-6) / 2);
            var h = new Hazard { Kind = MapKind.Columns, Spike = true, Up = up, X = x, Half = half, Base = baseY, Len = Math.Max(0.3 * FightUnit.S, len), SpawnT = spawn, ArmT = at, Off = off, Dmg = dmg };
            h.EndT = at + SpikeOut + T.ColActive;
            h.Y = up ? baseY + h.Len / 2 : baseY - h.Len / 2; h.HalfH = h.Len / 2;
            Hazards.Add(h);
        }

        /// <summary>찌르는 기둥이 지금 얼마나 뻗었는지(0 ~ 1).</summary>
        public static double SpikeK(Hazard h, double t)
        {
            if (t < h.ArmT) return 0;
            if (t < h.ArmT + SpikeOut) return (t - h.ArmT) / SpikeOut;
            if (t <= h.EndT) return 1;
            return Math.Max(0, 1 - (t - h.EndT) / SpikeIn);
        }

        /// <summary>찌르는 기둥의 지금 판정(화면도 이것으로 그림).</summary>
        public static Box SpikeBox(Hazard h, double t)
        {
            double l = h.Len * SpikeK(h, t);
            return h.Up ? new Box(h.X - h.Half, h.X + h.Half, h.Base, h.Base + l) : new Box(h.X - h.Half, h.X + h.Half, h.Base - l, h.Base);
        }

        void TickSpike(Hazard h, double t)
        {
            if (t < h.ArmT) return;
            if (!h.Struck) { h.Struck = true; Ev(DuelEv.MapStrike, h.X, h.Up ? h.Base : h.Base - h.Len, (int)MapKind.Columns, h.Off ? 1 : 0); }
            if (t > h.EndT + SpikeIn) { h.Dead = true; return; }
            if (!h.Hit && t <= h.EndT && SpikeK(h, t) > 0.05) HazardHit(h, SpikeBox(h, t), "옆으로 빠지기!");
        }

        /// <summary>쓸기 기둥 · 던진 맵의 지금 판정(솟아나는 중이면 그만큼만).</summary>
        Box WallBox(Hazard h, double t)
        {
            double len = h.HalfH;
            if (h.Grow > 0) len *= Math.Max(0, Math.Min(1, (t - h.ArmT) / h.Grow));
            return h.Top ? new Box(h.X - h.Half, h.X + h.Half, Map.Ceil - len, Map.Ceil) : new Box(h.X - h.Half, h.X + h.Half, h.Base, h.Base + len);
        }

        /// <summary>플레이어 쪽으로 찍을 때의 착지 높이 = 플레이어 발밑 면(그 위에 있는 얇은 발판 · 지형은 뚫고 지나감).</summary>
        public double LandY(double x, double y) => Map.SupportBelow(x, y + 0.1 * FightUnit.S, E.Half);

        /// <summary>착지 자리가 얇은 기둥(폭 1.2U 이하)에 걸리면 옆으로 비켜 착지.</summary>
        double LandX(double x, double y)
        {
            foreach (var s in Map.Solids)
            {
                if (!(x + E.Half > s.X0 && x - E.Half < s.X1) || s.Y1 <= y + 0.05 * FightUnit.S) continue;
                if (s.X1 - s.X0 <= 1.2 * FightUnit.S) x = x < s.Cx ? s.X0 - E.Half - 1e-3 : s.X1 + E.Half + 1e-3;
            }
            return Math.Max(-Map.HalfW + E.Half, Math.Min(Map.HalfW - E.Half, x));
        }

        /// <summary>던진 맵: 닿기 직전(파괴 창 안)에 카운터를 눌렀으면 부순다. true = 부서짐.</summary>
        bool TryBreak(Hazard h, Box b)
        {
            if (!h.Break || !b.Overlaps(P.Hurtbox)) return false;
            if (SongT - ctrPressT > Math.Max(0, T.ThrowBreakWin)) return false;
            h.Dead = true;
            ctrConnected = true;
            Ev(DuelEv.Nullified, h.X, h.Base + h.HalfH / 2, 0, 0, "파괴!");
            return true;
        }
    }
}
