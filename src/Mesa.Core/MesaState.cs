namespace Mesa.Core;

/// <summary>Everything needed to put Windows back as it was, plus what the user chose.</summary>
public sealed class MesaState
{
    /// <summary>Program name to its previous output for each Windows role. Empty text means the Windows default.</summary>
    public Dictionary<string, string[]> PreviousRoutes { get; set; } = [];
    public string? SinkId { get; set; }
    public bool SinkWasMuted { get; set; }
    /// <summary>Windows volume of each program before it was changed.</summary>
    public Dictionary<string, SavedLevel> PreviousLevels { get; set; } = [];
    /// <summary>Every output seen so far, most wanted first.</summary>
    public List<OutputDevice> OutputOrder { get; set; } = [];
    /// <summary>The output that last carried muted programs.</summary>
    public string? LastSinkId { get; set; }
    /// <summary>Only read from older files, to start the order.</summary>
    public string? PreferredOutputId { get; set; }
    /// <summary>Every microphone seen so far, most wanted first.</summary>
    public List<OutputDevice> MicOrder { get; set; } = [];
    /// <summary>Whether the user put the microphones in order. Until then Windows decides alone.</summary>
    public bool MicOrdered { get; set; }
    /// <summary>A null channel means the user asked to leave that program alone.</summary>
    public Dictionary<string, ChannelId?> Choices { get; set; } = [];

    /// <summary>Whether the mixer was on when last used, so it can come back by itself.</summary>
    public bool On { get; set; }
    /// <summary>Whether the last minutes of a game are kept for clips.</summary>
    public bool Clips { get; set; } = true;
    /// <summary>Shortcuts the user changed. Empty until the first change.</summary>
    public Dictionary<string, string> Keys { get; set; } = [];
    /// <summary>Channel volumes of each output. Mutes are shared by all of them.</summary>
    public Dictionary<string, Dictionary<ChannelId, float>> OutputVolumes { get; set; } = [];
    public Dictionary<ChannelId, SavedChannel> Channels { get; set; } = [];

    [System.Text.Json.Serialization.JsonIgnore]
    public bool NeedsRestore => SinkId is not null || PreviousRoutes.Count > 0 || PreviousLevels.Count > 0;
}
public record SavedLevel(string DeviceId, float Volume, bool Muted);
public record SavedChannel(float Volume, bool Muted, float[] Gains, float Noise = 0);
