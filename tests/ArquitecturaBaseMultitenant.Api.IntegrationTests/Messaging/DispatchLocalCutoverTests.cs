using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed partial class FileTransportCutoverTests
{
    [Fact]
    public async Task Local_cutover_only_activates_initial_routes_and_preserves_a_rollback()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = ApiFactory.WithOwnServer();
        await app.InitializeAsync();
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        await using var broker = BuildBroker(password);
        var factory = await StartBrokerAsync(broker, password, ct);
        var (publisher, receiver) = await CreateRolesAsync(app, ct);
        var settings = new FileDispatchSettings { Origin = "local", Broker = factory, Publisher = publisher, Receiver = receiver };
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:postgres-bootstrap"] = app.BootstrapConnectionString
        }).Build();
        await using var db = NpgsqlDataSource.Create(app.AdminConnectionString);
        await using var active = db.CreateCommand("""
            SELECT count(*) FROM dispatch.routes WHERE rabbit AND generation=2 AND origin='local'
            """);
        string[] queues = ["files", "work"];
        await FileDispatchDevelopment.PrepareAsync(settings, config, queues, ct);
        Assert.Equal(0L, await active.ExecuteScalarAsync(ct));

        config["FileDispatch:LocalCutover"] = "true";
        await FileDispatchDevelopment.PrepareAsync(settings, config, queues, ct);
        Assert.Equal(2L, await active.ExecuteScalarAsync(ct));
        await using var listener = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(publisher) { Pooling = false }.ConnectionString);
        await listener.OpenAsync(ct);
        await using var disconnect = new NpgsqlCommand("SHOW client_connection_check_interval", listener);
        Assert.Equal("30s", await disconnect.ExecuteScalarAsync(ct));
        await using var rollback = db.CreateCommand("""
            UPDATE dispatch.routes SET generation=3, rabbit=false WHERE family='work'
            """);
        Assert.Equal(1, await rollback.ExecuteNonQueryAsync(ct));
        await FileDispatchDevelopment.PrepareAsync(settings, config, queues, ct);
        Assert.Equal(1L, await active.ExecuteScalarAsync(ct));
        await using var previous = db.CreateCommand("""
            SELECT NOT rabbit AND generation=3 AND origin='local' FROM dispatch.routes WHERE family='work'
            """);
        Assert.Equal(true, await previous.ExecuteScalarAsync(ct));
    }
}
