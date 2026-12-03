#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using InGame.Fx;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kit.Tool
{
    /// <summary>
    /// 작업실 ‘연출’ 칸: 순간(공격 · 대쉬 · 카운터 …)마다 연출 카드(시간표)를 만든다.
    ///  · 위: 순간 고르기 · 재생 단추(처음 · 한 칸 · 재생/멈춤 · 되풀이 · 속도)
    ///  · 가운데: 시간표 — 눈금(프레임) · 캐릭터 그림 띠(컷 경계) · 트랙 막대(끌어서 옮기기 · 끝을 끌어 길이) · 빨간 재생선(눈금을 눌러 끌기)
    ///  · 아래: 트랙 더하기 · 고른 트랙의 수치(− / + · 숫자 입력, Shift+누르기 = 10배)
    /// 미리보기는 실제 게임의 연출 재생기로 실제 캐릭터 위에서 튼다(RealFx). 킷 자체 결투장은 지웠다.
    /// 바꾸면 바로 연출 카드 표(Assets/.Table/FxCard · FxTrack · FxTrackParam)에 저장한다. 되돌리기와 다시하기는 100번까지 남는다.
    /// 역할마다 partial 파일로 나눴다: 이 파일(필드 · 매 프레임 · 카드 불러오기와 되돌리기 · 미리보기 재생),
    /// .Moments(순간 고르기 · 순간 전체 미리보기 · 실제로 해 보기), .Build(화면 만들기 · 프리셋 · 트랙 수치), .Tweak(트랙 칸 · 빠른 조율 · UI 도우미), .Timeline(곡선 다듬기 · 시간표).
    /// 필드는 이 파일에만 둔다. partial 파일 사이에서는 static 필드의 초기화 순서가 정해져 있지 않다
    /// </summary>
    public sealed partial class CardPanel
    {
        #region Fields
        //트랙의 시작과 길이, 카드 길이의 상한(프레임. 60 = 1초)
        private const int FrameMax = 600;
        //새 카드의 길이(프레임)
        private const int CardLengthDefault = 40;
        //되돌리기에 남겨 두는 횟수
        private const int UndoLimit = 100;
        //수치를 남기는 소수 자릿수. 끌거나 더할 때 생기는 부동소수 꼬리를 자른다
        private const int ValueDigits = 3;
        //이름을 끌어서 수치를 바꿀 때 한 칸(step)에 해당하는 거리(px)
        private const float DragPixelsPerStep = 8f;
        //이만큼(px) 움직이기 전에는 끌기로 보지 않는다. 그냥 누른 것을 되돌리기에 남기지 않는다
        private const float DragStartDistance = 3;
        //Shift를 누른 채 바꿀 때의 배율(거칠게)
        private const float StepScaleCoarse = 10;
        //Ctrl을 누른 채 끌 때의 배율(섬세하게)
        private const float StepScaleFine = 0.1f;
        //미리보기 시간이 이보다 크게 어긋났을 때만 다시 맞춘다(초)
        private const float SeekEpsilon = 0.0001f;
        //끝에서 이 안쪽(초)이면 끝에 닿은 것으로 보고, 재생을 누르면 처음부터 튼다
        private const float EndEpsilon = 0.001f;
        //미리보기 방향의 가로 성분이 이보다 커야 바라보는 쪽을 그 방향으로 돌린다 (위 · 아래만 가리키면 그대로 둔다)
        private const float PreviewFacingDeadZone = 0.01f;

        //이 칸 전체
        private readonly VisualElement _root;
        //맨 위 단추 줄 (순간, 되돌리기, 복사, 프리셋 …)
        private readonly VisualElement _head;
        //순간 목록과 프리셋을 펼치는 자리
        private readonly VisualElement _keyList;
        //재생 단추 줄
        private readonly VisualElement _transport;
        //카드와 고른 트랙의 수치를 놓는 자리
        private readonly VisualElement _body;
        private readonly Timeline _timeline;
        //게임이 진행 중인지 (편집기를 누르지 않은 상태). 진행 중에는 카드 미리보기를 쉰다
        private readonly Func<bool> _playing;
        //지금 고치는 순간의 키 ("hero.dash" …)
        private string _key = FxKeys.All[0].key;
        //고치는 중인 카드. 보관된 카드의 복사본이고, 바꿀 때마다 Commit이 다시 복사해서 저장한다
        private FxCard _card;
        //파일로 있는 카드인지. 새 카드는 처음 바꿀 때 파일이 만들어진다
        private bool _saved;
        //고른 트랙의 번호. -1이면 고른 것이 없다
        private int _selectedTrack = -1;
        //순간 목록을 펼쳤는지
        private bool _showKeys;
        //미리보기로 틀어 둔 카드
        private FxRun _run;
        //_run을 튼 재생기. 재생기가 바뀌면 앞 재생기에서 멈추고 새로 튼다
        private FxDirector _runDirector;
        //실제 전투 화면 미리보기 상태(어디서 끊겼는지)를 보여주는 줄
        private readonly Label _realLabel;
        //‘실제로 해 보기’ 단추 줄
        private readonly VisualElement _realRow;
        //순간 전체 미리보기에서 무엇을 보일지 고르는 단추 줄
        private readonly VisualElement _momentRow;
        //순간 전체 미리보기가 알려 주는 메인 데이터 요약
        private readonly Label _momentLabel;
        //_momentLabel에 마지막으로 띄운 글. 같으면 다시 쓰지 않는다
        private string _momentShown;
        //실제로 해 보기의 멈춤 / 계속 단추
        private Button _runPauseButton;
        //실제로 해 보기의 상태 글
        private Label _runLabel;
        //실제로 해 보기를 하지 못할 때의 이유
        private string _runMessage;
        //_realLabel에 마지막으로 띄운 글. null이면 줄을 숨긴다
        private string _realMessage;
        //재생 중인지 (멈춤이 아님)
        private bool _running;
        //끝나면 처음부터 다시 트는지
        private bool _loop = true;
        //미리보기 재생 속도(배). 카드에는 저장하지 않는다
        private float _speed = 1;
        //카드 시간(초)
        private float _time;
        //되돌리기 사진. 카드 json과 고른 이펙트 트랙의 프리팹 조율 json을 같이 담아서 둘을 한 번에 되돌린다
        private readonly List<(string card, string tweakPrefab, string tweakJson)> _undo = new();
        private readonly List<(string card, string tweakPrefab, string tweakJson)> _redo = new();
        //빠른 조율에서 고른 파티클 시스템의 경로 ("" = 전체)
        private string _tweakSystem = "";
        //복사해 둔 카드 json. 다른 순간에서 붙여 넣는다
        private static string _clipCard;
        //복사해 둔 트랙 json
        private static string _clipTrack;
        //프리셋 줄을 펼쳤는지
        private bool _showPresets;
        //프리셋으로 저장할 이름 (입력 중인 글)
        private string _presetName = "";
        //A/B 비교 : 잡아 둔 A
        private (string card, string tweakPrefab, string tweakJson)? _shotA;
        //A/B 비교 : A를 보는 동안 맡아 둔 B(고친 것)
        private (string card, string tweakPrefab, string tweakJson)? _shotB;
        //지금 A를 보고 있는지
        private bool _showA;
        //‘프리팹에 적용’을 한 번 눌렀는지. 한 번 더 눌러야 실행한다
        private bool _bakeArmed;
        //‘프리팹에 적용’의 결과 글
        private string _bakeMessage;
        //"지금 프레임 / 길이" 글
        private Label _timeLabel;
        private Button _playButton;
        //마지막으로 화면을 만든 때의 카드 보관, 프리팹 등록부, 그림의 버전. 달라지면 다시 만든다
        private int _seenStore = -1;
        private int _seenLib = -1;
        private int _seenArt = -1;
        //이 칸이 보이고 미리보기가 돌 수 있는 상태인지
        private bool _active;

        //트랙 종류마다 이름과 시간표 막대의 색
        private static readonly (string type, string name, string color)[] Types =
        {
            (FxTrack.Effect, "이펙트", "7FD6FF"), (FxTrack.Sprite, "그림", "FFB86B"), (FxTrack.Hitstop, "히트스톱", "FF6B8A"),
            (FxTrack.Shake, "흔들림", "C9A0FF"), (FxTrack.Zoom, "줌", "6FD08C"), (FxTrack.Flash, "섬광", "FCE9A0"),
            (FxTrack.Ghost, "잔상", "9FE8FF"), (FxTrack.Body, "몸 효과", "FF9A7A"), (FxTrack.Glow, "빛 번짐", "FFD27A"),
            (FxTrack.Chroma, "색수차", "FF7AD9"), (FxTrack.Blur, "방사 블러", "8FB8FF"), (FxTrack.Wave, "충격파", "7AF0D0"),
            (FxTrack.Grade, "색 보정", "E0A0FF"), (FxTrack.Tilt, "기울기", "A0C4FF"),
            (FxTrack.Shatter, "조각내기", "C8F07A"), (FxTrack.Light, "빛(주변)", "FFF0A0"), (FxTrack.Haze, "일렁임", "9AD0C0"),
        };

        //트랙을 놓을 기준점
        private static readonly (string id, string name)[] Anchors = { ("self", "쓰는 쪽"), ("target", "맞는 쪽"), ("hit", "타격 · 피격 지점"), ("mid", "둘 사이") };

        //미리보기 방향(움직이는 쪽, 치는 쪽). 대쉬 8방향 같은 것을 작업실에서 시험한다
        private static readonly (string name, Vector2 d)[] PreviewDirs =
        {
            ("→", new Vector2(1, 0)), ("↗", new Vector2(1, 1)), ("↑", new Vector2(0, 1)), ("↖", new Vector2(-1, 1)),
            ("←", new Vector2(-1, 0)), ("↙", new Vector2(-1, -1)), ("↓", new Vector2(0, -1)), ("↘", new Vector2(1, -1)),
        };

        //미리보기에서 시험할 방향. zero면 순간마다의 기본(바라보는 쪽)을 쓴다
        private Vector2 _previewDir = Vector2.zero;
        //색을 고르는 견본(16진수)
        private static readonly string[] ColorPalette = { "FFFFFF", "FFE27A", "FF9A3C", "FF5A5A", "FF7AD9", "B07CFF", "7FD6FF", "6FD08C", "000000" };

        //순간 전체 미리보기(메인 클립 · 메인 이펙트 · 판정 · 전진)가 되는 순간. 순간 목록에서 맨 위 묶음으로 보여준다
        private static readonly HashSet<string> MomentPreviewKeys = new()
        {
            "hero.slash1", "hero.slash2", "hero.slash3", "hero.hit.slash1", "hero.hit.slash2", "hero.hit.slash3",
            "hero.mech1", "hero.mech2", "hero.mech3", "hero.hit.mech1", "hero.hit.mech2", "hero.hit.mech3", "hero.dash", "hero.backdash",
        };

        //고른 트랙이 이펙트 트랙이면 그 프리팹 이름, 아니면 null
        private string SelectedPrefab => _selectedTrack >= 0 && _selectedTrack < _card.tracks.Count && _card.tracks[_selectedTrack].type == FxTrack.Effect && !string.IsNullOrEmpty(_card.tracks[_selectedTrack].prefab) ? _card.tracks[_selectedTrack].prefab : null;

        private int CurrentFrame => Mathf.RoundToInt(_time * _card.fps);
        /// <summary>미리보기 계산에서 플레이어의 번호 (기본 문맥 : 쓰는 쪽 1, 맞는 쪽 2)</summary>
        private int HeroOwner => FxKeys.IsHeroSide(_key) ? 1 : 2;
        #endregion

        #region Init
        public CardPanel(VisualElement parent, Func<bool> playing)
        {
            _playing = playing;
            _root = new VisualElement(); _root.AddToClassList("ws-chain"); parent.Add(_root);
            _realLabel = new Label(""); _realLabel.AddToClassList("ae-note"); _realLabel.style.whiteSpace = WhiteSpace.Normal;
            _realLabel.AddToClassList("fx-real-msg"); _realLabel.style.display = DisplayStyle.None; _root.Add(_realLabel);
            _head = new VisualElement(); _head.AddToClassList("ae-wrap"); _root.Add(_head);
            _keyList = new VisualElement(); _keyList.AddToClassList("ae-wrap"); _root.Add(_keyList);
            _transport = new VisualElement(); _transport.AddToClassList("ae-wrap"); _root.Add(_transport);
            //‘실제로 해 보기’ 줄과 순간 전체 미리보기 줄은 실제 전투 화면일 때만 보인다 (Tick이 켜고 끈다)
            _realRow = new VisualElement(); _realRow.AddToClassList("ae-wrap"); _realRow.style.display = DisplayStyle.None; _root.Add(_realRow);
            _momentRow = new VisualElement(); _momentRow.AddToClassList("ae-wrap"); _momentRow.style.display = DisplayStyle.None; _root.Add(_momentRow);
            _momentLabel = new Label(""); _momentLabel.AddToClassList("ae-note"); _momentLabel.style.whiteSpace = WhiteSpace.Normal; _momentLabel.style.display = DisplayStyle.None; _root.Add(_momentLabel);
            BuildMomentRow();
            _timeline = new Timeline(this); _root.Add(_timeline);
            _body = new VisualElement(); _body.AddToClassList("ws-tune"); _root.Add(_body);
            Load(_key);
        }
        #endregion

        #region LifeCycle
        /// <summary>
        /// 매 프레임 부른다. on = 이 칸이 보이는 중.
        /// 보이는 동안에만 실제 게임 재생기로 카드를 틀고, 순간 전체 미리보기에 카드 시간을 넘긴다
        /// </summary>
        public void Tick(bool on, float dt)
        {
            bool real = RealFx.Enabled;
            var d = Dir();
            //재생기가 바뀌면 앞 재생기에서 멈추고 새로 튼다
            if (_run != null && d != _runDirector) { _runDirector?.Stop(_run); _run = null; }
            _runDirector = d;
            FxCtx ctx = default;
            bool hasCtx = real && RealFx.TryCtx(_key, out ctx);
            bool runActive = real && RealFx.RunActive;
            bool live = on && d != null && hasCtx && !_playing() && !runActive;
            _realRow.style.display = real && on && RealFx.Runner != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (real && on) TickRunRow();
            if (real && on && runActive) SetRealMessage("실제로 해 보기 중 — 실제 플레이 그대로 보여요(되감기는 없어요). 끝나면 다시 멈춰요.");
            else if (real && on)
            {
                string msg = RealFx.GamePlayer == null ? "실제 게임 연출 재생기가 아직 없어요 — 전투가 시작되어 캐릭터가 생겨야 만들어져요."
                    : RealFx.Provider == null ? "작업 오버레이 연결이 없어요(MFS Dev Overlay 가 만들어지지 않음)."
                    : !hasCtx ? "실제 플레이어 · 결투자를 찾지 못했어요(FxBridge 없음)."
                    : _playing() ? "게임 진행 중에는 카드 미리보기를 쉬어요 — 편집기를 누르면 다시 보여요."
                    : "실제 전투 화면에서 미리보기 중 · " + FxKeys.NameOf(_key);
                SetRealMessage(msg);
            }
            else SetRealMessage(null);
            if (!live)
            {
                if (_active) { StopRun(); RealFx.HeroArt = null; }
                RealFx.MomentOn = false;
                _momentRow.style.display = DisplayStyle.None;
                _momentLabel.style.display = DisplayStyle.None;
                _momentShown = null;
                _active = false;
                return;
            }
            if (!_active) { _active = true; Rebuild(); }
            if (_seenLib != PrefabLib.Version || _seenArt != ArtLib.Version) Rebuild();
            if (_seenStore != FxCardStore.Version && !_saved) { var c = FxCardStore.Get(_key); if (c != null) Load(_key); else _seenStore = FxCardStore.Version; }

            if (_previewDir != Vector2.zero)
            {
                ctx.dir = _previewDir;
                if (Mathf.Abs(_previewDir.x) > PreviewFacingDeadZone) ctx.facing = _previewDir.x > 0 ? 1 : -1;
            }
            //연출 카드는 따로 끌 수 있다 (애니메이션 · 메인 이펙트 · 판정만 보기)
            bool cardOn = !real || RealFx.ShowCard;
            if (!cardOn && _run != null) StopRun();
            if (cardOn && (_run == null || _run.Done)) { _run = d.Play(_card, ctx); if (_run != null) { _run.hold = true; _run.paused = true; d.Seek(_run, _time); } }
            //카드를 끈 채 재생하면 시간만 흘린다. 애니메이션과 메인 이펙트는 오버레이가 이 시간으로 그린다
            if (_run == null && _running && real) AdvanceTime(dt);
            if (_run != null)
            {
                _run.ctx = ctx;
                _run.speed = _speed;
                _run.loop = _loop;
                _run.hold = true;
                if (_running && real)
                {
                    //편집하는 동안은 게임 시간이 멈춰 있어서 실제 재생기의 파티클이 스스로 흐르지 않는다.
                    //그래서 카드 시간을 여기서 흘리고 매 프레임 그 시간에 정확히 맞춘다
                    AdvanceTime(dt);
                    _run.paused = true;
                    d.Seek(_run, _time);
                }
                else if (_running)
                {
                    //재생 중에는 시간을 감독(FxDirector)이 진행한다. 그래야 파티클이 자연스럽게 흐른다. 끝에 닿아 멈추면 재생도 끝낸다
                    if (_run.paused) { _running = false; RefreshPlayButton(); }
                    _time = _run.t;
                }
                else
                {
                    _run.paused = true;
                    if (Mathf.Abs(_run.t - _time) > SeekEpsilon) d.Seek(_run, _time);
                }
            }
            //캐릭터 그림은 순간 전체 미리보기가 메인 클립으로 그리므로 킷 그림을 입히지 않는다 (OverlayMoment)
            RealFx.HeroArt = null;
            //순간 전체 미리보기 : 메인 애니메이션 · 메인 이펙트 · 판정 · 전진을 카드 시간(히트스톱 반영)에 맞춰 실제 캐릭터 위에 그린다
            RealFx.MomentOn = real;
            RealFx.MomentKey = _key;
            RealFx.MomentTime = _time;
            RealFx.MomentCharTime = cardOn ? FxDirector.SlowedTime(_card, _time, HeroOwner) : _time;
            if (real) TickMomentRow();
            UpdateTime();
        }
        #endregion

        #region Public
        /// <summary>트랙 종류의 화면 이름. 모르는 종류면 받은 글을 그대로 돌려준다</summary>
        public static string TypeName(string t) { foreach (var x in Types) if (x.type == t) return x.name; return t; }
        /// <summary>트랙 종류의 색 (시간표 막대, 이름, 곡선)</summary>
        public static Color TypeColor(string t) { foreach (var x in Types) if (x.type == t) { ColorUtility.TryParseHtmlString("#" + x.color, out var c); return c; } return Color.gray; }

        /// <summary>작업실을 나갈 때 부른다. 미리보기로 띄워 둔 것을 모두 지워서 결투 화면에 남지 않게 한다</summary>
        public void Close()
        {
            StopRun();
            _running = false;
            _active = false;
            RealFx.HeroArt = null;
            RealFx.MomentOn = false;
        }
        #endregion

        #region Event Handlers
        private void Undo()
        {
            if (_undo.Count == 0) return;
            _redo.Add(Shot());
            Restore(_undo[_undo.Count - 1]); _undo.RemoveAt(_undo.Count - 1);
            _selectedTrack = Mathf.Min(_selectedTrack, _card.tracks.Count - 1);
            Commit();
        }

        private void Redo()
        {
            if (_redo.Count == 0) return;
            _undo.Add(Shot());
            Restore(_redo[_redo.Count - 1]); _redo.RemoveAt(_redo.Count - 1);
            _selectedTrack = Mathf.Min(_selectedTrack, _card.tracks.Count - 1);
            Commit();
        }

        private void TogglePlay()
        {
            var d = Dir();
            if (!_running && _time >= EndSec() - EndEpsilon) Seek(0);
            _running = !_running;
            if (_run != null && d != null)
            {
                if (_running) { d.Seek(_run, _time); _run.paused = false; }
                else { _run.paused = true; _time = _run.t; }
            }
            RefreshPlayButton();
        }
        #endregion

        #region Private - Card
        /// <summary>이 순간의 카드를 불러와 고치기 시작한다. 카드가 없으면 빈 카드로 시작하고, 되돌리기와 미리보기는 처음으로 돌린다</summary>
        private void Load(string k)
        {
            _key = k;
            FxCardStore.EnsureLoaded();
            var c = FxCardStore.Get(k);
            _saved = c != null;
            _card = c != null ? c.Clone() : new FxCard { key = k, name = FxKeys.NameOf(k), length = CardLengthDefault, preview = GuessPreview(k) };
            _selectedTrack = _card.tracks.Count > 0 ? 0 : -1;
            _undo.Clear(); _redo.Clear();
            _shotA = _shotB = null; _showA = false;
            _time = 0; _running = false;
            StopRun();
            Rebuild();
        }

        /// <summary>순간의 키로 미리보기에 쓸 캐릭터 동작을 짐작한다. 맞는 것이 없으면 빈 글이다</summary>
        private static string GuessPreview(string k)
        {
            string p = k switch
            {
                "hero.slash1" or "hero.mech1" or "hero.hit.slash1" or "hero.hit.mech1" => "hero-attack1",
                "hero.slash2" or "hero.mech2" or "hero.hit.slash2" or "hero.hit.mech2" => "hero-attack2",
                "hero.slash3" or "hero.mech3" or "hero.hit.slash3" or "hero.hit.mech3" => "hero-attack3",
                "hero.counter" or "hero.counterAtk" or "hero.hit.counter" or "counter.success" or "counter.crash" => "hero-counter",
                "hero.dash" or "hero.backdash" => "hero-dash",
                "hero.jump" or "hero.djump" => "hero-jump",
                "hero.hurt" or "hero.countered" => "hero-hurt",
                "hero.wallbounce" => "hero-down",
                _ => "",
            };
            //타수마다 나눈 그림이 없으면 하나짜리 공격 그림을 쓴다
            if (p.StartsWith("hero-attack") && ArtLib.Get(p) == null && ArtLib.Get("hero-attack") != null) p = "hero-attack";
            return p;
        }

        /// <summary>바꾸기 전에 부른다. 지금 상태를 되돌리기에 남긴다</summary>
        private void Snap()
        {
            _undo.Add(Shot());
            if (_undo.Count > UndoLimit) _undo.RemoveAt(0);
            _redo.Clear();
        }

        /// <summary>바꾼 뒤에 부른다. 저장하고, 미리보기를 다시 맞추고, 화면을 갱신한다 (full = 아래 칸까지 다시 만든다)</summary>
        private void Commit(bool full = true)
        {
            if (FxCardStore.Save(_card.Clone())) _saved = true;
            _seenStore = FxCardStore.Version;
            if (_run != null) { _run.card = _card; Dir()?.Refresh(_run); }
            if (full) Rebuild(); else { _timeline.Rebuild(); UpdateTime(); }
        }

        /// <summary>지금 상태의 사진. 카드 json과, 고른 트랙이 이펙트면 그 프리팹의 조율 json을 담는다</summary>
        private (string card, string tweakPrefab, string tweakJson) Shot()
        {
            string tp = SelectedPrefab;
            return (_card.ToJson(), tp, tp != null ? JsonUtility.ToJson(FxTweaks.Find(tp) ?? new FxTweak { prefab = tp }) : null);
        }

        private void Restore((string card, string tweakPrefab, string tweakJson) s)
        {
            _card = FxCard.FromJson(s.card);
            if (s.tweakPrefab != null && s.tweakJson != null)
            {
                var t = JsonUtility.FromJson<FxTweak>(s.tweakJson) ?? new FxTweak();
                t.prefab = s.tweakPrefab;
                FxTweaks.Set(t);
            }
        }
        #endregion

        #region Private - Preview
        /// <summary>미리보기 재생기. 실제 전투 화면이면 실제 게임 연출 재생기이고, 아니면 null이다</summary>
        private FxDirector Dir() => RealFx.Enabled ? RealFx.Director : null;

        /// <summary>미리보기 끝(초). 카드 끝과 그 순간의 자연스러운 길이(애니메이션이 준비 자세까지 가는 길이) 중 긴 쪽이다</summary>
        private float EndSec()
        {
            var d = Dir();
            float e = d != null ? d.EndOf(_card) : _card.Sec(_card.length);
            if (RealFx.Enabled && RealFx.MomentLength > e) e = RealFx.MomentLength;
            return e;
        }

        /// <summary>미리보기로 틀어 둔 카드를 지운다. 튼 재생기에서 지운다</summary>
        private void StopRun()
        {
            var d = _runDirector ?? Dir();
            if (_run != null && d != null) d.Stop(_run);
            _run = null;
        }

        /// <summary>재생선을 이 시간으로 옮기고 멈춘다</summary>
        private void Seek(float sec)
        {
            var d = Dir();
            _time = Mathf.Clamp(sec, 0, EndSec());
            _running = false;
            RefreshPlayButton();
            if (_run != null && d != null) { _run.paused = true; d.Seek(_run, _time); }
            UpdateTime();
        }

        /// <summary>카드 시간을 흘린다. 끝에 닿으면 되풀이일 때 처음으로 감고, 아니면 끝에서 재생을 멈춘다</summary>
        private void AdvanceTime(float dt)
        {
            float end = EndSec();
            _time += dt * _speed;
            if (_time < end) return;
            if (_loop && end > 0f) _time = Mathf.Repeat(_time, end);
            else { _time = end; _running = false; RefreshPlayButton(); }
        }

        private void UpdateTime()
        {
            if (_timeLabel != null) _timeLabel.text = $"{CurrentFrame} / {_card.length} 프레임";
            _timeline.Repaint();
        }

        private void RefreshPlayButton()
        {
            if (_playButton == null) return;
            _playButton.text = _running ? "멈춤" : "재생";
            _playButton.EnableInClassList("ae-btn--on", _running);
        }

        /// <summary>끄는 중에 부른다. 저장하지 않고 미리보기만 다시 맞춘다</summary>
        private void RefreshPreview()
        {
            var d = Dir();
            if (_run != null && d != null) { _run.card = _card; d.Refresh(_run); }
            _timeline.Repaint();
        }
        #endregion
    }
}
#endif
