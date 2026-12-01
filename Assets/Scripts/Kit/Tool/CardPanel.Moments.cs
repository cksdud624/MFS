#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kit.Tool
{
    //연출 칸(CardPanel)의 순간 고르기(실제 게임 기준 묶음), 순간 전체 미리보기, 실제로 해 보기. 필드는 CardPanel.cs에 있다
    public sealed partial class CardPanel
    {
        #region Private - Moments
        /// <summary>
        /// 순간 목록을 실제 게임 기준으로 묶어서 펼친다. 실제 게임이 카드를 트는 순간을 위로,
        /// 틀지 않는 순간은 이유와 함께 아래로 놓는다. 틀지 않는 순간도 지우지 않는다
        /// </summary>
        private void BuildKeyGroups()
        {
            var box = new VisualElement();
            box.style.flexDirection = FlexDirection.Column;
            box.style.flexGrow = 1;
            box.style.flexBasis = Length.Percent(100);
            _keyList.Add(box);
            var full = new List<(string k, string n)>();
            var cardOnly = new List<(string k, string n)>();
            var notInGame = new List<(string k, string n)>();
            var none = new List<(string k, string n)>();
            foreach (var (k, n) in FxKeys.All)
            {
                if (RealFx.GameKeys.Contains(k)) (MomentPreviewKeys.Contains(k) ? full : cardOnly).Add((k, n));
                else if (k.StartsWith("ally.")) none.Add((k, n));
                else notInGame.Add((k, n));
            }
            BuildKeyGroup(box, "게임에서 나오는 순간 · 전체 미리보기 됨", full, false);
            BuildKeyGroup(box, "게임에서 나오는 순간 · 카드만 보여요(전체 미리보기는 다음 단계)", cardOnly, false);
            BuildKeyGroup(box, "게임에서 안 나오는 순간 — 카드를 만들어도 게임엔 안 나와요(정리할 때 정해요)", notInGame, true);
            BuildKeyGroup(box, "MFS 에 없는 동작", none, true);
        }

        /// <summary>순간 묶음 하나(제목과 단추 줄). dim = 게임에서 안 나오는 순간이라 글자를 낮춰 구분한다</summary>
        private void BuildKeyGroup(VisualElement box, string title, List<(string k, string n)> list, bool dim)
        {
            if (list.Count == 0) return;
            var t = new Label(title); t.AddToClassList("ae-sec"); t.style.whiteSpace = WhiteSpace.Normal; box.Add(t);
            var row = new VisualElement(); row.AddToClassList("ae-wrap"); box.Add(row);
            foreach (var (k, n) in list)
            {
                string kk = k;
                var has = FxCardStore.Find(k) != null;
                string tip = (has ? "카드 있음" : "아직 카드 없음") + (dim ? " · 게임에서 안 나옴: " + NotInGameReason(k) : "")
                             + (MomentPreviewKeys.Contains(k) ? " · 전체 미리보기 됨" : "");
                var btn = Btn(row, n, () => { _showKeys = false; Load(kk); }, tip);
                btn.EnableInClassList("ae-btn--on", k == _key);
                if (has && k != _key) btn.AddToClassList("ws-fx-used");
                //게임에서 안 나오는 순간은 글자를 조금 낮춰 구분한다 (배경 대비는 그대로 둔다)
                if (dim && k != _key) btn.AddToClassList("fx-key--dim");
            }
        }

        /// <summary>실제 게임이 이 순간에 카드를 틀지 않는 이유 (순간 단추의 도움말)</summary>
        private static string NotInGameReason(string k)
        {
            if (k.StartsWith("ally.")) return "MFS 에는 동료가 없어요";
            if (k == "hero.dash" || k == "hero.backdash") return "대쉬 그림은 메인 Dash 프리팹이 맡아요";
            if (k == "hero.jump" || k == "hero.djump" || k == "hero.land") return "메인 코드가 발밑 고리를 그려요";
            if (k == "hero.counter") return "자세 동작(Counter 클립)만 나오고 카드는 없어요";
            if (k == "hero.counterAtk") return "반격할 때 휘두르기 카드를 건너뛰어요(맞으면 ‘카운터 공격 적중’)";
            if (k.StartsWith("hero.mech") || k.StartsWith("hero.hit.mech")) return "게임은 공격 종류와 상관없이 검기 키(hero.slash)를 써요";
            if (k.StartsWith("ult.")) return "궁극기는 메인 코드가 자체 레이저를 그려요";
            if (k.StartsWith("foe.")) return "결투자 동작은 보스 패턴이 각자 그려요";
            return "메인이 이 순간에 카드를 틀지 않아요";
        }

        /// <summary>순간 전체 미리보기에서 무엇을 보일지 고르는 단추 줄 (애니메이션 · 메인 이펙트 · 연출 카드 · 판정 · 전진)</summary>
        private void BuildMomentRow()
        {
            _momentRow.Clear();
            var l = new Label("보이기"); l.AddToClassList("ae-k"); _momentRow.Add(l);
            void Toggle(string name, Func<bool> get, Action<bool> set, string tip)
            {
                Button b = null;
                b = Btn(_momentRow, name, () => { set(!get()); SetOn(b, get()); }, tip);
                SetOn(b, get());
            }
            Toggle("애니메이션", () => RealFx.ShowAnim, v => RealFx.ShowAnim = v, "메인 클립(게임이 실제로 트는 캐릭터 그림)");
            Toggle("메인 이펙트", () => RealFx.ShowMainFx, v => RealFx.ShowMainFx = v, "메인 이펙트 프리팹(대쉬 등 — 플레이어 공격 이펙트는 게임에서도 숨김)");
            Toggle("연출 카드", () => RealFx.ShowCard, v => RealFx.ShowCard = v, "킷 연출 카드");
            Toggle("판정", () => RealFx.ShowBoxes, v => RealFx.ShowBoxes = v, "메인 표의 공격 판정 박스(켜지는 동안만)");
            Toggle("전진", () => RealFx.ShowMove, v => RealFx.ShowMove = v, "공격 전진 · 대쉬 이동만큼 캐릭터를 밀어 보기");
            Btn(_momentRow, "모두", () => { RealFx.ShowAnim = RealFx.ShowMainFx = RealFx.ShowCard = RealFx.ShowBoxes = RealFx.ShowMove = true; BuildMomentRow(); }, "전부 켜기 = 실제 플레이 그대로");
        }

        /// <summary>순간 전체 미리보기 줄을 보이고, 오버레이가 알려 준 메인 데이터 요약을 바뀔 때만 다시 쓴다</summary>
        private void TickMomentRow()
        {
            bool show = _active;
            _momentRow.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            string info = show ? RealFx.MomentInfo : null;
            if (info == _momentShown) return;
            _momentShown = info;
            _momentLabel.text = info ?? "";
            _momentLabel.style.display = string.IsNullOrEmpty(info) ? DisplayStyle.None : DisplayStyle.Flex;
        }
        #endregion

        #region Private - Real Run
        /// <summary>
        /// ‘실제로 해 보기’ 줄. 실제 플레이어가 이 순간의 동작을 실제 입력으로 한다 (작업 오버레이가 넣은 RealFx.Runner).
        /// 되감기는 없고, 시작 자리와 게임 속도(슬로모션)만 고른다
        /// </summary>
        private void BuildRunRow()
        {
            _realRow.Clear();
            var runner = RealFx.Runner;
            if (runner == null) return;
            var l = new Label("실제로 해 보기"); l.AddToClassList("ae-k"); _realRow.Add(l);
            Btn(_realRow, "▶ 실제로 해 보기", () =>
            {
                //카드만 보던 미리보기는 내린다. 남겨 두면 이펙트가 두 번 나온다
                _running = false; RefreshPlayButton(); StopRun(); RealFx.HeroArt = null;
                _runMessage = RealFx.Runner?.Start(_key, _card.Sec(_card.length));
                TickRunRow();
            }, "실제 플레이어가 이 순간의 동작을 해요 — 애니메이션 · 메인 이펙트 · 연출 카드 · 히트스톱 · 소리까지 실제 플레이 그대로. 다시 누르면 시작 자리에서 다시", "ae-btn--main");
            _runPauseButton = Btn(_realRow, "멈춤", () => { var rn = RealFx.Runner; if (rn != null && rn.Active) rn.Paused = !rn.Paused; TickRunRow(); }, "실제로 해 보기 멈춤 / 계속");
            Btn(_realRow, "한 프레임", () => RealFx.Runner?.Step(), "멈춘 채로 한 프레임만 진행");
            Btn(_realRow, "처음 자리로", () => { var rn = RealFx.Runner; rn?.Stop(); rn?.ResetPlace(); }, "플레이어 · 결투자를 시작 자리(처음 해 본 자리)로 되돌림");
            Btn(_realRow, "지금 자리를 시작 자리로", () => RealFx.Runner?.MarkPlace(), "다음부터 이 자리에서 시작(결투자와의 거리도 같이 기억)");
            foreach (var s in new[] { 0.1f, 0.25f, 0.5f, 1f })
            {
                float ss = s;
                SetOn(Btn(_realRow, s == 1 ? "1×" : s + "×", () => { RealFx.RunSpeed = ss; BuildRunRow(); }, "실제로 해 보기 게임 속도(슬로모션)"), Mathf.Approximately(RealFx.RunSpeed, s));
            }
            _runLabel = new Label(""); _runLabel.AddToClassList("ae-k"); _realRow.Add(_runLabel);
            TickRunRow();
        }

        /// <summary>실제로 해 보기의 멈춤 단추와 상태 글을 지금 상태에 맞춘다</summary>
        private void TickRunRow()
        {
            var rn = RealFx.Runner;
            if (rn == null || _runLabel == null) return;
            if (_runPauseButton != null)
            {
                _runPauseButton.text = rn.Active && rn.Paused ? "계속" : "멈춤";
                _runPauseButton.SetEnabled(rn.Active);
            }
            string why = rn.Why(_key);
            string text = rn.Active ? $"{(rn.Paused ? "멈춤" : "진행 중")} · {rn.Elapsed:0.00}초"
                : _runMessage ?? why ?? (rn.HasPlace ? "시작 자리 있음" : "처음 누른 자리가 시작 자리가 돼요");
            if (_runLabel.text != text) _runLabel.text = text;
        }

        /// <summary>실제 전투 화면 미리보기 상태 줄을 바꾼다. null이면 줄을 숨긴다</summary>
        private void SetRealMessage(string msg)
        {
            if (msg == _realMessage) return;
            _realMessage = msg;
            _realLabel.text = msg ?? "";
            _realLabel.style.display = msg != null ? DisplayStyle.Flex : DisplayStyle.None;
        }
        #endregion
    }
}
#endif
