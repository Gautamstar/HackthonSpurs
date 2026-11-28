using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Worker.Workbooks;

/// <summary>Read literal and cached values only from explicit A1 cells in a worksheet's sheetData.</summary>
internal static class WorkbookCells
{
    private static readonly Regex CellAddress = new(WorkbookFormat.CellPattern, RegexOptions.NonBacktracking);
    private static readonly Regex Number = new(WorkbookFormat.NumberPattern, RegexOptions.NonBacktracking);

    /// <summary>Read and validate a worksheet without inventing locations or a display format.</summary>
    /// <param name="xml">Reader over the verified original sheet part.</param>
    /// <param name="ns">Workbook spreadsheet namespace.</param>
    /// <param name="strings">Shared string values by their original zero-based indexes.</param>
    /// <param name="result">Reading builder with the current worksheet selected.</param>
    /// <param name="ct">Job cancellation signal.</param>
    internal static void ReadSheet(XmlReader xml, XNamespace ns, IReadOnlyList<string> strings, WorkbookResult result, CancellationToken ct)
    {
        if (xml.MoveToContent() != XmlNodeType.Element || !WorkbookText.Is(xml, ns, WorkbookFormat.Worksheet))
            throw new WorkbookReadFailure();
        var addresses = new HashSet<string>(StringComparer.Ordinal);
        bool foundData = false;
        while (xml.Read())
        {
            ct.ThrowIfCancellationRequested();
            if (xml.Depth != 1 || !WorkbookText.Is(xml, ns, WorkbookFormat.SheetData)) continue;
            if (foundData) throw new WorkbookReadFailure();
            foundData = true;
            using var rows = xml.ReadSubtree();
            rows.Read();
            while (rows.Read())
                if (rows.Depth == 1 && WorkbookText.Is(rows, ns, WorkbookFormat.Row))
                    ReadRow(rows, ns, strings, addresses, result, ct);
                else ct.ThrowIfCancellationRequested();
        }
        if (!foundData) throw new WorkbookReadFailure();
        result.CompleteSheet();
    }

    /// <summary>Read a physical row and check its explicit cell references against any declared row number.</summary>
    private static void ReadRow(XmlReader row, XNamespace ns, IReadOnlyList<string> strings, HashSet<string> addresses,
        WorkbookResult result, CancellationToken ct)
    {
        var rowNumber = row.GetAttribute(WorkbookFormat.Reference);
        using var cells = row.ReadSubtree();
        cells.Read();
        while (cells.Read())
        {
            ct.ThrowIfCancellationRequested();
            if (cells.Depth != 1 || !WorkbookText.Is(cells, ns, WorkbookFormat.Cell)) continue;
            var address = cells.GetAttribute(WorkbookFormat.Reference);
            result.CountCell();
            if (address is null || !IsAddress(address, rowNumber) || !addresses.Add(address)) throw new WorkbookReadFailure();
            ReadCell(cells, ns, strings, result, address, ct);
        }
    }

    /// <summary>Check a recorded A1 address against XLSX grid bounds and any enclosing row reference.</summary>
    private static bool IsAddress(string address, string? row)
    {
        if (!CellAddress.IsMatch(address)) return false;
        int col = 0, index = 0;
        while (address[index] is >= 'A' and <= 'Z') col = col * 26 + address[index++] - 'A' + 1;
        var digits = address.AsSpan(index);
        return col <= Policy.MaxWorkbookColumns && int.Parse(digits, CultureInfo.InvariantCulture) <= Policy.MaxWorkbookRows &&
            (row is null || digits.SequenceEqual(row));
    }

    /// <summary>Read recognized scalar/inline value nodes and detect formulas without reading their instructions.</summary>
    private static void ReadCell(XmlReader element, XNamespace ns, IReadOnlyList<string> strings, WorkbookResult result,
        string address, CancellationToken ct)
    {
        var type = element.GetAttribute(WorkbookFormat.Type) ?? WorkbookFormat.NumericType;
        string? scalar = null, inline = null;
        bool formula = false;
        using var xml = element.ReadSubtree();
        xml.Read();
        while (xml.Read())
        {
            ct.ThrowIfCancellationRequested();
            if (xml.Depth != 1) continue;
            if (WorkbookText.Is(xml, ns, WorkbookFormat.Formula))
            {
                if (formula) throw new WorkbookReadFailure();
                formula = true;
            }
            else if (WorkbookText.Is(xml, ns, WorkbookFormat.Value))
            {
                if (scalar is not null) throw new WorkbookReadFailure();
                scalar = WorkbookText.ReadScalar(xml, ct);
            }
            else if (WorkbookText.Is(xml, ns, WorkbookFormat.Inline))
            {
                if (inline is not null) throw new WorkbookReadFailure();
                inline = WorkbookText.ReadRich(xml, ns, ct);
            }
        }
        if (type == WorkbookFormat.InlineType ? scalar is not null || formula : inline is not null)
            throw new WorkbookReadFailure();
        var kind = type switch
        {
            WorkbookFormat.NumericType => WorkbookFormat.Number,
            WorkbookFormat.SharedType or WorkbookFormat.InlineType or WorkbookFormat.StringType => WorkbookFormat.Text,
            WorkbookFormat.BooleanType => WorkbookFormat.Boolean,
            WorkbookFormat.ErrorType => WorkbookFormat.Error,
            WorkbookFormat.DateType => WorkbookFormat.Date,
            _ => throw new WorkbookReadFailure()
        };
        var raw = inline ?? scalar;
        if (string.IsNullOrEmpty(raw))
        {
            var state = !formula ? WorkbookFormat.Blank
                : type == WorkbookFormat.StringType && scalar is not null ? WorkbookFormat.FormulaCachedEmptyText
                : WorkbookFormat.FormulaUnavailable;
            result.AddNonValue(address, state);
            return;
        }
        string text = type == WorkbookFormat.SharedType ? ResolveShared(strings, raw) : raw;
        if (text.Length == 0)
        {
            result.AddNonValue(address, formula ? WorkbookFormat.FormulaCachedEmptyText : WorkbookFormat.Blank);
            return;
        }
        if ((kind == WorkbookFormat.Number && !Number.IsMatch(text)) ||
            (kind == WorkbookFormat.Boolean && text is not (WorkbookFormat.TrueValue or WorkbookFormat.FalseValue)))
            throw new WorkbookReadFailure();
        result.AddValue(address, text, kind, formula ? WorkbookFormat.FormulaCache : WorkbookFormat.Literal);
    }

    /// <summary>Resolve a raw shared text index against strings without guessing out-of-bounds values.</summary>
    private static string ResolveShared(IReadOnlyList<string> strings, string index) =>
        int.TryParse(index, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value < strings.Count
            ? strings[value] : throw new WorkbookReadFailure();
}
