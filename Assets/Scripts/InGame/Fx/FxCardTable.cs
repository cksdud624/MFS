using System;
using System.Collections.Generic;
using System.Reflection;
using Generated.Table;

namespace InGame.Fx
{
    /// <summary>
    /// 연출 카드를 표로 둘 때의 칸 약속. 카드는 FxCard 표, 트랙은 FxTrack 표, 트랙의 셰이더 값 곡선은 FxTrackParam 표에 한 줄씩 둔다.
    /// 칸 이름은 클래스 필드 이름의 첫 글자를 대문자로 바꾼 것이다(FxTrack.prefab → Prefab). 필드를 더하면 칸도 저절로 생기므로 표를 쓰는 쪽(킷)과 읽는 쪽(게임)이 어긋나지 않는다.
    /// 빈칸은 0, false, 빈 문자열로 읽히므로 쓰는 쪽은 그 값일 때만 칸을 비운다. 기본값이 0이 아닌 칸(scale = 1 등)은 늘 적힌다
    /// </summary>
    public static class FxCardTable
    {
        #region Fields
        public const string CardTable = "FxCard";
        public const string TrackTable = "FxTrack";
        public const string ParamTable = "FxTrackParam";
        //프리셋 카드의 Id 머리말. 게임은 프리셋을 재생 카드로 올리지 않는다
        public const string PresetPrefix = "preset.";
        //트랙과 셰이더 값의 Id에서 번호 앞에 붙이는 구분자. 카드 이름(hero.slash1)에 점이 들어가서 다른 글자를 쓴다
        public const char IdSeparator = '#';

        //트랙의 칸이 되는 필드. 셰이더 값 목록(mats)은 FxTrackParam 표로 따로 둔다
        public static readonly FieldInfo[] TrackFields = GetFields(typeof(FxTrack), "mats");
        //셰이더 값의 칸이 되는 필드
        public static readonly FieldInfo[] ParamFields = GetFields(typeof(FxParam));
        #endregion

        #region Public
        /// <summary>필드 이름 → 칸 이름 (첫 글자만 대문자)</summary>
        public static string ToColumn(string fieldName) => char.ToUpperInvariant(fieldName[0]) + fieldName.Substring(1);

        /// <summary>카드의 index번째 트랙 Id (hero.slash1#00)</summary>
        public static string TrackId(string cardId, int index) => $"{cardId}{IdSeparator}{index:D2}";

        /// <summary>트랙의 index번째 셰이더 값 Id (hero.slash1#00#00)</summary>
        public static string ParamId(string trackId, int index) => $"{trackId}{IdSeparator}{index:D2}";

        /// <summary>
        /// 표의 카드를 FxCards에 올린다. 이미 올라 있는 카드는 덮지 않는다(작업 도구가 먼저 읽어 고치고 있는 카드를 예전 값으로 되돌리지 않게). 프리셋은 올리지 않는다.
        /// 올린 카드 수를 돌려준다
        /// </summary>
        public static int Load(TableManager tables)
        {
            var paramsByTrack = new Dictionary<string, List<FxParam>>(StringComparer.Ordinal);
            foreach (var record in tables.FxTrackParamRecord.GetAllRecord())
            {
                var param = new FxParam();
                Fill(param, ParamFields, record);
                if (!paramsByTrack.TryGetValue(record.Track, out var list)) paramsByTrack[record.Track] = list = new List<FxParam>();
                list.Add(param);
            }
            var tracksByCard = new Dictionary<string, List<FxTrack>>(StringComparer.Ordinal);
            foreach (var record in tables.FxTrackRecord.GetAllRecord())
            {
                var track = new FxTrack();
                Fill(track, TrackFields, record);
                if (paramsByTrack.TryGetValue(record.Id, out var mats)) track.mats = mats;
                if (!tracksByCard.TryGetValue(record.Card, out var list)) tracksByCard[record.Card] = list = new List<FxTrack>();
                list.Add(track);
            }
            int count = 0;
            foreach (var record in tables.FxCardRecord.GetAllRecord())
            {
                if (record.Preset || FxCards.Get(record.Id) != null) continue;
                FxCards.Add(new FxCard
                {
                    key = record.Id,
                    name = record.Name,
                    fps = Math.Max(1, record.Fps),
                    length = record.Length,
                    preview = record.Preview,
                    tracks = tracksByCard.TryGetValue(record.Id, out var tracks) ? tracks : new List<FxTrack>(),
                });
                count++;
            }
            return count;
        }
        #endregion

        #region Private
        //record의 같은 이름 프로퍼티(칸) 값을 필드에 넣는다. 칸 이름이 필드 이름에서 나오므로 필드를 더해도 여기를 고칠 일이 없다
        private static void Fill(object target, FieldInfo[] fields, object record)
        {
            var recordType = record.GetType();
            foreach (var field in fields)
            {
                var property = recordType.GetProperty(ToColumn(field.Name));
                if (property == null || property.PropertyType != field.FieldType) continue;
                field.SetValue(target, property.GetValue(record));
            }
        }

        private static FieldInfo[] GetFields(Type type, params string[] skip)
        {
            var fields = new List<FieldInfo>();
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (Array.IndexOf(skip, field.Name) >= 0) continue;
                fields.Add(field);
            }
            return fields.ToArray();
        }
        #endregion
    }
}
