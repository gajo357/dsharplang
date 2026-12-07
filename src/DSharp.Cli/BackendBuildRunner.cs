using System.ComponentModel;
using System.Diagnostics;
using System.Text;

// Backend output is spooled until its exit is known: successful builds keep the
// existing output, while failures expose only an explicit bounded excerpt.
internal static class BackendBuildRunner
{
    private const int FailureLimit = 256 * 1024;
    private const string Failure = "DS0002: Backend build failed; generated output may be incomplete.";

    internal static async Task<int> RunAsync(ProcessStartInfo start, bool showOutput, Stream output, Stream error)
    {
        start.UseShellExecute = false;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        using var stdout = TemporaryOutput();
        using var stderr = TemporaryOutput();

        Process? process;
        try { process = Process.Start(start); }
        catch (Win32Exception)
        {
            await WriteTextAsync(error, Failure + Environment.NewLine);
            return 1;
        }
        if (process is null)
        {
            await WriteTextAsync(error, Failure + Environment.NewLine);
            return 1;
        }

        using (process)
        {
            var stdoutPump = PumpAsync(process.StandardOutput.BaseStream, stdout);
            var stderrPump = PumpAsync(process.StandardError.BaseStream, stderr);
            await Task.WhenAll(stdoutPump, stderrPump, process.WaitForExitAsync());
            stdout.Position = 0;
            stderr.Position = 0;
            if (process.ExitCode == 0)
            {
                await stdout.CopyToAsync(output);
                await stderr.CopyToAsync(error);
                return 0;
            }

            await WriteTextAsync(error, Failure + Environment.NewLine);
            if (showOutput)
            {
                await WriteExcerptAsync(error, stdout, "stdout");
                await WriteExcerptAsync(error, stderr, "stderr");
            }
            return 1;
        }
    }

    private static FileStream TemporaryOutput()
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite, Share = FileShare.Read,
            BufferSize = 81920, Options = FileOptions.Asynchronous | FileOptions.DeleteOnClose
        };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        return new FileStream(Path.Combine(Path.GetTempPath(), "dsharp-backend-" + Guid.NewGuid().ToString("N") + ".tmp"), options);
    }

    private static async Task PumpAsync(Stream input, Stream destination)
    {
        var buffer = new byte[81920];
        Exception? writeFailure = null;
        int count;
        while ((count = await input.ReadAsync(buffer)) != 0)
        {
            if (writeFailure is not null) continue; // Still drain the child if the spool fails.
            try { await destination.WriteAsync(buffer.AsMemory(0, count)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { writeFailure = error; }
        }
        if (writeFailure is not null) throw writeFailure;
        await destination.FlushAsync();
    }

    private static async Task WriteExcerptAsync(Stream destination, FileStream source, string label)
    {
        await WriteTextAsync(destination, "--- backend " + label + " ---" + Environment.NewLine);
        var remaining = FailureLimit;
        var buffer = new byte[8192];
        while (remaining > 0)
        {
            var count = await source.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, remaining)));
            if (count == 0) break;
            await destination.WriteAsync(buffer.AsMemory(0, count));
            remaining -= count;
        }
        await WriteTextAsync(destination, Environment.NewLine);
        if (source.Length > FailureLimit)
            await WriteTextAsync(destination, "[backend " + label + " truncated]" + Environment.NewLine);
    }

    private static Task WriteTextAsync(Stream destination, string text) =>
        destination.WriteAsync(Encoding.UTF8.GetBytes(text)).AsTask();
}
