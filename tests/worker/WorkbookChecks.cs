#nullable enable

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using HackthonSpurs.Resources;
using HackthonSpurs.Worker.Workbooks;

namespace HackthonSpurs.Worker.Tests;

internal static class WorkbookChecks
{
    private const string Sheet = "xl/worksheets/values.xml";
    private const string Relationships = "xl/_rels/workbook.xml.rels";
    private const string SheetXml = """
        <row r="2">
          <c r="A2"><v>12.30</v></c><c r="B2" t="s"><v>0</v></c>
          <c r="C2"><v>0</v></c><c r="D2"/><c r="E2"><f>NEVER_EVALUATE_FORMULA()</f><v>0</v></c>
          <c r="F2"><f>NEVER_EVALUATE_FORMULA()</f><v/></c><c r="G2" t="str"><f>NEVER_EVALUATE_FORMULA()</f><v/></c>
          <c r="H2" t="str"><f>NEVER_EVALUATE_FORMULA()</f></c>
          <c r="I2" t="s"><f>NEVER_EVALUATE_FORMULA()</f><v>1</v></c>
          <c r="J2" t="inlineStr"><is><r><t xml:space="preserve">  é</t></r><r><t>&lt;script&gt;</t></r></is></c>
          <c r="K2" t="b"><v>0</v></c><c r="L2" s="1"><v>45999</v></c>
          <c r="M2" t="d"><v>2025-02-14</v></c><c r="N2" t="e"><v>#DIV/0!</v></c>
        </row>
        """;

    /// <summary>Exercise bounded native parsing, main/sheet relationships and safe all-or-nothing failures.</summary>
    internal static void Run()
    {
        var id = Guid.NewGuid();
        var bytes = Package(SheetXml);
        var read = NativeWorkbookReader.ReadPackage(id, bytes, CancellationToken.None);
        using var doc = JsonDocument.Parse(read.Json ?? throw new Exception(read.Error));
        var json = doc.RootElement;
        Check(json.GetProperty("documentId").GetGuid() == id && Str(json, "readerVersion") == "workbook/1", "Receipt");
        var sheets = json.GetProperty("workbook").GetProperty("sheets").EnumerateArray().ToArray();
        Check(sheets.Select(s => Str(s, "name")).SequenceEqual(["Values é", "Hidden", "Very hidden", "Empty", "Later"]), "Sheet order");
        Check(sheets.Select(s => Str(s, "visibility")).SequenceEqual(["visible", "hidden", "veryHidden", "visible", "visible"]), "Visibility");
        var absent = sheets[0].GetProperty("nonValueCells").EnumerateArray()
            .ToDictionary(s => Str(s, "address"), s => Str(s, "state"));
        Check(absent.Count == 5 && absent["D2"] == "blank" && absent["F2"] == "formulaUnavailable" &&
            absent["G2"] == "formulaCachedEmptyText" && absent["H2"] == "formulaUnavailable" &&
            absent["I2"] == "formulaCachedEmptyText", "Blank, missing cache and cached empty text");
        var fragments = json.GetProperty("fragments").EnumerateArray().ToArray();
        Check(fragments.Select(f => Str(f.GetProperty("locator"), "range"))
            .SequenceEqual(["A2", "B2", "C2", "E2", "J2", "K2", "L2", "M2", "N2", "A9"]), "Cell order");
        Check(fragments.All(f => Str(f, "method") == "native" && Str(f.GetProperty("locator"), "kind") == "cells"), "Native locators only");
        Check(fragments.Take(9).All(f => Str(f.GetProperty("locator"), "sheet") == "Values é") &&
            Str(fragments[^1].GetProperty("locator"), "sheet") == "Later", "Exact sheet-to-part path mapping");
        Check(fragments.Select(f => Str(f, "text"))
            .SequenceEqual(["12.30", "CAD", "0", "0", "  é<script>", "0", "45999", "2025-02-14", "#DIV/0!", "later"]), "Raw values");
        Check(fragments.Select(f => Str(f.GetProperty("cell"), "kind"))
            .SequenceEqual(["number", "text", "number", "number", "text", "boolean", "number", "date", "error", "text"]), "Stored kinds");
        Check(Str(fragments[3].GetProperty("cell"), "source") == "formulaCache" &&
            Str(fragments[2].GetProperty("cell"), "source") == "literal", "Formula provenance");
        Check(json.GetProperty("warnings").EnumerateArray().Select(w => Str(w, "code"))
            .SequenceEqual(["workbook_sheet_skipped", "workbook_sheet_skipped", "workbook_no_values"]), "Located warnings");
        Check(!read.Json!.Contains("NEVER_EVALUATE_FORMULA") && !read.Json.Contains("HIDDEN-SECRET"), "Private hidden data and expressions absent");

        var crc = Package(SheetXml);
        var offset = crc.AsSpan().IndexOf("12.30"u8);
        Check(offset >= 0, "Uncompressed test ZIP value available for CRC damage");
        crc[offset] = (byte)'9';
        foreach (var candidate in new[] { crc, bytes[..^20], Encoding.UTF8.GetBytes("not a workbook"),
            Package(SheetXml, new() { [Sheet] = "<worksheet>" }),
            Package(SheetXml, new() { [Sheet] = $"<!DOCTYPE worksheet SYSTEM \"https://example.invalid/missing\">{Worksheet(SheetXml)}" }),
            Package(SheetXml, new() { ["xl/vbaProject.bin"] = "inert test marker" }),
            Package(SheetXml, new() { [Relationships] = RelationshipXml(externalSheet: true) }),
            Package("<row r=\"1\"><c r=\"A2\"><v>1</v></c></row>"),
            Package("<row r=\"2\"><c><v>1</v></c></row>"),
            Package("<row r=\"1\"><c r=\"A1\"/><c r=\"A1\"/></row>"),
            Package("<row r=\"1\"><c r=\"XFE1\"><v>1</v></c></row>"),
            Package("<row r=\"2\"><c r=\"A2\" t=\"s\"><v>25</v></c></row>") })
            CheckFailure(id, candidate, "workbook_unreadable");

        var cells = string.Concat(Enumerable.Range(1, Policy.MaxWorkbookCells + 1)
            .Select(i => $"<row r=\"{i}\"><c r=\"A{i}\"/></row>"));
        CheckFailure(id, Package(cells), "workbook_over_budget");
        var largeText = new string('x', Policy.MaxWorkbookCellText + 1);
        CheckFailure(id, Package($"<row r=\"1\"><c r=\"A1\" t=\"str\"><v>{largeText}</v></c></row>"), "workbook_over_budget");
        var largePart = new string('x', Policy.MaxWorkbookPartBytes);
        CheckFailure(id, Package($"<row r=\"1\"><c r=\"A1\" t=\"str\"><v>{largePart}</v></c></row>"), "workbook_over_budget");
        Console.WriteLine("PASS: native workbook values, exact locators, visibility, cache abstention, malicious/malformed and budget failures.");
    }

    /// <summary>Create an invented OOXML package with deliberately non-ordinal workbook relationships and optional replacements.</summary>
    private static byte[] Package(string values, Dictionary<string, string>? replacements = null)
    {
        var parts = new Dictionary<string, string>
        {
            ["[Content_Types].xml"] = $"""
                <Types xmlns="{FileFormat.ContentTypesNamespace}">
                  <Override PartName="/xl/workbook.xml" ContentType="{Media.Workbook}.main+xml"/>
                </Types>
                """,
            ["xl/workbook.xml"] = $"""
                <workbook xmlns="{FileFormat.WorkbookNamespace}" xmlns:r="{FileFormat.OfficeRelationshipTypePrefix[..^1]}">
                  <sheets><sheet name="Values é" r:id="rIdZ"/><sheet name="Hidden" r:id="rIdH" state="hidden"/>
                  <sheet name="Very hidden" r:id="rIdV" state="veryHidden"/><sheet name="Empty" r:id="rIdE"/>
                  <sheet name="Later" r:id="rIdA"/></sheets>
                </workbook>
                """,
            [Relationships] = RelationshipXml(),
            ["xl/worksheets/a.xml"] = Worksheet("<row r=\"9\"><c r=\"A9\" t=\"str\"><v>later</v></c></row>"),
            ["xl/worksheets/h.xml"] = Worksheet("<row r=\"1\"><c r=\"A1\" t=\"str\"><v>HIDDEN-SECRET</v></c></row>"),
            ["xl/worksheets/v.xml"] = Worksheet("<row r=\"1\"><c r=\"A1\" t=\"str\"><v>HIDDEN-SECRET</v></c></row>"),
            ["xl/worksheets/e.xml"] = Worksheet(""),
            [Sheet] = Worksheet(values),
            ["xl/strings/data.xml"] = $"""
                <sst xmlns="{FileFormat.WorkbookNamespace}"><si><r><t>CA</t></r><r><t>D</t></r><rPh><t>ignored</t></rPh></si><si><t/></si></sst>
                """,
        };
        foreach (var (key, value) in replacements ?? []) parts[key] = value;
        using var data = new MemoryStream();
        using (var zip = new ZipArchive(data, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (key, value) in parts)
            {
                using var output = zip.CreateEntry(key, CompressionLevel.NoCompression).Open();
                output.Write(Encoding.UTF8.GetBytes(value));
            }
        return data.ToArray();
    }

    /// <summary>Create workbook relationships with safe ignored links and an optional invalid selected external sheet.</summary>
    private static string RelationshipXml(bool externalSheet = false)
    {
        var prefix = FileFormat.OfficeRelationshipTypePrefix;
        var values = externalSheet ? "https://example.invalid/values.xml\" TargetMode=\"External" : "/xl/worksheets/values.xml";
        return $"""
            <Relationships xmlns="{FileFormat.OfficeRelationshipsNamespace}">
              <Relationship Id="rIdA" Type="{prefix}worksheet" Target="worksheets/a.xml"/>
              <Relationship Id="rIdZ" Type="{prefix}worksheet" Target="{values}"/>
              <Relationship Id="rIdH" Type="{prefix}worksheet" Target="worksheets/h.xml"/>
              <Relationship Id="rIdV" Type="{prefix}worksheet" Target="worksheets/v.xml"/>
              <Relationship Id="rIdE" Type="{prefix}worksheet" Target="worksheets/e.xml"/>
              <Relationship Id="rIdS" Type="{prefix}sharedStrings" Target="strings/data.xml"/>
              <Relationship Id="rIdExternal" Type="{prefix}hyperlink" Target="https://example.invalid/never" TargetMode="External"/>
            </Relationships>
            """;
    }

    /// <summary>Wrap row markup in a transitional worksheet.</summary>
    private static string Worksheet(string rows) =>
        $"<worksheet xmlns=\"{FileFormat.WorkbookNamespace}\"><sheetData>{rows}</sheetData></worksheet>";

    /// <summary>Verify a package fails with the exact classified code and never returns partial JSON.</summary>
    private static void CheckFailure(Guid id, byte[] package, string code)
    {
        var failure = NativeWorkbookReader.ReadPackage(id, package, CancellationToken.None);
        Check(failure.Error == code && failure.Json is null && !failure.Retryable, "Expected terminal " + code);
    }

    /// <summary>Read a non-null property string from the test JSON object.</summary>
    private static string Str(JsonElement item, string name) => item.GetProperty(name).GetString()!;

    /// <summary>Fail the harness when the named scenario's condition is not met.</summary>
    private static void Check(bool pass, string scenario)
    {
        if (!pass) throw new Exception("Workbook: " + scenario);
    }
}
