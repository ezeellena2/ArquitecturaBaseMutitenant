using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

internal sealed record AssistantChannelModel(AssistantChatBinding Binding, AssistantPriceSnapshot Price, Money Budget, uint Version, int DailyLimit,
    bool OffersAuthoring = false);
