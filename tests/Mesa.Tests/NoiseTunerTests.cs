using Mesa.Core.Audio;
namespace Mesa.Tests;
public class NoiseTunerTests
{
    static float[] Level(float db) { var b = new float[480]; Array.Fill(b, MathF.Pow(10, db / 20)); return b; }
    static float Feed(NoiseTuner t, float db, float snr, int blocks) { float last = 0; for (int i = 0; i < blocks; i++) last = t.Next(Level(db), snr); return last; }
    static void Room(NoiseTuner t, float noise, float voice) { for (int i = 0; i < 5; i++) { Feed(t, noise, -15, 300); Feed(t, voice, 20, 300); } }

    [Fact] public void Voice_in_a_quiet_room_is_barely_touched() { var t = new NoiseTuner(); Room(t, -70, -25); Assert.Equal(NoiseTuner.LeastInVoice, Feed(t, -25, 20, 1)); }
    [Fact] public void A_louder_room_is_cleaned_more_but_never_too_much() { var a = new NoiseTuner(); var b = new NoiseTuner(); Room(a, -60, -25); Room(b, -40, -25); Assert.True(a.InVoice < b.InVoice); Assert.Equal(NoiseTuner.MostInVoice, b.InVoice); }
    [Fact] public void Pauses_are_cleaned_fully() { var t = new NoiseTuner(); Room(t, -50, -25); Assert.Equal(NoiseTuner.Pause, Feed(t, -50, -15, 200)); }
    [Fact] public void Opens_on_the_first_block_of_a_word() { var t = new NoiseTuner(); Room(t, -50, -25); Feed(t, -50, -15, 200); Assert.True(Feed(t, -25, 10, 1) <= NoiseTuner.MostInVoice); }
    [Fact] public void A_word_taken_for_noise_for_a_moment_is_not_cut() { var t = new NoiseTuner(); Room(t, -50, -25); Assert.True(Feed(t, -25, -15, 30) <= NoiseTuner.MostInVoice); }
    [Fact] public void Being_muted_does_not_count_as_a_quiet_room() { var t = new NoiseTuner(); Room(t, -50, -25); float before = t.InVoice; Feed(t, -200, -15, 3000); Assert.Equal(before, t.InVoice); }
    [Fact] public void Starts_gently() => Assert.True(new NoiseTuner().Next(Level(-30), -15) <= NoiseTuner.MostInVoice);
}
