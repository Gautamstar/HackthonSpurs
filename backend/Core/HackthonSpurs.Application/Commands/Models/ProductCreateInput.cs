using HackthonSpurs.Application.Queries;

namespace HackthonSpurs.Application.Commands;

/// <summary>An explicit administrator baseline or an exact reviewed workbook source, never both.</summary>
public sealed record ProductCreateInput(Guid OperationId, string Reason, ProductIdentity? Identity,
    IReadOnlyList<ProductValue>? Values, ProductSourceRef? Source);
