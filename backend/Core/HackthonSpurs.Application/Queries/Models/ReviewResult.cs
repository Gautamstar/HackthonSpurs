using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>A bounded review view or its safe public failure.</summary>
public sealed record ReviewResult<T>(T? Value = null, BackendError? Error = null) where T : class;
