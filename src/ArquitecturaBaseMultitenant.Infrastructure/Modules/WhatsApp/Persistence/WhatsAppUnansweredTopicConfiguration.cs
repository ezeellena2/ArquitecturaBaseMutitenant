using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppUnansweredTopicConfiguration : IEntityTypeConfiguration<WhatsAppUnansweredTopic>
{
    public void Configure(EntityTypeBuilder<WhatsAppUnansweredTopic> builder) =>
        ConversationTopicMapping.ConfigureTopic(builder, "WhatsAppUnansweredTopics");
}

internal sealed class WhatsAppUnansweredTopicReporterConfiguration : IEntityTypeConfiguration<WhatsAppUnansweredTopicReporter>
{
    public void Configure(EntityTypeBuilder<WhatsAppUnansweredTopicReporter> builder) =>
        ConversationTopicMapping.ConfigureReporter<WhatsAppUnansweredTopic, WhatsAppUnansweredTopicReporter>(builder, "WhatsAppUnansweredTopicReporters");
}
