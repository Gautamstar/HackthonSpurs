using HackthonSpurs.Resources;
using HackthonSpurs.Worker.Composition;
using HackthonSpurs.Worker.Processing;
using Microsoft.Extensions.Hosting;

if (args.FirstOrDefault() == ObservationQueue.RefreshInvoiceCommand)
    return await RefreshStoredInvoice.RunAsync(args, Host.CreateApplicationBuilder().Configuration);
if (args.FirstOrDefault() == ObservationQueue.RefreshPrintedBomCommand)
    return await RefreshStoredPrintedBom.RunAsync(args, Host.CreateApplicationBuilder().Configuration);
if (args.FirstOrDefault() == ObservationQueue.RepairInvoiceSupplierCommand)
    return await RepairStoredInvoiceSupplier.RunAsync(args, Host.CreateApplicationBuilder().Configuration);
var builder = Host.CreateApplicationBuilder(args);
var indexLane = WorkerComposition.Register(builder);
using var host = builder.Build();
WorkerComposition.Validate(host, indexLane);
await host.RunAsync();
return 0;
