# Nombres y textos libres

**Regla:** todo texto que entra a la API se **limpia solo**: sin espacios en los bordes, Unicode NFC y sin invisibles peligrosos. Además, cada campo declara su **tipo de texto**, que fija su largo y si se colapsan los espacios. Los largos son constantes compartidas por la base, el validador y el front.

## Cómo se hace
- **Nivel 1, automático:** el resolver de `JsonConfiguration` aplica `NormalizedStringJsonConverter` a las propiedades `string` de los contratos HTTP de entrada (`*HttpRequest` y las partes que llevan adentro, `*HttpInput`) y ejecuta `TextNormalizer.Clean`:
  - trim;
  - normalización NFC;
  - saca los controles Unicode salvo `\n` y `\t`, y una lista cerrada de invisibles peligrosos: soft hyphen (`U+00AD`), marca árabe (`U+061C`), zero-width space (`U+200B`), marcas de dirección (`U+200E`, `U+200F`, `U+202A`–`U+202E`, `U+2066`–`U+2069`), word joiner (`U+2060`) y BOM (`U+FEFF`);
  - conserva ZWNJ (`U+200C`) y ZWJ (`U+200D`), necesarios para escritura y secuencias emoji legítimas;
  - conserva los espacios y saltos de línea internos: no colapsa globalmente los nombres ni las descripciones;
  - un texto que queda vacío pasa a `null`;
  - una lista de textos (`IReadOnlyList<string>` o `IReadOnlyCollection<string>`, como las etiquetas o los valores de una condición) limpia cada uno con `NormalizedStringListJsonConverter`; ahí uno que queda vacío pasa a `""`, que la regla de la lista rechaza;
  - un mapa de valores por identidad (`IReadOnlyDictionary<Guid, JsonElement?>`, como los valores de los campos de una opción, E13) limpia cada texto con `NormalizedJsonValuesJsonConverter`: uno que queda vacío pasa a `""` (un texto vacío, que «Obligatorio» no acepta) y un sí/no o un `null` quedan como vinieron. Las celdas de un archivo que se importa se limpian igual, con `TextNormalizer.Clean`.
  
  Excepción: una propiedad marcada `[RawText]` (tokens, códigos, contenido que se firma).
- **Lo que escribe el modelo en una propuesta del asistente** (`propose_action` y `read_action`) entra por otro borde y se limpia igual, en `AssistantActionTools`: el destino con `TextNormalizer.Clean` y cada valor, a cualquier profundidad, con `TextNormalizer.CleanJson`, donde un texto que queda vacío pasa a `""` (KAN-177). Así la fuente valida lo mismo que después recibe la ruta que guarda.
- **Nivel 2, por tipo**, con constantes en `Domain/Common/TextLimits.cs`:

  | Tipo | Regla de validación | Largo | Espacios internos |
  |---|---|---|---|
  | Nombre de persona | `PersonName()` | 100 | se colapsan |
  | Nombre de organización o empresa | `OrganizationName()` | 120 | se colapsan |
  | Nombre de rol o de un catálogo | `ShortName()` | 60 | se colapsan |
  | Descripción | `Description()` | 500 | se mantienen los saltos de línea |
  | Nota o comentario largo | `LongText()` | 4000 | se mantienen |
- **Identidad (ADR 0046):** nombre y apellido opcionales de 100 cada uno (`TextLimits.FirstName` y `LastName`); `ApplicationUser` deriva y persiste el combinado `DisplayName`, de hasta 201 (`PersonDisplayName`). Las pantallas lo leen sin unir partes. Google sólo rellena vacíos desde sus dos claims verificadas; ajusta Unicode a cada límite sin cortar un rune. El nombre manual se valida sin recortarlo.
- **Configuración EF:** `HasMaxLength(TextLimits.PersonName)` o la constante específica de cada parte/combinado, la misma que valida la identidad.
- **Nombres:** después de `Clean`, el helper tipado de nombre colapsa espacios internos solo para `PersonName`, `OrganizationName` y `ShortName`. `Description` y `LongText` conservan los internos y sus saltos de línea.
- **Front:** los largos llegan por OpenAPI (`maxLength`) y se generan como `validationConstraints` en `shared/api/generated/validation.ts` junto a los tipos HTTP; los formularios y sus schemas zod los consumen, sin escribirlos a mano.
- **Unicidad de nombres:** el índice único compara el texto ya limpio, con la collation española (ver [persistencia-ef](persistencia-ef.md)).

## Prohibido
- `.Trim()` a mano en servicios o controllers: ya lo hizo el conversor.
- Largos escritos como número suelto (`HasMaxLength(100)`, `MaxLength(100)`).
- Guardar `""` para "sin dato".
- `[RawText]` en un campo que ve una persona.

## Copiá de
- `Application/Common/Text/TextNormalizer.cs` y `Api/Json/NormalizedStringJsonConverter.cs` (E1).

## Lo verifica
- `TextLimitsTests` (E1) · `NestedInputJsonTests` (E12): los `*HttpInput`, las listas de textos y, desde la E13, los valores de los campos de una opción limpian sus textos como el pedido · `FormCatalogSpreadsheetTests` (E13): las celdas de un archivo · `AssistantActionCatalogTests` y `TextNormalizerTests` (KAN-177): una propuesta del asistente llega limpia a su fuente

## Detalle
[backend.md §20](../architecture/backend.md#20-reglas-de-datos-que-se-aplican-solas)
