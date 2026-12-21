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
    readonly NoiseTuner? tuner;

    DeepFilter(NoiseTuner? tuner = null)
    {
        this.tuner = tuner;
        var model = Path.Combine(AppContext.BaseDirectory, "DeepFilterNet3_onnx.tar.gz");
        // The library ends the whole process when the model is missing, so check first.
        if (!File.Exists(model)) throw new FileNotFoundException("noise model", model);
        state = df_create(model, tuner is null ? 100 : NoiseTuner.MostInVoice, 0);
        if (state == 0 || df_get_frame_length(state) != 480) throw new InvalidOperationException("noise filter did not load");
    }
    /// <summary>Voice chat is mono, so one filter is enough. Other channels keep left and right.</summary>
    public static NoiseStage Create(bool mono) => new(mono ? [new DeepFilter()] : [new DeepFilter(), new DeepFilter()]);
    /// <summary>For a microphone. Finds the right strength by itself, so <see cref="NoiseStage.SetStrength"/> does nothing lasting.</summary>
    public static NoiseStage CreateAutomatic() => new([new DeepFilter(new NoiseTuner())]);
    public void SetStrength(float s) => df_set_atten_lim(state, s >= .99f ? 100 : 6 + s * 34);
    public void Process(ReadOnlySpan<float> input, Span<float> output) 
    {
        float snr;
        fixed (float* i = input, o = output) snr = df_process_frame(state, i, o);
        // The filter looks ahead, so this is in time for the sound it was chosen for.
        if (tuner is not null) df_set_atten_lim(state, tuner.Next(input, snr));
    }
    public void Dispose() { if (state != 0) df_free(state); state = 0; }
}
