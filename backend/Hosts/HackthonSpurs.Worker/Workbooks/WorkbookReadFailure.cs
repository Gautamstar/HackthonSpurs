using HackthonSpurs.Resources;

namespace HackthonSpurs.Worker.Workbooks;

/// <summary>Report a safe native-reading failure without including package content.</summary>
/// <param name="budget">Whether a configured limit, rather than unsupported input, caused the failure.</param>
internal sealed class WorkbookReadFailure(bool budget = false)
    : Exception(budget ? Errors.WorkbookOverBudget.Code : Errors.WorkbookUnreadable.Code);
