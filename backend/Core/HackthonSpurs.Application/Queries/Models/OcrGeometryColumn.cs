namespace HackthonSpurs.Application.Queries;

/// <summary>An observed header start, optional field, and individual literal heading excerpts.</summary>
internal sealed record OcrGeometryColumn(double X, string? Field, string[] Heading, bool GeometryAlias);
