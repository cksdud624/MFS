#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Kit.Core.Art;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kit.Tool
{
    //SpriteEditor의 파일: 프리셋 목록, 열기, PSD 읽기, 저장, 저장 창
    public sealed partial class SpriteEditor
    {
        #region Types
        //뒤에서 하는 자동 저장 하나. 자동 저장은 파일 만들기(Psd.Write), 백업, 쓰기를 다른 스레드에서 한다.
        //메인 스레드에서 저장하면 큰 그림(수십 MB)을 저장하는 동안 화면이 멈춰 다음 획이 끊기거나 튄다.
        //그림 픽셀은 저장을 시작할 때 복사해 두므로(AddLeaf) 그동안 계속 그려도 섞이지 않고, 그동안 바꾼 것은 다시 바뀜 상태가 되어 다음 자동 저장에 들어간다.
        //손으로 저장, 파일 바꾸기, 닫기는 뒤 저장이 끝나기를 기다린다
        private sealed class SaveJob
        {
            //저장하는 그림 이름(키)
            public string Key;
            //저장할 파일 이름
            public string Name;
            //저장할 파일 경로
            public string Target;
            //먼저 써 두는 임시 파일 경로
            public string Tmp;
            //저장 전에 열고 있던 파일 경로 (이름이 바뀌면 지운다)
            public string OldPath;
            //저장할 PSD 내용 (픽셀은 시작할 때 복사해 둔 것이다)
            public PsdDoc Doc;
        }
        #endregion

        #region Private - Preset
        /// <summary>흐름 그림 프리셋 설명(파일 목록 툴팁).</summary>
        private static string FlowTip(string k) =>
            k == "hero-air" ? "공중 몸통 — ‘오름 → 정점 → 낙하’ 순서로 그리면 세로 속도로 프레임을 골라요(시간으로 재생 안 함). 그리면 점프 · 더블 점프는 도약 모션으로만 쓰여요"
            : k == "hero-jump" ? "점프 — hero-air 를 그렸으면 땅에서 박차는 짧은 도약(1회), 안 그렸으면 예전처럼 올라가는 동안"
            : k == "hero-counter" ? "카운터 — 누른 순간의 한 번 휘두름. 그 뒤 배리어 동안은 달리기 · 공격 등 실제 행동 그림(배리어는 둘레 효과)"
            : k == "hero-counter-hit" ? "카운터 성공 — 배리어 안에서 받아쳤을 때 1회, 끝까지 재생(맞음 · 다운만 끊음)"
            : k == "hero-counter-crash" ? "카운터 크래시 — 결투자 카운터 자세를 깼을 때 1회, 끝까지 재생 · 성공보다 우선"
            : k == "hero-ult" ? "궁극기 — 궤도 폭격을 요청하는 자세(시전 7초 동안 고정 · 반복). 없으면 대기 그림"
            : k == "ally-idle" ? "동료(여주인공) 서 있기 — 반복. 플레이어처럼 발 기준 · 발밑 선 적용. 없으면 코드 사람 그림"
            : k == "ally-walk" ? "동료 걷기 — 자리가 가까울 때(속도에 맞춰 빠르기가 바뀜) · 없으면 ally-idle"
            : k == "ally-run" ? "동료 뛰기 — 엄호 자리를 멀리 옮길 때(돌아서서 뜀) · 없으면 ally-walk"
            : k == "ally-walk-back" ? "동료 뒷걸음 — 적을 보면서 적 반대쪽으로 물러날 때(없으면 ally-walk 를 거꾸로)"
            : k == "ally-fly" ? "동료 드론 비행 — 작은 드론에 매달려 날아가 자리를 다시 잡는 동안(반복). 드론까지 같이 그리면 코드 드론은 안 나옴 · 없으면 ally-jump + 코드 드론"
            : k == "ally-jump" ? "동료 공중 — 기둥을 뛰어넘거나 발판으로 올라가는 · 떨어지는 동안(없으면 걷기 · 서 있기)"
            : k == "ally-shoot" ? "동료 사격 — 기계 공격 순간 1회, 플레이어 뒤에 서서 결투자 쪽으로 엄호(없으면 ally-idle)"
            : k == "ally-shoot-strong" ? "동료 강한 사격 — 3타 · 카운터 성공 · 크래시 때 뒤에서 버티고 서서 굵은 한 방(반동으로 살짝 밀림) · 없으면 ally-shoot"
            : k == "ally-turn" ? "동료 돌아서기 — 바라보는 쪽이 바뀔 때 짧게(F2 › 동료 › 돌아서기 시간) · 없으면 바로 뒤집힘"
            : k == "ally-ult" ? "동료 궁극기 — 위성 레이저를 부르는 자세(플레이어 궁극기 위치 고정 동안 반복) · 없으면 ally-shoot"
            : k == "ally-cutin" ? "동료 컷인 — 여주인공 얼굴 · 상반신. 카운터 크래시 · 궁극기 시작 때 화면 띠 위에(없으면 글자 띠)"
            : k == "foe-dash" ? "결투자 대쉬 · 백대쉬(자연 이동) — 없으면 걷기"
            : k == "foe-jump" ? "결투자 점프 오름 — 없으면 foe-air"
            : k == "foe-turn" ? "결투자 돌아서기 — 시선이 바뀔 때 짧게(F2 › 결투자 › 시선 › 돌아서기 그림 시간) · 없으면 바로 뒤집힘"
            : k == "foe-walk-back" ? "결투자 뒷걸음 — 플레이어를 보면서 멀어질 때(없으면 foe-walk 를 거꾸로 재생)"
            : k == "hero-fall" ? "낙하 — hero-air 를 그렸으면 오래 떨어질 때만 도는 긴 낙하 루프(펄럭임 2~4프레임), 안 그렸으면 예전처럼 떨어지는 동안"
            : k == "hero-doublejump" ? "더블 점프 도약(1회) — 낙하가 시작돼도 끝까지 재생한 뒤 공중 몸통으로. 없으면 hero-jump"
            : k.EndsWith("-ready-end") ? "연결: 준비 → 대기 — 준비 루프가 끝나면 대기(-idle)로 자연스럽게 넘어가는 동작(1회, 입력 오면 즉시 끊김). 연결 표의 ‘-ready > -idle’ 줄로 준비별 그림도 지정 가능"
            : k.StartsWith("hero-ready-attack") ? "공격 마무리 — 휘두른 뒤 무기를 거두는 여운(길이 제한 없음). 다음 공격 · 이동을 누르면 즉시 끊김. 타별(-attack1 ~ 3)이 없으면 hero-ready-attack → hero-ready"
            : k.EndsWith("-ready") ? "준비 — 행동이 끝나고 입력이 없을 때 정한 시간 동안 루프(F2 › 캐릭터 흐름 › 준비 시간), 그 뒤 -ready-end 로 대기에. 입력 오면 즉시 끊김. -ready-attack 처럼 이전 행동별로도 그릴 수 있어요"
            : k.EndsWith("-idle-long") ? "긴 대기 — 대기가 오래가면 한 번 재생(-idle-long2 … 로 여러 개)"
            : k.EndsWith("-land") ? "연결: 착지(공중 → 땅)"
            : k.EndsWith("-stop") ? "연결: 멈춤(이동 → 대기)"
            : k.EndsWith("-start") ? "연결: 출발(대기 → 이동)" : null;

        private static List<string> LoadCustom()
        {
            try
            {
                if (File.Exists(CustomPath))
                    return File.ReadAllLines(CustomPath).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("#")).Distinct().ToList();
            }
            catch (Exception e) { Debug.LogWarning("[킷] 자유 프리셋 읽기 실패: " + e.Message); }
            return new List<string>();
        }

        private static void SaveCustom(List<string> list)
        {
            try { Directory.CreateDirectory(ArtLib.Dir); KitBackup.Before(CustomPath); File.WriteAllLines(CustomPath, new[] { "# 작업실 자유 프리셋(한 줄에 하나)" }.Concat(list)); }
            catch (Exception e) { Debug.LogWarning("[킷] 자유 프리셋 저장 실패: " + e.Message); }
        }

        /// <summary>적은 이름을 파일 이름으로 쓸 수 있게 다듬는다(소문자, 띄어쓰기와 점은 -, 파일 이름에 못 쓰는 글자는 뺀다).</summary>
        private static string CleanCustom(string raw)
        {
            string n = (raw ?? "").Trim().ToLowerInvariant();
            n = System.Text.RegularExpressions.Regex.Replace(n, @"[\s·.]+", "-");
            foreach (var c in Path.GetInvalidFileNameChars()) n = n.Replace(c.ToString(), "");
            return n.Trim('-');
        }

        /// <summary>지금 연 그림을 자유 프리셋(내 동작) 목록에서 뺀다. 그린 파일은 지우지 않는다.</summary>
        private void RemoveCustom()
        {
            var list = LoadCustom();
            if (_key == null || !list.Remove(_key)) { Say("지금 연 그림은 자유 프리셋이 아니에요 — 목록에서 뺄 프리셋을 먼저 열어 주세요."); return; }
            SaveCustom(list);
            BuildFiles();
            Say($"{_key} 를 자유 프리셋 목록에서 뺐어요(저장된 파일은 그대로 — 파일이 있으면 목록에 계속 보여요).");
        }
        #endregion

        #region Private - Open
        private void OpenKey(string k)
        {
            if (string.IsNullOrEmpty(k)) return;
            if (_transform != null) CommitTransform();               //떠 있는 붙여넣기 · 변형은 확정하고(다른 그림으로 넘어가며 사라지지 않게)
            if (_dirty && !Save())
            {
                //저장이 안 됐으면 넘어가지 않음 — 넘어가면 바꾼 내용이 사라짐
                _keyField.SetValueWithoutNotify(_key);
                Dialog.Info("저장 실패", $"‘{_key}’ 를 저장하지 못해서 다른 그림으로 넘어가지 않았어요.\n바꾼 내용은 그대로 있어요. 잠시 뒤 다시 눌러 주세요(다른 프로그램이 파일을 열고 있으면 닫아 주세요).");
                return;
            }
            _transform = null; _moving = false;
            ArtLib.ClearLive(_key);
            _key = k; _keyField.value = k;
            PushRecent(k);
            _readOnly = false; _play = false;
            _undo.Clear(); _redo.Clear();
            _rows = new List<Row>(); _frames = new List<Frame>();
            //압축 패턴 그림을 처음 열면 지금 게임 그림을 ¼ 크기로 첫 컷에 넣은 시작 파일을 만든다
            if (BossArtExport.IsSweepKey(k) && !ArtLib.Files().Any(x => x.key == k)) Say(BossArtExport.EnsureStarter(k));
            //같은 동작 파일이 여러 개면(예전 위치에서 옮겨 온 것 등) 가장 최근에 저장된 것
            var f = ArtLib.Files().Where(x => x.key == k).OrderByDescending(x => { try { return File.GetLastWriteTimeUtc(x.path); } catch { return DateTime.MinValue; } }).FirstOrDefault();
            if (f.path != null)
            {
                _path = f.path;
                var toks = ArtLib.Tokens(Path.GetFileNameWithoutExtension(_path));
                _once = toks.Any(t => t.ToLowerInvariant() == "once" || t == "1회");
                _foot = ArtLib.FootOf(Path.GetFileNameWithoutExtension(_path));
                _centerPivot = toks.Any(ArtLib.IsCenterToken);
                _fps = 60;
                foreach (var t in toks) if (t.ToLowerInvariant().EndsWith("fps") && int.TryParse(t.Substring(0, t.Length - 3), out var v)) _fps = Mathf.Clamp(v, 1, 240);
                if (f.sheet) { _readOnly = true; }
                try { LoadDoc(Psd.Read(File.ReadAllBytes(_path))); }
                catch (Exception e) { Say("열기 실패: " + e.Message); NewDoc(); }
                Say(_readOnly ? "시트식(칸 크기) 파일은 보기만 해요 — 고치려면 포토샵에서." : $"{Path.GetFileName(_path)} 열림 — 프레임 {_frames.Count} · 레이어 {_rows.Count} · {_canvasW}×{_canvasH}");
            }
            else
            {
                _path = Path.Combine(ArtLib.Dir, k + ".psd");
                _once = k.StartsWith("hero-attack") || k == "foe-ko" || k == "hero-down" || FlowOnce(k);
                _fps = 60;
                //화면 연출은 늘 110F 캔버스(16:9 화면 1920×1080 + 둘레 10%)로 시작한다
                if (IsCutKey(k)) { _wField.SetValueWithoutNotify(CutW); _hField.SetValueWithoutNotify(CutH); _fps = CutFps; }
                NewDoc();
                _foot = SharedFoot(k);                 //같은 캐릭터의 다른 그림과 같은 발밑 선으로 시작
                _centerPivot = false;
                Say($"새 그림 {k} ({_canvasW}×{_canvasH}) — 저장하면 {Path.GetFileName(_path)} 로 만들어져요.");
            }
            _loop = !_once;
            //화면 연출은 화면 가운데 기준이고 발밑 선이 없다
            if (IsCutKey(k)) { _centerPivot = true; _foot = 0; }
            _foot = Mathf.Clamp(_foot, 0, Math.Max(0, _canvasH - 1));
            _footField?.SetValueWithoutNotify(_foot);
            PaintPivot();
            _frameIndex = 0; _rowIndex = _rows.Count - 1;
            _dirty = false;
            //다른 그림의 텍스처는 버리고 새로(미뤄 합치기가 옛 그림을 잠깐 보여 주지 않게)
            foreach (var t in _frameTex) if (t != null) TexGrave.Kill(t);
            _frameTex.Clear(); _stale.Clear();
            FitZoom();
            RecomposeAll();
            BuildFiles();
        }

        private void NewDoc()
        {
            _transform = null; _poly = null; SetSel(null);
            _canvasW = Mathf.Clamp(_wField.value, 4, CanvasMax); _canvasH = Mathf.Clamp(_hField.value, 4, CanvasMax);
            _rows = new List<Row> { new Row { Name = "레이어 1" } };
            _frames = new List<Frame> { new Frame { Dur = 6, Cels = new List<Cel> { null } } };
        }

        //PSD → 모델
        private void LoadDoc(PsdDoc d)
        {
            _transform = null; _poly = null; SetSel(null);
            _canvasW = d.W; _canvasH = d.H;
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
            //한 프레임 안에 같은 이름 레이어가 여럿이면(예전 파일) 하나로 합쳐 사라지지 않게 ‘이름 (2)’ 로 나눠 읽음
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
                //폴더 없음 = 프레임 하나, 맨 위 레이어들이 레이어
                Merge(topNodes.Where(n => !n.Group).Select(n => (n.Name, n)));
                var fr = new Frame { Dur = 6 };
                foreach (var p in order) fr.Cels.Add(CelOf(props[p]));
                _frames.Add(fr);
            }
            else
            {
                //번호 순(읽는 쪽과 같게)
                int Num(PsdNode g) { var t = g.Name.Split(new[] { ' ', '·' }, StringSplitOptions.RemoveEmptyEntries); return t.Length > 0 && int.TryParse(t[0], out var n) ? n : int.MinValue; }
                if (groups.All(g => Num(g) != int.MinValue)) groups = groups.OrderBy(Num).ToList();
                //레이어 순서: 맨 위 순서대로 — 폴더 밖(공통) 레이어 · 각 프레임 폴더의 레이어를 합침
                foreach (var n in topNodes)
                {
                    if (n.Group) Merge(LeavesOf(n, ""));
                    else Merge(new[] { (n.Name, n) });
                }
                var shared = new Dictionary<string, Cel>();
                foreach (var n in topNodes.Where(n => !n.Group)) if (!shared.ContainsKey(n.Name)) shared[n.Name] = CelOf(n);   //같은 이름이 겹쳐도 열기 실패하지 않게
                foreach (var g in groups)
                {
                    var fr = new Frame { Dur = DurOf(g.Name) };
                    var mine = LeavesOf(g, "").GroupBy(x => x.Item1).ToDictionary(x => x.Key, x => x.First().Item2);
                    foreach (var p in order) fr.Cels.Add(mine.TryGetValue(p, out var lf) ? CelOf(lf) : shared.TryGetValue(p, out var sc) ? sc : null);
                    _frames.Add(fr);
                }
            }
            foreach (var p in order)
            {
                var n = props[p];
                _rows.Add(new Row { Name = p, Visible = n.Visible, Clip = n.Clip, Opacity = n.Opacity, Blend = n.Blend ?? "norm" });
            }
            if (_rows.Count == 0) { _rows.Add(new Row { Name = "레이어 1" }); foreach (var fr in _frames) fr.Cels.Add(null); }
            if (_frames.Count == 0) _frames.Add(new Frame { Cels = _rows.Select(_ => (Cel)null).ToList() });
            //앞 프레임과 똑같은 그림 = 유지(이어 씀)
            for (int r = 0; r < _rows.Count; r++)
                for (int f = 1; f < _frames.Count; f++)
                {
                    var a = _frames[f - 1].Cels[r]; var b = _frames[f].Cels[r];
                    if (a != null && b != null && a != b && a.Img.SameAs(b.Img)) _frames[f].Cels[r] = a;
                }
        }

        private int DurOf(string name)
        {
            foreach (var t in name.Split(new[] { ' ', '·' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var lo = t.ToLowerInvariant();
                if (lo.EndsWith("ms") && float.TryParse(lo.Substring(0, lo.Length - 2), NumberStyles.Float, CultureInfo.InvariantCulture, out var ms)) return Mathf.Max(1, Mathf.RoundToInt(ms * _fps / 1000f));
                if (lo.EndsWith("f") && !lo.EndsWith("fps") && int.TryParse(lo.Substring(0, lo.Length - 1), out var fr)) return Mathf.Max(1, fr);
            }
            return Mathf.Max(1, Mathf.RoundToInt(100f * _fps / 1000f));
        }

        /// <summary>레이어 → 캔버스 크기 셀.</summary>
        private Cel CelOf(PsdNode n)
        {
            var c = NewCel();
            if (n.Rgba != null && n.W > 0 && n.H > 0) c.Img.Blit(n.Rgba, n.W, n.H, n.L, n.T);
            return c;
        }
        #endregion

        #region Private - Save
        private void TickAutoSave()
        {
            //뒤에서 저장하는 중이면 끝난 뒤에 다시 본다
            if (_saveTask != null) return;
            if (!_dirty || _key == null || _readOnly) { _dirtyAt = -1; return; }
            if (_dirtyAt < 0) _dirtyAt = Time.realtimeSinceStartup;
            if (!AutoSave || _drawing || _transform != null || _moving || _selecting || _lassoDraw) { _dirtyAt = Time.realtimeSinceStartup; return; }
            float now = Time.realtimeSinceStartup;
            if (now - _dirtyAt < AutosaveDelay || now - _saveFailAt < 2f) return;
            Save(true);
        }

        /// <summary>파일 쓰기: 다른 곳(그림 다시 읽기 등)이 잠깐 붙잡고 있으면 잠시 뒤 다시(최대 약 1초).</summary>
        private static void WriteRetry(string tmp, string target, byte[] bytes)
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

        private bool Save() => Save(false);

        /// <summary>뒤에서 저장하는 중이면 끝날 때까지 기다리고 마무리한다.</summary>
        private void WaitSave()
        {
            if (_saveTask == null) return;
            try { _saveTask.Wait(); } catch { }
            PollSave();
        }

        /// <summary>뒤 저장이 끝났으면 마무리한다. 매 프레임 부른다.</summary>
        private void PollSave()
        {
            if (_saveTask == null || !_saveTask.IsCompleted) return;
            Exception error;
            try { error = _saveTask.Result; } catch (Exception e) { error = e; }
            var job = _saveJob;
            _saveTask = null;
            _saveJob = null;
            if (job == null) return;
            bool current = job.Key == _key;
            if (error == null) { AfterWrite(job.Key, job.OldPath, job.Name, job.Target, true, current); return; }
            if (current) _dirty = true;
            _lastSaveFailed = true;
            _saveFailAt = Time.realtimeSinceStartup;
            Say("⚠ 자동 저장 실패 — 바뀐 내용은 아직 화면에 있어요(곧 다시 시도): " + error.Message);
            Debug.LogError($"Kit autosave failed: {job.Key}\n{error}");
            RefreshTitle();
        }

        /// <summary>파일을 다 쓴 뒤에 이름이 바뀐 옛 파일과 겹친 파일을 정리하고 저장 표시를 고친다. current는 아직 그 그림을 열고 있는지다.</summary>
        private void AfterWrite(string saveKey, string oldPath, string name, string target, bool auto, bool current)
        {
            if (!string.IsNullOrEmpty(oldPath) && !string.Equals(Path.GetFullPath(target), Path.GetFullPath(oldPath), StringComparison.OrdinalIgnoreCase) && File.Exists(oldPath)) { try { File.Delete(oldPath); } catch (Exception de) { Debug.LogWarning("[킷] 옛 이름 파일 지우기 실패: " + de.Message); } }
            if (current) _path = target;
            //같은 이름(동작)의 다른 파일이 남아 있으면 열 때 옛 파일을 집을 수 있으므로 백업에 남기고 치운다
            int dup = 0;
            foreach (var other in ArtLib.Files().Where(x => x.key == saveKey && !x.sheet && !string.Equals(Path.GetFullPath(x.path), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)).ToList())
            {
                try { KitBackup.Before(other.path, true); File.Delete(other.path); dup++; }
                catch (Exception de) { Debug.LogWarning("[킷] 겹친 파일 정리 실패: " + de.Message); }
            }
            if (current)
            {
                if (!auto) _dirty = false;
                _savedAt = DateTime.Now.ToString("HH:mm");
            }
            Say($"{(auto ? "자동 저장" : "저장")} — {name} ({DateTime.Now:HH:mm:ss})" + (dup > 0 ? $" · 같은 동작의 옛 파일 {dup}개는 백업으로 옮겼어요" : ""));
            if (!auto || dup > 0 || _lastSaveFailed) BuildFiles();
            _lastSaveFailed = false;
            if (current && !_dirty) _dirtyAt = -1;
            RefreshTitle();
        }

        /// <summary>저장 — 성공하면 true. 실패하면 바뀐 상태(dirty)를 그대로 두고 크게 알림.</summary>
        private bool Save(bool auto)
        {
            if (_key == null) return false;
            //뒤 저장이 남아 있으면 먼저 끝낸다
            WaitSave();
            if (_readOnly) { if (!auto) Say("시트식 파일은 저장하지 않아요."); return false; }
            //붙여넣기 · 변형 중이면 먼저 확정 — 떠 있는 그림이 저장에서 빠지지 않게
            if (_transform != null) CommitTransform();
            //레이어 이름이 겹치면 다시 열 때 하나만 읽히므로 저장 전에 이름을 나눔(‘몸통’ · ‘몸통 2’)
            if (FixDupNames() > 0) RebuildTimeline();
            try
            {
                Directory.CreateDirectory(ArtLib.Dir);
                var doc = new PsdDoc { W = _canvasW, H = _canvasH };
                var used = new bool[_rows.Count];
                for (int f = 0; f < _frames.Count; f++)
                {
                    var g = new PsdNode { Group = true, Name = $"{f + 1:00} · {_frames[f].Dur}f", Parent = doc.Root };
                    for (int r = 0; r < _rows.Count; r++)
                    {
                        var c = _frames[f].Cels[r];
                        if (c == null) continue;
                        used[r] = true;
                        AddLeaf(g, _rows[r], c.Img);
                    }
                    doc.Root.Kids.Add(g);
                }
                //어느 프레임에도 그림이 없는 레이어도 이름은 남긴다(첫 프레임에 빈 레이어)
                for (int r = 0; r < _rows.Count; r++) if (!used[r] && doc.Root.Kids.Count > 0) AddLeaf(doc.Root.Kids[0], _rows[r], null);
                var keep = File.Exists(_path)
                    ? ArtLib.Tokens(Path.GetFileNameWithoutExtension(_path)).Skip(1).Where(t => { var lo = t.ToLowerInvariant(); return lo != "once" && t != "1회" && !lo.EndsWith("fps") && !lo.EndsWith("ms") && !ArtLib.IsFootToken(t) && !ArtLib.IsCenterToken(t); }).ToList()
                    : new List<string>();
                if (_once) keep.Add("once");
                if (_foot > 0) keep.Add("발밑" + _foot);
                if (_centerPivot) keep.Add("가운데");
                if (_fps != 60) keep.Add(_fps + "fps");
                string name = _key + string.Concat(keep.Select(t => " · " + t)) + ".psd";
                string target = Path.Combine(ArtLib.Dir, name);
                string tmp = target + ".tmp";
                string oldPath = _path;
                if (auto)
                {
                    //자동 저장은 파일 만들기, 백업, 쓰기를 뒤에서 한다. 메인 스레드에서만 읽을 수 있는 설정은 미리 읽어 둔다
                    _ = KitBackup.Dir; _ = KitBackup.Keep; _ = KitPaths.Root;
                    var job = new SaveJob { Key = _key, Name = name, Target = target, Tmp = tmp, OldPath = oldPath, Doc = doc };
                    _saveJob = job;
                    _saveTask = System.Threading.Tasks.Task.Run(() =>
                    {
                        try
                        {
                            var written = Psd.Write(job.Doc);
                            //덮어쓰기 전 자동 백업(프로젝트 밖)
                            KitBackup.Before(job.Target);
                            if (!string.IsNullOrEmpty(job.OldPath) && job.OldPath != job.Target) KitBackup.Before(job.OldPath);
                            WriteRetry(job.Tmp, job.Target, written);
                            return (Exception)null;
                        }
                        catch (Exception we) { return we; }
                    });
                    _dirty = false;
                    _dirtyAt = -1;
                    return true;
                }
                var bytes = Psd.Write(doc);
                KitBackup.Before(target);                                 //덮어쓰기 전 자동 백업(프로젝트 밖)
                if (!string.IsNullOrEmpty(_path) && _path != target) KitBackup.Before(_path);
                WriteRetry(tmp, target, bytes);
                _dirty = false;
                AfterWrite(_key, oldPath, name, target, false, true);
                return true;
            }
            catch (Exception e)
            {
                _lastSaveFailed = true;
                _saveFailAt = Time.realtimeSinceStartup;
                Say("⚠ 저장 실패 — 바뀐 내용은 아직 화면에 있어요(곧 다시 시도): " + e.Message);
                Debug.LogError("[킷] 그림 저장 실패: " + _key + " — " + e);
                return false;
            }
        }

        /// <summary>레이어 이름의 ‘/’ = 폴더(예: 옷/상의) — 프레임 폴더 안에 폴더를 만들어 넣는다(아래 → 위 순서).</summary>
        private void AddLeaf(PsdNode frameGroup, Row row, TileImage im)
        {
            var parts = row.Name.Split('/');
            var g = frameGroup;
            for (int i = 0; i < parts.Length - 1; i++)
            {
                var sub = g.Kids.LastOrDefault();
                if (sub == null || !sub.Group || sub.Name != parts[i]) { sub = new PsdNode { Group = true, Name = parts[i], Parent = g }; g.Kids.Add(sub); }
                g = sub;
            }
            //그려진 영역만 저장(빈 곳은 파일에 안 씀 — 큰 캔버스에서 파일이 작아짐)
            int l = 0, t = 0, r = 0, b = 0;
            byte[] px = new byte[0];
            if (im != null && im.Bounds(out l, out t, out r, out b)) { px = new byte[(r - l) * (b - t) * 4]; im.CopyTo(px, l, t, r - l, b - t); }
            else { l = t = r = b = 0; }
            g.Kids.Add(new PsdNode { Name = parts[parts.Length - 1], Visible = row.Visible, Clip = row.Clip, Opacity = row.Opacity, Blend = row.Blend, L = l, T = t, R = r, B = b, Rgba = px, Parent = g });
        }
        #endregion

        #region Private - Save Dialog
        private void BuildSaveDialog()
        {
            _saveDlg = El(Root, "ae-dlg");
            _saveDlg.style.display = DisplayStyle.None;
            var card = El(_saveDlg, "ae-dlg-card");
            _saveTitle = Lbl(card, "", "ae-dlg-t");
            Lbl(card, "작업 원본(PSD)을 저장해요 — 레이어 · 프레임이 그대로 남고, 미리보기 · 게임 화면이 이 파일을 읽어요. 캔버스 한 장에 프레임마다 폴더 하나가 겹쳐 쌓여요(포토샵 · 클립 스튜디오에서 폴더를 켜고 끄며 넘겨 보기).", "ae-help-l");
            _savePrev = El(card, "ae-dlg-prev");
            _savePrev.style.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100));
            _saveInfo = Lbl(card, "", "ae-dlg-info");
            _saveTree = Lbl(card, "", "ae-dlg-tree");
            _savePathLabel = Lbl(card, "", "ae-help-l");
            var r = El(card, "ae-wrap");
            Btn(r, "저장", () => { Save(); RefreshSaveDlg(); }, "지금 그림을 원본 PSD 로 저장(덮기 전 자동 백업)", "ae-btn--main");
            Button asb = null;
            asb = Btn(r, AutoSave ? "자동 저장 켬" : "자동 저장 끔", () => { AutoSave = !AutoSave; asb.text = AutoSave ? "자동 저장 켬" : "자동 저장 끔"; Say(AutoSave ? "자동 저장 켬 — 손을 떼고 잠깐 뒤 저장해요." : "자동 저장 끔 — Ctrl+S 나 저장 버튼으로 저장해요."); }, "바꾼 뒤 손을 떼면 1초쯤 뒤 자동으로 저장(그리는 중 · 변형 중엔 기다림)");
            Btn(r, "저장 폴더 열기", OpenSaveFolder, "저장된 PSD 가 있는 폴더 열기(지금 파일을 골라 둠) — 포토샵 · 클립 스튜디오에서 열 때");
            Btn(r, "닫기 (Esc)", CloseSaveDlg, "저장 창 닫기");
        }

        private void OpenSaveDlg()
        {
            if (_key == null) { Say("열린 그림이 없어요."); return; }
            if (_readOnly) { Say("시트식 파일은 저장하지 않아요."); return; }
            Flush();
            _saveMs = 0;
            _saveDlg.style.display = DisplayStyle.Flex;
            _saveDlg.BringToFront();
            RefreshSaveDlg();
        }

        private void CloseSaveDlg() { if (_saveDlg != null) _saveDlg.style.display = DisplayStyle.None; }

        private void RefreshSaveDlg()
        {
            if (!SaveOpen) return;
            _saveTitle.text = $"저장 — {_key}{(_dirty ? "  · 저장 안 됨" : "  · 저장됨")}";
            float k = Mathf.Min(300f / Mathf.Max(1, _canvasW), 220f / Mathf.Max(1, _canvasH), 8f);
            _savePrev.style.width = _canvasW * k; _savePrev.style.height = _canvasH * k;
            int nLayers = _rows.Count;
            _saveInfo.text = $"캔버스 {_canvasW}×{_canvasH} · 프레임 {_frames.Count}개 = 폴더 {_frames.Count}개 · 레이어 {nLayers}개 · {_fps}fps{(_once ? " · 한 번만 재생" : " · 반복")}";
            //구성: 폴더(프레임) 마다 그림이 있는 레이어 이름 — 길면 앞쪽만
            var sb = new System.Text.StringBuilder();
            int show = Math.Min(_frames.Count, 6);
            for (int f = 0; f < show; f++)
            {
                var names = new List<string>();
                for (int r = 0; r < _rows.Count; r++)
                {
                    var c = r < _frames[f].Cels.Count ? _frames[f].Cels[r] : null;
                    if (c != null && c.Img != null && !c.Img.Empty) names.Add(_rows[r].Name);
                }
                sb.Append($"▸ 폴더 {f + 1:00} · {_frames[f].Dur}f — {(names.Count == 0 ? "(비어 있음)" : string.Join(", ", names.Take(6)) + (names.Count > 6 ? $" 외 {names.Count - 6}개" : ""))}");
                if (f < show - 1) sb.Append('\n');
            }
            if (_frames.Count > show) sb.Append($"\n… 폴더 {_frames.Count - show}개 더");
            _saveTree.text = sb.ToString();
            string file = _path != null ? Path.GetFileName(_path) : _key + ".psd";
            _savePathLabel.text = "저장 위치: " + Path.Combine(ArtLib.Dir, file);
        }

        /// <summary>저장 창 미리보기: 프레임을 실제 길이대로 재생.</summary>
        private void SaveDlgTick(float dt)
        {
            if (_frames.Count == 0 || _frameTex.Count == 0) return;
            _saveMs += dt * 1000f;
            float total = 0;
            for (int i = 0; i < _frames.Count; i++) total += MsOf(i);
            float t = total > 0 ? Mathf.Repeat(_saveMs, total) : 0;
            int idx = 0;
            for (int i = 0; i < _frames.Count; i++) { if (t < MsOf(i)) { idx = i; break; } t -= MsOf(i); idx = i; }
            if (idx < _frameTex.Count && _frameTex[idx] != null) _savePrev.style.backgroundImage = new StyleBackground(_frameTex[idx]);
        }

        private void OpenSaveFolder()
        {
            string dir = ArtLib.Dir;
            try { Directory.CreateDirectory(dir); } catch { }
            string file = _path != null && File.Exists(_path) ? _path : null;
            try
            {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
                System.Diagnostics.Process.Start("explorer.exe", file != null ? "/select,\"" + file.Replace('/', '\\') + "\"" : "\"" + dir.Replace('/', '\\') + "\"");
                Say("저장 폴더를 열었어요" + (file != null ? $" — {Path.GetFileName(file)} 선택됨" : ""));
                return;
#elif UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
                System.Diagnostics.Process.Start("open", file != null ? "-R \"" + file + "\"" : "\"" + dir + "\"");
                Say("저장 폴더를 열었어요");
                return;
#endif
            }
            catch { }
            Application.OpenURL("file:///" + dir.Replace('\\', '/'));
            Say("저장 폴더: " + dir);
        }

        /// <summary>탐색기 · Finder 로 폴더 열기(file 이 있으면 그 파일을 골라 둠).</summary>
        private void RevealPath(string dir, string file)
        {
            try { Directory.CreateDirectory(dir); } catch { }
            if (file != null && !File.Exists(file)) file = null;
            try
            {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
                System.Diagnostics.Process.Start("explorer.exe", file != null ? "/select,\"" + file.Replace('/', '\\') + "\"" : "\"" + dir.Replace('/', '\\') + "\"");
                return;
#elif UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
                System.Diagnostics.Process.Start("open", file != null ? "-R \"" + file + "\"" : "\"" + dir + "\"");
                return;
#endif
            }
            catch { }
            Application.OpenURL("file:///" + dir.Replace('\\', '/'));
        }
        #endregion
    }
}
#endif
