using Mesa.Core;
namespace Mesa.Tests;

public class RingTests
{
    [Theory] [InlineData(0, 0)] [InlineData(.001f, 0)] [InlineData(.01f, .2f)] [InlineData(.1f, .6f)] [InlineData(1, 1)] [InlineData(2, 1)]
    public void Opens_with_loudness(float level, float ring) => Assert.Equal(ring, TableGeometry.Ring(level), 3);
}
