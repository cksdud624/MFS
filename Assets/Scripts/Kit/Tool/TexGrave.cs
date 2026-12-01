#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace Kit.Tool
{
    /// <summary>
    /// 화면에 쓰이던 텍스처를 바로 지우지 않고 몇 프레임 뒤에 지운다.
    /// 그림을 다시 읽거나(저장 → 다시 읽기) 캔버스 · 프레임이 바뀔 때, 화면(UI 배경 · 스프라이트)이 아직 옛 텍스처를 들고 있는 그 프레임에
    /// 지워 버리면 그리기 도중 지워진 텍스처를 만나 에디터가 불안정해질 수 있다. 그래서 다들 새 텍스처로 바꾼 뒤에 지운다.
    /// </summary>
    public static class TexGrave
    {
        //맡긴 뒤 지우기까지 기다리는 프레임 수
        private const int DelayFrames = 10;
        //지울 차례를 기다리는 텍스처와 맡긴 프레임
        private static readonly List<(Object o, int frame)> Pending = new();

        /// <summary>텍스처를 맡긴다. DelayFrames가 지난 뒤 Tick이 지운다.</summary>
        public static void Kill(Object o) { if (o != null) Pending.Add((o, Time.frameCount)); }

        /// <summary>기다린 프레임이 찬 텍스처를 지운다. KitRoot가 매 프레임 부른다.</summary>
        public static void Tick()
        {
            if (Pending.Count == 0) return;
            int now = Time.frameCount;
            for (int i = Pending.Count - 1; i >= 0; i--)
            {
                if (now - Pending[i].frame < DelayFrames) continue;
                if (Pending[i].o != null) Object.Destroy(Pending[i].o);
                Pending.RemoveAt(i);
            }
        }

        /// <summary>남은 것을 모두 지운다. 킷이 닫힐 때 부른다.</summary>
        public static void Flush()
        {
            foreach (var (o, _) in Pending) if (o != null) Object.Destroy(o);
            Pending.Clear();
        }
    }
}
#endif
