using InGame.Component;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle
{
    /// <summary>
    /// 전투 HUD (mori-kit): 화면 아래 가운데에 박 표시(박마다 번쩍), 왼쪽 아래에 궁극기 게이지.
    /// 궁극기 컷씬 동안은 화면을 어둡게 덮는다. 처음 부를 때 스스로 만들어진다.
    /// 글자는 어두운 바탕 위 밝은 글씨로 두고, 칸은 글자가 잘리지 않을 만큼 넉넉히 잡는다
    /// </summary>
    public class BattleHud : MonoBehaviour
    {
        #region Fields
        private static BattleHud _instance;
        private Texture2D _white;
        private GUIStyle _label;
        #endregion

        #region Public
        public static void Ensure()
        {
            if (_instance != null) return;
            _instance = new GameObject("BattleHud").AddComponent<BattleHud>();
        }
        #endregion

        #region LifeCycle
        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || BattleStageView.HiddenForTools) return;
            using var toolTarget = ToolScreenTarget.BeginGui();
            if (_white == null)
            {
                _white = new Texture2D(1, 1);
                _white.SetPixel(0, 0, Color.white);
                _white.Apply();
            }
            float scale = Screen.height / 1080f;
            _label ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold };
            _label.fontSize = Mathf.Max(14, Mathf.RoundToInt(22 * scale));
            _label.normal.textColor = Color.white;

            var ult = PlayerUltimate.Current;
            //궁극기 컷씬: 화면을 어둡게
            if (ult != null && ult.IsCutscene)
                Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, UltDim));

            //결투 화면 판(BattleStageView)이 있으면 박 점 · 궁극기 행은 그 판이 킷 모양으로 보인다
            if (BattleStageView.Instance != null) return;
            DrawBeat(scale);
            if (ult != null) DrawUlt(ult, scale);
        }
        #endregion

        #region Private
        //박 표시: 가운데 점이 박마다 커졌다 줄어든다. 박 사이 지나간 정도를 가로 막대로
        private void DrawBeat(float scale)
        {
            double now = BattleBeat.Now;
            float phase = (float)(now - System.Math.Floor(now));
            bool downBeat = ((int)System.Math.Floor(now) % 4 + 4) % 4 == 0;
            float pulse = Mathf.Clamp01(1f - phase * 4f);
            float size = (26f + 18f * pulse) * scale;
            float cx = Screen.width * 0.5f, cy = Screen.height - 70f * scale;
            float barWidth = 220f * scale, barHeight = 8f * scale;
            Fill(new Rect(cx - barWidth * 0.5f - 6f * scale, cy - size * 0.5f - 8f * scale, barWidth + 12f * scale, size + 16f * scale), new Color(0f, 0f, 0f, 0.45f));
            Fill(new Rect(cx - barWidth * 0.5f, cy + size * 0.5f - barHeight, barWidth * phase, barHeight), new Color(1f, 1f, 1f, 0.5f));
            var color = downBeat ? new Color(1f, 0.55f, 0.8f, 0.55f + 0.45f * pulse) : new Color(1f, 1f, 1f, 0.45f + 0.55f * pulse);
            Fill(new Rect(cx - size * 0.5f, cy - size * 0.5f, size, size), color);
        }

        //궁극기 게이지: 바탕 · 찬 만큼 · 쓸 수 있는 선, 글자는 위에
        private void DrawUlt(PlayerUltimate ult, float scale)
        {
            float x = 40f * scale, width = 360f * scale, height = 20f * scale;
            float y = Screen.height - 90f * scale;
            float labelHeight = Mathf.Max(28f, 34f * scale);
            Fill(new Rect(x - 8f * scale, y - labelHeight - 6f * scale, width + 16f * scale, height + labelHeight + 14f * scale), new Color(0f, 0f, 0f, 0.55f));
            Fill(new Rect(x, y, width, height), new Color(0.2f, 0.2f, 0.25f, 1f));
            bool ready = ult.Gauge >= UltCost;
            Fill(new Rect(x, y, width * ult.Gauge / UltMax, height), ready ? new Color(0.55f, 0.95f, 1f, 1f) : new Color(0.4f, 0.6f, 0.75f, 1f));
            Fill(new Rect(x + width * UltCost / UltMax - 1f, y - 2f * scale, 2f * Mathf.Max(1f, scale), height + 4f * scale), Color.white);
            string text = ult.IsCasting ? "궁극기 시전 중" : ready ? $"궁극기 [C]  {ult.Gauge:0} / {UltMax:0}" : $"궁극기  {ult.Gauge:0} / {UltMax:0}";
            GUI.Label(new Rect(x, y - labelHeight - 2f * scale, width, labelHeight), text, _label);
        }

        private void Fill(Rect rect, Color color)
        {
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, _white);
            GUI.color = old;
        }
        #endregion
    }
}
