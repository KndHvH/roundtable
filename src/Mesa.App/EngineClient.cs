using Mesa.Core;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
namespace Mesa.App;

/// <summary>Keeps the window connected to the engine and starts the engine when it is not running.</summary>
sealed class EngineClient
{
    readonly BlockingCollection<Command> outgoing = [];
    public volatile EngineView? Latest;
    public void Send(Command c) => outgoing.Add(c);
    public void Start() => new Thread(Run) { IsBackground = true }.Start();

    void Run()
    {
        while (true)
        {
            try
            {
                using var pipe = new NamedPipeClientStream(".", Wire.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                try { pipe.Connect(500); } catch (TimeoutException) { Launch(); pipe.Connect(5000); }
                using var writer = new StreamWriter(pipe, leaveOpen: true) { AutoFlush = true };
                using var reader = new StreamReader(pipe, leaveOpen: true);
                using var gone = new CancellationTokenSource();
                var sending = Task.Run(() => { try { foreach (var c in outgoing.GetConsumingEnumerable(gone.Token)) writer.WriteLine(Wire.Write(c)); } catch (Exception e) when (e is OperationCanceledException or IOException) { } });
                while (reader.ReadLine() is { } line) Latest = Wire.Read<EngineView>(line) ?? Latest;
                gone.Cancel();
                sending.Wait();
            }
            catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException) { }
            Latest = null;
            Thread.Sleep(1000);
        }
    }

    static void Launch()
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "Mesa.Engine.exe");
        if (File.Exists(exe)) Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false })?.Dispose();
    }
}
