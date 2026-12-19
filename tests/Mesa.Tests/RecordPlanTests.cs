using Mesa.Core;
using Mesa.Core.Clips;
namespace Mesa.Tests;

public class RecordPlanTests
{
    static readonly (uint, string)? Game = (7u, "game");

    [Fact] public void Without_a_game_only_always_records()
    {
        Assert.Null(new RecordTargets().Next(null, false));
        Assert.Equal(RecordTargets.Desktop, new RecordTargets().Next(null, true));
        Assert.Equal(Game, new RecordTargets().Next(Game, true));
    }
    [Theory] [InlineData(true)] [InlineData(false)]
    public void A_game_that_is_loading_is_waited_for(bool always)
    {
        var t = new RecordTargets(); t.Next(Game, always);
        for (int i = 0; i < RecordTargets.Patience; i++) Assert.Equal(Game, t.Next(null, always));
        Assert.Equal(always ? RecordTargets.Desktop : null, t.Next(null, always));
    }
    [Fact] public void Turning_off_forgets_the_game() { var t = new RecordTargets(); t.Next(Game, false); t.Forget(); Assert.Null(t.Next(null, false)); }

    [Fact] public void A_locked_screen_does_not_use_up_the_encoders()
    {
        var p = new EncoderPlan(3); long now = 0;
        for (int i = 0; i < 50; i++) { p.Ended("[Parsed_ddagrab_0 @ 00] Desktop duplication access denied", 900, now); Assert.False(p.CanStart(now)); now += 15000; Assert.True(p.CanStart(now)); }
        Assert.Equal(0, p.Encoder); Assert.True(p.Blocked);
        Assert.False(p.Running(1000)); Assert.True(p.Running(6000)); Assert.False(p.Blocked);
    }
    [Fact] public void A_missing_encoder_moves_to_the_next()
    {
        var p = new EncoderPlan(2);
        p.Ended("Cannot load nvcuda.dll", 300, 0); Assert.Equal(1, p.Encoder); Assert.True(p.CanStart(0));
        p.Ended("no amf", 300, 0); Assert.False(p.CanStart(99999)); p.Reset(); Assert.True(p.CanStart(0));
    }
    [Fact] public void Ending_after_a_while_starts_again_at_once() { var p = new EncoderPlan(1); p.Ended("AcquireNextFrame failed: 887a0026", 60000, 5); Assert.True(p.CanStart(5)); }

    [Fact] public void Older_settings_keep_three_minutes_and_games_only()
    {
        var s = Wire.Read<MesaState>("{\"Clips\":true}")!;
        Assert.True(s.Clips); Assert.False(s.ClipsAlways); Assert.Equal(180, s.ClipSeconds);
        Assert.Equal(180, ClipLength.Valid(7)); Assert.Equal(15, ClipLength.Valid(15));
        Assert.Equal(["15 seconds", "30 seconds", "1 minute", "3 minutes", "5 minutes"], ClipLength.Choices.Select(ClipLength.Say));
    }
}
