using Match3.Core;
using NUnit.Framework;

namespace Match3.Tests
{
    /// <summary>The shaped-board backdrop: transparent holes, solid cells, rounded outside.</summary>
    public sealed class BoardShapeArtistTests
    {
        private const int Px = 16;
        private const float Margin = 0.35f;

        private static byte AlphaAtCell(byte[] pixels, int width, float cellX, float cellY)
        {
            int px = (int)((cellX + Margin) * Px);
            int py = (int)((cellY + Margin) * Px);
            return pixels[(py * width + px) * 4 + 3];
        }

        [Test]
        public void TheImage_CoversTheBoardPlusItsFrame()
        {
            bool[,] mask = BoardShapeArtist.PlayableMask(new Board(8, 8, TestFactories.Seeded()));
            byte[] pixels = BoardShapeArtist.RenderBackdrop(mask, Px, Margin, 0.3f);
            (int width, int height) = BoardShapeArtist.SizeFor(8, 8, Px, Margin);

            Assert.That(width, Is.EqualTo(139)); // (8 + 0.7) * 16, rounded
            Assert.That(pixels.Length, Is.EqualTo(width * height * 4));
        }

        [Test]
        public void AHoleIsClear_ACellIsSolid_AndTheOuterCornerIsRounded()
        {
            var board = new Board(8, 8, TestFactories.Seeded(), BoardShapes.Parse(BoardShapes.CenterHole));
            byte[] pixels = BoardShapeArtist.RenderBackdrop(BoardShapeArtist.PlayableMask(board), Px, Margin, 0.3f);
            (int width, _) = BoardShapeArtist.SizeFor(8, 8, Px, Margin);

            Assert.That(AlphaAtCell(pixels, width, 4.0f, 4.0f), Is.EqualTo(0), "the middle of the 2x2 hole");
            Assert.That(AlphaAtCell(pixels, width, 1.5f, 1.5f), Is.EqualTo(255), "a playable cell");
            Assert.That(AlphaAtCell(pixels, width, 3.2f, 4.0f), Is.EqualTo(255), "the frame reaches 0.35 into the hole");
            Assert.That(pixels[3], Is.EqualTo(0), "the image's very corner is rounded away");
        }

        [Test]
        public void ACutCorner_IsTransparentWhereTheCellWouldBe()
        {
            var board = new Board(8, 8, TestFactories.Seeded(), BoardShapes.Parse(BoardShapes.Cross));
            byte[] pixels = BoardShapeArtist.RenderBackdrop(BoardShapeArtist.PlayableMask(board), Px, Margin, 0.3f);
            (int width, _) = BoardShapeArtist.SizeFor(8, 8, Px, Margin);

            Assert.That(AlphaAtCell(pixels, width, 0.5f, 0.5f), Is.EqualTo(0), "the cross's cut corner block");
            Assert.That(AlphaAtCell(pixels, width, 2.5f, 0.5f), Is.EqualTo(255));
        }

        [Test]
        public void TheSameMask_PaintsTheSameBytes()
        {
            bool[,] mask = BoardShapeArtist.PlayableMask(
                new Board(8, 8, TestFactories.Seeded(), BoardShapes.Parse(BoardShapes.Heart)));

            Assert.That(BoardShapeArtist.RenderBackdrop(mask, Px, Margin, 0.3f),
                        Is.EqualTo(BoardShapeArtist.RenderBackdrop(mask, Px, Margin, 0.3f)));
        }
    }
}
