# Teléfonos

**Regla:** un teléfono se guarda y viaja **siempre en E.164** (`+5491123456789`), como el value object `PhoneNumber`. Lo que escribe la persona lo interpreta **el backend** con `IPhoneNumberParser` (libphonenumber), a partir del país elegido.

## Cómo se hace
1. **Entrada:** `{ "phone": { "country": "AR", "number": "11 2345-6789" } }`, un `PhoneInputHttpRequest` con el país en ISO 3166-1 alfa-2. Si el número ya viene con `+`, el país se ignora.
2. **País:** `ValidCountry()` lo controla contra `ICountryCatalog`; el selector se llena con `GET /api/reference-data`.
3. **Servicio:** `phoneParser.Parse(country, number, PhoneUsage.X)` devuelve `Result<PhoneNumber>`, y el error va al campo con `FieldErrors.On`: `Users.Phone.Invalid` o `Users.Phone.NotMobile`.
4. **Salida (JSON):** el E.164 como texto; el país no se manda, sale del número.

```csharp
var phone = phoneParser.Parse(request.ContactPhoneCountry, request.ContactPhoneNumber, PhoneUsage.Any);
if (phone.IsFailure) return FieldErrors.On(phone.Error, "contactPhone");
return phone.Value;
```
### Qué uso pedir
- `PhoneUsage.Any`: fijo o celular (datos de contacto, empresas, página pública).
- `PhoneUsage.Mobile`: solo celular (ingreso y registro con teléfono, teléfono de la cuenta).
- `PhoneUsage` no nombra WhatsApp. Qué países acepta WhatsApp lo decide el módulo: [modulos](modulos.md).
### Casos especiales
- **Argentina:** si a un celular le falta el 9, o viene con 0 o 15, el parser lo completa; se guarda siempre `+549…`. Mandar a Meta sin el 9 es una opción del módulo (`SendArgentineMobilesWithoutNine`), no un dato guardado.
- **Un número que manda Meta** (webhook, Graph API, número del canal) se lee solo con `WhatsAppMetaPhone` del módulo.
- **Buscar por teléfono:** se normaliza lo buscado con el mismo parser y se busca por el E.164.
### En la base
- Siempre E.164. Una propiedad `PhoneNumber` se mapea sola con `PhoneNumberConvention`, como `varchar(16)` (`PhoneNumber.MaxLength`).
- Los teléfonos de una cuenta viven solo en `identity.LoginMethods` (`Type = Phone`), **únicos en todo el sistema** por el índice `(Type, Value)` de los verificados ([multitenancy.md §12](../architecture/multitenancy.md#12-caché-locks-unicidad)).
- `AspNetUsers.PhoneNumber` es una copia del método principal, sin índice único, que mantiene el servicio de métodos de ingreso.
### Mostrar y enmascarar
- **Correo y WhatsApp:** `ctx = await DisplayFormatter.CreateAsync(culture, timeZone)` y `await FormatPhoneAsync(phone, ctx)`: nacional si el país coincide con la cultura, internacional si no, igual que `PhoneText` del front. `format-cases.json` fija el texto exacto.
- **Logs, avisos y auditoría:** siempre `PersonalDataMask.Phone` (`•••• 6789`), que deja solo los últimos cuatro dígitos.

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Un teléfono como `string` crudo en Domain o en una entidad | se saltea el E.164 | `PhonePropertyTests` |
| Guardar el número con espacios, guiones, `0` o `15`, o sin `+país` | el mismo número no se reconoce | `PhoneNumber.Create` (solo acepta E.164) |
| Guardar el país aparte del número | sale del número | la revisión (ningún test) |
| Validar con una expresión regular propia | lo decide libphonenumber | la revisión (ningún test) |
| Emojis de banderas | en Windows no se ven | la revisión (ningún test) |
| Loguear un número completo | es un dato personal | la revisión (ningún test) |
| Un `PhoneUsage` o un error del núcleo que nombre WhatsApp | el núcleo no conoce los módulos | `CoreTextsNeutralTests` (los textos), la revisión |
| Una lista de países o prefijos escrita a mano | salen de los datos de referencia | `ReferenceDataHardcodeTests` |

| Excepción | Dónde | Motivo |
|---|---|---|
| `PhoneNumber` como `string` | `ApplicationUser` (Identity) | la copia que hereda `IdentityUser`; la declara `PhonePropertyTests` |
## Copiá de
- `Domain/ValueObjects/PhoneNumber.cs`, que solo verifica el E.164 · `Infrastructure/Phones/LibPhoneNumberParser.cs`, el parser con `PhoneUsage` · `Infrastructure/Phones/LibPhoneNumberDisplayFormatter.cs`, la presentación
## Lo verifica
- `PhonePropertyTests` (E18): ningún teléfono persiste como `string` crudo fuera de la copia de Identity.
- `PhoneNumberTests` (E1): el value object acepta solo E.164.
- `LibPhoneNumberParserTests` (E3): lo que escribe la persona, por país y por uso, incluido el 9 de Argentina.
- `DisplayFormatterTests` (E1): el formato nacional e internacional de `format-cases.json`.
## Detalle
El componente y el formato en pantalla: [ficha del front](../../../ArquitecturaBaseMutitenantFront/docs/rules/telefonos.md) · [backend.md §20](../architecture/backend-datos.md#20-reglas-de-datos-que-se-aplican-solas)
