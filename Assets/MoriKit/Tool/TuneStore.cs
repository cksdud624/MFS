using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Mori.Core;
using Mori.Core.Fight;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mori.Client
{
    // 2026/11/30 정리 1묶음: F2 튜닝 패널(TunePanel) 화면은 지우고, 값 저장소(TuneStore)만 남김 — 숨겨 둔 킷 결투장이 아직 이 값으로 돈다
    /// <summary>튜닝 항목 하나: 전투 수치(FightTune) 또는 결투자 패턴의 숫자(거리 · 비중 · 타격별 박 · 사거리 · 돌진 · 데미지 · 높이 · 속도).</summary>
    public sealed class TuneItem
    {
        /// <summary>Group = ‘대분류/탭’(탭 하나), Section = 탭 안의 묶음(테두리 상자).</summary>
        public string Key, Group, Cat, Tab, Section, Name, Spec;
        public double Default, Min, Max;
        public bool NextRound, IsPattern;
        public Func<double> Get;
        public Action<double> Set;
    }

    /// <summary>
    /// 전투 수치 보관: 게임 전체가 같은 FightTune 하나와 같은 패턴 목록을 쓴다(결투 중에 바꾸면 바로 적용).
    /// 값의 한계는 없다(직접 입력). 슬라이더 최소 · 최대는 드래그 구간일 뿐이고 항목마다 입력 · 저장한다.
    /// 저장 = persistentDataPath 의 fight-tune.json(수치) · fight-patterns.json(패턴) · fight-tune-ranges.json(슬라이더 구간).
    /// 내보내기 = 바뀐 값 + 전체 값 JSON 을 클립보드와 fight-tune-export.json 에.
    /// </summary>
    public static class TuneStore
    {
        static FightTune cur;
        static List<TuneItem> items;
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        public static readonly FightTune Defaults = new FightTune();
        static string Dir => KitPaths.Data;
        public static string SavePath => Path.Combine(Dir, "fight-tune.json");
        public static string PatternPath => Path.Combine(Dir, "fight-patterns.json");
        public static string RangePath => Path.Combine(Dir, "fight-tune-ranges.json");
        public static string ExportPath => Path.Combine(Dir, "fight-tune-export.json");

        public static FightTune Current { get { if (cur == null) Load(); return cur; } }

        /// <summary>FightTune 의 튜닝 필드.</summary>
        public static IEnumerable<(FieldInfo f, TuneAttribute a)> Fields =>
            typeof(FightTune).GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Where(f => f.FieldType == typeof(double))
                .Select(f => (f, (TuneAttribute)Attribute.GetCustomAttribute(f, typeof(TuneAttribute))))
                .Where(x => x.Item2 != null);

        /// <summary>모든 튜닝 항목(전투 수치 → 패턴 순).</summary>
        public static List<TuneItem> Items { get { if (items == null) Build(); return items; } }

        static void Build()
        {
            if (cur == null) { Load(); return; }        // Load 가 수치를 읽은 뒤 Build 를 부른다
            items = new List<TuneItem>();
            foreach (var (f, a) in Fields)
            {
                var ff = f;
                var path = (a.Group ?? "").Split('/');
                string c0 = path.Length > 0 ? path[0] : "기타", t0 = path.Length > 1 ? path[1] : c0, s0 = path.Length > 2 ? path[2] : t0;
                items.Add(new TuneItem
                {
                    Key = f.Name, Cat = c0, Tab = t0, Group = c0 + "/" + t0, Section = s0, Name = a.Name, Spec = a.Spec, NextRound = a.NextRound,
                    Default = (double)f.GetValue(Defaults), Min = a.Min, Max = a.Max,
                    Get = () => (double)ff.GetValue(cur), Set = v => ff.SetValue(cur, v),
                });
            }
            // 결투장 지형(기둥 · 발판 — 다음 판부터)
            for (int i = 0; i < Arena.Layout.Count; i++)
            {
                var pc = Arena.Layout[i];
                string g = ARENA, sec = "지형 · " + pc.Name, k = "arena." + i + ".";
                AddPat(g, sec, k + "Cx", "가운데 위치(X)", "0 = 결투장 가운데", () => pc.Cx, v => pc.Cx = v, pc.Cx - 8 * FightUnit.S, pc.Cx + 8 * FightUnit.S, true);
                AddPat(g, sec, k + "Width", "폭(U)", "0 이하면 없앰", () => pc.Width, v => pc.Width = v, null, null, true);
                AddPat(g, sec, k + "Top", pc.Platform ? "윗면 높이(U)" : "높이(U)", "", () => pc.Top, v => pc.Top = v, null, null, true);
                if (pc.Platform) AddPat(g, sec, k + "Thick", "두께(U)", "", () => pc.Thick, v => pc.Thick = v, 0, 1 * FightUnit.S, true);
            }
            // 결투자 패턴(기본 세트 + 추격 · 빈틈 찌르기 · 밀쳐내기): 지금 값을 기본값으로 잡는다(불러온 저장값보다 먼저)
            foreach (var p in Pattern.BASIC.Concat(new[] { Pattern.PUNISH, Pattern.JAB, Pattern.SHOVE }).Concat(Pattern.BOSS1))
            {
                var pp = p;
                string g = PAT_CAT + "/" + p.Name, k = "pat." + p.Id + ".";
                string sec = "등장 · 거리";
                AddPat(g, sec, k + "Weight", "고르는 비중(배)", "클수록 자주", () => pp.Weight, v => pp.Weight = v);
                AddPat(g, sec, k + "MinPhase", "나오기 시작하는 단계", "0 = 1단계 · 1 = 2단계 · 2 = 3단계(격노)", () => pp.MinPhase, v => pp.MinPhase = (int)Math.Round(v), 0, 2);
                string far = pp.Far ? "그대로(U)" : "× 공격 사거리 배율";
                AddPat(g, sec, k + "MinD", "최소 거리", far, () => pp.MinD, v => pp.MinD = v);
                AddPat(g, sec, k + "MaxD", "최대 거리", pp.Far ? far : far + " + 근접 최대 거리 여유", () => pp.MaxD, v => pp.MaxD = v);
                AddPat(g, sec, k + "Pref", "다가가는 거리", far, () => pp.Pref, v => pp.Pref = v);

                // 패턴별 덮어쓰기(−1 = 공통값) — 공통값이 어디 있는지 같이 적는다
                bool melee = p.Steps.Any(x => x.Kind == HitKind.Melee || x.Kind == HitKind.Low);
                bool shot = p.Steps.Any(x => x.Kind == HitKind.Projectile);
                sec = "예고 보여 주기 · 이 패턴만";
                Ovr(g, sec, k, "Telegraph", "색 변화 · 줄어드는 원 길이(박)", nameof(FightTune.TelegraphBeats), () => pp.Telegraph, v => pp.Telegraph = v);
                Ovr(g, sec, k, "ZoneShow", "위험 구역 보이기 시작(박)", nameof(FightTune.ZoneShowBeats), () => pp.ZoneShow, v => pp.ZoneShow = v);
                Ovr(g, sec, k, "ZoneHot", "위험 구역 진해지는 시점(박)", nameof(FightTune.ZoneHotBeats), () => pp.ZoneHot, v => pp.ZoneHot = v);
                Ovr(g, sec, k, "CueLead", "예고음 시점(박)", nameof(FightTune.CueLeadBeats), () => pp.CueLead, v => pp.CueLead = v);
                sec = "접근 · 끝 · 이 패턴만";
                string apr = p.Counter ? nameof(FightTune.CounterApproachMul) : p == Pattern.PUNISH ? nameof(FightTune.EnemyPunishChase) : nameof(FightTune.ApproachMul);
                Ovr(g, sec, k, "ApproachMul", "접근 속도 배율(배)", apr, () => pp.ApproachMul, v => pp.ApproachMul = v);
                Ovr(g, sec, k, "ApproachStop", "다가가기 멈춤(박)", nameof(FightTune.ApproachStopBeats), () => pp.ApproachStop, v => pp.ApproachStop = v);
                Ovr(g, sec, k, "EndPad", "패턴 끝 여유(박)", nameof(FightTune.PatternEndPad), () => pp.EndPad, v => pp.EndPad = v);
                sec = "판정 · 이 패턴만";
                Ovr(g, sec, k, "ReachMul", "사거리 배율(배)", nameof(FightTune.EnemyReachMul), () => pp.ReachMul, v => pp.ReachMul = v);
                if (melee)
                {
                    Ovr(g, sec, k, "LungeMul", "돌진 배율(배)", nameof(FightTune.EnemyLungeMul), () => pp.LungeMul, v => pp.LungeMul = v);
                    Ovr(g, sec, k, "MeleeActive", "근접 판정 유지(초)", nameof(FightTune.MeleeActive), () => pp.MeleeActive, v => pp.MeleeActive = v);
                    Ovr(g, sec, k, "BoxBottom", "근접 판정 아래 끝(U)", nameof(FightTune.MeleeBoxBottom), () => pp.BoxBottom, v => pp.BoxBottom = v);
                }
                if (p.Charge) Ovr(g, sec, k, "ChargeHalf", "돌진 판정 폭(± U)", nameof(FightTune.ChargeHalf), () => pp.ChargeHalf, v => pp.ChargeHalf = v);
                if (p.Leap)
                {
                    sec = "내려찍기 · 이 패턴만";
                    Ovr(g, sec, k, "LeapHeight", "점프 높이(U)", nameof(FightTune.LeapHeight), () => pp.LeapHeight, v => pp.LeapHeight = v);
                    Ovr(g, sec, k, "LeapBeats", "체공(박)", nameof(FightTune.LeapBeats), () => pp.LeapBeats, v => pp.LeapBeats = v);
                }
                if (shot)
                {
                    sec = "에너지탄 · 이 패턴만";
                    Ovr(g, sec, k, "ShotRadius", "판정 반지름(U)", nameof(FightTune.ShotRadius), () => pp.ShotRadius, v => pp.ShotRadius = v);
                    Ovr(g, sec, k, "ShotLife", "수명(초)", nameof(FightTune.ShotLife), () => pp.ShotLife, v => pp.ShotLife = v);
                    Ovr(g, sec, k, "ShotAimY", "조준 높이(U)", nameof(FightTune.ShotAimY), () => pp.ShotAimY, v => pp.ShotAimY = v);
                    Ovr(g, sec, k, "ShotOriginX", "나가는 앞쪽 거리(U)", nameof(FightTune.ShotOriginX), () => pp.ShotOriginX, v => pp.ShotOriginX = v);
                    Ovr(g, sec, k, "ShotOriginY", "나가는 높이(U)", nameof(FightTune.ShotOriginY), () => pp.ShotOriginY, v => pp.ShotOriginY = v);
                }

                for (int i = 0; i < p.Steps.Count; i++)
                {
                    var s = p.Steps[i];
                    string sk = k + "s" + i + ".";
                    string kind = KindName(s.Kind);
                    sec = $"{i + 1}타 · {kind}";
                    AddPat(g, sec, sk + "Beat", "타격 박(박)", "패턴 시작부터 몇 박 뒤", () => s.Beat, v => s.Beat = v);
                    AddPat(g, sec, sk + "Damage", "데미지", "× 결투자 데미지 배율", () => s.Damage, v => s.Damage = v);
                    if (s.Kind != HitKind.Projectile)
                    {
                        AddPat(g, sec, sk + "Reach", s.Kind == HitKind.Charge ? "돌진 거리(U)" : "사거리", s.Kind == HitKind.Charge ? "그대로(U)" : "× 사거리 배율", () => s.Reach, v => s.Reach = v);
                        AddPat(g, sec, sk + "Height", "판정 위쪽 끝(U)", "", () => s.Height, v => s.Height = v);
                    }
                    if (s.Kind == HitKind.Melee || s.Kind == HitKind.Low) AddPat(g, sec, sk + "Lunge", "칠 때 앞으로(U)", "× 돌진 배율", () => s.Lunge, v => s.Lunge = v);
                    if (s.Kind == HitKind.Projectile || s.Kind == HitKind.Charge) AddPat(g, sec, sk + "Speed", "속도(U/s)", "", () => s.Speed, v => s.Speed = v);
                }
            }
        }

        public const string PAT_CAT = "결투자 패턴";
        public const string ARENA = "결투장 · 맵 패턴/결투장";

        public static string KindName(HitKind k) =>
            k == HitKind.Melee ? "근접" : k == HitKind.Low ? "낮은 공격" : k == HitKind.Projectile ? "에너지탄" : "돌진";

        /// <summary>공통 수치가 놓인 자리(‘대분류 › 탭 › 묶음 · 이름’).</summary>
        public static string Where(string field)
        {
            var f = typeof(FightTune).GetField(field);
            var a = f == null ? null : (TuneAttribute)Attribute.GetCustomAttribute(f, typeof(TuneAttribute));
            return a == null ? field : a.Group.Replace("/", " › ") + " · " + a.Name;
        }

        /// <summary>패턴별 덮어쓰기: −1 = 공통값 사용. 슬라이더는 −1 ~ 공통 기본값의 2배.</summary>
        static void Ovr(string g, string sec, string k, string key, string name, string common, Func<double> get, Action<double> set)
        {
            var f = typeof(FightTune).GetField(common);
            double cd = f == null ? 1 : (double)f.GetValue(Defaults);
            AddPat(g, sec, k + key, name, "−1 = 공통값 사용 · 공통: " + Where(common), get, set, -1, cd > 0 ? cd * 2 : 1);
        }

        static void AddPat(string g, string sec, string key, string name, string spec, Func<double> get, Action<double> set, double? min = null, double? max = null, bool nextRound = false)
        {
            double d = get();
            int cut = g.IndexOf('/');
            items.Add(new TuneItem
            {
                Key = key, Group = g, Cat = g.Substring(0, cut), Tab = g.Substring(cut + 1), Section = sec,
                Name = name, Spec = spec, IsPattern = true, Default = d, NextRound = nextRound,
                Min = min ?? (d < 0 ? d * 2 : 0), Max = max ?? (d > 0 ? d * 2 : d < 0 ? 0 : 1), Get = get, Set = set,
            });
        }

        public sealed class TuneValue { public string Name; public double Value; }
        public sealed class TuneValues { public int V = 2; public List<TuneValue> Items = new List<TuneValue>(); }
        public sealed class TuneRange { public string Name; public double Min, Max; }
        public sealed class TuneRanges { public int V = 2; public List<TuneRange> Items = new List<TuneRange>(); }
        static Dictionary<string, (double min, double max)> ranges;

        public static void Load()
        {
            try
            {
                string sp = Bundled.Pick(SavePath, "fight-tune.json");      // 내 것 → 없으면 빌드에 담긴 것
                if (File.Exists(sp))
                {
                    var t = MoriJson.Deserialize<FightTune>(File.ReadAllText(sp));
                    if (t != null)
                    {
                        t.Clamp();
                        // 예전 단위(V 1 — 캐릭터 그림 3U 기준)로 저장된 값: 길이 값을 지금 단위(1U = 그림 100px)로 줄임
                        if (t.V < 2) { t.ScaleLengths(FightUnit.S); Debug.Log("[Mori] 전투 수치를 새 길이 단위로 바꿨어요(× " + FightUnit.S.ToString("0.####") + "). 저장하면 새 단위로 남아요."); }
                        if (t.V < 3) { t.CamZoom = 1; t.V = 3; }      // 넓이 배율 기본 1(1080p 에서 1U = 128px)
                        if (t.V < 4)
                        {
                            // 궁극기: 9초 · 컷씬 3.5초 · 수급을 줄이고 모든 데미지에서 조금씩(예전 저장값은 새 기본으로)
                            var nd = new FightTune();
                            t.UltTime = nd.UltTime; t.UltCut = nd.UltCut;
                            t.UltGainHurt = nd.UltGainHurt; t.UltGainCounter = nd.UltGainCounter; t.UltGainNear = nd.UltGainNear; t.UltGainCrash = nd.UltGainCrash;
                            t.UltGainHit = nd.UltGainHit; t.UltGainCtrAtk = nd.UltGainCtrAtk;
                            t.V = 4;
                        }
                        if (t.V < 5) { if (Math.Abs(t.CrashGoodBeats - 0.25) < 1e-6) t.CrashGoodBeats = 0.4; t.V = 5; }     // 크래시 굿 판정 창 0.25 → 0.4박(직접 바꾼 값은 그대로)
                        if (t.V < 8)
                        {
                            // 동료(기계): 새로 만든 시스템이라 저장된 동료 값은 새 기본값으로(엄호 자리 · 높은 곳 · 드론 자제 · 컷인 끔)
                            var nd6 = new FightTune();
                            foreach (var f in typeof(FightTune).GetFields())
                                if (f.FieldType == typeof(double) && (f.Name.StartsWith("Ally") || f.Name == "ImgScaleAlly")) f.SetValue(t, f.GetValue(nd6));
                            t.V = 8;
                        }
                        if (t.V < 9) { t.AllyOn = 0; t.V = 9; }
                        if (t.V < 10) { if (t.ReadySec <= 0) t.ReadySec = 1.5; t.V = 10; }       // 준비: 1.5초 루프 → 준비 → 대기 연결(직접 정한 값은 그대로)       // 동료(저격수)는 실험 기능 — 기본 끔(작업실 ‘저격수’ 버튼 · F2 › 동료 › 켬으로 켜기)
                        cur = t;
                    }
                }
            }
            catch (Exception e) { Debug.LogWarning("[Mori] 전투 튜닝을 읽지 못해 기본값을 씁니다: " + e.Message); }
            if (cur == null) cur = new FightTune();
            Build();                                     // 패턴 기본값을 먼저 잡고
            try
            {
                string pp = Bundled.Pick(PatternPath, "fight-patterns.json");
                if (File.Exists(pp))                     // 저장한 패턴 값을 덮는다
                {
                    var pv = MoriJson.Deserialize<TuneValues>(File.ReadAllText(pp));
                    var map = items.ToDictionary(x => x.Key);
                    bool old = pv != null && pv.V < 2;
                    if (pv?.Items != null)
                        foreach (var v in pv.Items)
                            if (v?.Name != null && !double.IsNaN(v.Value) && !double.IsInfinity(v.Value) && map.TryGetValue(v.Name, out var it))
                                it.Set(old ? OldToNew(it.Key, v.Value) : v.Value);
                }
            }
            catch (Exception e) { Debug.LogWarning("[Mori] 패턴 튜닝을 읽지 못했습니다: " + e.Message); }
        }

        static void LoadRanges()
        {
            ranges = new Dictionary<string, (double, double)>();
            try
            {
                string rp = Bundled.Pick(RangePath, "fight-tune-ranges.json");
                if (!File.Exists(rp)) return;
                var r = MoriJson.Deserialize<TuneRanges>(File.ReadAllText(rp));
                if (r?.Items == null) return;
                bool old = r.V < 2;
                foreach (var it in r.Items)
                    if (it?.Name != null && !double.IsNaN(it.Min) && !double.IsNaN(it.Max) && it.Max > it.Min)
                        ranges[it.Name] = old ? (OldToNew(it.Name, it.Min), OldToNew(it.Name, it.Max)) : (it.Min, it.Max);
            }
            catch (Exception e) { Debug.LogWarning("[Mori] 슬라이더 범위를 읽지 못해 기본 범위를 씁니다: " + e.Message); }
        }

        // ───────── 길이 단위 바꾸기(V 1 → 2) ─────────
        static readonly string[] PAT_LEN = { "MinD", "MaxD", "Pref", "Reach", "Lunge", "Height", "Speed", "Cx", "Width", "Top", "Thick" };
        static readonly string[] PAT_LEN_OVR = { "BoxBottom", "ChargeHalf", "LeapHeight", "ShotRadius", "ShotAimY", "ShotOriginX", "ShotOriginY" };

        /// <summary>항목 키가 길이 단위(U · U/s)인지 — 전투 수치는 이름의 단위로, 패턴 · 지형은 키로.</summary>
        public static bool IsLength(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            if (key.StartsWith("pat.") || key.StartsWith("arena."))
            {
                string last = key.Substring(key.LastIndexOf('.') + 1);
                return PAT_LEN.Contains(last) || PAT_LEN_OVR.Contains(last);
            }
            var f = typeof(FightTune).GetField(key);
            var a = f == null ? null : (TuneAttribute)Attribute.GetCustomAttribute(f, typeof(TuneAttribute));
            return a != null && FightTune.IsLength(key, a.Name);
        }

        /// <summary>예전 단위로 저장된 값 → 지금 단위. 패턴 덮어쓰기의 −1(공통값 사용)처럼 음수 표시는 그대로.</summary>
        static double OldToNew(string key, double v)
        {
            if (!IsLength(key)) return v;
            string last = key.Substring(key.LastIndexOf('.') + 1);
            if (key.StartsWith("pat.") && PAT_LEN_OVR.Contains(last) && v < 0) return v;
            return v * FightUnit.S;
        }

        public static (double min, double max) Range(TuneItem it)
        {
            if (ranges == null) LoadRanges();
            return ranges.TryGetValue(it.Key, out var r) ? r : (it.Min, it.Max);
        }

        public static void SetRange(TuneItem it, double min, double max)
        {
            if (ranges == null) LoadRanges();
            ranges[it.Key] = (min, max);
        }

        public static void ResetRanges(string group = null)
        {
            if (ranges == null) LoadRanges();
            foreach (var it in Items) if (group == null || it.Group == group) ranges.Remove(it.Key);
        }

        /// <summary>슬라이더 · ± 버튼 눈금: 범위의 약 1/40 을 보기 좋은 수로.</summary>
        public static double StepOf(double min, double max)
        {
            double raw = Math.Abs(max - min) / 40;
            if (raw <= 0 || double.IsNaN(raw)) return 0.01;
            double p10 = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            double m = raw / p10;
            return (m < 1.5 ? 1 : m < 3.5 ? 2 : m < 7.5 ? 5 : 10) * p10;
        }

        public static bool Save(out string err)
        {
            err = null;
            try
            {
                KitBackup.Before(SavePath); KitBackup.Before(PatternPath); KitBackup.Before(RangePath);      // 덮어쓰기 전 자동 백업
                File.WriteAllText(SavePath, MoriJson.Serialize(Current, true));
                var pv = new TuneValues();
                foreach (var it in Items) if (it.IsPattern && Changed(it)) pv.Items.Add(new TuneValue { Name = it.Key, Value = it.Get() });
                File.WriteAllText(PatternPath, MoriJson.Serialize(pv, true));
                if (ranges == null) LoadRanges();
                var r = new TuneRanges();
                foreach (var kv in ranges) r.Items.Add(new TuneRange { Name = kv.Key, Min = kv.Value.min, Max = kv.Value.max });
                File.WriteAllText(RangePath, MoriJson.Serialize(r, true));
                return true;
            }
            catch (Exception e) { err = e.Message; return false; }
        }

        /// <summary>기본값으로(같은 객체를 고쳐서 — 진행 중인 결투에도 바로 적용). group 이 null 이면 전부.</summary>
        public static void Reset(string group = null)
        {
            foreach (var it in Items) if (group == null || it.Group == group) it.Set(it.Default);
        }

        public static bool Changed(TuneItem it) => Math.Abs(it.Get() - it.Default) > 1e-9;

        static string Num(double v) => v.ToString("0.######", Ci);
        static string Esc(string s) => (s ?? "").Replace("\\", "/").Replace("\"", "'");

        /// <summary>Claude 에게 붙여 줄 텍스트: 바뀐 값(기본값 → 지금, 슬라이더 구간) + 전체 값.</summary>
        public static string ExportText()
        {
            var sb = new StringBuilder();
            sb.Append("{\n  \"mori_fight_tune\": 2,\n");
            sb.Append("  \"exported\": \"").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm", Ci)).Append("\",\n");
            sb.Append("  \"changed\": {");
            bool first = true;
            foreach (var it in Items)
            {
                if (!Changed(it)) continue;
                var (lo, hi) = Range(it);
                sb.Append(first ? "\n" : ",\n");
                first = false;
                sb.Append("    \"").Append(it.Key).Append("\": { \"value\": ").Append(Num(it.Get()))
                  .Append(", \"default\": ").Append(Num(it.Default))
                  .Append(", \"slider\": [").Append(Num(lo)).Append(", ").Append(Num(hi)).Append("]")
                  .Append(", \"name\": \"").Append(Esc(it.Cat + " › " + it.Tab + " › " + it.Section)).Append(" · ").Append(Esc(it.Name)).Append("\", \"spec\": \"").Append(Esc(it.Spec)).Append("\" }");
            }
            sb.Append(first ? "},\n" : "\n  },\n");
            sb.Append(KeyBinds.ExportJson("  ")).Append(",\n");
            sb.Append("  \"all\": {");
            first = true;
            foreach (var it in Items)
            {
                sb.Append(first ? "\n" : ",\n");
                first = false;
                sb.Append("    \"").Append(it.Key).Append("\": ").Append(Num(it.Get()));
            }
            sb.Append("\n  }\n}\n");
            return sb.ToString();
        }

        public static bool Export(out string text, out string err)
        {
            text = ExportText();
            err = null;
            try { GUIUtility.systemCopyBuffer = text; } catch (Exception e) { err = "클립보드: " + e.Message; }
            try { File.WriteAllText(ExportPath, text); }
            catch (Exception e) { err = (err == null ? "" : err + " · ") + "파일: " + e.Message; return false; }
            return true;
        }
    }
}
