using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MoriFx;
using UnityEngine;

namespace Mori.Client
{
    // 2026/11/30 정리 2묶음: PrefabFx.cs(킷 이펙트 재생기)에서 연출 카드 저장소 · 순간 이름표 · 예전 프리팹 연결만 떼어 냄
    /// <summary>순간(사건) 하나에 붙인 프리팹 설정. 위치 · 크기는 게임 단위(U), 회전은 도.</summary>
    [Serializable]
    public sealed class FxCfg
    {
        public string key = "";            // "hero.dash" …
        public string prefab = "";         // 등록부 이름(비면 꺼짐)
        public float dx, dy;               // 기준점에서 비켜 놓기(U) — dx 는 바라보는 쪽이 +
        public float scale = 1, rot;       // 크기(배) · 회전(도)
        public float life;                 // 0 = 자동(파티클이 다 끝나면 · 파티클이 없으면 2초)
        public bool flip = true;           // 바라보는 방향이 왼쪽이면 좌우 뒤집기
        public bool follow;                // 캐릭터를 따라 움직이기
        public bool off;
        public FxCfg Clone() => (FxCfg)MemberwiseClone();
    }

    [Serializable]
    public sealed class FxFile
    {
        public int unit = 2;               // 길이 단위 판(2 = 1U = 그림 100px)
        public List<FxCfg> list = new List<FxCfg>();
        public float res = 1;              // 프리팹 화면 해상도(화면 대비 배, 0.25 ~ 1)
        public bool glowFix = true;        // 더하기(빛) 파티클이 투명 바탕에서 사라지지 않게 보정
        public bool behind;                // 캐릭터 뒤에 그리기(기본 = 앞)
    }

    /// <summary>프리팹 연결 표: StreamingAssets/Fight/prefabs.json(빌드에 들어감).</summary>
    public static class FxStore
    {
        static FxFile file;
        public static int Version { get; private set; }
        public static string FilePath => Path.Combine(ArtLib.Dir, "prefabs.json");

        public static FxFile F
        {
            get
            {
                if (file != null) return file;
                file = new FxFile();
                try
                {
                    if (File.Exists(FilePath))
                    {
                        string json = File.ReadAllText(FilePath);
                        file = JsonUtility.FromJson<FxFile>(json) ?? new FxFile();
                        if (json.IndexOf("\"unit\"", StringComparison.Ordinal) < 0)      // 예전 단위(64px 캐릭터 = 3U) → 지금(1U = 100px)
                            foreach (var c in file.list) { c.dx *= FxCard.LEGACY_U; c.dy *= FxCard.LEGACY_U; c.scale *= FxCard.LEGACY_U; }
                        file.unit = 2;
                    }
                }
                catch (Exception e) { Debug.LogWarning("[Mori] prefabs.json 읽기 실패: " + e.Message); }
                return file;
            }
        }

        /// <summary>이 순간의 설정(없으면 null — 만들지 않음).</summary>
        public static FxCfg Find(string key) => F.list.FirstOrDefault(x => x.key == key);

        /// <summary>이 순간의 설정(없으면 빈 설정을 만들어 둠 — 패널용).</summary>
        public static FxCfg Get(string key)
        {
            var c = Find(key);
            if (c != null) return c;
            c = new FxCfg { key = key };
            F.list.Add(c);
            return c;
        }

        public static void Save()
        {
            Version++;
            try
            {
                Directory.CreateDirectory(ArtLib.Dir);
                var keep = new FxFile { unit = 2, res = F.res, glowFix = F.glowFix, behind = F.behind, list = F.list.Where(x => !string.IsNullOrEmpty(x.prefab)).ToList() };
                KitBackup.Before(FilePath);
                File.WriteAllText(FilePath, JsonUtility.ToJson(keep, true));
            }
            catch (Exception e) { Debug.LogWarning("[Mori] prefabs.json 저장 실패: " + e.Message); }
        }

        public static void Reload() { file = null; Version++; }
    }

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

        /// <summary>예전 연결(prefabs.json) 하나를 이펙트 트랙 하나짜리 카드로.</summary>
        public static FxCard FromCfg(FxCfg c) => new FxCard
        {
            key = c.key, name = FxKeys.NameOf(c.key), length = c.life > 0 ? Mathf.RoundToInt(c.life * 60) : 30,
            tracks = new List<FxTrack>
            {
                new FxTrack { type = FxTrack.EFFECT, prefab = c.prefab, frames = c.life > 0 ? Mathf.RoundToInt(c.life * 60) : 0, x = c.dx, y = c.dy, scale = c.scale, rot = c.rot, flip = c.flip, follow = c.follow, anchor = c.key.StartsWith("counter.") || c.key == "map.strike" || c.key.StartsWith("foe.hit") || c.key == "foe.shot" || c.key == "foe.land" ? "hit" : "self" },
            },
        };
    }

    /// <summary>2026/11/30 정리 2묶음: 킷 쪽 이펙트 재생기(PrefabFx)는 지우고, 연출 탭 · 작업 오버레이가 쓰는 판단만 남김</summary>
    public static class PrefabFx
    {
        /// <summary>순간의 쓰는 쪽이 플레이어인지(hero.* · counter.*)</summary>
        public static bool HeroSide(string key) => key.StartsWith("hero.") || key.StartsWith("counter.");
    }
}
