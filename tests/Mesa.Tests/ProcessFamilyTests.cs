using Mesa.Core;
namespace Mesa.Tests;
public class ProcessFamilyTests
{
    static readonly Dictionary<uint, (uint, string)> All = new() { [1] = (0, "explorer.exe"), [10] = (1, "firefox.exe"), [11] = (10, "Firefox.exe"), [12] = (11, "firefox.exe"), [20] = (21, "loop.exe"), [21] = (20, "loop.exe"), [30] = (99, "orphan.exe"), [0] = (0, "[System Process]") };
    [Theory] [InlineData(12u, 10u)] [InlineData(10u, 10u)] [InlineData(30u, 30u)] [InlineData(0u, 0u)] [InlineData(77u, 0u)]
    public void Finds_the_main_process(uint pid, uint expected) => Assert.Equal(expected, ProcessFamily.Root(pid, All));
    [Fact] public void A_loop_of_parents_ends() => Assert.Contains(ProcessFamily.Root(20, All), new uint[] { 20, 21 });
}
