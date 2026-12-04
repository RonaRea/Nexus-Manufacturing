using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Nexus.Web.Services;

namespace Nexus.Web.Controllers;
[ApiController, Route("api/telemetry")]
public sealed class TelemetryController(TelemetryService telemetry, IConfiguration config) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Post([FromBody] TelemetryInput input, CancellationToken ct)
    {
        var expected = config["TelemetryApiKey"];
        if (!string.IsNullOrWhiteSpace(expected))
        {
            var provided = Request.Headers["X-Nexus-Key"].ToString();
            if (string.IsNullOrEmpty(provided) || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(provided), Encoding.UTF8.GetBytes(expected))) return Unauthorized();
        }
        if (string.IsNullOrWhiteSpace(input.LineId) || input.LineId.Length > 80 || string.IsNullOrWhiteSpace(input.Metric) || input.Metric.Length > 80 || !double.IsFinite(input.Value)) return BadRequest("lineId, metric, and a finite value are required.");
        var item = new TelemetryItem(input.LineId, input.Metric, input.Value, input.RecordedUtc ?? DateTimeOffset.UtcNow);
        await telemetry.RecordAsync(item, ct);
        return Accepted(new { status = "recorded", item });
    }
}
public sealed record TelemetryInput(string LineId, string Metric, double Value, DateTimeOffset? RecordedUtc);
