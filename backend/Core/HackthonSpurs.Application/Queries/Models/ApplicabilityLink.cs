namespace HackthonSpurs.Application.Queries;

/// <summary>Read one already recorded link with the exact legacy baseline it targeted.</summary>
public sealed record ApplicabilityLink(ProductLine Line, ProductLink Link);
