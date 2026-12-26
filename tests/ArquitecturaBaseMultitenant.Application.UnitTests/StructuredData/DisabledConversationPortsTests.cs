using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Help;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Speech;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Help;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.StructuredData;

public sealed class DisabledConversationPortsTests
{
    [Fact]
    public async Task Required_ports_report_unavailability_and_optional_topics_can_be_ignored_without_modules()
    {
        using var provider = new ServiceCollection().AddStructuredData().AddConversationPorts().BuildServiceProvider();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        var ct = TestContext.Current.CancellationToken;
        var recipient = StructuredRecipient.Member(Guid.NewGuid());
        var turn = new ConversationTurn(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), recipient,
            StructuredConversationInbox.Internal, [], [], [], []);
        var inbox = new ConversationAgentInboxLimits(400, 20, 2, null);
        var config = new ConversationAgentConfig(null, [], new(inbox, inbox), 0, null, null);
        var test = new ConversationAgentTest(["Hola"], StructuredConversationInbox.Internal);
        var request = new StructuredRuleRequest("Proponer una regla", []);
        var agent = services.GetRequiredService<IConversationAgent>();
        var settings = services.GetRequiredService<IConversationAgentSettings>();
        var reader = services.GetRequiredService<IConversationAgentReader>();
        var drafter = services.GetRequiredService<IStructuredRuleDrafter>();
        var speech = services.GetRequiredService<ISpeechTranscriber>();
        var source = services.GetRequiredService<IStructuredFormSource>();
        var topics = services.GetRequiredService<IStructuredMissingFormSink>();
        var help = services.GetRequiredService<IHelpArticleReader>();

        Assert.Equal(ConversationAgentErrors.Unavailable, (await agent.ProposeAsync(turn, ct)).Error);
        Assert.Equal(ConversationAgentErrors.Unavailable, (await agent.SuggestReplyAsync(turn, ct)).Error);
        Assert.Equal(ConversationAgentErrors.Unavailable, (await settings.SaveAsync(config, ct)).Error);
        Assert.Equal(ConversationAgentErrors.Unavailable, (await settings.TestAsync(test, ct)).Error);
        Assert.Equal(ConversationAgentErrors.Unavailable, (await reader.GetAsync(ct)).Error);
        Assert.Equal(ConversationAgentErrors.Unavailable, (await drafter.DraftAsync(request, ct)).Error);
        Assert.Equal(ConversationAgentErrors.Unavailable, (await speech.TranscribeAsync(Stream.Null, "audio/ogg", ct)).Error);
        Assert.Empty(await source.ListOfferCandidatesAsync(recipient, ct));
        Assert.Empty(help.Catalog);
        Assert.Empty(await help.SearchAsync(new HelpArticleRequest("business.home", null),
            new HelpArticleContext(Access.Business, "es", ["business.home"], [], []), ct));
        await topics.RecordAsync(new(turn.TurnId, turn.ChannelConversationId, "Envíos", "Estado de envíos"), ct);
    }

    [Fact]
    public void Registering_fallbacks_twice_leaves_one_per_port_and_preserves_prior_registrations()
    {
        IServiceCollection services = new ServiceCollection();
        var prior = ServiceDescriptor.Scoped<IConversationAgentReader>(_ => throw new InvalidOperationException("Used only for registration"));
        services.Add(prior);
        services.AddConversationPorts().AddConversationPorts();

        Assert.Same(prior, Assert.Single(services, service => service.ServiceType == typeof(IConversationAgentReader)));
        Assert.Single(services, service => service.ServiceType == typeof(IConversationAgent));
        Assert.Single(services, service => service.ServiceType == typeof(IConversationAgentSettings));
        Assert.Single(services, service => service.ServiceType == typeof(ISpeechTranscriber));
        Assert.Single(services, service => service.ServiceType == typeof(IHelpArticleReader));
    }
}
