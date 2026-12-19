using Mesa.Core;
namespace Mesa.Tests;

public class DevicePickerTests
{
    static readonly OutputDevice Phones = new("p", "Headphones (Any BT)"), HandsFree = new("h", "Headset (Any BT Hands-Free)"),
        Monitor = new("m", "Monitor (HDMI)"), Speakers = new("s", "Speakers (USB)");

    [Fact] public void Preferred_wins_over_default() => Assert.Equal(Speakers, DevicePicker.Pick([Phones, Monitor, Speakers], "p", "s").Headphones);
    [Fact] public void Missing_preferred_falls_back_to_default() => Assert.Equal(Phones, DevicePicker.Pick([Phones, Monitor], "p", "gone").Headphones);

    [Fact] public void Hands_free_is_never_used()
    {
        var plan = DevicePicker.Pick([HandsFree, Phones], "h", "h");
        Assert.Equal(Phones, plan.Headphones);
        Assert.Null(plan.Sink);
    }

    [Fact] public void Sink_is_neither_headphones_nor_default()
    {
        Assert.Equal(Monitor, DevicePicker.Pick([Phones, Speakers, Monitor], "p", "s").Sink);
        Assert.Equal(new OutputPlan(Speakers, Speakers, true), DevicePicker.Pick([Phones, Speakers], "p", "s"));
    }

    [Fact] public void Single_output_means_simple_mode()
    {
        var plan = DevicePicker.Pick([Phones], "p", null);
        Assert.True(plan.Simple);
        Assert.Equal(Phones, plan.Headphones);
    }

    [Fact] public void No_output_at_all_is_handled() => Assert.Equal(new OutputPlan(null, null, true), DevicePicker.Pick([], null, null));
}
