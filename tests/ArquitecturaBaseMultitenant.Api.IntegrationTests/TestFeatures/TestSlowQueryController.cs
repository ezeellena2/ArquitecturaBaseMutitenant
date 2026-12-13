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
    public async Task<IActionResult> Sleep(int milliseconds, CancellationToken cancellationToken)
    {
        var seconds = milliseconds / 1000.0;
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_sleep({seconds})", cancellationToken);
        return NoContent();
    }
}
