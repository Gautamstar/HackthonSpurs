using HackthonSpurs.Resources;

namespace HackthonSpurs.Application.Queries;

/// <summary>Bound assertion count and repeated evidence characters before returning a complete projection.</summary>
internal sealed class CandidateProjectionBuffer
{
    private readonly List<CandidateAssertion> assertions = [];
    private long characters;

    internal IReadOnlyList<CandidateAssertion> Assertions => assertions;

    /// <summary>Append the extension only in full, preserving a previously valid legacy projection on overflow.</summary>
    internal bool TryAppend(CandidateProjectionBuffer extension)
    {
        if (assertions.Count + extension.assertions.Count > Policy.MaxCandidateAssertions ||
            characters + extension.characters > Policy.MaxCandidateEvidenceCharacters) return false;
        Add(extension.assertions);
        return true;
    }

    /// <summary>Append assertions from one source scope or abort the entire projection when either bound is reached.</summary>
    internal void Add(IEnumerable<CandidateAssertion> scope)
    {
        foreach (var assertion in scope)
        {
            characters += assertion.RawValue.Length + (assertion.NormalizedValue?.Length ?? 0) +
                assertion.Evidence.Sum(evidence => evidence.Excerpt.Length);
            if (assertions.Count >= Policy.MaxCandidateAssertions || characters > Policy.MaxCandidateEvidenceCharacters)
                throw new CandidateProjectionLimitException();
            assertions.Add(assertion);
        }
    }
}
