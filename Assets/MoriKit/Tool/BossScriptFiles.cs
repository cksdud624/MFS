using System;
using System.IO;
using System.Text;
using Mori.Core.Fight;
using UnityEngine;

namespace Mori.Client
{
    /// <summary>
    /// 결투자를 움직일 메인(MFS) 보스 표를 고른다(튜닝 ‘실행 방식’).
    ///   1 = 킷 패턴을 메인 명령으로 바꾼 것(BossExport — 변환이 맞는지 보는 용도)
    ///   2 = 킷 백업 폴더/보스표 의 TSV(‘보스 표 만들기’ 가 쓰는 곳 — 손으로 고쳐 실험)
    ///   3 = 메인 Assets/.Table 의 표(읽기만 — 메인 폴더에는 아무것도 쓰지 않음)
    /// 못 읽으면 null(결투자는 킷 패턴으로 움직임) + 콘솔 경고.
    /// </summary>
    public static class BossScriptFiles
    {
        public static string KitDir => Path.Combine(KitBackup.Dir, "보스표");
        public static string MainDir => Path.Combine(Application.dataPath, ".Table");
        /// <summary>마지막으로 읽은 결과 한 줄(튜닝 패널 표시용).</summary>
        public static string Last = "";

        public static string ModeName(int m) => m == 1 ? "킷 패턴 → 메인 명령" : m == 2 ? "보스표 폴더 TSV" : m == 3 ? "메인(MFS) 표 · 읽기만" : "킷 패턴 그대로";

        public static BossTables For(Duel d)
        {
            int m = (int)Math.Round(d.T.BossScriptMode);
            if (m <= 0) { Last = ModeName(0); return null; }
            try
            {
                BossTables t = null;
                if (m == 1)
                {
                    var r = BossExport.Build(d.T, new BossExport.Options { Bpm = 60.0 / Math.Max(1e-3, d.Beat) });
                    t = BossTables.Parse(null, r.BossPattern, r.BossCommand, r.AttackCommand, r.AttackHitBox, source: ModeName(1));
                }
                else if (m == 2)
                {
                    string dir = KitDir;
                    t = BossTables.Parse(Read(dir, "Boss.tsv"), Read(dir, "BossPattern.tsv"), Read(dir, "BossCommand.tsv"),
                        Read(dir, "AttackCommand-1004.tsv") ?? Read(dir, "AttackCommand.tsv"), Read(dir, "AttackHitBox-1004.tsv") ?? Read(dir, "AttackHitBox.tsv"), source: ModeName(2));
                }
                else
                {
                    string dir = MainDir;
                    t = BossTables.Parse(Read(dir, "Boss.tsv"), Read(dir, "BossPattern.tsv"), Read(dir, "BossCommand.tsv"), Read(dir, "AttackCommand.tsv"), Read(dir, "AttackHitBox.tsv"), source: ModeName(3));
                }
                foreach (var w in t.Warnings) Debug.LogWarning("[모리 킷 · 보스 표] " + w);
                if (t.Patterns.Count == 0)
                {
                    Last = $"{ModeName(m)}: 패턴을 못 찾았어요 — 킷 패턴으로 움직여요.";
                    Debug.LogWarning("[모리 킷 · 보스 표] " + Last);
                    return null;
                }
                Last = $"{ModeName(m)} · 패턴 {t.Patterns.Count}개 · 공격 {t.Attacks.Count}개" + (t.Warnings.Count > 0 ? $" · 경고 {t.Warnings.Count}개(콘솔)" : "");
                return t;
            }
            catch (Exception e)
            {
                Last = $"{ModeName(m)}: 읽지 못했어요({e.Message}) — 킷 패턴으로 움직여요.";
                Debug.LogWarning("[모리 킷 · 보스 표] " + Last);
                return null;
            }
        }

        static string Read(string dir, string name)
        {
            string p = Path.Combine(dir, name);
            return File.Exists(p) ? File.ReadAllText(p, Encoding.UTF8) : null;
        }
    }
}
