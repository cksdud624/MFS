using System;
using System.Collections.Generic;
using System.Linq;

namespace Mori.Core.Fight
{
    /// <summary>타격 하나가 하는 일. Hit = 보통 타격(Kind 대로), 나머지 = 보스 기획(1장 결투자) 동작.</summary>
    public enum StepDo
    {
        Hit,
        Missile,    // 유도탄 하나: 따라오다 방향 고정 → 바닥 · 벽 · 천장에 박혔다 사라짐. 카운터 배리어에 막히기만 함(B)
        Bomb,       // 기둥 폭격 하나: 플레이어 발밑에 Lead 박 예고 → Beat 에 내리꽂힘. 카운터 · 배리어 관통(C)
        Dive,       // 공중 내려찍기: Lead 박 동안 플레이어가 있는 칸(왼 · 가운데 · 오른)으로 내리꽂혀 Beat 에 착지
        Lift, Crush, Launch, Squeeze, Sweep, Throw,      // 맵 패턴(DuelMap.cs)
    }

    public sealed partial class PatStep
    {
        public StepDo Do = StepDo.Hit;
        /// <summary>Beat 보다 이만큼(박) 먼저 시작 — 폭격 예고 · 내려찍기 강하.</summary>
        public double Lead;
        /// <summary>돌진: 플레이어 앞 이 거리(U)에서 멈춤(0 = Reach 만큼 고정 돌진).</summary>
        public double StopShort;
        /// <summary>돌진: 다음 타격 박에 딱 도착하도록 속도를 맞춤.</summary>
        public bool Fit;
        /// <summary>판정을 몸 가운데 기준 양쪽으로(착지 충격).</summary>
        public bool Around;
        /// <summary>반박(정박 사이)에 나오는 것 — 소리 · 색이 다름(범위 · 데미지는 같음).</summary>
        public bool Off;
    }

    public sealed partial class Pattern
    {
        /// <summary>공중 패턴: 떠올라 플레이어 위를 따라다니다(폭격) Dive 로 내려옴.</summary>
        public bool Air;
        /// <summary>내려찍기 착지점 = 플레이어가 있는 칸(결투장 왼 · 가운데 · 오른 3칸의 가운데).</summary>
        public bool Lane;
        /// <summary>페이크: 다른 패턴인 척(이름 · 위험 구역) 반박 어긋나게 보이다가 박에 카운터.</summary>
        public bool Fake;
        /// <summary>페이크의 가짜 타격 박 어긋남(박) — −0.5 = 진짜 카운터보다 반박 먼저.</summary>
        public double FakeShift = -0.5;
        /// <summary>도약 · 내려찍기가 체공 중에도 플레이어를 따라감(착지 = 플레이어 발밑, 얇은 지형은 뚫음).</summary>
        public bool Home;
        /// <summary>맵 패턴: 결투자가 자기 쪽 끝 위로 떠올라 자리를 비켜 준다(공중 체공 · Air 와 같이).</summary>
        public bool Perch;
        /// <summary>콤보: 이 패턴 뒤에 이어 쓰기 좋은 패턴 Id(보스 1장 · 튜닝 ‘콤보 짝 우선’ 배로 더 자주).</summary>
        public string[] Combo;
        /// <summary>패턴 세트 이름(튜닝 탭 묶음).</summary>
        public string Set = "기본";

        const double U = FightUnit.S;
        static PatStep M(double beat, bool off, double dmg) => new PatStep { Beat = beat, Do = StepDo.Missile, Kind = HitKind.Projectile, Off = off, Damage = dmg, Speed = 0 };      // 속도 0 = 킷 유도 미사일 속도(튜닝 › 유도 미사일 › 속도)
        /// <summary>찌르는 기둥 폭격. side 0 = 천장에서 플레이어 발밑까지 내리찌름 · 2 = 바닥에서 위로 찌름(len = 길이).</summary>
        static PatStep B(double beat, bool off, double lead = 0.5, int side = 0, double len = 0) => new PatStep { Beat = beat, Do = StepDo.Bomb, Kind = HitKind.Projectile, Off = off, Lead = lead, Side = side, Height = len, Reach = 1.8 * U, Damage = 10 };
        // 맵 패턴 조각(DuelMap.cs)
        static PatStep Sw(double beat, bool top) => new PatStep { Beat = beat, Do = StepDo.Sweep, Kind = top ? HitKind.Melee : HitKind.Low, Side = -1,     // −1 = 나올 때 위 · 아래 무작위
            Lead = 0.75, Reach = 1.0 * U, Height = top ? 2.8 * U : 1.4 * U, Speed = 14 * U, Damage = 11 };     // 바닥 = 점프로 넘는 높이 · 천장 = 서 있으면 지나감
        static PatStep Lf(double beat, int wave, double lead, double w, double h, double hold) => new PatStep { Beat = beat, Do = StepDo.Lift, Kind = HitKind.Projectile, Wave = wave, Lead = lead, Reach = w, Height = h, Hold = hold };
        static PatStep Cr(double beat, int wave, double lead, double w) => new PatStep { Beat = beat, Do = StepDo.Crush, Kind = HitKind.Projectile, Wave = wave, Lead = lead, Reach = w, Damage = 14 };
        static PatStep Ln(double beat, int side = -1, bool full = false) => new PatStep { Beat = beat, Do = StepDo.Launch, Kind = HitKind.Low, Lead = 0.125, Reach = 6 * U, Height = 1.4 * U, Speed = 19 * U, Hold = 0.5, Side = side, Full = full };
        static PatStep Sq(int side, double h, double ceilDrop = 0) => new PatStep { Beat = 2, Do = StepDo.Squeeze, Kind = HitKind.Projectile, Side = side, Lead = 0.5, Height = h, Lunge = ceilDrop, Hold = 16 };
        static PatStep Th(double beat) => new PatStep { Beat = beat, Do = StepDo.Throw, Kind = HitKind.Low, Lead = 0.5, Reach = 2.0 * U, Height = 1.6 * U, Speed = 28 * U, Damage = 14 };      // 점프로 넘을 수 있는 높이

        /// <summary>
        /// 보스 기획 1장 결투자(보스 패턴 기획서). 박은 패턴 시작(마디 첫 박)부터. 카운터 관계 = A 성공 · B 막기만 · C 관통 · D 타이밍 파괴.
        /// 기획서에 박 · 횟수 · 데미지가 없어서 시작값(어렵게 — 범위 · 속도 높게, 예고 짧게) — 튜닝 패널(결투자 패턴)에서 바꾸면서 정한다.
        /// </summary>
        public static readonly List<Pattern> BOSS1 = new List<Pattern>
        {
            // A: 배리어 돌진(닿으면 데미지) → 다음 박에 플레이어 앞에 딱 도착하며 베기
            new Pattern { Id = "b1.dashslash", Set = "보스 1장", Name = "돌진하며 베기", Hint = "1박 반부터 배리어 돌진 → 2박에 도착해 베기 — 카운터 가능", MinD = 2.5 * U, MaxD = 14 * U, Pref = 8 * U, Weight = 1, Charge = true, Combo = new[] { "b1.twin", "b1.chargectr", "b1.fake" },
                Steps = { new PatStep { Beat = 1.5, Kind = HitKind.Charge, StopShort = 4.5 * U, Fit = true, Reach = 9 * U, Height = 2.0 * U, Damage = 10, Speed = 30 * U },
                          new PatStep { Beat = 2, Reach = 3.2 * U, Lunge = 1.2 * U, Height = 2.2 * U, Damage = 15 } } },
            // A: 전진하며 두 번(반박 간격)
            new Pattern { Id = "b1.twin", Set = "보스 1장", Name = "2단 베기", Hint = "2 · 2박 반 — 크게 밀고 들어오며 두 번", MinD = 0, MaxD = 6.5 * U, Pref = 2.6 * U, Weight = 1.2, ApproachMul = 1.5, Combo = new[] { "b1.dashslash", "b1.leap", "b1.fake" },
                Steps = { new PatStep { Beat = 2, Reach = 3.0 * U, Lunge = 1.8 * U, Height = 2.2 * U, Damage = 11 }, new PatStep { Beat = 2.5, Reach = 3.3 * U, Lunge = 2.2 * U, Height = 2.2 * U, Damage = 13 } } },
            // B: 정박 + 반박으로 쏟아냄
            new Pattern { Id = "b1.barrage", Set = "보스 1장", Name = "유도탄 대량", Hint = "2박부터 정박 · 반박 8발 — 무빙(카운터 배리어로 막기만)", MinD = 2 * U, MaxD = 40 * U, Pref = 8 * U, Weight = 0.9, Ranged = true, Combo = new[] { "b1.bomb", "b1.leap" },
                Steps = { M(2, false, 8), M(2.5, true, 8), M(3, false, 8), M(3.5, true, 8), M(4, false, 8), M(4.5, true, 8), M(5, false, 8), M(5.5, true, 8) } },
            // B: 정박 3발(빠르게 꺾임)
            new Pattern { Id = "b1.missiles", Set = "보스 1장", Name = "유도탄 소량", Hint = "2 · 3 · 4박 — 무빙(카운터 배리어로 막기만)", MinD = 2 * U, MaxD = 40 * U, Pref = 8 * U, Weight = 1, Ranged = true, Combo = new[] { "b1.leap", "b1.dashslash", "b1.twin" },
                Steps = { M(2, false, 10), M(3, false, 10), M(4, false, 10) } },
            // C: 떠올라 정박 · 반박으로 플레이어 발밑을 내리찌름(움직임을 앞질러) → 공중 내려찍기(A)
            new Pattern { Id = "b1.bomb", Set = "보스 1장", Name = "폭격", Hint = "떠올라 2박부터 정박 · 반박 10번 내리찌름(카운터 · 배리어 관통 — 앞질러 찌름) → 7박에 플레이어에게 내려찍기(카운터 가능)", MinD = 0, MaxD = 40 * U, Pref = 6 * U, Weight = 0.8, Air = true, MinPhase = 1, Combo = new[] { "b1.twin", "b1.dashslash" },
                Steps = { B(2, false), B(2.5, true), B(3, false), B(3.5, true), B(4, false), B(4.5, true), B(5, false), B(5.5, true), B(6, false), B(6.5, true),
                          new PatStep { Beat = 7, Do = StepDo.Dive, Lead = 0.75, Kind = HitKind.Melee, Damage = 0 },
                          new PatStep { Beat = 7, Around = true, Reach = 1.8 * U, Lunge = 0, Height = 2.2 * U, Damage = 16 },
                          new PatStep { Beat = 7, Around = true, Kind = HitKind.Low, Reach = 5.5 * U, Lunge = 0, Height = 0.9 * U, Damage = 10 } } },
            // 기존 카운터와 같음 + 제자리(포지션 락)
            new Pattern { Id = "b1.chargectr", Set = "보스 1장", Name = "차징 카운터", Hint = "제자리에 서서 박에 카운터 자세 — 그때 때리면 반격당함", MinD = 0, MaxD = 6 * U, Pref = 2.2 * U, Weight = 0.7, Counter = true, ApproachMul = 0, Combo = new[] { "b1.twin", "b1.dashslash" } },
            // A: 앞으로 도약 → 체공 중에도 플레이어를 따라가 착지(얇은 지형은 뚫고)
            new Pattern { Id = "b1.leap", Set = "보스 1장", Name = "도약 내려찍기", Hint = "뛰어올라 플레이어를 따라가 2박에 착지 — 끝까지 쫓아오므로 박에 맞춰 대쉬 · 카운터", MinD = 2 * U, MaxD = 13 * U, Pref = 6 * U, Weight = 1, Leap = true, Home = true, LeapBeats = 0.75, LeapHeight = 5.5 * U, Combo = new[] { "b1.twin", "b1.fake", "b1.missiles" },
                Steps = { new PatStep { Beat = 2, Reach = 1.8 * U, Lunge = 0, Height = 2.2 * U, Damage = 16 }, new PatStep { Beat = 2, Kind = HitKind.Low, Reach = 5.5 * U, Lunge = 0, Height = 0.9 * U, Damage = 10 } } },
            // 다른 패턴인 척(반박 어긋남) → 박에 카운터
            new Pattern { Id = "b1.fake", Set = "보스 1장", Name = "페이크", Hint = "다른 패턴 이름 · 위험 구역을 반박 먼저 보이다가 박에 카운터 — 직전 진짜 신호(번쩍 · 금속음)", MinD = 0, MaxD = 6 * U, Pref = 2.2 * U, Weight = 0.6, Counter = true, Fake = true, Combo = new[] { "b1.twin", "b1.dashslash" } },

            // ── 맵 패턴(지형을 움직임 · DuelMap.cs) — 데미지 기둥은 모두 찌르는 공격, C(카운터 · 배리어 관통) ──
            new Pattern { Id = "b1.sweep", Set = "보스 1장", Name = "움직이는 데미지 기둥", Hint = "결투자가 자기 쪽 끝 위로 떠올라 2 ~ 6박에 바닥 · 천장 기둥을 무작위로 쓸어 보냄(위위 · 아래아래 …) — 바닥 = 점프, 천장 = 서 있기", MinD = 0, MaxD = 40 * U, Pref = 8 * U, Weight = 0.8, Ranged = true, ApproachMul = 0, Air = true, Perch = true,
                Combo = new[] { "b1.missiles", "b1.leap" },
                Steps = { Sw(2, false), Sw(3, true), Sw(4, false), Sw(5, true), Sw(6, false) } },
            new Pattern { Id = "b1.lift", Set = "보스 1장", Name = "대지 올리기", Hint = "2박에 발밑 넓은 바닥이 순식간에 솟음 → 3박 반에 천장 기둥이 찍어 누름 — 그 전에 뛰어내리기", MinD = 0, MaxD = 40 * U, Pref = 8 * U, Weight = 0.7, Ranged = true, ApproachMul = 0, Air = true, Perch = true, Combo = new[] { "b1.missiles", "b1.bomb" },
                Steps = { Lf(2, 0, 0.25, 6 * U, 4 * U, 2), Cr(3.5, 0, 0.5, 7 * U) } },
            new Pattern { Id = "b1.liftwave", Set = "보스 1장", Name = "연속 대지 올리기", Hint = "발밑부터 결투자 반대쪽으로 정박 · 반박 파도 → 반박마다 천장 기둥", MinD = 0, MaxD = 40 * U, Pref = 8 * U, Weight = 0.6, Ranged = true, ApproachMul = 0, MinPhase = 1, Air = true, Perch = true, Combo = new[] { "b1.barrage", "b1.leap" },
                Steps = { Lf(2, 0, 0.25, 5 * U, 3.5 * U, 1.5), Lf(2.5, 1, 0.25, 5 * U, 3.5 * U, 1.5), Lf(3, 2, 0.25, 5 * U, 3.5 * U, 1.5),
                          Lf(3.5, 3, 0.25, 5 * U, 3.5 * U, 1.5), Lf(4, 4, 0.25, 5 * U, 3.5 * U, 1.5), Lf(4.5, 5, 0.25, 5 * U, 3.5 * U, 1.5),
                          Cr(2.5, 0, 0.5, 5 * U), Cr(3.5, 2, 0.5, 5 * U), Cr(4.5, 4, 0.5, 5 * U) } },
            new Pattern { Id = "b1.launch", Set = "보스 1장", Name = "대지 올려 팅겨내기", Hint = "2박에 발밑 바닥이 ‘통’ 솟아 띄우거나 천장이 ‘쿵’ 내리누름(무작위) → 반박 뒤 그 반대쪽에서 찌름 — 대쉬로 빠지기", MinD = 0, MaxD = 40 * U, Pref = 8 * U, Weight = 0.7, Ranged = true, ApproachMul = 0, Air = true, Perch = true, Combo = new[] { "b1.leap", "b1.bomb" },
                Steps = { Ln(2), B(2.5, false, 0.5, 3, 8 * U) } },
            new Pattern { Id = "b1.launchx", Set = "보스 1장", Name = "연속 대지 올려 팅겨내기", Hint = "2 · 3 · 4박에 맵 전체 바닥이 ‘통’ 솟아 띄움 → 반박마다 천장에서 떨어질 자리를 찌름", MinD = 0, MaxD = 40 * U, Pref = 8 * U, Weight = 0.5, Ranged = true, ApproachMul = 0, MinPhase = 1, Air = true, Perch = true, Combo = new[] { "b1.leap", "b1.missiles" },
                Steps = { Ln(2, 0, true), Ln(3, 0, true), Ln(4, 0, true), B(2.5, true, 0.5, 0), B(3.5, true, 0.5, 0), B(4.5, true, 0.5, 0) } },
            new Pattern { Id = "b1.sqfloor", Set = "보스 1장", Name = "대지 좁히기", Hint = "2박에 바닥 전체가 올라와 16박 유지 — 그동안 다른 패턴과 겹침", MinD = 0, MaxD = 40 * U, Pref = 6 * U, Weight = 0.4, Ranged = true, ApproachMul = 0, Combo = new[] { "b1.sweep", "b1.barrage", "b1.twin", "b1.throw" },
                Steps = { Sq(0, 3 * U) } },
            new Pattern { Id = "b1.sqceil", Set = "보스 1장", Name = "천장 좁히기", Hint = "2박에 천장이 내려와 16박 유지 — 점프 · 공중 회피가 좁아짐", MinD = 0, MaxD = 40 * U, Pref = 6 * U, Weight = 0.4, Ranged = true, ApproachMul = 0, Combo = new[] { "b1.sweep", "b1.missiles", "b1.leap", "b1.throw" },
                Steps = { Sq(1, 5.5 * U) } },
            new Pattern { Id = "b1.sqboth", Set = "보스 1장", Name = "천장과 대지 동시에 좁히기", Hint = "2박에 바닥은 올라오고 천장은 내려와 16박 유지", MinD = 0, MaxD = 40 * U, Pref = 6 * U, Weight = 0.3, Ranged = true, ApproachMul = 0, MinPhase = 1, Combo = new[] { "b1.sweep", "b1.barrage", "b1.dashslash" },
                Steps = { Sq(2, 2 * U, 4 * U) } },
            new Pattern { Id = "b1.throw", Set = "보스 1장", Name = "맵 뽑아 던지기", Hint = "반박 동안 뽑아 들고 2박에 아주 빠르게 던짐 — 배리어 안 통함, 닿기 직전 카운터로 부수기(성공 아님) · 높이 점프", MinD = 2 * U, MaxD = 40 * U, Pref = 8 * U, Weight = 0.7, Ranged = true, ApproachMul = 0, Combo = new[] { "b1.twin", "b1.dashslash", "b1.throwx" },
                Steps = { Th(2) } },
            new Pattern { Id = "b1.throwx", Set = "보스 1장", Name = "맵 연속 뽑아 던지기", Hint = "2 · 2박 반 · 3박 반에 던짐 — 박마다 부수거나 넘기", MinD = 2 * U, MaxD = 40 * U, Pref = 8 * U, Weight = 0.5, Ranged = true, ApproachMul = 0, MinPhase = 1, Combo = new[] { "b1.leap", "b1.twin" },
                Steps = { Th(2), Th(2.5), Th(3.5) } },
        };
    }

    public sealed partial class Hazard
    {
        /// <summary>카운터 배리어에 막히기만(없어지지 않음 · 카운터 성공 아님) — 보스 유도탄(B).</summary>
        public bool Block;
        /// <summary>반박에 나온 것(소리 · 색 구분).</summary>
        public bool Off;
        /// <summary>바닥 · 벽 · 천장에 박혀 있는 시간(초). 0 = 닿으면 바로 사라짐(맵 패턴 미사일).</summary>
        public double Stick;
        public bool Stuck;
        /// <summary>데미지(0 = 맵 패턴 공통 데미지).</summary>
        public double Dmg;
    }

    public sealed partial class Duel
    {
        bool airDiving, airDone;
        Pattern perchFor; double perchStart = double.NaN; int perchSide = 1;
        int chainN;
        /// <summary>도약 · 내려찍기가 한 번에 따라가는 최대 거리(U) — 맵 끝에서 끝으로 순간이동하지 않게.</summary>
        const double LeapMax = 12 * FightUnit.S;
        int lastPerchSide; Pattern lastPerch;

        /// <summary>
        /// 보스 1장 콤보: 패턴이 끝까지 가면(끊기지 않으면) 확률로 쉬지 않고 다음 패턴을 다음 박에 바로 시작한다.
        /// 콤보 짝(Pattern.Combo)을 우선 · 최대 연속만큼 이으면 한 번 쉰다(공격 기회). 반격 · 경직으로 끊기면 잇지 않는다.
        /// </summary>
        bool BossChain(Pattern ended)
        {
            if (ended == null || ended.Set != "보스 1장" || T.PatternSet < 0.5) return false;
            if (E.KO || E.Disabled || PlayerHp <= 0 || CurMap != MapKind.None || pendingReact >= 0) { chainN = 0; return false; }
            if (chainN >= (int)Math.Round(T.BossComboMax) || Rnd() >= T.BossCombo) { chainN = 0; return false; }
            double dist = Math.Abs(P.X - E.X);
            var cand = new List<(Pattern p, double w)>();
            foreach (var p in Library)
            {
                if (p == ended || p.Set != "보스 1장" || p.MinPhase > Phase || !BossPickOk(p)) continue;
                if (p.Counter && !E.CounterReady) continue;
                bool link = ended.Combo != null && Array.IndexOf(ended.Combo, p.Id) >= 0;
                double minD = p.Far ? p.MinD : p.MinD * ReachMulOf(p);
                double maxD = p.Far ? p.MaxD : p.MaxD * ReachMulOf(p) + T.MeleeMaxExtra;
                if (dist < minD || dist > maxD) continue;                   // 짝이어도 거리는 지킨다(멀리서 날아오지 않게)
                cand.Add((p, p.Weight * (link ? Math.Max(1, T.BossComboLink) : 1)));
            }
            if (cand.Count == 0) { chainN = 0; return false; }
            double tot = cand.Sum(c => c.w), r = Rnd() * tot;
            var pick = cand[cand.Count - 1].p;
            foreach (var c in cand) { if (r < c.w) { pick = c.p; break; } r -= c.w; }
            chainN++;
            StartPattern(pick, QuantUp(BeatOf(SongT)) - 1);     // 다음 박에 시작한 것처럼(첫 타격까지 1박쯤)
            return true;
        }
        /// <summary>공중 패턴 착지점(화면 위험 구역용).</summary>
        public double AirLandX => airDiving ? diveToX : P.X;
        public double AirLandY => airDiving ? diveToY : LandY(P.X, P.Y);
        double diveFromX, diveFromY, diveToX, diveToY, diveT0, diveT1;

        /// <summary>패턴 세트 튜닝(0 = 기본 · 1 = 보스 1장 · 2 = 둘 다).</summary>
        static List<Pattern> LibraryFor(FightTune t)
        {
            int s = (int)Math.Round(t.PatternSet);
            return s == 1 ? Pattern.BOSS1 : s == 2 ? Pattern.BASIC.Concat(Pattern.BOSS1).ToList() : Pattern.BASIC;
        }

        /// <summary>위장(튜닝) 또는 페이크 패턴이면 다른 공격인 척.</summary>
        public bool DisguisedFor(Pattern p) => p != null && p.Counter && (p.Fake || Disguised);

        /// <summary>결투장을 왼 · 가운데 · 오른 3칸으로 나눈 칸의 가운데 X(그 x 가 있는 칸).</summary>
        public double LaneX(double x)
        {
            double third = Map.HalfW * 2 / 3;
            return Math.Max(-1, Math.Min(1, Math.Round(x / Math.Max(1e-6, third)))) * third;
        }

        string FakeName()
        {
            var c = Library.Where(p => !p.Counter && p.Steps.Count > 0).ToList();
            return c.Count == 0 ? Pattern.BASIC[0].Name : c[(int)(Rnd() * c.Count) % c.Count].Name;
        }

        /// <summary>보스 기획 동작(유도탄 · 폭격 · 내려찍기). 처리했으면 true(보통 타격은 false → FireStep 이 계속).</summary>
        bool FireBossStep(int i, PatStep s)
        {
            var e = E;
            if (FireMapStep(i, s)) return true;                    // 맵 패턴(DuelMap.cs)
            switch (s.Do)
            {
                case StepDo.Missile:
                {
                    double ang = Math.PI / 2 + (i % 2 == 0 ? 1 : -1) * T.MisSpread;
                    double sp = s.Speed > 0 ? s.Speed : T.MisSpeed;
                    var h = new Hazard
                    {
                        Kind = MapKind.Missiles, SpawnT = SongT, ArmT = SongT, X = e.X, Y = e.Y + T.MisOriginY,
                        Vx = Math.Cos(ang) * sp * e.Facing, Vy = Math.Sin(ang) * sp, HomeT = Math.Min(T.MisHoming, T.BossMisLife * 0.6), Life = Math.Max(0.3, T.BossMisLife),     // 일정 시간 뒤 사라짐
                        Half = T.MisRadius * 1.3, HalfH = T.MisRadius * 1.3, Block = false,     // 카운터 배리어에 닿으면 무효화(원래 유도탄과 같음)
                        Off = s.Off, Stick = Math.Max(0.05, T.BossMisStick), Dmg = StepDamage(s), TurnMul = 1.8,
                    };
                    Hazards.Add(h);
                    Ev(DuelEv.Shot, h.X, h.Y, 0, s.Off ? 1 : 0);
                    return true;
                }
                case StepDo.Bomb:
                {
                    // 찌르는 기둥: 플레이어 움직임을 앞질러 그 자리를 찌른다. Side 0 = 천장 → 플레이어 발밑, 2 = 바닥 → 위로 Height 만큼
                    double at = TimeOfBeat(e.CurStart + s.Beat);
                    double px = Math.Max(-Map.HalfW + 0.5 * FightUnit.S, Math.Min(Map.HalfW - 0.5 * FightUnit.S, P.X + P.Vx * Math.Min(0.5, Math.Max(0, at - SongT)) * 0.8));
                    double half = s.Reach > 0 ? s.Reach / 2 : T.ColWidth / 2;
                    bool up = s.Side == 2 || (s.Side == 3 && lastLaunchTop);      // 3 = 방금 팅겨낸 쪽의 반대(바닥이 솟았으면 천장에서, 천장이 내려왔으면 바닥에서)
                    double floorY = LandY(px, P.Y);
                    AddSpike(px, half, up ? floorY : Map.Ceil, up ? (s.Height > 0 ? s.Height : 7 * FightUnit.S) : Map.Ceil - floorY, up, SongT, at, s.Off, StepDamage(s));
                    return true;
                }
                case StepDo.Dive:
                {
                    airDiving = true;
                    diveFromX = e.X; diveFromY = e.Y;
                    double dx0 = Math.Max(e.X - LeapMax, Math.Min(e.X + LeapMax, P.X));
                    diveToY = LandY(dx0, P.Y);                         // 플레이어 발밑(위에 얇은 발판이 있어도 뚫고 내려감)
                    diveToX = LandX(dx0, diveToY);
                    diveT0 = SongT; diveT1 = TimeOfBeat(e.CurStart + s.Beat);
                    e.Facing = diveToX < e.X ? -1 : diveToX > e.X ? 1 : e.Facing;
                    Ev(DuelEv.EnemyJump, e.X, e.Y);
                    return true;
                }
            }
            return false;
        }

        /// <summary>공중 패턴의 위치: 떠올라 플레이어 쪽 위를 따라다니다가, Dive 면 칸으로 내리꽂혀 착지.</summary>
        void AirMove(double dt, double t)
        {
            var e = E;
            if (airDone) return;
            if (airDiving)
            {
                double k = Math.Max(0, Math.Min(1, (t - diveT0) / Math.Max(0.02, diveT1 - diveT0)));
                if (k < 0.7) { double hx = Math.Max(diveFromX - LeapMax, Math.Min(diveFromX + LeapMax, P.X)); diveToY = LandY(hx, P.Y); diveToX = LandX(hx, diveToY); }          // 내리꽂는 동안에도 플레이어 쪽으로(최대 거리까지)
                e.X = diveFromX + (diveToX - diveFromX) * k;
                e.Y = diveFromY + (diveToY - diveFromY) * k * k;
                e.Vy = 0; e.Grounded = false;
                if (k >= 1)
                {
                    e.X = diveToX; e.Y = diveToY; e.Grounded = true;
                    airDiving = false; airDone = true;
                    Ev(DuelEv.Land, e.X, e.Y);
                }
                return;
            }
            int side = P.X < e.X ? -1 : 1;
            double tx = Math.Max(-Map.HalfW + 2 * FightUnit.S, Math.Min(Map.HalfW - 2 * FightUnit.S, P.X - side * T.HoverOffset));
            if (e.Cur != null && e.Cur.Perch)
            {
                // 맵 패턴: 자기 쪽 끝 위로 비켜서 체공(기둥 · 지형이 지나갈 길을 비움)
                if (perchFor != e.Cur || perchStart != e.CurStart)
                {
                    // 가까운 끝으로(앞 패턴도 체공이었으면 같은 끝 그대로) — 맵을 가로질러 날아가지 않게
                    bool keep = lastPerch != null && chainN > 0;
                    perchFor = e.Cur; perchStart = e.CurStart;
                    perchSide = keep ? lastPerchSide : (e.X >= 0 ? 1 : -1);
                    lastPerch = e.Cur; lastPerchSide = perchSide;
                }
                tx = perchSide * (Map.HalfW - 2.5 * FightUnit.S);
                e.X = StepToward(e.X, tx, (tx - e.X) * Math.Min(1, dt * Math.Max(3, T.HoverFollow * 2.5)), dt);
                e.Y += (HoverY() - e.Y) * Math.Min(1, dt * T.HoverRise);
                e.Vy = 0; e.Grounded = false;
                Face();
                return;
            }
            e.X = StepToward(e.X, tx, (tx - e.X) * Math.Min(1, dt * T.HoverFollow), dt);
            e.Y += (HoverY() - e.Y) * Math.Min(1, dt * T.HoverRise);
            e.Vy = 0; e.Grounded = false;
            Face();
        }

        /// <summary>체공 중 가로 이동 한 틱 — 결투자 이동 속도의 2배를 넘지 않음(순간이동처럼 보이지 않게).</summary>
        double StepToward(double x, double tx, double want, double dt)
        {
            double cap = Math.Max(0.1 * FightUnit.S, Speed * 2 * dt);
            return x + Math.Max(-cap, Math.Min(cap, want));
        }

        /// <summary>체공 높이 — 천장이 내려와 있으면 그 아래, 바닥이 올라와 있으면 그 위.</summary>
        double HoverY()
        {
            double y = T.EnemyHoverY;
            if (ceilOn || !Map.OpenTop) y = Math.Min(y, Map.Ceil - E.Height - 0.3 * FightUnit.S);
            return Math.Max(y, FloorH(SongT) + 1.5 * FightUnit.S);
        }

        /// <summary>보스 유도탄이 바닥 · 벽 · 천장에 박힘 — 멈춘 채 Stick 초 남았다가 사라진다(닿아도 데미지 없음).</summary>
        void StickHazard(Hazard h)
        {
            h.X = Math.Max(-Map.HalfW, Math.Min(Map.HalfW, h.X));
            h.Y = Math.Max(0, Math.Min(Map.Ceil, h.Y));
            h.Vx *= 1e-4; h.Vy *= 1e-4;
            h.HomeT = 0;
            h.Stuck = true;
            h.Life = h.Stick;
            Ev(DuelEv.MapStrike, h.X, h.Y, (int)h.Kind, h.Off ? 1 : 0);
        }
    }
}
