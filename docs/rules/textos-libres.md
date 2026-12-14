# Nombres y textos libres

**Regla:** todo texto que entra a la API se **limpia solo**: sin espacios en los bordes, en Unicode NFC y sin invisibles peligrosos. Cada campo declara además su **tipo de texto**, que fija su largo y si se colapsan los espacios, con constantes que comparten la base, el validador y el front.

## Cómo se hace
1. **Nivel 1, automático:** el resolver de `JsonConfiguration` aplica `NormalizedStringJsonConverter` a cada `string` de los contratos de entrada (`*HttpRequest` y sus partes `*HttpInput`), que llama a `TextNormalizer.Clean`.
2. **Nivel 2, por tipo:** el validador usa la regla del tipo y la configuración EF, la constante de `Domain/Common/TextLimits.cs` (`HasMaxLength(TextLimits.PersonName)`).
3. El servicio recibe el texto ya limpio y no lo vuelve a limpiar.

| Tipo | Regla de validación | Largo | Espacios internos |
|---|---|---|---|
| Nombre de persona | `PersonName()` | `TextLimits.PersonName` (100) | se colapsan |
| Nombre de organización o empresa | `OrganizationName()` | `TextLimits.OrganizationName` (120) | se colapsan |
| Nombre de rol o de un catálogo | `ShortName()` | `TextLimits.ShortName` (60) | se colapsan |
| Descripción | `Description()` | `TextLimits.Description` (500) | se mantienen, con sus saltos de línea |
| Nota o comentario largo | `LongText()` | `TextLimits.LongText` (4000) | se mantienen |
### Qué hace `TextNormalizer.Clean`
- Recorta los bordes y normaliza a NFC.
- Saca los controles Unicode, salvo `\n` y `\t`, y una lista cerrada de invisibles: soft hyphen (`U+00AD`), marca árabe (`U+061C`), zero-width space (`U+200B`), marcas de dirección (`U+200E`, `U+200F`, `U+202A`–`U+202E`, `U+2066`–`U+2069`), word joiner (`U+2060`) y BOM (`U+FEFF`).
- Conserva ZWNJ (`U+200C`) y ZWJ (`U+200D`), que necesitan algunas escrituras y los emojis compuestos.
- Conserva los espacios y saltos internos; el colapso de espacios lo hace solo `TextNormalizer.CleanName`, para los tres tipos de nombre.
- Un texto que queda vacío pasa a `null`.
### Otros bordes de entrada
- **Listas de textos** (`IReadOnlyList<string>`, `IReadOnlyCollection<string>`): `NormalizedStringListJsonConverter` limpia cada una; la que queda vacía pasa a `""`, que la regla de la lista rechaza.
- **Mapa de valores por campo** (`IReadOnlyDictionary<Guid, JsonElement?>`): `NormalizedJsonValuesJsonConverter` limpia cada texto; el vacío pasa a `""`, y un sí/no o un `null` quedan como vinieron.
- **Celdas de un archivo que se importa:** `TextNormalizer.Clean`, igual que un pedido.
- **Propuesta del asistente** (`propose_action`, `read_action`): `AssistantActionTools` limpia el destino con `Clean` y cada valor, a cualquier profundidad, con `TextNormalizer.CleanJson`.
- **Excepción:** una propiedad `[RawText]` (tokens, códigos, contenido que se firma) llega literal.
### Cuándo cambia algo
- **Nombre y apellido:** cada parte es opcional, de `TextLimits.FirstName` y `TextLimits.LastName`; el nombre completo se guarda derivado, de hasta `TextLimits.PersonDisplayName` ([ADR 0046](../decisions/0046-nombre-y-apellido.md)).
- **Front:** los largos llegan por OpenAPI (`maxLength`) a `shared/api/generated/validation.ts`; los formularios no los escriben a mano.
- **Unicidad de nombres:** el índice único compara el texto ya limpio, con la collation española ([persistencia-ef](persistencia-ef.md)).

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| `.Trim()` a mano en un servicio o un controller | ya lo hizo el conversor | la revisión (ningún test) |
| Un largo escrito como número (`HasMaxLength(100)`, `MaxLength(100)`) | la base, el validador y el front se desalinean | `TextLimitsTests` |
| Guardar `""` como «sin dato» | «sin dato» es `null` | la revisión (ningún test) |
| `[RawText]` en un campo que ve una persona | llegaría con invisibles y espacios | la revisión (ningún test) |
## Copiá de
- `Application/Common/Text/TextNormalizer.cs` · `Api/Json/NormalizedStringJsonConverter.cs`
## Lo verifica
- `TextLimitsTests` (E1): cada largo se declara una vez en Domain y ni el validador ni EF repiten el número.
- `TextNormalizerTests` (E1): recorte, NFC, invisibles quitados y ZWNJ y ZWJ conservados.
- `NestedInputJsonTests` (E12): los `*HttpInput`, las listas de textos y los valores por campo se limpian como el pedido.
- `FormCatalogSpreadsheetTests` (E13): las celdas de un archivo importado llegan limpias.
## Detalle
[backend.md §20](../architecture/backend-datos.md#20-reglas-de-datos-que-se-aplican-solas)
