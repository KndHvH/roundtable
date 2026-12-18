using Mesa.Core;
namespace Mesa.Tests;

public sealed class StateStoreTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("mesa-test").FullName;
    string FilePath => Path.Combine(dir, "sub", "state.json");
    public void Dispose() => Directory.Delete(dir, true);

    [Fact] public void Round_trips()
    {
        var s = new MesaState { SinkId = "m", SinkWasMuted = true };
        s.PreviousRoutes["game"] = ["a", "", "b"];
        s.Choices["game"] = ChannelId.Game;
        s.Choices["other"] = null;
        new StateStore(FilePath).Save(s);
        var r = new StateStore(FilePath).Load();
        Assert.Equal("m", r.SinkId);
        Assert.True(r.SinkWasMuted);
        Assert.Equal(["a", "", "b"], r.PreviousRoutes["game"]);
        Assert.Equal(ChannelId.Game, r.Choices["game"]);
        Assert.Null(r.Choices["other"]);
    }

    [Theory] [InlineData("{ broken")] [InlineData("null")] [InlineData("")]
    public void Corrupt_file_gives_defaults_and_keeps_a_copy(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, text);
        Assert.False(new StateStore(FilePath).Load().NeedsRestore);
        Assert.Equal(text, File.ReadAllText(FilePath + ".bad"));
    }

    [Fact] public void Missing_file_gives_defaults() => Assert.False(new StateStore(FilePath).Load().NeedsRestore);

    [Fact] public void Route_of_a_closed_program_stays_pending()
    {
        var s = new MesaState();
        s.PreviousRoutes["closed"] = ["", "", ""];
        new StateStore(FilePath).Save(s);
        Assert.True(new StateStore(FilePath).Load().NeedsRestore);
    }
}
