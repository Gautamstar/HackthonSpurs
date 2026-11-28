namespace HackthonSpurs.Application.Queries;

/// <summary>Join a durable association to its currently reviewed evidence, which may no longer be admissible.</summary>
internal sealed record ProductLinkedRow(ProductLink Link, ProductReviewedRow? Row, ProductSourceMetadata Metadata);
