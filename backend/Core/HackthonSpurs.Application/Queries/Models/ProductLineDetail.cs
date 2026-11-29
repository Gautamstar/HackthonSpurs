namespace HackthonSpurs.Application.Queries;

/// <summary>A product baseline, its latest usability, and independently evaluated links and comparisons.</summary>
public sealed record ProductLineDetail(ProductLine Line, bool BaselineActive, IReadOnlyList<ProductLink> Links,
    IReadOnlyList<ProductComparison> Comparisons)
{
    /// <summary>Tracker-only origin eligibility, distinct from a current comparison that may support a new product decision.</summary>
    public IReadOnlyList<TrackerOriginAuthorization> TrackerOriginAuthorizations { get; init; } = [];

    /// <summary>The separately qualified contradiction from the same physical BOM, never a documentary authorization.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    internal ProductDeclaredOriginConflict? DeclaredOriginConflict { get; init; }
}
