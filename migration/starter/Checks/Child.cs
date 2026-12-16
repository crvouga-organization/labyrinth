using System.Diagnostics;
using static Labyrinth.Migration.Starter.Local;

namespace StarterChecks;

internal sealed class Child : IDisposable
{
    private readonly Process process;
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);
    internal int Id => process.Id;

    internal static ProcessStartInfo Command(string program, string directory, params string[] args)
    {
        var info = new ProcessStartInfo(program)
        {
            WorkingDirectory = directory, UseShellExecute = false, RedirectStandardInput = true
        };
        info.Environment.Clear();
        foreach (var arg in args) info.ArgumentList.Add(arg);
        return info;
    }

    internal Child(ProcessStartInfo start, string home)
    {
        start.Environment["HOME"] = home;
        start.Environment["TMPDIR"] = home;
        start.Environment["DOTNET_ROOT"] = Environment.GetEnvironmentVariable("DOTNET_ROOT")!;
        start.Environment["DOTNET_PROCESSOR_COUNT"] = "2";
        start.Environment["DOTNET_EnableDiagnostics"] = "0";
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        process = Process.Start(start) ?? throw new IOException("Could not start test process.");
    }

    internal string? Line() => process.StandardOutput.ReadLineAsync().WaitAsync(Limit).GetAwaiter().GetResult();

    internal void EndInput(byte[]? bytes = null)
    {
        if (bytes != null) process.StandardInput.BaseStream.Write(bytes);
        process.StandardInput.Close();
    }

    internal string Finish(int expected = 0, string? diagnostic = null)
    {
        if (!process.WaitForExit(Limit)) throw new TimeoutException("Private probe timed out.");
        string errors = process.StandardError.ReadToEnd();
        if (process.ExitCode != expected)
            throw new InvalidDataException($"Expected exit {expected}, got {process.ExitCode}. {errors}");
        Require(expected != 0 || errors.Length == 0);
        if (diagnostic != null) Require(errors.Contains(diagnostic, StringComparison.Ordinal));
        return process.StandardOutput.ReadToEnd();
    }

    public void Dispose()
    {
        if (!process.HasExited)
        {
            process.Kill(entireProcessTree: true);
            Require(process.WaitForExit(Limit));
        }
        process.Dispose();
    }
}
