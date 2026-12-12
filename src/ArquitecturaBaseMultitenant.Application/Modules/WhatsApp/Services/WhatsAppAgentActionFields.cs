using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal static class WhatsAppAgentActionFields
{
    internal const string Cases = "cases";
    internal const string Faq = "faq";
    internal const string Form = "form";
    internal const string Limits = "limits";
    internal const string CustomersAllowedActions = "customersAllowedActions";
    internal const string InternalAllowedActions = "internalAllowedActions";

    internal static readonly AssistantActionField[] Profile =
    [
        Text("name", TextLimits.OrganizationName), LongText("presentation", TextLimits.LongText),
        LongText("tone", TextLimits.LongText), LongText("scope", TextLimits.LongText), LongText("boundaries", TextLimits.LongText),
        LongText("unknownResponse", TextLimits.AssistantMessage), LongText("handoffMessage", TextLimits.AssistantMessage),
    ];

    internal static readonly AssistantActionField[] Knowledge =
    [
        Text("businessName", TextLimits.OrganizationName), LongText("businessDescription", TextLimits.Description),
        Choice("locationKind"), Text("locationAddress", TextLimits.Description), Text("locationReference", TextLimits.Description),
        Text("locationArea", TextLimits.Description), LongText("products", TextLimits.LongText), LongText("policies", TextLimits.LongText),
        new()
        {
            Name = Faq, Type = AssistantActionFieldType.Items, ItemKey = "question", MaxItems = ConversationAgentContractLimits.MaxFaq,
            ItemFields = [Text("question", TextLimits.Description), LongText("answer", TextLimits.LongText)],
        },
    ];

    internal static readonly AssistantActionField[] All =
    [
        .. Profile, .. Knowledge,
        new()
        {
            Name = Cases, Type = AssistantActionFieldType.Items, ItemKey = "name", MaxItems = ConversationAgentContractLimits.MaxCases,
            ItemFields =
            [
                Text("name", TextLimits.OrganizationName), LongText("when", TextLimits.LongText), Choice("audience"), Choice("input"), Choice("action"),
                new() { Name = Form, Type = AssistantActionFieldType.Record, DependsOn = "audience" },
                LongText("text", TextLimits.AssistantMessage), new() { Name = "active", Type = AssistantActionFieldType.Boolean },
            ],
        },
        new()
        {
            Name = Limits, Type = AssistantActionFieldType.Items, ItemKey = "inbox", MaxItems = Enum.GetValues<StructuredConversationInbox>().Length,
            ItemFields =
            [
                Choice("inbox"),
                Whole("maxReplyLength", ConversationAgentContractLimits.MinReplyLength, ConversationAgentContractLimits.MaxReplyLength),
                Whole("repliesPerDay", ConversationAgentContractLimits.MinDailyCount, ConversationAgentContractLimits.MaxDailyCount),
                Whole("formOffersPerDay", ConversationAgentContractLimits.MinDailyCount, ConversationAgentContractLimits.MaxDailyCount),
                Whole("reofferDeclinedAfterDays", ConversationAgentContractLimits.MinDailyCount, ConversationAgentContractLimits.MaxReofferDays),
                Choice("reofferDeclined"),
                LongText("restrictedTopics", TextLimits.LongText), LongText("forbiddenPromises", TextLimits.LongText),
            ],
        },
        AllowedActions(CustomersAllowedActions), AllowedActions(InternalAllowedActions),
    ];

    private static AssistantActionField AllowedActions(string name) =>
        new() { Name = name, Type = AssistantActionFieldType.Choices, MaxItems = Enum.GetValues<ConversationActionKind>().Length };

    private static AssistantActionField Whole(string name, int minimum, int maximum) =>
        new() { Name = name, Type = AssistantActionFieldType.WholeNumber, Minimum = minimum, Maximum = maximum };

    private static AssistantActionField Choice(string name) => new() { Name = name, Type = AssistantActionFieldType.Choice };
    private static AssistantActionField Text(string name, int limit) => new() { Name = name, Type = AssistantActionFieldType.Text, MaxLength = limit };
    private static AssistantActionField LongText(string name, int limit) => new() { Name = name, Type = AssistantActionFieldType.LongText, MaxLength = limit };
}
