using Mesa.Core;
namespace Mesa.Tests;
public class MessageTests
{
    [Fact] public void Table_distance_and_volume_agree() { for (int v = 0; v <= 100; v++) Assert.Equal(v, 100 * TableGeometry.Volume(TableGeometry.Radius(v / 100.0)), 1.0); }
    [Fact] public void Command_round_trips() { var c = new Command("eq", ChannelId.Chat, .5f, "x", [1, 2]); var r = Wire.Read<Command>(Wire.Write(c))!; Assert.Equal(c with { Gains = null }, r with { Gains = null }); Assert.Equal(c.Gains, r.Gains); }
    [Fact] public void Broken_line_is_ignored() => Assert.Null(Wire.Read<Command>("{ nope"));
    [Fact] public void Presets_fit_the_equalizer() => Assert.All(Presets.All, p => { Assert.Equal(5, p.Gains.Length); Assert.All(p.Gains, g => Assert.InRange(g, -12, 12)); });
    [Fact] public void Levels_survive_a_restart()
    {
        var f = Path.Combine(Directory.CreateTempSubdirectory("mesa-test").FullName, "s.json"); var s = new MesaState { Master = .4f, On = true }; s.Channels[ChannelId.Chat] = new(.3f, true, [1, 2, 3, 4, 5]);
        new StateStore(f).Save(s); var r = new StateStore(f).Load();
        Assert.True(r.On); Assert.Equal(.4f, r.Master); Assert.Equal(.3f, r.Channels[ChannelId.Chat].Volume); Assert.Equal([1, 2, 3, 4, 5], r.Channels[ChannelId.Chat].Gains);
        Directory.Delete(Path.GetDirectoryName(f)!, true);
    }
}
