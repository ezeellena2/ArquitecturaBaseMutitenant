using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence;

/// <summary>Asiento de Plataforma. Conserva la autorización y la tarifa originales, sin contenido ni claves.</summary>
internal sealed class PlatformClassificationOperation : IGrowsWithoutBound
{
    private PlatformClassificationOperation() { }

    public Guid OperationId { get; private set; }
    public Guid AttemptId { get; private set; }
    public Guid OrganizationId { get; private set; }
    public long Revision { get; private set; }
    public Guid ActorId { get; private set; }
    public string Channel { get; private set; } = null!;
    public string Model { get; private set; } = null!;
    public long ConnectionVersion { get; private set; }
    public long LimitsVersion { get; private set; }
    public Guid TurnId { get; private set; }
    public Guid TariffId { get; private set; }
    public Guid WindowId { get; private set; }
    public DateOnly DayUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public string Currency { get; private set; } = null!;
    public decimal DailyLimit { get; private set; }
    public decimal MonthlyLimit { get; private set; }
    public decimal Maximum { get; private set; }
    public bool Claimed { get; private set; }
    public bool Released { get; private set; }
    public string? Reference { get; private set; }
    public decimal? Charge { get; private set; }

    internal static PlatformClassificationOperation Reserve(OpenRouterUsageEntry entry, uint revision)
    {
        var binding = entry.Attempt.Binding;
        var grant = binding.Request.Classification!;
        var quote = entry.Quote;
        return new()
        {
            OperationId = entry.Attempt.OperationId,
            AttemptId = entry.Attempt.AttemptId,
            OrganizationId = grant.OrganizationId,
            Revision = revision,
            ActorId = binding.Actor.UserId,
            Channel = binding.Actor.Channel,
            Model = binding.Request.Model,
            ConnectionVersion = binding.ConnectionVersion,
            LimitsVersion = binding.LimitsVersion,
            TurnId = quote.TurnId,
            TariffId = quote.TariffId,
            WindowId = quote.WindowId,
            DayUtc = quote.DayUtc!.Value,
            ExpiresAtUtc = quote.ExpiresAtUtc,
            Currency = quote.Maximum.Currency.Value,
            DailyLimit = grant.DailyClassificationBudget!.Amount,
            MonthlyLimit = grant.MonthlyClassificationBudget!.Amount,
            Maximum = quote.Maximum.Amount,
        };
    }

    internal void Apply(OpenRouterUsageEntry entry)
    {
        Claimed = entry.Reservation.ClaimedAttemptId.HasValue;
        Released = entry.Released;
        Reference = entry.Receipt?.Reference;
        Charge = entry.Receipt?.Amount.Amount;
    }

    internal OpenRouterUsageEntry Restore()
    {
        var currency = CurrencyCode.Create(Currency).Value;
        var grant = new PlatformClassificationAuthorization(OrganizationId, OperationId, AttemptId,
            new(MonthlyLimit, currency), new(DailyLimit, currency));
        var binding = new OpenRouterUsageBinding(new(ActorId, Access.Platform, null, null, Channel),
            new(PlatformClassificationAuthorization.Purpose, Model, OpenRouterOwner.Platform, grant),
            new(null, OpenRouterOwner.Platform), PlatformOpenRouterConnection.SingletonId,
            checked((uint)ConnectionVersion), checked((uint)LimitsVersion));
        var attempt = new OpenRouterUsageAttempt(OperationId, AttemptId, binding);
        var quote = new OpenRouterUsageQuote(OperationId, binding, TurnId, TariffId, WindowId,
            new(Maximum, currency), ExpiresAtUtc, DayUtc);
        return new(attempt, quote, new(OperationId, binding, Claimed ? AttemptId : null, ExpiresAtUtc, true, true),
            Reference is null ? null : new(attempt, Reference, new(Charge!.Value, currency)), Released);
    }
}
