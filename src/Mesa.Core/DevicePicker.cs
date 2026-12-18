namespace Mesa.Core;

public record OutputDevice(string Id, string Name);

/// <param name="Sink">Muted output that programs are sent to while the mixer plays their sound.</param>
/// <param name="Simple">True when there is no usable sink, so only volume and mute are possible.</param>
public record OutputPlan(OutputDevice? Headphones, OutputDevice? Sink, bool Simple);

public static class DevicePicker
{
    // Bluetooth call mode: opening it drops the headphones to low quality.
    public static bool IsCallMode(string name) => name.Contains("Hands-Free", StringComparison.OrdinalIgnoreCase);

    public static OutputPlan Pick(IReadOnlyList<OutputDevice> active, string? defaultId, string? preferredId)
    {
        var usable = active.Where(d => !IsCallMode(d.Name)).ToList();
        var headphones = usable.Find(d => d.Id == preferredId) ?? usable.Find(d => d.Id == defaultId) ?? usable.FirstOrDefault();
        // Muting the Windows default would silence every program that is not routed.
        var sink = headphones is null ? null : usable.Find(d => d.Id != headphones.Id && d.Id != defaultId);
        return new(headphones, sink, sink is null);
    }
}
