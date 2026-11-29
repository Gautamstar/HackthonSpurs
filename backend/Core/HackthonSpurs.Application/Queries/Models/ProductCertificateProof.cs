namespace HackthonSpurs.Application.Queries;

/// <summary>Reviewed proof of a linked row's certificate qualification, not a country or customs determination.</summary>
public sealed record ProductCertificateProof(bool EligibleForReliance, string? Restriction,
    IReadOnlyList<ProductValue> ReviewedProofs);
