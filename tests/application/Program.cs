using HackthonSpurs.Application.Tests;

await AdmissionChecks.RunAsync();
await SearchChecks.RunAsync();
await ReadingChecks.RunAsync();
await IndexingChecks.RunAsync();
await WorkspaceChecks.RunAsync();
await MirrorChecks.RunAsync();
await CandidateChecks.RunAsync();
Console.WriteLine("PASS: offline application commands, semantic search, leased job attempts, mirroring and evidence candidates.");
