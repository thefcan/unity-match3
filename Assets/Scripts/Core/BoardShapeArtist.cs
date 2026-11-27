using System;

namespace Match3.Core
{
    /// <summary>
    /// Paints the backdrop silhouette of a shaped board: the union of every playable
    /// cell grown by a frame margin, with rounded OUTER corners — the same card the
    /// rectangular board sinks into, following the shape. One white RGBA image the
    /// view tints with the theme colour; holes come out fully transparent.
    ///
    /// Pure and deterministic like the other artists, so the geometry is tested here
    /// and the view only uploads bytes. Rows are bottom-up (row 0 = the board's
    /// gravity floor), which is also Texture2D's pixel order.
    /// </summary>
    public static class BoardShapeArtist
    {
        /// <summary>Pixel size of the backdrop for a board, frame margin included.</summary>
        public static (int width, int height) SizeFor(int cellsWide, int cellsHigh, int pxPerCell, float margin)
        {
            int width = (int)Math.Round((cellsWide + 2f * margin) * pxPerCell);
            int height = (int)Math.Round((cellsHigh + 2f * margin) * pxPerCell);
            return (width, height);
        }

        /// <param name="playable">[x, y] — true for a board cell, false for a hole.</param>
        /// <param name="pxPerCell">Resolution: pixels per board cell.</param>
        /// <param name="margin">Frame around the candies, in cells (0.35 matches the rectangular card).</param>
        /// <param name="radius">Outer corner rounding, in cells; clamped to the margin.</param>
        public static byte[] RenderBackdrop(bool[,] playable, int pxPerCell, float margin, float radius)
        {
            if (playable == null) throw new ArgumentNullException(nameof(playable));
            if (pxPerCell < 1) throw new ArgumentOutOfRangeException(nameof(pxPerCell));
            if (margin < 0f) throw new ArgumentOutOfRangeException(nameof(margin));

            int cellsWide = playable.GetLength(0);
            int cellsHigh = playable.GetLength(1);
            radius = Math.Max(0f, Math.Min(radius, margin));
            float grow = margin - radius; // each cell's square grows by this, then rounds by radius

            (int width, int height) = SizeFor(cellsWide, cellsHigh, pxPerCell, margin);
            var pixels = new byte[width * height * 4];
            int reach = (int)Math.Ceiling(margin) + 1; // neighbouring cells a pixel can be covered by

            for (int py = 0; py < height; py++)
            {
                float v = (py + 0.5f) / pxPerCell - margin; // board-space y of the pixel centre
                for (int px = 0; px < width; px++)
                {
                    float u = (px + 0.5f) / pxPerCell - margin;
                    int cx = (int)Math.Floor(u);
                    int cy = (int)Math.Floor(v);

                    // Distance to the nearest grown cell square (0 inside one).
                    float best = float.MaxValue;
                    for (int x = cx - reach; x <= cx + reach; x++)
                    {
                        if (x < 0 || x >= cellsWide) continue;
                        for (int y = cy - reach; y <= cy + reach; y++)
                        {
                            if (y < 0 || y >= cellsHigh || !playable[x, y]) continue;
                            float dx = Math.Max(Math.Max(x - grow - u, u - (x + 1 + grow)), 0f);
                            float dy = Math.Max(Math.Max(y - grow - v, v - (y + 1 + grow)), 0f);
                            float d = (float)Math.Sqrt(dx * dx + dy * dy);
                            if (d < best) best = d;
                        }
                    }

                    // One-pixel antialiased edge at distance = radius.
                    float coverage = (radius - best) * pxPerCell + 0.5f;
                    byte alpha = (byte)(Math.Max(0f, Math.Min(1f, coverage)) * 255f + 0.5f);

                    int i = (py * width + px) * 4;
                    pixels[i] = 255;
                    pixels[i + 1] = 255;
                    pixels[i + 2] = 255;
                    pixels[i + 3] = alpha;
                }
            }
            return pixels;
        }

        /// <summary>The [x, y] playable mask of a board (true = a cell, false = a hole).</summary>
        public static bool[,] PlayableMask(Board board)
        {
            if (board == null) throw new ArgumentNullException(nameof(board));
            var mask = new bool[board.Width, board.Height];
            for (int x = 0; x < board.Width; x++)
                for (int y = 0; y < board.Height; y++)
                    mask[x, y] = !board.IsHole(new GridPosition(x, y));
            return mask;
        }
    }
}
