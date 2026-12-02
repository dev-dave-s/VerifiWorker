using Coravel;
using Microsoft.Extensions.Configuration;
using Serilog;
using VerifiWorker;
using VerifiWorker.Archer;
using VerifiWorker.Models;
using VerifiWorker.Verifi;


try
{
    var builder = Host.CreateApplicationBuilder(args);

    builder.Services.Configure<List<PlantConfig>>(
        builder.Configuration.GetSection("Plants"));
    builder.Services.AddSerilog((config) =>
    {
        config.ReadFrom.Configuration(builder.Configuration)
            .Enrich.WithProperty("Application", "VerifiWorker");
    });
    builder.Services.AddHttpClient(nameof(VerifiConnector), client =>
    {
        client.BaseAddress = new Uri("https://hub.verificoncrete.com/api/");
    });
    builder.Services.AddTransient<ArcherConnector>();
    builder.Services.AddTransient<VerifiConnector>();
    builder.Services.AddSingleton<TicketTracker>();

    builder.Services.AddScheduler();
    builder.Services.AddTransient<Processor>();
    builder.Services.AddWindowsService();

    var host = builder.Build();

    host.Services.UseScheduler(scheduler =>
    {
        scheduler.Schedule<Processor>()
            .EveryFifteenSeconds()
            .PreventOverlapping(nameof(Processor));
    });

    host.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Service has shutdown unexpectedly.");
}
finally
{
    await Log.CloseAndFlushAsync();
}