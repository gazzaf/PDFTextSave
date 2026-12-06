using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

internal sealed class WindowsOcr : IDisposable
{
    private readonly Process worker;
    private readonly CancellationToken cancellation;
    private readonly CancellationTokenRegistration registration;
    private readonly Task<string> errors;

    public WindowsOcr(CancellationToken cancellation)
    {
        this.cancellation = cancellation;
        string script;
        using (var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Recognize.ps1")))
            script = reader.ReadToEnd();
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            "-NoLogo -NoProfile -NonInteractive -EncodedCommand " +
            Convert.ToBase64String(Encoding.Unicode.GetBytes(script))) {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        worker = Process.Start(start);
        registration = cancellation.Register(() => Converter.Stop(worker));
        errors = worker.StandardError.ReadToEndAsync();
    }

    public string Recognize(byte[] image)
    {
        cancellation.ThrowIfCancellationRequested();
        try
        {
            worker.StandardInput.WriteLine(Convert.ToBase64String(image));
            string line = worker.StandardOutput.ReadLine();
            cancellation.ThrowIfCancellationRequested();
            if (line != null && line.StartsWith("TEXT ", StringComparison.Ordinal))
                return Encoding.UTF8.GetString(Convert.FromBase64String(line.Substring(5)));
        }
        catch (IOException)
        {
            cancellation.ThrowIfCancellationRequested();
        }
        if (!worker.WaitForExit(1000)) Converter.Stop(worker);
        worker.WaitForExit();
        cancellation.ThrowIfCancellationRequested();
        string error = errors.GetAwaiter().GetResult().Trim();
        throw new InvalidOperationException(error.Length > 0 ? error : "Windows OCR did not return text for the page.");
    }

    public void Dispose()
    {
        Converter.Stop(worker);
        worker.WaitForExit();
        registration.Dispose();
        worker.Dispose();
    }
}
