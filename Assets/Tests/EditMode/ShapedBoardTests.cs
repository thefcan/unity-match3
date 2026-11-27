using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Core;
using NUnit.Framework;
using static Match3.Tests.TestColors;

namespace Match3.Tests
{
    /// <summary>
    /// Shaped boards: a hole is a cell that is not part of the board. It is never
    /// filled, never swapped into, breaks runs like any gap — and gravity passes
    /// straight through it, the genre's convention.
    /// </summary>
    public sealed class ShapedBoardTests
    {
        private static readonly string[][] AllShapes =
        {
            BoardShapes.CenterHole, BoardShapes.Corners, BoardShapes.Waist, BoardShapes.Octagon,
            BoardShapes.TopGap, BoardShapes.Cross, BoardShapes.Heart,
        };

        private static void AssertHolesEmptyAndBoardFull(Board board, string context)
        {
            for (int x = 0; x < board.Width; x++)
            {
                for (int y = 0; y < board.Height; y++)
                {
                    var pos = new GridPosition(x, y);
                    if (board.IsHole(pos))
                        Assert.That(board[pos].HasValue, Is.False, $"{context}: hole {pos} holds a tile");
                    else
                        Assert.That(board[pos].HasValue, Is.True, $"{context}: playable cell {pos} is empty");
                }
            }
        }

        // ---- The catalogue --------------------------------------------------------

        [Test]
        public void Parse_ReadsThePictureTopRowFirst()
        {
            IReadOnlyList<GridPosition> holes = BoardShapes.Parse(new[] { "X..", "...", "..X" });

            Assert.That(holes, Is.EquivalentTo(new[] { new GridPosition(0, 2), new GridPosition(2, 0) }));
        }

        [Test]
        public void Parse_RejectsRaggedRowsAndStrangeCharacters()
        {
            Assert.Throws<ArgumentException>(() => BoardShapes.Parse(new[] { "...", ".." }));
            Assert.Throws<ArgumentException>(() => BoardShapes.Parse(new[] { "..o" }));
        }

        [Test]
        public void EveryShape_Is8x8_Symmetric_AndKeepsEveryColumnAlive()
        {
            foreach (string[] shape in AllShapes)
            {
                Assert.That(shape.Length, Is.EqualTo(8));
                foreach (string row in shape)
                {
                    Assert.That(row.Length, Is.EqualTo(8));
                    Assert.That(new string(row.Reverse().ToArray()), Is.EqualTo(row), "shapes are mirror-symmetric");
                }

                var board = new Board(8, 8, TestFactories.Seeded(), BoardShapes.Parse(shape));
                for (int x = 0; x < 8; x++)
                    Assert.That(board.FloorY(x), Is.GreaterThanOrEqualTo(0), $"column {x} must keep a playable cell");
            }
        }

        // ---- Fill / refill ----------------------------------------------------------

        [Test]
        public void InitialFill_LeavesHolesEmpty_FillsTheRest_AndStartsClean([Range(0, 9)] int seed)
        {
            foreach (string[] shape in AllShapes)
            {
                var board = new Board(8, 8, TestFactories.Seeded(5, seed), BoardShapes.Parse(shape));

                Assert.That(board.HasHoles, Is.True);
                AssertHolesEmptyAndBoardFull(board, $"seed {seed}");
                Assert.That(board.FindMatches(), Is.Empty);
            }
        }

        [Test]
        public void ARectangularBoard_HasNoHoles()
        {
            var plain = new Board(8, 8, TestFactories.Seeded());
            var emptyList = new Board(8, 8, TestFactories.Seeded(), Array.Empty<GridPosition>());

            Assert.That(plain.HasHoles, Is.False);
            Assert.That(emptyList.HasHoles, Is.False);
            Assert.That(plain.IsHole(new GridPosition(0, 0)), Is.False);
        }

        [Test]
        public void Refill_NeverPutsATileInAHole()
        {
            Board board = Board.FromLayout(new[,]
            {
                { _, X, _ },
                { _, _, _ },
                { _, X, _ },
            }, TestFactories.Seeded());

            List<TileSpawn> spawns = board.Refill();

            Assert.That(spawns.Count, Is.EqualTo(7));
            Assert.That(spawns.Any(s => board.IsHole(s.Position)), Is.False);
            AssertHolesEmptyAndBoardFull(board, "after refill");
        }

        // ---- Matching ---------------------------------------------------------------

        [Test]
        public void ARunAcrossAHole_IsNotAMatch()
        {
            Board board = Board.FromLayout(new[,]
            {
                { A, A, X, A },
                { B, C, D, E },
                { C, D, E, B },
            }, TestFactories.Seeded());

            Assert.That(board.FindMatches(), Is.Empty);
        }

        // ---- Gravity ----------------------------------------------------------------

        [Test]
        public void Gravity_FallsStraightThroughAHole()
        {
            Board board = Board.FromLayout(new[,]
            {
                { A, B, C }, // the two right columns are full: only column 0 moves
                { X, C, D },
                { _, D, E },
            }, TestFactories.Seeded());
            Tile tile = board[new GridPosition(0, 2)].Value;

            List<TileFall> falls = board.ApplyGravity();

            Assert.That(falls.Count, Is.EqualTo(1));
            Assert.That(falls[0].From, Is.EqualTo(new GridPosition(0, 2)));
            Assert.That(falls[0].To, Is.EqualTo(new GridPosition(0, 0)), "the hole is not a floor");
            Assert.That(board[new GridPosition(0, 0)].Value.Id, Is.EqualTo(tile.Id));
            Assert.That(board[new GridPosition(0, 1)].HasValue, Is.False);
        }

        [Test]
        public void Gravity_StacksAColumnAroundAHole_InOrder()
        {
            Board board = Board.FromLayout(new[,]
            {
                { A, C, D },
                { B, D, E },
                { X, E, C },
                { _, C, D },
                { _, D, E },
            }, TestFactories.Seeded());
            int top = board[new GridPosition(0, 4)].Value.Id;
            int second = board[new GridPosition(0, 3)].Value.Id;

            board.ApplyGravity();

            Assert.That(board[new GridPosition(0, 0)].Value.Id, Is.EqualTo(second));
            Assert.That(board[new GridPosition(0, 1)].Value.Id, Is.EqualTo(top));
            Assert.That(board[new GridPosition(0, 2)].HasValue, Is.False, "the hole stays empty");
            Assert.That(board[new GridPosition(0, 3)].HasValue, Is.False);
        }

        [Test]
        public void Gravity_ABlockerStillFloorsAColumn_EvenAboveAHole()
        {
            TileFactory factory = TestFactories.Seeded();
            Board board = Board.FromLayout(new[,]
            {
                { A, C, D },
                { _, D, E },
                { B, E, C }, // (0,2) becomes chocolate
                { X, C, D },
                { _, D, E },
            }, factory);
            board.SetTile(new GridPosition(0, 2), factory.CreateChocolate());

            board.ApplyGravity();

            Assert.That(board[new GridPosition(0, 3)].Value.ColorIndex, Is.EqualTo(A), "landed on the chocolate");
            Assert.That(board[new GridPosition(0, 0)].HasValue, Is.False, "nothing passed the chocolate");
        }

        // ---- Swaps, hints and shuffles ----------------------------------------------

        [Test]
        public void AHole_IsImmobile_AndRefusesSwapsAndPlacement()
        {
            Board board = Board.FromLayout(new[,]
            {
                { A, X, B },
                { B, C, D },
                { C, D, E },
            }, TestFactories.Seeded());
            var hole = new GridPosition(1, 2);

            Assert.That(board.IsHole(hole), Is.True);
            Assert.That(board.IsPlayable(hole), Is.False);
            Assert.That(board.IsImmobile(hole), Is.True);
            Assert.Throws<InvalidOperationException>(() => board.Swap(new GridPosition(0, 2), hole));
            Assert.Throws<InvalidOperationException>(() => board.SetTile(hole, TestFactories.Seeded().Create(A)));
        }

        [Test]
        public void TheHint_NeverPointsIntoAHole()
        {
            // The only "move" that would line up three As is sliding one into the hole.
            Board board = Board.FromLayout(new[,]
            {
                { A, A, X },
                { B, C, A },
                { C, D, E },
            }, TestFactories.Seeded());

            Assert.That(board.FindPossibleMove(), Is.Null);
        }

        [Test]
        public void Shuffle_KeepsHolesEmpty_AndDealsAPlayableBoard([Range(0, 4)] int seed)
        {
            foreach (string[] shape in AllShapes)
            {
                var board = new Board(8, 8, TestFactories.Seeded(5, seed), BoardShapes.Parse(shape));
                board.SetSquaresLive(true);

                board.Shuffle(new SystemRandom(seed + 100));

                AssertHolesEmptyAndBoardFull(board, $"shuffled seed {seed}");
                Assert.That(board.HasPossibleMove(), Is.True);
            }
        }

        // ---- Specials, ingredients, boosters ---------------------------------------

        [Test]
        public void AStripedBeam_CrossesAHole_AndHitsBothSides()
        {
            Board board = Board.FromLayout(new[,]
            {
                { B, C, D, E, B },
                { A, B, X, C, D },
                { C, D, E, B, C },
            }, TestFactories.Seeded());

            List<GridPosition> area = DetonationRules.BeamRowArea(board, new GridPosition(0, 1));

            Assert.That(area.Count, Is.EqualTo(4));
            // (Contains() + Is.True, not Does.Contain: the editor's NUnit 3.5 only
            // has the string overload of that constraint.)
            Assert.That(area.Contains(new GridPosition(4, 1)), Is.True, "the far side of the hole is hit");
            Assert.That(area.Contains(new GridPosition(2, 1)), Is.False, "the hole itself is not a target");
        }

        [Test]
        public void AnIngredient_ExitsOnItsColumnsFloor_WhenTheBottomIsAHole()
        {
            TileFactory factory = TestFactories.Scripted(5, E, D, E, A);
            Board board = Board.FromLayout(new[,]
            {
                { B, C, D },
                { A, A, A },
                { C, X, B },
            }, factory);
            board.SetTile(new GridPosition(1, 2), factory.CreateIngredient());
            Tile ingredient = board[new GridPosition(1, 2)].Value;

            Assert.That(board.FloorY(1), Is.EqualTo(1));
            Assert.That(board.IsFloor(new GridPosition(1, 1)), Is.True);

            ResolutionResult result = new CascadeResolver(new ScoreConfig(10, 1)).Resolve(board);

            IngredientExit exit = result.Steps.SelectMany(s => s.IngredientExits).Single();
            Assert.That(exit.Tile.Id, Is.EqualTo(ingredient.Id));
            Assert.That(exit.Position, Is.EqualTo(new GridPosition(1, 1)), "row 1 is this column's floor");
        }

        [Test]
        public void TheHammer_OnAHole_DoesNothing()
        {
            Board board = Board.FromLayout(new[,]
            {
                { A, X, B },
                { B, C, D },
                { C, D, E },
            }, TestFactories.Seeded());
            var resolver = new CascadeResolver(new ScoreConfig(10, 1), TestFactories.Seeded(), new SystemRandom(1));

            ResolutionResult result = resolver.ResolveHammer(board, new GridPosition(1, 2));

            Assert.That(result.HadMatches, Is.False);
        }

        [Test]
        public void Jelly_IsNeverLaidInAHole()
        {
            IReadOnlyList<GridPosition> holes = BoardShapes.Parse(BoardShapes.Heart);
            JellyGrid jelly = JellyGrid.BottomRows(8, 8, 3, 2, holes);

            // Heart's bottom three rows lose 6 + 4 + 2 cells.
            Assert.That(jelly.TotalRemaining, Is.EqualTo((24 - 12) * 2));
            foreach (GridPosition hole in holes)
                Assert.That(jelly.LayersAt(hole), Is.Zero);
        }

        // ---- The invariant, under real play ------------------------------------------

        [Test]
        public void RealPlay_NeverFillsAHole_NorLeavesACellEmpty([Range(0, 5)] int seed)
        {
            // Every writer of a null cell is a place a hole could be filled by mistake,
            // so instead of trusting each, play forty real moves with the FULL resolver
            // (specials, combos, fish) on every shape and check the board after each.
            // Moves are drawn at RANDOM from every legal swap: the hint search scans
            // from the left, and always taking its first answer would leave the middle
            // of the board — where the holes are — almost untouched.
            foreach (string[] shape in AllShapes)
            {
                IReadOnlyList<GridPosition> holes = BoardShapes.Parse(shape);
                var random = new SystemRandom(seed);
                var factory = new TileFactory(5, random);
                var board = new Board(8, 8, factory, holes);
                board.SetSquaresLive(true);
                var resolver = new CascadeResolver(new ScoreConfig(10, 1), factory, random);
                var jelly = JellyGrid.BottomRows(8, 8, 2, 1, holes);
                resolver.AttachJelly(jelly);

                for (int move = 0; move < 40; move++)
                {
                    List<(GridPosition, GridPosition)> moves = LegalMoves(board);
                    if (moves.Count == 0)
                    {
                        board.Shuffle(random);
                        moves = LegalMoves(board);
                    }

                    (GridPosition from, GridPosition to) = moves[random.Next(moves.Count)];
                    board.Swap(from, to);
                    ResolutionResult result = resolver.ResolveSwap(board, from, to);
                    if (!result.HadMatches)
                        board.Swap(from, to); // a dud: revert, as the game does

                    AssertHolesEmptyAndBoardFull(board, $"seed {seed}, move {move}");
                    foreach (GridPosition hole in holes)
                        Assert.That(jelly.LayersAt(hole), Is.Zero);
                }
            }
        }

        [Test]
        public void RealPlay_ActuallyDropsCandiesThroughTheHoles()
        {
            // The invariant above is only worth something if play really crosses the
            // holes. Every shape with a hole INSIDE a column (not just a cut edge)
            // must see at least one fall pass over one within forty random moves.
            foreach (string[] shape in new[] { BoardShapes.CenterHole, BoardShapes.Waist })
            {
                IReadOnlyList<GridPosition> holes = BoardShapes.Parse(shape);
                var random = new SystemRandom(3);
                var factory = new TileFactory(5, random);
                var board = new Board(8, 8, factory, holes);
                board.SetSquaresLive(true);
                var resolver = new CascadeResolver(new ScoreConfig(10, 1), factory, random);

                int passes = 0;
                for (int move = 0; move < 40; move++)
                {
                    List<(GridPosition, GridPosition)> moves = LegalMoves(board);
                    if (moves.Count == 0)
                    {
                        board.Shuffle(random);
                        moves = LegalMoves(board);
                    }
                    (GridPosition from, GridPosition to) = moves[random.Next(moves.Count)];
                    board.Swap(from, to);
                    ResolutionResult result = resolver.ResolveSwap(board, from, to);
                    if (!result.HadMatches)
                        board.Swap(from, to);

                    foreach (CascadeStep step in result.Steps)
                        foreach (TileFall fall in step.Falls)
                            for (int y = fall.To.Y + 1; y < fall.From.Y; y++)
                                if (board.IsHole(new GridPosition(fall.From.X, y)))
                                    passes++;
                }

                Assert.That(passes, Is.GreaterThan(0), "no candy ever fell through a hole");
            }
        }

        private static List<(GridPosition, GridPosition)> LegalMoves(Board board)
        {
            var moves = new List<(GridPosition, GridPosition)>();
            for (int x = 0; x < board.Width; x++)
            {
                for (int y = 0; y < board.Height; y++)
                {
                    var here = new GridPosition(x, y);
                    if (board.IsImmobile(here))
                        continue;
                    foreach (GridPosition there in new[] { new GridPosition(x + 1, y), new GridPosition(x, y + 1) })
                    {
                        if (!board.IsInside(there) || board.IsImmobile(there))
                            continue;
                        bool activation = board[here] is { } a && board[there] is { } b && SwapRules.IsActivationSwap(a, b);
                        if (activation || board.WouldSwapMatch(here, there))
                            moves.Add((here, there));
                    }
                }
            }
            return moves;
        }
    }
}
