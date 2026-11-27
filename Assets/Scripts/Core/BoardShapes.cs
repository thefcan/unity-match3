using System;
using System.Collections.Generic;

namespace Match3.Core
{
    /// <summary>
    /// The catalogue of non-rectangular 8x8 boards, drawn as pictures: one string per
    /// row, TOP row first (so the source reads like the board on screen), 'X' for a
    /// hole and '.' for a playable cell. <see cref="Parse"/> turns a picture into the
    /// hole list <see cref="Board"/> takes (y = 0 is the gravity floor).
    ///
    /// Every shape is left-right symmetric and keeps at least one playable cell in
    /// every column, so gravity and refills reach the whole board.
    /// </summary>
    public static class BoardShapes
    {
        public const char Hole = 'X';
        public const char Cell = '.';

        /// <summary>A 2x2 hole in the middle — candies visibly drop through it.</summary>
        public static readonly string[] CenterHole =
        {
            "........",
            "........",
            "........",
            "...XX...",
            "...XX...",
            "........",
            "........",
            "........",
        };

        /// <summary>The four corner cells cut away.</summary>
        public static readonly string[] Corners =
        {
            "X......X",
            "........",
            "........",
            "........",
            "........",
            "........",
            "........",
            "X......X",
        };

        /// <summary>A pinched waist: two cells bitten out of each side.</summary>
        public static readonly string[] Waist =
        {
            "........",
            "........",
            "........",
            "X......X",
            "X......X",
            "........",
            "........",
            "........",
        };

        /// <summary>An octagon: stepped corners.</summary>
        public static readonly string[] Octagon =
        {
            "XX....XX",
            "X......X",
            "........",
            "........",
            "........",
            "........",
            "X......X",
            "XX....XX",
        };

        /// <summary>A notch at the top centre — refills fall through it into the board.</summary>
        public static readonly string[] TopGap =
        {
            "...XX...",
            "...XX...",
            "........",
            "........",
            "........",
            "........",
            "........",
            "........",
        };

        /// <summary>A plus sign: 2x2 blocks cut from every corner.</summary>
        public static readonly string[] Cross =
        {
            "XX....XX",
            "XX....XX",
            "........",
            "........",
            "........",
            "........",
            "XX....XX",
            "XX....XX",
        };

        /// <summary>A heart: two lobes on top, a point at the bottom.</summary>
        public static readonly string[] Heart =
        {
            "X..XX..X",
            "........",
            "........",
            "........",
            "........",
            "X......X",
            "XX....XX",
            "XXX..XXX",
        };

        /// <summary>
        /// The hole cells of a picture, bottom-up (y = 0 is the LAST string). Every
        /// row must be the same width and use only <see cref="Hole"/> / <see cref="Cell"/>.
        /// </summary>
        public static IReadOnlyList<GridPosition> Parse(IReadOnlyList<string> rowsTopFirst)
        {
            if (rowsTopFirst == null) throw new ArgumentNullException(nameof(rowsTopFirst));
            if (rowsTopFirst.Count == 0) return Array.Empty<GridPosition>();

            int height = rowsTopFirst.Count;
            int width = rowsTopFirst[0].Length;
            var holes = new List<GridPosition>();
            for (int row = 0; row < height; row++)
            {
                string line = rowsTopFirst[row];
                if (line.Length != width)
                    throw new ArgumentException($"Row {row} is {line.Length} wide, expected {width}.", nameof(rowsTopFirst));
                for (int col = 0; col < width; col++)
                {
                    char c = line[col];
                    if (c == Hole)
                        holes.Add(new GridPosition(col, height - 1 - row));
                    else if (c != Cell)
                        throw new ArgumentException($"Unexpected '{c}' at row {row}, column {col}.", nameof(rowsTopFirst));
                }
            }
            return holes;
        }

        /// <summary>True when <paramref name="pos"/> is in the hole list.</summary>
        public static bool Contains(IReadOnlyList<GridPosition> holes, GridPosition pos)
        {
            if (holes == null)
                return false;
            for (int i = 0; i < holes.Count; i++)
                if (holes[i].Equals(pos))
                    return true;
            return false;
        }
    }
}
