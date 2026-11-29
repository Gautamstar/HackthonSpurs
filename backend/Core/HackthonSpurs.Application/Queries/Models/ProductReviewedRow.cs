namespace HackthonSpurs.Application.Queries;

/// <summary>An original physical row with its current candidates and separately scoped metadata.</summary>
internal sealed record ProductReviewedRow(ProductSourceLocation Location,
    IReadOnlyList<ProductReviewedClaim> Claims, IReadOnlyList<ProductReviewedClaim> Metadata,
    bool CertificateScopeUnconfirmed = false, bool ReceiptHasCertificate = false)
{
    /// <summary>Identify the exact technical publication that contained this privately resolved row.</summary>
    internal string? SourceFingerprint { get; init; }
}
