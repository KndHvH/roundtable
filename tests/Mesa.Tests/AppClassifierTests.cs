using Mesa.Core;
namespace Mesa.Tests;

public class AppClassifierTests
{
    [Theory]
    [InlineData("Discord", null, ChannelId.Chat)]
    [InlineData("firefox", null, ChannelId.Media)]
    [InlineData("Spotify", null, ChannelId.Media)]
    [InlineData("AnyGame", @"D:\SteamLibrary\steamapps\common\Any Game\AnyGame.exe", ChannelId.Game)]
    [InlineData("AnyGame", @"C:\Program Files\Epic Games\Any\AnyGame.exe", ChannelId.Game)]
    public void Suggests_channel(string name, string? path, ChannelId expected) => Assert.Equal(expected, AppClassifier.Suggest(name, path));

    [Fact] public void Unknown_program_is_left_alone() => Assert.Null(AppClassifier.Suggest("notepad", @"C:\Windows\notepad.exe"));
}
