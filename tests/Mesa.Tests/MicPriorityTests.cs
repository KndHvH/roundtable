using Mesa.Core;
namespace Mesa.Tests;

public class MicPriorityTests
{
    static readonly OutputDevice Desk = new("d", "Desk mic"), Cam = new("c", "Webcam"), Buds = new("b", "Buds Hands-Free");
    readonly MesaState state = new();
    int saves;
    MicPriority New() => new(state, () => saves++);
    string Order => string.Concat(state.MicOrder.Select(d => d.Id));

    [Fact] public void Starts_with_the_one_in_use_and_call_mode_last() { New().Follow([Buds, Cam, Desk], "d"); Assert.Equal("dcb", Order); Assert.Equal(1, saves); }
    [Fact] public void The_cable_is_taken_out_of_the_order() { state.MicOrder = [new("x", "CABLE Output (VB-Audio Virtual Cable)"), Desk]; New().Follow([Desk], "d"); Assert.Equal("d", Order); }
    [Fact] public void Leaves_Windows_alone_until_ordered() { var m = New(); m.Follow([Cam, Desk], "c"); Assert.Null(m.Follow([Cam, Desk], "d")); Assert.False(state.MicOrdered); }
    [Fact] public void Raising_switches_to_it()
    {
        var m = New(); m.Follow([Cam, Desk], "c"); m.Raise("d");
        Assert.Equal("dc", Order); Assert.Equal("d", m.Follow([Cam, Desk], "c")); Assert.Null(m.Follow([Cam, Desk], "d"));
    }
    [Fact] public void Goes_to_the_next_when_the_first_drops_and_comes_back()
    {
        var m = New(); m.Follow([Cam, Desk], "c"); m.Raise("d"); m.Follow([Cam, Desk], "c");
        Assert.Equal("c", m.Follow([Cam], null));
        Assert.Equal("d", m.Follow([Cam, Desk], "c"));
    }
    [Fact] public void Insists_while_Windows_is_still_choosing()
    {
        var m = New(); m.Follow([Cam, Desk], "c"); m.Raise("d");
        Assert.Null(m.Follow([Cam, Desk], "d")); Assert.Equal("d", m.Follow([Cam, Desk], "c"));
    }
    [Fact] public void A_later_choice_in_Windows_stays()
    {
        var m = New(); m.Follow([Cam, Desk], "c"); m.Raise("d");
        for (int i = 0; i < 5; i++) m.Follow([Cam, Desk], "d");
        Assert.Null(m.Follow([Cam, Desk], "c"));
    }
    [Fact] public void New_ones_go_to_the_end_and_no_microphone_is_fine() { var m = New(); Assert.Null(m.Follow([], null)); m.Follow([Desk], "d"); m.Follow([Cam, Desk], "d"); Assert.Equal("dc", Order); m.Raise("x"); m.Raise("d"); Assert.False(state.MicOrdered); }
}
