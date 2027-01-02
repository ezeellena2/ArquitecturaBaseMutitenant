---
title: "Nombres y textos libres"
sidebarTitle: "Nombres y textos"
icon: "type"
---

<Info>
**Regla:** los contratos JSON `*HttpRequest` y `*HttpInput` limpian los textos admitidos por el conversor. Cada campo usa un límite compartido. Si el nombre requiere colapsar espacios, aplicá `TextNormalizer.CleanName` explícitamente.
</Info>

**Qué se hace con un texto escrito hasta guardarlo:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Llega un texto escrito"] --> B["Se recortan bordes y se sacan caracteres invisibles"]
  B -->|"Queda vacío"| V["Se toma como sin dato"]
  B -->|"Tiene algo"| C["Si el campo lo pide, se juntan los espacios repetidos"]
  C --> D["Se comprueba el largo máximo"]
  D -->|"Se pasa"| E["Error en el campo"]
  D -->|"Entra"| F["Se guarda"]
```

## Cómo se hace
1. **Limpieza automática.** `JsonConfiguration` aplica `NormalizedStringJsonConverter` a cada propiedad `string` de esos contratos, salvo que tenga conversor propio o `[RawText]`. Las rutas y los parámetros de consulta quedan fuera del conversor JSON.
2. **Nivel 2, por tipo:** el validador usa la regla del tipo y la configuración EF, la constante de `Domain/Common/TextLimits.cs` (`HasMaxLength(TextLimits.PersonName)`).
3. Los validadores comprueban el largo. Para colapsar espacios de un nombre, copiá el uso de `CleanName` de `MeController.Update`. Para descripciones y notas conservá los saltos internos.

| Tipo | Regla de validación | Largo | Espacios internos |
|---|---|---|---|
| Nombre de persona | `PersonName()` | `TextLimits.PersonName` (100) | se colapsan con `CleanName` |
| Nombre de organización o empresa | `OrganizationName()` | `TextLimits.OrganizationName` (120) | se colapsan con `CleanName` |
| Nombre de rol o de un catálogo | `ShortName()` | `TextLimits.ShortName` (60) | se colapsan con `CleanName` |
| Descripción | `Description()` | `TextLimits.Description` (500) | se mantienen, con sus saltos de línea |
| Nota o comentario largo | `LongText()` | `TextLimits.LongText` (4000) | se mantienen |
### Qué hace `TextNormalizer.Clean`
- Recorta los bordes y normaliza a NFC.
- Saca los controles Unicode, salvo `\n` y `\t`, y una lista cerrada de invisibles: soft hyphen (`U+00AD`), marca árabe (`U+061C`), zero-width space (`U+200B`), marcas de dirección (`U+200E`, `U+200F`, `U+202A`–`U+202E`, `U+2066`–`U+2069`), word joiner (`U+2060`) y BOM (`U+FEFF`).
- Conserva ZWNJ (`U+200C`) y ZWJ (`U+200D`), que necesitan algunas escrituras y los emojis compuestos.
- Conserva los espacios y saltos internos; el colapso de espacios lo hace solo `TextNormalizer.CleanName`, para los tres tipos de nombre.
- Un texto que queda vacío pasa a `null`. El conversor específico `NormalizedClearableStringJsonConverter` preserva `""` explícito como orden de limpiar un campo, por ejemplo al editar un borrador de formulario.
### Otros bordes de entrada
- **Listas de textos** (`IReadOnlyList<string>`, `IReadOnlyCollection<string>`): `NormalizedStringListJsonConverter` limpia cada una; la que queda vacía pasa a `""`, que la regla de la lista rechaza.
- **Mapa de valores por campo** (`IReadOnlyDictionary<Guid, JsonElement?>`): `NormalizedJsonValuesJsonConverter` limpia cada texto; el vacío pasa a `""`, y un sí/no o un `null` quedan como vinieron.
- **Celdas de un archivo que se importa:** `TextNormalizer.Clean`, igual que un pedido.
- **Propuesta del asistente** (`propose_action`, `read_action`): `AssistantActionTools` limpia el destino con `Clean` y cada valor, a cualquier profundidad, con `TextNormalizer.CleanJson`.
- **Acción por MCP:** `McpActionArguments.Parse` limpia cada argumento con `CleanJson` antes de validar, así el largo se mide ya normalizado.
- **Excepción:** una propiedad `[RawText]` (tokens, códigos, contenido que se firma) llega literal.
### Cuándo cambia algo
- **Nombre y apellido:** cada parte es opcional, de `TextLimits.FirstName` y `TextLimits.LastName`; el nombre completo se guarda derivado, de hasta `TextLimits.PersonDisplayName` ([ADR 0046](/decisions/0046-nombre-y-apellido)).
- **Front:** los largos llegan por OpenAPI (`maxLength`) a `shared/api/generated/validation.ts`; los formularios no los escriben a mano.
- **Unicidad de nombres:** el índice único compara el texto ya limpio, con la collation española ([Entidades y tablas](/rules/persistencia-ef)).

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Repetir `.Trim()` en una entrada JSON ya limpia | el conversor ya recortó los bordes | el [arnés del cambio](/guides/reglas-del-cambio) avisa en campos de texto reconocidos del pedido |
| Un largo escrito como número (`HasMaxLength(100)`, `MaxLength(100)`) | la base, el validador y el front se desalinean | el arnés y `TextLimitsTests` reconocen llamadas con primer argumento numérico |
| Persistir `""` como ausencia de un texto opcional | «sin dato» es `null` | `AccountProfileNamesTests` guarda vacíos y espacios y relee `null`. Una orden de limpiar en el contrato puede usar `""` |
| `[RawText]` en texto libre que se muestra | llegaría con invisibles y espacios | el arnés avisa en nombres, títulos, descripciones, comentarios, notas y mensajes reconocibles |
## Copiá de
- `Application/Common/Text/TextNormalizer.cs` · `Api/Json/NormalizedStringJsonConverter.cs`
## Lo verifica
- `TextLimitsTests`: cada largo se declara una vez en Domain y ni el validador ni EF repiten el número.
- `TextNormalizerTests`: recorte, NFC, invisibles quitados y ZWNJ y ZWJ conservados.
- `NestedInputJsonTests`: los `*HttpInput`, las listas de textos y los valores por campo se limpian como el pedido.
- `FormCatalogSpreadsheetTests`: las celdas de un archivo importado llegan limpias.
## Detalle
[backend.md §20](/architecture/backend-datos#20-reglas-de-datos-que-se-aplican-solas)
