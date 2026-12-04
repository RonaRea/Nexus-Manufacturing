using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Nexus.Web.Data;
using Nexus.Web.Services;

namespace Nexus.Web.Controllers;
public sealed class HomeController(NexusDbContext db, TelemetryService telemetry) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewBag.Lines = await db.ProductionLines.AsNoTracking().OrderBy(x => x.LineId).ToListAsync(ct);
        ViewBag.Telemetry = await telemetry.LatestAsync(ct);
        ViewBag.InspectionCount = await db.ProductionLines.CountAsync(ct);
        return View();
    }
    public IActionResult Error() => View();
}
