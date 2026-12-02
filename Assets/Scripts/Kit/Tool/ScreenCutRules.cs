#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using InGame.Fx;
using UnityEditor;
using UnityEngine;
using static Common.GameDefine;

namespace Kit.Tool
{
    /// <summary>화면 연출 규칙 에셋 다루기 (2026/12/02 이식, 에디터) — 목록 · 기본 규칙 · 새로 · 저장. 규칙은 AddressableAssets/Fx/ScreenCuts/Rules/(이름).asset</summary>
    public static class ScreenCutRules
    {
        #region Fields
        private static readonly string Dir = AssetPathFxScreenCutRules.TrimEnd('/');
        #endregion

        #region Public
        /// <summary>모든 규칙 (없으면 기본 두 개를 만든다)</summary>
        public static List<ScreenCutRule> All()
        {
            EnsureDefaults();
            return AssetDatabase.FindAssets("t:ScreenCutRule", new[] { Dir })
                .Select(g => AssetDatabase.LoadAssetAtPath<ScreenCutRule>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(r => r != null).OrderBy(r => r.name).ToList();
        }

        /// <summary>새 규칙 (지금 규칙을 본떠). 파일 이름은 겹치지 않게</summary>
        public static ScreenCutRule Duplicate(ScreenCutRule from)
        {
            Directory.CreateDirectory(Full(Dir));
            int n = 1;
            string file;
            do file = $"rule-{n++}"; while (File.Exists(Full($"{Dir}/{file}{AssetExtensionAsset}")));
            var rule = from != null ? Object.Instantiate(from) : ScriptableObject.CreateInstance<ScreenCutRule>();
            rule.Title = (from != null ? from.Title : "새 규칙") + " 복사";
            AssetDatabase.CreateAsset(rule, $"{Dir}/{file}{AssetExtensionAsset}");
            AssetDatabase.SaveAssets();
            return rule;
        }

        public static void Save(ScreenCutRule rule)
        {
            if (rule == null) return;
            EditorUtility.SetDirty(rule);
            AssetDatabase.SaveAssetIfDirty(rule);
        }
        #endregion

        #region Private
        private static string Full(string assetPath) => Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", assetPath);

        private static void EnsureDefaults()
        {
            if (Directory.Exists(Full(Dir)) && Directory.GetFiles(Full(Dir), "*" + AssetExtensionAsset).Length > 0) return;
            Directory.CreateDirectory(Full(Dir));
            AssetDatabase.Refresh();
            Make("near-pass", "근경 스쳐가기", r => { r.DrawOn = ScreenCutRule.Depth.Effect; r.Drift = 0.04f; r.WhenMissed = ScreenCutRule.Missed.Skip; });
            Make("far-cross", "원경 가로지르기", r => { r.DrawOn = ScreenCutRule.Depth.EffectBack; r.Drift = 0.02f; r.WhenMissed = ScreenCutRule.Missed.Skip; });
            AssetDatabase.SaveAssets();
        }

        private static void Make(string file, string title, System.Action<ScreenCutRule> set)
        {
            var rule = ScriptableObject.CreateInstance<ScreenCutRule>();
            rule.Title = title;
            set?.Invoke(rule);
            AssetDatabase.CreateAsset(rule, $"{Dir}/{file}{AssetExtensionAsset}");
        }
        #endregion
    }
}
#endif
