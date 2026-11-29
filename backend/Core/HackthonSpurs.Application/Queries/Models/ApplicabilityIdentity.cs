namespace HackthonSpurs.Application.Queries;

/// <summary>Only uniquely attributable normalized values from this one row qualify as keys for finding possible matches.</summary>
public sealed record ApplicabilityIdentity(string? Part, string? Product, string? Line, string? Lot,
    string? Supplier, string? Revision);
