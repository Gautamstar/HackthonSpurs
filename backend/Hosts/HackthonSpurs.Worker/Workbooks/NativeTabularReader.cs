using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;
using HackthonSpurs.Worker.Processing;

namespace HackthonSpurs.Worker.Workbooks;

/// <summary>Read verified local spreadsheet or UTF-8 CSV bytes without invoking any provider or converter.</summary>
/// <param name="original">Verified originals loader for this worker.</param>
internal sealed class NativeTabularReader(VerifiedOriginal original) : IDocumentReader
{
    /// <summary>Verify the local claim, then apply the exact file-format reader within the tabular job deadline.</summary>
    /// <param name="claim">Lease and expected original metadata for this attempt.</param>
    /// <param name="stopping">Worker shutdown signal.</param>
    public async Task<ReadOutcome> ReadAsync(ReadingClaim claim, CancellationToken stopping)
    {
        if (claim.SendToOcr || claim.MediaType is not (Media.Workbook or Media.Csv))
            return new(Error: Errors.UnsupportedDocument.Code);
        bool csv = claim.MediaType == Media.Csv;
        if (claim.ByteCount > Policy.MaxDocumentBytes)
            return new(Error: csv ? Errors.CsvOverBudget.Code : Errors.WorkbookOverBudget.Code);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        deadline.CancelAfter(TimeSpan.FromSeconds(Policy.WorkbookSeconds));
        try
        {
            var (bytes, failure) = await original.LoadAsync(claim, Policy.MaxDocumentBytes, claim.Hash, deadline.Token);
            if (bytes is null) return failure!;
            return csv ? NativeCsvReader.Read(claim.Id, bytes, deadline.Token)
                : NativeWorkbookReader.ReadPackage(claim.Id, bytes, deadline.Token);
        }
        catch (OperationCanceledException) when (!stopping.IsCancellationRequested)
        { return new(Error: Errors.DocumentTimeout.Code); }
    }
}
