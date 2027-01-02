using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Application.Models.Settings;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging.Email;
using ArquitecturaBaseMultitenant.Infrastructure.Phones;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;
using ArquitecturaBaseMultitenant.Infrastructure.Time;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>
/// Comprueba textos y estructura de las plantillas de ingreso y avisos por idioma. Protege el escape HTML y
/// la ausencia de códigos en ToString.
/// </summary>
public sealed class EmailTemplateTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("es-AR", "Se aprobó el pedido de Formularios", "No se aprobó el pedido de Formularios", "31/03/2027")]
    [InlineData("en-US", "The request for Forms was approved", "The request for Forms was declined", "03/31/2027")]
    public async Task Module_decisions_use_the_recipient_language_and_escape_the_public_reason(string code,
        string approved, string rejected, string day)
    {
        var profile = await new CultureProfiles(new JsonReferenceDataCatalog()).LoadAsync(code, Ct);
        var renderer = new EmailTemplateRenderer(Options.Create(new EmailOptions { AppName = "Portal" }), CreateFormatter());
        var notice = new AccountNotice.ModuleRequestDecided("<Grupo>", code == "es-AR" ? "Formularios" : "Forms",
            true, true, day, null, new PlatformBrandingRow("Portal", "Portal", null));
        var accepted = await renderer.RenderAccountNoticeAsync("owner@example.test", notice, profile, Ct);
        Assert.Contains(approved, accepted.TextBody);
        Assert.Contains(day, accepted.TextBody);
        Assert.Contains("&lt;Grupo&gt;", accepted.HtmlBody);
        var denied = await renderer.RenderAccountNoticeAsync("owner@example.test",
            notice with { Approved = false, LastDay = null, PublicReason = "<público>" }, profile, Ct);
        Assert.Contains(rejected, denied.TextBody);
        Assert.Contains("<público>", denied.TextBody);
        Assert.DoesNotContain("<público>", denied.HtmlBody);
        Assert.DoesNotContain(day, denied.TextBody);
    }

    [Theory]
    [InlineData("es-AR", "Te invitaron a", "Ver la invitación", "08/10/2026", false)]
    [InlineData("en-US", "You were invited to", "View the invitation", "10/08/2026", false)]
    [InlineData("es-AR", "Te invitaron a", "Ver la invitación", "08/10/2026", true)]
    [InlineData("en-US", "You were invited to", "View the invitation", "10/08/2026", true)]
    public async Task Invitation_renders_real_data_local_expiry_and_escapes_html(
        string cultureCode, string title, string action, string expiry, bool usesEmailCode)
    {
        var profile = await new CultureProfiles(new JsonReferenceDataCatalog()).LoadAsync(cultureCode, Ct);
        var renderer = new EmailTemplateRenderer(Options.Create(new EmailOptions { AppName = "Mi App" }), CreateFormatter());
        var notice = new InvitationNotice("<Delta & Norte>", "Ana <Pérez>",
            new DateTime(2026, 10, 9, 1, 0, 0, DateTimeKind.Utc), "America/Argentina/Buenos_Aires",
            "https://example.test/invitacion#protected-secret", usesEmailCode);

        var message = await renderer.RenderInvitationAsync("recipient@example.test", notice, profile, Ct);

        Assert.Contains(title, message.TextBody);
        Assert.Contains(action, message.TextBody);
        Assert.Contains(expiry, message.TextBody);
        Assert.Contains("&lt;Delta &amp; Norte&gt;", message.HtmlBody);
        Assert.Contains("Ana &lt;P&#233;rez&gt;", message.HtmlBody);
        Assert.DoesNotContain("<Delta & Norte>", message.HtmlBody);
        Assert.Contains(notice.ActionUrl, message.TextBody);
        var loginNote = NotificationTexts.Get("Invitation.Note", profile);
        if (usesEmailCode)
        {
            Assert.Contains(loginNote, message.TextBody);
            Assert.Contains(System.Net.WebUtility.HtmlEncode(loginNote), message.HtmlBody);
        }
        else
        {
            Assert.DoesNotContain(loginNote, message.TextBody);
            Assert.DoesNotContain(System.Net.WebUtility.HtmlEncode(loginNote), message.HtmlBody);
        }
        Assert.DoesNotContain("protected-secret", notice.ToString());
        Assert.DoesNotContain("protected-secret", message.ToString());

        if (Environment.GetEnvironmentVariable("MT_INVITATION_EMAIL_CAPTURE_DIR") is { Length: > 0 } captureDirectory)
        {
            Directory.CreateDirectory(captureDirectory);
            var fileName = $"invitacion-{cultureCode}-{(usesEmailCode ? "con-codigo" : "sin-codigo")}.html";
            var safeHtml = message.HtmlBody.Replace("protected-secret", "captura-sintetica", StringComparison.Ordinal);
            await File.WriteAllTextAsync(Path.Combine(captureDirectory, fileName), safeHtml, Ct);
        }
    }

    // Tablero Mensajes: «correo» y no «email», y el pie completo de la invitación.
    [Fact]
    public async Task Invitation_footer_and_layout_say_correo_like_the_board()
    {
        var profile = await new CultureProfiles(new JsonReferenceDataCatalog()).LoadAsync("es-AR", Ct);
        var renderer = new EmailTemplateRenderer(Options.Create(new EmailOptions { AppName = "ArquitecturaBase" }), CreateFormatter());
        var notice = new InvitationNotice("Grupo Delta", "Lucía Fernández", new DateTime(2026, 10, 9, 1, 0, 0, DateTimeKind.Utc),
            "America/Argentina/Buenos_Aires", "https://example.test/invitacion#protected-secret", false);

        var message = await renderer.RenderInvitationAsync("recipient@example.test", notice, profile, Ct);

        Assert.Contains("Si no esperabas este correo, podés ignorarlo. Sin el código, nadie puede entrar a tu cuenta.", message.TextBody);
        Assert.Contains("Este correo lo envió ArquitecturaBase automáticamente. No lo respondas.", message.TextBody);
        Assert.Contains(System.Net.WebUtility.HtmlEncode("Este correo lo envió ArquitecturaBase automáticamente."), message.HtmlBody);
    }

    // Tablero Mensajes, «Invitación a una organización»: Empresa, Roles y Vence; los roles de sistema en el idioma del correo.
    [Theory]
    [InlineData("es-AR", "Empresa: Delta Norte S.A.", "Roles: Administrador, Solo lectura")]
    [InlineData("en-US", "Company: Delta Norte S.A.", "Roles: Administrator, Solo lectura")]
    public async Task Invitation_lists_the_company_and_the_roles_offered(string cultureCode, string company, string roles)
    {
        var profile = await new CultureProfiles(new JsonReferenceDataCatalog()).LoadAsync(cultureCode, Ct);
        var renderer = new EmailTemplateRenderer(Options.Create(new EmailOptions { AppName = "Mi App" }), CreateFormatter());
        var notice = new InvitationNotice("Grupo Delta", "Lucía Fernández",
            new DateTime(2026, 10, 9, 1, 0, 0, DateTimeKind.Utc), "America/Argentina/Buenos_Aires",
            "https://example.test/invitacion#protected-secret", false,
            Companies: ["Delta Norte S.A."], Roles: [SystemRoles.CompanyAdmin, "Solo lectura"]);

        var message = await renderer.RenderInvitationAsync("recipient@example.test", notice, profile, Ct);

        Assert.Contains(company, message.TextBody);
        Assert.Contains(roles, message.TextBody);
        Assert.Contains("Delta Norte S.A.", message.HtmlBody);
        Assert.DoesNotContain(SystemRoles.CompanyAdmin, message.HtmlBody);
    }

    [Theory]
    [InlineData("es-AR", "Tus datos están listos", "27/09/2026, 14:35", "Descargar mis datos")]
    [InlineData("en-US", "Your data is ready", "09/27/2026, 2:35 PM", "Download my data")]
    public async Task Export_mail_contains_only_the_account_link_with_the_local_deadline(string cultureCode,
        string subject, string deadline, string action)
    {
        const string url = "https://example.test/cuenta?dataExport=5de981f5-9fb8-4ef4-8d38-57088240b14c";
        var profile = await new CultureProfiles(new JsonReferenceDataCatalog()).LoadAsync(cultureCode, Ct);
        var renderer = new EmailTemplateRenderer(Options.Create(new EmailOptions { AppName = "Mi App" }), CreateFormatter());
        var notice = new AccountNotice.DataExportReady(new DateTime(2026, 9, 27, 17, 35, 0, DateTimeKind.Utc),
            "America/Argentina/Buenos_Aires", url)
        { RecipientName = "<Ana>" };

        var email = await renderer.RenderAccountNoticeAsync("user@example.test", notice, profile, Ct);

        Assert.Equal(subject, email.Subject);
        Assert.Contains(deadline, email.TextBody);
        Assert.Contains(action, email.TextBody);
        Assert.Contains(url, email.TextBody);
        Assert.Contains($"href=\"{url}\"", email.HtmlBody);
        Assert.Contains("&lt;Ana&gt;", email.HtmlBody);
        Assert.Null(email.Attachments);
    }

    // Tablero Mensajes, «Invitación como operador» y «… sin nombre»: sin nombre firma el equipo y no repite la app.
    [Theory]
    [InlineData("Martín Sosa", "Martín Sosa te invitó como operador de ArquitecturaBase",
        "Hola. Martín Sosa te invitó a sumarte como operador de la plataforma ArquitecturaBase.")]
    [InlineData(null, "El equipo de ArquitecturaBase te invitó como operador",
        "Hola. El equipo de ArquitecturaBase te invitó a sumarte como operador de la plataforma.")]
    public async Task Operator_invitation_matches_the_board_with_and_without_the_inviter_name(string? inviter,
        string subject, string body)
    {
        var profile = await new CultureProfiles(new JsonReferenceDataCatalog()).LoadAsync("es-AR", Ct);
        var renderer = new EmailTemplateRenderer(Options.Create(new EmailOptions { AppName = "ArquitecturaBase" }),
            CreateFormatter());

        var message = await renderer.RenderAccountNoticeAsync("operator@example.test",
            new AccountNotice.OperatorInvited(inviter, [], new DateTime(2026, 10, 4, 15, 0, 0, DateTimeKind.Utc),
                "America/Argentina/Buenos_Aires", "https://example.test/plataforma"), profile, Ct);

        Assert.Equal(subject, message.Subject);
        Assert.Contains(body, message.TextBody);
    }

    // Tablero Mensajes: el armado que usan los avisos de los módulos (título, párrafos, datos, botón, notas y su pie
    // arriba del de todos los correos), con sus textos escapados.
    [Theory]
    [InlineData("es-AR", "es", "Este correo lo envió Mi App automáticamente. No lo respondas.")]
    [InlineData("en-US", "en", "This email was sent automatically by Mi App. Please don't reply.")]
    public async Task Notice_places_its_texts_in_the_board_order_and_escapes_them(string cultureCode, string language,
        string layoutFooter)
    {
        var profile = await new CultureProfiles(new JsonReferenceDataCatalog()).LoadAsync(cultureCode, Ct);
        var renderer = new EmailTemplateRenderer(Options.Create(new EmailOptions { AppName = "Mi App" }), CreateFormatter());
        var notice = new EmailNotice("Asunto <1>", "Título & <b>", ["Primero <p>", "Segundo"])
        {
            Details = [new("Organización", "Delta & <Norte>"), new("Mes", "Octubre de 2026")],
            Action = new("Ver el uso", "https://example.test/org/asistente/uso?a=1&b=2"),
            Notes = ["Una nota"],
            Footer = "Te llega porque estás en el equipo <Ventas>.",
        };

        var message = await renderer.RenderNoticeAsync("recipient@example.test", notice, profile, Ct);

        Assert.Equal("recipient@example.test", message.To);
        Assert.Equal("Asunto <1>", message.Subject);
        Assert.Equal(string.Join(Environment.NewLine + Environment.NewLine, "Título & <b>", "Primero <p>", "Segundo",
            "Organización: Delta & <Norte>", "Mes: Octubre de 2026", "Ver el uso: https://example.test/org/asistente/uso?a=1&b=2",
            "Una nota", "Te llega porque estás en el equipo <Ventas>.", layoutFooter), message.TextBody);
        var html = message.HtmlBody;
        Assert.Contains($"<html lang=\"{language}\">", html);
        Assert.Contains("T&#237;tulo &amp; &lt;b&gt;</h1>", html);
        Assert.Contains("Delta &amp; &lt;Norte&gt;", html);
        Assert.Contains("href=\"https://example.test/org/asistente/uso?a=1&amp;b=2\"", html);
        Assert.DoesNotContain("<Norte>", html);
        Assert.DoesNotContain("<Ventas>", html);
        Assert.DoesNotContain("{{", html);
        int At(string value) => html.IndexOf(value, StringComparison.Ordinal);
        Assert.True(At("Segundo") < At("Octubre de 2026") && At("Octubre de 2026") < At(">Ver el uso</a>")
            && At(">Ver el uso</a>") < At("Una nota") && At("Una nota") < At("&lt;Ventas&gt;.<br>")
            && At("&lt;Ventas&gt;.<br>") < At(System.Net.WebUtility.HtmlEncode(layoutFooter)));

        // Sin datos, botón, notas ni pie propio no quedan la grilla, el enlace ni el salto del pie.
        var bare = await renderer.RenderNoticeAsync("recipient@example.test", new EmailNotice("S", "T", ["P"]), profile, Ct);
        Assert.Equal(string.Join(Environment.NewLine + Environment.NewLine, "T", "P", layoutFooter), bare.TextBody);
        Assert.DoesNotContain("<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"margin:0 0 20px",
            bare.HtmlBody);
        Assert.DoesNotContain("<a href", bare.HtmlBody);
        Assert.DoesNotContain("<br>", bare.HtmlBody);
        Assert.Equal("EmailNotice [redacted]", notice.ToString());
    }

    [Fact]
    public async Task Notice_uses_the_organization_header_and_keeps_the_application_footer()
    {
        var profile = await new CultureProfiles(new JsonReferenceDataCatalog()).LoadAsync("es-AR", Ct);
        var renderer = new EmailTemplateRenderer(Options.Create(new EmailOptions { AppName = "Mi App", LogoUrl = "https://example.test/app.png" }),
            CreateFormatter());
        var notice = new EmailNotice("Asunto", "Título", ["Mensaje"])
        {
            Header = new("Delta & Sur", HasLogo: true, "#B4532A"),
        };

        var message = await renderer.RenderNoticeAsync("recipient@example.test", notice, profile, Ct);

        Assert.Contains("Delta &amp; Sur", message.HtmlBody);
        Assert.Contains("border-top:4px solid #B4532A", message.HtmlBody);
        Assert.True(message.OrganizationLogo);
        Assert.DoesNotContain("<img", message.HtmlBody);
        Assert.DoesNotContain("/app.png", message.HtmlBody);
        Assert.Contains("Este correo lo envió Mi App automáticamente.", message.TextBody);
    }

    [Theory]
    [InlineData("es-AR", "Confirmá tu correo", "es tu código para agregar este correo")]
    [InlineData("en-US", "Confirm your email", "is your code to add this email")]
    public async Task Verify_email_uses_the_approved_template_and_distinct_copy(string culture,
        string title, string subject)
    {
        var profile = await new CultureProfiles(new JsonReferenceDataCatalog()).LoadAsync(culture, Ct);
        var renderer = new EmailTemplateRenderer(Options.Create(new EmailOptions { AppName = "ArquitecturaBase" }));
        var message = await renderer.RenderVerifyEmailCodeAsync("user@example.test", "715204", 10, profile, Ct);
        Assert.Contains(title, message.TextBody);
        Assert.Contains(subject, message.Subject);
        Assert.Contains("715204", message.TextBody);
    }

    [Theory]
    [InlineData("es-AR", "Tu código de acceso", "Usá este código")]
    [InlineData("en-US", "Your access code", "Use this code")]
    public async Task Login_and_signup_codes_render_the_approved_copy_in_the_selected_language(
        string culture, string title, string intro)
    {
        var profile = await new CultureProfiles(new JsonReferenceDataCatalog()).LoadAsync(culture, Ct);
        var renderer = new EmailTemplateRenderer(Options.Create(new EmailOptions { AppName = "Mi App" }));

        var login = await renderer.RenderLoginCodeAsync("user@example.test", "123456", 10, profile, Ct);
        var signup = await renderer.RenderSignupCodeAsync("user@example.test", "654321", 10, profile, Ct);

        Assert.Contains(title, login.TextBody);
        Assert.Contains(intro, login.TextBody);
        Assert.Contains("123456", login.Subject);
        Assert.Contains("654321", signup.Subject);
        Assert.Contains(title, signup.TextBody);
        Assert.Contains("654321", signup.TextBody);
        Assert.Contains($"<html lang=\"{culture[..2]}\">", login.HtmlBody);
    }

    [Fact]
    public async Task Code_is_html_escaped_and_never_returned_by_ToString()
    {
        var profile = await new CultureProfiles(new JsonReferenceDataCatalog()).LoadAsync("es-AR", Ct);
        var renderer = new EmailTemplateRenderer(Options.Create(new EmailOptions { AppName = "Mi App" }));

        var message = await renderer.RenderLoginCodeAsync("user@example.test", "<123&456>", 10, profile, Ct);

        Assert.Contains("&lt;123&amp;456&gt;", message.HtmlBody);
        Assert.DoesNotContain("<123&456>", message.HtmlBody);
        Assert.DoesNotContain("123", message.ToString());
    }

    [Fact]
    public async Task Notifications_follow_the_enabled_catalog_fallback_chain()
    {
        var catalog = new FallbackCatalog();
        var profile = await new CultureProfiles(catalog).LoadAsync("it-IT", Ct);
        var renderer = new EmailTemplateRenderer(Options.Create(new EmailOptions { AppName = "Mi App" }));

        var message = await renderer.RenderLoginCodeAsync("user@example.test", "123456", 10, profile, Ct);

        Assert.Contains("Your access code", message.HtmlBody);
        Assert.Equal("Your access code", NotificationTexts.Get("LoginCode.Title", profile));
    }

    [Fact]
    public async Task User_culture_prefers_enabled_account_then_organization_then_catalog_default()
    {
        var cultures = new UserCultureResolver(new JsonReferenceDataCatalog());

        Assert.Equal("en-US", (await cultures.ResolveAsync("en-US", "es-AR", Ct)).Entry.Code);
        Assert.Equal("en-US", (await cultures.ResolveAsync("de-DE", "en-US", Ct)).Entry.Code);
        Assert.Equal("es-AR", (await cultures.ResolveAsync(null, "de-DE", Ct)).Entry.Code);
    }

    [Fact]
    public async Task Account_notices_render_the_four_approved_email_templates_with_local_dates()
    {
        var profile = await new CultureProfiles(new JsonReferenceDataCatalog()).LoadAsync("es-AR", Ct);
        var renderer = new EmailTemplateRenderer(Options.Create(new EmailOptions { AppName = "ArquitecturaBase" }),
            CreateFormatter());
        const string zone = "America/Argentina/Buenos_Aires";
        var occurred = new DateTime(2026, 9, 27, 17, 35, 0, DateTimeKind.Utc);
        var scheduled = new DateTime(2026, 10, 27, 17, 35, 0, DateTimeKind.Utc);
        const string url = "https://example.test/login";

        var changed = await renderer.RenderAccountNoticeAsync("user@example.test",
            new AccountNotice.LoginMethodChanged(LoginMethodChange.Added, LoginMethodType.Phone, "+54 9 11 •••• 4521",
                occurred, zone, url)
            { RecipientName = "Lucía" }, profile, Ct);
        var requested = await renderer.RenderAccountNoticeAsync("user@example.test",
            new AccountNotice.DeletionRequested(occurred, scheduled, zone, url)
            { RecipientName = "Diego" }, profile, Ct);
        var cancelled = await renderer.RenderAccountNoticeAsync("user@example.test",
            new AccountNotice.DeletionCancelled(occurred, zone, url)
            { RecipientName = "Diego" }, profile, Ct);
        var deleted = await renderer.RenderAccountNoticeAsync("user@example.test",
            new AccountNotice.AccountDeleted { RecipientName = "Diego" }, profile, Ct);

        Assert.Equal("Agregaste un teléfono a tu cuenta", changed.Subject);
        Assert.Contains("Hola, Lucía. El 27/09/2026 a las 14:35 agregaste el teléfono", changed.TextBody);
        Assert.Contains("+54 9 11 •••• 4521", changed.TextBody);
        Assert.Contains(url, changed.HtmlBody);
        Assert.Equal("Pediste borrar tu cuenta", requested.Subject);
        Assert.Contains("Tu cuenta se borra el 27/10/2026.", requested.TextBody);
        Assert.Contains("Cancelaste el borrado de tu cuenta", cancelled.Subject);
        Assert.Contains("El 27/09/2026 a las 14:35 cancelaste el borrado", cancelled.TextBody);
        Assert.Equal("Tu cuenta fue borrada", deleted.Subject);
        Assert.Contains("Este correo ya no está asociado a ninguna cuenta.", deleted.TextBody);
    }

    [Theory]
    [InlineData("es-AR", "Revisá tus métodos de ingreso",
        "Hola, Lucía. Ya no sos miembro de Delta <Sur>. Tu cuenta de ArquitecturaBase sigue activa.",
        "Si entrabas con un correo administrado por Delta <Sur>, ya no te sirve. Agregá un correo personal u otro método de ingreso para no perder tu cuenta.",
        "Revisar mis métodos")]
    [InlineData("en-US", "Review your sign-in methods",
        "Hello, Lucía. You are no longer a member of Delta <Sur>. Your ArquitecturaBase account is still active.",
        "If you signed in with an email managed by Delta <Sur>, it no longer works. Add a personal email or another sign-in method so you don't lose your account.",
        "Review my methods")]
    public async Task Membership_end_notice_matches_the_approved_board_and_links_to_account(string cultureCode,
        string subject, string body, string managedEmail, string action)
    {
        var profile = await new CultureProfiles(new JsonReferenceDataCatalog()).LoadAsync(cultureCode, Ct);
        var renderer = new EmailTemplateRenderer(Options.Create(new EmailOptions { AppName = "ArquitecturaBase" }));
        var notice = new AccountNotice.ReviewLoginMethods("Delta <Sur>", "https://example.test/cuenta")
        { RecipientName = "Lucía" };

        var message = await renderer.RenderAccountNoticeAsync("other-method@example.test", notice, profile, Ct);

        Assert.Equal(subject, message.Subject);
        Assert.Contains(body, message.TextBody);
        Assert.Contains(managedEmail, message.TextBody);
        Assert.Contains($"{action}: https://example.test/cuenta", message.TextBody);
        Assert.Contains("Delta &lt;Sur&gt;", message.HtmlBody);
        Assert.DoesNotContain("Delta <Sur>", message.HtmlBody);
    }

    [Fact]
    public async Task Login_method_change_uses_the_three_approved_variants_and_escapes_personal_data()
    {
        var profile = await new CultureProfiles(new JsonReferenceDataCatalog()).LoadAsync("es-AR", Ct);
        var renderer = new EmailTemplateRenderer(Options.Create(new EmailOptions { AppName = "ArquitecturaBase" }),
            CreateFormatter());
        var occurred = new DateTime(2026, 9, 27, 17, 35, 0, DateTimeKind.Utc);
        const string zone = "America/Argentina/Buenos_Aires";
        const string url = "https://example.test/me?x=1&y=2";

        var removed = await renderer.RenderAccountNoticeAsync("user@example.test",
            new AccountNotice.LoginMethodChanged(LoginMethodChange.Removed, LoginMethodType.Email, "l***@delta.ejemplo.com",
                occurred, zone, url)
            { RecipientName = "Lucía" }, profile, Ct);
        var primary = await renderer.RenderAccountNoticeAsync("user@example.test",
            new AccountNotice.LoginMethodChanged(LoginMethodChange.Primary, LoginMethodType.Email, "l***@gmail.com",
                occurred, zone, url)
            { RecipientName = "Lucía" }, profile, Ct);

        Assert.Equal("Quitaste un correo de tu cuenta", removed.Subject);
        Assert.Contains("Ya no sirve para ingresar.", removed.TextBody);
        Assert.Equal("Cambiaste el método principal de tu cuenta", primary.Subject);
        Assert.Contains("Desde ahora, los avisos llegan ahí.", primary.TextBody);
        Assert.Contains("x=1&amp;y=2", removed.HtmlBody);
        Assert.DoesNotContain("x=1&y=2", removed.HtmlBody);
    }

    [Theory]
    [InlineData("es-AR", LoginMethodChange.Removed, "Quitaste un teléfono")]
    [InlineData("es-AR", LoginMethodChange.Primary, "Cambiaste el método principal")]
    [InlineData("en-US", LoginMethodChange.Removed, "You removed a phone")]
    [InlineData("en-US", LoginMethodChange.Primary, "You changed your primary")]
    public async Task Phone_removed_and_primary_notices_have_localized_email_copy(string code, LoginMethodChange change, string subject)
    {
        var culture = await new CultureProfiles(new JsonReferenceDataCatalog()).LoadAsync(code, Ct);
        var renderer = new EmailTemplateRenderer(Options.Create(new EmailOptions()), CreateFormatter());
        var message = await renderer.RenderAccountNoticeAsync("recipient@example.test",
            new AccountNotice.LoginMethodChanged(change, LoginMethodType.Phone, "•••• 4521", new DateTime(2026, 10, 8, 12, 0, 0, DateTimeKind.Utc),
                "America/Argentina/Buenos_Aires", "https://example.test/me"), culture, Ct);
        Assert.Contains(subject, message.Subject);
        Assert.Contains("•••• 4521", message.TextBody);
    }

    [Fact]
    public async Task Account_notices_translate_copy_and_local_format_to_english()
    {
        var profile = await new CultureProfiles(new JsonReferenceDataCatalog()).LoadAsync("en-US", Ct);
        var renderer = new EmailTemplateRenderer(Options.Create(new EmailOptions { AppName = "ArquitecturaBase" }),
            CreateFormatter());
        var occurred = new DateTime(2026, 9, 27, 17, 35, 0, DateTimeKind.Utc);

        var message = await renderer.RenderAccountNoticeAsync("user@example.test",
            new AccountNotice.DeletionCancelled(occurred, "America/Argentina/Buenos_Aires", "https://example.test/me")
            { RecipientName = "Diego" }, profile, Ct);

        Assert.Equal("You cancelled account deletion", message.Subject);
        Assert.Contains("Hello, Diego.", message.TextBody);
        Assert.Contains("at 2:35", message.TextBody);
        Assert.Contains("Go to My Account", message.TextBody);
    }

    [Theory]
    [InlineData("es-AR", "Alguien pidió recuperar tu cuenta",
        "Hola, Diego. El 27/09/2026 a las 14:35 alguien pidió recuperar tu cuenta de ArquitecturaBase y nos dio otro correo o teléfono para escribirle.",
        "Una persona de la plataforma revisa el pedido antes de cambiar algo. Si fuiste vos, no tenés que hacer nada.",
        "Si no fuiste vos, escribí a soporte@ejemplo.com.")]
    [InlineData("en-US", "Someone asked to recover your account",
        "someone asked to recover your ArquitecturaBase account and gave us another email address or phone number to contact them.",
        "A person from the platform reviews the request before changing anything. If it was you, you don't need to do anything.",
        "If it wasn't you, write to soporte@ejemplo.com.")]
    public async Task Recovery_request_notice_uses_the_approved_copy_without_button_or_new_method(string cultureCode,
        string subject, string first, string second, string note)
    {
        var profile = await new CultureProfiles(new JsonReferenceDataCatalog()).LoadAsync(cultureCode, Ct);
        var renderer = new EmailTemplateRenderer(Options.Create(new EmailOptions { AppName = "ArquitecturaBase" }),
            CreateFormatter());
        var requestedAtUtc = new DateTime(2026, 9, 27, 17, 35, 0, DateTimeKind.Utc);

        // Lienzo v89, Mensajes: «Recuperación: aviso a la cuenta».
        var message = await renderer.RenderAccountNoticeAsync("diego@example.test",
            new AccountNotice.RecoveryRequested(requestedAtUtc, "America/Argentina/Buenos_Aires")
            {
                RecipientName = "Diego",
                SupportEmail = Email.Create("soporte@ejemplo.com").Value,
            }, profile, Ct);

        Assert.Equal(subject, message.Subject);
        Assert.Contains(first, message.TextBody);
        Assert.Contains(second, message.TextBody);
        Assert.Contains(note, message.TextBody);
        Assert.DoesNotContain("<a href", message.HtmlBody);
        Assert.DoesNotContain("@example.test", message.TextBody);
    }

    [Theory]
    [InlineData("es-AR", "Hola.", "Hola, Ana Pérez.")]
    [InlineData("en-US", "Hello.", "Hello, Ana Pérez.")]
    public async Task Account_notice_uses_full_name_or_approved_anonymous_greeting(
        string cultureCode, string unnamedGreeting, string namedGreeting)
    {
        var profile = await new CultureProfiles(new JsonReferenceDataCatalog()).LoadAsync(cultureCode, Ct);
        var renderer = new EmailTemplateRenderer(Options.Create(new EmailOptions { AppName = "ArquitecturaBase" }),
            CreateFormatter());

        var unnamed = await renderer.RenderAccountNoticeAsync("user@example.test", new AccountNotice.AccountDeleted(),
            profile, Ct);
        var named = await renderer.RenderAccountNoticeAsync("user@example.test",
            new AccountNotice.AccountDeleted { RecipientName = "Ana Pérez" }, profile, Ct);

        Assert.Contains(unnamedGreeting, unnamed.TextBody);
        Assert.Contains(namedGreeting, named.TextBody);
    }

    /// <summary>
    /// Decisión 273: el nombre y el logo de «Nombre y correos» de Plataforma reemplazan a los de arranque en cada correo, y el
    /// remitente lo pone el canal al mandar, sin que viaje en la cola.
    /// </summary>
    [Fact]
    public async Task Email_uses_the_saved_app_name_logo_and_sender()
    {
        var profile = await new CultureProfiles(new JsonReferenceDataCatalog()).LoadAsync("es-AR", Ct);
        var settings = new BrandingReader(new PlatformBrandingRow("Nombre Nuevo", "Equipo Nuevo", "https://cdn.example.test/logo.png"));
        var renderer = new EmailTemplateRenderer(Options.Create(new EmailOptions { AppName = "Mi App" }), CreateFormatter(), settings);

        var login = await renderer.RenderLoginCodeAsync("user@example.test", "123456", 10, profile, Ct);
        var notice = await renderer.RenderAccountNoticeAsync("user@example.test", new AccountNotice.AccountDeleted(), profile, Ct);

        foreach (var message in new[] { login, notice })
        {
            Assert.Contains("Nombre Nuevo", message.TextBody);
            Assert.DoesNotContain("Mi App", message.HtmlBody + message.TextBody + message.Subject);
            Assert.Contains("<img src=\"https://cdn.example.test/logo.png\"", message.HtmlBody);
        }
        Assert.Contains("Nombre Nuevo", login.Subject);
        Assert.DoesNotContain("Equipo Nuevo", System.Text.Json.JsonSerializer.Serialize(login));

        var transport = new CapturingTransport();
        var receipt = await new EmailChannelSender(transport, settings)
            .SendWithReceiptAsync(System.Text.Json.JsonSerializer.Serialize(login), Ct);
        Assert.True(receipt.IsAccepted);
        using var mime = MimeMessageFactory.Create(transport.Sent!, new SmtpOptions { FromName = "Arranque", FromAddress = "no-reply@example.test" });
        Assert.Equal("Equipo Nuevo", Assert.IsType<MimeKit.MailboxAddress>(Assert.Single(mime.From)).Name);
    }

    [Fact]
    public async Task Email_is_not_sent_when_the_sender_name_cannot_be_read()
    {
        var transport = new CapturingTransport();
        var message = new EmailMessage("user@example.test", "Asunto", "<p>Hola</p>", "Hola");

        var receipt = await new EmailChannelSender(transport, new BrandingReader(null))
            .SendWithReceiptAsync(System.Text.Json.JsonSerializer.Serialize(message), Ct);

        Assert.Equal((OutboxAttemptOutcome.Retry, EmailChannelSender.NotSentCode), (receipt.Outcome, receipt.SafeCode));
        Assert.Null(transport.Sent);
    }

    /// <summary>Solo «Nombre y correos»; las demás lecturas de la configuración no se usan en estas pruebas.</summary>
    private sealed class BrandingReader(PlatformBrandingRow? branding) : IPlatformSettingsReader
    {
        public Task<PlatformBrandingRow> FindBrandingAsync(CancellationToken cancellationToken) =>
            branding is null ? throw new InvalidOperationException("The settings are unavailable.") : Task.FromResult(branding);

        public Task<PlatformSettingsRow?> FindAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PlatformRateLimits?> FindRateLimitsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IdentityRetentionPeriods> FindRetentionPeriodsAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<OutboxValidityResponse> FindOutboxValidityAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class CapturingTransport : IEmailTransport
    {
        public EmailMessage? Sent { get; private set; }

        public Task<EmailSendOutcome> SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            Sent = message;
            return Task.FromResult(EmailSendOutcome.Sent);
        }
    }

    private static DisplayFormatter CreateFormatter()
    {
        var catalog = new JsonReferenceDataCatalog();
        return new DisplayFormatter(catalog, catalog, catalog, catalog, catalog,
            new LibPhoneNumberDisplayFormatter(), new TimeZoneService(TimeProvider.System), TimeProvider.System);
    }

    private sealed class FallbackCatalog : ICultureCatalog
    {
        private readonly ICultureCatalog _source = new JsonReferenceDataCatalog();

        public async Task<IReadOnlyList<CultureCatalogEntry>> ListAsync(CancellationToken cancellationToken)
        {
            var rows = await _source.ListAsync(cancellationToken);
            return [.. rows, rows.Single(row => row.Code == "en-US") with
            {
                Code = "it-IT", LanguageCode = "it", CountryCode = "IT",
                FallbackCulture = "en-US", IsDefault = false,
            }];
        }

        public async Task<CultureCatalogEntry?> FindAsync(string code, CancellationToken cancellationToken) =>
            (await ListAsync(cancellationToken)).FirstOrDefault(row =>
                string.Equals(row.Code, code, StringComparison.OrdinalIgnoreCase));
    }
}
