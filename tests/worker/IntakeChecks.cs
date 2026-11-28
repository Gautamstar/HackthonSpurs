using System.IO.Compression;
using HackthonSpurs.Documents.Storage;

namespace HackthonSpurs.Worker.Tests;

internal static class IntakeChecks
{
    /// <summary>Exercise inclusive ZIP quotas on a tiny genuine archive without a large expansion fixture.</summary>
    internal static void Run()
    {
        using var bytes = new MemoryStream();
        using (var archive = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var part = archive.CreateEntry("example.xml").Open()) part.Write("<item/>"u8);
            using (var part = archive.CreateEntry("chapter.xml").Open()) part.Write("<note/>"u8);
        }
        bytes.Position = 0;
        using var package = new ZipArchive(bytes);
        if (!OfficePackage.IsBounded(package, maxEntries: 2, maxExpandedBytes: 14) ||
            OfficePackage.IsBounded(package, maxEntries: 1, maxExpandedBytes: 14) ||
            OfficePackage.IsBounded(package, maxEntries: 2, maxExpandedBytes: 13))
            throw new Exception("Archive entry and expanded-byte quotas were not enforced independently.");
        Console.WriteLine("PASS: exact OOXML ZIP entry and expansion quotas.");
    }
}
