using HackthonSpurs.Resources;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using HackthonSpurs.Documents.Storage;

namespace HackthonSpurs.Worker.Ocr.Rendering;

/// <summary>Classify conversion failures without exposing file contents.</summary>
/// <param name="code">Public failure identifier.</param>
internal sealed class RenderFailure(string code) : Exception(code);

internal static class DocumentRenderer
{
    /// <summary>Lay out the original and rasterize all pages before the first billable request.</summary>
    /// <param name="bytes">Hash-verified original bytes.</param>
    /// <param name="media">Verified original MIME type.</param>
    /// <param name="dir">Private per-job scratch directory owned by the caller.</param>
    /// <param name="ct">Overall job deadline or host shutdown.</param>
    internal static async Task<string[]> RenderAsync(byte[] bytes, string media, string dir, CancellationToken ct)
    {
        var ext = OcrFormats.Extension(media) ?? throw new RenderFailure(Errors.UnsupportedDocument.Code);
        if (media is Media.Word or Media.Workbook or Media.Slides) OfficePreflight.RequireSafe(bytes, media, ct);
        var source = Path.Combine(dir, RenderSettings.SourceStem + ext);
        await File.WriteAllBytesAsync(source, bytes, ct);
        var pdf = Path.Combine(dir, RenderSettings.SourceStem + RenderSettings.PdfSuffix);
        if (ext != RenderSettings.PdfSuffix)
        {
            // For TXT/CSV print the literal text, not executable spreadsheet formulas.
            var profile = Path.Combine(dir, RenderSettings.ProfileDir, RenderSettings.UserDir);
            Directory.CreateDirectory(profile);
            await File.WriteAllTextAsync(Path.Combine(profile, RenderSettings.RegistryFile), RenderSettings.OfficeSecurityProfile, ct);
            List<string> args = [RenderSettings.OfficeProfileArgument + new Uri(Path.Combine(dir, RenderSettings.ProfileDir)).AbsoluteUri,
                RenderSettings.Headless, RenderSettings.NoLogo, RenderSettings.NoDefaults, RenderSettings.NoRestore];
            if (ext == RenderSettings.TextSuffix) args.Add(RenderSettings.TextFilter);
            args.AddRange([RenderSettings.ConvertTo, RenderSettings.PdfFormat, RenderSettings.OutDir, dir, source]);
            await RunAsync(RenderSettings.OfficeTool, args, dir, ct);
        }
        var count = await VerifyPdfPageCountAsync(pdf, dir, ct);
        var prefix = Path.Combine(dir, RenderSettings.PageStem);
        await RunAsync(RenderSettings.RasterTool,
            [RenderSettings.PngFlag, RenderSettings.CropBoxFlag, RenderSettings.ScaleFlag, RenderSettings.RasterScale, pdf, prefix], dir, ct);
        return OrderRasterPages(Directory.GetFiles(dir, RenderSettings.RasterFiles), count);
    }

    /// <summary>Verify the staged pdf in dir is unencrypted and has a bounded physical page count, within ct.</summary>
    internal static async Task<int> VerifyPdfPageCountAsync(string pdf, string dir, CancellationToken ct)
    {
        if (!File.Exists(pdf)) throw new RenderFailure(Errors.DocumentNotRenderable.Code);
        var info = await RunAsync(RenderSettings.PdfInfoTool, [pdf], dir, ct);
        var fields = info.Split('\n');
        var encrypted = fields.FirstOrDefault(l => l.StartsWith(RenderSettings.PdfEncryptionPrefix, StringComparison.Ordinal));
        if (encrypted?[RenderSettings.PdfEncryptionPrefix.Length..].Trim() != RenderSettings.PdfUnencrypted)
            throw new RenderFailure(Errors.DocumentNotRenderable.Code);
        var pages = fields.FirstOrDefault(l => l.StartsWith(RenderSettings.PageCountPrefix, StringComparison.Ordinal));
        if (pages == null || !int.TryParse(pages[RenderSettings.PageCountPrefix.Length..].Trim(), CultureInfo.InvariantCulture, out int count) || count < 1)
            throw new RenderFailure(Errors.DocumentNotRenderable.Code);
        if (count > OcrFormats.MaxPages) throw new RenderFailure(Errors.TooManyPages.Code);
        return count;
    }

    /// <summary>Require each one-based Poppler page suffix exactly once and return paths in physical page order.</summary>
    /// <param name="files">Scratch PNGs produced by Poppler.</param>
    /// <param name="count">Verified number of physical pages in the rendered PDF.</param>
    internal static string[] OrderRasterPages(string[] files, int count)
    {
        if (files.Length != count)
            throw new RenderFailure(Errors.DocumentNotRenderable.Code);
        var paths = new string[count];
        foreach (string path in files)
        {
            var suffix = Path.GetFileNameWithoutExtension(path).AsSpan(RenderSettings.PageStem.Length + 1);
            if (!int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out int page) || page < 1 ||
                page > count || paths[page - 1] is not null || new FileInfo(path).Length <= 0)
                throw new RenderFailure(Errors.DocumentNotRenderable.Code);
            paths[page - 1] = path;
        }
        return paths;
    }

    /// <summary>Run a fixed converter without a shell, secrets or a shared user profile.</summary>
    /// <param name="tool">Absolute executable supplied by the image.</param>
    /// <param name="args">Arguments constructed by the renderer.</param>
    /// <param name="dir">Job-local home, temp and working directory.</param>
    /// <param name="ct">Cancellation that terminates the process tree.</param>
    /// <param name="maxCharacters">Optional bound on captured standard output characters.</param>
    internal static async Task<string> RunAsync(string tool, List<string> args, string dir, CancellationToken ct,
        int maxCharacters = int.MaxValue)
    {
        var start = new ProcessStartInfo(tool)
        {
            WorkingDirectory = dir,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.Environment.Clear();
        start.Environment[RenderSettings.PathVariable] = RenderSettings.SearchPath;
        start.Environment[RenderSettings.HomeVariable] = start.Environment[RenderSettings.TempVariable] = dir;
        start.Environment[RenderSettings.LocaleVariable] = RenderSettings.Locale;
        start.Environment[RenderSettings.ConcurrencyVariable] = RenderSettings.Concurrency;
        if (tool == RenderSettings.TesseractTool)
            start.Environment[RenderSettings.OmpThreadLimitVariable] = RenderSettings.OmpThreadLimit;
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new RenderFailure(Errors.RendererUnavailable.Code);
        using var onCancel = ct.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { /* Process exited before cancellation. */ }
        });
        try
        {
            var stderr = process.StandardError.BaseStream.CopyToAsync(Stream.Null, ct);
            var stdout = await ReadOutputAsync(process.StandardOutput, maxCharacters, ct);
            await Task.WhenAll(process.WaitForExitAsync(ct), stderr);
            if (process.ExitCode != 0) throw new RenderFailure(Errors.DocumentNotRenderable.Code);
            return stdout;
        }
        finally
        {
            if (!process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(CancellationToken.None); }
        }
    }

    /// <summary>Read stdout up to maxCharacters and abort through the caller on overflow, within ct.</summary>
    private static async Task<string> ReadOutputAsync(StreamReader stdout, int maxCharacters, CancellationToken ct)
    {
        if (maxCharacters == int.MaxValue) return await stdout.ReadToEndAsync(ct);
        var text = new StringBuilder();
        var buffer = new char[Policy.StreamBuffer];
        while (await stdout.ReadAsync(buffer.AsMemory(), ct) is var n && n != 0)
        {
            if (n > maxCharacters - text.Length) throw new RenderFailure(Errors.InvalidReaderResult.Code);
            text.Append(buffer, 0, n);
        }
        return text.ToString();
    }
}
