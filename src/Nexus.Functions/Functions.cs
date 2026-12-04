using System.Net;
using System.Text.Json;
using Azure.Data.Tables;
using Azure.Storage.Blobs;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Nexus.Functions;

public sealed class BlobInspectionFunction(IConfiguration config, ILogger<BlobInspectionFunction> logger)
{
    [Function("ProcessDefectImage")]
    public async Task Run([BlobTrigger("defect-images/{name}", Connection = "AzureWebJobsStorage")] BlobClient blob, string name, CancellationToken ct)
    {
        var properties = await blob.GetPropertiesAsync(cancellationToken: ct);
        var table = new TableClient(config["AzureWebJobsStorage"], config["TelemetryTable"] ?? "NexusTelemetry");
        await table.CreateIfNotExistsAsync(ct);
        var entity = new TableEntity("QUALITY", Guid.NewGuid().ToString("N"))
        {
            ["Kind"] = "ImageProcessed", ["BlobName"] = name,
            ["ContentType"] = properties.Value.ContentType ?? "unknown",
            ["SizeBytes"] = properties.Value.ContentLength,
            ["RecordedUtc"] = DateTimeOffset.UtcNow
        };
        await table.AddEntityAsync(entity, ct);
        logger.LogInformation("Processed inspection image {BlobName} ({Size} bytes)", name, properties.Value.ContentLength);
    }
}

public sealed class TelemetryReadFunction(IConfiguration config, ILogger<TelemetryReadFunction> logger)
{
    [Function("GetLatestTelemetry")]
    public async Task<HttpResponseData> Run([HttpTrigger(AuthorizationLevel.Function, "get", Route = "telemetry")] HttpRequestData req, CancellationToken ct)
    {
        var response = req.CreateResponse(HttpStatusCode.OK);
        try
        {
            var table = new TableClient(config["AzureWebJobsStorage"], config["TelemetryTable"] ?? "NexusTelemetry");
            var rows = new List<TableEntity>();
            await foreach (var e in table.QueryAsync<TableEntity>(filter: "Kind eq 'Telemetry'", maxPerPage: 100, cancellationToken: ct)) rows.Add(e);
            var latest = rows.OrderByDescending(e => e.GetDateTimeOffset("RecordedUtc"))
                .Take(50).Select(e => new { lineId = e.PartitionKey, metric = e.GetString("Metric"), value = e.GetDouble("Value"), recordedUtc = e.GetDateTimeOffset("RecordedUtc") });
            await response.WriteAsJsonAsync(latest, cancellationToken: ct);
        }
        catch (Exception ex) { logger.LogError(ex, "Telemetry query failed"); response = req.CreateResponse(HttpStatusCode.ServiceUnavailable); await response.WriteStringAsync("Telemetry storage is unavailable.", ct); }
        return response;
    }
}

public sealed record HaltCommand(string LineId, string Reason, string RequestedBy, DateTimeOffset RequestedUtc);
public sealed class HaltRequestFunction(IConfiguration config, ILogger<HaltRequestFunction> logger)
{
    [Function("RequestLineHalt")]
    public async Task<HttpResponseData> Run([HttpTrigger(AuthorizationLevel.Function, "post", Route = "line-halt")] HttpRequestData req, CancellationToken ct)
    {
        HaltCommand? command;
        try { command = await JsonSerializer.DeserializeAsync<HaltCommand>(req.Body, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }, ct); }
        catch (JsonException) { command = null; }
        if (command is null || string.IsNullOrWhiteSpace(command.LineId) || string.IsNullOrWhiteSpace(command.Reason))
        { var bad = req.CreateResponse(HttpStatusCode.BadRequest); await bad.WriteStringAsync("lineId and reason are required.", ct); return bad; }
        var queue = new Azure.Storage.Queues.QueueClient(config["AzureWebJobsStorage"], config["HaltQueue"] ?? "line-halt-commands");
        await queue.CreateIfNotExistsAsync(cancellationToken: ct);
        await queue.SendMessageAsync(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(command))), cancellationToken: ct);
        logger.LogInformation("Queued halt command for {LineId}", command.LineId);
        var response = req.CreateResponse(HttpStatusCode.Accepted); await response.WriteAsJsonAsync(new { status = "queued", command.LineId }, ct); return response;
    }
}

public sealed class ApplyHaltFunction(IConfiguration config, ILogger<ApplyHaltFunction> logger)
{
    [Function("ApplyLineHalt")]
    public async Task Run([QueueTrigger("line-halt-commands", Connection = "AzureWebJobsStorage")] string message, CancellationToken ct)
    {
        var command = JsonSerializer.Deserialize<HaltCommand>(message, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException("Invalid halt command.");
        var connection = config["SqlConnectionString"] ?? throw new InvalidOperationException("SqlConnectionString is not configured.");
        await using var sql = new SqlConnection(connection); await sql.OpenAsync(ct);
        await using var cmd = sql.CreateCommand();
        cmd.CommandText = "UPDATE ProductionLines SET Status = @status, UpdatedUtc = @updated, UpdatedBy = @by, Reason = @reason WHERE LineId = @line; IF @@ROWCOUNT = 0 INSERT INTO ProductionLines (LineId, Status, UpdatedUtc, UpdatedBy, Reason) VALUES (@line, @status, @updated, @by, @reason);";
        cmd.Parameters.AddWithValue("@line", command.LineId); cmd.Parameters.AddWithValue("@status", "Halted");
        cmd.Parameters.AddWithValue("@updated", DateTimeOffset.UtcNow); cmd.Parameters.AddWithValue("@by", command.RequestedBy);
        cmd.Parameters.AddWithValue("@reason", command.Reason); await cmd.ExecuteNonQueryAsync(ct);
        logger.LogInformation("Applied halt for production line {LineId}", command.LineId);
    }
}
