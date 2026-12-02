using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.WhatsApp;

/// <summary>C14 de la E12: un contacto sin nombre toma el de su perfil de WhatsApp una sola vez.</summary>
public sealed class WhatsAppCustomerTests
{
    private static readonly DateTime Now = new(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void A_contact_without_a_name_takes_the_profile_name_only_once()
    {
        var customer = WhatsAppCustomer.Create(PhoneNumber.Create("+5491134567890").Value, Now);
        Assert.False(customer.TakeProfileName(null, Now));
        Assert.Null(customer.ProfileNameTakenAtUtc);
        Assert.True(customer.TakeProfileName("Ana Pérez", Now));
        Assert.Equal(("Ana Pérez", Now), (customer.Name, customer.ProfileNameTakenAtUtc));
        customer.Rename(null);
        Assert.False(customer.TakeProfileName("Anita", Now.AddDays(1)));
        Assert.Equal((null, Now), (customer.Name, customer.ProfileNameTakenAtUtc));
    }

    [Fact]
    public void A_name_set_by_a_person_is_never_replaced_and_the_profile_counts_as_taken()
    {
        var customer = WhatsAppCustomer.Create(PhoneNumber.Create("+5491134567890").Value, Now);
        customer.Rename("Ana de Ventas");
        Assert.False(customer.TakeProfileName("Anita", Now));
        Assert.Equal(("Ana de Ventas", Now), (customer.Name, customer.ProfileNameTakenAtUtc));
    }

    [Fact]
    public void A_name_a_person_emptied_before_the_profile_arrived_is_not_filled_again()
    {
        // Un contacto con nombre (de antes de la E12 o de una importación) que todavía no tomó el perfil.
        var customer = WhatsAppCustomer.Create(PhoneNumber.Create("+5491134567890").Value, Now);
        customer.Rename("Ana de Ventas");
        customer.RenameByPerson(null, Now);

        Assert.False(customer.TakeProfileName("Anita", Now.AddDays(1)));
        Assert.Equal((null, Now), (customer.Name, customer.ProfileNameTakenAtUtc));
    }

    [Fact]
    public void Saving_the_card_without_touching_the_empty_name_still_lets_the_profile_fill_it()
    {
        var customer = WhatsAppCustomer.Create(PhoneNumber.Create("+5491134567890").Value, Now);
        customer.RenameByPerson(null, Now);

        Assert.Null(customer.ProfileNameTakenAtUtc);
        Assert.True(customer.TakeProfileName("Ana Pérez", Now.AddDays(1)));
        Assert.Equal("Ana Pérez", customer.Name);
    }

    /// <summary>KAN-13: vincular la cuenta se ofrece una vez por titular del número, no una vez por contacto.</summary>
    [Fact]
    public void The_account_link_is_offered_once_per_owner_of_the_number()
    {
        var customer = WhatsAppCustomer.Create(PhoneNumber.Create("+5491134567890").Value, Now);
        Assert.True(customer.LinkOfferPendingFor(Now.AddDays(-1)));
        Assert.True(customer.LinkOfferPendingFor(null));

        customer.MarkLinkOffered(Now);
        // El mismo titular, que verificó el teléfono antes de la oferta, no la recibe de nuevo.
        Assert.False(customer.LinkOfferPendingFor(Now.AddDays(-1)));
        Assert.False(customer.LinkOfferPendingFor(null));
        // Quien verificó el número después (un número reciclado) sí la recibe, una vez.
        Assert.True(customer.LinkOfferPendingFor(Now.AddDays(2)));
        customer.MarkLinkOffered(Now.AddDays(3));
        Assert.Equal(Now.AddDays(3), customer.LinkOfferedAtUtc);
        Assert.False(customer.LinkOfferPendingFor(Now.AddDays(2)));

        // La fecha de la oferta nunca retrocede.
        customer.MarkLinkOffered(Now.AddDays(1));
        Assert.Equal(Now.AddDays(3), customer.LinkOfferedAtUtc);
    }

    /// <summary>KAN-52: Meta no garantiza el orden; la respuesta a promociones escrita antes de una baja no la pisa.</summary>
    [Fact]
    public void A_promotions_answer_written_before_an_opt_out_that_was_processed_first_changes_nothing()
    {
        var customer = WhatsAppCustomer.Create(PhoneNumber.Create("+5491134567890").Value, Now);
        Assert.True(customer.ChangeConsent(WhatsAppConsent.Unsubscribed, WhatsAppConsentSource.Unsubscribe, Now));

        Assert.False(customer.AnswerPromotions(true, Now.AddSeconds(-30), Now.AddMinutes(1)));
        Assert.False(customer.AnswerPromotions(false, Now, Now.AddMinutes(1)));
        Assert.Equal((WhatsAppConsent.Unsubscribed, WhatsAppConsentSource.Unsubscribe, Now),
            (customer.Consent, customer.ConsentSource, customer.ConsentChangedAtUtc));

        // Escrita después de la baja, sí vuelve a aceptar.
        Assert.True(customer.AnswerPromotions(true, Now.AddSeconds(30), Now.AddMinutes(1)));
        Assert.Equal((WhatsAppConsent.Accepted, WhatsAppConsentSource.Bot), (customer.Consent, customer.ConsentSource));
    }
}
