using System;
using System.Collections.Generic;
using System.Linq;
using MoriFx;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mori.Client
{
    // 연출 탭(CardPanel) 나눈 파일 — 프리셋 · 곡선 다듬기 · 시간표 (2026/11/30 정리 6: 역할별로 나눔. 필드는 모두 CardPanel.cs 에)
    public sealed partial class CardPanel
    {
        void Presets()
        {
            var row = new VisualElement(); row.AddToClassList("ae-wrap"); keyList.Add(row);
            Lbl(row, "프리셋");
            string[] files = Array.Empty<string>();
            try { if (System.IO.Directory.Exists(PresetDir)) files = System.IO.Directory.GetFiles(PresetDir, "*.json").OrderBy(x => x).ToArray(); } catch { }
            if (files.Length == 0) Lbl(row, "(아직 없음)");
            foreach (var f in files)
            {
                string ff = f, nm = System.IO.Path.GetFileNameWithoutExtension(f);
                Btn(row, nm, () =>
                {
                    FxCard c = null;
                    try { c = FxCard.FromJson(System.IO.File.ReadAllText(ff)); } catch { }
                    if (c == null) return;
                    Snap(); card.tracks = c.tracks; card.length = c.length; sel = card.tracks.Count > 0 ? 0 : -1; showPresets = false; Commit();
                }, "이 프리셋의 트랙 · 길이로 바꿈(되돌리기 가능)");
            }
            var sv = new VisualElement(); sv.AddToClassList("ae-wrap"); keyList.Add(sv);
            Lbl(sv, "지금 카드를 이름으로");
            var tf = new TextField { value = presetName, maxLength = 40 };
            tf.AddToClassList("ae-text"); tf.style.width = 160;
            tf.RegisterValueChangedCallback(e => presetName = e.newValue ?? "");
            sv.Add(tf);
            Btn(sv, "저장", () =>
            {
                var bad = System.IO.Path.GetInvalidFileNameChars();
                string n = new string((presetName ?? "").Trim().Select(ch => bad.Contains(ch) ? '_' : ch).ToArray());
                if (n.Length == 0) return;
                try
                {
                    System.IO.Directory.CreateDirectory(PresetDir);
                    var c = card.Clone(); c.key = n; c.name = n;
                    KitBackup.Before(System.IO.Path.Combine(PresetDir, n + ".json"));
                    System.IO.File.WriteAllText(System.IO.Path.Combine(PresetDir, n + ".json"), c.ToJson());
                }
                catch (Exception e) { Debug.LogWarning("[Mori] 프리셋 저장 실패: " + e.Message); }
                presetName = "";
                Rebuild();
            }, "킷 데이터(Data~/Fight/fx-presets)에 저장(같은 이름이면 덮어씀 — 덮기 전 자동 백업)");
        }

        // ───────── 곡선 직접 다듬기 ─────────
        /// <summary>세기 곡선 점 편집: 점 끌기 · 빈 곳 더블클릭 = 더하기 · 점 오른쪽 클릭 = 지우기. 끄는 중엔 미리보기만, 놓으면 저장.</summary>
        sealed class CurveBox : VisualElement
        {
            const float PAD = 10;
            readonly CardPanel P;
            readonly FxTrack k;
            List<Vector2> pts;
            int drag = -1;

            public CurveBox(CardPanel p, FxTrack k)
            {
                P = p; this.k = k;
                pts = FxCurve.Parse(k.pts);
                AddToClassList("fx-curve");
                generateVisualContent += Draw;
                RegisterCallback<PointerDownEvent>(Down);
                RegisterCallback<PointerMoveEvent>(Move);
                RegisterCallback<PointerUpEvent>(e => { if (this.HasPointerCapture(e.pointerId)) this.ReleasePointer(e.pointerId); End(); });
                RegisterCallback<PointerCaptureOutEvent>(_ => End());
            }

            Rect R => new Rect(PAD, PAD, Mathf.Max(10, contentRect.width - PAD * 2), Mathf.Max(10, contentRect.height - PAD * 2));
            Vector2 ToPx(Vector2 v) { var r = R; return new Vector2(r.x + v.x * r.width, r.yMax - v.y * r.height); }
            Vector2 FromPx(Vector2 p) { var r = R; return new Vector2(Mathf.Clamp01((p.x - r.x) / r.width), Mathf.Clamp01((r.yMax - p.y) / r.height)); }

            int Hit(Vector2 p)
            {
                int best = -1; float bd = 12;
                for (int i = 0; i < pts.Count; i++) { float d = Vector2.Distance(ToPx(pts[i]), p); if (d < bd) { bd = d; best = i; } }
                return best;
            }

            void Down(PointerDownEvent e)
            {
                var p = (Vector2)e.localPosition;
                int i = Hit(p);
                if (e.button == 1)
                {
                    if (i > 0 && i < pts.Count - 1) { P.Snap(); pts.RemoveAt(i); Save(true); }
                    e.StopPropagation(); return;
                }
                if (e.button != 0) return;
                if (i < 0 && e.clickCount >= 2)
                {
                    var v = FromPx(p);
                    P.Snap(); pts.Add(v); pts.Sort((a, b) => a.x.CompareTo(b.x)); Save(true);
                    e.StopPropagation(); return;
                }
                if (i >= 0) { P.Snap(); drag = i; this.CapturePointer(e.pointerId); }
                e.StopPropagation();
            }

            void Move(PointerMoveEvent e)
            {
                if (drag < 0 || !this.HasPointerCapture(e.pointerId)) return;
                var v = FromPx(e.localPosition);
                // 처음 · 끝 점은 시간 고정, 가운데 점은 이웃 점 사이에서만
                if (drag == 0) v.x = 0;
                else if (drag == pts.Count - 1) v.x = 1;
                else v.x = Mathf.Clamp(v.x, pts[drag - 1].x + 0.01f, pts[drag + 1].x - 0.01f);
                pts[drag] = v;
                k.pts = FxCurve.Format(pts);
                P.Live();
                MarkDirtyRepaint();
            }

            void End()
            {
                if (drag >= 0) { drag = -1; Save(false); }
            }

            void Save(bool rebuild)
            {
                k.pts = FxCurve.Format(pts);
                P.Commit(false);
                MarkDirtyRepaint();
            }

            void Draw(MeshGenerationContext ctx)
            {
                var p = ctx.painter2D;
                var r = R;
                if (contentRect.width < 30) return;
                p.fillColor = new Color(0.055f, 0.063f, 0.086f);
                p.BeginPath(); p.MoveTo(Vector2.zero); p.LineTo(new Vector2(contentRect.width, 0)); p.LineTo(new Vector2(contentRect.width, contentRect.height)); p.LineTo(new Vector2(0, contentRect.height)); p.ClosePath(); p.Fill();
                p.strokeColor = new Color(1, 1, 1, 0.08f); p.lineWidth = 1;
                for (int i = 0; i <= 4; i++)
                {
                    float x = r.x + r.width * i / 4f, y = r.y + r.height * i / 4f;
                    p.BeginPath(); p.MoveTo(new Vector2(x, r.y)); p.LineTo(new Vector2(x, r.yMax)); p.Stroke();
                    p.BeginPath(); p.MoveTo(new Vector2(r.x, y)); p.LineTo(new Vector2(r.xMax, y)); p.Stroke();
                }
                var col = TypeColor(k.type);
                p.strokeColor = col; p.lineWidth = 2.5f;
                p.BeginPath();
                int n = Mathf.Clamp(Mathf.RoundToInt(r.width / 3), 20, 200);
                for (int i = 0; i <= n; i++)
                {
                    float u = i / (float)n;
                    var pt = ToPx(new Vector2(u, Mathf.Clamp01(FxCurve.EvalPts(pts, u))));
                    if (i == 0) p.MoveTo(pt); else p.LineTo(pt);
                }
                p.Stroke();
                for (int i = 0; i < pts.Count; i++)
                {
                    var c = ToPx(pts[i]);
                    p.fillColor = i == drag ? Color.white : new Color(0.95f, 0.96f, 0.98f);
                    p.strokeColor = new Color(0.05f, 0.06f, 0.08f); p.lineWidth = 2;
                    p.BeginPath(); p.Arc(c, 6, new Angle(0, AngleUnit.Degree), new Angle(360, AngleUnit.Degree)); p.Fill(); p.Stroke();
                }
            }
        }

        // ───────── 시간표 ─────────
        /// <summary>
        /// 시간표 그림: 왼쪽 이름 칸 + 오른쪽 막대 칸.
        /// 눈금 줄 · 그림 띠를 누르고 끌면 재생선 이동, 막대 가운데를 끌면 옮기기, 오른끝 = 길이, 왼끝 = 시작(끝은 그대로).
        /// </summary>
        sealed class Timeline : VisualElement
        {
            const float NAME_W = 104, RULER = 22, BAND = 24, ROW = 26;
            readonly CardPanel P;
            readonly VisualElement names, canvas, nums;
            int drag;               // 0 없음 · 1 재생선 · 2 옮기기 · 3 오른끝 · 4 왼끝
            int dragTrack, downFrame, origAt, origLen;
            bool changed;
            string before;

            public Timeline(CardPanel p)
            {
                P = p;
                AddToClassList("fx-tl");
                names = new VisualElement(); names.AddToClassList("fx-tl-names"); Add(names);
                canvas = new VisualElement(); canvas.AddToClassList("fx-tl-canvas"); Add(canvas);
                nums = new VisualElement { pickingMode = PickingMode.Ignore }; nums.style.position = Position.Absolute; nums.style.left = 0; nums.style.top = 0; nums.style.right = 0; nums.style.bottom = 0; canvas.Add(nums);
                canvas.generateVisualContent += Draw;
                canvas.RegisterCallback<PointerDownEvent>(Down);
                canvas.RegisterCallback<PointerMoveEvent>(MoveEv);
                canvas.RegisterCallback<PointerUpEvent>(Up);
                canvas.RegisterCallback<PointerCaptureOutEvent>(_ => End());
                canvas.RegisterCallback<GeometryChangedEvent>(_ => Labels());
            }

            FxCard C => P.card;

            int Frames()
            {
                float end = P.EndSec();
                return Mathf.Max(10, Mathf.CeilToInt(end * C.fps) + 4);
            }

            float Ppf => Mathf.Max(0.5f, (canvas.contentRect.width - 8) / Frames());
            float X(float frame) => 4 + frame * Ppf;
            float FrameAt(float x) => (x - 4) / Ppf;

            public void Mark() => canvas.MarkDirtyRepaint();

            public void Rebuild()
            {
                names.Clear();
                float h = RULER + BAND + Mathf.Max(1, C.tracks.Count) * ROW + 4;
                style.height = h;
                var r0 = Name("", RULER); r0.text = "프레임";
                var r1 = Name("", BAND); r1.text = string.IsNullOrEmpty(C.preview) ? "캐릭터 —" : C.preview;
                for (int i = 0; i < C.tracks.Count; i++)
                {
                    var k = C.tracks[i];
                    int ii = i;
                    string label = TypeName(k.type) + (k.type == FxTrack.EFFECT && !string.IsNullOrEmpty(k.prefab) ? " " + k.prefab : k.type == FxTrack.SPRITE && !string.IsNullOrEmpty(k.anim) ? " " + k.anim : "");
                    var l = Name(label, ROW);
                    l.style.color = k.on ? TypeColor(k.type) : new Color(0.5f, 0.53f, 0.6f);
                    l.EnableInClassList("fx-tl-name--sel", i == P.sel);
                    l.tooltip = label;
                    l.RegisterCallback<PointerDownEvent>(e => { P.sel = ii; P.Rebuild(); e.StopPropagation(); });
                }
                Labels();
                Mark();
            }

            Label Name(string t, float h)
            {
                var l = new Label(t); l.AddToClassList("fx-tl-name"); l.style.height = h; names.Add(l);
                return l;
            }

            /// <summary>눈금 숫자(사이가 36px 이상 되게 간격을 고름).</summary>
            void Labels()
            {
                nums.Clear();
                if (canvas.contentRect.width < 20) return;
                int n = Frames();
                int step = 1;
                foreach (var s in new[] { 1, 2, 5, 10, 15, 20, 30, 60, 120 }) { step = s; if (s * Ppf >= 36) break; }
                for (int f = 0; f <= n; f += step)
                {
                    var l = new Label(f.ToString()) { pickingMode = PickingMode.Ignore };
                    l.AddToClassList("fx-tl-num");
                    l.style.left = X(f) + 2; l.style.top = 2;
                    nums.Add(l);
                }
            }

            void Draw(MeshGenerationContext ctx)
            {
                var p = ctx.painter2D;
                var r = canvas.contentRect;
                if (r.width < 20) return;
                int n = Frames();
                float ppf = Ppf;
                // 바탕 · 카드 길이 밖은 어둡게
                Fill(p, 0, 0, r.width, r.height, new Color(0.055f, 0.063f, 0.086f));
                Fill(p, X(C.length), 0, r.width - X(C.length), r.height, new Color(0, 0, 0, 0.35f));
                // 눈금
                int minor = ppf >= 6 ? 1 : ppf >= 2 ? 5 : 10;
                for (int f = 0; f <= n; f += minor)
                {
                    bool major = f % (minor * 5) == 0 || f % 10 == 0;
                    Line(p, X(f), major ? 0 : RULER * 0.55f, X(f), RULER, major ? new Color(0.55f, 0.6f, 0.7f) : new Color(0.3f, 0.34f, 0.42f), 1);
                    if (major) Line(p, X(f), RULER, X(f), r.height, new Color(1, 1, 1, 0.05f), 1);
                }
                Line(p, X(C.length), 0, X(C.length), r.height, new Color(0.99f, 0.84f, 0.21f, 0.8f), 2);       // 카드 끝(노랑)

                // 그림 띠: 캐릭터 동작의 컷 경계(히트스톱으로 늘어난 시간 반영)
                var a = string.IsNullOrEmpty(C.preview) ? null : ArtLib.Get(C.preview);
                float by = RULER + 2, bh = BAND - 4;
                if (a != null && a.Frames.Length > 0)
                {
                    // 카드 프레임 f 의 캐릭터 시간 → 컷 번호. 컷이 바뀌는 곳마다 칸을 나눔
                    int last = -1; float start = 0; int ci = 0;
                    float acc = 0, step = C.Sec(1);
                    for (int f = 0; f <= n; f++)
                    {
                        if (f > 0) acc += step * FxDirector.EvalCard(C, C.Sec(f - 1)).ScaleOf(P.HeroOwner);
                        int idx = f == n ? -2 : a.IndexAt(acc * 1000f);
                        if (idx != last)
                        {
                            if (last >= 0)
                            {
                                var col = ci % 2 == 0 ? new Color(0.24f, 0.29f, 0.4f) : new Color(0.17f, 0.2f, 0.28f);
                                Fill(p, X(start), by, X(f) - X(start) - 1, bh, col);
                                ci++;
                            }
                            last = idx; start = f;
                        }
                    }
                }
                else Fill(p, X(0), by, X(n) - X(0), bh, new Color(0.12f, 0.13f, 0.17f));

                // 트랙 막대
                for (int i = 0; i < C.tracks.Count; i++)
                {
                    var k = C.tracks[i];
                    float y = RULER + BAND + i * ROW + 3, h = ROW - 6;
                    if (i == P.sel) Fill(p, 0, y - 3, r.width, ROW, new Color(1, 1, 1, 0.05f));
                    var (x0, x1, auto) = Bar(k);
                    var col = k.on ? TypeColor(k.type) : new Color(0.4f, 0.42f, 0.48f);
                    Fill(p, x0, y, Mathf.Max(3, x1 - x0), h, new Color(col.r, col.g, col.b, auto ? 0.45f : 0.75f));
                    // 화면 트랙: 세기 곡선을 막대 안에
                    if (k.IsScreen && x1 - x0 > 6)
                    {
                        p.strokeColor = new Color(0.05f, 0.06f, 0.08f, 0.9f); p.lineWidth = 1.5f;
                        p.BeginPath();
                        int seg = Mathf.Clamp(Mathf.RoundToInt((x1 - x0) / 3), 4, 80);
                        for (int s = 0; s <= seg; s++)
                        {
                            float u = s / (float)seg;
                            float v = FxCurve.Eval(k, u);
                            var pt = new Vector2(x0 + (x1 - x0) * u, y + h - 2 - (h - 4) * v);
                            if (s == 0) p.MoveTo(pt); else p.LineTo(pt);
                        }
                        p.Stroke();
                    }
                    if (i == P.sel)
                    {
                        p.strokeColor = Color.white; p.lineWidth = 2;
                        p.BeginPath(); p.MoveTo(new Vector2(x0, y)); p.LineTo(new Vector2(x1, y)); p.LineTo(new Vector2(x1, y + h)); p.LineTo(new Vector2(x0, y + h)); p.ClosePath(); p.Stroke();
                    }
                    // 끝 손잡이
                    Fill(p, x1 - 3, y + 3, 2, h - 6, new Color(0.05f, 0.06f, 0.08f, 0.8f));
                }

                // 재생선
                float px = X(P.t * C.fps);
                Line(p, px, 0, px, r.height, new Color(1f, 0.35f, 0.35f), 2);
                p.fillColor = new Color(1f, 0.35f, 0.35f);
                p.BeginPath(); p.MoveTo(new Vector2(px - 6, 0)); p.LineTo(new Vector2(px + 6, 0)); p.LineTo(new Vector2(px, 8)); p.ClosePath(); p.Fill();
            }

            (float x0, float x1, bool auto) Bar(FxTrack k)
            {
                var pd = P.Dir();
                float dur = pd != null ? pd.Dur(C, k) : C.Sec(Mathf.Max(1, k.frames));
                // 여러 개 · 시작 무작위면 마지막 것이 끝날 수 있는 곳까지
                return (X(k.at), X(k.at + FxDirector.LastStart(k) + dur * C.fps), k.frames == 0 && k.type == FxTrack.EFFECT);
            }

            static void Fill(Painter2D p, float x, float y, float w, float h, Color c)
            {
                if (w <= 0 || h <= 0) return;
                p.fillColor = c;
                p.BeginPath(); p.MoveTo(new Vector2(x, y)); p.LineTo(new Vector2(x + w, y)); p.LineTo(new Vector2(x + w, y + h)); p.LineTo(new Vector2(x, y + h)); p.ClosePath(); p.Fill();
            }

            static void Line(Painter2D p, float x0, float y0, float x1, float y1, Color c, float w)
            {
                p.strokeColor = c; p.lineWidth = w;
                p.BeginPath(); p.MoveTo(new Vector2(x0, y0)); p.LineTo(new Vector2(x1, y1)); p.Stroke();
            }

            void Down(PointerDownEvent e)
            {
                if (e.button != 0) return;
                var pos = (Vector2)e.localPosition;
                float fr = FrameAt(pos.x);
                drag = 0; changed = false;
                if (pos.y < RULER + BAND)
                {
                    drag = 1;
                    P.Seek(P.card.Sec(Mathf.Max(0, Mathf.RoundToInt(fr))));
                }
                else
                {
                    int i = Mathf.FloorToInt((pos.y - RULER - BAND) / ROW);
                    if (i >= 0 && i < C.tracks.Count)
                    {
                        var k = C.tracks[i];
                        var (x0, x1, auto) = Bar(k);
                        if (P.sel != i) { P.sel = i; P.Rebuild(); }
                        if (pos.x >= x0 - 6 && pos.x <= x1 + 6)
                        {
                            drag = !auto && pos.x >= x1 - 7 ? 3 : pos.x <= x0 + 6 && x1 - x0 > 14 ? 4 : 2;
                            dragTrack = i; downFrame = Mathf.RoundToInt(fr); origAt = k.at; origLen = k.frames;
                            before = C.ToJson();
                        }
                        else { drag = 1; P.Seek(P.card.Sec(Mathf.Max(0, Mathf.RoundToInt(fr)))); }
                    }
                    else { drag = 1; P.Seek(P.card.Sec(Mathf.Max(0, Mathf.RoundToInt(fr)))); }
                }
                if (drag != 0) { canvas.CapturePointer(e.pointerId); e.StopPropagation(); }
            }

            void MoveEv(PointerMoveEvent e)
            {
                if (drag == 0 || !canvas.HasPointerCapture(e.pointerId)) return;
                float fr = FrameAt(e.localPosition.x);
                if (drag == 1) { P.Seek(P.card.Sec(Mathf.Max(0, Mathf.RoundToInt(fr)))); return; }
                if (dragTrack < 0 || dragTrack >= C.tracks.Count) return;
                var k = C.tracks[dragTrack];
                int d = Mathf.RoundToInt(fr) - downFrame;
                int at = k.at, len = k.frames;
                if (drag == 2) at = Mathf.Clamp(origAt + d, 0, 600);
                else if (drag == 3) len = Mathf.Clamp((origLen > 0 ? origLen : 1) + d, 1, 600);
                else if (drag == 4)
                {
                    int end = origAt + Mathf.Max(1, origLen);
                    at = Mathf.Clamp(origAt + d, 0, end - 1);
                    if (origLen > 0) len = end - at;
                }
                if (at == k.at && len == k.frames) return;
                k.at = at; k.frames = len;
                changed = true;
                var dir = P.Dir();
                if (P.run != null && dir != null) { P.run.card = C; dir.Refresh(P.run); }
                Mark();
            }

            void Up(PointerUpEvent e)
            {
                if (canvas.HasPointerCapture(e.pointerId)) canvas.ReleasePointer(e.pointerId);
                End();
            }

            void End()
            {
                if (drag >= 2 && changed && before != null)
                {
                    P.undo.Add((before, null, null)); if (P.undo.Count > 100) P.undo.RemoveAt(0);
                    P.redo.Clear();
                    P.Commit();
                }
                drag = 0; changed = false; before = null;
            }
        }
    }
}
