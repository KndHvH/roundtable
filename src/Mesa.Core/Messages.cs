using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace Mesa.Core;

/// <param name="Name">start, stop, quit, volume, mute, assign, output, outputup, micup, autostart, clip, clips (0 off, 1 games, 2 always), cliplength, theme, eq, noise, micnoise, michear, micmute, bind, resetkeys, pausekeys or rate. No channel means the volume of the headphones themselves.</param>
public record Command(string Name, ChannelId? Channel = null, float Value = 0, string? Text = null, float[]? Gains = null, string? Target = null);
public record ChannelView(ChannelId Id, float Volume, bool Muted, float Level, float[] Gains, float Noise = 0, bool NoiseFailed = false);
/// <param name="Saved">Grows by one with each clip, so the window knows when to look again.</param>
public record ClipView(bool On, bool Recording, int Saved, bool Saving = false, bool Always = false, int Seconds = Mesa.Core.Clips.ClipLength.Default);
/// <param name="Order">Every known microphone, most wanted first.</param>
public record MicList(IReadOnlyList<OutputDevice> Order, string[] Connected, string? Current);
/// <param name="Levels">How loud each captured program is, by name.</param>
public record EngineView(EngineStatus Status, bool On, OutputDevice? Headphones, IReadOnlyList<OutputDevice> Outputs, IReadOnlyList<ProgramInfo> Programs,
    ChannelView[] Channels, float Master, bool MasterMuted, string? Mic, bool MicMuted, string[] BusyKeys, Dictionary<string, string> Keys, string KeyNote, IReadOnlyList<OutputDevice>? Order = null, bool Autostart = false, ClipView? Clips = null, Dictionary<string, float>? Levels = null, MicList? Mics = null, float MicNoise = 0, bool MicNoiseFailed = false, bool MicHeard = false, string MicHearNote = "");

public static class Wire
{
    static readonly JsonSerializerOptions Options = new() { Converters = { new JsonStringEnumConverter() } };
    static string? User => OperatingSystem.IsWindows() ? WindowsIdentity.GetCurrent().User?.Value : Environment.UserName;
    public static string PipeName { get; } = "roundtable-" + User;
    /// <summary>Where the app listened while it was called Mesa.</summary>
    public static string LegacyPipeName { get; } = "mesa-" + User;
    public static string Write<T>(T message) => JsonSerializer.Serialize(message, Options);
    public static T? Read<T>(string line) { try { return JsonSerializer.Deserialize<T>(line, Options); } catch (JsonException) { return default; } }
}

/// <summary>Distance from the centre of the table and volume are the same thing.</summary>
public static class TableGeometry
{
    public const double Near = 105, Far = 245;
    public static double Radius(double volume) => Near + Math.Clamp(volume, 0, 1) * (Far - Near);
    /// <summary>How far a sound ring opens, from 0 to 1. Follows decibels, as the ear does, so quiet sound is seen too.</summary>
    public static float Ring(float level) => level <= 0 ? 0 : Math.Clamp(1 + 20 * MathF.Log10(level) / 50, 0, 1);
    public static double Volume(double radius) => Math.Clamp((radius - Near) / (Far - Near), 0, 1);
}
