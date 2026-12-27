using System.Globalization;
using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>Un trabajo instalado y cada mensaje identifican su función sin que el núcleo conozca los módulos.</summary>
public sealed class WorkFunctionCatalogTests
{
    [Fact]
    public void Schedules_and_messages_must_declare_their_function_and_resolution()
    {
        var services = QueuedMessageShapeTests.BuildApplicationAndModuleServices();
        var addJob = typeof(ScheduledJobRegistration).GetMethod(nameof(ScheduledJobRegistration.AddScheduledJob))!;
        foreach (var jobType in typeof(IScheduledJob).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(IScheduledJob).IsAssignableFrom(type)))
        {
            addJob.MakeGenericMethod(jobType).Invoke(null, [services]);
        }

        using var provider = services.BuildServiceProvider();
        var messages = new QueuedMessageCatalog(provider.GetServices<IQueuedMessageContributor>());
        var jobs = provider.GetServices<ScheduledJobDescriptor>().ToArray();
        var catalog = new WorkFunctionCatalog(provider.GetServices<IWorkFunctionContributor>(), messages, jobs);

        Assert.NotEmpty(jobs);
        Assert.NotEmpty(messages.All);
        Assert.All(jobs, job =>
        {
            var function = catalog.ForJob(job.Id);
            Assert.Equal(job.Function, function.Key);
            Assert.Same(function.Texts, job.Texts);
        });
        Assert.All(messages.All, message =>
        {
            Assert.Equal(message.Function, catalog.ForMessage(message.Identity).Key);
            Assert.Equal(ExpectedResolution(message), message.ResolvedBy);
        });
        var files = catalog.ForJob("files.safety-net");
        Assert.Equal("files", files.Key);
        Assert.False(files.Noticed);
        Assert.True(catalog.ForMessage("messaging.drain-outbox").Noticed);
        Assert.All(messages.All.Where(message => message.Identity == "assistant.delete-released-files"),
            message => Assert.Same(files, catalog.ForMessage(message.Identity)));

        var used = jobs.Select(job => job.Function).Concat(messages.All.Select(message => message.Function));
        Assert.Equal(used.Distinct().Order(StringComparer.Ordinal), catalog.All.Select(item => item.Key).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Removed_or_older_work_is_grouped_without_exposing_its_technical_identity()
    {
        var catalog = new WorkFunctionCatalog([], new QueuedMessageCatalog([]), []);

        Assert.Empty(catalog.All);
        var other = catalog.ForMessage("removed.message");
        Assert.Same(other, catalog.ForJob("previous.job"));
        Assert.Equal("other", other.Key);
        Assert.Same(WorkTexts.ResourceManager, other.Texts);
    }

    [Fact]
    public void Invalid_registration_fails_instead_of_appearing_under_other()
    {
        var files = new WorkFunction("files", false, WorkTexts.ResourceManager);
        var messages = new QueuedMessageCatalog([]);
        var job = new ScheduledJobDescriptor("files.safety-net", "0 * * * *", typeof(object), "files", files.Texts);

        Assert.Throws<InvalidOperationException>(() => new WorkFunctionCatalog([new Contribution(files, files)], messages, []));
        Assert.Throws<InvalidOperationException>(() => new WorkFunctionCatalog([new Contribution(files with { Key = "other" })], messages, []));
        Assert.Throws<InvalidOperationException>(() => new WorkFunctionCatalog([], messages, [job]));
        Assert.Throws<InvalidOperationException>(() => new WorkFunctionCatalog(
            [new Contribution(files)], messages, [job with { Id = "files.missing-text" }]));
        Assert.Throws<InvalidOperationException>(() => new WorkFunctionCatalog(
            [new Contribution(files with { Texts = new NeutralOnly() })], messages, []));
    }

    [Fact]
    public void A_message_needs_a_known_function_and_a_valid_resolution()
    {
        var message = QueuedMessageDefinition.For<ProbeMessage>("probe.message", []);
        var files = new Contribution(new WorkFunction("files", false, WorkTexts.ResourceManager));
        var missing = new QueuedMessageCatalog([new MessageContribution(message)]);
        var invalid = new QueuedMessageCatalog([new MessageContribution(message with
        {
            Function = "files",
            ResolvedBy = (QueuedMessageResolution)int.MaxValue,
        })]);

        Assert.Throws<InvalidOperationException>(() => new WorkFunctionCatalog([files], missing, []));
        Assert.Throws<InvalidOperationException>(() => new WorkFunctionCatalog([files], invalid, []));
    }

    private static QueuedMessageResolution ExpectedResolution(QueuedMessageDefinition message) =>
        message.Identity switch
        {
            "whatsapp.trigger-broadcast" => QueuedMessageResolution.SameSubject,
            "whatsapp.sync-templates" or "whatsapp.check-broadcasts" => QueuedMessageResolution.LaterByOrganization,
            "forms.execute-publication" or "assistant.execute-turn" => QueuedMessageResolution.SameWork,
            "files.delete-stored-files" => QueuedMessageResolution.FilesReleased,
            _ when message.IsDrainSignal || message.Fairness?.Kind == QueuedMessageFairnessKind.PerOrganizationTurn
                => QueuedMessageResolution.LaterByOrganization,
            _ => QueuedMessageResolution.Itself,
        };

    private sealed class NeutralOnly : ResourceManager
    {
        public override ResourceSet? GetResourceSet(CultureInfo culture, bool createIfNotExists, bool tryParents) =>
            culture == CultureInfo.InvariantCulture || tryParents
                ? WorkTexts.ResourceManager.GetResourceSet(CultureInfo.InvariantCulture, true, false)
                : null;
    }

    private sealed class Contribution(params WorkFunction[] functions) : IWorkFunctionContributor
    {
        public IEnumerable<WorkFunction> Functions => functions;
    }

    private sealed record ProbeMessage(Guid? TenantId) : IQueuedMessage;

    private sealed class MessageContribution(QueuedMessageDefinition message) : IQueuedMessageContributor
    {
        public IEnumerable<QueuedMessageDefinition> Messages => [message];
    }
}
