using System.Collections.Generic;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle
{
    /// <summary>
    /// 전투의 자잘한 예고와 피드백 (mori-kit 결투 화면의 예고 · 글자 연출을 옮긴 것). 그림이 생기기 전까지 쓰는 임시 표시다.
    ///  · 다음 타격 표식: 결투자 머리 위에 곧 올 타격의 종류 표식과 남은 시간 막대를 띄운다
    ///    ◆ 근접(카운터로 받아내기) · ≈ 낮은 공격(점프) · » 돌진(대시 · 뛰어넘기) · × 카운터 자세(때리지 말기)
    ///  · 예고음: 타격 1박 전에 ‘딱’ (카운터 자세는 낮게, 근접은 가운데, 피해야 하는 공격은 높게)
    ///  · 글자: 패턴 이름 · 피하는 법(옆으로! · 점프! · 바닥에!) · 카운터! · 반격당함! · 크래시! · 무효화 · 무적 · 리듬을 읽었다! 등을 그 자리에 띄워 올린다
    /// 플레이어가 생길 때 하나만 만든다 (KitFxBridge → Ensure)
    /// </summary>
    public class BattleCues : MonoBehaviour
    {
        #region Types
        public enum ThreatKind { None, Melee, Low, Charge, Counter, Projectile }

        private struct Callout
        {
            public Vector3 World;
            public string Text;
            public Color Color;
            public float Scale;
            public float Start;
        }
        #endregion

        #region Fields
        private static BattleCues _instance;
        private static Texture2D _white;
        private readonly List<Callout> _callouts = new();
        private GUIStyle _style;

        //다음 타격: 누가(결투자), 언제(Time.time), 어떤 종류. 예고음을 낸 타격 시각
        private Transform _threatOwner;
        private float _threatTime = -1f;
        private ThreatKind _threatKind;
        private float _cuedTime = -1f;
        //크래시 타이밍 링: 결투자와 그 카운터 공격 시각 (mori-kit). 음수면 없음
        private Transform _ringOwner;
        private float _ringTime = -1f;
        //지금 카운터 자세인 결투자 (✕ 표식)
        private readonly List<Transform> _stances = new();
        //판 글자 알림 중복 막기
        private string _lastPopText;
        private float _lastPopTime;
        #endregion

        #region Public
        public static void Ensure()
        {
            if (_instance != null) return;
            var go = new GameObject("BattleCues");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<BattleCues>();
        }

        /// <summary>그 자리에 글자를 띄워 올린다</summary>
        public static void Show(Vector3 world, string text, Color color, float scale = 1f)
        {
            if (_instance == null || string.IsNullOrEmpty(text)) return;
            //결투 화면 판이 있으면 킷처럼 그 판의 글자 알림으로 띄운다 (같은 글자가 잇달아 나오면 하나만)
            if (BattleStageView.Instance != null)
            {
                if (text == _instance._lastPopText && Time.time - _instance._lastPopTime < 0.15f) return;
                _instance._lastPopText = text;
                _instance._lastPopTime = Time.time;
                BattleStageView.Pop(world, text, color, scale);
                return;
            }
            //같은 자리 같은 글자가 잇달아 나오면 하나만 (판정 두 종류가 한 번에 닿는 등)
            foreach (var callout in _instance._callouts)
                if (callout.Text == text && Time.time - callout.Start < 0.15f) return;
            _instance._callouts.Add(new Callout { World = world, Text = text, Color = color, Scale = scale, Start = Time.time });
        }

        /// <summary>그 대상의 머리 위에 글자를 띄워 올린다</summary>
        public static void ShowAbove(Transform target, float height, string text, Color color, float scale = 1f)
        {
            if (target == null) return;
            Show(target.position + Vector3.up * height, text, color, scale);
        }

        /// <summary>다음 타격을 알린다. time은 맞는 순간(Time.time)</summary>
        public static void SetThreat(Transform owner, float time, ThreatKind kind)
        {
            if (_instance == null) return;
            _instance._threatOwner = owner;
            _instance._threatTime = time;
            _instance._threatKind = kind;
        }

        public static void ClearThreat(Transform owner)
        {
            if (_instance == null || _instance._threatOwner != owner) return;
            _instance._threatTime = -1f;
        }

        /// <summary>크래시 타이밍 링을 건다 (결투자 카운터 공격 시각). 음수면 끈다</summary>
        public static void SetCrashRing(Transform owner, float attackTime)
        {
            if (_instance == null) return;
            if (attackTime < 0f && _instance._ringOwner != owner) return;
            _instance._ringOwner = owner;
            _instance._ringTime = attackTime;
        }

        /// <summary>카운터 자세 표식(×)을 켜고 끈다</summary>
        public static void SetStance(Transform owner, bool on)
        {
            if (_instance == null || owner == null) return;
            _instance._stances.Remove(owner);
            if (on) _instance._stances.Add(owner);
        }

        /// <summary>그 결투자의 다음 타격까지 남은 시간(초)과 종류 (예고를 보일 때만 참). BattleStageView가 킷 예고 표식을 그릴 때 쓴다</summary>
        public static bool TryGetThreat(Transform owner, out float left, out ThreatKind kind)
        {
            left = 0f;
            kind = ThreatKind.None;
            if (_instance == null || owner == null || _instance._threatOwner != owner || _instance._threatTime < 0f) return false;
            left = _instance._threatTime - Time.time;
            kind = _instance._threatKind;
            return left <= BattleBeat.BeatSeconds * CueThreatShowBeats && left >= -0.15f;
        }

        /// <summary>
        /// 예고 깜빡임 (켜짐 1 · 꺼짐 0.25): 남은 시간이 한 박보다 많으면 반박마다, 마지막 한 박은 4분의 1박마다 깜빡인다.
        /// 바닥 관련 맵 패턴 예고 · 공격 범위 예고가 같이 쓴다
        /// </summary>
        public static float WarningBlink(float secondsLeft)
        {
            float beats = Mathf.Max(0f, secondsLeft) / BattleBeat.BeatSeconds;
            float rate = beats <= 1f ? 4f : 2f;
            float phase = beats * rate;
            return phase - Mathf.Floor(phase) < 0.5f ? 1f : 0.25f;
        }

        /// <summary>그 결투자의 크래시 타이밍 링: 카운터 공격까지 남은 시간(초)</summary>
        public static bool TryGetCrashRing(Transform owner, out float left)
        {
            left = 0f;
            if (_instance == null || owner == null || _instance._ringOwner != owner || _instance._ringTime < 0f) return false;
            left = _instance._ringTime - Time.time;
            return true;
        }

        /// <summary>예고 종류를 다음 타격 종류로</summary>
        public static ThreatKind FromTelegraph(AttackTelegraph telegraph) => telegraph switch
        {
            AttackTelegraph.Melee => ThreatKind.Melee,
            AttackTelegraph.Low => ThreatKind.Low,
            AttackTelegraph.Charge => ThreatKind.Charge,
            AttackTelegraph.Counter => ThreatKind.Counter,
            _ => ThreatKind.Melee,
        };
        #endregion

        #region LifeCycle
        private void Update()
        {
            float now = Time.time;
            _callouts.RemoveAll(callout => now - callout.Start > CueCalloutDuration);
            _stances.RemoveAll(owner => owner == null);

            //예고음: 타격 1박 전 (mori-kit 예고음)
            if (_threatTime > now && _threatOwner != null && Mathf.Abs(_threatTime - _cuedTime) > 0.01f)
            {
                float lead = BattleBeat.BeatSeconds * CueTickLeadBeats;
                if (_threatTime - now <= lead)
                {
                    _cuedTime = _threatTime;
                    float pitch = _threatKind == ThreatKind.Counter ? 0.6f : _threatKind == ThreatKind.Melee ? 0.85f : 1.35f;
                    BattleSfx.Play(BattleSynth.SfxTick, CueTickVolume, pitch);
                }
            }
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || BattleStageView.HiddenForTools) return;
            using var toolTarget = ToolScreenTarget.BeginGui();
            var camera = Camera.main;
            if (camera == null) return;
            if (_white == null)
            {
                _white = new Texture2D(1, 1);
                _white.SetPixel(0, 0, Color.white);
                _white.Apply();
            }
            float scale = Screen.height / 1080f;
            _style ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, wordWrap = false, clipping = TextClipping.Overflow };

            //결투 화면 판(BattleStageView)이 있으면 예고 · 링 · 글자는 그 판이 킷 모양으로 그린다
            if (BattleStageView.Instance != null) return;
            DrawThreat(camera, scale);
            DrawCrashRing(camera, scale);
            foreach (var owner in _stances) DrawStance(camera, owner, scale);
            DrawCallouts(camera, scale);
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }
        #endregion

        #region Private
        //결투자 머리 위: 종류 표식 + 남은 시간 막대 (CueThreatShowBeats 박 전부터)
        private void DrawThreat(Camera camera, float scale)
        {
            if (_threatOwner == null || _threatTime < 0f) return;
            float left = _threatTime - Time.time;
            float show = BattleBeat.BeatSeconds * CueThreatShowBeats;
            if (left > show || left < -0.15f) return;
            if (!TryScreen(camera, _threatOwner.position + Vector3.up * CueThreatHeight, out var point)) return;

            float k = Mathf.Clamp01(1f - left / show);
            bool hot = left <= BattleBeat.BeatSeconds * CueTickLeadBeats;
            var color = GetKindColor(_threatKind);
            string glyph = GetGlyph(_threatKind);
            float size = (34f + 14f * k + (hot ? 6f : 0f)) * scale;
            DrawLabel(point, glyph, color, size);

            //남은 시간 막대: 다 차면 맞는 순간
            float width = 70f * scale, height = Mathf.Max(5f, 6f * scale);
            var bar = new Rect(point.x - width * 0.5f, point.y + size * 0.65f, width, height);
            Fill(new Rect(bar.x - 2f, bar.y - 2f, bar.width + 4f, bar.height + 4f), new Color(0f, 0f, 0f, 0.6f));
            Fill(new Rect(bar.x, bar.y, bar.width * k, bar.height), new Color(color.r, color.g, color.b, 0.9f));
        }

        /// <summary>
        /// 크래시 타이밍 링 (mori-kit): 결투자 카운터 공격 순간에 몸 둘레의 목표 원에 딱 닿게 좁혀 온다. 닿는 순간 카운터 = 크래시.
        /// 굿 판정 창 동안은 금빛
        /// </summary>
        private void DrawCrashRing(Camera camera, float scale)
        {
            if (_ringOwner == null || _ringTime < 0f) return;
            float left = _ringTime - Time.time;
            float lead = CrashRingLeadBeats * BattleBeat.BeatSeconds;
            float window = CrashGoodBeats * BattleBeat.BeatSeconds;
            if (left > lead || left < -window) return;
            if (!TryScreen(camera, _ringOwner.position + Vector3.up * 1.2f, out var center)) return;
            float target = 70f * scale;
            float k = Mathf.Clamp01(1f - left / lead);
            float radius = Mathf.Lerp(target * CrashRingSize, target, k);
            bool inWindow = Mathf.Abs(left) <= window;
            DrawCircle(center, target, new Color(CrashRingColor.r, CrashRingColor.g, CrashRingColor.b, 0.35f), 3f * scale);
            if (inWindow) DrawCircle(center, target, new Color(CrashRingGoodColor.r, CrashRingGoodColor.g, CrashRingGoodColor.b, 0.4f), 9f * scale);
            DrawCircle(center, Mathf.Max(target, radius), inWindow ? CrashRingGoodColor : CrashRingColor, (inWindow ? 5f : 4f) * scale);
        }

        //점을 이어 원을 그린다 (OnGUI에는 원이 없다)
        private static void DrawCircle(Vector2 center, float radius, Color color, float thickness)
        {
            int count = Mathf.Clamp(Mathf.RoundToInt(radius * 0.5f), 24, 96);
            float size = Mathf.Max(2f, thickness);
            for (int i = 0; i < count; i++)
            {
                float angle = i * Mathf.PI * 2f / count;
                var point = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                Fill(new Rect(point.x - size * 0.5f, point.y - size * 0.5f, size, size), color);
            }
        }

        //카운터 자세: 머리 위에 × (때리지 말 것)
        private void DrawStance(Camera camera, Transform owner, float scale)
        {
            if (!TryScreen(camera, owner.position + Vector3.up * (CueThreatHeight + 1.2f), out var point)) return;
            DrawLabel(point, "×", CueStanceColor, 40f * scale);
        }

        private void DrawCallouts(Camera camera, float scale)
        {
            float now = Time.time;
            foreach (var callout in _callouts)
            {
                float t = (now - callout.Start) / CueCalloutDuration;
                var world = callout.World + Vector3.up * (CueCalloutRise * t);
                if (!TryScreen(camera, world, out var point)) continue;
                float alpha = t < 0.7f ? 1f : Mathf.Clamp01(1f - (t - 0.7f) / 0.3f);
                float pop = t < 0.1f ? Mathf.Lerp(1.35f, 1f, t / 0.1f) : 1f;
                var color = callout.Color;
                color.a *= alpha;
                DrawLabel(point, callout.Text, color, CueCalloutSize * callout.Scale * pop * scale);
            }
        }

        //글자 하나: 어두운 테두리로 어떤 배경에서도 읽히게
        private void DrawLabel(Vector2 center, string text, Color color, float size)
        {
            _style.fontSize = Mathf.Max(16, Mathf.RoundToInt(size));
            var content = new GUIContent(text);
            var extent = _style.CalcSize(content);
            var rect = new Rect(center.x - extent.x * 0.5f - 4f, center.y - extent.y * 0.5f, extent.x + 8f, extent.y);
            var outline = new Color(0f, 0f, 0f, 0.85f * color.a);
            _style.normal.textColor = outline;
            float o = Mathf.Max(1.5f, size * 0.06f);
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                if (dx == 0 && dy == 0) continue;
                GUI.Label(new Rect(rect.x + dx * o, rect.y + dy * o, rect.width, rect.height), content, _style);
            }
            _style.normal.textColor = color;
            GUI.Label(rect, content, _style);
        }

        private static bool TryScreen(Camera camera, Vector3 world, out Vector2 point)
        {
            var screen = camera.WorldToScreenPoint(world);
            point = new Vector2(screen.x, Screen.height - screen.y);
            return screen.z > 0f;
        }

        private static string GetGlyph(ThreatKind kind) => kind switch
        {
            ThreatKind.Low => "≈",
            ThreatKind.Charge => "»",
            ThreatKind.Counter => "×",
            ThreatKind.Projectile => "•••",
            _ => "◆",
        };

        private static Color GetKindColor(ThreatKind kind) => kind switch
        {
            ThreatKind.Low => CueLowColor,
            ThreatKind.Charge => CueChargeColor,
            ThreatKind.Counter => CueStanceColor,
            ThreatKind.Projectile => CueProjectileColor,
            _ => CueMeleeColor,
        };

        private static void Fill(Rect rect, Color color)
        {
            var previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, _white);
            GUI.color = previous;
        }
        #endregion
    }
}
