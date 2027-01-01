namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>El menú de Plataforma solo ofrece las organizaciones accesibles desde la cuenta verificada.</summary>
public sealed partial class IdentityAccessTests
{
    static partial void ContributeHelpdeskGlobalAccessReaders(List<string> readers)
    {
        // S7. La lista de accesos da candidatos. En cada uno se revalidan permiso y período.
        // HelpdeskChatDeliveryTests.Two_replicas_recover_one_private_order_without_exposing_the_description_or_the_photo.
        readers.Add("ArquitecturaBaseMultitenant.Application/Modules/Helpdesk/Services/HelpdeskChatRouteResolver.cs");
    }
}
