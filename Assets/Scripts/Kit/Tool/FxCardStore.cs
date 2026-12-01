#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using InGame.Fx;
using UnityEngine;

namespace Kit.Tool
{
    /// <summary>
    /// 연출 카드 보관. 카드는 게임과 같은 표(FxCard, FxTrack, FxTrackParam. 칸 약속은 InGame.Fx.FxCardTable)에 둔다.
    /// 킷은 tsv를 직접 읽고 고칠 때마다 세 표를 다시 쓴다(Update Table은 KitTableFile이 Play가 끝난 뒤에 돌린다).
    /// 읽은 카드는 InGame.Fx.FxCards에 등록해서 게임 쪽 재생기와 같은 카드를 쓴다. 프리셋은 FxCards에 올리지 않고 여기서만 든다
    /// </summary>
    public static class FxCardStore
    {
        #region Fields
        //카드 표의 칸 (카드 자체의 값)
        private static readonly string[] CardColumns = { "Id", "Name", "Fps", "Length", "Preview", "Preset" };
        private static readonly string[] CardTypes = { "string", "string", "int", "int", "string", "bool" };

        //표를 한 번 읽었는지
        private static bool _loaded;
        //프리셋 (이름 → 카드). 이름에는 머리말(FxCardTable.PresetPrefix)을 붙이지 않는다
        private static readonly SortedDictionary<string, FxCard> Presets = new(StringComparer.Ordinal);

        public static int Version => FxCards.Version;
        public static IEnumerable<string> PresetNames { get { EnsureLoaded(); return Presets.Keys; } }
        #endregion

        #region Public
        /// <summary>표를 아직 읽지 않았으면 읽는다</summary>
        public static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            foreach (var card in ReadTables())
            {
                if (card.key.StartsWith(FxCardTable.PresetPrefix, StringComparison.Ordinal))
                    Presets[card.key.Substring(FxCardTable.PresetPrefix.Length)] = card;
                else
                    FxCards.Add(card);
            }
        }

        /// <summary>등록된 카드를 모두 버리고 표에서 다시 읽는다</summary>
        public static void Reload()
        {
            FxCards.Clear();
            Presets.Clear();
            _loaded = false;
            EnsureLoaded();
        }

        /// <summary>재생할 카드. 트랙이 하나라도 켜져 있어야 하고, 없으면 null이다</summary>
        public static FxCard Find(string key)
        {
            EnsureLoaded();
            var c = FxCards.Get(key);
            return c != null && c.tracks.Any(t => t.on) ? c : null;
        }

        /// <summary>고칠 카드. 트랙이 모두 꺼져 있어도 돌려준다</summary>
        public static FxCard Get(string key) { EnsureLoaded(); return FxCards.Get(key); }

        /// <summary>카드를 등록하고 표에 쓴다. 쓰지 못하면 false다</summary>
        public static bool Save(FxCard c)
        {
            if (c == null || string.IsNullOrEmpty(c.key)) return false;
            EnsureLoaded();
            FxCards.Add(c);
            return TryWriteTables();
        }

        /// <summary>카드를 등록에서 빼고 표에 쓴다</summary>
        public static void Delete(string key)
        {
            EnsureLoaded();
            FxCards.Remove(key);
            TryWriteTables();
        }

        /// <summary>프리셋 (없으면 null). 돌려준 카드는 고치지 말고 Clone해서 쓴다</summary>
        public static FxCard GetPreset(string name)
        {
            EnsureLoaded();
            return name != null && Presets.TryGetValue(name, out var card) ? card : null;
        }

        /// <summary>지금 카드를 그 이름의 프리셋으로 둔다 (같은 이름이면 덮는다)</summary>
        public static bool SavePreset(string name, FxCard card)
        {
            if (string.IsNullOrEmpty(name) || card == null) return false;
            EnsureLoaded();
            var preset = card.Clone();
            preset.key = name;
            preset.name = name;
            Presets[name] = preset;
            return TryWriteTables();
        }
        #endregion

        #region Private - Read
        //세 표를 읽어 카드로 묶는다. 트랙과 셰이더 값은 표에 적힌 순서대로 붙인다
        private static List<FxCard> ReadTables()
        {
            var cards = new List<FxCard>();
            if (!KitTableFile.TryRead(FxCardTable.CardTable, out var cardRows)) return cards;
            KitTableFile.TryRead(FxCardTable.TrackTable, out var trackRows);
            KitTableFile.TryRead(FxCardTable.ParamTable, out var paramRows);

            var tracksById = new Dictionary<string, FxTrack>(StringComparer.Ordinal);
            var tracksByCard = new Dictionary<string, List<FxTrack>>(StringComparer.Ordinal);
            foreach (var row in trackRows)
            {
                var track = new FxTrack();
                foreach (var field in FxCardTable.TrackFields)
                    field.SetValue(track, KitTableFile.Parse(Cell(row, FxCardTable.ToColumn(field.Name)), field.FieldType));
                tracksById[Cell(row, "Id")] = track;
                string card = Cell(row, "Card");
                if (!tracksByCard.TryGetValue(card, out var list)) tracksByCard[card] = list = new List<FxTrack>();
                list.Add(track);
            }
            foreach (var row in paramRows)
            {
                if (!tracksById.TryGetValue(Cell(row, "Track"), out var track)) continue;
                var param = new FxParam();
                foreach (var field in FxCardTable.ParamFields)
                    field.SetValue(param, KitTableFile.Parse(Cell(row, FxCardTable.ToColumn(field.Name)), field.FieldType));
                track.mats.Add(param);
            }
            foreach (var row in cardRows)
            {
                string id = Cell(row, "Id");
                var card = new FxCard
                {
                    key = id,
                    name = Cell(row, "Name"),
                    fps = Mathf.Max(1, (int)KitTableFile.Parse(Cell(row, "Fps"), typeof(int))),
                    length = (int)KitTableFile.Parse(Cell(row, "Length"), typeof(int)),
                    preview = Cell(row, "Preview"),
                    tracks = tracksByCard.TryGetValue(id, out var tracks) ? tracks : new List<FxTrack>(),
                };
                cards.Add(card);
            }
            return cards;
        }

        private static string Cell(Dictionary<string, string> row, string column) => row.TryGetValue(column, out var value) ? value : "";
        #endregion

        #region Private - Write
        //등록된 카드와 프리셋으로 세 표를 다시 쓴다
        private static bool TryWriteTables()
        {
            try
            {
                var cards = new List<(string id, bool preset, FxCard card)>();
                foreach (var card in FxCards.All.Values) cards.Add((card.key, false, card));
                foreach (var preset in Presets) cards.Add((FxCardTable.PresetPrefix + preset.Key, true, preset.Value));
                cards.Sort((a, b) => string.CompareOrdinal(a.id, b.id));

                var cardRows = new List<string[]>();
                var trackRows = new List<string[]>();
                var paramRows = new List<string[]>();
                foreach (var (id, preset, card) in cards)
                {
                    cardRows.Add(new[] { id, KitTableFile.Format(card.name), KitTableFile.Format(card.fps), KitTableFile.Format(card.length), KitTableFile.Format(card.preview), KitTableFile.Format(preset) });
                    for (int t = 0; t < card.tracks.Count; t++)
                    {
                        var track = card.tracks[t];
                        string trackId = FxCardTable.TrackId(id, t);
                        var cells = new List<string> { trackId, id };
                        foreach (var field in FxCardTable.TrackFields) cells.Add(KitTableFile.Format(field.GetValue(track)));
                        trackRows.Add(cells.ToArray());
                        if (track.mats == null) continue;
                        for (int p = 0; p < track.mats.Count; p++)
                        {
                            var paramCells = new List<string> { FxCardTable.ParamId(trackId, p), trackId };
                            foreach (var field in FxCardTable.ParamFields) paramCells.Add(KitTableFile.Format(field.GetValue(track.mats[p])));
                            paramRows.Add(paramCells.ToArray());
                        }
                    }
                }

                KitTableFile.Write(FxCardTable.CardTable, CardColumns, CardTypes, cardRows);
                WriteFieldTable(FxCardTable.TrackTable, "Card", FxCardTable.TrackFields, trackRows);
                WriteFieldTable(FxCardTable.ParamTable, "Track", FxCardTable.ParamFields, paramRows);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[킷] 연출 카드 표 저장 실패: " + e.Message);
                return false;
            }
        }

        //Id, 부모 칸, 필드 칸 순서로 머리 두 줄을 만들어 쓴다
        private static void WriteFieldTable(string table, string parentColumn, System.Reflection.FieldInfo[] fields, List<string[]> rows)
        {
            var columns = new List<string> { "Id", parentColumn };
            var types = new List<string> { "string", "string" };
            foreach (var field in fields)
            {
                columns.Add(FxCardTable.ToColumn(field.Name));
                types.Add(KitTableFile.TypeName(field.FieldType));
            }
            KitTableFile.Write(table, columns, types, rows);
        }
        #endregion
    }
}
#endif
