#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using Kit.Core.Art;

namespace Kit.Tool
{
    //SpriteEditor의 좌우 반전. 반대 방향으로 그린 그림을 돌려놓는다
    public sealed partial class SpriteEditor
    {
        #region Private - Flip
        /// <summary>
        /// 좌우로 뒤집는다. whole이면 동작 전체(모든 프레임 × 모든 레이어)이고, 아니면 고른 칸(고른 프레임 × 고른 레이어, 하나도 안 골랐으면 지금 칸)이다.
        /// 고른 칸을 뒤집을 때 선택 영역이 있으면 그 안의 그림만 선택 상자 가운데 기준으로 뒤집고 선택 영역도 같이 뒤집는다.
        /// 선택 영역이 없으면 캔버스 가운데 기준이다. 발밑 기준점(가로 가운데)이 그대로라서 여러 컷이 같은 자리에 남는다.
        /// 이어 쓰는 칸(앞 그림 유지)은 같은 그림이라 한 번만 뒤집고, 잠긴 레이어는 건너뛴다. 한 번의 Ctrl+Z로 모두 되돌린다.
        /// </summary>
        private void FlipH(bool whole)
        {
            if (!CanEdit() || _frames.Count == 0 || _rows.Count == 0) return;
            if (_transform != null) CommitTransform();
            var frames = whole ? Enumerable.Range(0, _frames.Count).ToList() : SelFrames();
            var rows = whole ? Enumerable.Range(0, _rows.Count).ToList() : SelRows();
            var cels = new List<Cel>();
            int locked = 0;
            foreach (int r in rows)
            {
                if (_rows[r].Locked) { locked++; continue; }
                foreach (int f in frames)
                {
                    var c = _frames[f].Cels[r];
                    if (c != null && !c.Img.Empty && !cels.Contains(c)) cels.Add(c);
                }
            }
            if (cels.Count == 0) { Say(locked > 0 ? "잠긴 레이어라 뒤집을 그림이 없어요." : "고른 칸에 그림이 없어요."); return; }
            bool inSel = !whole && _sel != null;
            //뒤집은 x는 mirror − x다 (캔버스 가운데 또는 선택 상자 가운데 기준)
            int mirror = inSel ? _selL + _selR - 1 : _canvasW - 1;
            if (_play) { _play = false; Refresh(); }
            PushUndo(Capture(null, cels));
            foreach (var c in cels)
            {
                c.Img = inSel ? FlippedInSel(c.Img, mirror) : Flipped(c.Img);
                c.Img.Trim();
            }
            if (inSel)
            {
                var m = new bool[_canvasW * _canvasH];
                for (int y = _selT; y < _selB; y++)
                    for (int x = _selL; x < _selR; x++)
                        if (_sel[y * _canvasW + x]) m[y * _canvasW + (mirror - x)] = true;
                SetSel(m);
            }
            _dirty = true;
            RecomposeAll();
            _overlay?.MarkDirtyRepaint();
            string what = inSel ? "선택 영역" : whole ? "동작 전체" : cels.Count > 1 ? "고른 칸" : $"‘{CurRow.Name}’ 지금 칸";
            Say($"좌우 반전 — {what} {cels.Count}컷{(locked > 0 ? $" (잠긴 레이어 {locked}개 뺌)" : "")} · 되돌리기 Ctrl+Z");
        }

        //캔버스 전체를 좌우로 뒤집는다. 픽셀마다가 아니라 조각마다 줄을 거꾸로 뒤집어 맞은편 자리에 놓으므로 큰 그림도 빠르다
        private TileImage Flipped(TileImage src)
        {
            var dst = new TileImage(_canvasW, _canvasH);
            for (int i = 0; i < src.Count; i++)
            {
                var t = src.Tiles[i];
                if (t == null) continue;
                src.TileRect(i, out int x0, out int y0, out int tw, out int th);
                var flipped = new byte[tw * th * 4];
                for (int y = 0; y < th; y++)
                {
                    int s = y * tw * 4;
                    for (int x = 0; x < tw; x++)
                    {
                        int a = s + x * 4, b = s + (tw - 1 - x) * 4;
                        flipped[b] = t[a]; flipped[b + 1] = t[a + 1]; flipped[b + 2] = t[a + 2]; flipped[b + 3] = t[a + 3];
                    }
                }
                dst.Blit(flipped, tw, th, _canvasW - x0 - tw, y0);
            }
            return dst;
        }

        //선택 영역 안의 그림만 좌우로 뒤집고 선택 밖은 그대로 둔다. 뒤집혀 들어간 자리가 선택 밖이면 그 위에 덮는다. 띄워 놓고 뒤집는 것과 같다
        private TileImage FlippedInSel(TileImage src, int mirror)
        {
            var dst = src.Clone();
            for (int y = _selT; y < _selB; y++)
                for (int x = _selL; x < _selR; x++)
                    if (_sel[y * _canvasW + x]) dst.Set(x, y, 0, 0, 0, 0);
            for (int y = _selT; y < _selB; y++)
                for (int x = _selL; x < _selR; x++)
                {
                    if (!_sel[y * _canvasW + x]) continue;
                    src.Get(x, y, out var r, out var g, out var b, out var a);
                    if (a == 0) continue;
                    dst.Set(mirror - x, y, r, g, b, a);
                }
            return dst;
        }
        #endregion
    }
}
#endif
