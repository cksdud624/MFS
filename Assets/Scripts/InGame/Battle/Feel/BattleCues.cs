using System.Collections.Generic;
using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle.Feel
{
    /// <summary>
    /// 전투의 자잘한 예고와 피드백 (mori-kit 결투 화면의 예고 · 글자 연출을 옮긴 것). 그림이 생기기 전까지 쓰는 임시 표시다.
    ///  · 다음 타격 표식: 결투자 머리 위에 곧 올 타격의 종류 표식과 남은 시간 막대를 띄운다
    ///    ◆ 근접(카운터로 받아내기) · ≈ 낮은 공격(점프) · » 돌진(대시 · 뛰어넘기) · × 카운터 자세(때리지 말기)
    ///  · 예고음: 타격 1박 전에 ‘딱’ (카운터 자세는 낮게, 근접은 가운데, 피해야 하는 공격은 높게)
    ///  · 글자: 패턴 이름 · 피하는 법(옆으로! · 점프! · 바닥에!) · 카운터! · 반격당함! · 크래시! · 무효화 · 무적 · 리듬을 읽었다! 등을 그 자리에 띄워 올린다
    /// GameController가 만들고 Init한다
    /// </summary>
    public class BattleCues : MonoBehaviour
    {
        #region Types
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
        private BattleContext _battle;
        private Texture2D _white;
        private readonly List<Callout> _callouts = new();
        private GUIStyle _style;

        //예고음을 낸 타격 시각. 같은 타격에 두 번 내지 않는다
        private float _cuedTime = -1f;
        //판 글자 알림 중복 막기
        private string _lastPopText;
        private float _lastPopTime;
        #endregion

        #region Init
        public void Init(BattleContext battle)
        {
            _battle = battle;
            _battle.OnCueRequested += HandleCueRequested;
        }
        #endregion

        #region LifeCycle
        private void Update()
        {
            float now = Time.time;
            _callouts.RemoveAll(callout => now - callout.Start > CueCalloutDuration);
            _battle.RemoveDestroyedStances();

            //예고음: 타격 1박 전 (mori-kit 예고음)
            if (_battle.ThreatTime > now && _battle.ThreatOwner != null && Mathf.Abs(_battle.ThreatTime - _cuedTime) > 0.01f)
            {
                float lead = BeatSeconds * CueTickLeadBeats;
                if (_battle.ThreatTime - now <= lead)
                {
                    _cuedTime = _battle.ThreatTime;
                    float pitch = _battle.ThreatKind == ThreatKind.Counter ? 0.6f : _battle.ThreatKind == ThreatKind.Melee ? 0.85f : 1.35f;
                    _battle.PlaySound(BattleSynth.SfxTick, CueTickVolume, pitch);
                }
            }
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || BattleToolLink.HideBattleUi) return;
            using var toolTarget = BattleToolLink.BeginGui();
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
            if (_battle.IsStageViewReady) return;
            DrawThreat(camera, scale);
            DrawCrashRing(camera, scale);
            foreach (var owner in _battle.Stances) DrawStance(camera, owner, scale);
            DrawCallouts(camera, scale);
        }

        private void OnDestroy()
        {
            if (_battle != null) _battle.OnCueRequested -= HandleCueRequested;
        }
        #endregion

        #region Event Handlers
        //그 자리에 글자를 띄워 올린다. 같은 글자가 잇달아 나오면 하나만 띄운다 (판정 두 종류가 한 번에 닿는 등)
        private void HandleCueRequested(Vector3 world, string text, Color color, float scale)
        {
            if (string.IsNullOrEmpty(text)) return;
            //결투 화면 판이 있으면 킷처럼 그 판의 글자 알림으로 띄운다
            if (_battle.IsStageViewReady)
            {
                if (text == _lastPopText && Time.time - _lastPopTime < 0.15f) return;
                _lastPopText = text;
                _lastPopTime = Time.time;
                _battle.RequestPop(world, text, color, scale);
                return;
            }
            foreach (var callout in _callouts)
                if (callout.Text == text && Time.time - callout.Start < 0.15f) return;
            _callouts.Add(new Callout { World = world, Text = text, Color = color, Scale = scale, Start = Time.time });
        }
        #endregion

        #region Private
        //결투자 머리 위: 종류 표식 + 남은 시간 막대 (CueThreatShowBeats 박 전부터)
        private void DrawThreat(Camera camera, float scale)
        {
            if (_battle.ThreatOwner == null || _battle.ThreatTime < 0f) return;
            float left = _battle.ThreatTime - Time.time;
            float show = BeatSeconds * CueThreatShowBeats;
            if (left > show || left < -0.15f) return;
            if (!TryScreen(camera, _battle.ThreatOwner.position + Vector3.up * CueThreatHeight, out var point)) return;

            float k = Mathf.Clamp01(1f - left / show);
            bool hot = left <= BeatSeconds * CueTickLeadBeats;
            var color = GetKindColor(_battle.ThreatKind);
            string glyph = GetGlyph(_battle.ThreatKind);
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
            if (_battle.CrashRingOwner == null || _battle.CrashRingTime < 0f) return;
            float left = _battle.CrashRingTime - Time.time;
            float lead = CrashRingLeadBeats * BeatSeconds;
            float window = CrashGoodBeats * BeatSeconds;
            if (left > lead || left < -window) return;
            if (!TryScreen(camera, _battle.CrashRingOwner.position + Vector3.up * 1.2f, out var center)) return;
            float target = 70f * scale;
            float k = Mathf.Clamp01(1f - left / lead);
            float radius = Mathf.Lerp(target * CrashRingSize, target, k);
            bool inWindow = Mathf.Abs(left) <= window;
            DrawCircle(center, target, new Color(CrashRingColor.r, CrashRingColor.g, CrashRingColor.b, 0.35f), 3f * scale);
            if (inWindow) DrawCircle(center, target, new Color(CrashRingGoodColor.r, CrashRingGoodColor.g, CrashRingGoodColor.b, 0.4f), 9f * scale);
            DrawCircle(center, Mathf.Max(target, radius), inWindow ? CrashRingGoodColor : CrashRingColor, (inWindow ? 5f : 4f) * scale);
        }

        //점을 이어 원을 그린다 (OnGUI에는 원이 없다)
        private void DrawCircle(Vector2 center, float radius, Color color, float thickness)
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

        private void Fill(Rect rect, Color color)
        {
            var previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, _white);
            GUI.color = previous;
        }
        #endregion
    }
}
