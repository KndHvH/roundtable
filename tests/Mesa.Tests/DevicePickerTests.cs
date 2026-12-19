using Mesa.Core;
namespace Mesa.Tests;

public class DevicePickerTests
{
    static readonly OutputDevice Cable = new("c", "CABLE Input (VB-Audio Virtual Cable)"), Wide = new("w", "CABLE In 16ch (VB-Audio Virtual Cable)"), Phones = new("p", "Headphones (USB)");

    [Fact] public void Finds_the_plain_cable() { Assert.Equal(Cable, DevicePicker.Cable([Phones, Wide, Cable])); Assert.Equal(Wide, DevicePicker.Cable([Wide])); Assert.Null(DevicePicker.Cable([Phones])); }

    [Theory]
    [InlineData("Headphones (USB)", true)]
    [InlineData("CABLE Input (VB-Audio Virtual Cable)", false)]
    [InlineData("CABLE Output (VB-Audio Virtual Cable)", false)]
    [InlineData("Headset (Any BT Hands-Free)", false)]
    public void Only_real_devices_are_offered(string name, bool real) => Assert.Equal(real, DevicePicker.IsReal(name));
}
