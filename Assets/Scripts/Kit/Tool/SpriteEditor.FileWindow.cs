#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using Kit.Core.Art;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kit.Tool
{
    //SpriteEditor의 파일 열기 창: 분류 · 찾기 · 미리 그림 카드 · 새 동작 만들기 · 최근에 연 그림
    public sealed partial class SpriteEditor
    {
        #region Event Handlers
        //미리 그림 움직이기: 마우스를 올린 카드와 지금 연 그림만 움직이고 나머지는 첫 컷이다
        private void TickThumbs()
        {
            if (_fileDlg == null || _fileDlg.resolvedStyle.display == DisplayStyle.None) return;
            //창을 연 채로 뒤에서 그림을 더 읽었으면 카드를 다시 만든다(그래야 읽기가 끝난 그림이 나온다)
            if (_fileBuiltVer != ArtLib.Version) { BuildFiles(); return; }
            if (_thumbs.Count == 0) return;
            float ms = Time.realtimeSinceStartup * 1000f;
            foreach (var (img, k, tile) in _thumbs)
            {
                var an = ArtLib.Get(k);
                if (an == null || an.Frames == null || an.Frames.Length == 0) continue;
                var tex = tile == _hoverTile || k == _key ? an.At(ms) : an.Frames[0];
                if (tex != null && img.image != tex) img.image = tex;
            }
        }
        #endregion

        #region Private - Build
        /// <summary>
        /// 파일 열기 창을 만든다. 머리 줄(제목 · 찾기 · 가져오기 · 폴더 열기 · 닫기),
        /// 왼쪽 분류(개수), 오른쪽 미리 그림 카드(마우스를 올리면 재생), 아래 새 동작 줄.
        /// </summary>
        private void BuildFileDialog()
        {
            _fileDlg = El(Root, "ae-dlg");
            _fileDlg.style.display = DisplayStyle.None;
            _fileDlg.RegisterCallback<PointerDownEvent>(e => { if (e.target == _fileDlg) _fileDlg.style.display = DisplayStyle.None; });
            _fileCard = El(_fileDlg, "fd-card");
            //펼침 목록은 바깥을 누르면 닫는다
            _fileCard.RegisterCallback<PointerDownEvent>(e =>
            {
                if (_filePop == null) return;
                if (e.target is VisualElement inPop && (inPop == _filePop || _filePop.Contains(inPop))) return;
                //펼친 단추를 다시 누른 것이면 그 단추가 닫는다
                if (e.target is VisualElement onAnchor && _filePop.userData is VisualElement anchor && (onAnchor == anchor || anchor.Contains(onAnchor))) return;
                CloseFilePop();
            }, TrickleDown.TrickleDown);
            var fhd = El(_fileCard, "fd-hd");
            Lbl(fhd, "파일 열기", "fd-title");
            _searchField = new TextField { value = "" };
            _searchField.AddToClassList("ae-text"); _searchField.AddToClassList("fd-search");
            _searchField.textEdition.placeholder = "이름으로 찾기 (예: attack, compress)";
            _searchField.tooltip = "이름으로 찾기(예: attack · compress) — 비우면 분류별로";
            _searchField.RegisterValueChangedCallback(_ => BuildFiles());
            fhd.Add(_searchField);
            Btn(fhd, "가져오기…", ShowImportList, "import 폴더의 PNG · JPG · PSD 가져오기");
            Btn(fhd, "폴더 열기", OpenSaveFolder, "저장 폴더 열기(Assets/.Kit/Fight)");
            Btn(fhd, "×", () => _fileDlg.style.display = DisplayStyle.None, "닫기 · 창 바깥을 눌러도 닫혀요", "fd-x");
            var fbody = El(_fileCard, "fd-body");
            _fileCatCol = El(fbody, "fd-side");
            var fmain = El(fbody, "fd-main");
            var fscroll = new ScrollView(ScrollViewMode.Vertical);
            fscroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            fscroll.AddToClassList("fd-scroll");
            fmain.Add(fscroll);
            _fileList = El(fscroll, "fd-list");
            //새 동작: 분류 ▾ · 이름 · 크기 ▾ → 만들고 열기(이미 있으면 그냥 연다)
            var nk = El(fmain, "fd-new");
            Lbl(nk, "+ 새 동작", "fd-new-t");
            Lbl(nk, "분류", "fd-k");
            _newCatBtn = Btn(nk, "", null, "새 동작의 분류(이름 앞에 붙는 말)", "fd-dd");
            _newCatBtn.clicked += () => OpenFilePop(_newCatBtn, NewCats.Select(c => (c.name, c.prefix == _newPrefix, (Action)(() => { _newPrefix = c.prefix; RefreshNewActionRow(); }))).ToList());
            Lbl(nk, "이름", "fd-k");
            _newName = new TextField { value = "slash" };
            _newName.AddToClassList("ae-text");
            _newName.tooltip = "영문 · 숫자 · - 권장(예: slash · uppercut) — 띄어쓰기는 - 로 바뀌어요. Enter = 만들고 열기";
            _newName.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) CreateNewAction(); });
            nk.Add(_newName);
            Lbl(nk, "크기", "fd-k");
            _newSizeBtn = Btn(nk, "", null, $"새 그림 크기(최대 {CanvasMax})", "fd-dd");
            _newSizeBtn.clicked += () => OpenFilePop(_newSizeBtn, NewSizes.Select(s => (s.name, s.w == _newW && s.h == _newH && !_newCustomSize, (Action)(() => { _newCustomSize = false; _newW = s.w; _newH = s.h; RefreshNewActionRow(); })))
                .Concat(new[] { ("직접 적기", _newCustomSize, (Action)(() => { _newCustomSize = true; RefreshNewActionRow(); })) }).ToList());
            _wField = Int(nk, 64); _newSizeX = Lbl(nk, "×", "fd-k"); _hField = Int(nk, 64);
            El(nk, "fd-gap");
            Btn(nk, "만들고 열기", CreateNewAction, "이 이름으로 열기 — 파일이 없으면 고른 크기의 새 그림(목록에 없는 이름은 ‘내 동작’ 에 추가)", "ae-btn--main");
            _keyField = new TextField { value = "hero-idle" };
            _keyField.style.display = DisplayStyle.None;
            nk.Add(_keyField);
            _fileList.schedule.Execute(TickThumbs).Every(ThumbTickMs);
            RefreshNewActionRow();
        }
        #endregion

        #region Private - Open
        private void OpenFiles()
        {
            ShowDlg(_fileDlg);
            BuildFiles();
        }

        private void OpenFromFileDialog(string k)
        {
            CloseFilePop();
            _fileDlg.style.display = DisplayStyle.None;
            OpenKey(k);
        }

        /// <summary>새 동작 줄의 이름으로 연다. 파일이 없으면 고른 크기의 새 그림이고, 어느 목록에도 없는 이름이면 ‘내 동작’ 에 더한다.</summary>
        private void CreateNewAction()
        {
            string n = CleanCustom(_newName?.value);
            if (n.Length == 0) { Say("새 동작 이름을 적어 주세요(예: slash)."); _newName?.Focus(); return; }
            string k = n.StartsWith("hero-") || n.StartsWith("foe-") || n.StartsWith("boss-") || n.StartsWith("ally-") || IsCutKey(n) ? n : _newPrefix + n;
            if (_newCustomSize) { _newW = Mathf.Clamp(_wField.value, 4, CanvasMax); _newH = Mathf.Clamp(_hField.value, 4, CanvasMax); }
            _wField.SetValueWithoutNotify(_newW); _hField.SetValueWithoutNotify(_newH);
            bool known = States.Contains(k) || BossArtExport.SweepKeys.Contains(k) || FlowTable.Rows.Any(r => r.Anim == k) || ArtLib.Files().Any(f => f.key == k);
            var list = LoadCustom();
            if (!known && !list.Contains(k)) { list.Add(k); SaveCustom(list); }
            CloseFilePop();
            _fileDlg.style.display = DisplayStyle.None;
            OpenKey(k);
            Say(known ? $"{k} 열림" : $"새 동작 {k} — ‘내 동작’ 에 추가했어요. 그린 뒤 저장(Ctrl+S)하면 파일이 생겨요.");
        }

        private static List<string> Recent() => PlayerPrefs.GetString(PrefRecent, "").Split('|').Where(x => x.Length > 0).ToList();

        private static void PushRecent(string k)
        {
            if (string.IsNullOrEmpty(k)) return;
            var list = Recent();
            list.Remove(k);
            list.Insert(0, k);
            if (list.Count > RecentMax) list.RemoveRange(RecentMax, list.Count - RecentMax);
            PlayerPrefs.SetString(PrefRecent, string.Join("|", list));
        }
        #endregion

        #region Private - New Action Row
        private void RefreshNewActionRow()
        {
            if (_newCatBtn == null) return;
            _newCatBtn.text = NewCats.FirstOrDefault(c => c.prefix == _newPrefix).name + "  ▾";
            if (!_newCustomSize) { _wField.SetValueWithoutNotify(_newW); _hField.SetValueWithoutNotify(_newH); }
            _newSizeBtn.text = (_newCustomSize ? "직접 적기" : $"{_newW} × {_newH}") + "  ▾";
            var d = _newCustomSize ? DisplayStyle.Flex : DisplayStyle.None;
            _wField.style.display = d; _newSizeX.style.display = d; _hField.style.display = d;
        }

        /// <summary>단추 위로 펼침 목록을 띄운다. 같은 단추를 다시 누르면 닫기만 한다.</summary>
        private void OpenFilePop(Button anchor, List<(string label, bool on, Action act)> items)
        {
            bool same = _filePop != null && _filePop.userData == anchor;
            CloseFilePop();
            if (same) return;
            var p = new VisualElement { userData = anchor };
            p.AddToClassList("fd-pop");
            foreach (var (label, on, act) in items)
            {
                var a = act;
                Btn(p, label, () => { CloseFilePop(); a(); }, null, on ? "ae-btn--on" : null);
            }
            _fileCard.Add(p);
            var ab = anchor.worldBound; var cb = _fileCard.worldBound;
            p.style.left = ab.x - cb.x - 2;
            p.style.bottom = cb.yMax - ab.y + 4;               //새 동작 줄이 창 맨 아래라서 단추 위로 펼친다
            _filePop = p;
        }

        private void CloseFilePop()
        {
            _filePop?.RemoveFromHierarchy();
            _filePop = null;
        }
        #endregion

        #region Private - List
        /// <summary>파일 열기 창의 분류와 목록을 다시 만든다. 찾는 말이 있으면 분류 대신 찾은 것만 보인다.</summary>
        private void BuildFiles()
        {
            if (_fileList == null) return;
            CloseFilePop();
            _fileList.Clear();
            _fileCatCol?.Clear();
            _thumbs.Clear();
            _hoverTile = null;
            _fileBuiltVer = ArtLib.Version;
            var files = ArtLib.Files();
            var has = new HashSet<string>(files.Select(f => f.key));
            var custom = LoadCustom();
            var all = States.Concat(BossArtExport.SweepKeys).Concat(custom).Concat(FlowTable.Rows.Select(r => r.Anim)).Concat(files.Select(f => f.key))
                .Where(k => !string.IsNullOrEmpty(k)).Distinct().ToList();
            var recent = Recent().Where(k => all.Contains(k)).ToList();
            var cats = new (string id, string name, List<string> keys)[]
            {
                ("recent", "최근", recent),
                ("hero", "플레이어", all.Where(k => CatOf(k) == "hero").ToList()),
                ("foe", "결투자", all.Where(k => CatOf(k) == "foe").ToList()),
                ("boss", "보스 연출", all.Where(k => CatOf(k) == "boss").ToList()),
                ("cut", "화면 연출", all.Where(k => CatOf(k) == "cut").ToList()),
                ("etc", "이펙트 그림", all.Where(k => CatOf(k) == "etc").ToList()),
                ("custom", "내 동작", custom),
                ("ally", "동료 (MFS 없음)", all.Where(k => CatOf(k) == "ally").ToList()),
            };
            string q = (_searchField?.value ?? "").Trim().ToLowerInvariant();
            //왼쪽: 분류
            if (_fileCatCol != null)
            {
                Lbl(_fileCatCol, "분류", "fd-side-t");
                foreach (var (id, name, keys) in cats)
                {
                    string cid = id;
                    if (id == "ally") El(_fileCatCol, "fd-sep");
                    var b = new Button(() => { _fileCat = cid; PlayerPrefs.SetString(PrefFileCat, cid); if (_searchField != null) _searchField.SetValueWithoutNotify(""); BuildFiles(); });
                    b.AddToClassList("fd-cat");
                    Lbl(b, name, "fd-cat-n");
                    Lbl(b, keys.Count.ToString(), "fd-cat-c");
                    b.EnableInClassList("fd-cat--on", q.Length == 0 && id == _fileCat);
                    b.EnableInClassList("fd-cat--dim", id == "ally");
                    _fileCatCol.Add(b);
                }
                El(_fileCatCol, "fd-gap");
                Lbl(_fileCatCol, "● 초록 = 파일 있음\n○ 회색 = 아직 안 그림", "fd-legend");
            }
            //새 동작 줄의 분류를 지금 분류에 맞춘다(처음 열 때 · 분류를 바꿀 때)
            var pick = NewCats.FirstOrDefault(c => c.prefix == (_fileCat == "hero" ? "hero-" : _fileCat == "foe" ? "foe-" : _fileCat == "boss" ? "boss-" : _fileCat == "cut" ? CutPrefix : _fileCat == "ally" ? "ally-" : _fileCat == "etc" ? "" : _newPrefix));
            if (pick.name != null) _newPrefix = pick.prefix;
            RefreshNewActionRow();

            //오른쪽: 찾기 결과 또는 고른 분류
            if (q.Length > 0)
            {
                var found = all.Where(k => k.Contains(q)).ToList();
                AddFileSection($"찾기: {q}", found.Count == 0 ? "맞는 이름이 없어요 — 아래 ‘새 동작’ 으로 만들 수 있어요" : $"{found.Count}개", false);
                AddFileItems(found, has, custom, false);
                return;
            }
            var cur = cats.FirstOrDefault(c => c.id == _fileCat);
            if (cur.keys == null) cur = cats[1];
            bool grouped = cur.id == "hero" || cur.id == "foe" || cur.id == "ally";
            string desc = grouped ? "동작별로 묶음 — 기본 · 이동 · 공격 · 카운터 · 공중 · 준비"
                : cur.id == "boss" ? "게임에 넣으면 고화질 그림 폴더로 들어가요"
                : cur.id == "recent" ? "최근에 연 순서"
                : cur.id == "custom" ? "직접 추가한 동작 — 아래 ‘새 동작’ 으로 추가"
                : cur.id == "etc" ? "이펙트 · 기타 그림" : "";
            AddFileSection(cur.name, desc, true, cur.id == "custom");
            if (cur.keys.Count == 0) { Lbl(_fileList, "아직 없어요.", "fd-sec-d"); return; }
            if (grouped)
            {
                foreach (var g in FileGroups)
                {
                    var keys = cur.keys.Where(k => GroupOf(k) == g).ToList();
                    if (keys.Count == 0) continue;
                    if (_fileCards) Lbl(_fileList, g, "fd-grp");
                    AddFileItems(keys, has, custom, true, _fileCards ? null : g);
                }
            }
            else AddFileItems(cur.keys, has, custom, false);
        }

        private void AddFileSection(string title, string desc, bool viewToggle, bool customTools = false)
        {
            var row = El(_fileList, "fd-sec");
            Lbl(row, title, "fd-sec-t");
            Lbl(row, desc ?? "", "fd-sec-d");
            if (customTools) Btn(row, "목록에서 빼기", RemoveCustom, "지금 연 내 동작을 목록에서 뺌(그린 파일은 그대로)");
            if (!viewToggle) return;
            Btn(row, "미리 그림", () => { _fileCards = true; PlayerPrefs.SetInt(PrefFileCards, 1); BuildFiles(); }, "카드로 크게 — 마우스를 올리면 움직여요", _fileCards ? "ae-btn--on" : null);
            Btn(row, "이름만", () => { _fileCards = false; PlayerPrefs.SetInt(PrefFileCards, 0); BuildFiles(); }, "이름 단추로 작게(많을 때)", _fileCards ? null : "ae-btn--on");
        }

        /// <summary>이름들을 미리 그림 카드나 이름 단추로 늘어놓는다. shortNames면 앞의 분류 말(hero- 등)을 뗀다.</summary>
        private void AddFileItems(List<string> keys, HashSet<string> has, List<string> custom, bool shortNames, string chipLabel = null)
        {
            if (!_fileCards)
            {
                var row = El(_fileList, "fd-chips");
                if (chipLabel != null) Lbl(row, chipLabel, "fd-chips-l");
                foreach (var k in keys)
                {
                    var kk = k;
                    int dash = k.IndexOf('-');
                    bool drawn = has.Contains(k);
                    var b = Btn(row, (drawn ? "● " : "○ ") + (shortNames && dash >= 0 ? k.Substring(dash + 1) : k), () => OpenFromFileDialog(kk), FileTip(k, custom), "fd-chip");
                    b.EnableInClassList("fd-chip--has", drawn);
                    b.EnableInClassList("fd-chip--on", k == _key);
                }
                return;
            }
            var grid = El(_fileList, "fd-grid");
            foreach (var k in keys)
            {
                var kk = k;
                bool drawn = has.Contains(k);
                var tile = new VisualElement { tooltip = FileTip(k, custom) };
                tile.AddToClassList("fd-tile");
                tile.EnableInClassList("fd-tile--on", k == _key);
                grid.Add(tile);
                var th = El(tile, "fd-thumb");
                var an = drawn || k == _key ? ArtLib.Get(k) : null;
                if (an != null && an.Frames != null && an.Frames.Length > 0 && an.Frames[0] != null)
                {
                    var img = new Image { image = an.Frames[0], scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                    img.AddToClassList("fd-thumb-img");
                    th.Add(img);
                    _thumbs.Add((img, k, tile));
                }
                else
                {
                    th.AddToClassList(drawn ? "fd-thumb" : "fd-thumb--none");
                    Lbl(th, drawn ? "미리 그림 없음" : "아직 안 그림\n누르면 새로", "fd-thumb-t");
                }
                var info = El(tile, "fd-tile-i");
                var nl = Lbl(info, (drawn ? "● " : "○ ") + k, "fd-tile-n");
                nl.EnableInClassList("fd-tile-n--has", drawn);
                Lbl(info, FileSubText(k, an, drawn), "fd-tile-s");
                tile.RegisterCallback<PointerEnterEvent>(_ => _hoverTile = tile);
                tile.RegisterCallback<PointerLeaveEvent>(_ => { if (_hoverTile == tile) _hoverTile = null; });
                tile.RegisterCallback<ClickEvent>(_ => OpenFromFileDialog(kk));
            }
        }

        private string FileTip(string k, List<string> custom)
        {
            if (BossArtExport.IsSweepKey(k)) return BossArtExport.SweepTip(k);
            if (!States.Contains(k)) return custom.Contains(k) ? $"{k} · 내 동작" : FlowTable.Rows.Any(r => r.Anim == k) ? $"{k} · 연결 표의 그림" : $"{k} · 목록에 없는 이름의 파일";
            return FlowTip(k) ?? k;
        }

        //카드 아래 작은 글: (근경 · 원경) 크기 · 컷 수 · 길이
        private static string FileSubText(string k, ArtLib.Anim an, bool has)
        {
            string kind = BossArtExport.IsSweepKey(k) ? (k == BossArtExport.SweepKeys[0] ? "근경 · " : "원경 · ") : "";
            if (an == null) return kind + (has ? "파일 있음" : "아직 안 그림");
            int n = an.Frames.Length;
            string len = n > 1 && an.TotalMs > 0 ? $" · {an.TotalMs / 1000f:0.0#}초" : "";
            return $"{kind}{an.W}×{an.H} · {n}컷{len}";
        }
        #endregion

        #region Private - Category
        //이름 앞의 말로 분류를 정한다(boss- · hero- · foe- · ally-, 그 밖은 이펙트 그림)
        private static string CatOf(string k)
        {
            if (k.StartsWith("boss-")) return "boss";
            if (IsCutKey(k)) return "cut";
            if (k.StartsWith("hero-")) return "hero";
            if (k.StartsWith("foe-")) return "foe";
            if (k.StartsWith("ally-")) return "ally";
            return "etc";
        }

        //분류 말을 뗀 이름에 든 낱말로 동작 묶음(FileGroups)을 정한다. 위에서부터 먼저 맞는 것이다(counter-attack은 카운터)
        private static string GroupOf(string k)
        {
            int dash = k.IndexOf('-');
            string n = dash >= 0 ? k.Substring(dash + 1) : k;
            if (n.Contains("counter")) return "카운터";
            if (n.Contains("attack") || n.Contains("shoot") || n.Contains("windup") || n.Contains("charge") || n == "stance") return "공격";
            if (n.Contains("ult") || n.Contains("cutin")) return "궁극기";
            if (n.Contains("jump") || n.Contains("fall") || n.Contains("air") || n.Contains("land") || n.Contains("fly")) return "공중 · 착지";
            if (n.Contains("run") || n.Contains("walk") || n.Contains("dash") || n == "start" || n == "stop" || n == "turn") return "이동";
            if (n.Contains("idle") || n.Contains("ready")) return "기본 · 준비";
            if (n.Contains("hurt") || n.Contains("down") || n.Contains("ko") || n.Contains("stun")) return "피격 · 쓰러짐";
            return "기타";
        }
        #endregion
    }
}
#endif
