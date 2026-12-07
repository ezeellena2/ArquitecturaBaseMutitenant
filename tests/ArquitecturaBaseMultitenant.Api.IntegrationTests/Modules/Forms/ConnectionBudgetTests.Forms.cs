using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

public sealed partial class ConnectionBudgetTests
{
    static partial void VerifyFormsPool(IServiceProvider scopedProvider)
    {
        var formWorkLease = scopedProvider.GetRequiredService<IFormWorkLease>();
        Assert.Equal(100, new NpgsqlConnectionStringBuilder(ExtractConnectionString(formWorkLease)).MaxPoolSize);
    }
}
