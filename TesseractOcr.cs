using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

internal sealed class TesseractOcr
{
    private readonly string directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Tesseract");
    private readonly string executable;

    public TesseractOcr()
    {
        executable = Environment.OSVersion.Platform == PlatformID.Win32NT
            ? Path.Combine(directory, "tesseract.exe") : Path.Combine(directory, "bin", "tesseract");
        if (!File.Exists(executable) || !File.Exists(Path.Combine(directory, "tessdata", "eng.traineddata")))
            throw new InvalidOperationException(
                "The bundled Tesseract files are missing. Extract the complete PDFTextSave package.");
    }

    public string Recognize(byte[] image, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(executable,
            "stdin stdout --tessdata-dir tessdata -l eng --oem 1 --psm 3 -c tessedit_create_tsv=1 -c tessedit_create_txt=0") {
            WorkingDirectory = directory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        start.EnvironmentVariables["OMP_THREAD_LIMIT"] = "1";
        start.EnvironmentVariables["OMP_NUM_THREADS"] = "1";

        Process process;
        try { process = Process.Start(start); }
        catch (Win32Exception error)
        {
            throw new InvalidOperationException("Unable to start the bundled Tesseract engine. " + error.Message, error);
        }

        using (process)
        using (cancellation.Register(() => Converter.Stop(process)))
        {
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            try
            {
                using (var input = process.StandardInput.BaseStream)
                    input.Write(image, 0, image.Length);
            }
            catch (IOException)
            {
                if (cancellation.IsCancellationRequested)
                {
                    process.WaitForExit();
                    cancellation.ThrowIfCancellationRequested();
                }
                if (!process.WaitForExit(1000))
                {
                    Converter.Stop(process);
                    process.WaitForExit();
                    throw;
                }
            }

            process.WaitForExit();
            cancellation.ThrowIfCancellationRequested();
            if (process.ExitCode != 0)
            {
                string details = errors.GetAwaiter().GetResult().Trim();
                throw new InvalidOperationException(details.Length > 0 ? "Tesseract: " + details
                    : String.Format("The bundled Tesseract engine exited with code 0x{0:X8}. Check that all files were extracted.", process.ExitCode));
            }

            return ReadLayout(output.GetAwaiter().GetResult());
        }
    }

    internal static string ReadLayout(string tsv)
    {
        var output = new StringBuilder();
        Line previous = null;
        Line current = null;
        using (var reader = new StringReader(tsv))
        {
            if (reader.ReadLine() != "level\tpage_num\tblock_num\tpar_num\tline_num\tword_num\tleft\ttop\twidth\theight\tconf\ttext")
                throw new InvalidDataException("Tesseract did not return page layout data.");

            string row;
            while ((row = reader.ReadLine()) != null)
            {
                if (!row.StartsWith("4\t", StringComparison.Ordinal) &&
                    !row.StartsWith("5\t", StringComparison.Ordinal)) continue;

                var fields = row.Split(new[] { '\t' }, 12);
                if (fields.Length != 12)
                    throw new InvalidDataException("Tesseract returned incomplete page layout data.");
                if (fields[0] == "4")
                {
                    AppendLine(output, ref previous, current);
                    current = new Line {
                        Paragraph = fields[1] + "/" + fields[2] + "/" + fields[3],
                        Left = int.Parse(fields[6], CultureInfo.InvariantCulture),
                        Top = int.Parse(fields[7], CultureInfo.InvariantCulture),
                        Height = int.Parse(fields[9], CultureInfo.InvariantCulture)
                    };
                }
                else if (current != null && !String.IsNullOrWhiteSpace(fields[11]))
                {
                    if (current.Text.Length > 0) current.Text.Append(' ');
                    current.Text.Append(fields[11]);
                }
            }
        }
        AppendLine(output, ref previous, current);
        return output.ToString();
    }

    private static void AppendLine(StringBuilder output, ref Line previous, Line current)
    {
        if (current == null || current.Text.Length == 0) return;
        if (previous != null)
        {
            output.AppendLine();
            if (previous.Paragraph != current.Paragraph && !IsWrappedContinuation(previous, current))
                output.AppendLine();
        }
        output.Append(current.Text);
        previous = current;
    }

    private static bool IsWrappedContinuation(Line previous, Line current)
    {
        // Tesseract can put the short last line of a paragraph in a separate block.
        // Keep the line break when both lines align and have normal body-text spacing.
        int height = Math.Max(previous.Height, current.Height);
        int gap = current.Top - (previous.Top + previous.Height);
        char ending = previous.Text[previous.Text.Length - 1];
        return current.Height >= height * 0.65 &&
            previous.Height >= height * 0.65 &&
            gap >= 0 && gap <= height * 0.95 &&
            Math.Abs(current.Left - previous.Left) <= height * 0.25 &&
            char.IsLower(current.Text[0]) && ".!?:;".IndexOf(ending) < 0;
    }

    private sealed class Line
    {
        public string Paragraph;
        public int Left;
        public int Top;
        public int Height;
        public readonly StringBuilder Text = new StringBuilder();
    }
}
