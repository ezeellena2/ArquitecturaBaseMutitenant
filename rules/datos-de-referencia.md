---
title: "Monedas, países, zonas y culturas"
sidebarTitle: "Monedas, países y zonas"
icon: "globe"
---

<Info>
**Regla:** resolvé monedas, países, zonas horarias, culturas y tipos fiscales con los catálogos de `platform`. La carga idempotente combina fuentes oficiales (ISO 4217, ISO 3166, IANA y CLDR) con decisiones del producto sobre culturas, tipos fiscales, habilitación y orden.
</Info>

**Cómo se suma o habilita un valor (una moneda, un país):**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Querés sumar o habilitar un valor"] --> B["Cambiás los habilitados o la decisión del producto"]
  B --> C["Corrés el generador de datos de referencia"]
  C --> D["Se regeneran los archivos de datos, que no se editan"]
  D --> E["Al arrancar, la aplicación actualiza la base"]
  E -->|"Quedó habilitado"| F["Ya se puede elegir"]
```

## Cómo se hace
1. **Leer:** inyectar el catálogo (`ICurrencyCatalog`, `ICountryCatalog`, `ITimeZoneCatalog`, `ICultureCatalog` o `ITaxIdTypeCatalog`). Nunca se leen las tablas directo desde un servicio.
2. **Validar un código nuevo:** `ValidCurrency()`, `ValidCountry()`, `ValidTimeZone()`, `ValidCulture()` o `ValidTaxIdType()`. Un código deshabilitado es inválido para un dato nuevo, pero el ya guardado se sigue leyendo y mostrando.
3. **Guardar un código:** una tabla nueva que guarda una moneda, un país, una zona, una cultura o un tipo fiscal lleva FK a su tabla de referencia.
4. **Formatear y resolver la cultura:** con `DisplayFormatter` o `shared/format`, que toman los patrones de `Cultures`; `CultureProfiles` es el único que resuelve la cultura y su caída en el back.
5. **Ordenar.** `ReferenceDataService` deja al final los registros sin `SortOrder` y desempata por el nombre traducido con la cultura efectiva. Para las zonas usa la ciudad.

```csharp
public static IRuleBuilderOptions<T, string?> ValidCurrency<T>(
    this IRuleBuilder<T, string?> ruleBuilder, ICurrencyCatalog catalog)
{
    ArgumentNullException.ThrowIfNull(catalog);
    return ruleBuilder.MustAsync(async (code, ct) =>
        code is null || (await catalog.FindAsync(code, ct))?.IsEnabled == true)
        .WithMessage(_ => ValidationTexts.CurrencyInvalid);
}
```
### Límite entre capas
- `CurrencyCode.Create(code)` en Domain acepta tres letras ASCII y devuelve mayúsculas. La existencia y habilitación para un dato nuevo se comprueban en Application.
- `Money.Round(minorUnits)` recibe de Application los decimales del catálogo; Domain redondea sin consultarlo ([Montos y números](/rules/numeros-y-moneda)).
### Sumar o cambiar datos
- Se cambian las entradas de `scripts/datos-de-referencia/` (`habilitados.json` para `IsEnabled` y `SortOrder`; `cultures.source.json` y `tax-id-types.source.json` si cambia una decisión del producto) y se regenera con `generar.mjs` (`--refresh` si cambiaron ISO, IANA o CLDR).
- Los cinco JSON de `Infrastructure/Persistence/Seed/ReferenceData/` son salidas: **nunca se editan a mano**.
- Fuentes fijadas, filtro de países, zona predeterminada, zonas compartidas y habilitación inicial: [datos-de-referencia.md §3](/architecture/datos-de-referencia#3-de-dónde-salen-los-datos-seed).
### Catálogos y políticas de un módulo
- **Países de WhatsApp:** son un subconjunto de los habilitados, que decide el módulo ([Módulos que se sacan](/rules/modulos)).
- **Moneda de facturación de un proveedor:** un módulo la fija en un resource de datos invariante, como `AssistantContractPolicy.BillingCurrency`; el servicio igual valida la moneda contra `ICurrencyCatalog`.
- **Tarifas de Meta:** un JSON por vigencia en `Modules/WhatsApp/ReferenceData/`, con FK a país y moneda ([WhatsApp](/features/whatsapp)).
### Front
- Lee todas las filas de `GET /api/reference-data` en `shared/referenceData`; los selectores de `shared/ui/fields` filtran `isEnabled`, y cualquier fila sirve para mostrar un valor ya guardado.

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Fijar códigos de catálogo en una lista, comparación, constante, `switch` o `enum` | se desalinea del catálogo | el [arnés del cambio](/guides/reglas-del-cambio) frena literales reconocidos y declaraciones de enums en C# productivo. `ReferenceDataHardcodeTests` también cubre miembros de enums, código compilado y JSON |
| Editar a mano un JSON generado | lo pisa la próxima generación | `generar.test.mjs` (compara la salida byte a byte) |
| Usar un desplazamiento fijo como zona horaria o un texto de presentación como dato de referencia | la hora local depende de la fecha y el texto depende de la cultura | el arnés avisa por propiedades como `UtcOffsetMinutes` en entidades. `NoManualFormattingTests` controla el formateo. Revisá si se guarda un dato histórico o se reemplaza el código |
| Escribir en el front una lista fija de opciones del catálogo | puede quedar desactualizada | `format-usage.test.ts` detecta listas y switch. El arnés del front avisa por códigos en listas y opciones con `code`, `id` o `value` |
| Fijar la cantidad de decimales de un monto | cada moneda tiene su precisión | `MoneyTests` verifica el redondeo con distintas precisiones. El arnés de números y moneda avisa por escalas fijas en montos reconocibles, incluso con modo explícito |

| Excepción | Dónde | Motivo |
|---|---|---|
| El país inicial de WhatsApp en `Api/appsettings.json` y su valor por defecto en `WhatsAppOptions` | módulo WhatsApp | respaldo de la configuración de Plataforma; lo declara `ReferenceDataHardcodeTests` |
| La cultura ICU de la base | declaración de `DatabaseIcuLocale` al arrancar y su uso compilado en `RuntimeRoleValidator` | se necesita antes de que exista el catálogo. El arnés permite solo la declaración original |
## Copiá de
- `Application/Interfaces/ReferenceData/ICurrencyCatalog.cs` · `Infrastructure/Persistence/Seed/ReferenceDataSeeder.cs` · el diseño: `docs/architecture/datos-de-referencia.md`
## Lo verifica
- `ReferenceDataHardcodeTests`: ningún catálogo escrito en listas, comparaciones, `switch`, `enum` ni JSON, salvo las excepciones declaradas.
- `ReferenceDataCatalogTests`: los catálogos se leen sin depender del checkout, conservan las filas deshabilitadas y cada referencia apunta a una fila existente.
- `FormatCasesContractTests`: los casos de formato cubren cada cultura habilitada.
- `generar.test.mjs`: la generación corre sin red y da la misma salida byte a byte.
## Detalle
[datos-de-referencia.md](/architecture/datos-de-referencia) · [Montos y números](/rules/numeros-y-moneda) · [Fechas y horas](/rules/fechas-y-zonas) · [Teléfonos](/rules/telefonos) · [CUIT, CUIL y DNI](/rules/identificacion-fiscal) · [Textos y traducciones](/rules/textos-y-traducciones)
