namespace Mesa.Core;

/// <summary>Everything needed to put Windows back as it was, plus what the user chose.</summary>
public sealed class MesaState
{
    /// <summary>Program name to its previous output for each Windows role. Empty text means the Windows default.</summary>
    public Dictionary<string, string[]> PreviousRoutes { get; set; } = [];
    public string? SinkId { get; set; }
    public bool SinkWasMuted { get; set; }
    public string? PreferredOutputId { get; set; }
    /// <summary>A null channel means the user asked to leave that program alone.</summary>
    public Dictionary<string, ChannelId?> Choices { get; set; } = [];

    /// <summary>Whether the mixer was on when last used, so it can come back by itself.</summary>
    public bool On { get; set; }
    public float Master { get; set; } = 1;
    /// <summary>Shortcuts the user changed. Empty until the first change.</summary>
    public Dictionary<string, string> Keys { get; set; } = [];
    public Dictionary<ChannelId, SavedChannel> Channels { get; set; } = [];

    [System.Text.Json.Serialization.JsonIgnore]
    public bool NeedsRestore => SinkId is not null || PreviousRoutes.Count > 0;
}
public record SavedChannel(float Volume, bool Muted, float[] Gains, float Noise = 0);
