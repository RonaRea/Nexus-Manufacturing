using Azure.Data.Tables;
using Azure.Storage.Blobs;
using Azure.Storage.Queues;
using System.Text.Json;

namespace Nexus.Web.Services;

public sealed class StorageService(IConfiguration config, IWebHostEnvironment env)
{
    private readonly string? _connection = config["AzureStorage"] ?? config.GetConnectionString("AzureStorage");
    public async Task<string> UploadAsync(IFormFile file, CancellationToken ct)
    {
        var safeName = $"{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}{Path.GetExtension(Path.GetFileName(file.FileName))}";
        if (!string.IsNullOrWhiteSpace(_connection))
        {
            var container = new BlobContainerClient(_connection, config["BlobContainer"] ?? "defect-images");
            await container.CreateIfNotExistsAsync(cancellationToken: ct);
            var blob = container.GetBlobClient(safeName);
            await blob.UploadAsync(file.OpenReadStream(), overwrite: false, cancellationToken: ct);
            return blob.Uri.ToString();
        }
        var dir = Path.Combine(env.WebRootPath, "uploads"); Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, safeName);
        await using var fs = File.Create(path); await file.CopyToAsync(fs, ct);
        return "/uploads/" + safeName;
    }
    public async Task PublishHaltAsync(string lineId, string reason, string requestedBy, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_connection)) return;
        var queue = new QueueClient(_connection, config["HaltQueue"] ?? "line-halt-commands");
        await queue.CreateIfNotExistsAsync(cancellationToken: ct);
        var payload = JsonSerializer.Serialize(new HaltCommand(lineId, reason, requestedBy, DateTimeOffset.UtcNow));
        await queue.SendMessageAsync(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(payload)), cancellationToken: ct);
    }
    public async Task LogInspectionAsync(string partition, string row, string kind, string detail, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_connection)) return;
        var table = new TableClient(_connection, config["TelemetryTable"] ?? "NexusTelemetry");
        await table.CreateIfNotExistsAsync(ct);
        var entity = new TableEntity(partition, row) { ["Kind"] = kind, ["Detail"] = detail, ["RecordedUtc"] = DateTimeOffset.UtcNow };
        await table.UpsertEntityAsync(entity, cancellationToken: ct);
    }
}
public sealed record HaltCommand(string LineId, string Reason, string RequestedBy, DateTimeOffset RequestedUtc);
