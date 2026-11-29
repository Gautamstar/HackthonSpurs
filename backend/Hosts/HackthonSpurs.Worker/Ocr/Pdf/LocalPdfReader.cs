using System.Globalization;
using System.Text.Json;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;
using HackthonSpurs.Worker.Ocr.Rendering;
using HackthonSpurs.Worker.Processing;

namespace HackthonSpurs.Worker.Ocr.Pdf;

/// <summary>Read non-SPUR PDF jobs using only local tools; send neither the file nor derived evidence to a provider.</summary>
/// <param name="original">Verified originals loader for this worker.</param>
internal sealed class LocalPdfReader(VerifiedOriginal original) : IDocumentReader
{
    /// <summary>Verify the PDF claim and publish only a complete reading within the job deadline.</summary>
    /// <param name="claim">Lease and expected original metadata for this attempt.</param>
    /// <param name="stopping">Worker shutdown signal.</param>
    public async Task<ReadOutcome> ReadAsync(ReadingClaim claim, CancellationToken stopping)
    {
        if (claim.SendToOcr || claim.MediaType != Media.Pdf) return new(Error: Errors.UnsupportedDocument.Code);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        deadline.CancelAfter(TimeSpan.FromMinutes(Policy.DocumentMinutes));
        try
        {
            var (bytes, failure) = await original.LoadAsync(claim, Policy.MaxDocumentBytes, claim.Hash, deadline.Token);
            if (bytes is null) return failure!;
            var dir = Directory.CreateTempSubdirectory(RenderSettings.TempPrefix);
            try { return await ReadPdfAsync(claim.Id, bytes, dir.FullName, deadline.Token); }
            finally { dir.Delete(recursive: true); }
        }
        catch (OperationCanceledException) when (!stopping.IsCancellationRequested)
        { return new(Error: Errors.DocumentTimeout.Code); }
        catch (RenderFailure ex) { return new(Error: ex.Message); }
        catch (System.ComponentModel.Win32Exception) { return new(Error: Errors.RendererUnavailable.Code); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { return new(Error: Errors.DocumentNotRenderable.Code); }
    }

    /// <summary>Stage a verified PDF, process physical pages sequentially in dir and serialize the bounded evidence for id.</summary>
    /// <param name="id">Receipt identifier attached to this reading.</param>
    /// <param name="bytes">Hash-verified original.</param>
    /// <param name="dir">Private, empty scratch directory owned by the caller.</param>
    /// <param name="ct">Job deadline or host shutdown.</param>
    internal static async Task<ReadOutcome> ReadPdfAsync(Guid id, byte[] bytes, string dir, CancellationToken ct)
    {
        var source = Path.Combine(dir, RenderSettings.SourceStem + RenderSettings.PdfSuffix);
        await File.WriteAllBytesAsync(source, bytes, ct);
        var count = await DocumentRenderer.VerifyPdfPageCountAsync(source, dir, ct);
        List<object> fragments = [], warnings = [];
        for (var page = 1; page <= count; page++)
        {
            var result = await ReadPageAsync(source, page, dir, ct);
            var locator = new { kind = Wire.Page, page };
            if (result.Words.Count > 0)
                fragments.Add(new { method = Wire.Ocr, locator, text = result.Text,
                    words = result.Words.Select(word => new { text = word.Text, x = word.X, y = word.Y,
                        width = word.Width, height = word.Height }) });
            var warning = result.Words.Count == 0 ? Errors.NoReadableText : Errors.OcrRecordBoundariesUnverified;
            warnings.Add(new { code = warning.Code, locator, message = warning.Message });
        }
        return new(Json: JsonSerializer.Serialize(new { documentId = id, version = Wire.Version,
            readerVersion = Wire.LocalPdfVersion, fragments, warnings }));
    }

    /// <summary>Render the selected physical page from source and recover display-oriented word boxes from its exact raster.</summary>
    /// <param name="source">Verified unencrypted PDF staged in the job directory.</param>
    /// <param name="page">One-based physical page index.</param>
    /// <param name="dir">Private per-job scratch directory.</param>
    /// <param name="ct">Job deadline or host shutdown.</param>
    private static async Task<PdfOcrPage> ReadPageAsync(string source, int page, string dir, CancellationToken ct)
    {
        var number = page.ToString(CultureInfo.InvariantCulture);
        var prefix = Path.Combine(dir, RenderSettings.PageStem);
        var raster = Path.Combine(dir, RenderSettings.PageStem + RenderSettings.PgmSuffix);
        await DocumentRenderer.RunAsync(RenderSettings.RasterTool,
            [RenderSettings.RasterFirstPage, number, RenderSettings.RasterLastPage, number, RenderSettings.RasterSingleFile,
             RenderSettings.RasterGrayFlag, RenderSettings.CropBoxFlag, RenderSettings.ScaleFlag,
             RenderSettings.LocalOcrRasterScale, source, prefix], dir, ct);
        var (width, height) = await GrayRaster.NormalizeAsync(raster, ct);
        var tsv = await DocumentRenderer.RunAsync(RenderSettings.TesseractTool,
            [raster, RenderSettings.TesseractStdout, RenderSettings.TesseractLanguageSwitch, RenderSettings.TesseractLanguages,
             RenderSettings.TesseractDpiSwitch, RenderSettings.TesseractDpi, RenderSettings.TesseractTsv],
            dir, ct, Policy.MaxLocalOcrTsvCharacters);
        var evidence = TesseractTsv.Parse(tsv, width, height, ct);
        File.Delete(raster);
        return evidence;
    }
}
