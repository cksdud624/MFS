#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Kit.Tool
{
    /// <summary>
    /// 연결 표: (이전 상태 → 다음 상태) = 연결 그림. 파일은 .Kit/Fight/flow.txt 이고, 한 줄에 ‘이전 &gt; 다음 = 그림’ 을 적는다.
    ///  · * = 아무 상태(정확히 맞는 줄이 먼저다)
    ///  · 그림이 아직 없으면 그 줄은 건너뛴다(연결 없이 바로 다음 상태로 간다)
    /// 파일이 없으면 기본 표(착지 · 급정지 · 출발)를 쓴다.
    /// </summary>
    public static class FlowTable
    {
        #region Types
        public struct Row
        {
            public string From, To, Anim;
            /// <summary>이전 상태가 최소 이만큼(초) 이어졌을 때만 재생한다(0 = 언제나). 예: 멈춤 = 충분히 달렸을 때만.</summary>
            public float MinPrev;
        }
        #endregion

        #region Fields
        //읽어 둔 표. null이면 Rows를 처음 읽을 때 파일에서 읽는다
        private static List<Row> _rows;
        //파일에 이 줄이 있으면 새 형식(v2)이다. 없으면 예전 표로 보고 빠진 줄을 보탠다
        private const string VersionMark = "# v2";
        private static string FilePath => Path.Combine(ArtLib.Dir, "flow.txt");

        public static readonly Row[] Default =
        {
            new Row { From = "hero-fall", To = "hero-idle", Anim = "hero-land" },
            new Row { From = "hero-fall", To = "hero-run", Anim = "hero-land" },
            new Row { From = "hero-jump", To = "hero-idle", Anim = "hero-land" },
            new Row { From = "hero-jump", To = "hero-run", Anim = "hero-land" },
            new Row { From = "hero-air", To = "hero-idle", Anim = "hero-land" },
            new Row { From = "hero-air", To = "hero-run", Anim = "hero-land" },
            new Row { From = "hero-doublejump", To = "hero-idle", Anim = "hero-land" },
            new Row { From = "hero-doublejump", To = "hero-run", Anim = "hero-land" },
            new Row { From = "hero-run", To = "hero-idle", Anim = "hero-stop", MinPrev = 0.2f },
            new Row { From = "hero-idle", To = "hero-run", Anim = "hero-start" },
            new Row { From = "hero-ready", To = "hero-idle", Anim = "hero-ready-end" },
            new Row { From = "foe-air", To = "foe-idle", Anim = "foe-land" },
            new Row { From = "foe-air", To = "foe-walk", Anim = "foe-land" },
            new Row { From = "foe-walk", To = "foe-idle", Anim = "foe-stop", MinPrev = 0.2f },
            new Row { From = "foe-idle", To = "foe-walk", Anim = "foe-start" },
            new Row { From = "foe-ready", To = "foe-idle", Anim = "foe-ready-end" },
        };

        /// <summary>지금 쓰는 표. 고친 뒤에는 Save 를 불러야 파일에 남는다.</summary>
        public static List<Row> Rows
        {
            get
            {
                if (_rows == null) Load();
                return _rows;
            }
        }
        #endregion

        #region Public
        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(ArtLib.Dir);
                KitBackup.Before(FilePath);
                var lines = new List<string> { "# 작업실 연결 표 — 이전 > 다음 = 연결 그림 @ 최소 이전 시간(초) (* = 아무 상태)", VersionMark };
                lines.AddRange(Rows.Select(r => $"{r.From} > {r.To} = {r.Anim} @ {r.MinPrev.ToString("0.###", CultureInfo.InvariantCulture)}"));
                File.WriteAllLines(FilePath, lines);
            }
            catch (Exception e) { Debug.LogWarning("[킷] 연결 표 저장 실패: " + e.Message); }
        }

        public static void ResetDefault() { _rows = new List<Row>(Default); Save(); }

        /// <summary>
        /// 그려진 연결 그림을 찾는다(없으면 null). 정확한 줄 → 이전만 맞음(다음 *) → 다음만 맞음(이전 *) → * &gt; * 순으로 본다.
        /// 맞는 줄을 찾았는데 이전 상태가 그 줄의 최소 시간보다 짧았으면 연결이 없는 것으로 한다(다른 줄로 넘어가지 않는다).
        /// </summary>
        public static string Find(string from, string to, float prevSec, Func<string, bool> has)
        {
            if (from == null || to == null || from == to) return null;
            var rs = Rows;
            Row? Pick(Func<Row, bool> m) { foreach (var r in rs) if (m(r) && SameWho(r.Anim, to) && has(r.Anim)) return r; return null; }
            var hit = Pick(r => r.From == from && r.To == to)
                ?? Pick(r => r.From == from && r.To == "*")
                ?? Pick(r => r.From == "*" && r.To == to)
                ?? Pick(r => r.From == "*" && r.To == "*");
            if (hit == null || prevSec < hit.Value.MinPrev) return null;
            return hit.Value.Anim;
        }
        #endregion

        #region Private
        /// <summary>파일에서 표를 읽는다. 파일이 없거나 못 읽으면 기본 표를 쓴다.</summary>
        private static void Load()
        {
            //아래의 Save 가 Rows 를 다시 읽으므로 먼저 만들어 둔다
            _rows = new List<Row>();
            try
            {
                if (!File.Exists(FilePath)) { _rows.AddRange(Default); return; }
                var all = File.ReadAllLines(FilePath);
                bool v2 = all.Any(x => x.Trim() == VersionMark);
                foreach (var raw in all)
                {
                    var l = raw.Trim();
                    if (l.Length == 0 || l.StartsWith("#")) continue;
                    int gt = l.IndexOf('>'), eq = l.IndexOf('=');
                    if (gt <= 0 || eq <= gt) continue;
                    string animPart = l.Substring(eq + 1);
                    int at = animPart.IndexOf('@');
                    var r = new Row { From = l.Substring(0, gt).Trim(), To = l.Substring(gt + 1, eq - gt - 1).Trim(), Anim = (at >= 0 ? animPart.Substring(0, at) : animPart).Trim() };
                    if (at >= 0) float.TryParse(animPart.Substring(at + 1).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r.MinPrev);
                    //@ 가 없는 예전 파일의 줄은 기본 표의 값을 쓴다
                    else { foreach (var d in Default) if (d.From == r.From && d.To == r.To && d.Anim == r.Anim) r.MinPrev = d.MinPrev; }
                    r.MinPrev = Mathf.Max(0, r.MinPrev);
                    if (r.From.Length > 0 && r.To.Length > 0 && r.Anim.Length > 0) _rows.Add(r);
                }
                if (!v2)
                {
                    //예전 표: 공중(hero-air) · 더블 점프에서의 착지 줄을 한 번 보태 준다
                    foreach (var d in Default)
                        if ((d.From == "hero-air" || d.From == "hero-doublejump") && !_rows.Any(x => x.From == d.From && x.To == d.To)) _rows.Add(d);
                    Save();
                }
            }
            catch (Exception e) { Debug.LogWarning("[킷] 연결 표 읽기 실패: " + e.Message); _rows.Clear(); _rows.AddRange(Default); }
        }

        /// <summary>플레이어 줄의 그림을 결투자에게 쓰지 않게 한다(접두사 hero- / foe- 가 같아야 한다).</summary>
        private static bool SameWho(string anim, string to)
        {
            int a = anim.IndexOf('-'), b = to.IndexOf('-');
            return a > 0 && b > 0 && string.CompareOrdinal(anim, 0, to, 0, Math.Max(a, b)) == 0;
        }
        #endregion
    }
}
#endif
