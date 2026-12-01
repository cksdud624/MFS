#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using InGame.Fx;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kit.Tool
{
    //연출 칸(CardPanel)의 트랙 칸(놓을 자리 · 이동 · 셰이더 값 · 중심 · 곡선 · 색), 빠른 조율, UI 도우미. 필드는 CardPanel.cs에 있다
    public sealed partial class CardPanel
    {
        #region Private - Track Sections
        /// <summary>놓을 자리 칸. 기준점, 비켜 놓기, 크기, 회전, 방향과 여러 개 띄우기(무작위)를 고친다</summary>
        private void BuildPlace(FxTrack k)
        {
            var an = new VisualElement(); an.AddToClassList("ae-wrap"); _body.Add(an);
            Lbl(an, "기준점");
            foreach (var (id, nm) in Anchors) { string ii = id; SetOn(Btn(an, nm, () => { Snap(); k.anchor = ii; Commit(); }, AnchorTip(id)), k.anchor == id); }
            Num(_body, "옆으로(U · 바라보는 쪽 +)", () => k.x, v => k.x = v, 0.02f);
            Num(_body, "위로(U)", () => k.y, v => k.y = v, 0.02f);
            Num(_body, "크기(배)", () => k.scale, v => k.scale = Mathf.Clamp(v, 0.01f, 50), 0.1f);
            Num(_body, "회전(도)", () => k.rot, v => k.rot = Mathf.Repeat(v + 180, 360) - 180, 15);
            var am = new VisualElement(); am.AddToClassList("ae-wrap"); _body.Add(am);
            Lbl(am, "방향");
            SetOn(Btn(am, "좌우만", () => { Snap(); k.aim = "face"; Commit(); }, "바라보는 쪽에 따라 좌우만 뒤집음"), k.aim != "dir");
            SetOn(Btn(am, "움직이는 · 치는 방향", () => { Snap(); k.aim = "dir"; Commit(); },
                "대쉬 8방향(위 · 아래 · 대각) · 점프 = 위 · 착지 = 아래 · 타격 = 맞은 쪽으로 돌림. 오른쪽을 보는 그림 · 프리팹 기준, 비켜 놓기(옆 · 위)도 같이 돌아감"), k.aim == "dir");
            if (k.aim == "dir")
            {
                Lbl(am, "미리보기:");
                SetOn(Btn(am, "기본", () => { _previewDir = Vector2.zero; StopRun(); Rebuild(); }, "순간마다 기본 방향(바라보는 쪽)"), _previewDir == Vector2.zero);
                foreach (var (nm, d) in PreviewDirs) { var dd = d; SetOn(Btn(am, nm, () => { _previewDir = dd; StopRun(); Rebuild(); }, "작업실 미리보기에서 이 방향으로 시험(카드엔 저장 안 됨)"), _previewDir == d); }
            }

            //여러 개 띄우기와 무작위
            var rh = new VisualElement(); rh.AddToClassList("ae-wrap"); _body.Add(rh);
            var rl = new Label("여러 개 · 무작위"); rl.AddToClassList("ae-sec"); rh.Add(rl);
            Btn(rh, "무작위 다시 굴리기", () => { var d = Dir(); if (_run != null && d != null) d.Reroll(_run); }, "같은 설정으로 다른 경우 보기(게임에선 터질 때마다 새로 굴림)");
            Num(_body, "개수", () => k.count, v => k.count = Mathf.Clamp(Mathf.RoundToInt(v), 1, 64), 1, true);
            Num(_body, "하나씩 늦게(프레임 · 차례로)", () => k.gap, v => k.gap = Mathf.Clamp(Mathf.RoundToInt(v), 0, 120), 1, true);
            Num(_body, "시작 무작위(0 ~ 프레임)", () => k.jat, v => k.jat = Mathf.Clamp(Mathf.RoundToInt(v), 0, 120), 1, true);
            Num(_body, "위치 무작위 옆(± U)", () => k.jx, v => k.jx = Mathf.Clamp(v, 0, 20), 0.01f);
            Num(_body, "위치 무작위 위(± U)", () => k.jy, v => k.jy = Mathf.Clamp(v, 0, 20), 0.01f);
            Num(_body, "회전 무작위(± 도)", () => k.jrot, v => k.jrot = Mathf.Clamp(v, 0, 180), 5);
            Num(_body, "크기 무작위(± 배 · 0.2 = ±20%)", () => k.jscale, v => k.jscale = Mathf.Clamp(v, 0, 0.95f), 0.05f);
            var tg = new VisualElement(); tg.AddToClassList("ae-wrap"); _body.Add(tg);
            SetOn(Btn(tg, k.flip ? "방향 따라 뒤집기: 켬" : "방향 따라 뒤집기: 끔", () => { Snap(); k.flip = !k.flip; Commit(); }, "왼쪽을 보면 좌우를 뒤집음(오른쪽을 보는 그림 · 프리팹 기준)"), k.flip);
            SetOn(Btn(tg, k.follow ? "따라가기: 켬" : "따라가기: 끔", () => { Snap(); k.follow = !k.follow; Commit(); }, "켬 = 기준을 따라 움직임(쓰는 쪽 · 맞는 쪽 = 그 캐릭터, 둘 사이 = 두 캐릭터의 가운데) · 끔 = 나온 자리에 남음"), k.follow);
        }

        private static string AnchorTip(string id) => id switch
        {
            "self" => "이 순간을 쓰는 캐릭터 발밑",
            "target" => "상대 캐릭터 발밑",
            "hit" => "타격 · 피격 지점: 휘두를 땐 공격 판정 가운데, 적중 · 맞음 · 피격 땐 실제로 맞은 곳(그 밖엔 쓰는 쪽)",
            _ => "두 캐릭터 몸 사이: 두 히트박스(몸) 가운데의 가운데 — 따라가기를 켜면 둘이 움직여도 계속 가운데",
        };

        /// <summary>이동, 늘이기, 흐려지기 칸 (이펙트와 그림 트랙)</summary>
        private void BuildMotion(FxTrack k)
        {
            var mh = new VisualElement(); mh.AddToClassList("ae-wrap"); _body.Add(mh);
            var ml = new Label("이동 · 늘이기"); ml.AddToClassList("ae-sec"); mh.Add(ml);
            Num(_body, "날아가기 옆(U · 바라보는 쪽 +)", () => k.mx, v => k.mx = Mathf.Clamp(v, -60, 60), 0.05f);
            Num(_body, "날아가기 위(U)", () => k.my, v => k.my = Mathf.Clamp(v, -60, 60), 0.05f);
            var me = new VisualElement(); me.AddToClassList("ae-wrap"); _body.Add(me);
            Lbl(me, "이동 모양");
            foreach (var (id, nm, tip) in new[] { ("out", "빠르게 출발", "처음에 확 나가고 끝에서 느려짐(참격)"), ("linear", "고르게", "같은 속도"), ("in", "천천히 출발", "점점 빨라짐") })
            { string ii = id; SetOn(Btn(me, nm, () => { Snap(); k.mease = ii; Commit(); }, tip), k.mease == id); }
            var tr = new VisualElement(); tr.AddToClassList("ae-wrap"); _body.Add(tr);
            Lbl(tr, "늘이기(끝점)");
            SetOn(Btn(tr, "안 함", () => { Snap(); k.to = ""; Commit(); }, "늘이지 않음"), string.IsNullOrEmpty(k.to));
            foreach (var (id, nm) in Anchors) { string ii = id; SetOn(Btn(tr, nm, () => { Snap(); k.to = ii; Commit(); }, "시작점(기준점 + 비켜 놓기)에서 여기까지 길게 늘임 — 번개 · 빔. 그림은 왼쪽 가운데가 시작점, 폭이 길이가 됨"), k.to == id); }
            if (k.type == FxTrack.Sprite)
            {
                Num(_body, "나타나기(프레임)", () => k.fadeIn, v => k.fadeIn = Mathf.Clamp(Mathf.RoundToInt(v), 0, 240), 1, true);
                Num(_body, "사라지기(프레임)", () => k.fadeOut, v => k.fadeOut = Mathf.Clamp(Mathf.RoundToInt(v), 0, 240), 1, true);
                BuildColorRow("끝 색(길이 동안 바뀜)", () => k.color2, v => k.color2 = v, true);
            }
        }

        /// <summary>셰이더 값 곡선 칸. 머티리얼 값(침식, 발광, 일렁임 …)을 트랙 길이 동안 from에서 to로 바꾼다. 프리셋 단추로 시작한다</summary>
        private void BuildMats(FxTrack k)
        {
            k.mats ??= new List<FxParam>();
            var hd = new VisualElement(); hd.AddToClassList("ae-wrap"); _body.Add(hd);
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
                var r = new VisualElement(); r.AddToClassList("ae-wrap"); _body.Add(r);
                var tf = new TextField { value = m.name, isDelayed = true, maxLength = 40, tooltip = "머티리얼 값 이름(Fx/Erode: _Erode 침식 · _Glow 밝기 · _Wobble 일렁임 · _EdgeGlow 가장자리 · _Scroll 흐름 · _EdgeWidth 가장자리 폭)" };
                tf.AddToClassList("ae-text"); tf.style.width = 120;
                tf.RegisterValueChangedCallback(e => { Snap(); m.name = (e.newValue ?? "").Trim(); Commit(); });
                r.Add(tf);
                foreach (var (id, cn) in FxCurve.All)
                {
                    if (id == "custom" && m.curve != "custom") continue;
                    string cc = id;
                    SetOn(Btn(r, cn, () => { Snap(); m.curve = cc; Commit(); }, "값이 바뀌는 모양"), m.curve == id);
                }
                Btn(r, "지우기", () => { Snap(); k.mats.RemoveAt(ii); Commit(); }, "이 값 곡선 지우기");
                Num(_body, $"  {m.name} 처음", () => m.from, v => m.from = v, 0.05f);
                Num(_body, $"  {m.name} 끝", () => m.to, v => m.to = v, 0.05f);
            }
            if (k.mats.Count > 0 && k.type == FxTrack.Effect)
                Note(_body, "프리팹의 머티리얼에 그 이름의 값이 있어야 바뀌어요(Fx/Erode 셰이더를 쓰면 위 프리셋이 모두 먹어요).");
        }

        /// <summary>화면 효과의 중심을 고르는 칸 (화면 가운데 또는 기준점 + 비켜 놓기)</summary>
        private void BuildCenter(FxTrack k, string title)
        {
            var zr = new VisualElement(); zr.AddToClassList("ae-wrap"); _body.Add(zr);
            Lbl(zr, title);
            SetOn(Btn(zr, "화면 가운데", () => { Snap(); k.anchor = "screen"; Commit(); }, "화면 가운데"), k.anchor == "screen");
            foreach (var (id, nm) in Anchors) { string ii = id; SetOn(Btn(zr, nm, () => { Snap(); k.anchor = ii; Commit(); }, AnchorTip(id)), k.anchor == id); }
            if (k.anchor != "screen")
            {
                Num(_body, "중심 옆으로(U · 바라보는 쪽 +)", () => k.x, v => k.x = v, 0.02f);
                Num(_body, "중심 위로(U)", () => k.y, v => k.y = v, 0.02f);
            }
        }

        /// <summary>세기 곡선을 고르는 칸. ‘직접’을 고르면 점을 끌어 다듬는 칸(CurveBox)이 붙는다</summary>
        private void BuildCurve(FxTrack k)
        {
            var r = new VisualElement(); r.AddToClassList("ae-wrap"); _body.Add(r);
            Lbl(r, "세기 곡선");
            foreach (var (id, nm) in FxCurve.All)
            {
                string ii = id;
                SetOn(Btn(r, nm, () =>
                {
                    Snap();
                    //‘직접’은 지금 곡선을 점 6개로 바꾼 데서 시작한다. 거기서 끌어서 다듬는다
                    if (ii == "custom" && k.curve != "custom") k.pts = FxCurve.Sample(k.curve);
                    k.curve = ii; Commit();
                }, ii == "custom" ? "지금 곡선을 점으로 바꿔 직접 다듬기" : "시간에 따라 세기가 변하는 모양"), k.curve == id);
            }
            if (k.curve == "custom")
            {
                _body.Add(new CurveBox(this, k));
                Note(_body, "점 끌기 · 빈 곳 더블클릭 = 점 더하기 · 점 오른쪽 클릭 = 지우기 · 처음 · 끝 점은 좌우로 안 움직여요.");
            }
        }

        private void BuildColors(FxTrack k, string title) => BuildColorRow(title, () => k.color, v => k.color = v, false);

        /// <summary>색 한 줄. 견본 단추와 16진수 칸을 놓는다 (allowNone = ‘없음’ 단추를 둔다. 끝 색처럼 안 써도 되는 값)</summary>
        private void BuildColorRow(string title, Func<string> get, Action<string> set, bool allowNone)
        {
            var r = new VisualElement(); r.AddToClassList("ae-wrap"); _body.Add(r);
            Lbl(r, title);
            if (allowNone) SetOn(Btn(r, "없음", () => { Snap(); set(""); Commit(); }, "끝 색을 쓰지 않음(색 그대로)"), string.IsNullOrEmpty(get()));
            foreach (var hex in ColorPalette)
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
        #endregion

        #region Private - Tweak
        /// <summary>
        /// 빠른 조율 칸. 프리팹 안의 파티클 시스템을 찾아 자주 쓰는 값만 배율로 고친다 (크기, 속도, 수명, 수량, 밝기, 중력, 색).
        /// ‘전체’는 모든 시스템에, 하나를 고르면 그 시스템에만 걸린다 (둘은 곱해진다). 이 프리팹을 쓰는 모든 카드에 같이 적용된다
        /// </summary>
        private void BuildTweak(string prefab)
        {
            var sys = FxTweaks.Systems(PrefabLib.Get(prefab));
            if (sys.Count == 0) { Note(_body, "이 프리팹엔 파티클 시스템이 없어서 빠른 조율 값이 없어요."); return; }
            var hd = new VisualElement(); hd.AddToClassList("ae-wrap"); _body.Add(hd);
            var tl0 = new Label("빠른 조율 — " + prefab); tl0.AddToClassList("ae-sec"); hd.Add(tl0);
            var sr = new VisualElement(); sr.AddToClassList("ae-wrap"); _body.Add(sr);
            if (_tweakSystem != "" && !sys.Any(x => x.path == _tweakSystem)) _tweakSystem = "";
            var t0 = FxTweaks.Find(prefab);
            SetOn(Btn(sr, "전체", () => { _tweakSystem = ""; Rebuild(); }, "모든 파티클 시스템에 같이 곱함"), _tweakSystem == "");
            foreach (var (path, _) in sys)
            {
                string pp = path;
                bool changed = t0?.Get(path, false) is FxTweakSys ts && !ts.IsDefault;
                var b = Btn(sr, path == "." ? "(맨 위)" : path, () => { _tweakSystem = pp; Rebuild(); }, "이 파티클 시스템에만" + (changed ? " · 바꾼 값 있음" : ""));
                SetOn(b, _tweakSystem == path);
                if (changed && _tweakSystem != path) b.AddToClassList("ws-fx-used");
            }

            string sp = _tweakSystem;
            FxTweakSys G() => FxTweaks.Find(prefab)?.Get(sp, false);
            FxTweakSys S() => FxTweaks.Get(prefab).Get(sp, true);
            void Save() { FxTweaks.Save(FxTweaks.Get(prefab)); RefreshPreview(); }
            Num(_body, "크기(배)", () => G()?.size ?? 1, v => S().size = Mathf.Clamp(v, 0, 20), 0.05f, false, Save);
            Num(_body, "속도(배)", () => G()?.speed ?? 1, v => S().speed = Mathf.Clamp(v, 0, 20), 0.05f, false, Save);
            Num(_body, "수명(배)", () => G()?.life ?? 1, v => S().life = Mathf.Clamp(v, 0.01f, 20), 0.05f, false, Save);
            Num(_body, "수량(배)", () => G()?.count ?? 1, v => S().count = Mathf.Clamp(v, 0, 20), 0.1f, false, Save);
            Num(_body, "밝기(배 · 1 넘으면 HDR)", () => G()?.glow ?? 1, v => S().glow = Mathf.Clamp(v, 0, 20), 0.1f, false, Save);
            Num(_body, "중력(배)", () => G()?.gravity ?? 1, v => S().gravity = Mathf.Clamp(v, -20, 20), 0.1f, false, Save);
            var cr = new VisualElement(); cr.AddToClassList("ae-wrap"); _body.Add(cr);
            Lbl(cr, "색 곱하기");
            foreach (var hex in ColorPalette)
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

            var ft = new VisualElement(); ft.AddToClassList("ae-wrap"); _body.Add(ft);
            Btn(ft, sp == "" ? "전체 배율 원래대로" : "이 시스템 원래대로", () => { Snap(); var t = FxTweaks.Get(prefab); t.systems.RemoveAll(x => x.path == sp); Save(); Rebuild(); }, "고른 칸의 값을 모두 1(원래 값)로");
            var cur = FxTweaks.Find(prefab);
            bool any = cur != null && !cur.IsDefault;
            if (any)
                Note(_body, "바꾼 값: " + string.Join(" · ", cur.systems.Where(x => !x.IsDefault).Select(Describe)));
            var bb = Btn(ft, _bakeArmed ? "정말 적용? (원본은 킷 백업에)" : "프리팹에 적용", () =>
            {
                if (!_bakeArmed) { _bakeArmed = true; _bakeMessage = null; Rebuild(); return; }
                _bakeArmed = false;
                _bakeMessage = FxTweaks.BakeToPrefab(prefab);
                StopRun();
                _undo.Clear(); _redo.Clear();
                Rebuild();
            }, "조율 값을 프리팹 파일에 써 넣음(에디터 Play 중에만) — 쓰기 전에 원본을 백업. 적용하면 조율 값은 1로 돌아감(이제 프리팹이 그 값)", _bakeArmed ? "ae-btn--main" : null);
            bb.SetEnabled(any);
            if (_bakeArmed) Btn(ft, "취소", () => { _bakeArmed = false; Rebuild(); }, "적용하지 않음");
            if (!string.IsNullOrEmpty(_bakeMessage)) Note(_body, _bakeMessage);
        }

        /// <summary>조율 값 하나를 "경로 크기×1.2 속도×0.8 …" 꼴의 글로 만든다 (바꾼 값만)</summary>
        private static string Describe(FxTweakSys x)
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
        #endregion

        #region Private - Widgets
        /// <summary>
        /// 수치 한 줄. 이름을 좌우로 끌면 값이 바뀌고(Shift = 10배 거칠게, Ctrl = 10배 섬세하게), 그 옆에 −, 숫자 칸, +(Shift = 10배)를 놓는다.
        /// 바꾸면 바로 미리보기에 반영하고 저장은 손을 뗄 때 한다. whole = 정수 단위로만 끈다. save = 저장하는 방법 (비우면 카드를 저장한다)
        /// </summary>
        private void Num(VisualElement p, string name, Func<float> get, Action<float> set, float step, bool whole = false, Action save = null)
        {
            save ??= () => Commit(false);
            var row = new VisualElement(); row.AddToClassList("ws-tune-row"); p.Add(row);
            var l = new Label(name) { tooltip = "좌우로 끌어서 바꾸기 · Shift 10배 거칠게 · Ctrl 10배 섬세하게" };
            l.AddToClassList("ae-k"); l.AddToClassList("fx-drag"); row.Add(l);
            var fld = new FloatField { isDelayed = true };
            fld.AddToClassList("ae-int");
            void Show() => fld.SetValueWithoutNotify((float)Math.Round(get(), ValueDigits));
            Show();
            fld.RegisterValueChangedCallback(e =>
            {
                if (float.IsNaN(e.newValue) || float.IsInfinity(e.newValue)) { Show(); return; }
                Snap(); set(e.newValue); Show(); save();
            });
            void Do(float d) { Snap(); set((float)Math.Round(get() + d, ValueDigits)); Show(); save(); }
            var m = new Button { text = "−", tooltip = "Shift = 10배" }; m.AddToClassList("ae-btn");
            m.RegisterCallback<ClickEvent>(e => Do(-step * (e.shiftKey ? StepScaleCoarse : 1)));
            var pl = new Button { text = "+", tooltip = "Shift = 10배" }; pl.AddToClassList("ae-btn");
            pl.RegisterCallback<ClickEvent>(e => Do(step * (e.shiftKey ? StepScaleCoarse : 1)));
            row.Add(m); row.Add(fld); row.Add(pl);

            //끌어서 바꾸기 : DragPixelsPerStep마다 한 칸(step)씩 바뀐다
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
                float k = e.shiftKey ? StepScaleCoarse : e.ctrlKey || e.commandKey ? StepScaleFine : 1;
                float n = (e.position.x - startX) / DragPixelsPerStep;
                float v = startV + (whole ? Mathf.Round(n * k) : n * k) * step;
                if (!moved && Mathf.Abs(e.position.x - startX) < DragStartDistance) return;
                if (!moved) { moved = true; Snap(); }
                set((float)Math.Round(v, ValueDigits)); Show(); RefreshPreview();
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

        /// <summary>단추를 만들어 붙인다. extra = 더할 USS 클래스</summary>
        private static Button Btn(VisualElement p, string t, Action a, string tip, string extra = null)
        {
            var b = new Button(a) { text = t, tooltip = tip };
            b.AddToClassList("ae-btn");
            if (extra != null) b.AddToClassList(extra);
            p.Add(b);
            return b;
        }

        /// <summary>단추를 켜진(골라진) 모양으로 바꾼다</summary>
        private static void SetOn(Button b, bool on) => b.EnableInClassList("ae-btn--on", on);
        //Lbl = 줄 앞의 이름표, Note = 안내 글
        private static void Lbl(VisualElement p, string t) { var l = new Label(t); l.AddToClassList("ae-k"); p.Add(l); }
        private static void Note(VisualElement p, string t) { var l = new Label(t); l.AddToClassList("ae-note"); p.Add(l); }
        #endregion
    }
}
#endif
