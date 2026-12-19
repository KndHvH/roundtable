namespace Mesa.Core;

public record OutputDevice(string Id, string Name);

/// <param name="Sink">Muted output that programs are sent to while the mixer plays their sound.</param>
/// <param name="Simple">True when programs play straight to the chosen output, so only volume and mute are possible. The sink is then that same output.</param>
public record OutputPlan(OutputDevice? Headphones, OutputDevice? Sink, bool Simple);

public static class DevicePicker
{
    // Bluetooth call mode: opening it drops the headphones to low quality.
    public static bool IsCallMode(string name) => name.Contains("Hands-Free", StringComparison.OrdinalIgnoreCase);

    public static OutputPlan Pick(IReadOnlyList<OutputDevice> active, string? defaultId, string? preferredId, string? lastSinkId = null)
    {
        var usable = active.Where(d => !IsCallMode(d.Name)).ToList();
        var headphones = usable.Find(d => d.Id == preferredId) ?? usable.Find(d => d.Id == defaultId) ?? usable.FirstOrDefault();
        // Muting the Windows default would silence every program that is not routed.
        var candidates = usable.Where(d => d.Id != headphones?.Id && d.Id != defaultId).ToList();
        // The least wanted output, unless one already does this job.
        var sink = candidates.Find(d => d.Id == lastSinkId) ?? candidates.LastOrDefault();
        bool simple = sink is null;
        // The only other output is the one the user wants to hear, or the usual sink is all there is until the headphones connect: use it directly.
        if (simple && headphones is not null && ((headphones.Id != defaultId && usable.Count > 1) || headphones.Id == lastSinkId)) sink = headphones;
        return new(headphones, sink, simple);
    }
}
