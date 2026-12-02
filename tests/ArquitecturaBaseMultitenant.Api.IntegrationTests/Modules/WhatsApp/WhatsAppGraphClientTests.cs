using System.Net;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Pruebas unitarias de <see cref="WhatsAppGraphClient"/> sobre <see cref="WhatsAppMetaGraphClient"/> y
/// <see cref="WhatsAppMetaJson"/>: flujo completo de alta embebida, coexistencia, canje vencido (código 100),
/// verificación de medio de pago y fallas de red, timeout y JSON inválido.
/// </summary>
public sealed class WhatsAppGraphClientTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task StartSignupAsync_fails_with_configuration_when_app_credentials_are_missing()
    {
        var calls = 0;
        using var handler = new StubHandler((_, _) => { calls++; return Task.FromResult(JsonResponse(HttpStatusCode.OK, "{}")); });
        var client = CreateClient(handler, appId: "", appSecret: "");

        var result = await SignupAsync(client, new WhatsAppSignupInput("code-1", "phone-1", "waba-1", false));

        Assert.True(result.IsFailure);
        Assert.Equal("configuration", result.Error.Metadata?["metaCode"]);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task StartSignupAsync_maps_code_100_on_exchange_to_NumberSignupExpired()
    {
        using var handler = new StubHandler((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.BadRequest,
            """{"error":{"code":100,"message":"code expired"}}""")));
        var client = CreateClient(handler);

        var result = await SignupAsync(client, new WhatsAppSignupInput("expired", "phone-1", "waba-1", false));

        Assert.True(result.IsFailure);
        Assert.Equal(WhatsAppErrors.NumberSignupExpired.Code, result.Error.Code);
    }

    [Fact]
    public async Task StartSignupAsync_completes_standard_flow_resolving_the_only_phone_and_registering_pin()
    {
        var requests = new List<(HttpMethod Method, string PathAndQuery, string? Auth)>();
        using var handler = new StubHandler((request, _) =>
        {
            var path = request.RequestUri!.PathAndQuery;
            requests.Add((request.Method, path, request.Headers.Authorization?.ToString()));
            if (path.Contains("/oauth/access_token", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"access_token":"meta-token-1"}"""));
            if (path.EndsWith("/subscribed_apps", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"success":true}"""));
            if (path.Contains("/phone_numbers?", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"data":[{"id":"phone-resolved"}]}"""));
            if (path.EndsWith("/register", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"success":true}"""));
            if (path.Contains("fields=display_phone_number", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"display_phone_number":"+54 9 11 5555-1234","verified_name":"Acme"}"""));
            if (path.Contains("fields=primary_funding_id", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"primary_funding_id":"fund-1"}"""));
            return Task.FromResult(JsonResponse(HttpStatusCode.NotFound, "{}"));
        });

        var result = await SignupAsync(CreateClient(handler), new WhatsAppSignupInput("auth-code", null, "waba-1", Coexistence: false));

        Assert.True(result.IsSuccess);
        Assert.Equal("phone-resolved", result.Value.PhoneNumberId);
        Assert.Equal("meta-token-1", result.Value.Token);
        Assert.NotNull(result.Value.Pin);
        Assert.Equal(6, result.Value.Pin.Length);
        Assert.True(result.Value.Pin.All(char.IsAsciiDigit));
        Assert.Equal("+5491155551234", result.Value.DisplayNumber.Value);
        Assert.Equal("Acme", result.Value.VerifiedName);
        Assert.True(result.Value.HasPayment);
        Assert.Null(requests[0].Auth);
        Assert.All(requests.Skip(1), req => Assert.Equal("Bearer meta-token-1", req.Auth));
    }

    [Fact]
    public async Task StartSignupAsync_registers_a_reconnected_number_with_its_stored_pin_and_SubscribeAsync_posts_again()
    {
        string? registered = null;
        var subscriptions = new List<(HttpMethod Method, string Path)>();
        using var handler = new StubHandler(async (request, ct) =>
        {
            var path = request.RequestUri!.PathAndQuery;
            if (path.Contains("/oauth/access_token", StringComparison.Ordinal))
                return JsonResponse(HttpStatusCode.OK, """{"access_token":"tok"}""");
            if (path.EndsWith("/subscribed_apps", StringComparison.Ordinal))
            {
                subscriptions.Add((request.Method, path));
                return JsonResponse(HttpStatusCode.OK, """{"success":true}""");
            }
            if (path.EndsWith("/register", StringComparison.Ordinal))
            {
                registered = await request.Content!.ReadAsStringAsync(ct);
                return JsonResponse(HttpStatusCode.OK, """{"success":true}""");
            }
            if (path.Contains("fields=display_phone_number", StringComparison.Ordinal))
                return JsonResponse(HttpStatusCode.OK, """{"display_phone_number":"5491155551234"}""");
            if (path.Contains("fields=primary_funding_id", StringComparison.Ordinal))
                return JsonResponse(HttpStatusCode.OK, """{"primary_funding_id":"fund-1"}""");
            return JsonResponse(HttpStatusCode.NotFound, "{}");
        });
        var client = CreateClient(handler);

        var result = await SignupAsync(client, new WhatsAppSignupInput("code", "phone-1", "waba-1", Coexistence: false, Pin: "246810"));
        var again = await client.SubscribeAsync("waba-1", "tok", Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal("246810", result.Value.Pin);
        Assert.Contains("\"pin\":\"246810\"", registered, StringComparison.Ordinal);
        Assert.True(again.IsSuccess);
        Assert.Equal([(HttpMethod.Post, "/v23.0/waba-1/subscribed_apps"), (HttpMethod.Post, "/v23.0/waba-1/subscribed_apps")], subscriptions.ToArray());
    }

    [Fact]
    public async Task StartSignupAsync_in_coexistence_skips_register_and_returns_null_pin()
    {
        var paths = new List<string>();
        using var handler = new StubHandler((request, _) =>
        {
            var path = request.RequestUri!.PathAndQuery;
            paths.Add(path);
            if (path.Contains("/oauth/access_token", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"access_token":"tok"}"""));
            if (path.EndsWith("/subscribed_apps", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"success":true}"""));
            if (path.Contains("fields=display_phone_number", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"display_phone_number":"5491155551234"}"""));
            if (path.Contains("fields=primary_funding_id", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{}"""));
            return Task.FromResult(JsonResponse(HttpStatusCode.NotFound, "{}"));
        });

        var result = await SignupAsync(CreateClient(handler), new WhatsAppSignupInput("code", "phone-1", "waba-1", Coexistence: true));

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value.Pin);
        Assert.False(result.Value.HasPayment);
        Assert.DoesNotContain(paths, path => path.EndsWith("/register", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, """{"primary_funding_id":"fund-9"}""", true, null)]
    [InlineData(HttpStatusCode.OK, """{"timezone_id":"1"}""", false, null)]
    [InlineData(HttpStatusCode.Unauthorized, """{"error":{"code":190,"message":"secret"}}""", false, "190")]
    [InlineData(HttpStatusCode.BadGateway, "invalid-json", false, "invalid_response")]
    [InlineData(HttpStatusCode.Unauthorized, "", false, "401")]
    [InlineData(HttpStatusCode.Unauthorized, "<html>Unauthorized</html>", false, "401")]
    public async Task HasPaymentAsync_reads_funding_id_and_maps_meta_errors(HttpStatusCode status, string body, bool expected, string? errorCode)
    {
        using var handler = new StubHandler((_, _) => Task.FromResult(JsonResponse(status, body)));

        var result = await CreateClient(handler).HasPaymentAsync("waba-1", "tok", Ct);

        if (errorCode is null)
        {
            Assert.True(result.IsSuccess);
            Assert.Equal(expected, result.Value);
        }
        else
        {
            Assert.True(result.IsFailure);
            Assert.Equal(errorCode, result.Error.Metadata?["metaCode"]);
        }
    }

    [Fact]
    public async Task HasPaymentAsync_maps_network_and_timeout_errors()
    {
        using (var network = new StubHandler((_, _) => throw new HttpRequestException("offline")))
        {
            var result = await CreateClient(network).HasPaymentAsync("waba-1", "tok", Ct);
            Assert.True(result.IsFailure);
            Assert.Equal("network", result.Error.Metadata?["metaCode"]);
        }

        using (var timeout = new StubHandler((_, _) => throw new TaskCanceledException("timeout")))
        {
            var result = await CreateClient(timeout).HasPaymentAsync("waba-1", "tok", Ct);
            Assert.True(result.IsFailure);
            Assert.Equal("timeout", result.Error.Metadata?["metaCode"]);
        }
    }

    /// <summary>
    /// KAN-16: el cliente del alta, como lo registra el módulo, no pasa por la resiliencia común de la app (10 s por intento y
    /// un circuito para todas las organizaciones): una respuesta de Meta de 12 s llega bien, en un solo pedido.
    /// </summary>
    [Fact]
    public async Task Registered_client_skips_the_common_resilience_and_waits_a_twelve_second_response()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        using var handler = new StubHandler(async (_, token) =>
        {
            calls++;
            var waiting = Task.Delay(TimeSpan.FromSeconds(12), clock, token);
            entered.TrySetResult();
            await waiting;
            return JsonResponse(HttpStatusCode.OK, """{"primary_funding_id":"fund-1"}""");
        });
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(clock);
        services.AddLogging();
        services.ConfigureHttpClientDefaults(builder => builder.AddStandardResilienceHandler());
        services.AddWhatsAppModule(new ConfigurationBuilder().Build());
        services.AddHttpClient<IWhatsAppGraphClient, WhatsAppGraphClient>().ConfigurePrimaryHttpMessageHandler(() => handler);
        await using var provider = services.BuildServiceProvider();

        var payment = provider.GetRequiredService<IWhatsAppGraphClient>().HasPaymentAsync("waba-1", "tok", Ct);
        await entered.Task.WaitAsync(Ct);
        clock.Advance(TimeSpan.FromSeconds(12));
        var result = await payment;

        Assert.True(result.IsSuccess);
        Assert.Equal((true, 1), (result.Value, calls));
    }

    [Fact]
    public async Task UnsubscribeAsync_deletes_subscribed_apps_and_maps_meta_and_network_errors()
    {
        HttpMethod? method = null;
        string? path = null;
        string? auth = null;
        using (var ok = new StubHandler((request, _) =>
        {
            method = request.Method;
            path = request.RequestUri!.PathAndQuery;
            auth = request.Headers.Authorization?.ToString();
            return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"success":true}"""));
        }))
        {
            var result = await CreateClient(ok).UnsubscribeAsync("waba-99", "meta-token-99", Ct);
            Assert.True(result.IsSuccess);
            Assert.Equal((HttpMethod.Delete, "/v23.0/waba-99/subscribed_apps", "Bearer meta-token-99"), (method, path, auth));
        }

        using (var rejected = new StubHandler((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.BadRequest,
            """{"error":{"code":190,"message":"token secret"}}"""))))
        {
            var result = await CreateClient(rejected).UnsubscribeAsync("waba-99", "meta-token-99", Ct);
            Assert.True(result.IsFailure);
            Assert.Equal("190", result.Error.Metadata?["metaCode"]);
        }

        using (var offline = new StubHandler((_, _) => throw new HttpRequestException("offline")))
        {
            var result = await CreateClient(offline).UnsubscribeAsync("waba-99", "meta-token-99", Ct);
            Assert.True(result.IsFailure);
            Assert.Equal("network", result.Error.Metadata?["metaCode"]);
        }
    }

    [Fact]
    public async Task Coexistence_with_multiple_numbers_returns_sealed_selection_without_subscribing_and_completes_step_two()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
        var protection = DataProtectionProvider.Create("graph-multi-number-tests");
        var calls = new List<string>();
        using var handler = new StubHandler((request, _) =>
        {
            var path = request.RequestUri!.PathAndQuery;
            calls.Add($"{request.Method} {path}");
            if (path.Contains("/oauth/access_token", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"access_token":"multi-tok"}"""));
            if (path.Contains("/phone_numbers?", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK,
                    """{"data":[{"id":"pn-a","display_phone_number":"+54 9 11 4000-0001","verified_name":"Uno","quality_rating":"GREEN"},{"id":"pn-b","display_phone_number":"+54 9 11 4000-0002","verified_name":"Dos","quality_rating":"YELLOW"}]}"""));
            if (path.Contains("/waba-multi?fields=primary_funding_id", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"primary_funding_id":"fund-1","name":"Mi Empresa WABA"}"""));
            if (path.EndsWith("/subscribed_apps", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"success":true}"""));
            if (path.Contains("/pn-b?fields=display_phone_number", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"display_phone_number":"+54 9 11 4000-0002","verified_name":"Dos","quality_rating":"YELLOW"}"""));
            return Task.FromResult(JsonResponse(HttpStatusCode.NotFound, "{}"));
        });
        var client = CreateClient(handler, protection, clock);
        var userId = Guid.CreateVersion7();
        var orgId = Guid.CreateVersion7();

        var step1 = await client.StartSignupAsync(
            new WhatsAppSignupInput("code-multi", null, "waba-multi", Coexistence: true, IsPlatform: false, UserId: userId, OrganizationId: orgId),
            (_, _) => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>(["pn-a"], StringComparer.Ordinal)), Ct);

        Assert.True(step1.IsSuccess);
        Assert.Null(step1.Value.Connected);
        Assert.NotNull(step1.Value.Selection);
        Assert.Equal("Mi Empresa WABA", step1.Value.Selection.WabaName);
        Assert.Equal(2, step1.Value.Selection.Candidates.Count);
        Assert.True(step1.Value.Selection.Candidates[0].AlreadyConnected);
        Assert.False(step1.Value.Selection.Candidates[1].AlreadyConnected);
        Assert.DoesNotContain(calls, call => call.Contains("/subscribed_apps", StringComparison.Ordinal) || call.Contains("/register", StringComparison.Ordinal));

        // Manipular o cambiar de usuario, de organización o a Plataforma, sumar un número a reconectar que el paso 1 no selló o
        // elegir un teléfono fuera de lista da 400 NumberSelectionInvalid, sin suscribir.
        var token = step1.Value.Selection.SelectionToken;
        var wrongUser = await client.FinishSelectionAsync(new(token, "pn-b", false, Guid.CreateVersion7(), orgId, null), Ct);
        Assert.Equal(WhatsAppErrors.NumberSelectionInvalidCode, wrongUser.Error.Code);
        var otherOrganization = await client.FinishSelectionAsync(new(token, "pn-b", false, userId, Guid.CreateVersion7(), null), Ct);
        Assert.Equal(WhatsAppErrors.NumberSelectionInvalidCode, otherOrganization.Error.Code);
        var asPlatform = await client.FinishSelectionAsync(new(token, "pn-b", true, userId, null, null), Ct);
        Assert.Equal(WhatsAppErrors.NumberSelectionInvalidCode, asPlatform.Error.Code);
        var unsealed = await client.FinishSelectionAsync(new(token, "pn-b", false, userId, orgId, Guid.CreateVersion7()), Ct);
        Assert.Equal(WhatsAppErrors.NumberSelectionInvalidCode, unsealed.Error.Code);
        var unlisted = await client.FinishSelectionAsync(new(token, "pn-c", false, userId, orgId, null), Ct);
        Assert.Equal(WhatsAppErrors.NumberSelectionInvalidCode, unlisted.Error.Code);
        Assert.DoesNotContain(calls, call => call.Contains("/subscribed_apps", StringComparison.Ordinal));

        // Válido conecta el elegido y suscribe sin llamar a /register.
        var step2 = await client.FinishSelectionAsync(new(token, "pn-b", false, userId, orgId, null), Ct);
        Assert.True(step2.IsSuccess);
        Assert.Equal(("pn-b", WhatsAppQualityRating.Yellow, "waba-multi", (Guid?)null),
            (step2.Value.Connected.PhoneNumberId, step2.Value.Connected.QualityRating, step2.Value.Connected.WabaId, step2.Value.ExpectedChannelId));
        Assert.Contains(calls, call => call.Contains("POST /v23.0/waba-multi/subscribed_apps", StringComparison.Ordinal));
        Assert.DoesNotContain(calls, call => call.Contains("/register", StringComparison.Ordinal));

        // Vencido tras 10 minutos da 409 NumberSelectionExpired.
        clock.Advance(TimeSpan.FromMinutes(11));
        var expired = await client.FinishSelectionAsync(new(token, "pn-b", false, userId, orgId, null), Ct);
        Assert.Equal(WhatsAppErrors.NumberSelectionExpiredCode, expired.Error.Code);
    }

    [Fact]
    public async Task Reconnecting_by_selection_uses_the_number_sealed_in_step_one_even_when_step_two_omits_it()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
        using var handler = new StubHandler((request, _) =>
        {
            var path = request.RequestUri!.PathAndQuery;
            if (path.Contains("/oauth/access_token", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"access_token":"multi-tok"}"""));
            if (path.Contains("/phone_numbers?", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK,
                    """{"data":[{"id":"pn-a","display_phone_number":"+54 9 11 4000-0001"},{"id":"pn-b","display_phone_number":"+54 9 11 4000-0002"}]}"""));
            if (path.Contains("/waba-multi?fields=primary_funding_id", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"primary_funding_id":"fund-1","name":"Mi Empresa WABA"}"""));
            if (path.EndsWith("/subscribed_apps", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"success":true}"""));
            if (path.Contains("/pn-a?fields=display_phone_number", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"display_phone_number":"+54 9 11 4000-0001"}"""));
            return Task.FromResult(JsonResponse(HttpStatusCode.NotFound, "{}"));
        });
        var client = CreateClient(handler, DataProtectionProvider.Create("graph-sealed-reconnect-tests"), clock);
        var (userId, orgId, channelId) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());

        var step1 = await client.StartSignupAsync(new WhatsAppSignupInput("code-rec", null, "waba-multi", Coexistence: true,
                UserId: userId, OrganizationId: orgId, ExpectedChannelId: channelId, ExpectedPhoneNumberId: "pn-a",
                ExpectedDisplayNumber: "+5491140000001"),
            (_, _) => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>(["pn-a"], StringComparer.Ordinal)), Ct);
        var token = step1.Value.Selection!.SelectionToken;

        // Otro número que el sellado es un cambio de número aunque el pedido no mande el canal; otro canal invalida la selección.
        var mismatch = await client.FinishSelectionAsync(new(token, "pn-b", false, userId, orgId, null), Ct);
        Assert.Equal(WhatsAppErrors.NumberReconnectMismatchCode, mismatch.Error.Code);
        Assert.Equal(("+5491140000002", "+5491140000001"), (mismatch.Error.Metadata?["selectedNumber"], mismatch.Error.Metadata?["expectedNumber"]));
        var otherChannel = await client.FinishSelectionAsync(new(token, "pn-a", false, userId, orgId, Guid.CreateVersion7()), Ct);
        Assert.Equal(WhatsAppErrors.NumberSelectionInvalidCode, otherChannel.Error.Code);

        var reconnected = await client.FinishSelectionAsync(new(token, "pn-a", false, userId, orgId, null), Ct);
        Assert.True(reconnected.IsSuccess);
        Assert.Equal(("pn-a", (Guid?)channelId), (reconnected.Value.Connected.PhoneNumberId, reconnected.Value.ExpectedChannelId));
    }

    [Fact]
    public async Task Reconnect_mismatch_runs_before_subscribe_two_step_133005_maps_to_conflict_and_check_handles_401_and_quality()
    {
        var calls = new List<string>();
        using var mismatchHandler = new StubHandler((request, _) =>
        {
            var path = request.RequestUri!.PathAndQuery;
            calls.Add(path);
            if (path.Contains("/oauth/access_token", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"access_token":"tok"}"""));
            if (path.Contains("/pn-wrong?fields=display_phone_number", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"display_phone_number":"+54 9 11 5555-2222"}"""));
            return Task.FromResult(JsonResponse(HttpStatusCode.NotFound, "{}"));
        });
        var mismatch = await CreateClient(mismatchHandler).StartSignupAsync(
            new WhatsAppSignupInput("c", "pn-wrong", "waba-1", false, ExpectedChannelId: Guid.CreateVersion7(),
                ExpectedPhoneNumberId: "pn-expected", ExpectedDisplayNumber: "+5491155551111"),
            (_, _) => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>()), Ct);
        Assert.Equal(WhatsAppErrors.NumberReconnectMismatchCode, mismatch.Error.Code);
        Assert.Equal("+5491155552222", mismatch.Error.Metadata?["selectedNumber"]);
        Assert.Equal("+5491155551111", mismatch.Error.Metadata?["expectedNumber"]);
        Assert.DoesNotContain(calls, path => path.Contains("/subscribed_apps", StringComparison.Ordinal));

        using var pinHandler = new StubHandler((request, _) =>
        {
            var path = request.RequestUri!.PathAndQuery;
            if (path.Contains("/oauth/access_token", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"access_token":"tok"}"""));
            if (path.EndsWith("/subscribed_apps", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"success":true}"""));
            if (path.EndsWith("/register", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.BadRequest, """{"error":{"code":133005,"message":"pin mismatch"}}"""));
            if (path.Contains("/pn-pin?fields=display_phone_number", StringComparison.Ordinal))
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"display_phone_number":"+54 9 11 5555-3333"}"""));
            return Task.FromResult(JsonResponse(HttpStatusCode.NotFound, "{}"));
        });
        var pinResult = await SignupAsync(CreateClient(pinHandler), new WhatsAppSignupInput("c", "pn-pin", "waba-1", false));
        Assert.Equal(WhatsAppErrors.NumberTwoStepVerificationCode, pinResult.Error.Code);
        Assert.Equal(("133005", "+5491155553333"), (pinResult.Error.Metadata?["metaCode"], pinResult.Error.Metadata?["displayNumber"]));

        using var check401 = new StubHandler((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.Unauthorized, "{}")));
        var unauthorized = await CreateClient(check401).CheckChannelAsync("waba-1", "pn-1", "tok", Ct);
        Assert.Equal("401", unauthorized.Error.Metadata?["metaCode"]);

        using var checkOk = new StubHandler((request, _) =>
            request.RequestUri!.PathAndQuery.Contains("fields=primary_funding_id", StringComparison.Ordinal)
                ? Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"primary_funding_id":"f1"}"""))
                : Task.FromResult(JsonResponse(HttpStatusCode.OK, """{"display_phone_number":"+54 9 11 5555-3333","quality_rating":"RED"}""")));
        var ok = await CreateClient(checkOk).CheckChannelAsync("waba-1", "pn-1", "tok", Ct);
        Assert.True(ok.IsSuccess);
        Assert.Equal((true, WhatsAppQualityRating.Red), (ok.Value.HasPayment, ok.Value.QualityRating));
    }

    /// <summary>El paso 1 con un número ya resuelto: conecta sin selección.</summary>
    private static async Task<Result<WhatsAppSignupResult>> SignupAsync(WhatsAppGraphClient client, WhatsAppSignupInput input)
    {
        var started = await client.StartSignupAsync(input, (_, _) => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>()), Ct);
        return started.IsSuccess ? started.Value.Connected! : started.Error;
    }

    private static WhatsAppGraphClient CreateClient(HttpMessageHandler handler, IDataProtectionProvider? dataProtection = null,
        TimeProvider? clock = null, string appId = "app-1", string appSecret = "secret-1")
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://graph.facebook.com/") };
        return new WhatsAppGraphClient(http, Options.Create(new WhatsAppOptions
        {
            GraphApiVersion = "v23.0",
            AppId = appId,
            AppSecret = appSecret,
        }), dataProtection, clock);
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            respond(request, cancellationToken);
    }
}
