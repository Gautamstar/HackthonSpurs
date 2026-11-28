using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Keep alternative readings side by side; never merge rows, lines, pages or receipts.</summary>
internal static class CandidateConflicts
{
    /// <summary>Mark distinct values in the supplied single structural or textual scope without electing a winner.</summary>
    internal static void Mark(List<CandidateAssertion> scope)
    {
        var competingFields = scope.Where(assertion => assertion.NormalizedValue is not null)
            .GroupBy(assertion => assertion.Field, StringComparer.Ordinal)
            .Where(field => field.Select(assertion => (CandidateValues.ComparisonKey(assertion), assertion.Unit))
                .Distinct().Take(2).Count() == 2)
            .Select(field => field.Key).ToHashSet(StringComparer.Ordinal);
        bool ambiguousIdentity = competingFields.Any(field => field is
            CandidateFields.ProductId or CandidateFields.LineId or CandidateFields.PartId or
            CandidateFields.LotId or CandidateFields.SupplierId);
        for (int index = 0; index < scope.Count; index++)
        {
            var assertion = scope[index];
            if (assertion.NormalizedValue is null) continue;
            if (competingFields.Contains(assertion.Field))
                scope[index] = assertion with { Status = CandidateLexicon.Conflict };
            else if (ambiguousIdentity)
                scope[index] = assertion with { Status = CandidateLexicon.Unresolved, NormalizedValue = null, Unit = null };
        }
    }
}
