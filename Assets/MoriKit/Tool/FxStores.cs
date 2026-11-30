using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MoriFx;
using UnityEngine;

namespace Mori.Client
{
    // 2026/11/30 정리 2묶음: PrefabFx.cs(킷 이펙트 재생기)에서 연출 카드 저장소 · 순간 이름표만 떼어 냄(예전 프리팹 연결 prefabs.json 은 정리 6에서 지움)
    /// <summary>프리팹을 붙일 수 있는 순간들(키 · 이름 · 누구 기준).</summary>
    public static class FxKeys
    {
        public static readonly (string key, string name)[] ALL =
        {
            ("hero.slash1", "플레이어 검기 1타"), ("hero.slash2", "플레이어 검기 2타"), ("hero.slash3", "플레이어 검기 3타"),
            ("hero.mech1", "플레이어 기계 1타"), ("hero.mech2", "플레이어 기계 2타"), ("hero.mech3", "플레이어 기계 3타"),
            ("hero.hit.slash1", "검기 1타 적중"), ("hero.hit.slash2", "검기 2타 적중"), ("hero.hit.slash3", "검기 3타 적중"),
            ("hero.hit.mech1", "기계 1타 적중"), ("hero.hit.mech2", "기계 2타 적중"), ("hero.hit.mech3", "기계 3타 적중"),
            ("hero.counter", "플레이어 카운터 자세"), ("hero.counterAtk", "플레이어 카운터 공격"), ("hero.hit.counter", "카운터 공격 적중"),
            ("hero.dash", "플레이어 대쉬"), ("hero.backdash", "플레이어 뒤 대쉬"),
            ("hero.jump", "플레이어 점프"), ("hero.djump", "플레이어 더블 점프"), ("hero.land", "플레이어 착지"),
            ("hero.hurt", "플레이어 피격"), ("hero.countered", "플레이어 반격당함"), ("hero.wallbounce", "플레이어 월 바운스"),
            ("counter.success", "카운터 성공"), ("counter.crash", "카운터 크래시(퍼펙트 · 굿 공통)"), ("counter.crash.perfect", "카운터 크래시 · 퍼펙트만"), ("counter.crash.good", "카운터 크래시 · 굿만(완벽하지 않은 크래시)"), ("counter.bounce", "카운터 튕김(엇박)"),
            ("ult.start", "궁극기 시작(폭격 요청 · 조준)"), ("ult.strike", "궁극기 레이저 한 번(박마다)"), ("ult.hit", "궁극기 레이저 적중"), ("ult.end", "궁극기 끝"),
            ("ally.shot", "동료 사격(쏜 곳)"), ("ally.strike", "동료 강한 사격"), ("ally.cutin", "동료 컷인(동료 자리)"), ("ally.fly", "동료 드론 비행 시작"),
            ("foe.hit.melee", "결투자 근접 타격"), ("foe.hit.low", "결투자 낮은 타격"), ("foe.counterAtk", "결투자 카운터 공격"),
            ("foe.counter", "결투자 카운터 자세"), ("foe.shot", "결투자 에너지탄 발사"), ("foe.land", "결투자 착지(내려찍기)"),
            ("foe.damage", "결투자 맞음"), ("foe.evade", "결투자 회피 · 넘어가기"), ("foe.wallbounce", "결투자 월 바운스"), ("foe.ko", "결투자 K.O."),
            ("phase.break", "페이즈 전환"), ("map.start", "맵 패턴 시작"), ("map.strike", "맵 위험물 타격"),
        };

        public static string NameOf(string key) { foreach (var (k, n) in ALL) if (k == key) return n; return key; }
    }

    /// <summary>
    /// 연출 카드 보관: StreamingAssets/Fight/fx-cards/&lt;key&gt;.json(빌드에 들어감). 읽은 카드는 MoriFx.FxCards 에 등록.
    /// </summary>
    public static class FxCardStore
    {
        public static string Dir => Path.Combine(ArtLib.Dir, "fx-cards");
        static bool loaded;
        public static int Version => FxCards.Version;

        public static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            FxCards.LoadDir(Dir);
        }

        public static void Reload() { FxCards.Clear(); loaded = false; EnsureLoaded(); }

        /// <summary>트랙이 하나라도 켜져 있는 카드(없으면 null).</summary>
        public static FxCard Find(string key)
        {
            EnsureLoaded();
            var c = FxCards.Get(key);
            return c != null && c.tracks.Any(t => t.on) ? c : null;
        }

        public static FxCard Get(string key) { EnsureLoaded(); return FxCards.Get(key); }

        static string FileOf(string key)
        {
            var bad = Path.GetInvalidFileNameChars();
            return Path.Combine(Dir, new string(key.Select(ch => bad.Contains(ch) ? '_' : ch).ToArray()) + ".json");
        }

        public static bool Save(FxCard c)
        {
            if (c == null || string.IsNullOrEmpty(c.key)) return false;
            try
            {
                Directory.CreateDirectory(Dir);
                KitBackup.Before(FileOf(c.key));
                File.WriteAllText(FileOf(c.key), c.ToJson());
                FxCards.Add(c);
                return true;
            }
            catch (Exception e) { Debug.LogWarning("[Mori] 연출 카드 저장 실패: " + e.Message); return false; }
        }

        public static void Delete(string key)
        {
            try { var f = FileOf(key); KitBackup.Before(f); if (File.Exists(f)) File.Delete(f); } catch (Exception e) { Debug.LogWarning("[Mori] 연출 카드 지우기 실패: " + e.Message); }
            FxCards.Remove(key);
        }
    }

    /// <summary>2026/11/30 정리 2묶음: 킷 쪽 이펙트 재생기(PrefabFx)는 지우고, 연출 탭 · 작업 오버레이가 쓰는 판단만 남김</summary>
    public static class PrefabFx
    {
        /// <summary>순간의 쓰는 쪽이 플레이어인지(hero.* · counter.*)</summary>
        public static bool HeroSide(string key) => key.StartsWith("hero.") || key.StartsWith("counter.");
    }
}
