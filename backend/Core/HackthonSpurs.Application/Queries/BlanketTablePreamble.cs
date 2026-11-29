using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Verify bounded original SPUR table cells; never synthesize geometry or assign evidence from an address.</summary>
internal static class BlanketTablePreamble
{
    /// <summary>Find one leading label/value pair between the unique title and certifier section and return its exact source quote.</summary>
    internal static string? Pair(string[] lines, int title, int section, string label, string expected)
    {
        string? quote = null;
        for (int i = title + 1; i < section; i++)
        {
            var line = lines[i];
            var cells = line.Split('|');
            if (cells.Length < 4 || cells[0].Length != 0 || cells[1].Trim() != label) continue;
            if (quote is not null || label + " " + cells[2].Trim() != expected) return null;
            quote = line[..(cells[1].Length + cells[2].Length + 3)];
        }
        return quote;
    }

    /// <summary>Check a cited original role pair rather than trusting a human replacement for the printed certifier role.</summary>
    internal static bool IsRolePair(string quote)
    {
        var cells = quote.Split('|');
        return cells.Length == 4 && cells[0] == "" && cells[3] == "" &&
            cells[1].Trim() == CandidateLexicon.BlanketRoleLabel && cells[1].Trim() + " " + cells[2].Trim() == CandidateLexicon.BlanketRole;
    }

    /// <summary>Verify that the period's companion exporter or producer cell starts with the independently named issuer, allowing one wrapped continuation.</summary>
    internal static bool NamesIssuer(string[] lines, string quote, string label, string issuer)
    {
        var rows = lines.Select((line, index) => (line, index)).Where(x => x.line.StartsWith(quote, StringComparison.Ordinal)).Take(2).ToArray();
        if (rows.Length != 1) return false;
        var (row, i) = rows[0];
        var cells = row[quote.Length..].Split('|');
        if (cells.Length is < 2 or > 3 || cells[0].Trim() != label || cells.Length == 3 && cells[2].Trim().Length != 0) return false;
        var name = cells[1].Trim();
        if (cells.Length == 2 && name.Length < issuer.Length && name.Length > 0)
        {
            var continuation = lines.Skip(i + 1).Take(3).FirstOrDefault(l => l.Length > 0);
            if (continuation is null || continuation.StartsWith('|')) return false;
            name += " " + continuation.TrimEnd('|').TrimEnd();
        }
        return name.Equals(issuer, StringComparison.OrdinalIgnoreCase) || name.StartsWith(issuer + ',', StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Require a single literal goods row below the explicit caption with no intervening text or unparsed table rows.</summary>
    internal static bool HasSingleGoodsRow(string[] lines, int goods, CandidateRowContext row)
    {
        var header = row.HeaderLine - 1;
        var data = row.RowLine - 1;
        return header > goods && header - goods <= 5 && data > header && data < lines.Length &&
            lines[(goods + 1)..header].All(string.IsNullOrWhiteSpace) &&
            lines[header].StartsWith('|') && lines[data].StartsWith('|') &&
            lines[(header + 1)..data].All(line => line.All(c => c is ' ' or '|' or '-' or ':')) &&
            !lines.Skip(data + 1).Any(line => line.Contains('|'));
    }
}
