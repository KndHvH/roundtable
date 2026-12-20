using Mesa.Core;
namespace Mesa.Tests;
public class ProcessFamilyTests
{
    static readonly Dictionary<uint, (uint, string)> All = new() { [1] = (0, "explorer.exe"), [10] = (1, "firefox.exe"), [11] = (10, "Firefox.exe"), [12] = (11, "firefox.exe"), [20] = (21, "loop.exe"), [21] = (20, "loop.exe"), [30] = (99, "orphan.exe"), [0] = (0, "[System Process]") };
    [Theory] [InlineData(12u, 10u)] [InlineData(10u, 10u)] [InlineData(30u, 30u)] [InlineData(0u, 0u)] [InlineData(77u, 0u)]
    public void Finds_the_main_process(uint pid, uint expected) => Assert.Equal(expected, ProcessFamily.Root(pid, All));
    [Theory] [InlineData(12u, 10u, true)] [InlineData(12u, 1u, true)] [InlineData(10u, 12u, false)] [InlineData(10u, 10u, false)] [InlineData(30u, 1u, false)] [InlineData(20u, 1u, false)] [InlineData(77u, 1u, false)]
    public void Knows_who_opened_a_process(uint pid, uint outer, bool expected) => Assert.Equal(expected, ProcessFamily.IsInside(pid, outer, All));
    [Fact] public void A_loop_of_parents_ends() => Assert.Contains(ProcessFamily.Root(20, All), new uint[] { 20, 21 });
}
