using ArquitecturaBaseMultitenant.Api.RequestContext;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures;

/// <summary>Una consulta que tarda lo que se le pide, para probar el tiempo máximo de las sentencias de un pedido (KAN-725).</summary>
[ApiController]
[Route("test/slow-query")]
public sealed class TestSlowQueryController(ApplicationDbContext db) : ControllerBase
{
    [HttpGet("{milliseconds:int}")]
    public Task<IActionResult> Sleep(int milliseconds, CancellationToken cancellationToken) => SleepAsync(milliseconds, cancellationToken);

    /// <summary>La misma consulta en una ruta que amplía el tope, como una exportación por planilla.</summary>
    [HttpGet("long/{milliseconds:int}")]
    [LongRunningStatements]
    public Task<IActionResult> SleepLong(int milliseconds, CancellationToken cancellationToken) => SleepAsync(milliseconds, cancellationToken);

    private async Task<IActionResult> SleepAsync(int milliseconds, CancellationToken cancellationToken)
    {
        var seconds = milliseconds / 1000.0;
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_sleep({seconds})", cancellationToken);
        return NoContent();
    }
}
