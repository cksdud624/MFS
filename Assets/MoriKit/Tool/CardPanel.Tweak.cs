using System;
using System.Collections.Generic;
using System.Linq;
using MoriFx;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mori.Client
{
    // 연출 탭(CardPanel) 나눈 파일 — 빠른 조율(프리팹 안 파티클) · UI 도우미 (2026/11/30 정리 6: 역할별로 나눔. 필드는 모두 CardPanel.cs 에)
    public sealed partial class CardPanel
    {
        /// <summary>셰이더 값 곡선: 머티리얼 값(침식 · 발광 · 일렁임 …)을 길이 동안 from → to. 프리셋으로 시작.</summary>
        void Mats(FxTrack k)
        {
            k.mats ??= new List<FxParam>();
            var hd = new VisualElement(); hd.AddToClassList("ae-wrap"); body.Add(hd);
            var tl0 = new Label("셰이더 값 곡선"); tl0.AddToClassList("ae-sec"); hd.Add(tl0);
            foreach (var (nm, tip, mk) in new (string, string, Func<FxParam>)[]
            {
                ("+ 침식으로 사라지기", "끝 무렵 노이즈를 따라 깎이며 사라짐(가장자리 발광)", () => new FxParam { name = "_Erode", from = 0, to = 1, curve = "custom", pts = "0,0;0.55,0;1,1" }),
                ("+ 발광 올렸다 터짐", "밝기를 점점 올림(HDR → 빛 번짐 커짐)", () => new FxParam { name = "_Glow", from = 1, to = 4, curve = "rise" }),
                ("+ 일렁임", "처음에 크게 일렁이다 잦아듦", () => new FxParam { name = "_Wobble", from = 0, to = 0.04f, curve = "decay" }),
                ("+ 가장자리 빛", "침식 경계 밝기", () => new FxParam { name = "_EdgeGlow", from = 2, to = 6, curve = "bell" }),
                ("+ 직접", "머티리얼 값 이름을 직접 적기", () => new FxParam { name = "_Erode", from = 0, to = 1, curve = "rise" }),
            })
            {
                var mm = mk;
                Btn(hd, nm, () => { Snap(); k.mats.Add(mm()); Commit(); }, tip);
            }
            for (int i = 0; i < k.mats.Count; i++)
            {
                var m = k.mats[i];
                int ii = i;
                var r = new VisualElement(); r.AddToClassList("ae-wrap"); body.Add(r);
                var tf = new TextField { value = m.name, isDelayed = true, maxLength = 40, tooltip = "머티리얼 값 이름(MoriFx/Erode: _Erode 침식 · _Glow 밝기 · _Wobble 일렁임 · _EdgeGlow 가장자리 · _Scroll 흐름 · _EdgeWidth 가장자리 폭)" };
                tf.AddToClassList("ae-text"); tf.style.width = 120;
                tf.RegisterValueChangedCallback(e => { Snap(); m.name = (e.newValue ?? "").Trim(); Commit(); });
                r.Add(tf);
                foreach (var (id, cn) in FxCurve.ALL)
                {
                    if (id == "custom" && m.curve != "custom") continue;
                    string cc = id;
                    On(Btn(r, cn, () => { Snap(); m.curve = cc; Commit(); }, "값이 바뀌는 모양"), m.curve == id);
                }
                Btn(r, "지우기", () => { Snap(); k.mats.RemoveAt(ii); Commit(); }, "이 값 곡선 지우기");
                Num(body, $"  {m.name} 처음", () => m.from, v => m.from = v, 0.05f);
                Num(body, $"  {m.name} 끝", () => m.to, v => m.to = v, 0.05f);
            }
            if (k.mats.Count > 0 && k.type == FxTrack.EFFECT)
                Note(body, "프리팹의 머티리얼에 그 이름의 값이 있어야 바뀌어요(MoriFx/Erode 셰이더를 쓰면 위 프리셋이 모두 먹어요).");
        }

        void Center(FxTrack k, string title)
        {
            var zr = new VisualElement(); zr.AddToClassList("ae-wrap"); body.Add(zr);
            Lbl(zr, title);
            On(Btn(zr, "화면 가운데", () => { Snap(); k.anchor = "screen"; Commit(); }, "화면 가운데"), k.anchor == "screen");
            foreach (var (id, nm) in ANCHORS) { string ii = id; On(Btn(zr, nm, () => { Snap(); k.anchor = ii; Commit(); }, AnchorTip(id)), k.anchor == id); }
            if (k.anchor != "screen")
            {
                Num(body, "중심 옆으로(U · 바라보는 쪽 +)", () => k.x, v => k.x = v, 0.02f);
                Num(body, "중심 위로(U)", () => k.y, v => k.y = v, 0.02f);
            }
        }

        /// <summary>이동 · 늘이기 · 흐려지기(이펙트 · 그림).</summary>
        void Motion(FxTrack k)
        {
            var mh = new VisualElement(); mh.AddToClassList("ae-wrap"); body.Add(mh);
            var ml = new Label("이동 · 늘이기"); ml.AddToClassList("ae-sec"); mh.Add(ml);
            Num(body, "날아가기 옆(U · 바라보는 쪽 +)", () => k.mx, v => k.mx = Mathf.Clamp(v, -60, 60), 0.05f);
            Num(body, "날아가기 위(U)", () => k.my, v => k.my = Mathf.Clamp(v, -60, 60), 0.05f);
            var me = new VisualElement(); me.AddToClassList("ae-wrap"); body.Add(me);
            Lbl(me, "이동 모양");
            foreach (var (id, nm, tip) in new[] { ("out", "빠르게 출발", "처음에 확 나가고 끝에서 느려짐(참격)"), ("linear", "고르게", "같은 속도"), ("in", "천천히 출발", "점점 빨라짐") })
            { string ii = id; On(Btn(me, nm, () => { Snap(); k.mease = ii; Commit(); }, tip), k.mease == id); }
            var tr = new VisualElement(); tr.AddToClassList("ae-wrap"); body.Add(tr);
            Lbl(tr, "늘이기(끝점)");
            On(Btn(tr, "안 함", () => { Snap(); k.to = ""; Commit(); }, "늘이지 않음"), string.IsNullOrEmpty(k.to));
            foreach (var (id, nm) in ANCHORS) { string ii = id; On(Btn(tr, nm, () => { Snap(); k.to = ii; Commit(); }, "시작점(기준점 + 비켜 놓기)에서 여기까지 길게 늘임 — 번개 · 빔. 그림은 왼쪽 가운데가 시작점, 폭이 길이가 됨"), k.to == id); }
            if (k.type == FxTrack.SPRITE)
            {
                Num(body, "나타나기(프레임)", () => k.fadeIn, v => k.fadeIn = Mathf.Clamp(Mathf.RoundToInt(v), 0, 240), 1, true);
                Num(body, "사라지기(프레임)", () => k.fadeOut, v => k.fadeOut = Mathf.Clamp(Mathf.RoundToInt(v), 0, 240), 1, true);
                ColorRow("끝 색(길이 동안 바뀜)", () => k.color2, v => k.color2 = v, true);
            }
        }

        static string Describe(FxTweakSys x)
        {
            var parts = new List<string>();
            if (x.size != 1) parts.Add($"크기×{x.size:0.##}");
            if (x.speed != 1) parts.Add($"속도×{x.speed:0.##}");
            if (x.life != 1) parts.Add($"수명×{x.life:0.##}");
            if (x.count != 1) parts.Add($"수량×{x.count:0.##}");
            if (x.glow != 1) parts.Add($"밝기×{x.glow:0.##}");
            if (x.gravity != 1) parts.Add($"중력×{x.gravity:0.##}");
            if (!string.Equals(x.color, "FFFFFF", StringComparison.OrdinalIgnoreCase)) parts.Add("색 #" + x.color);
            return (x.path == "" ? "전체" : x.path == "." ? "(맨 위)" : x.path) + " " + string.Join(" ", parts);
        }

        void Move(int d)
        {
            int j = sel + d;
            if (j < 0 || j >= card.tracks.Count) return;
            Snap();
            (card.tracks[sel], card.tracks[j]) = (card.tracks[j], card.tracks[sel]);
            sel = j;
            Commit();
        }

        void Place(FxTrack k)
        {
            var an = new VisualElement(); an.AddToClassList("ae-wrap"); body.Add(an);
            Lbl(an, "기준점");
            foreach (var (id, nm) in ANCHORS) { string ii = id; On(Btn(an, nm, () => { Snap(); k.anchor = ii; Commit(); }, AnchorTip(id)), k.anchor == id); }
            Num(body, "옆으로(U · 바라보는 쪽 +)", () => k.x, v => k.x = v, 0.02f);
            Num(body, "위로(U)", () => k.y, v => k.y = v, 0.02f);
            Num(body, "크기(배)", () => k.scale, v => k.scale = Mathf.Clamp(v, 0.01f, 50), 0.1f);
            Num(body, "회전(도)", () => k.rot, v => k.rot = Mathf.Repeat(v + 180, 360) - 180, 15);
            var am = new VisualElement(); am.AddToClassList("ae-wrap"); body.Add(am);
            Lbl(am, "방향");
            On(Btn(am, "좌우만", () => { Snap(); k.aim = "face"; Commit(); }, "바라보는 쪽에 따라 좌우만 뒤집음"), k.aim != "dir");
            On(Btn(am, "움직이는 · 치는 방향", () => { Snap(); k.aim = "dir"; Commit(); },
                "대쉬 8방향(위 · 아래 · 대각) · 점프 = 위 · 착지 = 아래 · 타격 = 맞은 쪽으로 돌림. 오른쪽을 보는 그림 · 프리팹 기준, 비켜 놓기(옆 · 위)도 같이 돌아감"), k.aim == "dir");
            if (k.aim == "dir")
            {
                Lbl(am, "미리보기:");
                On(Btn(am, "기본", () => { previewDir = Vector2.zero; StopRun(); Rebuild(); }, "순간마다 기본 방향(바라보는 쪽)"), previewDir == Vector2.zero);
                foreach (var (nm, d) in DIRS) { var dd = d; On(Btn(am, nm, () => { previewDir = dd; StopRun(); Rebuild(); }, "작업실 미리보기에서 이 방향으로 시험(카드엔 저장 안 됨)"), previewDir == d); }
            }

            // 여러 개 · 무작위
            var rh = new VisualElement(); rh.AddToClassList("ae-wrap"); body.Add(rh);
            var rl = new Label("여러 개 · 무작위"); rl.AddToClassList("ae-sec"); rh.Add(rl);
            Btn(rh, "무작위 다시 굴리기", () => { var rd = Dir(); if (run != null && rd != null) rd.Reroll(run); }, "같은 설정으로 다른 경우 보기(게임에선 터질 때마다 새로 굴림)");
            Num(body, "개수", () => k.count, v => k.count = Mathf.Clamp(Mathf.RoundToInt(v), 1, 64), 1, true);
            Num(body, "하나씩 늦게(프레임 · 차례로)", () => k.gap, v => k.gap = Mathf.Clamp(Mathf.RoundToInt(v), 0, 120), 1, true);
            Num(body, "시작 무작위(0 ~ 프레임)", () => k.jat, v => k.jat = Mathf.Clamp(Mathf.RoundToInt(v), 0, 120), 1, true);
            Num(body, "위치 무작위 옆(± U)", () => k.jx, v => k.jx = Mathf.Clamp(v, 0, 20), 0.01f);
            Num(body, "위치 무작위 위(± U)", () => k.jy, v => k.jy = Mathf.Clamp(v, 0, 20), 0.01f);
            Num(body, "회전 무작위(± 도)", () => k.jrot, v => k.jrot = Mathf.Clamp(v, 0, 180), 5);
            Num(body, "크기 무작위(± 배 · 0.2 = ±20%)", () => k.jscale, v => k.jscale = Mathf.Clamp(v, 0, 0.95f), 0.05f);
            var tg = new VisualElement(); tg.AddToClassList("ae-wrap"); body.Add(tg);
            On(Btn(tg, k.flip ? "방향 따라 뒤집기: 켬" : "방향 따라 뒤집기: 끔", () => { Snap(); k.flip = !k.flip; Commit(); }, "왼쪽을 보면 좌우를 뒤집음(오른쪽을 보는 그림 · 프리팹 기준)"), k.flip);
            On(Btn(tg, k.follow ? "따라가기: 켬" : "따라가기: 끔", () => { Snap(); k.follow = !k.follow; Commit(); }, "켬 = 기준을 따라 움직임(쓰는 쪽 · 맞는 쪽 = 그 캐릭터, 둘 사이 = 두 캐릭터의 가운데) · 끔 = 나온 자리에 남음"), k.follow);
        }

        static string AnchorTip(string id) => id switch
        {
            "self" => "이 순간을 쓰는 캐릭터 발밑",
            "target" => "상대 캐릭터 발밑",
            "hit" => "타격 · 피격 지점: 휘두를 땐 공격 판정 가운데, 적중 · 맞음 · 피격 땐 실제로 맞은 곳(그 밖엔 쓰는 쪽)",
            _ => "두 캐릭터 몸 사이: 두 히트박스(몸) 가운데의 가운데 — 따라가기를 켜면 둘이 움직여도 계속 가운데",
        };

        void Curve(FxTrack k)
        {
            var r = new VisualElement(); r.AddToClassList("ae-wrap"); body.Add(r);
            Lbl(r, "세기 곡선");
            foreach (var (id, nm) in FxCurve.ALL)
            {
                string ii = id;
                On(Btn(r, nm, () =>
                {
                    Snap();
                    // ‘직접’ 은 지금 곡선에서 시작(점 6개) → 끌어서 다듬기
                    if (ii == "custom" && k.curve != "custom") k.pts = FxCurve.Sample(k.curve);
                    k.curve = ii; Commit();
                }, ii == "custom" ? "지금 곡선을 점으로 바꿔 직접 다듬기" : "시간에 따라 세기가 변하는 모양"), k.curve == id);
            }
            if (k.curve == "custom")
            {
                body.Add(new CurveBox(this, k));
                Note(body, "점 끌기 · 빈 곳 더블클릭 = 점 더하기 · 점 오른쪽 클릭 = 지우기 · 처음 · 끝 점은 좌우로 안 움직여요.");
            }
        }

        void Colors(FxTrack k, string title) => ColorRow(title, () => k.color, v => k.color = v, false);

        /// <summary>색 한 줄: 견본 · 16진수 칸(allowNone = ‘없음’ 단추 — 끝 색 같은 선택 값).</summary>
        void ColorRow(string title, Func<string> get, Action<string> set, bool allowNone)
        {
            var r = new VisualElement(); r.AddToClassList("ae-wrap"); body.Add(r);
            Lbl(r, title);
            if (allowNone) On(Btn(r, "없음", () => { Snap(); set(""); Commit(); }, "끝 색을 쓰지 않음(색 그대로)"), string.IsNullOrEmpty(get()));
            foreach (var hex in COLORS)
            {
                string hh = hex;
                var b = new Button(() => { Snap(); set(hh); Commit(); }) { tooltip = "#" + hex };
                b.AddToClassList("ae-onion-sw"); b.AddToClassList("fx-sw");
                ColorUtility.TryParseHtmlString("#" + hex, out var c);
                b.style.backgroundColor = c;
                b.EnableInClassList("ae-onion-sw--on", string.Equals(get(), hex, StringComparison.OrdinalIgnoreCase));
                r.Add(b);
            }
            var tf = new TextField { value = get() ?? "", isDelayed = true, maxLength = 7, tooltip = "16진수 색(예: FF9A3C)" };
            tf.AddToClassList("ae-text"); tf.style.width = 84;
            tf.RegisterValueChangedCallback(e =>
            {
                var v = (e.newValue ?? "").Trim().TrimStart('#').ToUpperInvariant();
                if (v.Length == 0 && allowNone) { Snap(); set(""); Commit(); return; }
                if (!ColorUtility.TryParseHtmlString("#" + v, out _)) { tf.SetValueWithoutNotify(get() ?? ""); return; }
                Snap(); set(v); Commit();
            });
            r.Add(tf);
        }

        /// <summary>
        /// 수치 한 줄: 이름을 좌우로 끌면 바뀜(Shift = 10배 거칠게 · Ctrl = 10배 섬세하게) · − · 숫자 칸 · +(Shift = 10배).
        /// 바꾸면 바로 미리보기에 반영, 저장은 손을 뗄 때. save = 저장 방법(비우면 카드 저장).
        /// </summary>
        void Num(VisualElement p, string name, Func<float> get, Action<float> set, float step, bool whole = false, Action save = null)
        {
            save ??= () => Commit(false);
            var row = new VisualElement(); row.AddToClassList("ws-tune-row"); p.Add(row);
            var l = new Label(name) { tooltip = "좌우로 끌어서 바꾸기 · Shift 10배 거칠게 · Ctrl 10배 섬세하게" };
            l.AddToClassList("ae-k"); l.AddToClassList("fx-drag"); row.Add(l);
            var fld = new FloatField { isDelayed = true };
            fld.AddToClassList("ae-int");
            void Show() => fld.SetValueWithoutNotify((float)Math.Round(get(), 3));
            Show();
            fld.RegisterValueChangedCallback(e =>
            {
                if (float.IsNaN(e.newValue) || float.IsInfinity(e.newValue)) { Show(); return; }
                Snap(); set(e.newValue); Show(); save();
            });
            void Do(float d) { Snap(); set((float)Math.Round(get() + d, 3)); Show(); save(); }
            var m = new Button { text = "−", tooltip = "Shift = 10배" }; m.AddToClassList("ae-btn");
            m.RegisterCallback<ClickEvent>(e => Do(-step * (e.shiftKey ? 10 : 1)));
            var pl = new Button { text = "+", tooltip = "Shift = 10배" }; pl.AddToClassList("ae-btn");
            pl.RegisterCallback<ClickEvent>(e => Do(step * (e.shiftKey ? 10 : 1)));
            row.Add(m); row.Add(fld); row.Add(pl);

            // 끌어서 바꾸기: 8px 마다 한 칸
            float startV = 0, startX = 0; bool dragging = false, moved = false;
            l.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0) return;
                dragging = true; moved = false; startV = get(); startX = e.position.x;
                l.CapturePointer(e.pointerId); e.StopPropagation();
            });
            l.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!dragging || !l.HasPointerCapture(e.pointerId)) return;
                float k = e.shiftKey ? 10 : e.ctrlKey || e.commandKey ? 0.1f : 1;
                float n = (e.position.x - startX) / 8f;
                float v = startV + (whole ? Mathf.Round(n * k) : n * k) * step;
                if (!moved && Mathf.Abs(e.position.x - startX) < 3) return;
                if (!moved) { moved = true; Snap(); }
                set((float)Math.Round(v, 3)); Show(); Live();
            });
            void Release(int id)
            {
                if (l.HasPointerCapture(id)) l.ReleasePointer(id);
                if (dragging && moved) save();
                dragging = moved = false;
            }
            l.RegisterCallback<PointerUpEvent>(e => Release(e.pointerId));
            l.RegisterCallback<PointerCaptureOutEvent>(e => { if (dragging && moved) save(); dragging = moved = false; });
        }

        /// <summary>끄는 중: 저장 없이 미리보기만 다시 맞춤.</summary>
        void Live()
        {
            var d = Dir();
            if (run != null && d != null) { run.card = card; d.Refresh(run); }
            tl.Mark();
        }

        static Button Btn(VisualElement p, string t, Action a, string tip, string extra = null)
        {
            var b = new Button(a) { text = t, tooltip = tip };
            b.AddToClassList("ae-btn");
            if (extra != null) b.AddToClassList(extra);
            p.Add(b);
            return b;
        }

        static void On(Button b, bool on) => b.EnableInClassList("ae-btn--on", on);
        static void Lbl(VisualElement p, string t) { var l = new Label(t); l.AddToClassList("ae-k"); p.Add(l); }
        static void Note(VisualElement p, string t) { var l = new Label(t); l.AddToClassList("ae-note"); p.Add(l); }

        // ───────── 프리셋(이름 붙인 카드) ─────────
        static string PresetDir => System.IO.Path.Combine(ArtLib.Dir, "fx-presets");
    }
}
