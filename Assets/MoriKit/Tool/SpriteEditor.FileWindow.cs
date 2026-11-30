using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Mori.Core.Art;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mori.Client
{
    // 도트 편집기(SpriteEditor) 나눈 파일 — 파일 창 · 자유 프리셋 · 파일 열기 창(미리 그림 카드) · 저장 (2026/11/30 정리: 한 파일 35만 자를 역할별로 나눔. 필드는 모두 SpriteEditor.cs 에)
    public sealed partial class SpriteEditor
    {
        static List<string> LoadCustom()
        {
            try
            {
                if (File.Exists(CustomPath))
                    return File.ReadAllLines(CustomPath).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("#")).Distinct().ToList();
            }
            catch (Exception e) { Debug.LogWarning("[Mori] 자유 프리셋 읽기 실패: " + e.Message); }
            return new List<string>();
        }

        static void SaveCustom(List<string> list)
        {
            try { Directory.CreateDirectory(ArtLib.Dir); KitBackup.Before(CustomPath); File.WriteAllLines(CustomPath, new[] { "# 작업실 자유 프리셋(한 줄에 하나)" }.Concat(list)); }
            catch (Exception e) { Debug.LogWarning("[Mori] 자유 프리셋 저장 실패: " + e.Message); }
        }

        /// <summary>자유 프리셋 추가: 칸에 이름이 있으면 그걸로, 비어 있으면 이름 적는 창(편집기 밖 대화 상자라 단축키 · 포커스와 안 부딪힘).</summary>
        void AddCustom(string prefix)
        {
            string who = prefix == "hero-" ? "플레이어(hero-)" : prefix == "foe-" ? "결투자(foe-)" : "기타(이름 그대로)";
            Dialog.Prompt("자유 프리셋 추가 — " + who, "새 동작 이름을 적어 주세요(영문 · 숫자 · - 권장). 예: slash · uppercut · skill1 — 띄어쓰기는 - 로 바뀌어요.", "", "추가",
                v => AddCustomName(prefix, v),
                v => CleanCustom(v).Length == 0 ? "이름을 적어 주세요." : null, 40);
        }

        static string CleanCustom(string raw)
        {
            string n = (raw ?? "").Trim().ToLowerInvariant();
            n = System.Text.RegularExpressions.Regex.Replace(n, @"[\s·.]+", "-");
            foreach (var c in Path.GetInvalidFileNameChars()) n = n.Replace(c.ToString(), "");
            return n.Trim('-');
        }

        void AddCustomName(string prefix, string raw)
        {
            string n = (raw ?? "").Trim().ToLowerInvariant();
            if (n.StartsWith("hero-") || n.StartsWith("foe-")) prefix = "";        // 접두사를 직접 적었으면 그대로
            n = System.Text.RegularExpressions.Regex.Replace(n, @"[\s·.]+", "-");
            foreach (var c in Path.GetInvalidFileNameChars()) n = n.Replace(c.ToString(), "");
            n = n.Trim('-');
            if (n.Length == 0) { Say("자유 프리셋 이름을 적어 주세요(예: slash)."); return; }
            string k = prefix + n;
            var list = LoadCustom();
            if (STATES.Contains(k) || list.Contains(k)) { Say($"{k} 는 이미 목록에 있어요 — 열어 둘게요."); OpenKey(k); BuildFiles(); return; }
            list.Add(k);
            SaveCustom(list);
            OpenKey(k);
            BuildFiles();
            Say($"자유 프리셋 {k} 추가 — 그린 뒤 저장(Ctrl+S)하면 파일이 생겨요.");
        }

        void RemoveCustom()
        {
            var list = LoadCustom();
            if (key == null || !list.Remove(key)) { Say("지금 연 그림은 자유 프리셋이 아니에요 — 목록에서 뺄 프리셋을 먼저 열어 주세요."); return; }
            SaveCustom(list);
            BuildFiles();
            Say($"{key} 를 자유 프리셋 목록에서 뺐어요(저장된 파일은 그대로 — 파일이 있으면 목록에 계속 보여요).");
        }

        /// <summary>편집기 위에 뜨는 창(닫기 단추 · 바깥 누르면 닫힘). 처음엔 숨김</summary>
        VisualElement Dlg(string titleText, float width, out VisualElement card)
        {
            var d = El(Root, "ae-dlg");
            d.style.display = DisplayStyle.None;
            card = El(d, "ae-dlg-card");
            card.style.width = width;
            var head = El(card, "ae-row");
            var t = Lbl(head, titleText, "ae-dlg-t"); t.style.flexGrow = 1;
            var dd = d;
            Btn(head, "닫기", () => dd.style.display = DisplayStyle.None, "닫기 · 창 바깥을 눌러도 닫혀요");
            d.RegisterCallback<PointerDownEvent>(e => { if (e.target == dd) dd.style.display = DisplayStyle.None; });
            return d;
        }

        // ───────── 펼침 메뉴 ─────────
        readonly List<(Button trigger, VisualElement panel)> menus = new List<(Button, VisualElement)>();
        static readonly (string name, string pfx)[] NEW_CATS = { ("플레이어", "hero-"), ("결투자", "foe-"), ("보스 연출", "boss-"), ("이펙트 그림", ""), ("동료", "ally-") };
        static readonly (string name, int w, int h)[] NEW_SIZES = { ("64 × 64", 64, 64), ("128 × 128", 128, 128), ("256 × 256", 256, 256), ("512 × 512", 512, 512), ("1920 × 1080 (FHD)", 1920, 1080), ("3840 × 2160 (4K)", 3840, 2160) };
        // 미리 그림: 마우스를 올린 카드 · 지금 연 그림은 움직임
        readonly List<(UnityEngine.UIElements.Image img, string key, VisualElement tile)> thumbs = new List<(UnityEngine.UIElements.Image, string, VisualElement)>();

        void FdNewUi()
        {
            if (newCatBtn == null) return;
            newCatBtn.text = NEW_CATS.FirstOrDefault(c => c.pfx == newPfx).name + "  ▾";
            if (!newCustomSize) { wField.SetValueWithoutNotify(newW); hField.SetValueWithoutNotify(newH); }
            newSizeBtn.text = (newCustomSize ? "직접 적기" : $"{newW} × {newH}") + "  ▾";
            var d = newCustomSize ? DisplayStyle.Flex : DisplayStyle.None;
            wField.style.display = d; newX.style.display = d; hField.style.display = d;
        }

        void FdPopOpen(Button anchor, List<(string label, bool on, Action act)> items)
        {
            bool same = fdPop != null && fdPop.userData == anchor;
            FdPopClose();
            if (same) return;                                  // 같은 단추를 다시 누르면 닫기만
            var p = new VisualElement { userData = anchor };
            p.AddToClassList("fd-pop");
            foreach (var (label, on, act) in items)
            {
                var a = act;
                var b = Btn(p, label, () => { FdPopClose(); a(); }, null, on ? "ae-btn--on" : null);
            }
            fdCard.Add(p);
            var ab = anchor.worldBound; var cb = fdCard.worldBound;
            p.style.left = ab.x - cb.x - 2;
            p.style.bottom = cb.yMax - ab.y + 4;               // 단추 위로 펼침(새 동작 줄은 창 맨 아래)
            fdPop = p;
        }

        void FdPopClose()
        {
            fdPop?.RemoveFromHierarchy();
            fdPop = null;
        }

        void FdCreate()
        {
            string n = CleanCustom(newName?.value);
            if (n.Length == 0) { Say("새 동작 이름을 적어 주세요(예: slash)."); newName?.Focus(); return; }
            string k = n.StartsWith("hero-") || n.StartsWith("foe-") || n.StartsWith("boss-") || n.StartsWith("ally-") ? n : newPfx + n;
            if (newCustomSize) { newW = Mathf.Clamp(wField.value, 4, MAX); newH = Mathf.Clamp(hField.value, 4, MAX); }
            wField.SetValueWithoutNotify(newW); hField.SetValueWithoutNotify(newH);
            bool known = STATES.Contains(k) || BossArtExport.SweepKeys.Contains(k) || FlowTable.Rows.Any(r => r.Anim == k) || ArtLib.Files().Any(f => f.key == k);
            var list = LoadCustom();
            if (!known && !list.Contains(k)) { list.Add(k); SaveCustom(list); }
            FdPopClose();
            fdDlg.style.display = DisplayStyle.None;
            OpenKey(k);
            Say(known ? $"{k} 열림" : $"새 동작 {k} — ‘내 동작’ 에 추가했어요. 그린 뒤 저장(Ctrl+S)하면 파일이 생겨요.");
        }

        void BuildFiles()
        {
            if (fileList == null) return;
            FdPopClose();
            fileList.Clear();
            catCol?.Clear();
            thumbs.Clear();
            hoverTile = null;
            fdBuiltVer = ArtLib.Version;
            var files = ArtLib.Files();
            var has = new HashSet<string>(files.Select(f => f.key));
            var custom = LoadCustom();
            var all = STATES.Concat(BossArtExport.SweepKeys).Concat(custom).Concat(FlowTable.Rows.Select(r => r.Anim)).Concat(files.Select(f => f.key))
                .Where(k => !string.IsNullOrEmpty(k)).Distinct().ToList();
            var recent = Recent().Where(k => all.Contains(k)).ToList();
            var cats = new (string id, string name, List<string> keys)[]
            {
                ("recent", "최근", recent),
                ("hero", "플레이어", all.Where(k => CatOf(k) == "hero").ToList()),
                ("foe", "결투자", all.Where(k => CatOf(k) == "foe").ToList()),
                ("boss", "보스 연출", all.Where(k => CatOf(k) == "boss").ToList()),
                ("etc", "이펙트 그림", all.Where(k => CatOf(k) == "etc").ToList()),
                ("custom", "내 동작", custom),
                ("ally", "동료 (MFS 없음)", all.Where(k => CatOf(k) == "ally").ToList()),
            };
            string q = (searchField?.value ?? "").Trim().ToLowerInvariant();
            // ── 왼쪽: 분류
            if (catCol != null)
            {
                Lbl(catCol, "분류", "fd-side-t");
                foreach (var (id, name, keys) in cats)
                {
                    string cid = id;
                    if (id == "ally") El(catCol, "fd-sep");
                    var b = new Button(() => { fileCat = cid; PlayerPrefs.SetString("mori.kit.fileCat", cid); if (searchField != null) searchField.SetValueWithoutNotify(""); BuildFiles(); });
                    b.AddToClassList("fd-cat");
                    Lbl(b, name, "fd-cat-n");
                    Lbl(b, keys.Count.ToString(), "fd-cat-c");
                    b.EnableInClassList("fd-cat--on", q.Length == 0 && id == fileCat);
                    b.EnableInClassList("fd-cat--dim", id == "ally");
                    catCol.Add(b);
                }
                El(catCol, "fd-gap");
                Lbl(catCol, "● 초록 = 파일 있음\n○ 회색 = 아직 안 그림", "fd-legend");
            }
            // 새 동작 줄의 분류를 지금 분류에 맞춤(처음 열 때 · 분류를 바꿀 때)
            var pick = NEW_CATS.FirstOrDefault(c => c.pfx == (fileCat == "hero" ? "hero-" : fileCat == "foe" ? "foe-" : fileCat == "boss" ? "boss-" : fileCat == "ally" ? "ally-" : fileCat == "etc" ? "" : newPfx));
            if (pick.name != null) newPfx = pick.pfx;
            FdNewUi();

            // ── 오른쪽
            if (q.Length > 0)
            {
                var found = all.Where(k => k.Contains(q)).ToList();
                FdSection($"찾기: {q}", found.Count == 0 ? "맞는 이름이 없어요 — 아래 ‘새 동작’ 으로 만들 수 있어요" : $"{found.Count}개", false);
                FdItems(found, has, custom, false);
                return;
            }
            var cur = cats.FirstOrDefault(c => c.id == fileCat);
            if (cur.keys == null) cur = cats[1];
            bool grouped = cur.id == "hero" || cur.id == "foe" || cur.id == "ally";
            string desc = grouped ? "동작별로 묶음 — 기본 · 이동 · 공격 · 카운터 · 공중 · 준비"
                : cur.id == "boss" ? "게임에 넣으면 고화질 그림 폴더로 들어가요"
                : cur.id == "recent" ? "최근에 연 순서"
                : cur.id == "custom" ? "직접 추가한 동작 — 아래 ‘새 동작’ 으로 추가"
                : cur.id == "etc" ? "이펙트 · 기타 그림" : "";
            FdSection(cur.name, desc, true, cur.id == "custom");
            if (cur.keys.Count == 0) { Lbl(fileList, "아직 없어요.", "fd-sec-d"); return; }
            if (grouped)
            {
                foreach (var g in GROUPS)
                {
                    var keys = cur.keys.Where(k => GroupOf(k) == g).ToList();
                    if (keys.Count == 0) continue;
                    if (fileCards) Lbl(fileList, g, "fd-grp");
                    FdItems(keys, has, custom, true, fileCards ? null : g);
                }
            }
            else FdItems(cur.keys, has, custom, false);
        }

        void FdSection(string title, string desc, bool viewToggle, bool customTools = false)
        {
            var row = El(fileList, "fd-sec");
            Lbl(row, title, "fd-sec-t");
            Lbl(row, desc ?? "", "fd-sec-d");
            if (customTools) Btn(row, "목록에서 빼기", RemoveCustom, "지금 연 내 동작을 목록에서 뺌(그린 파일은 그대로)");
            if (!viewToggle) return;
            Btn(row, "미리 그림", () => { fileCards = true; PlayerPrefs.SetInt("mori.kit.fileCards", 1); BuildFiles(); }, "카드로 크게 — 마우스를 올리면 움직여요", fileCards ? "ae-btn--on" : null);
            Btn(row, "이름만", () => { fileCards = false; PlayerPrefs.SetInt("mori.kit.fileCards", 0); BuildFiles(); }, "이름 단추로 작게(많을 때)", fileCards ? null : "ae-btn--on");
        }

        string FdTip(string k, List<string> custom)
        {
            if (BossArtExport.IsSweepKey(k)) return BossArtExport.SweepTip(k);
            if (!STATES.Contains(k)) return custom.Contains(k) ? $"{k} · 내 동작" : FlowTable.Rows.Any(r => r.Anim == k) ? $"{k} · 연결 표의 그림" : $"{k} · 목록에 없는 이름의 파일";
            return FlowTip(k) ?? k;
        }

        void FdItems(List<string> keys, HashSet<string> has, List<string> custom, bool shortNames, string chipLabel = null)
        {
            if (!fileCards)
            {
                var row = El(fileList, "fd-chips");
                if (chipLabel != null) Lbl(row, chipLabel, "fd-chips-l");
                foreach (var k in keys)
                {
                    var kk = k;
                    int dash = k.IndexOf('-');
                    bool hh = has.Contains(k);
                    var b = Btn(row, (hh ? "● " : "○ ") + (shortNames && dash >= 0 ? k.Substring(dash + 1) : k), () => FdOpen(kk), FdTip(k, custom), "fd-chip");
                    b.EnableInClassList("fd-chip--has", hh);
                    b.EnableInClassList("fd-chip--on", k == key);
                }
                return;
            }
            var grid = El(fileList, "fd-grid");
            foreach (var k in keys)
            {
                var kk = k;
                bool hh = has.Contains(k);
                var tile = new VisualElement { tooltip = FdTip(k, custom) };
                tile.AddToClassList("fd-tile");
                tile.EnableInClassList("fd-tile--on", k == key);
                grid.Add(tile);
                var th = El(tile, "fd-thumb");
                var an = hh || k == key ? ArtLib.Get(k) : null;
                if (an != null && an.Frames != null && an.Frames.Length > 0 && an.Frames[0] != null)
                {
                    var img = new UnityEngine.UIElements.Image { image = an.Frames[0], scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                    img.AddToClassList("fd-thumb-img");
                    th.Add(img);
                    thumbs.Add((img, k, tile));
                }
                else
                {
                    th.AddToClassList(hh ? "fd-thumb" : "fd-thumb--none");
                    Lbl(th, hh ? "미리 그림 없음" : "아직 안 그림\n누르면 새로", "fd-thumb-t");
                }
                var info = El(tile, "fd-tile-i");
                var nl = Lbl(info, (hh ? "● " : "○ ") + k, "fd-tile-n");
                nl.EnableInClassList("fd-tile-n--has", hh);
                Lbl(info, FdSub(k, an, hh), "fd-tile-s");
                tile.RegisterCallback<PointerEnterEvent>(_ => hoverTile = tile);
                tile.RegisterCallback<PointerLeaveEvent>(_ => { if (hoverTile == tile) hoverTile = null; });
                tile.RegisterCallback<ClickEvent>(_ => FdOpen(kk));
            }
        }

        static string FdSub(string k, ArtLib.Anim an, bool has)
        {
            string kind = BossArtExport.IsSweepKey(k) ? (k == BossArtExport.SweepKeys[0] ? "근경 · " : "원경 · ") : "";
            if (an == null) return kind + (has ? "파일 있음" : "아직 안 그림");
            int n = an.Frames.Length;
            string len = n > 1 && an.TotalMs > 0 ? $" · {an.TotalMs / 1000f:0.0#}초" : "";
            return $"{kind}{an.W}×{an.H} · {n}컷{len}";
        }

        void FdOpen(string k)
        {
            FdPopClose();
            fdDlg.style.display = DisplayStyle.None;
            OpenKey(k);
        }

        // 미리 그림 움직이기: 마우스를 올린 카드 · 지금 연 그림(나머지는 첫 컷)
        void TickThumbs()
        {
            if (fdDlg == null || fdDlg.resolvedStyle.display == DisplayStyle.None) return;
            // 뒤에서 그림을 더 읽었으면 카드를 다시 만듦(창을 연 채로 읽기가 끝나도 그림이 나오게)
            if (fdBuiltVer != ArtLib.Version) { BuildFiles(); return; }
            if (thumbs.Count == 0) return;
            float ms = Time.realtimeSinceStartup * 1000f;
            foreach (var (img, k, tile) in thumbs)
            {
                var an = ArtLib.Get(k);
                if (an == null || an.Frames == null || an.Frames.Length == 0) continue;
                var tex = tile == hoverTile || k == key ? an.At(ms) : an.Frames[0];
                if (tex != null && img.image != tex) img.image = tex;
            }
        }

        void OpenKey(string k)
        {
            if (string.IsNullOrEmpty(k)) return;
            if (xf != null) CommitTransform();               // 떠 있는 붙여넣기 · 변형은 확정하고(다른 그림으로 넘어가며 사라지지 않게)
            if (dirty && !Save())
            {
                // 저장이 안 됐으면 넘어가지 않음 — 넘어가면 바꾼 내용이 사라짐
                keyField.SetValueWithoutNotify(key);
                Dialog.Info("저장 실패", $"‘{key}’ 를 저장하지 못해서 다른 그림으로 넘어가지 않았어요.\n바꾼 내용은 그대로 있어요. 잠시 뒤 다시 눌러 주세요(다른 프로그램이 파일을 열고 있으면 닫아 주세요).");
                return;
            }
            xf = null; moving = false;
            ArtLib.ClearLive(key);
            key = k; keyField.value = k;
            PushRecent(k);
            readOnly = false; play = false;
            undo.Clear(); redo.Clear();
            rows = new List<Row>(); frames = new List<Frame>();
            // 2026/11/30 : 압축 패턴 그림을 처음 열면 지금 게임 그림을 ¼ 크기로 첫 컷에 넣어 시작 파일을 만든다
            if (BossArtExport.IsSweepKey(k) && !ArtLib.Files().Any(x => x.key == k)) Say(BossArtExport.EnsureStarter(k));
            // 같은 동작 파일이 여러 개면(예전 위치에서 옮겨 온 것 등) 가장 최근에 저장된 것
            var f = ArtLib.Files().Where(x => x.key == k).OrderByDescending(x => { try { return File.GetLastWriteTimeUtc(x.path); } catch { return DateTime.MinValue; } }).FirstOrDefault();
            if (f.path != null)
            {
                path = f.path;
                var toks = ArtLib.Tokens(Path.GetFileNameWithoutExtension(path));
                once = toks.Any(t => t.ToLowerInvariant() == "once" || t == "1회");
                foot = ArtLib.FootOf(Path.GetFileNameWithoutExtension(path));
                centerPivot = toks.Any(ArtLib.IsCenterToken);
                fps = 60;
                foreach (var t in toks) if (t.ToLowerInvariant().EndsWith("fps") && int.TryParse(t.Substring(0, t.Length - 3), out var v)) fps = Mathf.Clamp(v, 1, 240);
                if (f.sheet) { readOnly = true; }
                try { LoadDoc(Psd.Read(File.ReadAllBytes(path))); }
                catch (Exception e) { Say("열기 실패: " + e.Message); NewDoc(); }
                Say(readOnly ? "시트식(칸 크기) 파일은 보기만 해요 — 고치려면 포토샵에서." : $"{Path.GetFileName(path)} 열림 — 프레임 {frames.Count} · 레이어 {rows.Count} · {W}×{H}");
            }
            else
            {
                path = Path.Combine(ArtLib.Dir, k + ".psd");
                once = k.StartsWith("hero-attack") || k == "foe-ko" || k == "hero-down" || FlowOnce(k);
                fps = 60;
                NewDoc();
                foot = SharedFoot(k);                 // 같은 캐릭터의 다른 그림과 같은 발밑 선으로 시작
                centerPivot = false;
                Say($"새 그림 {k} ({W}×{H}) — 저장하면 {Path.GetFileName(path)} 로 만들어져요.");
            }
            loop = !once;
            foot = Mathf.Clamp(foot, 0, Math.Max(0, H - 1));
            footField?.SetValueWithoutNotify(foot);
            PaintPivot();
            fi = 0; ri = rows.Count - 1;
            dirty = false;
            // 다른 그림의 텍스처는 버리고 새로(미뤄 합치기가 옛 그림을 잠깐 보여 주지 않게)
            foreach (var t in frameTex) if (t != null) TexGrave.Kill(t);
            frameTex.Clear(); stale.Clear();
            FitZoom();
            RecomposeAll();
            BuildFiles();
        }

        void NewDoc()
        {
            xf = null; poly = null; SetSel(null);
            W = Mathf.Clamp(wField.value, 4, MAX); H = Mathf.Clamp(hField.value, 4, MAX);
            rows = new List<Row> { new Row { Name = "레이어 1" } };
            frames = new List<Frame> { new Frame { Dur = 6, Cels = new List<Cel> { null } } };
        }
        byte[] Blank() => new byte[W * H * 4];
        Cel NewCel() => new Cel { Img = new TileImage(W, H) };
        Cel CelFrom(byte[] rgba) => new Cel { Img = TileImage.FromRgba(rgba, W, H) };

        // PSD → 모델
        void LoadDoc(PsdDoc d)
        {
            xf = null; poly = null; SetSel(null);
            W = d.W; H = d.H;
            var topNodes = d.Root.Kids;
            var groups = topNodes.Where(n => n.Group).ToList();
            var order = new List<string>();
            var props = new Dictionary<string, PsdNode>();
            void Merge(IEnumerable<(string path, PsdNode n)> leaves)
            {
                int last = -1;
                foreach (var (p, n) in leaves)
                {
                    int i = order.IndexOf(p);
                    if (i < 0) { order.Insert(last + 1, p); i = last + 1; props[p] = n; }
                    last = i;
                }
            }
            IEnumerable<(string, PsdNode)> LeavesRaw(PsdNode g, string prefix)
            {
                foreach (var k in g.Kids)
                {
                    string p = prefix.Length == 0 ? k.Name : prefix + "/" + k.Name;
                    if (k.Group) { foreach (var x in LeavesRaw(k, p)) yield return x; }
                    else yield return (p, k);
                }
            }
            // 한 프레임 안에 같은 이름 레이어가 여럿이면(예전 파일) 하나로 합쳐 사라지지 않게 ‘이름 (2)’ 로 나눠 읽음
            IEnumerable<(string, PsdNode)> LeavesOf(PsdNode g, string prefix)
            {
                var seen = new Dictionary<string, int>();
                foreach (var (p, n) in LeavesRaw(g, prefix))
                {
                    seen[p] = seen.TryGetValue(p, out var c) ? c + 1 : 1;
                    yield return (seen[p] == 1 ? p : $"{p} ({seen[p]})", n);
                }
            }
            if (groups.Count == 0)
            {
                // 폴더 없음 = 프레임 하나, 맨 위 레이어들이 레이어
                Merge(topNodes.Where(n => !n.Group).Select(n => (n.Name, n)));
                var fr = new Frame { Dur = 6 };
                foreach (var p in order) fr.Cels.Add(CelOf(props[p]));
                frames.Add(fr);
            }
            else
            {
                // 번호 순(읽는 쪽과 같게)
                int Num(PsdNode g) { var t = g.Name.Split(new[] { ' ', '·' }, StringSplitOptions.RemoveEmptyEntries); return t.Length > 0 && int.TryParse(t[0], out var n) ? n : int.MinValue; }
                if (groups.All(g => Num(g) != int.MinValue)) groups = groups.OrderBy(Num).ToList();
                // 레이어 순서: 맨 위 순서대로 — 폴더 밖(공통) 레이어 · 각 프레임 폴더의 레이어를 합침
                foreach (var n in topNodes)
                {
                    if (n.Group) Merge(LeavesOf(n, ""));
                    else Merge(new[] { (n.Name, n) });
                }
                var shared = new Dictionary<string, Cel>();
                foreach (var n in topNodes.Where(n => !n.Group)) if (!shared.ContainsKey(n.Name)) shared[n.Name] = CelOf(n);   // 같은 이름이 겹쳐도 열기 실패하지 않게
                foreach (var g in groups)
                {
                    var fr = new Frame { Dur = DurOf(g.Name) };
                    var mine = LeavesOf(g, "").GroupBy(x => x.Item1).ToDictionary(x => x.Key, x => x.First().Item2);
                    foreach (var p in order) fr.Cels.Add(mine.TryGetValue(p, out var lf) ? CelOf(lf) : shared.TryGetValue(p, out var sc) ? sc : null);
                    frames.Add(fr);
                }
            }
            foreach (var p in order)
            {
                var n = props[p];
                rows.Add(new Row { Name = p, Visible = n.Visible, Clip = n.Clip, Opacity = n.Opacity, Blend = n.Blend ?? "norm" });
            }
            if (rows.Count == 0) { rows.Add(new Row { Name = "레이어 1" }); foreach (var fr in frames) fr.Cels.Add(null); }
            if (frames.Count == 0) frames.Add(new Frame { Cels = rows.Select(_ => (Cel)null).ToList() });
            // 앞 프레임과 똑같은 그림 = 유지(이어 씀)
            for (int r = 0; r < rows.Count; r++)
                for (int f = 1; f < frames.Count; f++)
                {
                    var a = frames[f - 1].Cels[r]; var b = frames[f].Cels[r];
                    if (a != null && b != null && a != b && a.Img.SameAs(b.Img)) frames[f].Cels[r] = a;
                }
        }

        int DurOf(string name)
        {
            foreach (var t in name.Split(new[] { ' ', '·' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var lo = t.ToLowerInvariant();
                if (lo.EndsWith("ms") && float.TryParse(lo.Substring(0, lo.Length - 2), NumberStyles.Float, CultureInfo.InvariantCulture, out var ms)) return Mathf.Max(1, Mathf.RoundToInt(ms * fps / 1000f));
                if (lo.EndsWith("f") && !lo.EndsWith("fps") && int.TryParse(lo.Substring(0, lo.Length - 1), out var fr)) return Mathf.Max(1, fr);
            }
            return Mathf.Max(1, Mathf.RoundToInt(100f * fps / 1000f));
        }

        /// <summary>레이어 → 캔버스 크기 셀.</summary>
        Cel CelOf(PsdNode n)
        {
            var c = NewCel();
            if (n.Rgba != null && n.W > 0 && n.H > 0) c.Img.Blit(n.Rgba, n.W, n.H, n.L, n.T);
            return c;
        }

        // ───────── 저장 ─────────
        /// <summary>바뀐 게 있으면 저장(킷을 닫거나 플레이를 멈출 때).</summary>
        public void SaveIfDirty() { if (dirty && key != null && !readOnly) Save(); }
        static bool AutoSave { get => PlayerPrefs.GetInt("mori.editor.autosave", 1) == 1; set => PlayerPrefs.SetInt("mori.editor.autosave", value ? 1 : 0); }

        void TickAutoSave()
        {
            if (!dirty || key == null || readOnly) { dirtyAt = -1; return; }
            if (dirtyAt < 0) dirtyAt = Time.realtimeSinceStartup;
            if (!AutoSave || drawing || xf != null || moving || selecting || lassoDraw) { dirtyAt = Time.realtimeSinceStartup; return; }
            float now = Time.realtimeSinceStartup;
            if (now - dirtyAt < AUTOSAVE_DELAY || now - saveFailAt < 2f) return;
            Save(true);
        }

        /// <summary>파일 쓰기: 다른 곳(그림 다시 읽기 등)이 잠깐 붙잡고 있으면 잠시 뒤 다시(최대 약 1초).</summary>
        static void WriteRetry(string tmp, string target, byte[] bytes)
        {
            Exception last = null;
            for (int i = 0; i < 12; i++)
            {
                try
                {
                    File.WriteAllBytes(tmp, bytes);
                    File.Copy(tmp, target, true);
                    try { File.Delete(tmp); } catch { }
                    return;
                }
                catch (IOException e) { last = e; System.Threading.Thread.Sleep(80); }
                catch (UnauthorizedAccessException e) { last = e; System.Threading.Thread.Sleep(80); }
            }
            throw last ?? new IOException("파일을 쓸 수 없어요");
        }

        bool Save() => Save(false);

        /// <summary>저장 — 성공하면 true. 실패하면 바뀐 상태(dirty)를 그대로 두고 크게 알림.</summary>
        bool Save(bool auto)
        {
            if (key == null) return false;
            if (readOnly) { if (!auto) Say("시트식 파일은 저장하지 않아요."); return false; }
            // 붙여넣기 · 변형 중이면 먼저 확정 — 떠 있는 그림이 저장에서 빠지지 않게
            if (xf != null) CommitTransform();
            // 레이어 이름이 겹치면 다시 열 때 하나만 읽히므로 저장 전에 이름을 나눔(‘몸통’ · ‘몸통 2’)
            if (FixDupNames() > 0) RebuildTimeline();
            try
            {
                Directory.CreateDirectory(ArtLib.Dir);
                var doc = new PsdDoc { W = W, H = H };
                var used = new bool[rows.Count];
                for (int f = 0; f < frames.Count; f++)
                {
                    var g = new PsdNode { Group = true, Name = $"{f + 1:00} · {frames[f].Dur}f", Parent = doc.Root };
                    for (int r = 0; r < rows.Count; r++)
                    {
                        var c = frames[f].Cels[r];
                        if (c == null) continue;
                        used[r] = true;
                        AddLeaf(g, rows[r], c.Img);
                    }
                    doc.Root.Kids.Add(g);
                }
                // 어느 프레임에도 그림이 없는 레이어도 이름은 남긴다(첫 프레임에 빈 레이어)
                for (int r = 0; r < rows.Count; r++) if (!used[r] && doc.Root.Kids.Count > 0) AddLeaf(doc.Root.Kids[0], rows[r], null);
                var bytes = Psd.Write(doc);
                var keep = File.Exists(path)
                    ? ArtLib.Tokens(Path.GetFileNameWithoutExtension(path)).Skip(1).Where(t => { var lo = t.ToLowerInvariant(); return lo != "once" && t != "1회" && !lo.EndsWith("fps") && !lo.EndsWith("ms") && !ArtLib.IsFootToken(t) && !ArtLib.IsCenterToken(t); }).ToList()
                    : new List<string>();
                if (once) keep.Add("once");
                if (foot > 0) keep.Add("발밑" + foot);
                if (centerPivot) keep.Add("가운데");
                if (fps != 60) keep.Add(fps + "fps");
                string name = key + string.Concat(keep.Select(t => " · " + t)) + ".psd";
                string target = Path.Combine(ArtLib.Dir, name);
                string tmp = target + ".tmp";
                KitBackup.Before(target);                                 // 덮어쓰기 전 자동 백업(프로젝트 밖)
                if (!string.IsNullOrEmpty(path) && path != target) KitBackup.Before(path);
                WriteRetry(tmp, target, bytes);
                if (!string.Equals(Path.GetFullPath(target), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase) && File.Exists(path)) { try { File.Delete(path); } catch (Exception de) { Debug.LogWarning("[Mori 킷] 옛 이름 파일 지우기 실패: " + de.Message); } }
                path = target;
                // 같은 이름(동작)의 다른 파일이 남아 있으면 열 때 옛 파일을 집을 수 있음 → 백업에 남기고 치움
                int dup = 0;
                foreach (var other in ArtLib.Files().Where(x => x.key == key && !x.sheet && !string.Equals(Path.GetFullPath(x.path), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)).ToList())
                {
                    try { KitBackup.Before(other.path, true); File.Delete(other.path); dup++; }
                    catch (Exception de) { Debug.LogWarning("[Mori 킷] 겹친 파일 정리 실패: " + de.Message); }
                }
                dirty = false;
                savedAt = DateTime.Now.ToString("HH:mm");
                Say($"{(auto ? "자동 저장" : "저장")} — {name} ({DateTime.Now:HH:mm:ss})" + (dup > 0 ? $" · 같은 동작의 옛 파일 {dup}개는 백업으로 옮겼어요" : ""));
                if (!auto || dup > 0 || lastSaveFailed) BuildFiles();
                lastSaveFailed = false;
                dirtyAt = -1;
                RefreshTitle();
                return true;
            }
            catch (Exception e)
            {
                lastSaveFailed = true;
                saveFailAt = Time.realtimeSinceStartup;
                Say("⚠ 저장 실패 — 바뀐 내용은 아직 화면에 있어요(곧 다시 시도): " + e.Message);
                Debug.LogError("[Mori 킷] 그림 저장 실패: " + key + " — " + e);
                return false;
            }
        }

        /// <summary>레이어 이름의 ‘/’ = 폴더(예: 옷/상의) — 프레임 폴더 안에 폴더를 만들어 넣는다(아래 → 위 순서).</summary>
        void AddLeaf(PsdNode frameGroup, Row row, TileImage im)
        {
            var parts = row.Name.Split('/');
            var g = frameGroup;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                var sub = g.Kids.LastOrDefault();
                if (sub == null || !sub.Group || sub.Name != parts[i]) { sub = new PsdNode { Group = true, Name = parts[i], Parent = g }; g.Kids.Add(sub); }
                g = sub;
            }
            // 그려진 영역만 저장(빈 곳은 파일에 안 씀 — 큰 캔버스에서 파일이 작아짐)
            int l = 0, t = 0, r = 0, b = 0;
            byte[] px = new byte[0];
            if (im != null && im.Bounds(out l, out t, out r, out b)) { px = new byte[(r - l) * (b - t) * 4]; im.CopyTo(px, l, t, r - l, b - t); }
            else { l = t = r = b = 0; }
            g.Kids.Add(new PsdNode { Name = parts[parts.Length - 1], Visible = row.Visible, Clip = row.Clip, Opacity = row.Opacity, Blend = row.Blend, L = l, T = t, R = r, B = b, Rgba = px, Parent = g });
        }

        // ───────── 실행 취소 ─────────
        Snap Capture(Cel pxCel = null, IEnumerable<Cel> many = null) => new Snap
        {
            Rows = rows.Select(r => r.Clone()).ToList(),
            Frames = frames.Select(f => (f.Dur, f.Cels.ToList())).ToList(),
            Fi = fi, Ri = ri,
            PxCel = pxCel, Tiles = pxCel?.Img.Snapshot(),
            Many = many?.Select(c => (c, c.Img.Snapshot())).ToList(),
        };
    }
}
