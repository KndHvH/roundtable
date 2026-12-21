using Mesa.Core.Audio;
namespace Mesa.Tests;

public class StuckSoundTests
{
    static readonly TimeSpan Still = TimeSpan.FromSeconds(1278.3);
    static int When(StuckSound s, Func<int, (bool Taken, float Given, float Played, TimeSpan? Time)> second, int seconds = 20)
    {
        for (int i = 0; i < seconds; i++) { var x = second(i); if (s.Add(x.Taken, x.Given, x.Played, () => x.Time)) return i; }
        return -1;
    }

    [Fact] public void Sound_given_but_not_played_by_an_engine_standing_still_is_stuck() =>
        Assert.Equal(StuckSound.Seconds, When(new(), _ => (true, .3f, 0, Still)));

    [Fact] public void Sound_no_longer_taken_is_stuck_too() =>
        Assert.Equal(StuckSound.Seconds, When(new(), _ => (false, 0, 0, Still)));

    [Fact] public void An_engine_that_works_now_and_then_is_not_stuck() =>
        // Windows counts in steps of 15.6 ms, so a working engine can show no work for a second or two.
        Assert.Equal(-1, When(new(), i => (true, .3f, 0, Still + TimeSpan.FromMilliseconds(15.625 * (i / 3)))));

    [Fact] public void Played_sound_or_silence_is_never_stuck()
    {
        Assert.Equal(-1, When(new(), _ => (true, .3f, .2f, Still)));
        Assert.Equal(-1, When(new(), _ => (true, 0, 0, Still)));
    }

    [Fact] public void Without_the_time_of_the_engine_nothing_happens() =>
        Assert.Equal(-1, When(new(), _ => (false, 0, 0, null)));

    [Fact] public void A_second_with_sound_starts_over_and_it_tells_only_once()
    {
        var s = new StuckSound();
        Assert.Equal(-1, When(s, _ => (true, .3f, 0, Still), StuckSound.Seconds));
        Assert.Equal(-1, When(s, _ => (true, .3f, .2f, Still), 1));
        Assert.Equal(StuckSound.Seconds, When(s, _ => (true, .3f, 0, Still)));
        Assert.Equal(StuckSound.Seconds, When(s, _ => (true, .3f, 0, Still)));
    }
}
