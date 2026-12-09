using System.Text;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

[Collection(ApiTestGroup.Name)]
public sealed class StoredFileIsolationTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Names_are_opaque_to_sql_and_a_cipher_copied_between_organizations_does_not_decrypt()
    {
        const string fileName = "Informe de la organización A.pdf";
        var a = await SeedAsync("Archivos de A", fileName);
        var b = await SeedAsync("Archivos de B", "Informe de B.pdf");

        Assert.Equal(fileName, await FindNameAsync(a, a.FileId));
        Assert.Null(await FindNameAsync(b, a.FileId));

        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, a.TenantId, Ct);
        await using var raw = new NpgsqlCommand("""SELECT "FileName" FROM tenant."StoredFiles" WHERE "Id" = @id""", connection);
        raw.Parameters.AddWithValue("id", b.FileId);
        Assert.Null(await raw.ExecuteScalarAsync(Ct)); // La RLS protege incluso sin el filtro de EF.
        raw.Parameters["id"].Value = a.FileId;
        var cipher = Assert.IsType<byte[]>(await raw.ExecuteScalarAsync(Ct));
        Assert.False(Encoding.UTF8.GetString(cipher).Contains(fileName, StringComparison.Ordinal));

        await using var second = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, b.TenantId, Ct);
        await using var replace = new NpgsqlCommand("""UPDATE tenant."StoredFiles" SET "FileName" = @cipher WHERE "Id" = @id""", second);
        replace.Parameters.AddWithValue("id", b.FileId);
        replace.Parameters.AddWithValue("cipher", cipher);
        Assert.Equal(1, await replace.ExecuteNonQueryAsync(Ct));

        Assert.Equal(string.Empty, await FindNameAsync(b, b.FileId));
        Assert.Equal(fileName, await FindNameAsync(a, a.FileId));
    }

    private async Task<(Guid TenantId, Guid FileId)> SeedAsync(string name, string fileName)
    {
        var organization = Tenant.CreateBusiness(name, requiresApproval: false);
        Assert.True(organization.Activate().IsSuccess);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var access = services.GetRequiredService<ITenantScope>().Enter(organization.Id);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var work = services.GetRequiredService<IUnitOfWork>();
        var writer = services.GetRequiredService<StoredFileWriter>();
        var handle = new VerifiedFile("forms:record", Guid.NewGuid().ToString("N"), null, fileName, FileMediaTypes.Pdf,
            10, new string('a', 64), null, null, organization.Id);
        Assert.Throws<InvalidOperationException>(() => writer.Add(handle));

        var saved = await work.ExecuteInTransactionAsync(_ =>
        {
            db.Tenants.Add(organization);
            return Task.FromResult(Result.Success(writer.Add(handle).Id));
        }, CommitPolicy.OnSuccess, Ct);
        return (organization.Id, saved.Value);
    }

    private async Task<string?> FindNameAsync((Guid TenantId, Guid FileId) scopeOwner, Guid fileId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var access = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(scopeOwner.TenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.Set<StoredFile>().AsNoTracking().Where(file => file.Id == fileId).Select(file => file.FileName)
            .SingleOrDefaultAsync(Ct);
    }
}
