using UnityEngine;

namespace InGame.Battle.Beat
{
    /// <summary>
    /// 지금 도는 결투자 리듬 프레이즈 (Phrase 커맨드가 정하고, 리듬 막대 그림 · 카운터 규칙이 읽는다). 한 번에 하나만 돈다.
    ///  · 부르기 : CallStart부터 리듬을 들려준다 (공격 없음)
    ///  · 받기 : ResponseStart부터 같은 칸에서 친다. 이 동안(IsResponding) 플레이어의 카운터는 스택 · 재사용 대기 없이 누를 수 있다 (박마다 받아넘기기)
    /// 칸 하나 = 반박 (CellSeconds). 전투마다 하나이고 BattleContext가 든다(Phrase)
    /// </summary>
    public class BossPhraseState
    {
        #region Types
        public enum Result { Pending, Parried, Perfect, Hit, Dodged }
        #endregion

        #region Properties
        public bool Active { get; private set; }
        public Transform Boss { get; private set; }
        public string Notes { get; private set; } = string.Empty;
        public bool HasCall { get; private set; }
        public float CallStart { get; private set; }
        public float ResponseStart { get; private set; }
        public float CellSeconds { get; private set; }
        public Result[] Results { get; private set; } = new Result[0];
        /// <summary>받기 동안 카운터 스택 · 재사용 대기를 풀지 (리듬 프레이즈만. 결투자 전투 패턴의 박 막대는 기존 카운터 규칙 그대로)</summary>
        public bool RhythmCounter { get; private set; }
        public float ResponseEnd => ResponseStart + Notes.Length * CellSeconds;
        /// <summary>받기 마디 동안인지 (앞뒤로 칸 하나 여유). 플레이어 카운터가 스택 · 재사용 대기 없이 들어간다</summary>
        public bool IsResponding
        {
            get
            {
                if (!Active || !RhythmCounter) return false;
                float time = Time.time;
                return time >= ResponseStart - CellSeconds && time <= ResponseEnd + CellSeconds;
            }
        }
        #endregion

        #region Public
        public void Begin(Transform boss, string notes, bool hasCall, float callStart, float responseStart, float cellSeconds, bool rhythmCounter = true)
        {
            Active = true;
            RhythmCounter = rhythmCounter;
            Boss = boss;
            Notes = notes;
            HasCall = hasCall;
            CallStart = callStart;
            ResponseStart = responseStart;
            CellSeconds = cellSeconds;
            Results = new Result[notes.Length];
        }

        public void SetResult(int index, Result result)
        {
            if (index >= 0 && index < Results.Length) Results[index] = result;
        }

        public void End()
        {
            Active = false;
            Boss = null;
        }
        #endregion
    }
}
