#if UNITY_EDITOR
namespace Kit.Tool
{
    /// <summary>
    /// 연출을 붙일 수 있는 순간의 목록. 키의 앞머리가 누구를 기준으로 하는 순간인지를 정한다
    /// (hero.* · counter.* = 플레이어, 그 밖 = 결투자. IsHeroSide)
    /// </summary>
    public static class FxKeys
    {
        //키는 연출 카드 파일 이름에 쓰이므로 바꾸지 않는다. 이름은 작업실에 보이는 글이다
        public static readonly (string key, string name)[] All =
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

        /// <summary>순간의 화면 이름. 목록에 없는 키면 키를 그대로 돌려준다</summary>
        public static string NameOf(string key) { foreach (var (k, n) in All) if (k == key) return n; return key; }

        /// <summary>
        /// 순간을 쓰는 쪽이 플레이어인지 (hero.* · counter.*). 연출 탭과 작업 오버레이가 연출을 누구 기준으로 틀지 정할 때 쓴다.
        /// 예전 킷 이펙트 재생기(PrefabFx)를 지우며 이 판단만 남겼다
        /// </summary>
        public static bool IsHeroSide(string key) => key.StartsWith("hero.") || key.StartsWith("counter.");
    }
}
#endif
