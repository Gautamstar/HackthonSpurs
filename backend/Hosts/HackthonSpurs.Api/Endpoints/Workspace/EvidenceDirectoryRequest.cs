using System.Globalization;
using System.Text;
using HackthonSpurs.Application.Queries;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Api.Endpoints.Workspace;

/// <summary>Validate a finite vocabulary and bounded filters before constructing a directory query.</summary>
internal static class EvidenceDirectoryRequest
{
    private static readonly string[] Collections = [EvidenceDirectoryWire.Documents, EvidenceDirectoryWire.Results,
        EvidenceDirectoryWire.Products, EvidenceDirectoryWire.Materials, EvidenceDirectoryWire.Suppliers,
        EvidenceDirectoryWire.Certificates, EvidenceDirectoryWire.Exceptions];
    private static readonly string[] Sorts = [EvidenceDirectoryWire.Newest, EvidenceDirectoryWire.Oldest,
        EvidenceDirectoryWire.Name, EvidenceDirectoryWire.NameDescending];
    private static readonly string[] Statuses = [EvidenceDirectoryWire.AwaitingReading, EvidenceDirectoryWire.AwaitingProjection,
        EvidenceDirectoryWire.Queued, EvidenceDirectoryWire.Processing, ObservationWire.Available, ObservationWire.Partial,
        ObservationWire.Unclassified, ObservationWire.Unavailable];
    private static readonly string[] Kinds = [EvidenceDirectoryWire.Document, EvidenceDirectoryWire.Bom, EvidenceDirectoryWire.Mixed,
        EvidenceDirectoryWire.ProductRevision, EvidenceDirectoryWire.SupplierMention, ProductWire.OriginCertificate,
        ProductWire.SupplierDeclaration, ObservationWire.DocumentContext, ObservationWire.DocumentIssue, ObservationWire.Material,
        ObservationWire.Declaration, ObservationWire.SourceRow, ObservationWire.Header];
    private static readonly HashSet<string> Keys = [EvidenceDirectoryWire.Sort, EvidenceDirectoryWire.Query, EvidenceDirectoryWire.Status,
        EvidenceDirectoryWire.Kind, EvidenceDirectoryWire.DocumentId, EvidenceDirectoryWire.ScopeKey, EvidenceDirectoryWire.Limit,
        EvidenceDirectoryWire.Cursor];

    /// <summary>Parse one matching collection and its exact query options; reject duplicate, unknown and empty options.</summary>
    internal static EvidenceDirectoryFilter? Parse(string collection, IQueryCollection query)
    {
        if (!Collections.Contains(collection, StringComparer.Ordinal) ||
            query.Any(option => !Keys.Contains(option.Key) || option.Value.Count != 1 ||
                string.IsNullOrWhiteSpace(option.Value[0]) || option.Value[0]!.Any(char.IsControl))) return null;
        var sort = Read(query, EvidenceDirectoryWire.Sort) ?? EvidenceDirectoryWire.Newest;
        var search = Read(query, EvidenceDirectoryWire.Query);
        var status = Read(query, EvidenceDirectoryWire.Status);
        var kind = Read(query, EvidenceDirectoryWire.Kind);
        var rawId = Read(query, EvidenceDirectoryWire.DocumentId);
        var scope = Read(query, EvidenceDirectoryWire.ScopeKey);
        var rawLimit = Read(query, EvidenceDirectoryWire.Limit);
        int limit = EvidenceDirectoryWire.DefaultLimit;
        Guid? document = null;
        if (rawId is not null)
        {
            if (!Guid.TryParseExact(rawId, "D", out var id) || id == Guid.Empty) return null;
            document = id;
        }

        if (!Sorts.Contains(sort, StringComparer.Ordinal) || search is { Length: > EvidenceDirectoryWire.MaxQueryChars } ||
            status is not null && !Statuses.Contains(status, StringComparer.Ordinal) ||
            kind is not null && !Kinds.Contains(kind, StringComparer.Ordinal) ||
            scope is not null && (document is null || Encoding.UTF8.GetByteCount(scope) > EvidenceDirectoryWire.MaxScopeBytes) ||
            rawLimit is not null && (!int.TryParse(rawLimit, NumberStyles.None, CultureInfo.InvariantCulture, out limit) ||
                limit is < 1 or > EvidenceDirectoryWire.MaxLimit)) return null;

        return new(collection, sort, search?.Trim(), status, kind, document, scope, limit);
    }

    /// <summary>Read a sole raw option or return null when its name was not present in this request.</summary>
    internal static string? Read(IQueryCollection query, string name) =>
        query.TryGetValue(name, out var value) ? value[0] : null;
}
