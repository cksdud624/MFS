#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Kit.Tool
{
    /// <summary>
    /// 킷이 고치는 표(Assets/.Table/*.tsv)를 읽고 쓴다. 킷이 통째로 맡는 표(연출 카드, 빠른 조율)만 다루므로 파일 전체를 다시 쓴다.
    /// 첫 줄은 칸 이름, 둘째 줄은 타입이고, 0, false, 빈 문자열은 빈칸으로 쓴다(표의 빈칸이 그 값으로 읽힌다).
    /// 표를 쓰면 Update Table을 부탁해 둔다. Play 중에 돌리면 생성 코드가 다시 컴파일되므로 Play가 끝난 뒤에 돌린다.
    /// Play 중에는 고친 값이 메모리의 카드에 이미 들어가 있어서 게임에 바로 보인다
    /// </summary>
    public static class KitTableFile
    {
        #region Fields
        //Update Table을 돌려야 하는지. 도메인이 다시 불려도 남게 SessionState에 둔다
        private const string SessionUpdatePending = "Kit.TableUpdatePending";
        //Update Table 메뉴 경로 (Editor/TableUpdater)
        private const string UpdateTableMenu = "Table/Update Table";
        //줄바꿈. 작업 폴더의 다른 tsv와 같게 둔다
        private const string LineEnd = "\r\n";

        public static string Root => Path.Combine(Application.dataPath, ".Table");
        #endregion

        #region Public
        public static string PathOf(string table) => Path.Combine(Root, table + ".tsv");

        /// <summary>표를 읽는다. 칸 이름 → 값 사전을 줄마다 돌려준다. 파일이 없으면 false</summary>
        public static bool TryRead(string table, out List<Dictionary<string, string>> rows)
        {
            rows = new List<Dictionary<string, string>>();
            string path = PathOf(table);
            if (!File.Exists(path)) return false;
            var lines = File.ReadAllLines(path, Encoding.UTF8);
            if (lines.Length < 2) return false;
            var columns = lines[0].Split('\t');
            for (int i = 2; i < lines.Length; i++)
            {
                if (string.IsNullOrEmpty(lines[i])) continue;
                var cells = lines[i].Split('\t');
                var row = new Dictionary<string, string>(StringComparer.Ordinal);
                for (int c = 0; c < columns.Length; c++) row[columns[c]] = c < cells.Length ? cells[c] : "";
                rows.Add(row);
            }
            return true;
        }

        /// <summary>표 전체를 쓰고 Update Table을 부탁한다. 덮기 전에 킷 백업을 남긴다</summary>
        public static void Write(string table, IReadOnlyList<string> columns, IReadOnlyList<string> types, List<string[]> rows)
        {
            var text = new StringBuilder();
            text.Append(string.Join("\t", columns)).Append(LineEnd);
            text.Append(string.Join("\t", types)).Append(LineEnd);
            foreach (var row in rows) text.Append(string.Join("\t", row)).Append(LineEnd);
            string path = PathOf(table);
            KitBackup.Before(path);
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
            RequestUpdateTable();
        }

        /// <summary>필드 타입 → 표의 타입 이름</summary>
        public static string TypeName(Type type)
        {
            if (type == typeof(int)) return "int";
            if (type == typeof(float)) return "float";
            if (type == typeof(bool)) return "bool";
            if (type == typeof(string)) return "string";
            throw new NotSupportedException($"Table column type {type.Name} is not supported.");
        }

        /// <summary>값 → 칸 글자. 표의 빈칸과 같은 값(0, false, 빈 문자열)은 비운다. 칸을 깨는 탭과 줄바꿈은 빈칸으로 바꾼다</summary>
        public static string Format(object value)
        {
            switch (value)
            {
                case null: return "";
                case string text: return text.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
                case bool flag: return flag ? "true" : "";
                case int number: return number == 0 ? "" : number.ToString(CultureInfo.InvariantCulture);
                case float number: return number == 0f ? "" : number.ToString("R", CultureInfo.InvariantCulture);
            }
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        /// <summary>칸 글자 → 그 타입의 값. 빈칸이거나 읽을 수 없으면 0, false, 빈 문자열</summary>
        public static object Parse(string text, Type type)
        {
            text ??= "";
            if (type == typeof(string)) return text;
            if (type == typeof(int)) return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) ? number : 0;
            if (type == typeof(float)) return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float real) ? real : 0f;
            if (type == typeof(bool)) return bool.TryParse(text, out bool flag) && flag;
            throw new NotSupportedException($"Table column type {type.Name} is not supported.");
        }

        /// <summary>Update Table을 부탁한다. Play 중이 아니면 바로, Play 중이면 끝난 뒤에 돌린다</summary>
        public static void RequestUpdateTable()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                SessionState.SetBool(SessionUpdatePending, true);
                return;
            }
            EditorApplication.delayCall += RunUpdateTable;
        }
        #endregion

        #region Event Handlers
        [InitializeOnLoadMethod]
        private static void HandleEditorLoaded()
        {
            EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
            EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
        }

        private static void HandlePlayModeStateChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredEditMode || !SessionState.GetBool(SessionUpdatePending, false)) return;
            EditorApplication.delayCall += RunUpdateTable;
        }
        #endregion

        #region Private
        private static void RunUpdateTable()
        {
            SessionState.SetBool(SessionUpdatePending, false);
            Debug.Log("[킷] 고친 표를 반영한다 (Table > Update Table)");
            EditorApplication.ExecuteMenuItem(UpdateTableMenu);
        }
        #endregion
    }
}
#endif
