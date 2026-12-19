namespace Mesa.Core;

public record OutputDevice(string Id, string Name);

/// <summary>Tells the devices a person can use from the ones that only serve the app.</summary>
public static class DevicePicker
{
    // Bluetooth call mode: opening it drops the headphones to low quality.
    public static bool IsCallMode(string name) => name.Contains("Hands-Free", StringComparison.OrdinalIgnoreCase);
    /// <summary>The virtual cable programs are sent to. It makes no sound, so it is never offered as an output or a microphone.</summary>
    public static bool IsCable(string name) => name.Contains("VB-Audio Virtual Cable", StringComparison.OrdinalIgnoreCase);
    public static bool IsReal(string name) => !IsCallMode(name) && !IsCable(name);
    /// <summary>Newer drivers add a second entry with 16 channels. The plain one is enough.</summary>
    public static OutputDevice? Cable(IEnumerable<OutputDevice> outputs) => outputs.Where(d => IsCable(d.Name)).MinBy(d => d.Name.Contains("16"));
}
