namespace HackthonSpurs.Application.Queries;

/// <summary>A product baseline, its latest usability, and independently evaluated links and comparisons.</summary>
public sealed record ProductLineDetail(ProductLine Line, bool BaselineActive, IReadOnlyList<ProductLink> Links,
    IReadOnlyList<ProductComparison> Comparisons);
