namespace HackthonSpurs.Application.Queries;

/// <summary>Locate a standalone OCR metadata assertion before adding it to the combined projection.</summary>
internal sealed record OcrMetadataObservation(int SourceOrdinal, bool Existing, int Line, CandidateAssertion Assertion);
