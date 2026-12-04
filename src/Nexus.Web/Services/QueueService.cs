namespace Nexus.Web.Services;
public sealed class QueueService(StorageService storage)
{
    public Task EnqueueHaltAsync(string lineId, string reason, string user, CancellationToken ct) => storage.PublishHaltAsync(lineId, reason, user, ct);
}
