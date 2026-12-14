using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

/// <summary>
/// Un contacto de la organización: un número que le escribió o que se importó, con sus etiquetas y si acepta promociones,
/// con el origen y la fecha de ese dato (ADR 0038). Sin «Sí» queda «Sin respuesta» y no recibe difusiones.
/// </summary>
public sealed class WhatsAppCustomer : Entity, ITenantOwned, IVersioned, IGrowsWithoutBound
{
    private readonly List<string> tags = [];
    private WhatsAppCustomer() { }
    public Guid TenantId { get; private set; }
    public uint Version { get; private set; }
    public string WaId { get; private set; } = string.Empty;
    public string? Name { get; private set; }
    public IReadOnlyCollection<string> Tags => tags.AsReadOnly();
    public WhatsAppConsent Consent { get; private set; } = WhatsAppConsent.NoAnswer;
    public WhatsAppConsentSource? ConsentSource { get; private set; }
    public DateTime? ConsentChangedAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? LastConversationAtUtc { get; private set; }
    /// <summary>Cuándo el bot le preguntó por promociones: lo hace una sola vez por contacto.</summary>
    public DateTime? PromotionsAskedAtUtc { get; private set; }
    /// <summary>
    /// Cuándo el bot le ofreció vincular la conversación con su cuenta (D2): una vez por titular del número, no por contacto
    /// (KAN-13), así la persona que recibe un número reciclado también la recibe.
    /// </summary>
    public DateTime? LinkOfferedAtUtc { get; private set; }
    /// <summary>
    /// Cuándo la entrada le ofreció el nombre de su perfil de WhatsApp (C14 de la E12): una sola vez, así un nombre que una
    /// persona cambió o vació no se vuelve a llenar.
    /// </summary>
    public DateTime? ProfileNameTakenAtUtc { get; private set; }

    public static WhatsAppCustomer Create(PhoneNumber waId, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(waId);
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        return new WhatsAppCustomer { WaId = waId.Value, CreatedAtUtc = nowUtc };
    }

    public void Rename(string? name)
    {
        if (name?.Length > TextLimits.PersonDisplayName) throw new ArgumentException("The name is too long.", nameof(name));
        Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
    }

    /// <summary>
    /// Una persona cambia el nombre en la ficha. Si lo cambió o lo vació, el del perfil ya no lo vuelve a llenar (C14); si lo dejó
    /// igual (editó solo las etiquetas o el consentimiento), el contacto sin nombre todavía puede tomar el del perfil.
    /// </summary>
    public void RenameByPerson(string? name, DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        var before = Name;
        Rename(name);
        if (!string.Equals(before, Name, StringComparison.Ordinal)) ProfileNameTakenAtUtc ??= nowUtc;
    }

    public void ReplaceTags(IEnumerable<string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var next = values.Select(value => value.Trim()).Where(value => value.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (next.Length > WhatsAppFeature.MaxContactTags || next.Any(value => value.Length > WhatsAppTextLimits.Tag))
            throw new ArgumentException("Too many or too long tags.", nameof(values));
        tags.Clear();
        tags.AddRange(next);
    }

    public void AddTag(string tag) => ReplaceTags([.. tags, tag]);

    /// <summary>Cambia el consentimiento con su origen; repetir el mismo valor no cambia la fecha.</summary>
    public bool ChangeConsent(WhatsAppConsent consent, WhatsAppConsentSource source, DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        if (Consent == consent && ConsentSource is not null) return false;
        Consent = consent; ConsentSource = source; ConsentChangedAtUtc = nowUtc;
        return true;
    }

    /// <summary>
    /// La respuesta a la pregunta del bot por promociones, con la hora en que la escribió. Meta no garantiza el orden: una baja
    /// del mismo momento o posterior que se procesó antes queda como está, como tampoco la pisa la importación. Devuelve si
    /// cambió.
    /// </summary>
    public bool AnswerPromotions(bool accepted, DateTime answeredAtUtc, DateTime nowUtc)
    {
        if (answeredAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(answeredAtUtc));
        if (Consent == WhatsAppConsent.Unsubscribed && ConsentChangedAtUtc >= answeredAtUtc) return false;
        return ChangeConsent(accepted ? WhatsAppConsent.Accepted : WhatsAppConsent.Declined, WhatsAppConsentSource.Bot, nowUtc);
    }

    /// <summary>
    /// Una fila de la importación: completa el nombre y suma las etiquetas (hasta el tope); con «Sí» acepta promociones, salvo
    /// que se haya dado de baja; sin «Sí», un contacto sin dato queda «Sin respuesta» con origen Import.
    /// </summary>
    public void Import(string? name, IEnumerable<string> tags, bool acceptsPromotions, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(tags);
        if (!string.IsNullOrWhiteSpace(name)) Rename(name);
        ReplaceTags([.. this.tags.Concat(tags.Select(value => value.Trim())).Where(value => value.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(WhatsAppFeature.MaxContactTags)]);
        if (acceptsPromotions) { if (Consent != WhatsAppConsent.Unsubscribed) ChangeConsent(WhatsAppConsent.Accepted, WhatsAppConsentSource.Import, nowUtc); }
        else if (ConsentSource is null) ChangeConsent(WhatsAppConsent.NoAnswer, WhatsAppConsentSource.Import, nowUtc);
    }

    /// <summary>
    /// El primer nombre de perfil que llega completa el nombre si no tiene; si ya tiene uno, no lo pisa. En los dos casos
    /// queda tomado, y los siguientes no cambian nada. Devuelve si completó el nombre.
    /// </summary>
    public bool TakeProfileName(string? profileName, DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        if (ProfileNameTakenAtUtc is not null || string.IsNullOrWhiteSpace(profileName)) return false;
        ProfileNameTakenAtUtc = nowUtc;
        if (Name is not null) return false;
        Rename(profileName);
        return true;
    }

    /// <summary>
    /// Si al titular de hoy todavía no se le ofreció vincular (D2, KAN-13): nunca se ofreció, o se ofreció antes de que él
    /// verificara el teléfono, así que fue para otra persona (un número reciclado) o para él antes de quitarlo y volver a
    /// sumarlo. Sin titular verificado, solo si nunca se ofreció.
    /// </summary>
    public bool LinkOfferPendingFor(DateTime? ownerVerifiedAtUtc) =>
        LinkOfferedAtUtc is null || ownerVerifiedAtUtc is { } verifiedAtUtc && LinkOfferedAtUtc < verifiedAtUtc;

    /// <summary>La oferta de hoy; nunca retrocede.</summary>
    public void MarkLinkOffered(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        if (LinkOfferedAtUtc is null || nowUtc > LinkOfferedAtUtc) LinkOfferedAtUtc = nowUtc;
    }

    public void MarkPromotionsAsked(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        PromotionsAskedAtUtc ??= nowUtc;
    }

    public void RecordConversation(DateTime occurredAtUtc)
    {
        if (occurredAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(occurredAtUtc));
        if (LastConversationAtUtc is null || occurredAtUtc > LastConversationAtUtc) LastConversationAtUtc = occurredAtUtc;
    }
}
