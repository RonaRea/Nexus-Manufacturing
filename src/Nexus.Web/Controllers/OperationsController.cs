using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Nexus.Web.Data;
using Nexus.Web.Services;

namespace Nexus.Web.Controllers;
[Authorize]
public sealed class OperationsController(NexusDbContext db, StorageService storage, QueueService queue) : Controller
{
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Upload(IFormFile photo, string lineId, string notes, CancellationToken ct)
    {
        if (photo is null || photo.Length == 0 || photo.Length > 15 * 1024 * 1024) { TempData["Message"] = "Choose an image up to 15 MB."; return RedirectToAction("Index", "Home"); }
        if (!photo.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)) { TempData["Message"] = "Only image uploads are accepted."; return RedirectToAction("Index", "Home"); }
        var uri = await storage.UploadAsync(photo, ct);
        await storage.LogInspectionAsync(lineId, Guid.NewGuid().ToString("N"), "InspectionUpload", $"{uri} | {notes}", ct);
        TempData["Message"] = "Inspection image uploaded. Blob processing writes its audit row when Azure Storage is configured.";
        return RedirectToAction("Index", "Home");
    }
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "QAManager,SystemAdmin")]
    public async Task<IActionResult> Halt(string lineId, string reason, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reason)) { TempData["Message"] = "A halt reason is required."; return RedirectToAction("Index", "Home"); }
        await queue.EnqueueHaltAsync(lineId, reason, User.Identity?.Name ?? "unknown", ct);
        if (string.IsNullOrWhiteSpace(HttpContext.RequestServices.GetRequiredService<IConfiguration>()["AzureStorage"]))
        {
            var line = await db.ProductionLines.SingleOrDefaultAsync(x => x.LineId == lineId, ct);
            if (line != null) { line.Status = "Halted"; line.UpdatedUtc = DateTimeOffset.UtcNow; line.UpdatedBy = User.Identity?.Name ?? "unknown"; line.Reason = reason; await db.SaveChangesAsync(ct); }
        }
        TempData["Message"] = "Line halt command submitted.";
        return RedirectToAction("Index", "Home");
    }
}
