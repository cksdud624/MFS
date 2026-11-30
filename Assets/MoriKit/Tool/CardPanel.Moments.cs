using System;
using System.Collections.Generic;
using System.Linq;
using MoriFx;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mori.Client
{
    // 연출 탭(CardPanel) 나눈 파일 — 순간 고르기(실제 게임 기준 묶음) · 순간 전체 미리보기 · 실제로 해 보기 (2026/11/30 정리 6: 역할별로 나눔. 필드는 모두 CardPanel.cs 에)
    public sealed partial class CardPanel
    {
        static string NotInGameWhy(string k)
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

        void KeyGroups()
        {
            var box = new VisualElement();
            box.style.flexDirection = FlexDirection.Column;
            box.style.flexGrow = 1;
            box.style.flexBasis = Length.Percent(100);
            keyList.Add(box);
            var a = new List<(string k, string n)>();
            var b = new List<(string k, string n)>();
            var c = new List<(string k, string n)>();
            var none = new List<(string k, string n)>();
            foreach (var (k, n) in FxKeys.ALL)
            {
                if (RealFx.GameKeys.Contains(k)) (MomentPreviewKeys.Contains(k) ? a : b).Add((k, n));
                else if (k.StartsWith("ally.")) none.Add((k, n));
                else c.Add((k, n));
            }
            Group(box, "게임에서 나오는 순간 · 전체 미리보기 됨", a, false);
            Group(box, "게임에서 나오는 순간 · 카드만 보여요(전체 미리보기는 다음 단계)", b, false);
            Group(box, "게임에서 안 나오는 순간 — 카드를 만들어도 게임엔 안 나와요(정리할 때 정해요)", c, true);
            Group(box, "MFS 에 없는 동작", none, true);
        }

        void Group(VisualElement box, string title, List<(string k, string n)> list, bool dim)
        {
            if (list.Count == 0) return;
            var t = new Label(title); t.AddToClassList("ae-sec"); t.style.whiteSpace = WhiteSpace.Normal; box.Add(t);
            var row = new VisualElement(); row.AddToClassList("ae-wrap"); box.Add(row);
            foreach (var (k, n) in list)
            {
                string kk = k;
                var has = FxCardStore.Find(k) != null;
                string tip = (has ? "카드 있음" : "아직 카드 없음") + (dim ? " · 게임에서 안 나옴: " + NotInGameWhy(k) : "")
                             + (MomentPreviewKeys.Contains(k) ? " · 전체 미리보기 됨" : "");
                var btn = Btn(row, n, () => { showKeys = false; Load(kk); }, tip);
                btn.EnableInClassList("ae-btn--on", k == key);
                if (has && k != key) btn.AddToClassList("ws-fx-used");
                // 게임에서 안 나오는 순간: 글자를 조금 낮춰 구분(배경 대비는 유지)
                if (dim && k != key) btn.AddToClassList("fx-key--dim");
            }
        }

        // ───────── 순간 전체 미리보기 ─────────
        /// <summary>미리보기 끝(초): 카드 끝과 그 순간의 자연스러운 길이(애니메이션이 준비 자세까지) 중 긴 쪽</summary>
        float EndSec()
        {
            var d = Dir();
            float e = d != null ? d.EndOf(card) : card.Sec(card.length);
            if (RealFx.Enabled && RealFx.MomentLength > e) e = RealFx.MomentLength;
            return e;
        }

        void BuildMomentRow()
        {
            momentRow.Clear();
            var l = new Label("보이기"); l.AddToClassList("ae-k"); momentRow.Add(l);
            void Toggle(string name, Func<bool> get, Action<bool> set, string tip)
            {
                Button b = null;
                b = Btn(momentRow, name, () => { set(!get()); On(b, get()); }, tip);
                On(b, get());
            }
            Toggle("애니메이션", () => RealFx.ShowAnim, v => RealFx.ShowAnim = v, "메인 클립(게임이 실제로 트는 캐릭터 그림)");
            Toggle("메인 이펙트", () => RealFx.ShowMainFx, v => RealFx.ShowMainFx = v, "메인 이펙트 프리팹(대쉬 등 — 플레이어 공격 이펙트는 게임에서도 숨김)");
            Toggle("연출 카드", () => RealFx.ShowCard, v => RealFx.ShowCard = v, "킷 연출 카드");
            Toggle("판정", () => RealFx.ShowBoxes, v => RealFx.ShowBoxes = v, "메인 표의 공격 판정 박스(켜지는 동안만)");
            Toggle("전진", () => RealFx.ShowMove, v => RealFx.ShowMove = v, "공격 전진 · 대쉬 이동만큼 캐릭터를 밀어 보기");
            Btn(momentRow, "모두", () => { RealFx.ShowAnim = RealFx.ShowMainFx = RealFx.ShowCard = RealFx.ShowBoxes = RealFx.ShowMove = true; BuildMomentRow(); }, "전부 켜기 = 실제 플레이 그대로");
        }

        void TickMomentRow()
        {
            bool show = active;
            momentRow.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            string info = show ? RealFx.MomentInfo : null;
            if (info == momentShown) return;
            momentShown = info;
            momentLbl.text = info ?? "";
            momentLbl.style.display = string.IsNullOrEmpty(info) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        // ───────── 실제로 해 보기 ─────────
        void BuildRunRow()
        {
            realRow.Clear();
            var runner = RealFx.Runner;
            if (runner == null) return;
            var l = new Label("실제로 해 보기"); l.AddToClassList("ae-k"); realRow.Add(l);
            Btn(realRow, "▶ 실제로 해 보기", () =>
            {
                running = false; RefreshPlayBtn(); StopRun(); RealFx.HeroArt = null;      // 카드만 보기는 내리고(이펙트가 두 번 나오지 않게)
                runMsg = RealFx.Runner?.Start(key, card.Sec(card.length));
                TickRunRow();
            }, "실제 플레이어가 이 순간의 동작을 해요 — 애니메이션 · 메인 이펙트 · 연출 카드 · 히트스톱 · 소리까지 실제 플레이 그대로. 다시 누르면 시작 자리에서 다시", "ae-btn--main");
            runPauseBtn = Btn(realRow, "멈춤", () => { var rn = RealFx.Runner; if (rn != null && rn.Active) rn.Paused = !rn.Paused; TickRunRow(); }, "실제로 해 보기 멈춤 / 계속");
            Btn(realRow, "한 프레임", () => RealFx.Runner?.Step(), "멈춘 채로 한 프레임만 진행");
            Btn(realRow, "처음 자리로", () => { var rn = RealFx.Runner; rn?.Stop(); rn?.ResetPlace(); }, "플레이어 · 결투자를 시작 자리(처음 해 본 자리)로 되돌림");
            Btn(realRow, "지금 자리를 시작 자리로", () => RealFx.Runner?.MarkPlace(), "다음부터 이 자리에서 시작(결투자와의 거리도 같이 기억)");
            foreach (var s in new[] { 0.1f, 0.25f, 0.5f, 1f })
            {
                float ss = s;
                On(Btn(realRow, s == 1 ? "1×" : s + "×", () => { RealFx.RunSpeed = ss; BuildRunRow(); }, "실제로 해 보기 게임 속도(슬로모션)"), Mathf.Approximately(RealFx.RunSpeed, s));
            }
            runLbl = new Label(""); runLbl.AddToClassList("ae-k"); realRow.Add(runLbl);
            TickRunRow();
        }

        void TickRunRow()
        {
            var rn = RealFx.Runner;
            if (rn == null || runLbl == null) return;
            if (runPauseBtn != null)
            {
                runPauseBtn.text = rn.Active && rn.Paused ? "계속" : "멈춤";
                runPauseBtn.SetEnabled(rn.Active);
            }
            string why = rn.Why(key);
            string text = rn.Active ? $"{(rn.Paused ? "멈춤" : "진행 중")} · {rn.Elapsed:0.00}초"
                : runMsg ?? why ?? (rn.HasPlace ? "시작 자리 있음" : "처음 누른 자리가 시작 자리가 돼요");
            if (runLbl.text != text) runLbl.text = text;
        }

        void SetRealMsg(string msg)
        {
            if (msg == realMsg) return;
            realMsg = msg;
            realLbl.text = msg ?? "";
            realLbl.style.display = msg != null ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>미리보기 재생기: 실제 전투 화면이면 실제 게임 연출 재생기, 아니면 킷 결투장 재생기</summary>
        MoriFx.FxDirector Dir() => RealFx.Enabled ? RealFx.Director : null;

        void Seek(float sec)
        {
            var d = Dir();
            t = Mathf.Clamp(sec, 0, EndSec());
            running = false;
            RefreshPlayBtn();
            if (run != null && d != null) { run.paused = true; d.Seek(run, t); }
            UpdateTime();
        }

        void TogglePlay()
        {
            var d = Dir();
            if (!running && t >= EndSec() - 0.001f) Seek(0);
            running = !running;
            if (run != null && d != null)
            {
                if (running) { d.Seek(run, t); run.paused = false; }
                else { run.paused = true; t = run.t; }
            }
            RefreshPlayBtn();
        }

        int Cur => Mathf.RoundToInt(t * card.fps);
        /// <summary>미리보기 계산에서 플레이어의 번호(기본 문맥: 쓰는 쪽 1 · 맞는 쪽 2).</summary>
        int HeroOwner => PrefabFx.HeroSide(key) ? 1 : 2;

        void UpdateTime()
        {
            if (timeLbl != null) timeLbl.text = $"{Cur} / {card.length} 프레임";
            tl.Mark();
        }

        void RefreshPlayBtn()
        {
            if (playBtn == null) return;
            playBtn.text = running ? "멈춤" : "재생";
            playBtn.EnableInClassList("ae-btn--on", running);
        }

        // ───────── 화면 만들기 ─────────
        public void Rebuild()
        {
            seenLib = PrefabLib.Version; seenArt = ArtLib.Version; seenStore = FxCardStore.Version;
            head.Clear(); keyList.Clear(); transport.Clear(); body.Clear();
            runMsg = null;
            BuildRunRow();

            Lbl(head, "순간");
            Btn(head, FxKeys.NameOf(key) + (saved ? "" : " (새 카드)") + (RealFx.GameKeys.Contains(key) ? "" : " · 게임에서 안 나옴"), () => { showKeys = !showKeys; Rebuild(); }, "눌러서 다른 순간 고르기", showKeys ? "ae-btn--on" : null);
            Btn(head, "되돌리기", Undo, $"마지막 바꾼 것 되돌리기({undo.Count})").SetEnabled(undo.Count > 0);
            Btn(head, "다시하기", Redo, $"되돌린 것 다시({redo.Count})").SetEnabled(redo.Count > 0);
            Btn(head, "카드 복사", () => { clipCard = card.ToJson(); Rebuild(); }, "이 카드(트랙 전부)를 복사 — 다른 순간에서 붙여넣기");
            if (clipCard != null) Btn(head, "카드 붙여넣기", () =>
            {
                var c = FxCard.FromJson(clipCard); if (c == null) return;
                Snap(); card.tracks = c.tracks; card.length = c.length; if (string.IsNullOrEmpty(card.preview)) card.preview = c.preview; sel = card.tracks.Count > 0 ? 0 : -1; Commit();
            }, "복사한 카드의 트랙 · 길이로 바꿈(되돌리기 가능)");
            On(Btn(head, "프리셋", () => { showPresets = !showPresets; Rebuild(); }, "이름 붙여 저장해 둔 카드 · 지금 카드를 프리셋으로 저장"), showPresets);
            if (saved) Btn(head, "카드 지우기", () => { Snap(); FxCardStore.Delete(key); saved = false; card.tracks.Clear(); sel = -1; seenStore = FxCardStore.Version; if (run != null) Dir()?.Refresh(run); Rebuild(); },
                "이 순간의 카드 파일을 지움(되돌리기로 살릴 수 있음) · 지우면 ‘프리팹’ 칸 연결이 대신 쓰임");

            if (showPresets) Presets();
            if (showKeys) KeyGroups();

            // 재생 단추
            Btn(transport, "처음", () => Seek(0), "카드 처음으로");
            Btn(transport, "◀ 1", () => Seek(card.Sec(Cur - 1)), "한 프레임 뒤로");
            playBtn = Btn(transport, "재생", TogglePlay, "재생 / 멈춤", "ae-btn--main");
            RefreshPlayBtn();
            Btn(transport, "1 ▶", () => Seek(card.Sec(Cur + 1)), "한 프레임 앞으로");
            On(Btn(transport, "되풀이", () => { loop = !loop; Rebuild(); }, "끝나면 처음부터 다시"), loop);
            foreach (var s in new[] { 0.25f, 0.5f, 1f })
            {
                float ss = s;
                On(Btn(transport, s == 1 ? "1×" : s == 0.5f ? "½×" : "¼×", () => { speed = ss; Rebuild(); }, "미리보기 재생 속도(카드에는 저장 안 됨)"), Mathf.Approximately(speed, s));
            }
            timeLbl = new Label(); timeLbl.AddToClassList("ae-k"); transport.Add(timeLbl);
            // A/B 비교: 지금 상태를 A 로 잡고 고친 뒤 번갈아 보기
            Btn(transport, abA == null ? "A로 잡기" : "A 다시 잡기", () => { abA = Shot(); abB = null; showA = false; Rebuild(); }, "지금 카드 · 조율을 A 로 기억(비교 기준)");
            if (abA != null)
                On(Btn(transport, showA ? "지금: A (눌러서 B)" : "지금: B (눌러서 A)", () =>
                {
                    if (!showA) { abB = Shot(); Restore(abA.Value); showA = true; }
                    else { abA = Shot(); if (abB != null) Restore(abB.Value); showA = false; }
                    Commit();
                }, "A(잡아 둔 것)와 B(고친 것)를 번갈아 보기 — 보이는 쪽이 저장됨"), showA);

            // 카드 자체: 길이 · 미리보기 애니메이션
            Num(body, "카드 길이(프레임 · 60 = 1초)", () => card.length, v => card.length = Mathf.Clamp(Mathf.RoundToInt(v), 1, 600), 1, true);
            var pv = new VisualElement(); pv.AddToClassList("ae-wrap"); body.Add(pv);
            Lbl(pv, "캐릭터 동작(미리보기)");
            On(Btn(pv, "없음", () => { Snap(); card.preview = ""; Commit(); }, "캐릭터는 평소대로"), string.IsNullOrEmpty(card.preview));
            foreach (var a in ArtLib.AllAnims.Select(x => x.Key).Where(x => x != null && x.StartsWith("hero-")).Distinct().OrderBy(x => x))
            {
                string aa = a;
                On(Btn(pv, a.Substring(5), () => { Snap(); card.preview = aa; Commit(); }, "이 동작을 카드 시간에 맞춰 재생(시간표의 ‘그림 띠’ 에 컷 경계가 보임)"), card.preview == a);
            }

            // 트랙 더하기
            var add = new VisualElement(); add.AddToClassList("ae-wrap"); body.Add(add);
            Lbl(add, "트랙 더하기");
            if (clipTrack != null) Btn(add, "+ 붙여넣기", () =>
            {
                var tk = JsonUtility.FromJson<FxTrack>(clipTrack); if (tk == null) return;
                Snap(); tk.at = Mathf.Clamp(Cur, 0, 600); card.tracks.Add(tk); sel = card.tracks.Count - 1; Commit();
            }, "복사한 트랙을 지금 재생선 자리에");
            foreach (var (ty, nm, _) in TYPES)
            {
                string tt = ty;
                Btn(add, "+ " + nm, () => AddTrack(tt), AddTip(ty));
            }

            tl.Rebuild();
            if (card.tracks.Count == 0)
                Note(body, "아직 트랙이 없어요. ‘+ 이펙트’(프리팹) · ‘+ 그림’(편집기에서 그린 애니메이션) · 화면 연출(히트스톱 · 흔들림 · 줌 · 섬광)을 더해 보세요. 빨간 선(지금 시간) 자리에 생겨요.");
            if (sel >= 0 && sel < card.tracks.Count) Props(card.tracks[sel]);
        }
    }
}
