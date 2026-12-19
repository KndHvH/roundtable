namespace Mesa.Core.Clips;

/// <summary>How far back a clip goes. The seconds after the key press come on top.</summary>
public static class ClipLength
{
    public const int Default = 180;
    public static readonly int[] Choices = [15, 30, 60, 180, 300];
    public static int Valid(int seconds) => Choices.Contains(seconds) ? seconds : Default;
    public static string Say(int seconds) => seconds < 60 ? $"{seconds} seconds" : seconds == 60 ? "1 minute" : $"{seconds / 60} minutes";
}

/// <summary>Decides what is recorded: the game, or the main screen when recording never stops.</summary>
public sealed class RecordTargets
{
    /// <summary>Games often close and reopen their sound while loading.</summary>
    public const int Patience = 15;
    public static readonly (uint Pid, string Name) Desktop = (0, "Desktop");
    (uint Pid, string Name)? last;
    int absent;
    /// <summary>Call about once a second. Null means nothing to record.</summary>
    public (uint Pid, string Name)? Next((uint Pid, string Name)? game, bool always)
    {
        if (game is not null) { absent = 0; return last = game; }
        if (last is not null && ++absent <= Patience) return last;
        last = null;
        return always ? Desktop : null;
    }
    public void Forget() { last = null; absent = 0; }
}

/// <summary>Which encoder to use, and when to try again after the recorder ended by itself.</summary>
public sealed class EncoderPlan(int encoders)
{
    const long Early = 5000;
    int fails;
    long until;
    public int Encoder { get; private set; }
    /// <summary>Windows does not let the screen be recorded at the moment, as on the lock screen.</summary>
    public bool Blocked => fails > 0;
    public bool CanStart(long now) => now >= until && Encoder < encoders;
    public void Reset() { Encoder = fails = 0; until = 0; }

    public void Ended(string error, long ran, long now)
    {
        if (ran >= Early) { fails = 0; return; }
        // The graphics card is not to blame for a blocked screen, so its encoder is kept.
        if (!IsBlocked(error)) { Encoder++; return; }
        until = now + Math.Min(15, 1 << Math.Min(++fails, 4)) * 1000;
    }
    /// <returns>True when recording works again after it was blocked.</returns>
    public bool Running(long ran) { if (!Blocked || ran < Early) return false; fails = 0; return true; }
    static bool IsBlocked(string error) => new[] { "Desktop duplication", "AcquireNextFrame", "output pad on Parsed_ddagrab" }.Any(s => error.Contains(s, StringComparison.OrdinalIgnoreCase));
}
