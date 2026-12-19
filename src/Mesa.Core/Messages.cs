using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace Mesa.Core;

/// <param name="Name">start, stop, quit, volume, mute, assign, output, outputup, autostart, clip, clips, theme, eq, noise, micmute, bind, resetkeys, pausekeys or rate. No channel means the volume of the headphones themselves.</param>
public record Command(string Name, ChannelId? Channel = null, float Value = 0, string? Text = null, float[]? Gains = null, string? Target = null);
public record ChannelView(ChannelId Id, float Volume, bool Muted, float Level, float[] Gains, float Noise = 0, bool NoiseFailed = false);
/// <param name="Saved">Grows by one with each clip, so the window knows when to look again.</param>
public record ClipView(bool On, bool Recording, int Saved, bool Saving = false);
public record EngineView(EngineStatus Status, bool On, OutputDevice? Headphones, IReadOnlyList<OutputDevice> Outputs, IReadOnlyList<ProgramInfo> Programs,
    ChannelView[] Channels, float Master, bool MasterMuted, string? Mic, bool MicMuted, string[] BusyKeys, Dictionary<string, string> Keys, string KeyNote, bool Simple = false, IReadOnlyList<OutputDevice>? Order = null, bool Autostart = false, ClipView? Clips = null);

public static class Wire
{
    static readonly JsonSerializerOptions Options = new() { Converters = { new JsonStringEnumConverter() } };
    public static string PipeName { get; } = "mesa-" + (OperatingSystem.IsWindows() ? WindowsIdentity.GetCurrent().User?.Value : Environment.UserName);
    public static string Write<T>(T message) => JsonSerializer.Serialize(message, Options);
    public static T? Read<T>(string line) { try { return JsonSerializer.Deserialize<T>(line, Options); } catch (JsonException) { return default; } }
}

/// <summary>Distance from the centre of the table and volume are the same thing.</summary>
public static class TableGeometry
{
    public const double Near = 105, Far = 245;
    public static double Radius(double volume) => Near + Math.Clamp(volume, 0, 1) * (Far - Near);
    public static double Volume(double radius) => Math.Clamp((radius - Near) / (Far - Near), 0, 1);
}
