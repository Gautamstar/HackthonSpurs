using System.Text;
using System.Text.Json;
using HackthonSpurs.Resources;
using HackthonSpurs.Worker.Workbooks;

internal static class CsvChecks
{
    /// <summary>Verify exact logical coordinates, blank cells, literals, decoder and reading limits.</summary>
    internal static void Run()
    {
        var id = Guid.NewGuid();
        const string source = "\uFEFFPart,Details,,Value\r\n\"P,7\",\"a\r\n\"\"b\"\"\",,=3+4\r\nX, ,end,";
        var read = NativeCsvReader.Read(id, Encoding.UTF8.GetBytes(source), default);
        using var json = JsonDocument.Parse(read.Json ?? throw new Exception("Synthetic CSV did not publish."));
        var root = json.RootElement;
        var fields = root.GetProperty("fragments").EnumerateArray().ToDictionary(
            field => Coordinate(field.GetProperty("locator")), field => field.GetProperty("text").GetString());
        Require(fields.Count == 9 && fields[(2, 1)] == "P,7" && fields[(2, 2)] == "a\r\n\"b\"" &&
            fields[(2, 4)] == "=3+4" && fields[(3, 2)] == " ", "CSV values or quoted records changed");
        var shape = root.GetProperty("csv");
        Require(root.GetProperty("readerVersion").GetString() == Wire.CsvVersion &&
            shape.GetProperty("rowCount").GetInt32() == 3 &&
            shape.GetProperty("blankCells").EnumerateArray().Select(Coordinate).SequenceEqual([(1, 3), (2, 3), (3, 4)]),
            "CSV blank locations or row count changed");

        var empty = NativeCsvReader.Read(id, ",,\r\n"u8.ToArray(), default);
        using var blank = JsonDocument.Parse(empty.Json ?? throw new Exception("Empty CSV result missing."));
        Require(blank.RootElement.GetProperty("fragments").GetArrayLength() == 0 &&
            blank.RootElement.GetProperty("warnings")[0].GetProperty("code").GetString() == Errors.CsvNoValues.Code,
            "Blank-only CSV must disclose no usable values.");

        foreach (byte[] invalid in new byte[][] { "x,\"y\"z"u8.ToArray(), "x,\"y"u8.ToArray(), [255, 44, 9], [97, 0, 44, 98] })
            Require(NativeCsvReader.Read(id, invalid, default).Error == Errors.CsvUnreadable.Code, "Malformed CSV accepted.");
        foreach (var large in new[] { new string('x', Policy.MaxCsvCellText + 1),
                     new string(',', Policy.MaxCsvCells), string.Join(',', Enumerable.Repeat(new string('x', Policy.MaxCsvCellText), 17)) })
            Require(NativeCsvReader.Read(id, Encoding.UTF8.GetBytes(large), default).Error == Errors.CsvOverBudget.Code,
                "CSV parser did not enforce an independent bound.");
        Console.WriteLine("PASS: strict native CSV quotes, exact coordinates, literal formulas, blank metadata and independent budgets.");
    }

    /// <summary>Return the one-based row and column from a synthetic locator.</summary>
    private static (int, int) Coordinate(JsonElement locator) =>
        (locator.GetProperty("row").GetInt32(), locator.GetProperty("column").GetInt32());

    /// <summary>Throw with failure context when a synthetic invariant expected by the test is false.</summary>
    private static void Require(bool expected, string context)
    {
        if (!expected) throw new Exception(context);
    }
}
