using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Recorrido;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging.Email;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using MimeKit;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Carga;

/// <summary>
/// Ingresa como empresa por la puerta real, igual que la pantalla: pide el código, lo lee del pickup, lo verifica, autoriza con
/// PKCE y canjea el código por el token. La prueba de carga (E18, KAN-728) lo usa para cada operador; el cliente que recibe
/// conserva la cookie de la sesión, que el escenario de ingreso reutiliza para medir la autorización.
/// </summary>
public static class LoadSessionIssuer
{
    /// <summary>El verificador PKCE de la prueba; su desafío es <see cref="Challenge"/>.</summary>
    public const string Verifier = "carga-k6-verificador-pkce-0123456789-abcdefghijklmnopqrstuvwxyz";
    public const string ClientId = "web";

    public static string Challenge { get; } = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier)));

    /// <summary>La ruta de autorización de empresa de esa organización, para ese retorno.</summary>
    public static string AuthorizePath(Guid tenantId, string redirectUri) =>
        "/connect/authorize?client_id=" + ClientId + "&response_type=code&redirect_uri=" + Uri.EscapeDataString(redirectUri)
        + "&scope=openid%20profile%20email%20api&code_challenge=" + Challenge + "&code_challenge_method=S256&access=business&tenant="
        + tenantId.ToString("D");

    /// <summary>Devuelve el token de acceso de empresa. Un paso que no responde lo esperado corta con su estado, sin cuerpo.</summary>
    public static async Task<string> SignInAsync(HttpClient client, IServiceProvider services, string email, Guid tenantId,
        string redirectUri, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(client);
        using (var requested = await PostAsync(client, "/api/auth/login-code", new { email }, ct))
            Expect(requested, HttpStatusCode.Accepted, "login-code");
        var code = await ReadCodeAsync(services, email, ct);
        var authorize = AuthorizePath(tenantId, redirectUri);
        using (var verified = await PostAsync(client, "/api/auth/login-code/verify", new { email, code, returnUrl = authorize }, ct))
            Expect(verified, HttpStatusCode.OK, "login-code/verify");
        using var authorized = await client.GetAsync(authorize, ct);
        Expect(authorized, HttpStatusCode.Redirect, "authorize");
        var authorizationCode = QueryHelpers.ParseQuery(authorized.Headers.Location?.Query)["code"].ToString();
        if (authorizationCode.Length == 0) throw new InvalidOperationException("The load authorization returned no code.");
        using var exchanged = await client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = authorizationCode,
            ["client_id"] = ClientId,
            ["redirect_uri"] = redirectUri,
            ["code_verifier"] = Verifier,
        }), ct);
        Expect(exchanged, HttpStatusCode.OK, "token");
        using var tokens = await exchanged.Content.ReadFromJsonAsync<JsonDocument>(ct);
        return tokens?.RootElement.GetProperty("access_token").GetString()
            ?? throw new InvalidOperationException("The load token response has no access token.");
    }

    /// <summary>
    /// El código del correo de esa persona, despachando solo correos (RecorridoEmailPump): con la cola de WhatsApp llena por
    /// el escenario de webhooks, el despacho de todos los canales de PickupCodeReader no llegaría a tiempo al correo.
    /// </summary>
    private static async Task<string> ReadCodeAsync(IServiceProvider services, string email, CancellationToken ct)
    {
        var directory = services.GetRequiredService<IOptions<EmailOptions>>().Value.PickupDirectory;
        if (!Path.IsPathFullyQualified(directory))
            directory = Path.Combine(services.GetRequiredService<IHostEnvironment>().ContentRootPath, directory);
        var started = TimeProvider.System.GetTimestamp();
        while (TimeProvider.System.GetElapsedTime(started) < TimeSpan.FromMinutes(2))
        {
            var dispatched = await RecorridoEmailPump.ProcessOnceAsync(services, ct);
            foreach (var path in Directory.Exists(directory) ? Directory.GetFiles(directory, "*.eml") : [])
            {
                string? code = null;
                await using (var stream = File.OpenRead(path))
                {
                    using var message = await MimeMessage.LoadAsync(stream, ct);
                    if (!message.To.Mailboxes.Any(mailbox => string.Equals(mailbox.Address, email, StringComparison.OrdinalIgnoreCase))) continue;
                    // Las plantillas ponen el código en una línea propia, como lo lee PickupCodeReader.
                    var match = Regex.Match(message.TextBody ?? string.Empty, @"(?m)^(?<code>\d{6})\r?$", RegexOptions.None,
                        TimeSpan.FromSeconds(1));
                    if (match.Success) code = match.Groups["code"].Value;
                }
                if (code is null) continue;
                File.Delete(path);
                return code;
            }
            if (dispatched == 0) await Task.Delay(100, ct);
        }
        throw new InvalidOperationException("The load sign-in code did not reach the pickup directory.");
    }

    private static async Task<HttpResponseMessage> PostAsync<T>(HttpClient client, string path, T body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        return await client.SendAsync(request, ct);
    }

    // El cuerpo puede traer el correo o el código: solo viaja el paso y el estado.
    private static void Expect(HttpResponseMessage response, HttpStatusCode expected, string step)
    {
        if (response.StatusCode != expected)
            throw new InvalidOperationException($"The load sign-in step {step} answered {(int)response.StatusCode}.");
    }
}
