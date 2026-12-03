using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Common.GameDefine;

namespace InGame.Battle.View
{
    /// <summary>
    /// 전투 화면 오른쪽 아래의 충전 줄 하나(대쉬, 카운터, 궁극기). 이름, 찬 횟수 점, 남은 시간 글과 게이지를 든다.
    /// 프리팹은 UIPrefabBuilder가 만들고, BattleStageView가 매 프레임 값을 넣는다
    /// </summary>
    public sealed class BattleCooldownRow : MonoBehaviour
    {
        #region Fields
        //줄 전체의 진하기. 쓸 수 없는 줄은 흐리게 둔다
        [SerializeField] private CanvasGroup _group;
        //줄 바탕. 차오른 순간 금빛으로 빛난다
        [SerializeField] private Image _background;
        //찬 횟수 점(●○). 궁극기 줄은 없다
        [SerializeField] private TMP_Text _pips;
        //남은 시간이나 준비 글
        [SerializeField] private TMP_Text _time;
        //게이지 채움. 바탕 안에 꽉 차게 두고 오른쪽 끝(anchorMax.x)을 비율로 옮긴다
        [SerializeField] private RectTransform _fill;
        [SerializeField] private Image _fillImage;
        #endregion

        #region Public
        /// <summary>쓸 수 있는 줄은 또렷하게, 아니면 흐리게 둔다</summary>
        public void SetReady(bool ready) => _group.alpha = ready ? 1f : StageCooldownDimAlpha;

        public void SetPips(string pips)
        {
            if (_pips != null) _pips.text = pips;
        }

        public void SetTime(string time) => _time.text = time;

        /// <summary>게이지를 0 ~ 1로 채운다</summary>
        public void SetFill(float ratio) => _fill.anchorMax = new Vector2(Mathf.Clamp01(ratio), _fill.anchorMax.y);

        /// <summary>
        /// 번쩍임. 줄 바탕이 금빛으로 빛났다 사라지고, 게이지가 하얗게 달아오르고, 줄이 살짝 커진다.
        /// glow는 빛의 세기, pop은 커지는 정도다(둘 다 0 ~ 1). 글자는 흰색 그대로 둔다. 어두운 판 위의 반투명 금빛이라 읽힌다
        /// </summary>
        public void ApplyFlash(float glow, float pop)
        {
            var flash = StageCooldownFlashColor;
            flash.a *= glow;
            _background.color = flash;
            float scale = 1f + StageCooldownFlashScale * pop;
            transform.localScale = new Vector3(scale, scale, 1f);
            _fillImage.color = Color.Lerp(StageCooldownFillColor, Color.white, glow);
        }
        #endregion
    }
}
