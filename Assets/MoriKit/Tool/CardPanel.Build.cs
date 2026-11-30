using System;
using System.Collections.Generic;
using System.Linq;
using MoriFx;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mori.Client
{
    // 연출 탭(CardPanel) 나눈 파일 — 화면 만들기 · 고른 트랙의 수치 (2026/11/30 정리 6: 역할별로 나눔. 필드는 모두 CardPanel.cs 에)
    public sealed partial class CardPanel
    {
        static string AddTip(string ty) => ty switch
        {
            FxTrack.EFFECT => "등록한 프리팹(파티클 · 3D)을 띄움",
            FxTrack.SPRITE => "편집기에서 그린 애니메이션을 이펙트로(빛 섞기 · 캐릭터 캔버스에 맞춤)",
            FxTrack.HITSTOP => "타격 순간 시간을 멈추거나 느리게",
            FxTrack.SHAKE => "화면 흔들기",
            FxTrack.ZOOM => "화면 당기기(+) · 밀기(−)",
            FxTrack.GHOST => "캐릭터의 그 순간 모습을 몇 프레임마다 그 자리에 남기고 흐려지게(잔상 대쉬)",
            FxTrack.BODY => "캐릭터 몸을 번쩍(빛) · 색 입히기(피격 번쩍임 등)",
            FxTrack.GLOW => "빛 번짐(Bloom)을 잠깐 세게",
            FxTrack.CHROMA => "색수차: 빨강 · 파랑이 갈라짐(강한 타격)",
            FxTrack.BLUR => "방사 블러: 한 점으로 빨려 드는 흐림",
            FxTrack.WAVE => "충격파: 둥글게 퍼지며 화면을 일그러뜨림",
            FxTrack.GRADE => "색 보정: 흑백 · 반전 · 색 입히기",
            FxTrack.TILT => "화면 기울기(바라보는 쪽으로)",
            FxTrack.SHATTER => "그림을 격자 조각으로 쪼개 날림(물체가 부서져 파티클처럼 흩어짐) — 침식 · 발광 곡선과 함께",
            FxTrack.LIGHT => "주변을 그 색으로 밝힘(번개가 떨어지는 순간 캐릭터 · 바닥이 밝아짐)",
            FxTrack.HAZE => "아지랑이처럼 한 곳의 화면을 일렁이게",
            _ => "화면 전체를 한 색으로 번쩍",
        };

        void AddTrack(string ty)
        {
            Snap();
            var k = new FxTrack { type = ty, at = Mathf.Clamp(Cur, 0, 600) };
            switch (ty)
            {
                case FxTrack.EFFECT:
                    k.frames = 0;
                    k.prefab = PrefabLib.All.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).FirstOrDefault() ?? "";
                    break;
                case FxTrack.SPRITE:
                    k.frames = 30;
                    k.anim = ArtLib.AllAnims.Select(x => x.Key).Where(x => x != null && !x.StartsWith("hero-") && !x.StartsWith("foe-")).OrderBy(x => x).FirstOrDefault() ?? "";
                    k.speed = 1; k.blend = "add"; k.pivot = "feet";
                    break;
                case FxTrack.HITSTOP: k.frames = 6; k.power = 0; k.curve = "flat"; break;
                case FxTrack.SHAKE: k.frames = 12; k.power = 12; k.freq = 30; k.curve = "decay"; break;
                case FxTrack.ZOOM: k.frames = 10; k.power = 0.06f; k.curve = "punch"; k.anchor = "hit"; break;
                case FxTrack.FLASH: k.frames = 4; k.alpha = 0.6f; k.color = "FFFFFF"; k.curve = "decay"; break;
                case FxTrack.GHOST: k.frames = 18; k.gap = 2; k.life = 12; k.alpha = 0.6f; k.color = "7FD6FF"; k.color2 = "B07CFF"; k.blend = "add"; k.anchor = "self"; break;
                case FxTrack.BODY: k.frames = 6; k.color = "FFFFFF"; k.alpha = 1; k.blend = "add"; k.who = "target"; k.curve = "decay"; break;
                case FxTrack.GLOW: k.frames = 12; k.power = 1; k.curve = "decay"; break;
                case FxTrack.CHROMA: k.frames = 10; k.power = 8; k.curve = "decay"; break;
                case FxTrack.BLUR: k.frames = 10; k.power = 0.35f; k.anchor = "hit"; k.curve = "decay"; break;
                case FxTrack.WAVE: k.frames = 18; k.power = 20; k.radius = 5 * FxCard.LEGACY_U; k.width = 0.8f * FxCard.LEGACY_U; k.anchor = "hit"; k.curve = "linear"; break;
                case FxTrack.GRADE: k.frames = 8; k.sat = 0; k.invert = 0; k.alpha = 0; k.color = "FFFFFF"; k.curve = "decay"; break;
                case FxTrack.TILT: k.frames = 14; k.power = 2; k.curve = "punch"; break;
                case FxTrack.SHATTER:
                    k.frames = 40; k.cols = 8; k.rows = 8; k.power = 3 * FxCard.LEGACY_U; k.spin = 360; k.grav = -6 * FxCard.LEGACY_U; k.shrink = 0.6f; k.jx = 0.4f * FxCard.LEGACY_U; k.jat = 6;
                    k.blend = "add"; k.pivot = "feet"; k.fadeOut = 12;
                    k.anim = ArtLib.AllAnims.Select(x => x.Key).Where(x => x != null && !x.StartsWith("hero-") && !x.StartsWith("foe-")).OrderBy(x => x).FirstOrDefault() ?? "";
                    k.mats.Add(new FxParam { name = "_Erode", from = 0, to = 1, curve = "custom", pts = "0,0;0.55,0;1,1" });
                    break;
                case FxTrack.LIGHT: k.frames = 14; k.power = 1.5f; k.radius = 6 * FxCard.LEGACY_U; k.color = "BFE4FF"; k.anchor = "hit"; k.curve = "punch"; break;
                case FxTrack.HAZE: k.frames = 30; k.power = 6; k.radius = 3 * FxCard.LEGACY_U; k.freq = 1.5f; k.anchor = "self"; k.curve = "bell"; break;
            }
            card.tracks.Add(k);
            sel = card.tracks.Count - 1;
            Commit();
        }

        // ───────── 고른 트랙의 수치 ─────────
        void Props(FxTrack k)
        {
            var hd = new VisualElement(); hd.AddToClassList("ae-wrap"); body.Add(hd);
            var tag = new Label($"{sel + 1}. {TypeName(k.type)}"); tag.AddToClassList("ae-k"); tag.style.color = TypeColor(k.type); hd.Add(tag);
            On(Btn(hd, k.on ? "켜짐" : "꺼짐", () => { Snap(); k.on = !k.on; Commit(); }, "끄면 남겨 두고 재생만 안 함"), k.on);
            Btn(hd, "복제", () => { Snap(); card.tracks.Insert(sel + 1, k.Clone()); sel++; Commit(); }, "이 트랙을 하나 더(바로 아래에)");
            Btn(hd, "트랙 복사", () => { clipTrack = JsonUtility.ToJson(k); Rebuild(); }, "이 트랙을 복사 — 다른 카드에서 붙여넣기");
            Btn(hd, "위로", () => Move(-1), "트랙 순서 위로(그리는 순서는 아래가 위에)").SetEnabled(sel > 0);
            Btn(hd, "아래로", () => Move(1), "트랙 순서 아래로").SetEnabled(sel < card.tracks.Count - 1);
            Btn(hd, "지우기", () => { Snap(); card.tracks.RemoveAt(sel); sel = Mathf.Min(sel, card.tracks.Count - 1); Commit(); }, "이 트랙 지우기(되돌리기 가능)");

            Num(body, "시작(프레임)", () => k.at, v => k.at = Mathf.Clamp(Mathf.RoundToInt(v), 0, 600), 1, true);
            Num(body, k.type == FxTrack.EFFECT ? "길이(프레임 · 0 = 자동)" : "길이(프레임)", () => k.frames, v => k.frames = Mathf.Clamp(Mathf.RoundToInt(v), k.type == FxTrack.EFFECT ? 0 : 1, 600), 1, true);

            switch (k.type)
            {
                case FxTrack.EFFECT:
                {
                    var names = PrefabLib.All.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
                    var pr = new VisualElement(); pr.AddToClassList("ae-wrap"); body.Add(pr);
                    Lbl(pr, "프리팹");
                    foreach (var n in names) { string nn = n; On(Btn(pr, n, () => { Snap(); k.prefab = nn; Commit(); }, "이 프리팹을 씀"), string.Equals(k.prefab, n, StringComparison.OrdinalIgnoreCase)); }
                    if (names.Count == 0) Note(body, "등록된 프리팹이 없어요 — ‘프리팹’ 칸의 안내대로 Resources/MoriFx 에 넣고 ‘다시 읽기’.");
                    else if (!string.IsNullOrEmpty(k.prefab) && PrefabLib.Get(k.prefab) == null) Note(body, $"‘{k.prefab}’ 프리팹을 찾지 못했어요.");
                    Place(k);
                    Motion(k);
                    Mats(k);
                    Num(body, "재생 속도(배)", () => k.speed, v => k.speed = Mathf.Clamp(v, 0, 10), 0.1f);
                    var sd = new VisualElement(); sd.AddToClassList("ae-wrap"); body.Add(sd);
                    Lbl(sd, k.seed == 0 ? "무작위 씨앗: 매번 다르게" : $"무작위 씨앗: {k.seed}");
                    Btn(sd, "씨앗 바꾸기", () => { Snap(); k.seed = UnityEngine.Random.Range(1, 100000); Commit(); }, "같은 씨앗 = 언제나 같은 모양(되감기 · 비교가 정확). 바꾸면 다른 경우를 볼 수 있음");
                    On(Btn(sd, k.seed == 0 ? "고정: 끔" : "고정: 켬", () => { Snap(); k.seed = k.seed == 0 ? 1 : 0; Commit(); }, "끄면 터질 때마다 무작위(게임에서도)"), k.seed != 0);
                    if (PrefabLib.Get(k.prefab) != null) Tweak(k.prefab);
                    break;
                }
                case FxTrack.SPRITE:
                {
                    var pr = new VisualElement(); pr.AddToClassList("ae-wrap"); body.Add(pr);
                    Lbl(pr, "그림(애니메이션)");
                    var keys = ArtLib.AllAnims.Select(x => x.Key).Where(x => x != null).Distinct()
                        .OrderBy(x => x.StartsWith("hero-") || x.StartsWith("foe-") ? 1 : 0).ThenBy(x => x).ToList();
                    foreach (var n in keys) { string nn = n; On(Btn(pr, n, () => { Snap(); k.anim = nn; var aa = ArtLib.Get(nn); if (aa != null) k.pivot = aa.Center ? "center" : "feet"; Commit(); }, "이 애니메이션을 이펙트로 — 그림의 캔버스 기준(발밑 · 가운데)에 맞춰 기준이 자동으로 잡혀요"), k.anim == n); }
                    if (keys.Count == 0) Note(body, "그림이 없어요 — 왼쪽 편집기에서 새 이름(예: fx-slash1)으로 그려 저장하면 여기 나와요.");
                    var a = ArtLib.Get(k.anim);
                    if (a != null) Note(body, $"{a.W}×{a.H} · {a.Frames.Length}컷 · {Mathf.RoundToInt(a.TotalMs * 60 / 1000f)}프레임 길이");
                    var tg = new VisualElement(); tg.AddToClassList("ae-wrap"); body.Add(tg);
                    On(Btn(tg, k.blend == "alpha" ? "섞기: 보통" : "섞기: 빛(더하기)", () => { Snap(); k.blend = k.blend == "alpha" ? "add" : "alpha"; Commit(); }, "빛 = 검은 곳은 투명 · 밝을수록 빛남 / 보통 = 그린 그대로(투명도)"), k.blend != "alpha");
                    On(Btn(tg, k.pivot == "center" ? "기준: 그림 가운데" : "기준: 캐릭터 캔버스", () => { Snap(); k.pivot = k.pivot == "center" ? "feet" : "center"; Commit(); }, "캐릭터 캔버스 = 캐릭터와 같은 크기 캔버스에 그리면 정확히 겹침(발밑 기준) / 가운데 = 그림 가운데를 기준점에 — 그림을 고르면 도트 편집기의 ‘캔버스 기준’ 대로 자동으로 잡히고, 여기서 바꿀 수도 있어요"), k.pivot != "center");
                    On(Btn(tg, k.loop ? "되풀이: 켬" : "되풀이: 끔", () => { Snap(); k.loop = !k.loop; Commit(); }, "길이 동안 애니메이션을 되풀이"), k.loop);
                    Place(k);
                    Motion(k);
                    Mats(k);
                    Num(body, "재생 속도(배)", () => k.speed, v => k.speed = Mathf.Clamp(v, 0, 10), 0.1f);
                    Num(body, "진하기(0 ~ 1)", () => k.alpha, v => k.alpha = Mathf.Clamp01(v), 0.05f);
                    Colors(k, "색 곱하기");
                    break;
                }
                case FxTrack.HITSTOP:
                {
                    Num(body, "멈춘 동안 시간 배율(0 = 완전히 멈춤)", () => k.power, v => k.power = Mathf.Clamp01(v), 0.05f);
                    var wr = new VisualElement(); wr.AddToClassList("ae-wrap"); body.Add(wr);
                    Lbl(wr, "누구를");
                    foreach (var (id, nm, tip) in new[] { ("both", "모두", "결투 전체(움직임 · 두 캐릭터 그림)를 느리게"), ("target", "맞는 쪽만", "맞은 캐릭터 그림만 멈춤 — 때린 쪽은 그대로 움직여 타격감이 살아남"), ("self", "쓰는 쪽만", "때린 캐릭터 그림만 멈춤") })
                    { string ii = id; On(Btn(wr, nm, () => { Snap(); k.who = ii; Commit(); }, tip), k.who == id); }
                    Curve(k);
                    Note(body, "이펙트 · 화면 연출은 멈추지 않아요. ‘한쪽만’ 은 그 캐릭터의 그림(동작)만 멈추고 위치 계산은 그대로예요. 슬로모션 = 시간 배율을 0.3 쯤 · 길이를 길게.");
                    break;
                }
                case FxTrack.SHAKE:
                {
                    Num(body, "세기(px · 1080p 기준)", () => k.power, v => k.power = Mathf.Clamp(v, 0, 200), 1);
                    Num(body, "떨림(초당 번)", () => k.freq, v => k.freq = Mathf.Clamp(v, 1, 120), 5);
                    var dr = new VisualElement(); dr.AddToClassList("ae-wrap"); body.Add(dr);
                    Lbl(dr, "방향");
                    foreach (var (id, nm) in new[] { ("both", "모두"), ("x", "가로"), ("y", "세로"), ("hit", "타격 방향") }) { string ii = id; On(Btn(dr, nm, () => { Snap(); k.dir = ii; Commit(); }, id == "hit" ? "처음엔 바라보는 쪽(맞은 쪽)으로 밀렸다가 되돌아오며 떨림" : "흔드는 방향"), k.dir == id); }
                    Curve(k);
                    break;
                }
                case FxTrack.ZOOM:
                {
                    Num(body, "세기(+0.1 = 10% 당김 · 음수 = 밀기)", () => k.power, v => k.power = Mathf.Clamp(v, -0.8f, 2f), 0.01f);
                    var zr = new VisualElement(); zr.AddToClassList("ae-wrap"); body.Add(zr);
                    Lbl(zr, "줌 중심");
                    On(Btn(zr, "화면 가운데", () => { Snap(); k.anchor = "screen"; Commit(); }, "카메라는 그대로 · 화면 가운데로 당김"), k.anchor == "screen");
                    foreach (var (id, nm) in ANCHORS) { string ii = id; On(Btn(zr, nm, () => { Snap(); k.anchor = ii; Commit(); }, "이 점이 화면에서 제자리에 머물며 당겨짐"), k.anchor == id); }
                    if (k.anchor != "screen")
                    {
                        Num(body, "중심 옆으로(U · 바라보는 쪽 +)", () => k.x, v => k.x = v, 0.02f);
                        Num(body, "중심 위로(U)", () => k.y, v => k.y = v, 0.02f);
                    }
                    Curve(k);
                    break;
                }
                case FxTrack.GHOST:
                {
                    var an = new VisualElement(); an.AddToClassList("ae-wrap"); body.Add(an);
                    Lbl(an, "누구의 잔상");
                    On(Btn(an, "쓰는 쪽", () => { Snap(); k.anchor = "self"; Commit(); }, "이 순간을 쓰는 캐릭터"), k.anchor != "target");
                    On(Btn(an, "맞는 쪽", () => { Snap(); k.anchor = "target"; Commit(); }, "상대 캐릭터"), k.anchor == "target");
                    Num(body, "몇 프레임마다 남길지", () => k.gap, v => k.gap = Mathf.Clamp(Mathf.RoundToInt(v), 1, 60), 1, true);
                    Num(body, "하나가 남는 길이(프레임)", () => k.life, v => k.life = Mathf.Clamp(Mathf.RoundToInt(v), 1, 240), 1, true);
                    Num(body, "진하기(0 ~ 1)", () => k.alpha, v => k.alpha = Mathf.Clamp01(v), 0.05f);
                    Num(body, "나타나기(프레임)", () => k.fadeIn, v => k.fadeIn = Mathf.Clamp(Mathf.RoundToInt(v), 0, 120), 1, true);
                    Num(body, "크기(배)", () => k.scale, v => k.scale = Mathf.Clamp(v, 0.01f, 10), 0.05f);
                    Num(body, "비켜 놓기 옆(U)", () => k.x, v => k.x = v, 0.01f);
                    Num(body, "비켜 놓기 위(U)", () => k.y, v => k.y = v, 0.01f);
                    var tg = new VisualElement(); tg.AddToClassList("ae-wrap"); body.Add(tg);
                    On(Btn(tg, k.blend == "alpha" ? "섞기: 보통" : "섞기: 빛(더하기)", () => { Snap(); k.blend = k.blend == "alpha" ? "add" : "alpha"; Commit(); }, "빛 = 밝게 겹쳐 빛나는 잔상 / 보통 = 반투명 실루엣"), k.blend != "alpha");
                    Colors(k, "처음 색");
                    ColorRow("끝 색(흐려지며)", () => k.color2, v => k.color2 = v, true);
                    Note(body, "길이(프레임) 동안 캐릭터의 지금 모습을 남기고, 하나하나는 ‘남는 길이’ 동안 처음 색 → 끝 색으로 바뀌며 사라져요. 빛 섞기 + 파랑 → 보라가 화려한 대쉬 잔상.");
                    break;
                }
                case FxTrack.BODY:
                {
                    var wr = new VisualElement(); wr.AddToClassList("ae-wrap"); body.Add(wr);
                    Lbl(wr, "누구");
                    foreach (var (id, nm) in new[] { ("target", "맞는 쪽"), ("self", "쓰는 쪽"), ("both", "둘 다") }) { string ii = id; On(Btn(wr, nm, () => { Snap(); k.who = ii; Commit(); }, "몸 효과를 걸 캐릭터"), k.who == id); }
                    var md = new VisualElement(); md.AddToClassList("ae-wrap"); body.Add(md);
                    Lbl(md, "방식");
                    On(Btn(md, "빛 번쩍", () => { Snap(); k.blend = "add"; Commit(); }, "캐릭터 그림을 빛으로 한 겹 더 — 하얗게 번쩍(피격)"), k.blend != "alpha");
                    On(Btn(md, "색 입히기", () => { Snap(); k.blend = "alpha"; Commit(); }, "캐릭터 색을 이 색 쪽으로"), k.blend == "alpha");
                    Num(body, "세기(0 ~ 1)", () => k.alpha, v => k.alpha = Mathf.Clamp01(v), 0.05f);
                    Colors(k, "색");
                    Curve(k);
                    break;
                }
                case FxTrack.GLOW:
                    Num(body, "빛 번짐 더하기(배)", () => k.power, v => k.power = Mathf.Clamp(v, 0, 10), 0.1f);
                    Curve(k);
                    Note(body, "기본 빛 번짐(‘화면 기본값’)에 더해져요. 밝은 이펙트일수록 크게 번져요.");
                    break;
                case FxTrack.CHROMA:
                    Num(body, "세기(px · 1080p 기준)", () => k.power, v => k.power = Mathf.Clamp(v, 0, 80), 1);
                    Curve(k);
                    break;
                case FxTrack.BLUR:
                    Num(body, "세기(0 ~ 1)", () => k.power, v => k.power = Mathf.Clamp01(v), 0.05f);
                    Center(k, "블러 중심");
                    Curve(k);
                    break;
                case FxTrack.WAVE:
                    Num(body, "세기(px · 1080p 기준)", () => k.power, v => k.power = Mathf.Clamp(v, 0, 120), 1);
                    Num(body, "퍼지는 거리(U)", () => k.radius, v => k.radius = Mathf.Clamp(v, 0.02f, 40), 0.05f);
                    Num(body, "띠 두께(U)", () => k.width, v => k.width = Mathf.Clamp(v, 0.01f, 10), 0.01f);
                    Center(k, "충격파 중심");
                    Curve(k);
                    Note(body, "중심에서 원이 퍼지며 화면을 밀어내요. 세기 곡선 = 퍼지는 동안 세기(보통 ‘곧게 줄기’).");
                    break;
                case FxTrack.GRADE:
                    Num(body, "채도(0 = 흑백 · 1 = 그대로 · 2 = 진하게)", () => k.sat, v => k.sat = Mathf.Clamp(v, 0, 3), 0.1f);
                    Num(body, "반전(0 ~ 1)", () => k.invert, v => k.invert = Mathf.Clamp01(v), 0.1f);
                    Num(body, "색 입히기 세기(0 ~ 1)", () => k.alpha, v => k.alpha = Mathf.Clamp01(v), 0.05f);
                    Colors(k, "입힐 색");
                    Curve(k);
                    break;
                case FxTrack.TILT:
                    Num(body, "기울기(도 · 바라보는 쪽 +)", () => k.power, v => k.power = Mathf.Clamp(v, -30, 30), 0.5f);
                    Curve(k);
                    break;
                case FxTrack.SHATTER:
                {
                    var pr = new VisualElement(); pr.AddToClassList("ae-wrap"); body.Add(pr);
                    Lbl(pr, "쪼갤 그림");
                    var keys = ArtLib.AllAnims.Select(x => x.Key).Where(x => x != null).Distinct()
                        .OrderBy(x => x.StartsWith("hero-") || x.StartsWith("foe-") ? 1 : 0).ThenBy(x => x).ToList();
                    foreach (var n in keys) { string nn = n; On(Btn(pr, n, () => { Snap(); k.anim = nn; Commit(); }, "이 그림(첫 컷)을 조각내기"), k.anim == n); }
                    Place(k);
                    Num(body, "가로 조각 수", () => k.cols, v => k.cols = Mathf.Clamp(Mathf.RoundToInt(v), 1, 48), 1, true);
                    Num(body, "세로 조각 수", () => k.rows, v => k.rows = Mathf.Clamp(Mathf.RoundToInt(v), 1, 48), 1, true);
                    Num(body, "날아가는 세기(U/초)", () => k.power, v => k.power = Mathf.Clamp(v, 0, 60), 0.05f);
                    Num(body, "퍼짐 무작위(0 ~ 1)", () => k.jx, v => k.jx = Mathf.Clamp01(v), 0.05f);
                    Num(body, "조각마다 늦게 출발(0 ~ 프레임)", () => k.jat, v => k.jat = Mathf.Clamp(Mathf.RoundToInt(v), 0, 120), 1, true);
                    Num(body, "조각 회전(도/초 · ±무작위)", () => k.spin, v => k.spin = Mathf.Clamp(v, 0, 3600), 30);
                    Num(body, "중력(U/초² · 음수 = 아래)", () => k.grav, v => k.grav = Mathf.Clamp(v, -60, 60), 0.1f);
                    Num(body, "작아지기(0 ~ 1)", () => k.shrink, v => k.shrink = Mathf.Clamp01(v), 0.05f);
                    Num(body, "진하기(0 ~ 1)", () => k.alpha, v => k.alpha = Mathf.Clamp01(v), 0.05f);
                    Num(body, "사라지기(프레임)", () => k.fadeOut, v => k.fadeOut = Mathf.Clamp(Mathf.RoundToInt(v), 0, 240), 1, true);
                    var tg = new VisualElement(); tg.AddToClassList("ae-wrap"); body.Add(tg);
                    On(Btn(tg, k.blend == "alpha" ? "섞기: 보통" : "섞기: 빛(더하기)", () => { Snap(); k.blend = k.blend == "alpha" ? "add" : "alpha"; Commit(); }, "빛 = 밝게 · 보통 = 그린 그대로"), k.blend != "alpha");
                    On(Btn(tg, k.pivot == "center" ? "기준: 그림 가운데" : "기준: 캐릭터 캔버스", () => { Snap(); k.pivot = k.pivot == "center" ? "feet" : "center"; Commit(); }, "캐릭터 캔버스 = 발밑 기준(캐릭터와 겹침)"), k.pivot != "center");
                    Colors(k, "처음 색");
                    ColorRow("끝 색", () => k.color2, v => k.color2 = v, true);
                    Mats(k);
                    break;
                }
                case FxTrack.LIGHT:
                    Num(body, "세기", () => k.power, v => k.power = Mathf.Clamp(v, 0, 10), 0.1f);
                    Num(body, "밝히는 거리(U)", () => k.radius, v => k.radius = Mathf.Clamp(v, 0.02f, 60), 0.05f);
                    Colors(k, "빛 색");
                    Center(k, "빛 중심");
                    Curve(k);
                    Note(body, "화면 안 물체를 그 색으로 밝혀요(후처리 켬일 때). 번개는 ‘치고 빠지기’ 곡선 + 짧은 길이 + 섬광 · 흔들림과 같은 프레임에.");
                    break;
                case FxTrack.HAZE:
                    Num(body, "세기(px · 1080p 기준)", () => k.power, v => k.power = Mathf.Clamp(v, 0, 60), 0.5f);
                    Num(body, "넓이(반지름 U)", () => k.radius, v => k.radius = Mathf.Clamp(v, 0.02f, 40), 0.05f);
                    Num(body, "빠르기", () => k.freq, v => k.freq = Mathf.Clamp(v, 0.1f, 20), 0.1f);
                    Center(k, "일렁임 중심");
                    Curve(k);
                    break;
                case FxTrack.FLASH:
                    Num(body, "진하기(0 ~ 1)", () => k.alpha, v => k.alpha = Mathf.Clamp01(v), 0.05f);
                    Colors(k, "색");
                    Curve(k);
                    break;
            }
        }

        // ───────── 빠른 조율(프리팹 안 파티클) ─────────
        /// <summary>
        /// 프리팹 안의 파티클 시스템을 찾아 자주 쓰는 값만 배율로: 크기 · 속도 · 수명 · 수량 · 밝기 · 중력 · 색.
        /// ‘전체’ 는 모든 시스템에, 하나를 고르면 그 시스템에만(둘은 곱해짐). 이 프리팹을 쓰는 모든 카드에 같이 적용.
        /// </summary>
        void Tweak(string prefab)
        {
            var sys = FxTweaks.Systems(PrefabLib.Get(prefab));
            if (sys.Count == 0) { Note(body, "이 프리팹엔 파티클 시스템이 없어서 빠른 조율 값이 없어요."); return; }
            var hd = new VisualElement(); hd.AddToClassList("ae-wrap"); body.Add(hd);
            var tl0 = new Label("빠른 조율 — " + prefab); tl0.AddToClassList("ae-sec"); hd.Add(tl0);
            var sr = new VisualElement(); sr.AddToClassList("ae-wrap"); body.Add(sr);
            if (tweakSys != "" && !sys.Any(x => x.path == tweakSys)) tweakSys = "";
            var t0 = FxTweaks.Find(prefab);
            On(Btn(sr, "전체", () => { tweakSys = ""; Rebuild(); }, "모든 파티클 시스템에 같이 곱함"), tweakSys == "");
            foreach (var (path, _) in sys)
            {
                string pp = path;
                bool changed = t0?.Get(path, false) is FxTweakSys ts && !ts.IsDefault;
                var b = Btn(sr, path == "." ? "(맨 위)" : path, () => { tweakSys = pp; Rebuild(); }, "이 파티클 시스템에만" + (changed ? " · 바꾼 값 있음" : ""));
                On(b, tweakSys == path);
                if (changed && tweakSys != path) b.AddToClassList("ws-fx-used");
            }

            string sp = tweakSys;
            FxTweakSys G() => FxTweaks.Find(prefab)?.Get(sp, false);
            FxTweakSys S() => FxTweaks.Get(prefab).Get(sp, true);
            void Save() { FxTweaks.Save(FxTweaks.Get(prefab)); Live(); }
            Num(body, "크기(배)", () => G()?.size ?? 1, v => S().size = Mathf.Clamp(v, 0, 20), 0.05f, false, Save);
            Num(body, "속도(배)", () => G()?.speed ?? 1, v => S().speed = Mathf.Clamp(v, 0, 20), 0.05f, false, Save);
            Num(body, "수명(배)", () => G()?.life ?? 1, v => S().life = Mathf.Clamp(v, 0.01f, 20), 0.05f, false, Save);
            Num(body, "수량(배)", () => G()?.count ?? 1, v => S().count = Mathf.Clamp(v, 0, 20), 0.1f, false, Save);
            Num(body, "밝기(배 · 1 넘으면 HDR)", () => G()?.glow ?? 1, v => S().glow = Mathf.Clamp(v, 0, 20), 0.1f, false, Save);
            Num(body, "중력(배)", () => G()?.gravity ?? 1, v => S().gravity = Mathf.Clamp(v, -20, 20), 0.1f, false, Save);
            var cr = new VisualElement(); cr.AddToClassList("ae-wrap"); body.Add(cr);
            Lbl(cr, "색 곱하기");
            foreach (var hex in COLORS)
            {
                if (hex == "000000") continue;
                string hh = hex;
                var b = new Button(() => { Snap(); S().color = hh; Save(); Rebuild(); }) { tooltip = "#" + hex };
                b.AddToClassList("ae-onion-sw"); b.AddToClassList("fx-sw");
                ColorUtility.TryParseHtmlString("#" + hex, out var c);
                b.style.backgroundColor = c;
                b.EnableInClassList("ae-onion-sw--on", string.Equals(G()?.color ?? "FFFFFF", hex, StringComparison.OrdinalIgnoreCase));
                cr.Add(b);
            }

            var ft = new VisualElement(); ft.AddToClassList("ae-wrap"); body.Add(ft);
            Btn(ft, sp == "" ? "전체 배율 원래대로" : "이 시스템 원래대로", () => { Snap(); var t = FxTweaks.Get(prefab); t.systems.RemoveAll(x => x.path == sp); Save(); Rebuild(); }, "고른 칸의 값을 모두 1(원래 값)로");
            var cur = FxTweaks.Find(prefab);
            bool any = cur != null && !cur.IsDefault;
            if (any)
                Note(body, "바꾼 값: " + string.Join(" · ", cur.systems.Where(x => !x.IsDefault).Select(Describe)));
#if UNITY_EDITOR
            var bb = Btn(ft, bakeArm ? "정말 적용? (원본은 킷 백업에)" : "프리팹에 적용", () =>
            {
                if (!bakeArm) { bakeArm = true; bakeMsg = null; Rebuild(); return; }
                bakeArm = false;
                bakeMsg = FxTweaks.BakeToPrefab(prefab);
                StopRun();
                undo.Clear(); redo.Clear();
                Rebuild();
            }, "조율 값을 프리팹 파일에 써 넣음(에디터 Play 중에만) — 쓰기 전에 원본을 백업. 적용하면 조율 값은 1로 돌아감(이제 프리팹이 그 값)", bakeArm ? "ae-btn--main" : null);
            bb.SetEnabled(any);
            if (bakeArm) Btn(ft, "취소", () => { bakeArm = false; Rebuild(); }, "적용하지 않음");
#else
            Note(body, "‘프리팹에 적용’ 은 유니티 에디터에서 Play 중일 때만 돼요. 지금 값은 fx-tweaks 에 저장돼 있다가 에디터에서 적용할 수 있어요.");
#endif
            if (!string.IsNullOrEmpty(bakeMsg)) Note(body, bakeMsg);
        }
    }
}
