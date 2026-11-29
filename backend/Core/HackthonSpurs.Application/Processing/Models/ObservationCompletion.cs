namespace HackthonSpurs.Application.Processing;

/// <summary>Complete a lease with derived evidence, a safe unresolved reason or a scheduled retry.</summary>
/// <param name="Projection">Versioned business result, never an attestation.</param>
/// <param name="Issue">Safe operational diagnostic, separate from parser issues.</param>
/// <param name="RetryDelay">Delay before eligible retry, or null for a terminal outcome.</param>
public sealed record ObservationCompletion(ObservationProjection? Projection, string? Issue = null, TimeSpan? RetryDelay = null);
