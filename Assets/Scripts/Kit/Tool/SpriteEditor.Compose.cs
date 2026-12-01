#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Kit.Core.Art;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kit.Tool
{
    //SpriteEditor의 합치기: 레이어를 프레임 텍스처로 합쳐 화면과 게임에 올린다
    public sealed partial class SpriteEditor
    {
        #region Private - Compose
        private void TileRect(int i, out int x0, out int y0, out int tw, out int th)
        {
            int tx = i % TilesX, ty = i / TilesX;
            x0 = tx * TileImage.T; y0 = ty * TileImage.T;
            tw = Math.Min(TileImage.T, _canvasW - x0); th = Math.Min(TileImage.T, _canvasH - y0);
        }

        private void FillLayers(Frame fr, int tile, TileComp.Layer[] L)
        {
            for (int r = 0; r < _rows.Count; r++)
            {
                var c = r < fr.Cels.Count ? fr.Cels[r] : null;
                var row = _rows[r];
                L[r] = new TileComp.Layer
                {
                    Px = c != null && c.Img != null && tile < c.Img.Count ? c.Img.Tiles[tile] : null,
                    Visible = row.Visible, Clip = row.Clip, Opacity = (float)row.Opacity, Mode = TileComp.ModeOf(row.Blend),
                };
            }
        }

        private TileComp.Layer[] MainLayers() { if (_mainLayers.Length != _rows.Count) _mainLayers = new TileComp.Layer[_rows.Count]; return _mainLayers; }

        /// <summary>프레임 f 전체 → fullBuf(아래 → 위 줄, 텍스처용). 조각마다 다른 코어에서.</summary>
        private void ComposeFull(int f)
        {
            if (_fullBuf.Length != _canvasW * _canvasH * 4) _fullBuf = new byte[_canvasW * _canvasH * 4];
            var fr = _frames[f];
            int n = TilesX * TilesY, nr = _rows.Count;
            var dst = _fullBuf;
            if (n <= 2)
            {
                var L = MainLayers();
                for (int i = 0; i < n; i++) { TileRect(i, out int x0, out int y0, out int tw, out int th); FillLayers(fr, i, L); TileComp.Compose(L, tw, th, _mainScratch, dst, x0, y0, _canvasW, _canvasH, true); }
                return;
            }
            System.Threading.Tasks.Parallel.For(0, n,
                () => (new TileComp.Scratch(), new TileComp.Layer[nr]),
                (i, st, loc) =>
                {
                    TileRect(i, out int x0, out int y0, out int tw, out int th);
                    FillLayers(fr, i, loc.Item2);
                    TileComp.Compose(loc.Item2, tw, th, loc.Item1, dst, x0, y0, _canvasW, _canvasH, true);
                    return loc;
                },
                _ => { });
        }

        private Texture2D TexFor(int i)
        {
            while (_frameTex.Count <= i) _frameTex.Add(null);
            var t = _frameTex[i];
            if (t == null || t.width != _canvasW || t.height != _canvasH)
            {
                if (t != null) TexGrave.Kill(t);
                t = _frameTex[i] = new Texture2D(_canvasW, _canvasH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Kit edit " + _key + " " + i };
            }
            return t;
        }

        /// <summary>프레임 f 를 통째로 다시 합쳐 텍스처에.</summary>
        private void ComposeFrame(int f)
        {
            ComposeFull(f);
            var t = TexFor(f);
            t.SetPixelData(_fullBuf, 0);
            t.Apply(false, false);
            while (_stale.Count <= f) _stale.Add(false);
            _stale[f] = false;
            while (_silStale.Count <= f) _silStale.Add(true);
            if (_onion && _onionStyle != 3) MakeSil(f); else _silStale[f] = true;
        }

        /// <summary>구조가 바뀐 뒤(프레임 · 레이어 · 속성 · 되돌리기). 큰 그림이면 지금 프레임만 바로, 나머지는 Tick 에서.</summary>
        private void RecomposeAll()
        {
            foreach (var fr in _frames) { while (fr.Cels.Count < _rows.Count) fr.Cels.Add(null); while (fr.Cels.Count > _rows.Count) fr.Cels.RemoveAt(fr.Cels.Count - 1); }
            _frameIndex = Mathf.Clamp(_frameIndex, 0, Math.Max(0, _frames.Count - 1));
            _rowIndex = Mathf.Clamp(_rowIndex, 0, Math.Max(0, _rows.Count - 1));
            PruneSel();
            _dirtyTiles.Clear(); _dirtyCel = null;
            for (int i = _frameTex.Count - 1; i >= _frames.Count; i--) { if (_frameTex[i] != null) TexGrave.Kill(_frameTex[i]); _frameTex.RemoveAt(i); }
            for (int i = _silTex.Count - 1; i >= _frames.Count; i--) { if (_silTex[i] != null) TexGrave.Kill(_silTex[i]); _silTex.RemoveAt(i); }
            while (_silStale.Count > _frames.Count) _silStale.RemoveAt(_silStale.Count - 1);
            MarkSilAll();
            while (_stale.Count < _frames.Count) _stale.Add(true);
            while (_stale.Count > _frames.Count) _stale.RemoveAt(_stale.Count - 1);
            bool lazy = (long)_canvasW * _canvasH * _frames.Count > BigPixelCount;
            for (int i = 0; i < _frames.Count; i++)
            {
                bool hasTex = i < _frameTex.Count && _frameTex[i] != null && _frameTex[i].width == _canvasW && _frameTex[i].height == _canvasH;
                if (!lazy || i == _frameIndex || !hasTex) ComposeFrame(i);
                else _stale[i] = true;
            }
            PushLive();
            Refresh();
        }

        /// <summary>미뤄 둔 프레임을 조금씩(한 번에 약 백만 픽셀).</summary>
        private void CatchUp()
        {
            long budget = BigPixelCount;
            for (int i = 0; i < _frames.Count && budget > 0; i++)
            {
                int k = (_frameIndex + i) % _frames.Count;          //지금 프레임 가까이부터
                if (k >= _stale.Count || !_stale[k]) continue;
                ComposeFrame(k);
                budget -= (long)_canvasW * _canvasH;
            }
        }

        /// <summary>점 하나를 셀에 — 바뀐 조각을 기억(화면 갱신 때 그 조각만 다시 합침).</summary>
        private void Touch(Cel cel, int tile)
        {
            if (tile < 0) return;
            if (_dirtyCel != null && _dirtyCel != cel) Flush();
            _dirtyCel = cel;
            _dirtyTiles.Add(tile);
            if (cel == _strokeCel) _strokeTiles.Add(tile);
        }

        private (Texture2D tex, byte[] buf) Stage(int tw, int th)
        {
            int k = (tw << 16) | th;
            if (!_stagePool.TryGetValue(k, out var list)) _stagePool[k] = list = new List<(Texture2D, byte[])>();
            _stageUsed.TryGetValue(k, out int used);
            _stageUsed[k] = used + 1;
            if (used < list.Count) return list[used];
            var s = (new Texture2D(tw, th, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Kit edit stage" }, new byte[tw * th * 4]);
            list.Add(s);
            return s;
        }

        /// <summary>기억해 둔 조각만 다시 합쳐 올린다(그 셀을 쓰는 모든 프레임).</summary>
        private void Flush()
        {
            if (_dirtyCel == null || _dirtyTiles.Count == 0) { _dirtyTiles.Clear(); return; }
            var c = _dirtyCel;
            int n = TilesX * TilesY;
            _stageUsed.Clear();
            for (int f = 0; f < _frames.Count; f++)
            {
                if (!_frames[f].Cels.Contains(c)) continue;
                bool hasTex = f < _frameTex.Count && _frameTex[f] != null && _frameTex[f].width == _canvasW && _frameTex[f].height == _canvasH;
                while (_silStale.Count <= f) _silStale.Add(true);
                _silStale[f] = true;                                  //어니언 윤곽선은 나중에(보일 때) 다시
                if (!hasTex || !CanCopy || _dirtyTiles.Count * 2 > n || (f < _stale.Count && _stale[f])) { ComposeFrame(f); continue; }
                var L = MainLayers();
                foreach (int i in _dirtyTiles)
                {
                    if (i < 0 || i >= n) continue;
                    TileRect(i, out int x0, out int y0, out int tw, out int th);
                    FillLayers(_frames[f], i, L);
                    var (st, buf) = Stage(tw, th);
                    TileComp.Compose(L, tw, th, _mainScratch, buf, 0, 0, tw, th, true);
                    st.SetPixelData(buf, 0);
                    st.Apply(false, false);
                    UnityEngine.Graphics.CopyTexture(st, 0, 0, 0, 0, tw, th, _frameTex[f], 0, 0, x0, _canvasH - y0 - th);
                }
            }
            _dirtyTiles.Clear();
        }

        /// <summary>지금 프레임의 (x, y) 에 보이는 색(합친 결과).</summary>
        private Color32 ComposedAt(int x, int y)
        {
            int ts = TileImage.T, i = (y / ts) * TilesX + x / ts;
            TileRect(i, out int x0, out int y0, out int tw, out int th);
            if (_pickBuf.Length < tw * th * 4) _pickBuf = new byte[TileImage.T * TileImage.T * 4];
            var buf = _pickBuf;
            var L = MainLayers();
            FillLayers(CurFrame, i, L);
            TileComp.Compose(L, tw, th, _mainScratch, buf, 0, 0, tw, th, false);
            int k = ((y - y0) * tw + (x - x0)) * 4;
            return new Color32(buf[k], buf[k + 1], buf[k + 2], buf[k + 3]);
        }

        private void PushLive()
        {
            if (_key == null || _frameTex.Count == 0) return;
            ArtLib.SetLive(_key, _frameTex.ToArray(), _frames.Select((f, i) => MsOf(i)).ToArray(), _once, _foot, _centerPivot);
        }
        #endregion
    }
}
#endif
