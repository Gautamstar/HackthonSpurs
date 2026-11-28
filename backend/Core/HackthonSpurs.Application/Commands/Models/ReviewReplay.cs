using HackthonSpurs.Application.Queries;

namespace HackthonSpurs.Application.Commands;

/// <summary>The original stored decision paired with the immutable request fingerprint used to authorize replay.</summary>
public sealed record ReviewReplay(ReviewDecision Decision, string Fingerprint);
