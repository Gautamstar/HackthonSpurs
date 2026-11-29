using System.Globalization;
using System.Text.RegularExpressions;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;
using T = HackthonSpurs.Resources.PrintedInvoiceTable;

namespace HackthonSpurs.Application.Processing;

/// <summary>Append one independently bounded merchandise row from a supported invoice table, keeping the prior projection intact.</summary>
internal static class LocalizedInvoiceTable
{
    private static readonly StringComparer Eq = StringComparer.OrdinalIgnoreCase;

    /// <summary>Recognize an exact section, heading, item and summary in the stored transcript, never just a number in prose.</summary>
    internal static void Append(string text, List<ObservationRow> rows, CancellationToken ct)
    {
        using var reader = new StringReader(text);
        List<string> lines = [];
        while (reader.ReadLine() is { } line)
        {
            ct.ThrowIfCancellationRequested();
            if (lines.Count >= T.MaxLines) return;
            lines.Add(line.Trim());
        }
        var heads = lines.Select((s, i) => (cols: Cells(s), i)).Where(p =>
            p.cols.SequenceEqual(T.FrenchColumns.Split('|'), Eq) || p.cols.SequenceEqual(T.BilingualColumns.Split('|'), Eq)).ToArray();
        if (heads.Length != 1) return;
        var (cols, h) = heads[0];
        bool fr = Eq.Equals(cols[0], T.FrenchColumns.Split('|')[0]);
        var sections = lines.Take(h).Select((s, i) => (s, i)).Where(p =>
            Eq.Equals(p.s.Trim('|').Trim(), fr ? T.FrenchSection : T.BilingualSection)).ToArray();
        if (sections.Length != 1 || lines.Skip(sections[0].i + 1).Take(h - sections[0].i - 1)
            .Any(s => s.Length > 0 && !Ruler(Cells(s), 1))) return;
        var prefix = fr ? T.FrenchTitle : T.BilingualTitle;
        var titles = lines.Take(sections[0].i).Select((s, i) => (s, i))
            .Where(p => p.s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && ValidId(p.s[prefix.Length..])).ToArray();
        if (titles.Length != 1) return;
        var (title, t) = titles[0];
        var number = title[prefix.Length..];
        if (!HasNumber(lines.Take(h).ToArray(), fr, number)) return;
        int currencyLine = -1;
        if (fr)
        {
            var currencies = lines.Take(h).Select((s,i) => (cells: Cells(s), i))
                .Where(p => p.cells.Any(c => Eq.Equals(c, T.FrenchCurrency))).ToArray();
            if (currencies.Length != 1 || currencies[0].cells is not [_, _, var label, var code] ||
                !Eq.Equals(label, T.FrenchCurrency) || code != T.Cad) return;
            currencyLine = currencies[0].i;
        }
        int row = -1;
        bool closed = false;
        for (int i = h + 1; i < lines.Count; i++)
        {
            var s = lines[i];
            if (s.Length == 0) continue;
            var cells = Cells(s);
            if (i == h + 1 && Ruler(cells, cols.Length)) continue;
            if (closed)
            {
                // Footer totals may occupy the amount column but cannot hide a second item.
                if (cells.Length == cols.Length && cells.Take(cols.Length - 1).Any(c => c.Length > 0)) return;
                continue;
            }
            if (fr ? cells is [var summary] && Eq.Equals(summary, T.FrenchSummary) :
                cells.Length == cols.Length && cells[..^1].All(c => c.Length == 0) && Eq.Equals(cells[^1], T.BilingualSubtotal))
            { closed = true; continue; }
            if (cells.Length != cols.Length) return;
            if (fr && Eq.Equals(cells[0], T.Freight))
            {
                if (!Eq.Equals(cells[1], T.FreightDescription) || !Eq.Equals(cells[4], T.FlatRate)) return;
                continue;
            }
            if (row >= 0) return;
            row = i;
        }
        if (!closed || row < 0) return;
        var v = Cells(lines[row]);
        if (v.Any(c => c.Length > Policy.MaxCandidateValue || c.Any(char.IsControl))) return;
        var id = v[fr ? 0 : 1]; var description = v[fr ? 1 : 2];
        if (!ValidId(id) || Eq.Equals(id,T.Freight) || description.Length == 0 ||
            (fr ? v[4] != T.Unit : !PositiveInteger(v[0], out _))) return;
        var quantity = v[fr ? 3 : 4];
        if (!PositiveInteger(quantity, out var count) || !Money(v[5],fr,out var price) ||
            !Money(v[6],fr,out var amount) || price <= 0 || count * price != amount) return;
        var money = fr ? T.Cad : T.Usd;
        List<ObservationField> fields = [
            Field(CandidateFields.DocumentType, title, InvoiceObservation.DocumentType, null, Evidence(t,title)),
            Field(CandidateFields.InvoiceNumber, number, number, null, Evidence(t,title)),
            Field(CandidateFields.PartId, id, id, null, Evidence(row,id), Evidence(h,cols[fr ? 0 : 1])),
            Field(CandidateLexicon.Description, description, description, null, Evidence(row,description), Evidence(h,cols[fr ? 1 : 2]))
        ];
        if (fr && ValidId(v[2])) fields.Add(Field(CandidateFields.LotId,v[2],v[2],null,Evidence(row,v[2]),Evidence(h,cols[2])));
        var q = Field(CandidateFields.Quantity,quantity,quantity,fr ? v[4] : null,Evidence(row,quantity),Evidence(h,cols[fr ? 3 : 4]));
        fields.Add(fr ? q with { Evidence = [.. q.Evidence, Evidence(row,v[4]), Evidence(h,cols[4])] } : q);
        foreach (var (index,name,value) in new[]{ (5,CandidateFields.UnitCost,price), (6,CandidateFields.ExtendedCost,amount) })
        {
            var field = Field(name,v[index],value.ToString(CultureInfo.InvariantCulture),money,Evidence(row,v[index]),Evidence(h,cols[index]));
            fields.Add(fr ? field with { Evidence = [.. field.Evidence,Evidence(currencyLine,money)] } : field);
        }
        if (rows.Count >= Policy.MaxCandidateAssertions) throw new CandidateProjectionLimitException();
        var loc = Evidence(row,id).Locator;
        rows.Add(new(PublishedTextObservations.Key(loc) + InvoiceObservation.ItemKeySuffix, ObservationWire.Material,
            null,id,loc,fields,[]));
    }

    /// <summary>Require a second explicitly labelled invoice number before the supplied table, without merging versions.</summary>
    private static bool HasNumber(string[] lines, bool fr, string number)
    {
        var labels = lines.Select((s,i) => (s,i)).Where(p => fr ?
            Cells(p.s) is [var label, _, ..] && Eq.Equals(label,T.FrenchNumberLabel) : Eq.Equals(p.s,T.NumberLabel)).ToArray();
        if (labels.Length != 1) return false;
        var (s,i) = labels[0];
        return (fr ? Cells(s)[1] : lines.ElementAtOrDefault(i+1)) == number;
    }

    /// <summary>Read pipe-delimited columns without collapsing blanks or guessing boundaries.</summary>
    private static string[] Cells(string s) => s.Length >= 2 && s[0] == '|' && s[^1] == '|' ?
        s[1..^1].Split('|').Select(c => c.Trim()).ToArray() : [];

    /// <summary>Check a complete markdown horizontal rule with exactly the expected number of columns.</summary>
    private static bool Ruler(string[] cells, int width) => cells.Length == width && cells.All(c => c.Length >= 3 && c.All(ch => ch == '-'));

    /// <summary>Retain the bounded printed identifier, including internal spaces, without repairing OCR.</summary>
    private static bool ValidId(string s) => s.Length is > 0 and <= Policy.MaxCandidateValue && s.Any(char.IsAsciiDigit) && Regex.IsMatch(s,T.RowId);

    /// <summary>Accept a positive plain integer only; do not infer measurement units or grouping.</summary>
    private static bool PositiveInteger(string s, out int value) =>
        int.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out value) && value > 0;

    /// <summary>Parse a money cell in the explicit table dialect, requiring exactly two decimal places.</summary>
    private static bool Money(string s, bool fr, out decimal value)
    {
        value = 0;
        if (!Regex.IsMatch(s,fr ? T.FrenchMoney : T.UsdMoney)) return false;
        var digits = new string(s.Where(char.IsAsciiDigit).ToArray());
        value = decimal.Parse(digits,CultureInfo.InvariantCulture) / 100m;
        return true;
    }

    /// <summary>Retain the source literal at its one-based transcript line in this single-page, single-fragment reading.</summary>
    private static ObservationEvidence Evidence(int index,string literal) => new(new(Wire.Page,Page:1,Fragment:1,Line:index+1),literal);

    /// <summary>Publish a provisional normalized field with its actual unit, literal and physical citations.</summary>
    private static ObservationField Field(string name,string literal,string normalized,string? unit,params ObservationEvidence[] evidence) =>
        new(name,literal,normalized,unit,CandidateLexicon.Candidate,evidence);
}
