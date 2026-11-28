using Xunit;

namespace VectorRumble.Tests
{
    public class SegmentBarTests
    {
        [Theory]
        [InlineData(99f, 0)]
        [InlineData(100f, 1)]
        [InlineData(129f, 1)]
        [InlineData(131f, 2)]
        [InlineData(391f, 10)]
        [InlineData(500f, 10)]
        public void Pointing_at_a_segment_fills_up_to_it(float x, int segments)
        {
            // the bar as the slider rows draw it: 292 wide, so a segment and its gap every 29.7
            Assert.Equal(segments, FrameCanvas.SegmentAt(x, 100f, 292f));
        }

        [Fact]
        public void Every_whole_step_lights_its_own_number_of_segments()
        {
            for (int i = 0; i <= FrameCanvas.Segments; i++)
                Assert.Equal(i, FrameCanvas.LitSegments(i * 10 / 100f));
            Assert.Equal(2, FrameCanvas.LitSegments(0.25f));
        }
    }
}
