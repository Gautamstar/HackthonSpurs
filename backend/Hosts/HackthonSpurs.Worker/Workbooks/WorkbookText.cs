using System.Text;
using System.Xml;
using System.Xml.Linq;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Worker.Workbooks;

/// <summary>Read stored worksheet text without reading phonetic annotations or executing cell content.</summary>
internal static class WorkbookText
{
    /// <summary>Load the bounded shared text table at path, accepting the selected spreadsheet namespace.</summary>
    /// <param name="package">Bounded workbook parts.</param>
    /// <param name="path">Internal table path; null identifies no table.</param>
    /// <param name="ns">Selected spreadsheet namespace.</param>
    /// <param name="ct">Job cancellation.</param>
    internal static IReadOnlyList<string> LoadShared(WorkbookPackage package, string? path, XNamespace ns, CancellationToken ct)
    {
        if (path is null) return [];
        using var xml = package.OpenXml(path, Policy.MaxWorkbookPartBytes);
        if (xml.MoveToContent() != XmlNodeType.Element || !Is(xml, ns, WorkbookFormat.SharedStringsRoot))
            throw new WorkbookReadFailure();
        var table = new List<string>();
        int totalText = 0;
        while (xml.Read())
        {
            ct.ThrowIfCancellationRequested();
            if (xml.Depth != 1 || !Is(xml, ns, WorkbookFormat.SharedString)) continue;
            if (table.Count >= Policy.MaxWorkbookSharedStrings) throw new WorkbookReadFailure(budget: true);
            var text = ReadRich(xml, ns, ct);
            totalText += text.Length;
            if (totalText > Policy.MaxWorkbookSharedText) throw new WorkbookReadFailure(budget: true);
            table.Add(text);
        }
        return table;
    }

    /// <summary>Concatenate a string's direct text and formatting runs in document order.</summary>
    /// <param name="element">Reader positioned at an inline or shared string element.</param>
    /// <param name="ns">Selected spreadsheet namespace.</param>
    /// <param name="ct">Job cancellation.</param>
    internal static string ReadRich(XmlReader element, XNamespace ns, CancellationToken ct)
    {
        var text = new StringBuilder();
        using var xml = element.ReadSubtree();
        xml.Read();
        bool run = false;
        while (xml.Read())
        {
            ct.ThrowIfCancellationRequested();
            if (xml.NodeType != XmlNodeType.Element) continue;
            if (xml.Depth == 1) run = Is(xml, ns, WorkbookFormat.Reference) && !xml.IsEmptyElement;
            if ((xml.Depth == 1 || (xml.Depth == 2 && run)) && Is(xml, ns, WorkbookFormat.Type))
                Append(text, ReadScalar(xml, ct));
        }
        return text.ToString();
    }

    /// <summary>Read the current scalar element's text exactly as returned by XML parsing within ct.</summary>
    internal static string ReadScalar(XmlReader element, CancellationToken ct)
    {
        var text = new StringBuilder();
        using var xml = element.ReadSubtree();
        xml.Read();
        while (xml.Read())
        {
            ct.ThrowIfCancellationRequested();
            switch (xml.NodeType)
            {
                case XmlNodeType.Element: throw new WorkbookReadFailure();
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace: Append(text, xml.Value); break;
            }
        }
        return text.ToString();
    }

    /// <summary>Match an element name in the selected workbook namespace at the current XML position.</summary>
    internal static bool Is(XmlReader xml, XNamespace ns, string name) =>
        xml.NodeType == XmlNodeType.Element && xml.LocalName == name && xml.NamespaceURI == ns.NamespaceName;

    /// <summary>Append text if it fits the supported per-cell bound in UTF-16 code units.</summary>
    private static void Append(StringBuilder text, string value)
    {
        if (value.Length > Policy.MaxWorkbookCellText - text.Length) throw new WorkbookReadFailure(budget: true);
        text.Append(value);
    }
}
