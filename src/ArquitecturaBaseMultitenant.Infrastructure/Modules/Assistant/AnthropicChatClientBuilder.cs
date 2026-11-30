using Anthropic;
using Anthropic.Exceptions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;

/// <summary>
/// Arma el cliente del SDK de Anthropic (E9): cada cliente recibe un HttpClient propio del transporte nombrado, sobre el
/// handler que reutiliza el factory, así la clave de un pedido nunca queda en encabezados que comparta otro. El transporte
/// no suma reintentos ni loggers HTTP, el SDK tampoco reintenta, y ningún cliente se arma con una transacción abierta.
/// </summary>
internal sealed class AnthropicChatClientBuilder(IHttpClientFactory transports, IOptions<AssistantOptions> options, ApplicationDbContext context,
    TimeProvider? clock = null)
{
    internal const string TransportName = "Assistant.Anthropic";

    public IChatClient Build(string key, string model, AssistantEffort effort, int maxOutputTokens)
    {
        context.RequireNoTransaction();
        return Build(key, model, effort, maxOutputTokens, transports.CreateClient(TransportName), options.Value.ProviderTimeout, clock);
    }

    public Task<Result> ValidateDraftAsync(string key, string model, CancellationToken cancellationToken, AssistantEffort effort = AssistantEffort.Low)
    {
        context.RequireNoTransaction();
        return ValidateDraftAsync(key, model, transports.CreateClient(TransportName), cancellationToken, options.Value.ProviderTimeout, effort);
    }

    internal static async Task<Result> ValidateDraftAsync(string key, string model, HttpClient transport, CancellationToken cancellationToken,
        TimeSpan? timeout = null, AssistantEffort effort = AssistantEffort.Low)
    {
        try
        {
            using var client = Build(key, model, effort, AssistantTechnicalLimits.TitleMaxOutputTokens, transport, timeout);
            await client.GetResponseAsync([new ChatMessage(ChatRole.User, "Reply OK.")], cancellationToken: cancellationToken);
            return Result.Success();
        }
        catch (HttpRequestException error) { return ClassifyValidationFailure(AssistantProviderFailureClassifier.Classify(error)); }
        catch (AnthropicApiException error) { return ClassifyValidationFailure(AssistantProviderFailureClassifier.FromStatus(error.StatusCode)); }
        catch (AnthropicException) { return AssistantErrors.ProviderUnavailable; }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { return AssistantErrors.ProviderUnavailable; }
    }

    private static Result ClassifyValidationFailure(string providerFailureCode) => providerFailureCode switch
    {
        AssistantErrors.ProviderCredentialRejectedCode => AssistantErrors.SettingsKeyRejected,
        AssistantErrors.ProviderModelRejectedCode => AssistantErrors.ProviderModelRejected,
        _ => AssistantErrors.ProviderUnavailable,
    };

    internal static IChatClient Build(string key, string model, AssistantEffort effort, int maxOutputTokens, HttpClient transport,
        TimeSpan? timeout = null, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(transport);
        var client = new AnthropicClient { ApiKey = key, MaxRetries = 0, Timeout = timeout ?? new AssistantOptions().ProviderTimeout, HttpClient = transport };
        return new AssistantChatClient(client.AsIChatClient(model, maxOutputTokens, AnthropicThinkingMode.Adaptive), client, transport, model, effort, maxOutputTokens, clock);
    }
}
