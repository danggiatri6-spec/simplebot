using CloudSLBot.Protocol.LibreMetaverse;
using CloudSLBot.Runtime.Configuration;
using CloudSLBot.Runtime.Workers;

var configPath = args.Length > 0
    ? args[0]
    : Environment.GetEnvironmentVariable("SLBOT_CONFIG_PATH") ?? "config/accounts.json";

if (!File.Exists(configPath))
{
    Console.Error.WriteLine($"Configuration file not found: {configPath}");
    Console.Error.WriteLine("Copy config/accounts.example.json to config/accounts.json and set each password environment variable.");
    return 2;
}

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

RuntimeConfiguration configuration;
try
{
    configuration = await RuntimeConfiguration.LoadAsync(configPath, cancellation.Token);
}
catch (Exception exception) when (exception is IOException or System.Text.Json.JsonException or InvalidDataException)
{
    Console.Error.WriteLine($"Configuration error: {exception.Message}");
    return 2;
}

Console.WriteLine($"Starting {configuration.Accounts.Count} account worker(s). Press Ctrl+C to stop.");

var workers = configuration.Accounts.Select(async account =>
{
    var worker = new AccountWorker(account, new LibreMetaverseGridSession(), Console.WriteLine);
    try
    {
        await worker.RunAsync(cancellation.Token);
    }
    catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
    {
        // Expected during graceful shutdown.
    }
    catch (Exception exception)
    {
        // Exception details from protocol/login providers can contain sensitive server data.
        Console.Error.WriteLine($"[{account.AccountId}] worker stopped: {exception.GetType().Name}.");
    }
});

await Task.WhenAll(workers);
Console.WriteLine("All account workers stopped.");
return 0;
