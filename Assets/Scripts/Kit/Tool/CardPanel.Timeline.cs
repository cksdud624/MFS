#if UNITY_EDITOR
using System.Collections.Generic;
using InGame.Fx;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kit.Tool
{
    //연출 칸(CardPanel)의 곡선 다듬기 칸과 시간표. 둘 다 연출 칸의 상태를 직접 읽고 고치는 중첩 클래스다. 필드는 CardPanel.cs에 있다
    public sealed partial class CardPanel
    {
        #region Types
        /// <summary>
        /// 세기 곡선의 점을 직접 다듬는 칸. 점 끌기 · 빈 곳 더블클릭 = 더하기 · 점 오른쪽 클릭 = 지우기.
        /// 끄는 중에는 미리보기만 맞추고, 놓을 때 저장한다.
        /// </summary>
        private sealed class CurveBox : VisualElement
        {
            #region Fields
            //곡선을 그리는 영역의 안쪽 여백(px)
            private const float PlotPad = 10;
            //곡선을 그리는 영역의 최소 크기(px). 배치가 끝나기 전의 0 크기로 나누지 않게 한다
            private const float PlotMinSize = 10;
            //이보다 좁으면(px) 아직 배치 전이라고 보고 그리지 않는다
            private const float DrawMinWidth = 30;
            //점을 잡을 수 있는 거리(px)
            private const float PointGrabRadius = 12;
            //가운데 점이 이웃 점과 벌려야 하는 최소 시간 간격(0~1). 점의 순서가 뒤집히지 않게 한다
            private const float PointMinGap = 0.01f;

            //Snap, Commit, RefreshPreview를 부를 연출 칸
            private readonly CardPanel _panel;
            //곡선을 고치는 트랙
            private readonly FxTrack _track;
            //곡선의 점(x = 시간 0~1, y = 세기 0~1). 시간 순으로 놓여 있다
            private List<Vector2> _points;
            //끌고 있는 점의 번호. -1이면 끌고 있지 않다
            private int _drag = -1;

            private Rect PlotRect => new Rect(PlotPad, PlotPad, Mathf.Max(PlotMinSize, contentRect.width - PlotPad * 2), Mathf.Max(PlotMinSize, contentRect.height - PlotPad * 2));
            #endregion

            #region Init
            public CurveBox(CardPanel panel, FxTrack track)
            {
                _panel = panel;
                _track = track;
                _points = FxCurve.Parse(track.pts);
                AddToClassList("fx-curve");
                generateVisualContent += Draw;
                RegisterCallback<PointerDownEvent>(HandlePointerDown);
                RegisterCallback<PointerMoveEvent>(HandlePointerMove);
                RegisterCallback<PointerUpEvent>(e => { if (this.HasPointerCapture(e.pointerId)) this.ReleasePointer(e.pointerId); EndDrag(); });
                RegisterCallback<PointerCaptureOutEvent>(_ => EndDrag());
            }
            #endregion

            #region Event Handlers
            private void HandlePointerDown(PointerDownEvent e)
            {
                var p = (Vector2)e.localPosition;
                int i = HitPoint(p);
                if (e.button == (int)MouseButton.RightMouse)
                {
                    //처음과 끝 점은 지우지 않는다
                    if (i > 0 && i < _points.Count - 1) { _panel.Snap(); _points.RemoveAt(i); Save(); }
                    e.StopPropagation(); return;
                }
                if (e.button != (int)MouseButton.LeftMouse) return;
                if (i < 0 && e.clickCount >= 2)
                {
                    var v = FromPx(p);
                    _panel.Snap(); _points.Add(v); _points.Sort((a, b) => a.x.CompareTo(b.x)); Save();
                    e.StopPropagation(); return;
                }
                if (i >= 0) { _panel.Snap(); _drag = i; this.CapturePointer(e.pointerId); }
                e.StopPropagation();
            }

            private void HandlePointerMove(PointerMoveEvent e)
            {
                if (_drag < 0 || !this.HasPointerCapture(e.pointerId)) return;
                var v = FromPx(e.localPosition);
                //처음과 끝 점은 시간을 고정하고, 가운데 점은 이웃 점 사이에서만 움직인다
                if (_drag == 0) v.x = 0;
                else if (_drag == _points.Count - 1) v.x = 1;
                else v.x = Mathf.Clamp(v.x, _points[_drag - 1].x + PointMinGap, _points[_drag + 1].x - PointMinGap);
                _points[_drag] = v;
                _track.pts = FxCurve.Format(_points);
                _panel.RefreshPreview();
                MarkDirtyRepaint();
            }

            private void Draw(MeshGenerationContext ctx)
            {
                var p = ctx.painter2D;
                var r = PlotRect;
                if (contentRect.width < DrawMinWidth) return;
                p.fillColor = new Color(0.055f, 0.063f, 0.086f);
                p.BeginPath(); p.MoveTo(Vector2.zero); p.LineTo(new Vector2(contentRect.width, 0)); p.LineTo(new Vector2(contentRect.width, contentRect.height)); p.LineTo(new Vector2(0, contentRect.height)); p.ClosePath(); p.Fill();
                p.strokeColor = new Color(1, 1, 1, 0.08f); p.lineWidth = 1;
                for (int i = 0; i <= 4; i++)
                {
                    float x = r.x + r.width * i / 4f, y = r.y + r.height * i / 4f;
                    p.BeginPath(); p.MoveTo(new Vector2(x, r.y)); p.LineTo(new Vector2(x, r.yMax)); p.Stroke();
                    p.BeginPath(); p.MoveTo(new Vector2(r.x, y)); p.LineTo(new Vector2(r.xMax, y)); p.Stroke();
                }
                var col = TypeColor(_track.type);
                p.strokeColor = col; p.lineWidth = 2.5f;
                p.BeginPath();
                int n = Mathf.Clamp(Mathf.RoundToInt(r.width / 3), 20, 200);
                for (int i = 0; i <= n; i++)
                {
                    float u = i / (float)n;
                    var pt = ToPx(new Vector2(u, Mathf.Clamp01(FxCurve.EvalPts(_points, u))));
                    if (i == 0) p.MoveTo(pt); else p.LineTo(pt);
                }
                p.Stroke();
                for (int i = 0; i < _points.Count; i++)
                {
                    var c = ToPx(_points[i]);
                    p.fillColor = i == _drag ? Color.white : new Color(0.95f, 0.96f, 0.98f);
                    p.strokeColor = new Color(0.05f, 0.06f, 0.08f); p.lineWidth = 2;
                    p.BeginPath(); p.Arc(c, 6, new Angle(0, AngleUnit.Degree), new Angle(360, AngleUnit.Degree)); p.Fill(); p.Stroke();
                }
            }
            #endregion

            #region Private
            //곡선 좌표(0~1)와 칸 안의 px 좌표를 서로 바꾼다. 세기는 위쪽이 1이다
            private Vector2 ToPx(Vector2 v) { var r = PlotRect; return new Vector2(r.x + v.x * r.width, r.yMax - v.y * r.height); }
            private Vector2 FromPx(Vector2 p) { var r = PlotRect; return new Vector2(Mathf.Clamp01((p.x - r.x) / r.width), Mathf.Clamp01((r.yMax - p.y) / r.height)); }

            /// <summary>이 자리에서 잡히는 점의 번호. 가장 가까운 점을 고르고, 없으면 -1이다</summary>
            private int HitPoint(Vector2 p)
            {
                int best = -1; float bd = PointGrabRadius;
                for (int i = 0; i < _points.Count; i++) { float d = Vector2.Distance(ToPx(_points[i]), p); if (d < bd) { bd = d; best = i; } }
                return best;
            }

            private void EndDrag()
            {
                if (_drag >= 0) { _drag = -1; Save(); }
            }

            //시간표만 갱신한다 (Commit(false)). 아래 칸까지 다시 만들면 이 칸도 새로 만들어져서 끌던 상태를 잃는다
            private void Save()
            {
                _track.pts = FxCurve.Format(_points);
                _panel.Commit(false);
                MarkDirtyRepaint();
            }
            #endregion
        }

        /// <summary>
        /// 시간표 그림. 왼쪽에 이름 칸, 오른쪽에 막대 칸을 둔다.
        /// 눈금 줄이나 그림 띠를 누르고 끌면 재생선이 움직이고, 막대 가운데를 끌면 트랙을 옮긴다.
        /// 막대의 오른끝을 끌면 길이가, 왼끝을 끌면 시작이 바뀐다 (끝나는 프레임은 그대로다).
        /// </summary>
        private sealed class Timeline : VisualElement
        {
            #region Types
            /// <summary>끌고 있는 것. Move부터가 트랙을 바꾸는 끌기라서 놓을 때 저장한다</summary>
            private enum DragMode
            {
                None,
                //재생선
                Playhead,
                //막대 가운데 : 트랙 옮기기
                Move,
                //막대 오른끝 : 길이
                ResizeEnd,
                //막대 왼끝 : 시작
                ResizeStart,
            }
            #endregion

            #region Fields
            //눈금 줄의 높이(px)
            private const float RulerHeight = 22;
            //캐릭터 그림 띠의 높이(px)
            private const float BandHeight = 24;
            //트랙 한 줄의 높이(px)
            private const float RowHeight = 26;
            //막대 칸의 좌우 여백(px). 프레임 0이 이만큼 안쪽에서 시작한다
            private const float CanvasPad = 4;
            //이보다 좁으면(px) 아직 배치 전이라고 보고 그리지 않는다
            private const float DrawMinWidth = 20;
            //한 프레임의 최소 폭(px)
            private const float PixelsPerFrameMin = 0.5f;
            //시간표에 보여주는 최소 프레임 수
            private const int FrameCountMin = 10;
            //카드가 끝난 뒤에 더 보여주는 프레임 수
            private const int FrameCountTail = 4;
            //눈금 숫자 사이의 최소 간격(px)
            private const float LabelMinGap = 36;
            //막대를 잡을 수 있는 바깥 여유(px)
            private const float BarGrabMargin = 6;
            //막대 오른끝에서 이만큼(px) 안쪽까지는 길이 끌기로 본다
            private const float BarEndGrip = 7;
            //막대가 이보다 짧으면(px) 왼끝 끌기를 받지 않는다. 짧은 막대는 옮기기가 먼저다
            private const float BarStartGripMinWidth = 14;

            //선택, 재생 시간, 되돌리기를 가진 연출 칸
            private readonly CardPanel _panel;
            //왼쪽 이름 칸
            private readonly VisualElement _names;
            //오른쪽 막대 칸. 그리기와 포인터 입력을 여기서 받는다
            private readonly VisualElement _canvas;
            //눈금 숫자 라벨을 올리는 층
            private readonly VisualElement _numbers;
            //지금 끌고 있는 것
            private DragMode _drag;
            //끌고 있는 트랙의 번호
            private int _dragTrack;
            //끌기 시작한 프레임
            private int _downFrame;
            //끌기 시작할 때 트랙의 시작 프레임
            private int _origAt;
            //끌기 시작할 때 트랙의 길이(프레임)
            private int _origLen;
            //끄는 동안 트랙이 실제로 바뀌었는지. 바뀌지 않았으면 놓아도 저장하지 않는다
            private bool _changed;
            //끌기 시작할 때의 카드 json. 놓을 때 되돌리기에 넣는다
            private string _beforeJson;

            private FxCard Card => _panel._card;

            private float PixelsPerFrame => Mathf.Max(PixelsPerFrameMin, (_canvas.contentRect.width - CanvasPad * 2) / FrameCount());
            #endregion

            #region Init
            public Timeline(CardPanel panel)
            {
                _panel = panel;
                AddToClassList("fx-tl");
                _names = new VisualElement(); _names.AddToClassList("fx-tl-names"); Add(_names);
                _canvas = new VisualElement(); _canvas.AddToClassList("fx-tl-canvas"); Add(_canvas);
                _numbers = new VisualElement { pickingMode = PickingMode.Ignore }; _numbers.style.position = Position.Absolute; _numbers.style.left = 0; _numbers.style.top = 0; _numbers.style.right = 0; _numbers.style.bottom = 0; _canvas.Add(_numbers);
                _canvas.generateVisualContent += Draw;
                _canvas.RegisterCallback<PointerDownEvent>(HandlePointerDown);
                _canvas.RegisterCallback<PointerMoveEvent>(HandlePointerMove);
                _canvas.RegisterCallback<PointerUpEvent>(HandlePointerUp);
                _canvas.RegisterCallback<PointerCaptureOutEvent>(_ => EndDrag());
                _canvas.RegisterCallback<GeometryChangedEvent>(_ => RebuildLabels());
            }
            #endregion

            #region Public
            /// <summary>막대 칸만 다시 그린다 (재생선이 움직였을 때)</summary>
            public void Repaint() => _canvas.MarkDirtyRepaint();

            /// <summary>트랙 수나 이름이 바뀌었을 때 이름 칸과 눈금 숫자를 다시 만든다</summary>
            public void Rebuild()
            {
                _names.Clear();
                float h = RulerHeight + BandHeight + Mathf.Max(1, Card.tracks.Count) * RowHeight + 4;
                style.height = h;
                var r0 = AddNameLabel("", RulerHeight); r0.text = "프레임";
                var r1 = AddNameLabel("", BandHeight); r1.text = string.IsNullOrEmpty(Card.preview) ? "캐릭터 —" : Card.preview;
                for (int i = 0; i < Card.tracks.Count; i++)
                {
                    var k = Card.tracks[i];
                    int ii = i;
                    string label = TypeName(k.type) + (k.type == FxTrack.Effect && !string.IsNullOrEmpty(k.prefab) ? " " + k.prefab : k.type == FxTrack.Sprite && !string.IsNullOrEmpty(k.anim) ? " " + k.anim : "");
                    var l = AddNameLabel(label, RowHeight);
                    l.style.color = k.on ? TypeColor(k.type) : new Color(0.5f, 0.53f, 0.6f);
                    l.EnableInClassList("fx-tl-name--sel", i == _panel._selectedTrack);
                    l.tooltip = label;
                    l.RegisterCallback<PointerDownEvent>(e => { _panel._selectedTrack = ii; _panel.Rebuild(); e.StopPropagation(); });
                }
                RebuildLabels();
                Repaint();
            }
            #endregion

            #region Event Handlers
            private void Draw(MeshGenerationContext ctx)
            {
                var p = ctx.painter2D;
                var r = _canvas.contentRect;
                if (r.width < DrawMinWidth) return;
                int n = FrameCount();
                float ppf = PixelsPerFrame;
                //바탕을 칠하고 카드 길이 밖은 어둡게 덮는다
                Fill(p, 0, 0, r.width, r.height, new Color(0.055f, 0.063f, 0.086f));
                Fill(p, FrameToX(Card.length), 0, r.width - FrameToX(Card.length), r.height, new Color(0, 0, 0, 0.35f));
                //눈금
                int minor = ppf >= 6 ? 1 : ppf >= 2 ? 5 : 10;
                for (int f = 0; f <= n; f += minor)
                {
                    bool major = f % (minor * 5) == 0 || f % 10 == 0;
                    Line(p, FrameToX(f), major ? 0 : RulerHeight * 0.55f, FrameToX(f), RulerHeight, major ? new Color(0.55f, 0.6f, 0.7f) : new Color(0.3f, 0.34f, 0.42f), 1);
                    if (major) Line(p, FrameToX(f), RulerHeight, FrameToX(f), r.height, new Color(1, 1, 1, 0.05f), 1);
                }
                Line(p, FrameToX(Card.length), 0, FrameToX(Card.length), r.height, new Color(0.99f, 0.84f, 0.21f, 0.8f), 2);       //카드 끝(노랑)

                //그림 띠 : 캐릭터 동작의 컷 경계를 보여준다. 히트스톱으로 늘어난 시간을 반영한다
                var a = string.IsNullOrEmpty(Card.preview) ? null : ArtLib.Get(Card.preview);
                float by = RulerHeight + 2, bh = BandHeight - 4;
                if (a != null && a.Frames.Length > 0)
                {
                    //카드 프레임 f의 캐릭터 시간으로 컷 번호를 찾고, 컷이 바뀌는 곳마다 칸을 나눈다
                    int last = -1; float start = 0; int ci = 0;
                    float acc = 0, step = Card.Sec(1);
                    for (int f = 0; f <= n; f++)
                    {
                        if (f > 0) acc += step * FxDirector.EvalCard(Card, Card.Sec(f - 1)).ScaleOf(_panel.HeroOwner);
                        int idx = f == n ? -2 : a.IndexAt(acc * 1000f);
                        if (idx != last)
                        {
                            if (last >= 0)
                            {
                                var col = ci % 2 == 0 ? new Color(0.24f, 0.29f, 0.4f) : new Color(0.17f, 0.2f, 0.28f);
                                Fill(p, FrameToX(start), by, FrameToX(f) - FrameToX(start) - 1, bh, col);
                                ci++;
                            }
                            last = idx; start = f;
                        }
                    }
                }
                else Fill(p, FrameToX(0), by, FrameToX(n) - FrameToX(0), bh, new Color(0.12f, 0.13f, 0.17f));

                //트랙 막대
                for (int i = 0; i < Card.tracks.Count; i++)
                {
                    var k = Card.tracks[i];
                    float y = RulerHeight + BandHeight + i * RowHeight + 3, h = RowHeight - 6;
                    if (i == _panel._selectedTrack) Fill(p, 0, y - 3, r.width, RowHeight, new Color(1, 1, 1, 0.05f));
                    var (x0, x1, auto) = BarRange(k);
                    var col = k.on ? TypeColor(k.type) : new Color(0.4f, 0.42f, 0.48f);
                    Fill(p, x0, y, Mathf.Max(3, x1 - x0), h, new Color(col.r, col.g, col.b, auto ? 0.45f : 0.75f));
                    //화면 트랙은 세기 곡선을 막대 안에 그린다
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
                    if (i == _panel._selectedTrack)
                    {
                        p.strokeColor = Color.white; p.lineWidth = 2;
                        p.BeginPath(); p.MoveTo(new Vector2(x0, y)); p.LineTo(new Vector2(x1, y)); p.LineTo(new Vector2(x1, y + h)); p.LineTo(new Vector2(x0, y + h)); p.ClosePath(); p.Stroke();
                    }
                    //끝 손잡이
                    Fill(p, x1 - 3, y + 3, 2, h - 6, new Color(0.05f, 0.06f, 0.08f, 0.8f));
                }

                //재생선
                float px = FrameToX(_panel._time * Card.fps);
                Line(p, px, 0, px, r.height, new Color(1f, 0.35f, 0.35f), 2);
                p.fillColor = new Color(1f, 0.35f, 0.35f);
                p.BeginPath(); p.MoveTo(new Vector2(px - 6, 0)); p.LineTo(new Vector2(px + 6, 0)); p.LineTo(new Vector2(px, 8)); p.ClosePath(); p.Fill();
            }

            private void HandlePointerDown(PointerDownEvent e)
            {
                if (e.button != (int)MouseButton.LeftMouse) return;
                var pos = (Vector2)e.localPosition;
                float fr = XToFrame(pos.x);
                _drag = DragMode.None; _changed = false;
                if (pos.y < RulerHeight + BandHeight)
                {
                    _drag = DragMode.Playhead;
                    _panel.Seek(_panel._card.Sec(Mathf.Max(0, Mathf.RoundToInt(fr))));
                }
                else
                {
                    int i = Mathf.FloorToInt((pos.y - RulerHeight - BandHeight) / RowHeight);
                    if (i >= 0 && i < Card.tracks.Count)
                    {
                        var k = Card.tracks[i];
                        var (x0, x1, auto) = BarRange(k);
                        if (_panel._selectedTrack != i) { _panel._selectedTrack = i; _panel.Rebuild(); }
                        if (pos.x >= x0 - BarGrabMargin && pos.x <= x1 + BarGrabMargin)
                        {
                            //길이가 자동인 막대는 오른끝을 끌어도 길이를 바꾸지 않는다
                            _drag = !auto && pos.x >= x1 - BarEndGrip ? DragMode.ResizeEnd
                                : pos.x <= x0 + BarGrabMargin && x1 - x0 > BarStartGripMinWidth ? DragMode.ResizeStart
                                : DragMode.Move;
                            _dragTrack = i; _downFrame = Mathf.RoundToInt(fr); _origAt = k.at; _origLen = k.frames;
                            _beforeJson = Card.ToJson();
                        }
                        else { _drag = DragMode.Playhead; _panel.Seek(_panel._card.Sec(Mathf.Max(0, Mathf.RoundToInt(fr)))); }
                    }
                    else { _drag = DragMode.Playhead; _panel.Seek(_panel._card.Sec(Mathf.Max(0, Mathf.RoundToInt(fr)))); }
                }
                if (_drag != DragMode.None) { _canvas.CapturePointer(e.pointerId); e.StopPropagation(); }
            }

            private void HandlePointerMove(PointerMoveEvent e)
            {
                if (_drag == DragMode.None || !_canvas.HasPointerCapture(e.pointerId)) return;
                float fr = XToFrame(e.localPosition.x);
                if (_drag == DragMode.Playhead) { _panel.Seek(_panel._card.Sec(Mathf.Max(0, Mathf.RoundToInt(fr)))); return; }
                if (_dragTrack < 0 || _dragTrack >= Card.tracks.Count) return;
                var k = Card.tracks[_dragTrack];
                int d = Mathf.RoundToInt(fr) - _downFrame;
                int at = k.at, len = k.frames;
                if (_drag == DragMode.Move) at = Mathf.Clamp(_origAt + d, 0, FrameMax);
                else if (_drag == DragMode.ResizeEnd) len = Mathf.Clamp((_origLen > 0 ? _origLen : 1) + d, 1, FrameMax);
                else if (_drag == DragMode.ResizeStart)
                {
                    //끝나는 프레임은 그대로 두고 시작만 옮긴다. 길이가 자동(0)이면 길이는 건드리지 않는다
                    int end = _origAt + Mathf.Max(1, _origLen);
                    at = Mathf.Clamp(_origAt + d, 0, end - 1);
                    if (_origLen > 0) len = end - at;
                }
                if (at == k.at && len == k.frames) return;
                k.at = at; k.frames = len;
                _changed = true;
                var dir = _panel.Dir();
                if (_panel._run != null && dir != null) { _panel._run.card = Card; dir.Refresh(_panel._run); }
                Repaint();
            }

            private void HandlePointerUp(PointerUpEvent e)
            {
                if (_canvas.HasPointerCapture(e.pointerId)) _canvas.ReleasePointer(e.pointerId);
                EndDrag();
            }
            #endregion

            #region Private
            /// <summary>시간표가 보여주는 프레임 수. 미리보기 끝(카드 끝, 늦게 끝나는 트랙, 순간의 자연스러운 길이 중 가장 늦은 곳)까지 잡는다</summary>
            private int FrameCount()
            {
                float end = _panel.EndSec();
                return Mathf.Max(FrameCountMin, Mathf.CeilToInt(end * Card.fps) + FrameCountTail);
            }

            private float FrameToX(float frame) => CanvasPad + frame * PixelsPerFrame;
            private float XToFrame(float x) => (x - CanvasPad) / PixelsPerFrame;

            private Label AddNameLabel(string t, float h)
            {
                var l = new Label(t); l.AddToClassList("fx-tl-name"); l.style.height = h; _names.Add(l);
                return l;
            }

            /// <summary>눈금 숫자를 다시 만든다. 숫자 사이가 LabelMinGap 이상 벌어지는 간격을 고른다</summary>
            private void RebuildLabels()
            {
                _numbers.Clear();
                if (_canvas.contentRect.width < DrawMinWidth) return;
                int n = FrameCount();
                int step = 1;
                foreach (var s in new[] { 1, 2, 5, 10, 15, 20, 30, 60, 120 }) { step = s; if (s * PixelsPerFrame >= LabelMinGap) break; }
                for (int f = 0; f <= n; f += step)
                {
                    var l = new Label(f.ToString()) { pickingMode = PickingMode.Ignore };
                    l.AddToClassList("fx-tl-num");
                    l.style.left = FrameToX(f) + 2; l.style.top = 2;
                    _numbers.Add(l);
                }
            }

            /// <summary>트랙 막대의 왼끝과 오른끝(px). auto = 길이를 프리팹에서 짐작하는 이펙트 트랙</summary>
            private (float x0, float x1, bool auto) BarRange(FxTrack k)
            {
                var d = _panel.Dir();
                float dur = d != null ? d.Dur(Card, k) : Card.Sec(Mathf.Max(1, k.frames));
                //여러 개를 띄우거나 시작이 무작위면 마지막 것이 끝날 수 있는 곳까지 막대로 잡는다
                return (FrameToX(k.at), FrameToX(k.at + FxDirector.LastStart(k) + dur * Card.fps), k.frames == 0 && k.type == FxTrack.Effect);
            }

            private static void Fill(Painter2D p, float x, float y, float w, float h, Color c)
            {
                if (w <= 0 || h <= 0) return;
                p.fillColor = c;
                p.BeginPath(); p.MoveTo(new Vector2(x, y)); p.LineTo(new Vector2(x + w, y)); p.LineTo(new Vector2(x + w, y + h)); p.LineTo(new Vector2(x, y + h)); p.ClosePath(); p.Fill();
            }

            private static void Line(Painter2D p, float x0, float y0, float x1, float y1, Color c, float w)
            {
                p.strokeColor = c; p.lineWidth = w;
                p.BeginPath(); p.MoveTo(new Vector2(x0, y0)); p.LineTo(new Vector2(x1, y1)); p.Stroke();
            }

            /// <summary>끌기를 끝낸다. 트랙이 바뀌었으면 끌기 전의 카드를 되돌리기에 넣고 저장한다</summary>
            private void EndDrag()
            {
                if (_drag >= DragMode.Move && _changed && _beforeJson != null)
                {
                    _panel._undo.Add((_beforeJson, null, null)); if (_panel._undo.Count > UndoLimit) _panel._undo.RemoveAt(0);
                    _panel._redo.Clear();
                    _panel.Commit();
                }
                _drag = DragMode.None; _changed = false; _beforeJson = null;
            }
            #endregion
        }
        #endregion
    }
}
#endif
