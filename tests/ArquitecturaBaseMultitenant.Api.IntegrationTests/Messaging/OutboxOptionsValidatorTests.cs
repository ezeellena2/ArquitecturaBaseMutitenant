using ArquitecturaBaseMultitenant.Application.Configuration.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>
/// N8 y ADR 0066 §5: cada canal tiene su espera y su tope de intentos, y la entrega más lenta con su confirmación cabe en el
/// apagado del host; si no, la Api no arranca.
/// </summary>
public sealed class OutboxOptionsValidatorTests
{
    [Fact]
    public void The_defaults_fit_in_the_default_shutdown()
    {
        Assert.True(Validate(new OutboxOptions(), new HostOptions()).Succeeded);
    }

    [Fact]
    public void A_channel_takes_its_own_wait_and_attempts_and_the_rest_from_the_general_ones()
    {
        var options = Bind(new Dictionary<string, string?>
        {
            ["Messaging:Outbox:Channels:whatsapp:MaxAttempts"] = "3",
            ["Messaging:Outbox:Channels:email:DeliveryTimeoutSeconds"] = "12",
        });

        Assert.Equal(3, options.MaxAttemptsFor("whatsapp"));
        Assert.Equal(TimeSpan.FromSeconds(15), options.DeliveryTimeoutFor("whatsapp"));
        Assert.Equal(TimeSpan.FromSeconds(12), options.DeliveryTimeoutFor("email"));
        Assert.Equal(5, options.MaxAttemptsFor("email"));
        Assert.Equal(5, options.MaxAttemptsFor("other"));
        Assert.True(Validate(options, new HostOptions()).Succeeded);
    }

    [Fact]
    public void A_delivery_that_does_not_fit_in_the_shutdown_is_rejected()
    {
        var slowChannel = Bind(new Dictionary<string, string?> { ["Messaging:Outbox:Channels:whatsapp:DeliveryTimeoutSeconds"] = "25" });
        var failure = Validate(slowChannel, new HostOptions { ShutdownTimeout = TimeSpan.FromSeconds(30) });
        Assert.True(failure.Failed);
        Assert.Contains("shutdown", failure.FailureMessage, StringComparison.Ordinal);
        Assert.True(Validate(slowChannel, new HostOptions { ShutdownTimeout = TimeSpan.FromSeconds(60) }).Succeeded);
        Assert.True(Validate(new OutboxOptions(), new HostOptions { ShutdownTimeout = TimeSpan.FromSeconds(20) }).Failed);
    }

    [Fact]
    public void A_channel_value_out_of_range_is_rejected()
    {
        var options = Bind(new Dictionary<string, string?>
        {
            ["Messaging:Outbox:Channels:email:MaxAttempts"] = "0",
            ["Messaging:Outbox:Channels:email:DeliveryTimeoutSeconds"] = "61",
        });
        var result = Validate(options, new HostOptions { ShutdownTimeout = TimeSpan.FromMinutes(5) });
        Assert.True(result.Failed);
        Assert.Contains("Channels:email:MaxAttempts", result.FailureMessage, StringComparison.Ordinal);
        Assert.Contains("Channels:email:DeliveryTimeoutSeconds", result.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Api_appsettings_shutdown_timeout_and_outbox_options_pass_validation_in_production()
    {
        var apiDirectory = Path.Combine(FindRepositoryRoot(), "src", "ArquitecturaBaseMultitenant.Api");
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Production,
            ContentRootPath = apiDirectory,
        });
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddJsonFile(Path.Combine(apiDirectory, "appsettings.json"), optional: false);
        builder.Services.AddOptions<OutboxOptions>()
            .BindConfiguration(OutboxOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddMessaging(builder.Configuration, builder.Environment);

        Assert.Equal("00:00:30", builder.Configuration["HostOptions:ShutdownTimeout"]);

        using var host = builder.Build();
        var hostOptions = host.Services.GetRequiredService<IOptions<HostOptions>>().Value;
        Assert.Equal(TimeSpan.FromSeconds(30), hostOptions.ShutdownTimeout);

        var outboxOptions = host.Services.GetRequiredService<IOptions<OutboxOptions>>().Value;
        var result = new OutboxOptionsValidator(Options.Create(hostOptions)).Validate(null, outboxOptions);
        Assert.True(result.Succeeded, result.FailureMessage);
        host.Services.GetRequiredService<IStartupValidator>().Validate();
    }

    [Theory]
    [InlineData("00:00:40", 40)]
    [InlineData("00:01:00", 60)]
    public void The_host_shutdown_comes_from_the_HostOptions_section(string configured, int expectedSeconds)
    {
        // KAN-32: sin enlazar la sección, el host se quedaba en los 30 s por defecto aunque appsettings dijera otra cosa.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production });
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["HostOptions:ShutdownTimeout"] = configured });
        builder.Services.AddMessaging(builder.Configuration, builder.Environment);

        using var host = builder.Build();

        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), host.Services.GetRequiredService<IOptions<HostOptions>>().Value.ShutdownTimeout);
    }

    [Fact]
    public void The_root_shutdownTimeoutSeconds_of_the_host_wins_over_the_HostOptions_section()
    {
        // La clave raíz que documenta .NET, si el despliegue la fija, manda sobre los 30 s de appsettings: antes la
        // sección la tapaba sin aviso.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production });
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["HostOptions:ShutdownTimeout"] = "00:00:30",
            ["shutdownTimeoutSeconds"] = "60",
        });
        builder.Services.AddMessaging(builder.Configuration, builder.Environment);

        using var host = builder.Build();

        Assert.Equal(TimeSpan.FromSeconds(60), host.Services.GetRequiredService<IOptions<HostOptions>>().Value.ShutdownTimeout);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ArquitecturaBaseMultitenant.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root was not found.");
    }

    private static OutboxOptions Bind(Dictionary<string, string?> values)
    {
        var options = new OutboxOptions();
        new ConfigurationBuilder().AddInMemoryCollection(values).Build().GetSection(OutboxOptions.SectionName).Bind(options);
        return options;
    }

    private static ValidateOptionsResult Validate(OutboxOptions options, HostOptions host) =>
        new OutboxOptionsValidator(Options.Create(host)).Validate(null, options);
}
