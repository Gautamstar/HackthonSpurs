using HackthonSpurs.Worker.Ocr.Rendering;

namespace HackthonSpurs.Worker.Tests;

internal static class PageOrderChecks
{
    /// <summary>Require physical raster suffixes to be ordered numerically with no omissions or duplicates.</summary>
    internal static void Run()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var pages = Enumerable.Range(1, 11).Select(i => Path.Combine(dir.FullName, $"page-{i:00}.png")).ToArray();
            foreach (var page in pages) File.WriteAllBytes(page, [1]);
            if (!DocumentRenderer.OrderRasterPages(pages.Reverse().ToArray(), pages.Length).SequenceEqual(pages))
                throw new InvalidOperationException("Raster files lost their physical page order.");
            foreach (var invalid in new[] { pages[..^1], pages[..^1].Append(pages[0]).ToArray(),
                pages[..^1].Append(Path.Combine(dir.FullName, "page-12.png")).ToArray() })
            {
                try { DocumentRenderer.OrderRasterPages(invalid, pages.Length); }
                catch (RenderFailure ex) when (ex.Message == "document_not_renderable") { continue; }
                throw new InvalidOperationException("An incomplete physical page sequence was accepted.");
            }
            Console.WriteLine("PASS: numeric raster order, absent/duplicate/out-of-range physical pages rejected.");
        }
        finally { dir.Delete(recursive: true); }
    }
}
