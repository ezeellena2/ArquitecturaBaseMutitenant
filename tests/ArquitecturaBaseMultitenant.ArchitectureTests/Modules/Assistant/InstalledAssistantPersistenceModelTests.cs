using ArquitecturaBaseMultitenant.Domain.Assistant;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

public sealed class InstalledAssistantPersistenceModelTests
{
    [Theory]
    [InlineData(typeof(AssistantConversation), typeof(AssistantConversationActivity), "tenant", "AssistantConversationActivities")]
    [InlineData(typeof(PlatformAssistantConversation), typeof(PlatformAssistantConversationActivity), "platform", "PlatformAssistantConversationActivities")]
    public void Technical_activity_is_required_and_independent_from_the_editable_conversation_version(Type conversationType,
        Type activityType, string schema, string table)
    {
        var entities = ArchitectureModel.EntityTypes().ToArray();
        var conversation = Assert.Single(entities, value => value.ClrType == conversationType);
        var activity = Assert.Single(entities, value => value.ClrType == activityType);
        Assert.Null(activity.BaseType);
        Assert.Equal(schema, activity.GetSchema());
        Assert.Equal(table, activity.GetTableName());
        Assert.Equal(schema == "tenant" ? new[] { "TenantId", "Id" } : ["Id"],
            activity.FindPrimaryKey()!.Properties.Select(value => value.Name));
        Assert.Null(activity.FindProperty("Version"));
        Assert.True(conversation.FindProperty("Version")!.IsConcurrencyToken);
        Assert.Null(conversation.FindProperty("Title"));
        Assert.Null(conversation.FindProperty("LastActivityAtUtc"));
        Assert.Equal("Title", conversation.FindProperty("ManualTitle")!.GetColumnName());
        Assert.Equal(PropertySaveBehavior.Throw, activity.FindProperty("OwnerUserId")!.GetAfterSaveBehavior());
        Assert.Equal(PropertySaveBehavior.Throw, activity.FindProperty("Access")!.GetAfterSaveBehavior());
        var navigation = conversation.FindNavigation("Activity")!;
        Assert.True(navigation.IsEagerLoaded);
        Assert.True(navigation.ForeignKey.IsRequiredDependent);
        Assert.Equal(DeleteBehavior.Cascade, navigation.ForeignKey.DeleteBehavior);
        Assert.Contains(activity.GetIndexes(), index => index.Properties.Any(property => property.Name == "LastActivityAtUtc"));
    }

    [Fact]
    public void Shared_assistant_bases_are_unmapped_and_preserve_independent_private_and_platform_tables()
    {
        var entities = ArchitectureModel.EntityTypes().ToArray();
        Assert.DoesNotContain(entities, value => value.ClrType.IsAbstract && value.ClrType.Namespace == typeof(AssistantErrors).Namespace);
        foreach (var type in new[] { typeof(AssistantConversation), typeof(PlatformAssistantConversation),
            typeof(AssistantMessage), typeof(PlatformAssistantMessage), typeof(AssistantTurn), typeof(PlatformAssistantTurn),
            typeof(AssistantDurableOperation), typeof(PlatformAssistantDurableOperation),
            typeof(AssistantAttachment), typeof(PlatformAssistantAttachment), typeof(AssistantProposal), typeof(PlatformAssistantProposal),
            typeof(AssistantReport), typeof(PlatformAssistantReport) })
        {
            var entity = Assert.Single(entities, value => value.ClrType == type);
            Assert.Null(entity.BaseType);
            Assert.Equal(type.Name + "s", entity.GetTableName());
            Assert.Equal(type.Name.StartsWith("Platform", StringComparison.Ordinal) ? "platform" : "tenant", entity.GetSchema());
            Assert.Equal(type.Name.StartsWith("Platform", StringComparison.Ordinal) ? new[] { "Id" } : new[] { "TenantId", "Id" },
                entity.FindPrimaryKey()!.Properties.Select(value => value.Name));
        }
    }

    [Theory]
    [InlineData(typeof(AssistantProposal))]
    [InlineData(typeof(PlatformAssistantProposal))]
    [InlineData(typeof(AssistantReport))]
    [InlineData(typeof(PlatformAssistantReport))]
    public void What_a_turn_leaves_is_unique_for_its_message(Type type)
    {
        var entity = Assert.Single(ArchitectureModel.EntityTypes(), value => value.ClrType == type);
        Assert.Contains(entity.GetIndexes(), index => index.IsUnique && index.Properties[^1].Name == "MessageId"
            && index.Properties.Count == (type.Name.StartsWith("Platform", StringComparison.Ordinal) ? 2 : 3));
    }

    [Theory]
    [InlineData(typeof(AssistantMessage), typeof(AssistantPersistedMessageStatus))]
    [InlineData(typeof(PlatformAssistantMessage), typeof(AssistantPersistedMessageStatus))]
    [InlineData(typeof(AssistantTurn), typeof(AssistantTurnStatus))]
    [InlineData(typeof(PlatformAssistantTurn), typeof(AssistantTurnStatus))]
    [InlineData(typeof(AssistantTurnWork), typeof(AssistantTurnStatus))]
    public void Assistant_statuses_are_enums_persisted_as_the_existing_text_names(Type entityType, Type statusType)
    {
        var entity = ArchitectureModel.EntityTypes().Single(value => value.ClrType == entityType);
        var status = entity.FindProperty("Status")!;
        Assert.Equal(statusType, status.ClrType);
        var converter = status.GetTypeMapping().Converter!;
        Assert.Equal(typeof(string), converter.ProviderClrType);
        foreach (var value in Enum.GetValues(statusType)) Assert.Equal(value.ToString(), converter.ConvertToProvider(value));
    }

    [Fact]
    public void Installed_assistant_maps_private_conversations_and_global_operator_conversations()
    {
        var entities = ArchitectureModel.EntityTypes().Where(value => value.ClrType.Namespace == typeof(AssistantErrors).Namespace).ToArray();
        Assert.Contains(entities, value => value.ClrType.Name == "AssistantConversation" && value.GetSchema() == "tenant");
        Assert.Contains(entities, value => value.ClrType.Name == "PlatformAssistantConversation" && value.GetSchema() == "platform");
    }

    [Fact]
    public void Retention_index_contains_only_global_scheduling_metadata()
    {
        var index = ArchitectureModel.EntityTypes().Single(value => value.ClrType == typeof(AssistantSnapshotRetentionIndex));
        Assert.Equal("platform", index.GetSchema());
        Assert.Equal(new[] { "ExpiresAtUtc", "Id", "OperationId", "ScopeTenantId" }, index.GetProperties().Select(value => value.Name).Order());
        Assert.Contains(index.GetIndexes(), value => value.IsUnique && value.Properties.Select(property => property.Name).SequenceEqual(["OperationId"]));
    }

    [Fact]
    public void Turn_discovery_contains_only_actor_selection_and_lease_metadata_without_chat_content()
    {
        var work = ArchitectureModel.EntityTypes().Single(value => value.ClrType == typeof(AssistantTurnWork));
        Assert.Equal("platform", work.GetSchema());
        var expected = new[]
        {
            "Access", "AuthoringHandoffKind", "AuthoringHandoffProposalId", "CallSequence", "CallStarted", "Channel", "ChannelId",
            "ChannelConversationId", "CreatedAtUtc", "Culture", "DeadlineAtUtc",
            "Effort", "EngineVersion", "Funding",
            "Id", "LeaseExpiresAtUtc", "LeaseId", "ModelId", "OwnerUserId", "ProviderModelId", "QueuedAtUtc", "ScopeTenantId",
            "SessionStartedAtUtc", "Status", "StopRequested", "TenantKind", "TimeZoneId",
            // 0064 §11: el traceparent W3C de quien pidió el turno, ids de traza y nada del chat.
            "TraceParent",
        };
        Assert.Equal(expected.Order(), work.GetProperties().Select(value => value.Name).Order());
        Assert.True(work.FindProperty(nameof(AssistantTurnWork.OwnerUserId))!.IsNullable);
        Assert.Equal(typeof(AssistantHomeAuthoringKind?), work.FindProperty(nameof(AssistantTurnWork.AuthoringHandoffKind))!.ClrType);
        Assert.Equal(typeof(Guid?), work.FindProperty(nameof(AssistantTurnWork.AuthoringHandoffProposalId))!.ClrType);
        Assert.Contains(work.GetIndexes(), value => value.IsUnique && value.Properties.Select(property => property.Name)
            .SequenceEqual(["ScopeTenantId", "OwnerUserId", "ChannelId", "ChannelConversationId"]));
        Assert.Contains(work.GetIndexes(), value => value.Properties.Select(property => property.Name)
            .SequenceEqual(["Status", "LeaseExpiresAtUtc", "CreatedAtUtc", "Id"]));
    }

    [Theory]
    [InlineData(typeof(AssistantTurn), "tenant")]
    [InlineData(typeof(PlatformAssistantTurn), "platform")]
    public void Private_events_stay_with_the_turn_and_database_prevents_two_active_turns(Type type, string schema)
    {
        var turn = ArchitectureModel.EntityTypes().Single(value => value.ClrType == type);
        Assert.Equal(schema, turn.GetSchema());
        Assert.Equal("jsonb", turn.FindProperty("EventsJson")!.GetColumnType());
        var scope = schema == "tenant" ? new[] { "TenantId", "ConversationId" } : ["ConversationId"];
        var active = Assert.Single(turn.GetIndexes(), value => value.IsUnique
            && value.Properties.Select(property => property.Name).SequenceEqual(scope));
        Assert.Equal("\"Status\" = 'Pending' OR \"Status\" = 'Running'", active.GetFilter());
    }

    [Theory]
    [InlineData(typeof(AssistantMessage))]
    [InlineData(typeof(PlatformAssistantMessage))]
    public void Historical_subject_proof_is_private_message_metadata_independent_from_replay_retention(Type type)
    {
        var message = ArchitectureModel.EntityTypes().Single(value => value.ClrType == type);
        Assert.Equal("uuid[]", message.FindProperty("SubjectUserIds")!.GetColumnType());
        var known = message.FindProperty("PrivacySubjectsKnown")!;
        Assert.Equal(typeof(bool), known.ClrType);
        Assert.False(known.IsNullable);
        Assert.Contains(message.GetIndexes(), value => value.Properties.Select(property => property.Name).SequenceEqual(["SubjectUserIds"])
            && Equals("gin", value.FindAnnotation("Npgsql:IndexMethod")?.Value));
    }

    [Theory]
    [InlineData(typeof(AssistantDurableOperation))]
    [InlineData(typeof(PlatformAssistantDurableOperation))]
    public void Subject_lookup_and_original_replay_version_are_independent_from_concurrency_xmin(Type type)
    {
        var entity = ArchitectureModel.EntityTypes().Single(value => value.ClrType == type);
        var original = entity.FindProperty("OriginalSnapshotVersion")!;
        Assert.Equal("bigint", original.GetColumnType());
        Assert.False(original.IsConcurrencyToken);
        Assert.True(entity.FindProperty("Version")!.IsConcurrencyToken);
        Assert.Equal("uuid[]", entity.FindProperty("SubjectUserIds")!.GetColumnType());
        Assert.Contains(entity.GetIndexes(), value => value.Properties.Select(property => property.Name).SequenceEqual(["SubjectUserIds"])
            && Equals("gin", value.FindAnnotation("Npgsql:IndexMethod")?.Value));
    }

}
