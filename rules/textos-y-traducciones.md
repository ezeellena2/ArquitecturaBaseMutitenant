---
title: "Textos y traducciones"
icon: "languages"
---

<Info>
**Regla:** todo texto del sistema que ve una persona sale de resources, en **es** (neutral) y en **en**. La cultura (`es-AR`, `en-US`) define el idioma y el formato.
</Info>

## Cómo se hace
1. Sumar la clave al `.resx` del tema y a su `.en.resx`. El núcleo usa `Application/Resources/` y cada módulo usa sus propios recursos. Los argumentos pueden cambiar de orden y formato. Conservá los mismos nombres e índices en ambos idiomas. `{{0}}` es texto literal.
2. Leerla con el envoltorio `<Tema>Texts` del mismo archivo (`ErrorTexts`, `ValidationTexts`, `FormattingTexts`…), nunca con `IStringLocalizer`.
3. Claves: un error usa su código (`Roles.Role.HasUsers`) y `Title.<ErrorType>`; un permiso, `Permission.<código>`; una acción de auditoría, `AuditAction.<código>`.
4. Identificadores, logs y mensajes de excepción, en inglés.

```csharp
public static class ErrorTexts
{
    internal static ResourceManager ResourceManager { get; } =
        new("ArquitecturaBaseMultitenant.Application.Resources.Errors", typeof(ErrorTexts).Assembly);
    public static string? Find(string key) => ResourceManager.GetString(key, CultureInfo.CurrentUICulture);
    public static string Get(string key) => Find(key) ?? key;
}
```
### Qué cultura se usa
- **En una petición:** la de `Accept-Language`, si está habilitada en `ICultureCatalog`.
- **En segundo plano** (correo, WhatsApp), explícita: la de la cuenta; si no hay, la de la organización; si no, la predeterminada.
- **En el Asistente**, el turno y su monitor fijan `CurrentUICulture` en su flujo asíncrono según la cuenta revalidada. Conservá los valores globales del proceso.
- **Caída de idioma:** `CultureProfiles` exige que la pedida y cada `FallbackCulture` estén habilitadas y termina en la predeterminada; `FormattingTexts` sigue la misma cadena, sin la caída implícita del ICU del host.
### Lo que no es texto de interfaz
- **Términos y privacidad:** su texto está en `platform.LegalDocumentContents`, una fila por cultura ([Datos personales](/rules/datos-personales)).
- **Monedas, países, zonas y tipos fiscales:** son datos de referencia traducidos ([Monedas, países y zonas](/rules/datos-de-referencia)).
- **Lo que crea una organización** (formularios, catálogos, opciones, datos de las personas): se guarda tal como lo escribió, sin traducciones; el idioma cambia solo los textos del sistema que lo rodean ([Formularios](/features/formularios)).
### Módulos
- **El núcleo no nombra a un módulo:** ningún texto de `Application/Resources` dice «WhatsApp» ni «asistente»; un aviso del núcleo dice «teléfono» u «otro método de ingreso».
- Los textos de un módulo viven en sus resources y llegan por un puerto: `IErrorTextSource` para errores, `IAuditTextSource` para auditoría (`Application/Interfaces/Integrations/Localization`).
- `ProblemDetailsMapper` busca primero en los textos del núcleo y después en los aportes; `FieldErrors.On` deja la clave si no es del núcleo, para que la Api la traduzca sin conocer el módulo.
### Estilo
- Español rioplatense con voseo («Ingresá», «Revisá»).
- Las tres que más se equivocan: «Organización», nunca «tenant»; «Dar de baja» y «Reactivar», nunca «Deshabilitar» ni «Activar»; «Borrar», nunca «Eliminar».
- El vocabulario completo: [ficha del front](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/../ArquitecturaBaseMutitenantFront/docs/rules/textos-y-traducciones.md) y el tablero «Palabras» del [lienzo](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/../ArquitecturaBaseMutitenantFront/docs/design/lienzo/README.md).

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Un literal visible o usar `IStringLocalizer` | se pierde el circuito de traducción del tema | el [arnés del cambio](/guides/reglas-del-cambio) detecta `IStringLocalizer` y los literales en `WithMessage`. Los otros literales requieren revisión |
| Una clave en un solo idioma, o argumentos distintos entre idiomas | el otro idioma muestra la clave o falla al formatear | el arnés compara las claves agregadas, editadas y retiradas en los pares de recursos de Application y Api. `ResourceParityTests` comprueba las familias registradas de Application |
| Sustituir el código de un enum por su traducción en la API | el back manda el valor (`"Active"`) y el front lo traduce | `EnumAndOffsetJsonTests` confirma el mismo nombre en español e inglés. Revisá los campos que se construyen manualmente |
| Tuteo, «tenant» o una palabra retirada en un resource | rompe el estilo del producto | el arnés frena «tenant» visible en ambos idiomas y respeta nombres como `{TenantName}`. `VoseoTests` y `RetiredWordsTests` revisan el vocabulario en Application |
| Un texto del núcleo que nombra a un módulo | queda colgado al quitar el módulo | `CoreTextsNeutralTests` |

| Excepción | Dónde | Motivo |
|---|---|---|
| Áreas, nombres y descripciones de los permisos de los módulos | `Permissions.resx` | el catálogo de permisos es del núcleo; la declara `CoreTextsNeutralTests` |
## Copiá de
- `Application/Resources/ErrorTexts.cs` · `Application/Resources/Errors.resx`
## Lo verifica
- `ResourceParityTests` compara las claves y los argumentos de los recursos del núcleo que enumera y de los módulos instalados en Application.
- `ErrorCodeTests`: cada código de error, también de un módulo, tiene su texto en los dos idiomas.
- `VoseoTests` y `RetiredWordsTests` controlan el tuteo, «tenant» y las palabras retiradas («Deshabilitar», «Eliminar») en los recursos del núcleo y los módulos.
- `AssistantTurnRevocationTests` compara textos y fuentes faltantes con la campana en ambos idiomas y verifica el aislamiento entre cuentas. Revisá en pantalla la redacción final.
- `CoreTextsNeutralTests`: ningún resource del núcleo nombra a un módulo, salvo los permisos del catálogo.
- `WhatsAppErrorLocalizationTests`: el error de un módulo sale traducido por su puerto.
## Detalle
[backend.md §12](/architecture/backend-datos#12-idioma-traducciones-y-resources)
