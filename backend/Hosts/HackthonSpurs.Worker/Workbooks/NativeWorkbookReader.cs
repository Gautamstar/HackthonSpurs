using System.IO.Compression;
using System.Xml;
using HackthonSpurs.Application.Processing;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Worker.Workbooks;

/// <summary>Interpret a local worksheet package without evaluating formulas or invoking a converter.</summary>
internal static class NativeWorkbookReader
{
    /// <summary>Project only fully read, verified XML parts from bounded XLSX bytes into a single result.</summary>
    /// <param name="id">Receipt attached to this reading.</param>
    /// <param name="bytes">Original XLSX bytes verified by the caller.</param>
    /// <param name="ct">Job timeout or shutdown signal.</param>
    internal static ReadOutcome ReadPackage(Guid id, byte[] bytes, CancellationToken ct)
    {
        if (bytes.Length > Policy.MaxDocumentBytes) return new(Error: Errors.WorkbookOverBudget.Code);
        try
        {
            using var input = new MemoryStream(bytes, writable: false);
            using var zip = new ZipArchive(input);
            var package = new WorkbookPackage(zip, ct);
            var layout = WorkbookLayout.Load(package);
            var sharedStrings = WorkbookText.LoadShared(package, layout.SharedStrings, layout.Namespace, ct);
            var result = new WorkbookResult(id);
            foreach (var sheet in layout.Sheets)
            {
                ct.ThrowIfCancellationRequested();
                result.StartSheet(sheet.Name, sheet.Visibility);
                if (sheet.Visibility == WorkbookFormat.Visible)
                {
                    using var xml = package.OpenXml(sheet.Path, Policy.MaxWorkbookPartBytes);
                    WorkbookCells.ReadSheet(xml, layout.Namespace, sharedStrings, result, ct);
                }
            }
            return new(Json: result.Serialize());
        }
        catch (WorkbookReadFailure failure) { return new(Error: failure.Message); }
        catch (Exception failure) when (failure is IOException or InvalidDataException or XmlException or NotSupportedException)
        { return new(Error: Errors.WorkbookUnreadable.Code); }
    }
}
