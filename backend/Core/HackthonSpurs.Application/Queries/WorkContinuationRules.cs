using System.Security.Cryptography;
using System.Text;
using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Validate typed work selectors before the request can query a private publication.</summary>
internal static class WorkContinuationRules
{
    /// <summary>Reject unbounded keys, arbitrary destination kinds and mismatched per-kind selector fields.</summary>
    internal static bool Valid(WorkContinuationTarget target)
    {
        if (target.DocumentId == Guid.Empty || target.ProjectionVersion < 1 || target.RowKey is not { Length: > 0 } row ||
            row.Trim() != row || row.Any(char.IsControl) || Encoding.UTF8.GetByteCount(row) > ObservationDetail.MaxRowKeyBytes)
            return false;
        return target.Kind switch
        {
            WorkContinuationWire.Row => target.IssueCode is null && target.AssertionId is null && target.AssertionVersion is null,
            WorkContinuationWire.Exception => IsActionable(target.IssueCode) &&
                target.AssertionId is null && target.AssertionVersion is null,
            WorkContinuationWire.Review => target.IssueCode is null && target.AssertionVersion is >= 0 &&
                target.AssertionId is { Length: SHA256.HashSizeInBytes * 2 } id &&
                id.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'),
            _ => false
        };
    }

    /// <summary>Allow only an existing actionable physical-row issue, not raw warnings or document status prose.</summary>
    internal static bool IsActionable(string? code) => code is ObservationWire.MissingFields or ObservationWire.Uncertain or
        ObservationWire.MixedHeader or ObservationWire.PossibleCrop or ObservationWire.MissingPriceBasis ||
        code == Errors.NoReadableText.Code;
}
