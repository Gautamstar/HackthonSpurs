namespace HackthonSpurs.Application.Queries;

/// <summary>Receipt summaries and available continuation keys.</summary>
public sealed record DocumentInventoryPage(IReadOnlyList<DocumentInventoryItem> Items, int? NextOffset, DocumentInventoryCursor? Next);
