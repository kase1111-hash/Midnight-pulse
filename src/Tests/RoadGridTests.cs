// Nightflow - Road Grid Tests
// The grid on the road only looks right if its lines meet the lanes the cars drive
// in, and if it carries on without a jump from one road segment to the next

using NUnit.Framework;
using Unity.Mathematics;
using Nightflow.Config;
using Nightflow.Utilities;

namespace Nightflow.Tests
{
    [TestFixture]
    public class RoadGridTests
    {
        [Test]
        public void Lines_RunFromBarrierToBarrier()
        {
            // Four lanes of 3.6 m and two shoulders of 1.5 m
            Assert.AreEqual(17.4f, RoadGrid.Width, 1e-4f);
            Assert.AreEqual(-RoadGrid.Width / 2f, RoadGrid.GetLineOffset(0), 1e-4f);
            Assert.AreEqual(RoadGrid.Width / 2f, RoadGrid.GetLineOffset(RoadGrid.Columns), 1e-4f);

            for (int line = 0; line < RoadGrid.Columns; line++)
                Assert.Less(RoadGrid.GetLineOffset(line), RoadGrid.GetLineOffset(line + 1), $"Line {line}");
        }

        [Test]
        public void Lines_LeaveTheEdgeMarkingsAlone()
        {
            Assert.AreEqual(WirePanels.NoLine, RoadGrid.GetLineFade(1), "left");
            Assert.AreEqual(WirePanels.NoLine, RoadGrid.GetLineFade(RoadGrid.Columns - 1), "right");
        }

        [Test]
        public void Lines_AreTheSameOnBothSides()
        {
            for (int line = 0; line <= RoadGrid.Columns; line++)
            {
                int opposite = RoadGrid.Columns - line;
                Assert.AreEqual(-RoadGrid.GetLineOffset(opposite), RoadGrid.GetLineOffset(line), 1e-4f, $"Line {line}");
                Assert.AreEqual(RoadGrid.GetLineFade(opposite), RoadGrid.GetLineFade(line), $"Line {line}");
            }
        }

        [Test]
        public void Lines_FollowTheLanes([Range(0, GameConstants.DefaultNumLanes - 1)] int lane)
        {
            float middle = GameConstants.GetLaneCenterX(lane);
            int line = 2 * lane + 2;

            Assert.AreEqual(middle, RoadGrid.GetLineOffset(line), 1e-4f, "one line down its middle");
            Assert.AreEqual(middle - GameConstants.LaneWidth / 2f, RoadGrid.GetLineOffset(line - 1), 1e-4f);
            Assert.AreEqual(middle + GameConstants.LaneWidth / 2f, RoadGrid.GetLineOffset(line + 1), 1e-4f);
        }

        [Test]
        public void Lines_BetweenLanesAreStrongerThanInTheirMiddle([Range(1, GameConstants.DefaultNumLanes - 1)] int lane)
        {
            float betweenLanes = RoadGrid.GetLineFade(2 * lane + 1);
            float inTheMiddle = RoadGrid.GetLineFade(2 * lane + 2);

            Assert.AreEqual(WirePanels.FullLine, betweenLanes);
            Assert.That(1f - inTheMiddle, Is.InRange(0.2f, 0.5f), "clearly fainter, but there");
        }

        [Test]
        public void Cells_EndWithAWholeDashAndItsGap([Values(1f, 40f, 195f, 200f, 207.3f, 1000f)] float roadLength)
        {
            int cells = RoadGrid.GetCellCount(roadLength);

            Assert.Greater(cells, 0);
            Assert.AreEqual(0, cells % RoadGrid.CellsPerDash, "the next segment starts with a dash again");
        }

        [Test]
        public void Dashes_AreHalfAsLongAsTheirGaps()
        {
            float cell = 200f / RoadGrid.GetCellCount(200f);

            Assert.AreEqual(3.5f, cell, 0.2f, "dash (m)");
            Assert.AreEqual(7f, cell * (RoadGrid.CellsPerDash - 1), 0.4f, "gap (m)");
        }

        [Test]
        public void Cells_AreAboutAsLongAsALaneIsWide([Range(190f, 230f, 2f)] float roadLength)
        {
            // Never quite, because only whole cells fit in, but nobody can tell
            float cell = roadLength / RoadGrid.GetCellCount(roadLength);
            Assert.AreEqual(GameConstants.LaneWidth, cell, GameConstants.LaneWidth * 0.03f);
        }
    }
}
