using System;
using System.Collections.Generic;

namespace InGame.Fx
{
    /// <summary>
    /// 재생할 수 있는 연출 카드 모음. 표(FxCardTable.Load)나 작업 도구(FxCardStore)가 올린 카드를 이름으로 찾는다.
    /// 재생기와 작업 도구가 같은 카드를 봐야 해서 static으로 둔다. Version은 카드가 바뀔 때마다 올라서 화면이 다시 그릴지 알 수 있다
    /// </summary>
    public static class FxCards
    {
        #region Fields
        //순간 이름 → 카드. 이름은 대소문자를 가리지 않는다
        private static readonly Dictionary<string, FxCard> Map = new(StringComparer.OrdinalIgnoreCase);

        public static int Version { get; private set; }
        public static IReadOnlyDictionary<string, FxCard> All => Map;
        #endregion

        #region Public
        public static void Clear()
        {
            Map.Clear();
            Version++;
        }

        public static void Add(FxCard card)
        {
            if (card == null || string.IsNullOrEmpty(card.key)) return;
            Map[card.key] = card;
            Version++;
        }

        public static void Remove(string key)
        {
            if (key != null && Map.Remove(key)) Version++;
        }

        public static FxCard Get(string key) => key != null && Map.TryGetValue(key, out var card) ? card : null;
        #endregion
    }
}
