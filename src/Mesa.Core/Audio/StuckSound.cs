namespace Mesa.Core.Audio;

/// <summary>
/// Tells when the sound of Windows stands still, as it sometimes does after sleep: Windows takes no sound
/// from Roundtable, or takes it and plays none, while its sound engine does no work at all.
/// </summary>
public sealed class StuckSound
{
    /// <summary>Long enough to always see some work of a sound engine that plays, which Windows counts in steps of 15.6 ms.</summary>
    public const int Seconds = 5;
    const float Loud = .01f, Heard = .0005f;
    int seconds;
    TimeSpan since;

    /// <summary>Called once a second.</summary>
    /// <param name="taken">Windows asked Roundtable for sound in that second.</param>
    /// <param name="given">The loudest sound given to Windows.</param>
    /// <param name="played">The loudest sound on the meter of the output.</param>
    /// <param name="engineTime">Processor time used so far by the sound engine of Windows, or null when it cannot be read.</param>
    /// <returns>True once, when it has stood still for long enough.</returns>
    public bool Add(bool taken, float given, float played, Func<TimeSpan?> engineTime)
    {
        bool silent = !taken || (given >= Loud && played < Heard);
        // Without the time of the engine there is no proof, and restarting the sound of a working PC is worse than waiting.
        if (!silent || engineTime() is not { } time) { seconds = 0; return false; }
        if (seconds == 0 || time != since) { since = time; seconds = 1; return false; }
        if (++seconds <= Seconds) return false;
        seconds = 0;
        return true;
    }
}
