#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Kit.Tool
{
    /// <summary>
    /// 킷 데이터 폴더 = Assets/.Kit (폴더 이름이 .으로 시작해서 Unity 가 에셋으로 가져오지 않고, 게임 빌드에도 들어가지 않는다).
    ///  · 그림(PSD) · 연출 카드 · 연결 표 · 후처리 설정 · 팔레트 = .Kit/Fight
    ///  · 도트 편집기의 시트 내보내기 · 단축키 = .Kit 바로 아래
    /// 킷 코드(Assets/Scripts/Kit)는 에디터에서만 컴파일되고, 킷이 만든 데이터는 이 폴더에만 둔다. 백업은 프로젝트 밖에 따로 남는다(KitBackup).
    /// </summary>
    public static class KitPaths
    {
        #region Fields
        //한 번 정한 데이터 폴더 경로. null이면 Root를 처음 읽을 때 폴더를 만든다
        private static string _root;

        public static string Root
        {
            get
            {
                if (_root != null) return _root;
                _root = Path.Combine(Application.dataPath, ".Kit");
                try { Directory.CreateDirectory(_root); } catch { }
                return _root;
            }
        }

        public static string Data => Root;
        public static string Art => Path.Combine(Root, "Fight");
        #endregion

        #region Init
        //Play를 시작할 때 메인 스레드에서 미리 경로를 정해 둔다. 그림을 읽는 스레드가 Application.dataPath 를 부르지 않게 한다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Init() { _root = null; _ = Root; }
        #endregion

        #region Public
        /// <summary>
        /// 폴더를 통째로 복사하고 복사한 파일 수를 돌려준다. .meta 파일과 .으로 시작하는 폴더는 건너뛴다.
        /// overwrite가 꺼져 있으면 이미 있는 파일은 건드리지 않는다.
        /// </summary>
        public static int CopyTree(string src, string dst, bool overwrite = false)
        {
            if (!Directory.Exists(src)) return 0;
            int n = 0;
            Directory.CreateDirectory(dst);
            foreach (var f in Directory.GetFiles(src))
            {
                if (f.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                string to = Path.Combine(dst, Path.GetFileName(f));
                if (!overwrite && File.Exists(to)) continue;
                File.Copy(f, to, true);
                n++;
            }
            foreach (var d in Directory.GetDirectories(src))
            {
                string name = Path.GetFileName(d);
                if (name.StartsWith(".")) continue;
                n += CopyTree(d, Path.Combine(dst, name), overwrite);
            }
            return n;
        }
        #endregion

    }

    /// <summary>
    /// 자동 백업(프로젝트 밖): 파일을 덮어쓰기 직전에 그 파일을 백업 폴더에 날짜 · 시간을 붙여 남긴다(파일마다 최근 N개).
    /// 기본 위치는 문서/KitBackup/&lt;프로젝트 이름&gt; 이다. 위치와 개수는 에디터 설정(EditorPrefs)에 저장해서 킷 데이터가 사라져도 남는다.
    /// OneDrive · 구글 드라이브 같은 동기화 폴더로 바꾸면 PC 가 망가져도 남는다.
    /// </summary>
    public static class KitBackup
    {
        #region Fields
        //백업 폴더 위치를 저장하는 EditorPrefs 키
        private const string PrefDir = "Kit.BackupDir";
        //파일마다 남길 개수를 저장하는 EditorPrefs 키
        private const string PrefKeep = "Kit.BackupKeep";
        //파일마다 남길 개수의 기본값과 범위
        private const int KeepDefault = 10;
        private const int KeepMin = 1;
        private const int KeepMax = 100;
        //마지막 백업 뒤 이 시간(분) 안에는 새 백업을 남기지 않는다. 자주 저장되는 파일이 백업을 금방 밀어내지 않게 한다
        private const double QuietMinutes = 3;
        //전체 백업을 남기는 개수
        private const int FullBackupKeep = 5;

        //지금 쓰는 백업 폴더. null이면 아직 설정을 읽지 않은 것이다
        private static string _dir;
        //파일마다 남길 개수. 음수면 아직 설정을 읽지 않은 것이다
        private static int _keep = -1;

        public static string Project => new DirectoryInfo(Application.dataPath).Parent?.Name ?? "Project";
        public static string DefaultDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "KitBackup", Project);

        /// <summary>백업 폴더. 비우면 기본 위치로 돌아간다.</summary>
        public static string Dir
        {
            get
            {
                if (_dir == null)
                {
                    _dir = EditorPrefs.GetString(PrefDir, "");
                    if (string.IsNullOrEmpty(_dir)) _dir = DefaultDir;
                }
                return _dir;
            }
            set
            {
                _dir = string.IsNullOrEmpty(value) ? DefaultDir : value;
                EditorPrefs.SetString(PrefDir, _dir == DefaultDir ? "" : _dir);
            }
        }

        /// <summary>파일마다 남길 개수(1 ~ 100, 기본 10).</summary>
        public static int Keep
        {
            get { if (_keep < 0) _keep = Mathf.Clamp(EditorPrefs.GetInt(PrefKeep, KeepDefault), KeepMin, KeepMax); return _keep; }
            set { _keep = Mathf.Clamp(value, KeepMin, KeepMax); EditorPrefs.SetInt(PrefKeep, _keep); }
        }
        #endregion

        #region Public
        /// <summary>
        /// 덮어쓰기 · 지우기 직전에 부른다. 지금 파일을 백업에 남긴다. 실패해도 저장은 막지 않는다.
        ///  · 마지막 백업과 내용이 같으면 건너뛴다
        ///  · 자주 저장되는 파일(연출 카드 · 튜닝 · 설정 — 바꿀 때마다 저장)이 백업을 금방 밀어내지 않게, 마지막 백업이 3분 안이면 건너뛴다
        ///  · force = 되돌릴 수 없는 작업 직전(캔버스 크기 등)에는 언제나 남긴다
        /// </summary>
        public static void Before(string path, bool force = false)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
                string rel = RelativePath(path);
                string bdir = Path.Combine(Dir, Path.GetDirectoryName(rel) ?? "");
                Directory.CreateDirectory(bdir);
                string name = Path.GetFileNameWithoutExtension(rel), ext = Path.GetExtension(rel);
                var olds = Directory.GetFiles(bdir, name + "__*" + ext).OrderBy(x => x, StringComparer.Ordinal).ToList();
                if (olds.Count > 0)
                {
                    string last = olds[olds.Count - 1];
                    if (!force && (DateTime.Now - File.GetCreationTime(last)).TotalMinutes < QuietMinutes) return;
                    if (SameContent(last, path)) return;
                }
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                string dst = Path.Combine(bdir, $"{name}__{stamp}{ext}");
                for (int i = 2; File.Exists(dst); i++) dst = Path.Combine(bdir, $"{name}__{stamp}-{i}{ext}");
                File.Copy(path, dst, false);
                olds.Add(dst);
                while (olds.Count > Keep) { try { File.Delete(olds[0]); } catch { } olds.RemoveAt(0); }
            }
            catch (Exception e) { Debug.LogWarning("[킷] 백업 실패(저장은 계속): " + e.Message); }
        }

        /// <summary>킷 데이터 전체를 한 번에 백업한다(백업/_전체/날짜-시간). 전체 백업은 최근 5개만 남긴다. 백업한 폴더를 돌려준다.</summary>
        public static string All(out int files)
        {
            files = 0;
            string baseDir = Path.Combine(Dir, "_전체");
            string dst = Path.Combine(baseDir, DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            files = KitPaths.CopyTree(KitPaths.Root, dst, true);
            try
            {
                var all = Directory.GetDirectories(baseDir).OrderBy(x => x, StringComparer.Ordinal).ToList();
                while (all.Count > FullBackupKeep) { Directory.Delete(all[0], true); all.RemoveAt(0); }
            }
            catch (Exception e) { Debug.LogWarning("[킷] 오래된 전체 백업 정리 실패: " + e.Message); }
            return dst;
        }

        /// <summary>폴더를 탐색기로 연다. 없으면 만든다.</summary>
        public static void Open(string path)
        {
            try { Directory.CreateDirectory(path); Application.OpenURL("file:///" + path.Replace('\\', '/')); }
            catch (Exception e) { Debug.LogWarning("[킷] 폴더를 열지 못했어요: " + e.Message); }
        }

        /// <summary>덮어쓰지 않는 새 파일 이름을 고른다. 이미 있으면 이름_2 · 이름_3 … 을 쓴다(확장자 앞).</summary>
        public static string Unique(string dir, string name, params string[] suffixes)
        {
            for (int i = 1; i < 10000; i++)
            {
                string n = i == 1 ? name : $"{name}_{i}";
                bool taken = suffixes.Any(s => File.Exists(Path.Combine(dir, n + s)));
                if (!taken) return n;
            }
            return name + "_" + DateTime.Now.ToString("HHmmss");
        }
        #endregion

        #region Private
        /// <summary>킷 데이터 안의 경로를 백업 안의 같은 자리로 바꾼다. 킷 데이터 밖의 파일은 ‘기타’ 아래에 둔다.</summary>
        private static string RelativePath(string path)
        {
            string full = Path.GetFullPath(path), r = Path.GetFullPath(KitPaths.Root);
            if (full.StartsWith(r, StringComparison.OrdinalIgnoreCase)) return full.Substring(r.Length).TrimStart('\\', '/');
            return Path.Combine("기타", Path.GetFileName(path));
        }

        /// <summary>두 파일의 내용이 같은지 본다. 크기가 다르면 읽지 않고 끝낸다.</summary>
        private static bool SameContent(string a, string b)
        {
            var fa = new FileInfo(a); var fb = new FileInfo(b);
            if (fa.Length != fb.Length) return false;
            byte[] x = File.ReadAllBytes(a), y = File.ReadAllBytes(b);
            if (x.Length != y.Length) return false;
            for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false;
            return true;
        }
        #endregion
    }
}
#endif
