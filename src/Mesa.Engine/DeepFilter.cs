using Mesa.Core.Audio;
using System.Runtime.InteropServices;
namespace Mesa.Engine;

sealed unsafe partial class DeepFilter : INoiseFilter
{
    [LibraryImport("df", StringMarshalling = StringMarshalling.Utf8)] private static partial nint df_create(string model, float limitDb, nint logLevel);
    [LibraryImport("df")] private static partial void df_free(nint state);
    [LibraryImport("df")] private static partial nuint df_get_frame_length(nint state);
    [LibraryImport("df")] private static partial void df_set_atten_lim(nint state, float db);
    [LibraryImport("df")] private static partial float df_process_frame(nint state, float* input, float* output);
    nint state;

    DeepFilter()
    {
        var model = Path.Combine(AppContext.BaseDirectory, "DeepFilterNet3_onnx.tar.gz");
        // The library ends the whole process when the model is missing, so check first.
        if (!File.Exists(model)) throw new FileNotFoundException("noise model", model);
        state = df_create(model, 100, 0);
        if (state == 0 || df_get_frame_length(state) != 480) throw new InvalidOperationException("noise filter did not load");
    }
    /// <summary>Voice chat is mono, so one filter is enough. Other channels keep left and right.</summary>
    public static NoiseStage Create(bool mono) => new(mono ? [new DeepFilter()] : [new DeepFilter(), new DeepFilter()]);
    public void SetStrength(float s) => df_set_atten_lim(state, s >= .99f ? 100 : 6 + s * 34);
    public void Process(ReadOnlySpan<float> input, Span<float> output) { fixed (float* i = input, o = output) df_process_frame(state, i, o); }
    public void Dispose() { if (state != 0) df_free(state); state = 0; }
}
