using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormMissingTopicConfiguration : IEntityTypeConfiguration<FormMissingTopic>
{
    public void Configure(EntityTypeBuilder<FormMissingTopic> builder) => ConversationTopicMapping.ConfigureTopic(builder, "FormMissingTopics");
}

internal sealed class FormMissingTopicReporterConfiguration : IEntityTypeConfiguration<FormMissingTopicReporter>
{
    public void Configure(EntityTypeBuilder<FormMissingTopicReporter> builder) =>
        ConversationTopicMapping.ConfigureReporter<FormMissingTopic, FormMissingTopicReporter>(builder, "FormMissingTopicReporters");
}
