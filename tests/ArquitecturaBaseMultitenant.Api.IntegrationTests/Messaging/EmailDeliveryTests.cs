using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging.Email;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MimeKit;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>
/// Comprueba configuración segura de SMTP y entrega a pickup. Exige las credenciales y TLS correspondientes
/// y verifica el correo generado.
/// </summary>
public sealed class EmailDeliveryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Smtp_requires_a_password_only_when_the_delivery_is_smtp()
    {
        var smtp = new SmtpOptions
        {
            Host = "smtp.example.test",
            Port = 587,
            UserName = "sender@example.test",
            FromAddress = "sender@example.test",
            FromName = "Test",
        };

        var required = new SmtpOptionsValidator(Options.Create(new EmailOptions { Delivery = EmailDelivery.Smtp }));
        var pickup = new SmtpOptionsValidator(Options.Create(new EmailOptions { Delivery = EmailDelivery.PickupDirectory }));

        var validation = required.Validate(null, smtp);
        Assert.False(validation.Succeeded);
        Assert.Contains("Email:Smtp:Password", string.Join(" ", validation.Failures ?? []));
        Assert.True(pickup.Validate(null, smtp).Skipped);
    }

    [Theory]
    [InlineData(SecureSocketOptions.None)]
    [InlineData(SecureSocketOptions.Auto)]
    [InlineData(SecureSocketOptions.StartTlsWhenAvailable)]
    public void Smtp_rejects_security_without_mandatory_tls(SecureSocketOptions security)
    {
        var validator = new SmtpOptionsValidator(
            Options.Create(new EmailOptions { Delivery = EmailDelivery.Smtp }));
        var options = new SmtpOptions
        {
            Host = "smtp.example.test",
            Port = 587,
            UserName = "sender@example.test",
            Password = "test-only-password",
            FromAddress = "sender@example.test",
            FromName = "Test",
            Security = security,
        };

        var result = validator.Validate(null, options);

        Assert.False(result.Succeeded);
        Assert.Contains("Email:Smtp:Security", string.Join(" ", result.Failures ?? []));
    }

    [Theory]
    [InlineData(SecureSocketOptions.StartTls)]
    [InlineData(SecureSocketOptions.SslOnConnect)]
    public void Smtp_accepts_mandatory_tls(SecureSocketOptions security)
    {
        var validator = new SmtpOptionsValidator(
            Options.Create(new EmailOptions { Delivery = EmailDelivery.Smtp }));
        var options = new SmtpOptions
        {
            Host = "smtp.example.test",
            Port = 587,
            UserName = "sender@example.test",
            Password = "test-only-password",
            FromAddress = "sender@example.test",
            FromName = "Test",
            Security = security,
        };

        Assert.True(validator.Validate(null, options).Succeeded);
    }

    [Fact]
    public async Task Pickup_writes_a_readable_eml_with_subject_and_bodies()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"mt-email-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var pickup = new PickupDirectoryEmailTransport(
                Options.Create(new EmailOptions { Delivery = EmailDelivery.PickupDirectory, PickupDirectory = "pickup" }),
                Options.Create(new SmtpOptions { FromAddress = "sender@example.test", FromName = "Test" }),
                new StubHostEnvironment(directory),
                NullLogger<PickupDirectoryEmailTransport>.Instance);

            await pickup.SendAsync(new EmailMessage("recipient@example.test", "Your code", "<b>123456</b>",
                "Code 123456"), Ct);

            var path = Assert.Single(Directory.GetFiles(Path.Combine(directory, "pickup"), "*.eml"));
            await using var stream = File.OpenRead(path);
            var message = await MimeMessage.LoadAsync(stream, Ct);
            Assert.Equal("Your code", message.Subject);
            Assert.Equal("recipient@example.test", Assert.Single(message.To.Mailboxes).Address);
            Assert.Contains("123456", message.TextBody, StringComparison.Ordinal);
            Assert.Contains("123456", message.HtmlBody, StringComparison.Ordinal);
        }
        finally
        {
            var pickupDirectory = Path.Combine(directory, "pickup");
            if (Directory.Exists(pickupDirectory))
            {
                foreach (var path in Directory.GetFiles(pickupDirectory, "*.eml"))
                {
                    File.Delete(path);
                }
                Directory.Delete(pickupDirectory);
            }
            Directory.Delete(directory);
        }
    }

    [Fact]
    public async Task Email_channel_reads_the_outbox_payload_and_uses_the_transport_once()
    {
        var transport = new CapturingEmailTransport();
        var sender = new EmailChannelSender(transport);
        var message = new EmailMessage("recipient@example.test", "Subject", "<b>Body</b>", "Body");

        await sender.SendAsync(JsonSerializer.Serialize(message), Ct);

        Assert.Equal("email", sender.Key);
        Assert.Equal(message, Assert.Single(transport.Messages));
    }

    [Fact]
    public async Task A_protected_message_requires_an_id_and_a_registered_dispatch_policy()
    {
        var transport = new CapturingEmailTransport();
        var sender = new EmailChannelSender(transport);
        var message = new EmailMessage("recipient@example.test", "Subject", "<b>Body</b>", "Body")
        {
            DispatchPolicy = "missing",
        };

        var receipt = await sender.SendWithReceiptAsync(JsonSerializer.Serialize(message), Ct);
        Assert.False(receipt.IsRetryable);
        Assert.False(receipt.IsAccepted);
        Assert.Empty(transport.Messages);
    }

    [Fact]
    public async Task Mime_includes_the_open_document_while_the_outbox_persists_only_its_reference()
    {
        var bytes = "%PDF-1.7 sample"u8.ToArray();
        await using var stream = new MemoryStream(bytes);
        var file = new EmailAttachment(Guid.CreateVersion7(), "VIS-000130.pdf", "application/pdf") { Content = stream };
        var email = new EmailMessage("recipient@example.test", "Visita · VIS-000130", "<p>Adjunto</p>", "Adjunto")
        {
            Attachments = [file],
        };
        var wire = JsonSerializer.Serialize(email);
        Assert.DoesNotContain("Content", wire);
        Assert.Equal(file with { Content = null }, Assert.Single(JsonSerializer.Deserialize<EmailMessage>(wire)!.Attachments!));

        using var mime = MimeMessageFactory.Create(email, new SmtpOptions { FromAddress = "sender@example.test", FromName = "Test" });
        var attachment = Assert.IsType<MimePart>(Assert.Single(mime.Attachments));
        Assert.Equal("application/pdf", attachment.ContentType.MimeType);
        Assert.Equal(file.FileName, attachment.FileName);
        using var decoded = new MemoryStream();
        Assert.NotNull(attachment.Content);
        await attachment.Content.DecodeToAsync(decoded, Ct);
        Assert.Equal(bytes, decoded.ToArray());
        Assert.Contains("Adjunto", mime.TextBody);
        Assert.Contains("Adjunto", mime.HtmlBody);
    }

    [Fact]
    public async Task An_attachment_is_opened_from_the_claim_organization_and_a_missing_document_never_sends_plain_mail()
    {
        var owner = Guid.CreateVersion7();
        var documentId = Guid.CreateVersion7();
        var bytes = "%PDF-1.7 sample"u8.ToArray();
        using var services = new ServiceCollection()
            .AddScoped(_ => new TenantContext())
            .AddScoped<ITenantScope>(provider => provider.GetRequiredService<TenantContext>())
            .AddScoped<ITenantContext>(provider => provider.GetRequiredService<TenantContext>())
            .AddScoped<IStructuredFormDocumentSource>(provider =>
                new AttachmentSource(provider.GetRequiredService<ITenantContext>(), owner, documentId, bytes))
            .BuildServiceProvider();
        var runner = new TenantJobRunner(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<TenantJobRunner>.Instance);
        var transport = new MimeCapturingTransport();
        var sender = new EmailChannelSender(transport, tenantRunner: runner);
        var payload = JsonSerializer.Serialize(new EmailMessage("recipient@example.test", "Visita", "<p>Adjunto</p>", "Adjunto")
        {
            Attachments = [new(documentId, "no-usar.pdf", "application/pdf")],
        });

        var unscoped = await sender.SendWithReceiptAsync(payload, Ct);
        var foreign = await sender.SendWithReceiptAsync(payload, Guid.CreateVersion7(), Ct);
        Assert.Equal(EmailChannelSender.AttachmentUnavailableCode, unscoped.SafeCode);
        Assert.Equal(EmailChannelSender.AttachmentUnavailableCode, foreign.SafeCode);
        Assert.Empty(transport.Attachments);

        var received = await sender.SendWithReceiptAsync(payload, owner, Ct);
        Assert.True(received.IsAccepted);
        var document = Assert.Single(transport.Attachments);
        Assert.Equal("VIS-000130.pdf", document.Name);
        Assert.Equal(bytes, document.Bytes);
    }

    [Fact]
    public async Task A_notice_with_location_is_suppressed_when_its_record_is_no_longer_eligible()
    {
        var tenantId = Guid.CreateVersion7();
        var recordId = Guid.CreateVersion7();
        var accountId = Guid.CreateVersion7();
        var guard = new NoticeGuard(recordId, accountId);
        using var services = new ServiceCollection()
            .AddScoped<ITenantScope>(_ => new TenantContext())
            .AddSingleton<IStructuredNoticeDeliveryGuard>(guard)
            .BuildServiceProvider();
        var runner = new TenantJobRunner(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<TenantJobRunner>.Instance);
        var transport = new CapturingEmailTransport();
        var sender = new EmailChannelSender(transport, tenantRunner: runner);
        var payload = JsonSerializer.Serialize(new EmailMessage("recipient@example.test", "Visita", "<p>Mapa</p>", "Mapa")
        {
            NoticeLocation = new EmailNoticeLocation(recordId, accountId),
        });

        Assert.False((await sender.SendWithReceiptAsync(payload, tenantId, Ct)).IsAccepted);
        Assert.Empty(transport.Messages);

        guard.Allowed = true;
        Assert.True((await sender.SendWithReceiptAsync(payload, tenantId, Ct)).IsAccepted);
        Assert.Single(transport.Messages);
    }

    [Fact]
    public void Registration_uses_pickup_in_tests_without_smtp_secrets()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        var configuration = new ConfigurationBuilder().Build();
        var environment = new StubHostEnvironment(Path.GetTempPath());
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IHostEnvironment>(environment);

        services.AddEmail(configuration, environment);
        using var provider = services.BuildServiceProvider();

        Assert.IsType<PickupDirectoryEmailTransport>(provider.GetRequiredService<IEmailTransport>());
        Assert.IsType<EmailChannelSender>(Assert.Single(provider.GetServices<ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging.IChannelSender>()));
    }

    private sealed class CapturingEmailTransport : IEmailTransport
    {
        public List<EmailMessage> Messages { get; } = [];

        public Task<EmailSendOutcome> SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            Messages.Add(message);
            return Task.FromResult(EmailSendOutcome.Sent);
        }
    }

    private sealed class MimeCapturingTransport : IEmailTransport
    {
        public List<(string? Name, byte[] Bytes)> Attachments { get; } = [];

        public async Task<EmailSendOutcome> SendAsync(EmailMessage message, CancellationToken ct)
        {
            using var mime = MimeMessageFactory.Create(message, new SmtpOptions { FromAddress = "sender@example.test", FromName = "Test" });
            var attachment = Assert.IsType<MimePart>(Assert.Single(mime.Attachments));
            using var decoded = new MemoryStream();
            Assert.NotNull(attachment.Content);
            await attachment.Content.DecodeToAsync(decoded, ct);
            Attachments.Add((attachment.FileName, decoded.ToArray()));
            return EmailSendOutcome.Sent;
        }
    }

    private sealed class AttachmentSource(ITenantContext context, Guid owner, Guid documentId, byte[] bytes) : IStructuredFormDocumentSource
    {
        public Task<Result<StoredFileResponse>> OpenAsync(Guid fileId, CancellationToken ct) =>
            Task.FromResult(context.RequiredTenantId == owner && fileId == documentId
                ? Result.Success(new StoredFileResponse(new MemoryStream(bytes, writable: false), "application/pdf", "VIS-000130.pdf", StoredFileDelivery.Attachment))
                : Result.Failure<StoredFileResponse>(Error.NotFound("Tests.Attachment.NotFound", "Attachment not found.")));
    }

    private sealed class NoticeGuard(Guid expectedRecord, Guid expectedAccount) : IStructuredNoticeDeliveryGuard
    {
        public bool Allowed { get; set; }

        public Task<bool> CanDeliverToRoleMemberAsync(Guid roleId, Guid userId, CancellationToken ct) => Task.FromResult(false);

        public Task<bool> CanDeliverLocationAsync(Guid recordId, Guid? locationAccountId, CancellationToken ct) =>
            Task.FromResult(Allowed && recordId == expectedRecord && locationAccountId == expectedAccount);

        public Task<bool> IsRecordCurrentAsync(Guid recordId, CancellationToken ct) => Task.FromResult(recordId == expectedRecord);
    }

    private sealed class StubHostEnvironment(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = root;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }
}
