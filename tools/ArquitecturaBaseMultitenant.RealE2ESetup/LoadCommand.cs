using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Carga;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.WhatsAppBrowser;
using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;

namespace ArquitecturaBaseMultitenant.RealE2ESetup;

/// <summary>
/// La orden «load» de la prueba de carga manual (E18, KAN-728, <c>scripts/carga/</c>), solo en el entorno aislado:
/// <list type="bullet">
/// <item><c>seed</c> arma una organización grande y varias chicas, con WhatsApp prendido, un número y volumen; sus operadores
/// tienen correo sintético (el primero es el Dueño y los demás, administradores de la organización) e ingresan por la puerta
/// real. Contesta los tokens, las cookies y los ids, que el runner guarda en su temporal y nunca imprime.</item>
/// <item><c>tokens</c> vuelve a ingresar a los mismos operadores, porque el token vence a los 15 minutos.</item>
/// <item><c>poolStart</c> y <c>poolStop</c> muestrean <c>pg_stat_activity</c> por pool de la Api mientras corre un escenario:
/// la Api no publica el uso de sus pools por HTTP.</item>
/// </list>
/// </summary>
internal sealed class LoadCommand(IServiceProvider services, Func<HttpClientHandler> handlers, Uri api, string superuserConnection)
    : IDisposable
{
    internal const string RedirectUri = "https://localtest.me:5174/auth/callback";
    private const int MaxOrganizations = 20;
    private const int MaxSmallOperators = 10;
    private const int MaxBigOperators = 200;
    private const int MaxSamples = 7_200;
    private static readonly TimeSpan SampleInterval = TimeSpan.FromMilliseconds(500);
    private readonly string _run = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));
    private readonly List<SeededOrganization> _organizations = [];
    private PoolSampler? _sampler;

    /// <summary>Un muestreo que quedó corriendo (el runner se cortó) se detiene con el host.</summary>
    public void Dispose() => _sampler?.Dispose();

    public async Task<object> ExecuteAsync(JsonElement command, CancellationToken ct)
    {
        if (Environment.GetEnvironmentVariable("MT_E2E_ISOLATED") != "1")
            throw new InvalidOperationException("Load commands require isolated E2E mode.");
        return Text(command, "kind") switch
        {
            "seed" => await SeedAsync(command, ct),
            "tokens" => await IssueAsync(ct),
            "poolStart" => StartSampling(),
            "poolStop" => await StopSamplingAsync(),
            _ => throw new InvalidOperationException("Unsupported isolated load command."),
        };
    }

    private async Task<object> SeedAsync(JsonElement command, CancellationToken ct)
    {
        if (_organizations.Count > 0) throw new InvalidOperationException("The load environment is already seeded.");
        var smallCount = Number(command, "smallOrganizations", 0, MaxOrganizations);
        var smallOperators = Number(command, "smallOperators", 1, MaxSmallOperators);
        var bigOperators = Number(command, "bigOperators", 1, MaxBigOperators);
        var big = Volume(command, "big");
        var small = Volume(command, "small");
        for (var index = 0; index <= smallCount; index++)
        {
            var isBig = index == 0;
            var emails = Enumerable.Range(1, isBig ? bigOperators : smallOperators)
                .Select(number => Email.Create($"e2e-load-{_run}-{index}-{number}@example.test").Value).ToArray();
            var operatorIds = new List<Guid>();
            E7Preparation.AccountRegion? region = null;
            foreach (var email in emails)
            {
                var (userId, created) = await E7Preparation.CreateAccountAsync(services, email, ct);
                operatorIds.Add(userId);
                region ??= created;
            }
            // El primero es el Dueño; los demás, administradores de la organización, para leer la bandeja y los listados.
            var tenantId = await LoadOrganizationStager.StageAsync(services, isBig ? "Carga grande" : $"Carga chica {index}",
                TenantSettings.Create(region!.Culture, region.TimeZoneId, region.Currency), operatorIds, ct);
            await LoadVolumeSeeder.EnableWhatsAppAsync(services, tenantId, ct);
            var phoneNumberId = $"load-{_run}-{index}";
            var wabaId = $"load-waba-{_run}-{index}";
            var channelId = await WhatsAppBrowserControl.ConnectOrganizationNumberAsync(services, tenantId, phoneNumberId, wabaId, ct);
            var counts = await LoadVolumeSeeder.SeedAsync(services, superuserConnection, tenantId, channelId, isBig ? big : small, ct);
            _organizations.Add(new SeededOrganization(tenantId, isBig, phoneNumberId, wabaId, counts, [.. emails.Select(email => email.Value)]));
        }
        return await IssueAsync(ct);
    }

    private async Task<object> IssueAsync(CancellationToken ct)
    {
        if (_organizations.Count == 0) throw new InvalidOperationException("The load environment is not seeded.");
        var organizations = new List<object>();
        foreach (var organization in _organizations)
        {
            var operators = new List<object>();
            foreach (var email in organization.Emails)
            {
                var cookies = new CookieContainer();
                var handler = handlers();
                handler.UseCookies = true;
                handler.CookieContainer = cookies;
                handler.AllowAutoRedirect = false;
                using var client = new HttpClient(handler) { BaseAddress = api };
                var token = await LoadSessionIssuer.SignInAsync(client, services, email, organization.TenantId, RedirectUri, ct);
                operators.Add(new { email, accessToken = token, cookie = cookies.GetCookieHeader(api) });
            }
            organizations.Add(new
            {
                tenantId = organization.TenantId,
                big = organization.Big,
                phoneNumberId = organization.PhoneNumberId,
                wabaId = organization.WabaId,
                contacts = organization.Counts.Contacts,
                chats = organization.Counts.Chats,
                messages = organization.Counts.Messages,
                auditEntries = organization.Counts.AuditEntries,
                operators,
            });
        }
        return new
        {
            // Reloj real: el runner compara con el suyo para renovar los tokens antes de que venzan.
            issuedAtUtc = TimeProvider.System.GetUtcNow().UtcDateTime,
            webhookSecret = WhatsAppBrowserControl.AppSecret,
            clientId = LoadSessionIssuer.ClientId,
            redirectUri = RedirectUri,
            verifier = LoadSessionIssuer.Verifier,
            challenge = LoadSessionIssuer.Challenge,
            organizations,
        };
    }

    private object StartSampling()
    {
        if (_sampler is not null) throw new InvalidOperationException("The pool sampler is already running.");
        // Reloj real: el de Testing puede estar detenido y el muestreo no avanzaría.
        _sampler = new PoolSampler(superuserConnection, TimeProvider.System);
        return new { started = true };
    }

    private async Task<object> StopSamplingAsync()
    {
        var sampler = _sampler ?? throw new InvalidOperationException("The pool sampler is not running.");
        _sampler = null;
        var samples = await sampler.StopAsync();
        var pools = services.GetRequiredService<IOptions<DatabasePoolOptions>>().Value;
        return new
        {
            intervalMs = (int)SampleInterval.TotalMilliseconds,
            limits = new Dictionary<string, int>
            {
                ["app"] = pools.App,
                ["cache"] = pools.Cache,
                ["messaging"] = pools.Messaging,
                ["jobs"] = pools.Jobs,
                ["health"] = pools.Health,
            },
            samples,
        };
    }

    private static LoadVolume Volume(JsonElement command, string name)
    {
        if (!command.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("The load command is missing a volume.");
        var volume = new LoadVolume(Number(value, "contacts", 0, LoadVolume.MaxContacts), Number(value, "messages", 0, LoadVolume.MaxMessages),
            Number(value, "auditEntries", 0, LoadVolume.MaxAuditEntries));
        volume.Validate();
        return volume;
    }

    private static int Number(JsonElement command, string name, int min, int max) =>
        command.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            && number >= min && number <= max
            ? number
            : throw new InvalidOperationException("The load command has an invalid number.");

    private static string Text(JsonElement command, string name) =>
        command.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()!
            : throw new InvalidOperationException("The load command is missing a field.");

    private sealed record SeededOrganization(Guid TenantId, bool Big, string PhoneNumberId, string WabaId, LoadVolumeCounts Counts, string[] Emails)
    {
        public override string ToString() => nameof(SeededOrganization);
    }

    /// <summary>
    /// Cuenta cada medio segundo las conexiones de la base por pool (<c>Application Name</c> <c>mt-app</c>, <c>mt-cache</c>…):
    /// abiertas y ocupadas, y cuántas esperan un lock. La conexión propia se llama <c>mt-carga</c> y no se cuenta.
    /// </summary>
    private sealed class PoolSampler : IDisposable
    {
        private const string Query = """
            SELECT regexp_replace(application_name, '^(.*:|mt-)', '') AS pool,
                   count(*)::int AS open,
                   count(*) FILTER (WHERE state <> 'idle')::int AS busy,
                   count(*) FILTER (WHERE wait_event_type = 'Lock')::int AS locked
            FROM pg_stat_activity
            WHERE datname = current_database() AND application_name <> '' AND application_name <> 'mt-carga'
              AND pid <> pg_backend_pid()
            GROUP BY 1
            """;

        private readonly CancellationTokenSource _stop = new();
        private bool _disposed;
        private readonly List<object> _samples = [];
        private readonly Task _loop;

        public PoolSampler(string connectionString, TimeProvider clock) => _loop = Task.Run(() => LoopAsync(connectionString, clock));

        public async Task<IReadOnlyList<object>> StopAsync()
        {
            await _stop.CancelAsync();
            try { await _loop; }
            catch (OperationCanceledException) { }
            finally { Dispose(); }
            return _samples;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _stop.Cancel();
            _stop.Dispose();
        }

        private async Task LoopAsync(string connectionString, TimeProvider clock)
        {
            var ct = _stop.Token;
            var started = clock.GetTimestamp();
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(ct);
            while (_samples.Count < MaxSamples)
            {
                var pools = new Dictionary<string, object>();
                var locked = 0;
                await using (var command = new NpgsqlCommand(Query, connection))
                await using (var reader = await command.ExecuteReaderAsync(ct))
                {
                    while (await reader.ReadAsync(ct))
                    {
                        pools[reader.GetString(0)] = new { open = reader.GetInt32(1), busy = reader.GetInt32(2) };
                        locked += reader.GetInt32(3);
                    }
                }
                _samples.Add(new { t = Math.Round(clock.GetElapsedTime(started).TotalSeconds, 1), pools, locked });
                // Un muestreo acotado de la herramienta, no un worker del producto: por eso un Task.Delay y no Wolverine.
                await Task.Delay(SampleInterval, clock, ct);
            }
        }
    }
}
