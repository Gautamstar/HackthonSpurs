using HackthonSpurs.Application.Tests;

await AdmissionChecks.RunAsync();
await SearchChecks.RunAsync();
await ReadingChecks.RunAsync();
await IndexingChecks.RunAsync();
await WorkspaceChecks.RunAsync();
await MirrorChecks.RunAsync();
await CandidateChecks.RunAsync();
ObservationChecks.Run();
PublishedTextObservationChecks.Run();
CsvObservationBandsChecks.Run();
await NativeBomProjectionChecks.RunAsync();
await ReviewChecks.RunAsync();
await ProductProofChecks.RunAsync();
await ProductCertificateChecks.RunAsync();
await TrackerOriginChecks.RunAsync();
await BlanketSupplierChecks.RunAsync();
Console.WriteLine("PASS: offline application commands, semantic search, leased job attempts, mirroring, evidence candidates, review decisions, private product proof and the value tracker.");
