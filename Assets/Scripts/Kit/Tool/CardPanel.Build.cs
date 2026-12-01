#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using InGame.Fx;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kit.Tool
{
    //연출 칸(CardPanel)의 화면 만들기, 프리셋, 트랙 더하기와 고른 트랙의 수치. 필드는 CardPanel.cs에 있다
    public sealed partial class CardPanel
    {
        #region Public
        /// <summary>화면 전체를 다시 만든다 (단추 줄, 재생 줄, 실제로 해 보기 줄, 시간표, 고른 트랙의 수치)</summary>
        public void Rebuild()
        {
            _seenLib = PrefabLib.Version; _seenArt = ArtLib.Version; _seenStore = FxCardStore.Version;
            _head.Clear(); _keyList.Clear(); _transport.Clear(); _body.Clear();
            _runMessage = null;
            BuildRunRow();

            Lbl(_head, "순간");
            Btn(_head, FxKeys.NameOf(_key) + (_saved ? "" : " (새 카드)") + (RealFx.GameKeys.Contains(_key) ? "" : " · 게임에서 안 나옴"), () => { _showKeys = !_showKeys; Rebuild(); }, "눌러서 다른 순간 고르기", _showKeys ? "ae-btn--on" : null);
            Btn(_head, "되돌리기", Undo, $"마지막 바꾼 것 되돌리기({_undo.Count})").SetEnabled(_undo.Count > 0);
            Btn(_head, "다시하기", Redo, $"되돌린 것 다시({_redo.Count})").SetEnabled(_redo.Count > 0);
            Btn(_head, "카드 복사", () => { _clipCard = _card.ToJson(); Rebuild(); }, "이 카드(트랙 전부)를 복사 — 다른 순간에서 붙여넣기");
            if (_clipCard != null) Btn(_head, "카드 붙여넣기", () =>
            {
                var c = FxCard.FromJson(_clipCard); if (c == null) return;
                Snap(); _card.tracks = c.tracks; _card.length = c.length; if (string.IsNullOrEmpty(_card.preview)) _card.preview = c.preview; _selectedTrack = _card.tracks.Count > 0 ? 0 : -1; Commit();
            }, "복사한 카드의 트랙 · 길이로 바꿈(되돌리기 가능)");
            SetOn(Btn(_head, "프리셋", () => { _showPresets = !_showPresets; Rebuild(); }, "이름 붙여 저장해 둔 카드 · 지금 카드를 프리셋으로 저장"), _showPresets);
            if (_saved) Btn(_head, "카드 지우기", () => { Snap(); FxCardStore.Delete(_key); _saved = false; _card.tracks.Clear(); _selectedTrack = -1; _seenStore = FxCardStore.Version; if (_run != null) Dir()?.Refresh(_run); Rebuild(); },
                "이 순간의 카드 파일을 지움(되돌리기로 살릴 수 있음) · 지우면 ‘프리팹’ 칸 연결이 대신 쓰임");

            if (_showPresets) BuildPresets();
            if (_showKeys) BuildKeyGroups();

            //재생 단추
            Btn(_transport, "처음", () => Seek(0), "카드 처음으로");
            Btn(_transport, "◀ 1", () => Seek(_card.Sec(CurrentFrame - 1)), "한 프레임 뒤로");
            _playButton = Btn(_transport, "재생", TogglePlay, "재생 / 멈춤", "ae-btn--main");
            RefreshPlayButton();
            Btn(_transport, "1 ▶", () => Seek(_card.Sec(CurrentFrame + 1)), "한 프레임 앞으로");
            SetOn(Btn(_transport, "되풀이", () => { _loop = !_loop; Rebuild(); }, "끝나면 처음부터 다시"), _loop);
            foreach (var s in new[] { 0.25f, 0.5f, 1f })
            {
                float ss = s;
                SetOn(Btn(_transport, s == 1 ? "1×" : s == 0.5f ? "½×" : "¼×", () => { _speed = ss; Rebuild(); }, "미리보기 재생 속도(카드에는 저장 안 됨)"), Mathf.Approximately(_speed, s));
            }
            _timeLabel = new Label(); _timeLabel.AddToClassList("ae-k"); _transport.Add(_timeLabel);
            //A/B 비교 : 지금 상태를 A로 잡아 두고, 고친 뒤에 둘을 번갈아 본다
            Btn(_transport, _shotA == null ? "A로 잡기" : "A 다시 잡기", () => { _shotA = Shot(); _shotB = null; _showA = false; Rebuild(); }, "지금 카드 · 조율을 A 로 기억(비교 기준)");
            if (_shotA != null)
                SetOn(Btn(_transport, _showA ? "지금: A (눌러서 B)" : "지금: B (눌러서 A)", () =>
                {
                    if (!_showA) { _shotB = Shot(); Restore(_shotA.Value); _showA = true; }
                    else { _shotA = Shot(); if (_shotB != null) Restore(_shotB.Value); _showA = false; }
                    Commit();
                }, "A(잡아 둔 것)와 B(고친 것)를 번갈아 보기 — 보이는 쪽이 저장됨"), _showA);

            //카드 자체의 값 : 길이, 미리보기 애니메이션
            Num(_body, "카드 길이(프레임 · 60 = 1초)", () => _card.length, v => _card.length = Mathf.Clamp(Mathf.RoundToInt(v), 1, FrameMax), 1, true);
            var pv = new VisualElement(); pv.AddToClassList("ae-wrap"); _body.Add(pv);
            Lbl(pv, "캐릭터 동작(미리보기)");
            SetOn(Btn(pv, "없음", () => { Snap(); _card.preview = ""; Commit(); }, "캐릭터는 평소대로"), string.IsNullOrEmpty(_card.preview));
            foreach (var a in ArtLib.AllAnims.Select(x => x.Key).Where(x => x != null && x.StartsWith("hero-")).Distinct().OrderBy(x => x))
            {
                string aa = a;
                SetOn(Btn(pv, a.Substring(5), () => { Snap(); _card.preview = aa; Commit(); }, "이 동작을 카드 시간에 맞춰 재생(시간표의 ‘그림 띠’ 에 컷 경계가 보임)"), _card.preview == a);
            }

            //트랙 더하기
            var add = new VisualElement(); add.AddToClassList("ae-wrap"); _body.Add(add);
            Lbl(add, "트랙 더하기");
            if (_clipTrack != null) Btn(add, "+ 붙여넣기", () =>
            {
                var tk = JsonUtility.FromJson<FxTrack>(_clipTrack); if (tk == null) return;
                Snap(); tk.at = Mathf.Clamp(CurrentFrame, 0, FrameMax); _card.tracks.Add(tk); _selectedTrack = _card.tracks.Count - 1; Commit();
            }, "복사한 트랙을 지금 재생선 자리에");
            foreach (var (ty, nm, _) in Types)
            {
                string tt = ty;
                Btn(add, "+ " + nm, () => AddTrack(tt), AddTrackTip(ty));
            }

            _timeline.Rebuild();
            if (_card.tracks.Count == 0)
                Note(_body, "아직 트랙이 없어요. ‘+ 이펙트’(프리팹) · ‘+ 그림’(편집기에서 그린 애니메이션) · 화면 연출(히트스톱 · 흔들림 · 줌 · 섬광)을 더해 보세요. 빨간 선(지금 시간) 자리에 생겨요.");
            if (_selectedTrack >= 0 && _selectedTrack < _card.tracks.Count) BuildProps(_card.tracks[_selectedTrack]);
        }
        #endregion

        #region Private - Presets
        /// <summary>프리셋 칸. 저장해 둔 카드를 불러오거나 지금 카드를 이름을 붙여 저장한다</summary>
        private void BuildPresets()
        {
            var row = new VisualElement(); row.AddToClassList("ae-wrap"); _keyList.Add(row);
            Lbl(row, "프리셋");
            var names = FxCardStore.PresetNames.ToArray();
            if (names.Length == 0) Lbl(row, "(아직 없음)");
            foreach (var presetName in names)
            {
                string nm = presetName;
                Btn(row, nm, () =>
                {
                    var preset = FxCardStore.GetPreset(nm);
                    if (preset == null) return;
                    var c = preset.Clone();
                    Snap(); _card.tracks = c.tracks; _card.length = c.length; _selectedTrack = _card.tracks.Count > 0 ? 0 : -1; _showPresets = false; Commit();
                }, "이 프리셋의 트랙 · 길이로 바꿈(되돌리기 가능)");
            }
            var sv = new VisualElement(); sv.AddToClassList("ae-wrap"); _keyList.Add(sv);
            Lbl(sv, "지금 카드를 이름으로");
            var tf = new TextField { value = _presetName, maxLength = 40 };
            tf.AddToClassList("ae-text"); tf.style.width = 160;
            tf.RegisterValueChangedCallback(e => _presetName = e.newValue ?? "");
            sv.Add(tf);
            Btn(sv, "저장", () =>
            {
                var bad = Path.GetInvalidFileNameChars();
                string n = new string((_presetName ?? "").Trim().Select(ch => bad.Contains(ch) ? '_' : ch).ToArray());
                if (n.Length == 0) return;
                FxCardStore.SavePreset(n, _card);
                _presetName = "";
                Rebuild();
            }, "연출 카드 표(FxCard)에 프리셋으로 저장(같은 이름이면 덮어씀 — 덮기 전 자동 백업)");
        }
        #endregion

        #region Private - Track
        private static string AddTrackTip(string ty) => ty switch
        {
            FxTrack.Effect => "등록한 프리팹(파티클 · 3D)을 띄움",
            FxTrack.Sprite => "편집기에서 그린 애니메이션을 이펙트로(빛 섞기 · 캐릭터 캔버스에 맞춤)",
            FxTrack.Hitstop => "타격 순간 시간을 멈추거나 느리게",
            FxTrack.Shake => "화면 흔들기",
            FxTrack.Zoom => "화면 당기기(+) · 밀기(−)",
            FxTrack.Ghost => "캐릭터의 그 순간 모습을 몇 프레임마다 그 자리에 남기고 흐려지게(잔상 대쉬)",
            FxTrack.Body => "캐릭터 몸을 번쩍(빛) · 색 입히기(피격 번쩍임 등)",
            FxTrack.Glow => "빛 번짐(Bloom)을 잠깐 세게",
            FxTrack.Chroma => "색수차: 빨강 · 파랑이 갈라짐(강한 타격)",
            FxTrack.Blur => "방사 블러: 한 점으로 빨려 드는 흐림",
            FxTrack.Wave => "충격파: 둥글게 퍼지며 화면을 일그러뜨림",
            FxTrack.Grade => "색 보정: 흑백 · 반전 · 색 입히기",
            FxTrack.Tilt => "화면 기울기(바라보는 쪽으로)",
            FxTrack.Shatter => "그림을 격자 조각으로 쪼개 날림(물체가 부서져 파티클처럼 흩어짐) — 침식 · 발광 곡선과 함께",
            FxTrack.Light => "주변을 그 색으로 밝힘(번개가 떨어지는 순간 캐릭터 · 바닥이 밝아짐)",
            FxTrack.Haze => "아지랑이처럼 한 곳의 화면을 일렁이게",
            _ => "화면 전체를 한 색으로 번쩍",
        };

        /// <summary>재생선 자리에 이 종류의 트랙을 기본값으로 더한다</summary>
        private void AddTrack(string ty)
        {
            Snap();
            var k = new FxTrack { type = ty, at = Mathf.Clamp(CurrentFrame, 0, FrameMax) };
            switch (ty)
            {
                case FxTrack.Effect:
                    k.frames = 0;
                    k.prefab = PrefabLib.All.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).FirstOrDefault() ?? "";
                    break;
                case FxTrack.Sprite:
                    k.frames = 30;
                    k.anim = ArtLib.AllAnims.Select(x => x.Key).Where(x => x != null && !x.StartsWith("hero-") && !x.StartsWith("foe-")).OrderBy(x => x).FirstOrDefault() ?? "";
                    k.speed = 1; k.blend = "add"; k.pivot = "feet";
                    break;
                case FxTrack.Hitstop: k.frames = 6; k.power = 0; k.curve = "flat"; break;
                case FxTrack.Shake: k.frames = 12; k.power = 12; k.freq = 30; k.curve = "decay"; break;
                case FxTrack.Zoom: k.frames = 10; k.power = 0.06f; k.curve = "punch"; k.anchor = "hit"; break;
                case FxTrack.Flash: k.frames = 4; k.alpha = 0.6f; k.color = "FFFFFF"; k.curve = "decay"; break;
                case FxTrack.Ghost: k.frames = 18; k.gap = 2; k.life = 12; k.alpha = 0.6f; k.color = "7FD6FF"; k.color2 = "B07CFF"; k.blend = "add"; k.anchor = "self"; break;
                case FxTrack.Body: k.frames = 6; k.color = "FFFFFF"; k.alpha = 1; k.blend = "add"; k.who = "target"; k.curve = "decay"; break;
                case FxTrack.Glow: k.frames = 12; k.power = 1; k.curve = "decay"; break;
                case FxTrack.Chroma: k.frames = 10; k.power = 8; k.curve = "decay"; break;
                case FxTrack.Blur: k.frames = 10; k.power = 0.35f; k.anchor = "hit"; k.curve = "decay"; break;
                case FxTrack.Wave: k.frames = 18; k.power = 20; k.radius = 5 * FxCard.LegacyU; k.width = 0.8f * FxCard.LegacyU; k.anchor = "hit"; k.curve = "linear"; break;
                case FxTrack.Grade: k.frames = 8; k.sat = 0; k.invert = 0; k.alpha = 0; k.color = "FFFFFF"; k.curve = "decay"; break;
                case FxTrack.Tilt: k.frames = 14; k.power = 2; k.curve = "punch"; break;
                case FxTrack.Shatter:
                    k.frames = 40; k.cols = 8; k.rows = 8; k.power = 3 * FxCard.LegacyU; k.spin = 360; k.grav = -6 * FxCard.LegacyU; k.shrink = 0.6f; k.jx = 0.4f * FxCard.LegacyU; k.jat = 6;
                    k.blend = "add"; k.pivot = "feet"; k.fadeOut = 12;
                    k.anim = ArtLib.AllAnims.Select(x => x.Key).Where(x => x != null && !x.StartsWith("hero-") && !x.StartsWith("foe-")).OrderBy(x => x).FirstOrDefault() ?? "";
                    k.mats.Add(new FxParam { name = "_Erode", from = 0, to = 1, curve = "custom", pts = "0,0;0.55,0;1,1" });
                    break;
                case FxTrack.Light: k.frames = 14; k.power = 1.5f; k.radius = 6 * FxCard.LegacyU; k.color = "BFE4FF"; k.anchor = "hit"; k.curve = "punch"; break;
                case FxTrack.Haze: k.frames = 30; k.power = 6; k.radius = 3 * FxCard.LegacyU; k.freq = 1.5f; k.anchor = "self"; k.curve = "bell"; break;
            }
            _card.tracks.Add(k);
            _selectedTrack = _card.tracks.Count - 1;
            Commit();
        }

        /// <summary>고른 트랙의 순서를 d만큼 옮긴다 (이웃 트랙과 맞바꾼다)</summary>
        private void MoveTrack(int d)
        {
            int j = _selectedTrack + d;
            if (j < 0 || j >= _card.tracks.Count) return;
            Snap();
            (_card.tracks[_selectedTrack], _card.tracks[j]) = (_card.tracks[j], _card.tracks[_selectedTrack]);
            _selectedTrack = j;
            Commit();
        }

        /// <summary>고른 트랙의 수치 칸. 맨 위에 트랙 단추(켜기, 복제, 순서, 지우기)를 놓고 종류마다 다른 수치를 잇는다</summary>
        private void BuildProps(FxTrack k)
        {
            var hd = new VisualElement(); hd.AddToClassList("ae-wrap"); _body.Add(hd);
            var tag = new Label($"{_selectedTrack + 1}. {TypeName(k.type)}"); tag.AddToClassList("ae-k"); tag.style.color = TypeColor(k.type); hd.Add(tag);
            SetOn(Btn(hd, k.on ? "켜짐" : "꺼짐", () => { Snap(); k.on = !k.on; Commit(); }, "끄면 남겨 두고 재생만 안 함"), k.on);
            Btn(hd, "복제", () => { Snap(); _card.tracks.Insert(_selectedTrack + 1, k.Clone()); _selectedTrack++; Commit(); }, "이 트랙을 하나 더(바로 아래에)");
            Btn(hd, "트랙 복사", () => { _clipTrack = JsonUtility.ToJson(k); Rebuild(); }, "이 트랙을 복사 — 다른 카드에서 붙여넣기");
            Btn(hd, "위로", () => MoveTrack(-1), "트랙 순서 위로(그리는 순서는 아래가 위에)").SetEnabled(_selectedTrack > 0);
            Btn(hd, "아래로", () => MoveTrack(1), "트랙 순서 아래로").SetEnabled(_selectedTrack < _card.tracks.Count - 1);
            Btn(hd, "지우기", () => { Snap(); _card.tracks.RemoveAt(_selectedTrack); _selectedTrack = Mathf.Min(_selectedTrack, _card.tracks.Count - 1); Commit(); }, "이 트랙 지우기(되돌리기 가능)");

            Num(_body, "시작(프레임)", () => k.at, v => k.at = Mathf.Clamp(Mathf.RoundToInt(v), 0, FrameMax), 1, true);
            Num(_body, k.type == FxTrack.Effect ? "길이(프레임 · 0 = 자동)" : "길이(프레임)", () => k.frames, v => k.frames = Mathf.Clamp(Mathf.RoundToInt(v), k.type == FxTrack.Effect ? 0 : 1, FrameMax), 1, true);

            switch (k.type)
            {
                case FxTrack.Effect:
                {
                    var names = PrefabLib.All.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
                    var pr = new VisualElement(); pr.AddToClassList("ae-wrap"); _body.Add(pr);
                    Lbl(pr, "프리팹");
                    foreach (var n in names) { string nn = n; SetOn(Btn(pr, n, () => { Snap(); k.prefab = nn; Commit(); }, "이 프리팹을 씀"), string.Equals(k.prefab, n, StringComparison.OrdinalIgnoreCase)); }
                    if (names.Count == 0) Note(_body, "등록된 프리팹이 없어요 — ‘프리팹’ 칸의 안내대로 AddressableAssets/Fx/Prefabs 에 넣고 ‘다시 읽기’.");
                    else if (!string.IsNullOrEmpty(k.prefab) && PrefabLib.Get(k.prefab) == null) Note(_body, $"‘{k.prefab}’ 프리팹을 찾지 못했어요.");
                    BuildPlace(k);
                    BuildMotion(k);
                    BuildMats(k);
                    Num(_body, "재생 속도(배)", () => k.speed, v => k.speed = Mathf.Clamp(v, 0, 10), 0.1f);
                    var sd = new VisualElement(); sd.AddToClassList("ae-wrap"); _body.Add(sd);
                    Lbl(sd, k.seed == 0 ? "무작위 씨앗: 매번 다르게" : $"무작위 씨앗: {k.seed}");
                    Btn(sd, "씨앗 바꾸기", () => { Snap(); k.seed = UnityEngine.Random.Range(1, 100000); Commit(); }, "같은 씨앗 = 언제나 같은 모양(되감기 · 비교가 정확). 바꾸면 다른 경우를 볼 수 있음");
                    SetOn(Btn(sd, k.seed == 0 ? "고정: 끔" : "고정: 켬", () => { Snap(); k.seed = k.seed == 0 ? 1 : 0; Commit(); }, "끄면 터질 때마다 무작위(게임에서도)"), k.seed != 0);
                    if (PrefabLib.Get(k.prefab) != null) BuildTweak(k.prefab);
                    break;
                }
                case FxTrack.Sprite:
                {
                    var pr = new VisualElement(); pr.AddToClassList("ae-wrap"); _body.Add(pr);
                    Lbl(pr, "그림(애니메이션)");
                    var keys = ArtLib.AllAnims.Select(x => x.Key).Where(x => x != null).Distinct()
                        .OrderBy(x => x.StartsWith("hero-") || x.StartsWith("foe-") ? 1 : 0).ThenBy(x => x).ToList();
                    foreach (var n in keys) { string nn = n; SetOn(Btn(pr, n, () => { Snap(); k.anim = nn; var aa = ArtLib.Get(nn); if (aa != null) k.pivot = aa.Center ? "center" : "feet"; Commit(); }, "이 애니메이션을 이펙트로 — 그림의 캔버스 기준(발밑 · 가운데)에 맞춰 기준이 자동으로 잡혀요"), k.anim == n); }
                    if (keys.Count == 0) Note(_body, "그림이 없어요 — 왼쪽 편집기에서 새 이름(예: fx-slash1)으로 그려 저장하면 여기 나와요.");
                    var a = ArtLib.Get(k.anim);
                    if (a != null) Note(_body, $"{a.W}×{a.H} · {a.Frames.Length}컷 · {Mathf.RoundToInt(a.TotalMs * 60 / 1000f)}프레임 길이");
                    var tg = new VisualElement(); tg.AddToClassList("ae-wrap"); _body.Add(tg);
                    SetOn(Btn(tg, k.blend == "alpha" ? "섞기: 보통" : "섞기: 빛(더하기)", () => { Snap(); k.blend = k.blend == "alpha" ? "add" : "alpha"; Commit(); }, "빛 = 검은 곳은 투명 · 밝을수록 빛남 / 보통 = 그린 그대로(투명도)"), k.blend != "alpha");
                    SetOn(Btn(tg, k.pivot == "center" ? "기준: 그림 가운데" : "기준: 캐릭터 캔버스", () => { Snap(); k.pivot = k.pivot == "center" ? "feet" : "center"; Commit(); }, "캐릭터 캔버스 = 캐릭터와 같은 크기 캔버스에 그리면 정확히 겹침(발밑 기준) / 가운데 = 그림 가운데를 기준점에 — 그림을 고르면 도트 편집기의 ‘캔버스 기준’ 대로 자동으로 잡히고, 여기서 바꿀 수도 있어요"), k.pivot != "center");
                    SetOn(Btn(tg, k.loop ? "되풀이: 켬" : "되풀이: 끔", () => { Snap(); k.loop = !k.loop; Commit(); }, "길이 동안 애니메이션을 되풀이"), k.loop);
                    BuildPlace(k);
                    BuildMotion(k);
                    BuildMats(k);
                    Num(_body, "재생 속도(배)", () => k.speed, v => k.speed = Mathf.Clamp(v, 0, 10), 0.1f);
                    Num(_body, "진하기(0 ~ 1)", () => k.alpha, v => k.alpha = Mathf.Clamp01(v), 0.05f);
                    BuildColors(k, "색 곱하기");
                    break;
                }
                case FxTrack.Hitstop:
                {
                    Num(_body, "멈춘 동안 시간 배율(0 = 완전히 멈춤)", () => k.power, v => k.power = Mathf.Clamp01(v), 0.05f);
                    var wr = new VisualElement(); wr.AddToClassList("ae-wrap"); _body.Add(wr);
                    Lbl(wr, "누구를");
                    foreach (var (id, nm, tip) in new[] { ("both", "모두", "결투 전체(움직임 · 두 캐릭터 그림)를 느리게"), ("target", "맞는 쪽만", "맞은 캐릭터 그림만 멈춤 — 때린 쪽은 그대로 움직여 타격감이 살아남"), ("self", "쓰는 쪽만", "때린 캐릭터 그림만 멈춤") })
                    { string ii = id; SetOn(Btn(wr, nm, () => { Snap(); k.who = ii; Commit(); }, tip), k.who == id); }
                    BuildCurve(k);
                    Note(_body, "이펙트 · 화면 연출은 멈추지 않아요. ‘한쪽만’ 은 그 캐릭터의 그림(동작)만 멈추고 위치 계산은 그대로예요. 슬로모션 = 시간 배율을 0.3 쯤 · 길이를 길게.");
                    break;
                }
                case FxTrack.Shake:
                {
                    Num(_body, "세기(px · 1080p 기준)", () => k.power, v => k.power = Mathf.Clamp(v, 0, 200), 1);
                    Num(_body, "떨림(초당 번)", () => k.freq, v => k.freq = Mathf.Clamp(v, 1, 120), 5);
                    var dr = new VisualElement(); dr.AddToClassList("ae-wrap"); _body.Add(dr);
                    Lbl(dr, "방향");
                    foreach (var (id, nm) in new[] { ("both", "모두"), ("x", "가로"), ("y", "세로"), ("hit", "타격 방향") }) { string ii = id; SetOn(Btn(dr, nm, () => { Snap(); k.dir = ii; Commit(); }, id == "hit" ? "처음엔 바라보는 쪽(맞은 쪽)으로 밀렸다가 되돌아오며 떨림" : "흔드는 방향"), k.dir == id); }
                    BuildCurve(k);
                    break;
                }
                case FxTrack.Zoom:
                {
                    Num(_body, "세기(+0.1 = 10% 당김 · 음수 = 밀기)", () => k.power, v => k.power = Mathf.Clamp(v, -0.8f, 2f), 0.01f);
                    var zr = new VisualElement(); zr.AddToClassList("ae-wrap"); _body.Add(zr);
                    Lbl(zr, "줌 중심");
                    SetOn(Btn(zr, "화면 가운데", () => { Snap(); k.anchor = "screen"; Commit(); }, "카메라는 그대로 · 화면 가운데로 당김"), k.anchor == "screen");
                    foreach (var (id, nm) in Anchors) { string ii = id; SetOn(Btn(zr, nm, () => { Snap(); k.anchor = ii; Commit(); }, "이 점이 화면에서 제자리에 머물며 당겨짐"), k.anchor == id); }
                    if (k.anchor != "screen")
                    {
                        Num(_body, "중심 옆으로(U · 바라보는 쪽 +)", () => k.x, v => k.x = v, 0.02f);
                        Num(_body, "중심 위로(U)", () => k.y, v => k.y = v, 0.02f);
                    }
                    BuildCurve(k);
                    break;
                }
                case FxTrack.Ghost:
                {
                    var an = new VisualElement(); an.AddToClassList("ae-wrap"); _body.Add(an);
                    Lbl(an, "누구의 잔상");
                    SetOn(Btn(an, "쓰는 쪽", () => { Snap(); k.anchor = "self"; Commit(); }, "이 순간을 쓰는 캐릭터"), k.anchor != "target");
                    SetOn(Btn(an, "맞는 쪽", () => { Snap(); k.anchor = "target"; Commit(); }, "상대 캐릭터"), k.anchor == "target");
                    Num(_body, "몇 프레임마다 남길지", () => k.gap, v => k.gap = Mathf.Clamp(Mathf.RoundToInt(v), 1, 60), 1, true);
                    Num(_body, "하나가 남는 길이(프레임)", () => k.life, v => k.life = Mathf.Clamp(Mathf.RoundToInt(v), 1, 240), 1, true);
                    Num(_body, "진하기(0 ~ 1)", () => k.alpha, v => k.alpha = Mathf.Clamp01(v), 0.05f);
                    Num(_body, "나타나기(프레임)", () => k.fadeIn, v => k.fadeIn = Mathf.Clamp(Mathf.RoundToInt(v), 0, 120), 1, true);
                    Num(_body, "크기(배)", () => k.scale, v => k.scale = Mathf.Clamp(v, 0.01f, 10), 0.05f);
                    Num(_body, "비켜 놓기 옆(U)", () => k.x, v => k.x = v, 0.01f);
                    Num(_body, "비켜 놓기 위(U)", () => k.y, v => k.y = v, 0.01f);
                    var tg = new VisualElement(); tg.AddToClassList("ae-wrap"); _body.Add(tg);
                    SetOn(Btn(tg, k.blend == "alpha" ? "섞기: 보통" : "섞기: 빛(더하기)", () => { Snap(); k.blend = k.blend == "alpha" ? "add" : "alpha"; Commit(); }, "빛 = 밝게 겹쳐 빛나는 잔상 / 보통 = 반투명 실루엣"), k.blend != "alpha");
                    BuildColors(k, "처음 색");
                    BuildColorRow("끝 색(흐려지며)", () => k.color2, v => k.color2 = v, true);
                    Note(_body, "길이(프레임) 동안 캐릭터의 지금 모습을 남기고, 하나하나는 ‘남는 길이’ 동안 처음 색 → 끝 색으로 바뀌며 사라져요. 빛 섞기 + 파랑 → 보라가 화려한 대쉬 잔상.");
                    break;
                }
                case FxTrack.Body:
                {
                    var wr = new VisualElement(); wr.AddToClassList("ae-wrap"); _body.Add(wr);
                    Lbl(wr, "누구");
                    foreach (var (id, nm) in new[] { ("target", "맞는 쪽"), ("self", "쓰는 쪽"), ("both", "둘 다") }) { string ii = id; SetOn(Btn(wr, nm, () => { Snap(); k.who = ii; Commit(); }, "몸 효과를 걸 캐릭터"), k.who == id); }
                    var md = new VisualElement(); md.AddToClassList("ae-wrap"); _body.Add(md);
                    Lbl(md, "방식");
                    SetOn(Btn(md, "빛 번쩍", () => { Snap(); k.blend = "add"; Commit(); }, "캐릭터 그림을 빛으로 한 겹 더 — 하얗게 번쩍(피격)"), k.blend != "alpha");
                    SetOn(Btn(md, "색 입히기", () => { Snap(); k.blend = "alpha"; Commit(); }, "캐릭터 색을 이 색 쪽으로"), k.blend == "alpha");
                    Num(_body, "세기(0 ~ 1)", () => k.alpha, v => k.alpha = Mathf.Clamp01(v), 0.05f);
                    BuildColors(k, "색");
                    BuildCurve(k);
                    break;
                }
                case FxTrack.Glow:
                    Num(_body, "빛 번짐 더하기(배)", () => k.power, v => k.power = Mathf.Clamp(v, 0, 10), 0.1f);
                    BuildCurve(k);
                    Note(_body, "기본 빛 번짐(‘화면 기본값’)에 더해져요. 밝은 이펙트일수록 크게 번져요.");
                    break;
                case FxTrack.Chroma:
                    Num(_body, "세기(px · 1080p 기준)", () => k.power, v => k.power = Mathf.Clamp(v, 0, 80), 1);
                    BuildCurve(k);
                    break;
                case FxTrack.Blur:
                    Num(_body, "세기(0 ~ 1)", () => k.power, v => k.power = Mathf.Clamp01(v), 0.05f);
                    BuildCenter(k, "블러 중심");
                    BuildCurve(k);
                    break;
                case FxTrack.Wave:
                    Num(_body, "세기(px · 1080p 기준)", () => k.power, v => k.power = Mathf.Clamp(v, 0, 120), 1);
                    Num(_body, "퍼지는 거리(U)", () => k.radius, v => k.radius = Mathf.Clamp(v, 0.02f, 40), 0.05f);
                    Num(_body, "띠 두께(U)", () => k.width, v => k.width = Mathf.Clamp(v, 0.01f, 10), 0.01f);
                    BuildCenter(k, "충격파 중심");
                    BuildCurve(k);
                    Note(_body, "중심에서 원이 퍼지며 화면을 밀어내요. 세기 곡선 = 퍼지는 동안 세기(보통 ‘곧게 줄기’).");
                    break;
                case FxTrack.Grade:
                    Num(_body, "채도(0 = 흑백 · 1 = 그대로 · 2 = 진하게)", () => k.sat, v => k.sat = Mathf.Clamp(v, 0, 3), 0.1f);
                    Num(_body, "반전(0 ~ 1)", () => k.invert, v => k.invert = Mathf.Clamp01(v), 0.1f);
                    Num(_body, "색 입히기 세기(0 ~ 1)", () => k.alpha, v => k.alpha = Mathf.Clamp01(v), 0.05f);
                    BuildColors(k, "입힐 색");
                    BuildCurve(k);
                    break;
                case FxTrack.Tilt:
                    Num(_body, "기울기(도 · 바라보는 쪽 +)", () => k.power, v => k.power = Mathf.Clamp(v, -30, 30), 0.5f);
                    BuildCurve(k);
                    break;
                case FxTrack.Shatter:
                {
                    var pr = new VisualElement(); pr.AddToClassList("ae-wrap"); _body.Add(pr);
                    Lbl(pr, "쪼갤 그림");
                    var keys = ArtLib.AllAnims.Select(x => x.Key).Where(x => x != null).Distinct()
                        .OrderBy(x => x.StartsWith("hero-") || x.StartsWith("foe-") ? 1 : 0).ThenBy(x => x).ToList();
                    foreach (var n in keys) { string nn = n; SetOn(Btn(pr, n, () => { Snap(); k.anim = nn; Commit(); }, "이 그림(첫 컷)을 조각내기"), k.anim == n); }
                    BuildPlace(k);
                    Num(_body, "가로 조각 수", () => k.cols, v => k.cols = Mathf.Clamp(Mathf.RoundToInt(v), 1, 48), 1, true);
                    Num(_body, "세로 조각 수", () => k.rows, v => k.rows = Mathf.Clamp(Mathf.RoundToInt(v), 1, 48), 1, true);
                    Num(_body, "날아가는 세기(U/초)", () => k.power, v => k.power = Mathf.Clamp(v, 0, 60), 0.05f);
                    Num(_body, "퍼짐 무작위(0 ~ 1)", () => k.jx, v => k.jx = Mathf.Clamp01(v), 0.05f);
                    Num(_body, "조각마다 늦게 출발(0 ~ 프레임)", () => k.jat, v => k.jat = Mathf.Clamp(Mathf.RoundToInt(v), 0, 120), 1, true);
                    Num(_body, "조각 회전(도/초 · ±무작위)", () => k.spin, v => k.spin = Mathf.Clamp(v, 0, 3600), 30);
                    Num(_body, "중력(U/초² · 음수 = 아래)", () => k.grav, v => k.grav = Mathf.Clamp(v, -60, 60), 0.1f);
                    Num(_body, "작아지기(0 ~ 1)", () => k.shrink, v => k.shrink = Mathf.Clamp01(v), 0.05f);
                    Num(_body, "진하기(0 ~ 1)", () => k.alpha, v => k.alpha = Mathf.Clamp01(v), 0.05f);
                    Num(_body, "사라지기(프레임)", () => k.fadeOut, v => k.fadeOut = Mathf.Clamp(Mathf.RoundToInt(v), 0, 240), 1, true);
                    var tg = new VisualElement(); tg.AddToClassList("ae-wrap"); _body.Add(tg);
                    SetOn(Btn(tg, k.blend == "alpha" ? "섞기: 보통" : "섞기: 빛(더하기)", () => { Snap(); k.blend = k.blend == "alpha" ? "add" : "alpha"; Commit(); }, "빛 = 밝게 · 보통 = 그린 그대로"), k.blend != "alpha");
                    SetOn(Btn(tg, k.pivot == "center" ? "기준: 그림 가운데" : "기준: 캐릭터 캔버스", () => { Snap(); k.pivot = k.pivot == "center" ? "feet" : "center"; Commit(); }, "캐릭터 캔버스 = 발밑 기준(캐릭터와 겹침)"), k.pivot != "center");
                    BuildColors(k, "처음 색");
                    BuildColorRow("끝 색", () => k.color2, v => k.color2 = v, true);
                    BuildMats(k);
                    break;
                }
                case FxTrack.Light:
                    Num(_body, "세기", () => k.power, v => k.power = Mathf.Clamp(v, 0, 10), 0.1f);
                    Num(_body, "밝히는 거리(U)", () => k.radius, v => k.radius = Mathf.Clamp(v, 0.02f, 60), 0.05f);
                    BuildColors(k, "빛 색");
                    BuildCenter(k, "빛 중심");
                    BuildCurve(k);
                    Note(_body, "화면 안 물체를 그 색으로 밝혀요(후처리 켬일 때). 번개는 ‘치고 빠지기’ 곡선 + 짧은 길이 + 섬광 · 흔들림과 같은 프레임에.");
                    break;
                case FxTrack.Haze:
                    Num(_body, "세기(px · 1080p 기준)", () => k.power, v => k.power = Mathf.Clamp(v, 0, 60), 0.5f);
                    Num(_body, "넓이(반지름 U)", () => k.radius, v => k.radius = Mathf.Clamp(v, 0.02f, 40), 0.05f);
                    Num(_body, "빠르기", () => k.freq, v => k.freq = Mathf.Clamp(v, 0.1f, 20), 0.1f);
                    BuildCenter(k, "일렁임 중심");
                    BuildCurve(k);
                    break;
                case FxTrack.Flash:
                    Num(_body, "진하기(0 ~ 1)", () => k.alpha, v => k.alpha = Mathf.Clamp01(v), 0.05f);
                    BuildColors(k, "색");
                    BuildCurve(k);
                    break;
            }
        }
        #endregion
    }
}
#endif
