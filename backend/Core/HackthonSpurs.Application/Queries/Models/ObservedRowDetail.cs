using System.Text.Json.Serialization;
using HackthonSpurs.Application.Processing;

namespace HackthonSpurs.Application.Queries;

/// <summary>The read-only API view of a persisted row, with optional local availability information.</summary>
public sealed record ObservedRowDetail(string RowKey, string Kind, string? ScopeKey, string? Label,
    ObservationLocator Locator, IReadOnlyList<ObservationField> Fields, IReadOnlyList<string> Issues,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ObservedUnavailableValue? UnavailableValue);
