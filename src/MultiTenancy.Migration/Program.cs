using System.CommandLine;
using Microsoft.Extensions.Logging;
using MultiTenancy.Migration;

var rootCommand = new RootCommand("Multi-Tenant Schema Migration CLI");

var connectionStringOption = new Option<string>(
    "--connection-string", "PostgreSQL connection string") { IsRequired = true };
var batchSizeOption = new Option<int>(
    "--batch-size", () => 10, "Number of schemas to migrate in parallel per batch");
var lockTimeoutOption = new Option<int>(
    "--lock-timeout-ms", () => 5000, "Lock timeout in milliseconds");

rootCommand.AddOption(connectionStringOption);
rootCommand.AddOption(batchSizeOption);
rootCommand.AddOption(lockTimeoutOption);

rootCommand.SetHandler(async (connStr, batchSize, lockTimeoutMs) =>
{
    using var loggerFactory = LoggerFactory.Create(b => b.AddConsole());
    var logger = loggerFactory.CreateLogger<MigrationRunner>();

    var runner = new MigrationRunner(logger, connStr, batchSize, TimeSpan.FromMilliseconds(lockTimeoutMs));
    var result = await runner.RunAsync();

    Console.WriteLine($"\n=== Migration Complete ===");
    Console.WriteLine($"Succeeded: {result.Succeeded.Count}");
    Console.WriteLine($"Failed:    {result.Failed.Count}");

    if (result.Failed.Count > 0)
    {
        Console.WriteLine("\nFailed schemas:");
        foreach (var (schema, error) in result.Failed)
            Console.WriteLine($"  - {schema}: {error}");

        Environment.ExitCode = 1;
    }
}, connectionStringOption, batchSizeOption, lockTimeoutOption);

return await rootCommand.InvokeAsync(args);
