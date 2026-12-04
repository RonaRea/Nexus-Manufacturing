using Azure.Data.Tables;
using Azure;
namespace Nexus.Web.Services;

public sealed record TelemetryItem(string LineId, string Metric, double Value, DateTimeOffset RecordedUtc);
public sealed class TelemetryService(IConfiguration config)
{
    private readonly string? _connection = config["AzureStorage"] ?? config.GetConnectionString("AzureStorage");
    public async Task<IReadOnlyList<TelemetryItem>> LatestAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_connection)) return Demo();
        var table = new TableClient(_connection, config["TelemetryTable"] ?? "NexusTelemetry");
        await table.CreateIfNotExistsAsync(ct);
        var items = new List<TelemetryItem>();
        await foreach (var e in table.QueryAsync<TableEntity>(filter: "Kind eq 'Telemetry'", maxPerPage: 100, cancellationToken: ct))
        {
            items.Add(new TelemetryItem(e.PartitionKey, e.GetString("Metric") ?? "reading", e.GetDouble("Value") ?? 0,
                e.GetDateTimeOffset("RecordedUtc") ?? DateTimeOffset.UtcNow));
        }
        return items.OrderByDescending(x => x.RecordedUtc).Take(50).ToList();
    }
    public async Task RecordAsync(TelemetryItem item, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_connection)) return;
        var table = new TableClient(_connection, config["TelemetryTable"] ?? "NexusTelemetry");
        await table.CreateIfNotExistsAsync(ct);
        var entity = new TableEntity(item.LineId, $"{DateTimeOffset.MaxValue.UtcTicks - item.RecordedUtc.UtcTicks:D19}-{Guid.NewGuid():N}")
        {
            ["Kind"] = "Telemetry", ["Metric"] = item.Metric, ["Value"] = item.Value, ["RecordedUtc"] = item.RecordedUtc
        };
        await table.AddEntityAsync(entity, ct);
    }
    private static IReadOnlyList<TelemetryItem> Demo() => Enumerable.Range(0, 12).Select(i =>
        new TelemetryItem($"LINE-{i % 3 + 1:00}", i % 2 == 0 ? "TemperatureC" : "UnitsPerMinute", i % 2 == 0 ? 63 + i : 80 + i * 2, DateTimeOffset.UtcNow.AddMinutes(-i))).ToList();
}
