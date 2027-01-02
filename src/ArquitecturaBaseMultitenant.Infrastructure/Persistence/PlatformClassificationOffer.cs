using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence;

/// <summary>Condiciones originales de Plataforma, previas a la reserva. Sin contenido del pedido ni opciones de Jira.</summary>
internal sealed class PlatformClassificationOffer : IGrowsWithoutBound
{
    internal const int MaxGenerationLength = 128;

    private PlatformClassificationOffer() { }

    public Guid OperationId { get; private set; }
    public Guid OrganizationId { get; private set; }
    public int Revision { get; private set; }
    public Guid AttemptId { get; private set; }
    public Guid OperatorId { get; private set; }
    public string SourceChannel { get; private set; } = null!;
    public long CredentialVersion { get; private set; }
    public long SettingsVersion { get; private set; }
    public string Currency { get; private set; } = null!;
    public decimal Daily { get; private set; }
    public decimal Monthly { get; private set; }
    public Guid TariffId { get; private set; }
    public string Model { get; private set; } = null!;
    public string Provider { get; private set; } = null!;
    public int MaxTokens { get; private set; }
    public decimal Ceiling { get; private set; }
    public DateTime FromUtc { get; private set; }
    public DateTime UntilUtc { get; private set; }
    public Guid TurnId { get; private set; }
    public Guid WindowId { get; private set; }
    public DateOnly DayUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public bool Authorized { get; private set; }
    public bool CanReconcile { get; private set; }
    /// <summary>Referencia del proveedor que se conoce al recibir la respuesta. Por sí sola no acredita un cargo.</summary>
    public string? GenerationId { get; private set; }
    public string? Reference { get; private set; }
    public decimal? Confirmed { get; private set; }

    internal static PlatformClassificationOffer From(PlatformClassificationOfferRow row)
    {
        var tariff = row.Tariff;
        var quote = tariff.Quote;
        var binding = quote.Binding;
        if (binding.Request.Classification is not { DailyClassificationBudget: { } day, MonthlyClassificationBudget: { } month } grant
            || tariff.ClassificationRoute is not { MaxTokens: > 0 } route || row.Revision <= 0 || !tariff.Authorized
            || grant.AuthorizationId != tariff.AttemptId || quote.OperationId != grant.RequestId || quote.DayUtc is null
            || !day.Currency.Equals(month.Currency) || !day.Currency.Equals(quote.Maximum.Currency)
            || !Exact(day) || !Exact(month) || !Exact(quote.Maximum)
            || string.IsNullOrWhiteSpace(route.Model) || string.IsNullOrWhiteSpace(route.Provider))
            throw new ArgumentException("Invalid classification authorization.", nameof(row));

        var source = new PlatformClassificationOffer
        {
            OperationId = quote.OperationId,
            OrganizationId = grant.OrganizationId,
            Revision = row.Revision,
            AttemptId = tariff.AttemptId,
            OperatorId = binding.Actor.UserId,
            SourceChannel = binding.Actor.Channel,
            CredentialVersion = binding.ConnectionVersion,
            SettingsVersion = binding.LimitsVersion,
            Currency = day.Currency.Value,
            Daily = day.Amount,
            Monthly = month.Amount,
            TariffId = quote.TariffId,
            Model = route.Model,
            Provider = route.Provider,
            MaxTokens = route.MaxTokens,
            Ceiling = quote.Maximum.Amount,
            FromUtc = tariff.FromUtc,
            UntilUtc = tariff.UntilUtc,
            TurnId = quote.TurnId,
            WindowId = quote.WindowId,
            DayUtc = quote.DayUtc.Value,
            ExpiresAtUtc = quote.ExpiresAtUtc,
            Authorized = true,
            CanReconcile = row.CanReconcile,
        };
        // La proyección solo representa una autorización completa de Plataforma. No completar campos ausentes.
        if (source.Read() != row)
            throw new ArgumentException("Incomplete or mismatched platform grant.", nameof(row));
        return source;
    }

    private static bool Exact(Money money) =>
        money.Amount is > 0 and < 1_000_000_000_000m && money.Round(12).Equals(money);

    internal PlatformClassificationOfferRow Read()
    {
        var currency = CurrencyCode.Create(Currency).Value;
        var grant = new PlatformClassificationAuthorization(OrganizationId, OperationId, AttemptId, new(Monthly, currency), new(Daily, currency));
        var request = new OpenRouterUsageRequest(PlatformClassificationAuthorization.Purpose, Model, OpenRouterOwner.Platform, grant);
        var actor = new OpenRouterUsageActor(OperatorId, Access.Platform, null, null, SourceChannel);
        var connection = new OpenRouterUsageConnection(PlatformOpenRouterConnection.SingletonId, null, checked((uint)CredentialVersion), Authorized);
        var limits = new OpenRouterUsageLimits(new(null, OpenRouterOwner.Platform), OperatorId, checked((uint)SettingsVersion), Authorized, Authorized);
        var binding = new OpenRouterUsageBinding(actor, request, limits.Account, connection.Id, connection.Version, limits.Version);
        var price = new OpenRouterUsageQuote(OperationId, binding, TurnId, TariffId, WindowId, new(Ceiling, currency), ExpiresAtUtc, DayUtc);
        return new(Revision, new(actor, request, Authorized, Authorized, Authorized, connection, limits),
            new(AttemptId, price, FromUtc, UntilUtc, Authorized) { ClassificationRoute = new(Model, Provider, MaxTokens) }, CanReconcile);
    }

    internal void Revoke() => Authorized = false;

    internal bool TryTrackGeneration(string generationId)
    {
        if (string.IsNullOrWhiteSpace(generationId) || generationId.Length > MaxGenerationLength
            || GenerationId is not null && GenerationId != generationId) return false;
        GenerationId = generationId;
        return true;
    }

    internal void Confirm(OpenRouterReceiptReading receipt)
    {
        var price = Read().Tariff.Quote;
        if (!CanReconcile || !receipt.Authorized || !receipt.Final || receipt.Quote != price
            || receipt.Receipt.Attempt != new OpenRouterUsageAttempt(OperationId, AttemptId, price.Binding)
            || !receipt.Receipt.Amount.Currency.Equals(price.Maximum.Currency) || receipt.Receipt.Amount.Amount < 0
            || receipt.Receipt.Amount.Round(12).Amount != receipt.Receipt.Amount.Amount
            || string.IsNullOrWhiteSpace(receipt.Receipt.Reference)
            || Reference is not null && (Reference != receipt.Receipt.Reference || Confirmed != receipt.Receipt.Amount.Amount))
            throw new ArgumentException("Receipt does not match the original quote.", nameof(receipt));
        Reference = receipt.Receipt.Reference;
        Confirmed = receipt.Receipt.Amount.Amount;
    }
}
