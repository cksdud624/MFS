using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle.View
{
    //화면 정보와 글자: HP 카드, 콤보, 충전 줄, 떠오르는 글자, 큰 알림, 맞을 때 화면 가장자리, 박 맞추기 수치.
    //칸과 글은 프리팹(UIPrefabBuilder)에 있고 여기서는 값과 움직임만 넣는다
    public partial class BattleStageView
    {
        #region Private - Hud
        //mori-kit PreviewHud 구성: 왼쪽 위 HP 카드, 오른쪽 콤보, 오른쪽 아래 대쉬, 카운터, 궁극기 줄
        private void UpdateHud()
        {
            bool hasPlayer = _player != null && _playerTransform != null;
            if (_hud.activeSelf != hasPlayer) _hud.SetActive(hasPlayer);
            if (!hasPlayer) return;

            int maxHp = Mathf.Max(1, _player.MaxHp);
            _hpValue.SetText("{0}", _player.Hp);
            _hpFill.anchorMax = new Vector2(Mathf.Clamp01((float)_player.Hp / maxHp), _hpFill.anchorMax.y);
            _hpFillImage.color = _player.Hp * 2 > maxHp ? StageHpHighColor : _player.Hp * 4 > maxHp ? StageHpMidColor : StageHpLowColor;

            bool showCombo = _combo >= 2;
            if (showCombo) _comboNumber.SetText("{0}", _combo);
            else _comboNumber.SetText(string.Empty);
            _comboKey.alpha = showCombo ? 1f : 0f;
            float pop = 1f + _comboPop * StageComboPopScale;
            _comboNumber.transform.localScale = new Vector3(pop, pop, 1f);

            //충전 게이지: 찬 횟수에 다음 1회가 차오르는 만큼을 이어서 채운다. 1회가 다 차서 쓸 수 있게 되면 그 줄이 번쩍인다
            float deltaTime = Time.unscaledDeltaTime;
            if (_lastDashStack >= 0 && _player.DashStack > _lastDashStack) _dashFlash = 1f;
            if (_lastCounterStack >= 0 && _player.CounterStack > _lastCounterStack) _counterFlash = 1f;
            _lastDashStack = _player.DashStack;
            _lastCounterStack = _player.CounterStack;
            _dashFlash = Mathf.Max(0f, _dashFlash - deltaTime * HudReadyFlashFade);
            _counterFlash = Mathf.Max(0f, _counterFlash - deltaTime * HudReadyFlashFade);
            SetChargeRow(_dashRow, _player.DashStack, DashMaxStack, _player.DashCharge01, DashChargeInterval, _dashFlash);
            SetChargeRow(_counterRow, _player.CounterStack, CounterMaxStack, _player.CounterCharge01, CounterChargeInterval, _counterFlash);
            UpdateUltimateRow(deltaTime);
        }

        //궁극기 줄. 쓸 수 있는 동안 게이지가 계속 은은하게 빛난다 (쓸 수 있다는 것을 놓치지 않게)
        private void UpdateUltimateRow(float deltaTime)
        {
            float gauge = _battle.UltimateGauge;
            bool casting = _battle.IsUltimateCasting;
            bool ready = gauge >= UltCost - 0.001f;
            if (ready && !_lastUltReady) _ultFlash = 1f;
            _lastUltReady = ready;
            _ultFlash = Mathf.Max(0f, _ultFlash - deltaTime * HudReadyFlashFade);

            float ratio = gauge / Mathf.Max(1f, UltMax);
            _ultRow.SetFill(ratio);
            if (casting) _ultRow.SetTime("폭격 중");
            else if (ready) _ultRow.SetTime("C 준비");
            else _ultRow.SetTime($"{ratio * 100f:0}%");
            _ultRow.SetReady(ready || casting);
            float glow = ready && !casting ? StageUltGlowBase + StageUltGlowBase * Mathf.Sin(Time.unscaledTime * StageUltGlowSpeed) : 0f;
            _ultRow.ApplyFlash(Mathf.Max(_ultFlash, glow), _ultFlash);
        }

        //횟수로 차는 줄(대쉬, 카운터). 다 차지 않았으면 다음 1회까지 남은 초를 띄운다
        private void SetChargeRow(BattleCooldownRow row, int stack, int cap, float charge01, float interval, float flash)
        {
            _pipBuilder.Clear();
            for (int i = 0; i < cap; i++) _pipBuilder.Append(i < stack ? '●' : '○');
            row.SetPips(_pipBuilder.ToString());
            float progress = stack >= cap ? cap : stack + Mathf.Clamp01(charge01);
            row.SetFill(progress / Mathf.Max(1, cap));
            row.SetTime(stack >= cap ? "준비" : $"{(1f - Mathf.Clamp01(charge01)) * interval:0.0}초");
            row.SetReady(stack > 0);
            row.ApplyFlash(flash, flash);
        }
        #endregion

        #region Private - Pops
        private void AddPop(string text, Vector2 at, Color color, float size)
        {
            var label = _popPool.Count > 0 ? _popPool.Pop() : Instantiate(_popTemplate, _popRoot);
            label.gameObject.SetActive(true);
            label.text = text;
            label.color = color;
            _popItems.Add(new PopItem { Label = label, Age = 0f, At = at, Size = size, Color = color });
        }

        //mori-kit PopsTick: 떠오르며 사라진다. 처음엔 크게 튀어나왔다 줄어든다
        private void TickPops(float deltaTime)
        {
            float halfHeight = _popTemplate.rectTransform.rect.height * 0.5f;
            for (int i = _popItems.Count - 1; i >= 0; i--)
            {
                var item = _popItems[i];
                item.Age += deltaTime;
                if (item.Age > StagePopDuration)
                {
                    item.Label.gameObject.SetActive(false);
                    _popPool.Push(item.Label);
                    _popItems.RemoveAt(i);
                    continue;
                }
                _popItems[i] = item;
                float t = item.Age / StagePopDuration;
                float punch = item.Age < StagePopPunchDuration ? Mathf.Lerp(StagePopPunchScale, 1f, item.Age / StagePopPunchDuration) : 1f;
                float scale = punch * item.Size;
                //글자 칸의 윗변이 떠오르는 자리에 오게 가운데를 반 높이만큼 내린다
                float top = item.At.y - StagePopRise * EaseOut(t);
                item.Label.rectTransform.anchoredPosition = new Vector2(item.At.x, -(top + halfHeight));
                item.Label.transform.localScale = new Vector3(scale, scale, 1f);
                item.Label.color = WithAlpha(item.Color, 1f - t * t);
            }
        }
        #endregion

        #region Private - Banner
        //큰 알림 (mori-kit Banner): 맵 패턴, 페이즈, K.O.
        private void Banner(string title, string sub, float duration, bool warn)
        {
            _bannerTitle.text = title;
            _bannerSub.text = sub;
            var line = warn ? StageBannerWarnLineColor : StageBannerLineColor;
            _bannerTopLine.color = line;
            _bannerBottomLine.color = line;
            _bannerBack.color = warn ? StageBannerWarnBackColor : StageBannerBackColor;
            _bannerTitle.color = warn ? StageBannerWarnTitleColor : StageBannerTitleColor;
            _banner.gameObject.SetActive(true);
            _bannerGroup.alpha = 0f;
            _bannerAge = 0f;
            _bannerDuration = duration;
        }

        //큰 알림을 바로 걷는다 (다시 하기로 씬을 다시 열 때)
        private void HideBanner()
        {
            _bannerAge = _bannerDuration + StageBannerFadeOutDuration + 1f;
            _banner.gameObject.SetActive(false);
            _combo = 0;
        }

        private void TickBanner(float deltaTime)
        {
            if (_bannerAge > _bannerDuration + StageBannerFadeOutDuration) return;
            _bannerAge += deltaTime;
            float alpha = _bannerAge < StageBannerFadeInDuration ? _bannerAge / StageBannerFadeInDuration
                : _bannerAge > _bannerDuration ? 1f - (_bannerAge - _bannerDuration) / StageBannerFadeOutDuration
                : 1f;
            _bannerGroup.alpha = Mathf.Clamp01(alpha);
            float stretch = _bannerAge < StageBannerStretchDuration ? Mathf.Lerp(StageBannerStretchScale, 1f, EaseOut(_bannerAge / StageBannerStretchDuration)) : 1f;
            _banner.localScale = new Vector3(stretch, 1f, 1f);
            if (_bannerAge > _bannerDuration + StageBannerFadeOutDuration) _banner.gameObject.SetActive(false);
        }
        #endregion

        #region Private - Hurt Edge
        //맞을 때 화면 가장자리를 붉게. 안쪽으로 갈수록 옅어지는 겹을 여러 번 그려서 번지는 띠로 보이게 한다
        private void DrawHurtEdge()
        {
            _hurtEdge.Clear();
            if (_hurtAlpha > 0.01f)
            {
                var size = _hurtEdge.Size;
                float band = Mathf.Min(size.x, size.y) * StageHurtBandRatio;
                for (int i = 0; i < StageHurtBandSteps; i++)
                {
                    float step = (float)i / StageHurtBandSteps;
                    float inset = band * step;
                    _hurtEdge.StrokeRect(new Vector2(inset, inset), size.x - inset * 2f, size.y - inset * 2f, band / StageHurtBandSteps + 1f,
                        WithAlpha(StageColorHurt, _hurtAlpha * StageHurtBandAlpha * (1f - step)));
                }
            }
            _hurtEdge.Commit();
        }
        #endregion

        #region Private - Beat Sync
        //박 맞추기 수치 표시 (에디터 테스트 키로 켠다): 마지막 타격 기록과 넉백 기록
        private void UpdateReadout()
        {
            bool show = _battle.BeatSync.ShowReadout && _playerTransform != null;
            if (_readoutBox.activeSelf != show) _readoutBox.SetActive(show);
            if (show) _readout.text = $"[F8 박 보정 {(_battle.BeatSync.Enabled ? "켜짐" : "꺼짐")}]  {_battle.BeatSync.LastReport}\n{_battle.KnockReport}";
        }
        #endregion
    }
}
