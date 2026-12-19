using System.Text.Json;
using System.Text.Json.Serialization;
namespace Mesa.Core;

public sealed class StateStore(string path)
{
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public MesaState Load()
    {
        if (!File.Exists(path)) return new();
        try
        {
            if (JsonSerializer.Deserialize<MesaState>(File.ReadAllText(path), Options) is { } s)
            {
                s.PreviousRoutes ??= [];
                s.Choices ??= [];
                s.Channels ??= [];
                s.Keys ??= [];
                s.MicOrder ??= [];
                return s;
            }
        }
        catch (JsonException) { }
        File.Copy(path, path + ".bad", true);
        return new();
    }

    /// <summary>Writes to a temporary file first, so a crash midway cannot lose the previous state.</summary>
    public void Save(MesaState state)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp = path + ".tmp";
        using (var f = new FileStream(temp, FileMode.Create))
        {
            JsonSerializer.Serialize(f, state, Options);
            f.Flush(true);
        }
        File.Move(temp, path, true);
    }
}
