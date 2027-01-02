---
title: "Teléfonos"
icon: "phone"
---

<Info>
**Regla:** Para interpretar el texto de entrada usá `IPhoneNumberParser` con país y uso. El resultado se guarda como `PhoneNumber` y se devuelve en E.164 (`+5491123456789`).
</Info>

**Qué se hace con un teléfono hasta guardarlo:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["La persona elige el país y escribe el número"] --> B["Se comprueba el país contra el catálogo"]
  B -->|"No sirve"| D["Error en el campo"]
  B -->|"Sirve"| C["Se interpreta según para qué se pide"]
  C -->|"No vale o falta celular"| D
  C -->|"Vale"| E["Se guarda en formato internacional (+54…)"]
```

## Cómo se hace
1. **Entrada.** `{ "phone": { "country": "AR", "number": "11 2345-6789" } }` es un ejemplo con país ISO 3166-1 alfa-2. Con `+` el parser determina la región por el prefijo. El contrato puede exigir igualmente un país válido.
2. **País:** `ValidCountry()` lo controla contra `ICountryCatalog`; el selector se llena con `GET /api/reference-data`.
3. **Servicio:** `phoneParser.Parse(country, number, PhoneUsage.X)` devuelve `Result<PhoneNumber>`, y el error va al campo con `FieldErrors.On`: `Users.Phone.Invalid` o `Users.Phone.NotMobile`.
4. **Salida (JSON)**. Devolvé el E.164 como texto. El país elegido para interpretar la entrada no acredita residencia y un prefijo internacional puede ser compartido.

```csharp
var phone = phoneParser.Parse(request.ContactPhoneCountry, request.ContactPhoneNumber, PhoneUsage.Any);
if (phone.IsFailure) return FieldErrors.On(phone.Error, "contactPhone");
return phone.Value;
```
### Qué uso pedir
- `PhoneUsage.Any`: fijo o celular (datos de contacto, empresas, página pública).
- `PhoneUsage.Mobile` para el teléfono de la cuenta. Admite celular o un número que la biblioteca clasifica como fijo o celular indistintamente.
- `PhoneUsage` no nombra WhatsApp. Qué países acepta WhatsApp lo decide el módulo: [Módulos que se sacan](/rules/modulos).
### Casos especiales
- **Argentina.** Con `Any`, `11 4321 5678` se interpreta como fijo. Con `Mobile`, el parser prueba agregar el 9 y acepta la variante si es un celular válido. `SendArgentineMobilesWithoutNine` solo afecta el envío a Meta.
- **Un número que manda Meta** (webhook, Graph API, número del canal) se lee solo con `WhatsAppMetaPhone` del módulo.
- **Buscar por teléfono:** se normaliza lo buscado con el mismo parser y se busca por el E.164.
### En la base
- Siempre E.164. Una propiedad `PhoneNumber` se mapea sola con `PhoneNumberConvention`, como `varchar(16)` (`PhoneNumber.MaxLength`).
- Los teléfonos de una cuenta viven solo en `identity.LoginMethods` (`Type = Phone`), **únicos en todo el sistema** por el índice `(Type, Value)` de los verificados ([multitenancy.md §12](/architecture/multitenancy#12-caché-locks-unicidad)).
- `AspNetUsers.PhoneNumber` es una copia del método principal, sin índice único, que mantiene el servicio de métodos de ingreso.
- **Avisos al teléfono de una cuenta.** La última autorización debe comprobar juntos el permiso de recibir el aviso y el vínculo verificado del número exacto con la cuenta destinataria. Si se retiró, se reemplazó o pertenece a otra cuenta, descartá el envío, tanto con texto como con plantilla. Tampoco envíes si el permiso se pierde al comprobar el número. El [control 17](/guides/reglas-del-cambio) ejecuta estos casos de `WhatsAppServiceNoticeTests` con un transporte simulado.

### Mostrar y enmascarar
- **Correo y WhatsApp:** `ctx = await DisplayFormatter.CreateAsync(culture, timeZone)` y `await FormatPhoneAsync(phone, ctx)`: nacional si el país coincide con la cultura, internacional si no, igual que `PhoneText` del front. `format-cases.json` fija el texto exacto.
- **Logs, avisos y auditoría:** siempre `PersonalDataMask.Phone` (`•••• 6789`), que deja solo los últimos cuatro dígitos.

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Un teléfono como `string` crudo en Domain o en una entidad | se saltea el E.164 | [arnés del cambio](/guides/reglas-del-cambio) en Domain e Infrastructure.Identity y `PhonePropertyTests` también en entidades EF |
| Interpretar texto de entrada solo con `PhoneNumber.Create` | tras recortar bordes solo verifica `+` y de 8 a 15 dígitos ASCII sin cero inicial | el arnés avisa ante llamadas directas con datos del pedido en Application |
| Guardar el país de entrada solo para volver a interpretar el teléfono ya normalizado | el E.164 permite usar el número. La residencia es un dato independiente | el arnés avisa por propiedades como `PhoneCountryCode` en entidades. `PhonePropertyTests` controla el tipo. Revisá para qué se guarda el país |
| Validar con una expresión regular propia | lo decide libphonenumber | el arnés avisa ante usos de `Regex.IsMatch` o `PhoneNumberUtil` en Application |
| Emojis de banderas en teléfonos | pueden verse como letras en lugar de la bandera | el arnés del front frena pares de indicadores regionales en literales de teléfono. `countries.test.ts` y `CountryFlag.failure.test.tsx` comprueban la carga del SVG y su respaldo |
| Loguear un número completo | es un dato personal | `WhatsAppWebhookReaderTests` inspecciona los mensajes y campos estructurados del webhook. Revisá los demás destinos de log |
| Un `PhoneUsage` o un error del núcleo que nombre WhatsApp | el núcleo no conoce los módulos | `CoreTextsNeutralTests` (los textos), la revisión |
| Una lista de países o prefijos escrita a mano | salen de los datos de referencia | `ReferenceDataHardcodeTests` |

| Excepción | Dónde | Motivo |
|---|---|---|
| `PhoneNumber` como `string` | `ApplicationUser` (Identity) | la copia que hereda `IdentityUser`; la declara `PhonePropertyTests` |
## Copiá de
- `Domain/ValueObjects/PhoneNumber.cs`, que solo verifica el E.164 · `Infrastructure/Phones/LibPhoneNumberParser.cs`, el parser con `PhoneUsage` · `Infrastructure/Phones/LibPhoneNumberDisplayFormatter.cs`, la presentación
## Lo verifica
- `PhonePropertyTests` revisa propiedades de instancia terminadas en `Phone` o `PhoneNumber`, incluso privadas o heredadas. `PhoneNumberId` identifica un recurso externo.
- `PhoneNumberTests`: el value object acepta solo E.164.
- `LibPhoneNumberParserTests`: lo que escribe la persona, por país y por uso, incluido el 9 de Argentina.
- `DisplayFormatterTests`: el formato nacional e internacional de `format-cases.json`.
## Detalle
El componente y el formato en pantalla: [ficha del front](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/../ArquitecturaBaseMutitenantFront/docs/rules/telefonos.md) · [backend.md §20](/architecture/backend-datos#20-reglas-de-datos-que-se-aplican-solas)
