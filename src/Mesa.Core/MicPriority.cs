namespace Mesa.Core;

/// <summary>Which microphone Windows should use. Does nothing until the user orders them for the first time.</summary>
public sealed class MicPriority(MesaState state, Action save)
{
    // Windows picks a microphone by itself shortly after one comes or goes, so the choice is repeated a few times.
    const int Tries = 4;
    string connected = "";
    int left;

    /// <summary>Call about once a second. Returns the microphone to switch to, or null when nothing has to change.</summary>
    public string? Follow(IReadOnlyList<OutputDevice> active, string? current)
    {
        if (state.MicOrder.RemoveAll(d => DevicePicker.IsCable(d.Name)) > 0) save();
        var fresh = active.Where(d => state.MicOrder.All(o => o.Id != d.Id)).ToList();
        if (fresh.Count > 0)
        {
            // The first time, the one in use comes first and Bluetooth call mode last.
            if (state.MicOrder.Count == 0) fresh = [.. fresh.OrderBy(d => d.Id == current ? 0 : DevicePicker.IsCallMode(d.Name) ? 2 : 1)];
            state.MicOrder = [.. state.MicOrder, .. fresh];
            save();
        }
        var now = string.Join('|', active.Select(d => d.Id).Order(StringComparer.Ordinal));
        if (now != connected) { connected = now; left = Tries; }
        // A microphone chosen later in Windows stays until something is plugged, unplugged or reordered.
        if (!state.MicOrdered || left == 0) return null;
        left--;
        var best = state.MicOrder.Find(o => active.Any(d => d.Id == o.Id));
        return best is null || best.Id == current ? null : best.Id;
    }

    /// <summary>Makes a microphone more wanted than the one above it.</summary>
    public void Raise(string id)
    {
        var order = state.MicOrder.ToList();
        int i = order.FindIndex(d => d.Id == id);
        if (i < 1) return;
        (order[i - 1], order[i]) = (order[i], order[i - 1]);
        state.MicOrder = order;
        state.MicOrdered = true;
        left = Tries;
        save();
    }
}
