using Mesa.Core;
using System.IO.Pipes;
namespace Mesa.Engine;

/// <summary>Talks to the window. Only the same Windows user can connect, and nothing is sent without a window.</summary>
sealed class PipeServer(Func<EngineView> view, Action<Command> onCommand, Action<string> log)
{
    public void Start() => new Thread(Run) { IsBackground = true, Name = "pipe" }.Start();

    void Run()
    {
        while (true)
            try
            {
                using var pipe = new NamedPipeServerStream(Wire.PipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                pipe.WaitForConnection();
                using var reader = new StreamReader(pipe, leaveOpen: true);
                using var writer = new StreamWriter(pipe, leaveOpen: true) { AutoFlush = true };
                var reading = Task.Run(async () => { while (await reader.ReadLineAsync() is { } line) if (Wire.Read<Command>(line) is { } c) onCommand(c); });
                while (!reading.IsCompleted) { writer.WriteLine(Wire.Write(view())); Thread.Sleep(66); }
            }
            catch (IOException) { }
            catch (Exception e) { log("pipe: " + e.Message); Thread.Sleep(1000); }
    }
}
