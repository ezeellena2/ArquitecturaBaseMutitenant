---
title: "Números, decimales, moneda y porcentajes"
sidebarTitle: "Montos y números"
icon: "coins"
---

<Info>
**Regla:** usá `decimal` para importes y cantidades fraccionarias de negocio. Operá con `Money` (monto + moneda ISO 4217) y expresá los porcentajes como fracciones. El backend fija el resultado definitivo. El front puede anticipar el cálculo de un formulario.
</Info>

## Cómo se hace
1. **Monto.** `Money` (`Domain/ValueObjects`). En JSON viajan juntos monto y moneda, por ejemplo `{ "amount": 1234.5, "currency": "ARS" }`. Pueden persistirse por separado, habitualmente `numeric(19,4)` y `char(3)`. Al operar reunilos en `Money`, como hace `WhatsAppRate.Price`.
2. **Sumar o restar:** solo con la misma moneda; `Money.Add` y `Money.Subtract` lanzan si difieren.
3. **Redondear:** Application lee `MinorUnits` de `ICurrencyCatalog` y llama `money.Round(minorUnits)`, `AwayFromZero`, **por línea y después el total**. Domain no consulta el catálogo.
4. **Otros decimales** (cantidades, tasas): `decimal` con `HasPrecision(p, s)` **explícito** en la configuración EF.
5. **Porcentaje:** fracción `decimal` (`0.125` = 12,5 %), columna `numeric(9,6)`.
6. **Sin dato:** `null`, nunca `0` ni `""`.

```csharp
public Money Round(int minorUnits) =>
    new(decimal.Round(Amount, minorUnits, MidpointRounding.AwayFromZero), Currency);
```
### Moneda
- `CurrencyCode.Create(code)` en Domain valida solo la forma alfa-3; `ValidCurrency()` en Application acepta solo una moneda habilitada del catálogo para un dato nuevo. Una ya guardada se sigue leyendo aunque después se deshabilite.
- Códigos y decimales salen del catálogo, nunca de constantes ([Monedas, países y zonas](/rules/datos-de-referencia)).
- `TenantSettings.DefaultCurrency` solo precarga un formulario; el dato guardado lleva siempre su moneda.
### Mostrar un número
- En un correo o WhatsApp: `ctx = await DisplayFormatter.CreateAsync(culture, timeZone)` una vez, y después `await FormatMoneyAsync(money, ctx)`, `FormatDecimal(value, digits, ctx)` o `FormatPercent(fraction, ctx)`.
- Los patrones salen de `ICultureCatalog`; el símbolo, de `CurrencyTranslations.DisplaySymbol` para esa cultura (ARS es `$` en es-AR y `ARS` en en-US).
- El porcentaje va pegado al número («12,5%», «12.5%»): lo pone el `PercentPattern` de la cultura, nunca un texto a mano.
- El dinero se redondea primero a los `MinorUnits` de su moneda y después se decide el signo. Un formato compacto promueve la unidad si, ya redondeado, llega a 1000.
- **Valores técnicos** (versiones en URLs y `ETag`, secuencias SSE, largos del digest multipart, tarifas de una revisión técnica): `VersionWireFormatter`, con dígitos invariantes y decimales canónicos, nunca `DisplayFormatter`.
- **Exportar a Excel:** un número de más de 15 cifras significativas, que la celda no guarda, o una fecha anterior al 1 de marzo de 1900 va como su texto canónico. La celda la arma `FormCatalogExportBuilder.ValueCell`, que reusa todo Excel que se exporta.

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Propiedades `double` o `float` en una entidad | la representación binaria puede perder precisión | el [arnés de reglas](/guides/reglas-del-cambio) reconoce herencia directa de `Entity`. `DecimalPrecisionTests` comprueba también las subclases |
| `decimal` sin `HasPrecision` en EF | la base elige la escala | `DecimalPrecisionTests` |
| Un importe sin moneda | no se sabe cómo redondear ni mostrar | el arnés avisa por propiedades de monto reconocibles sin moneda visible. La revisión comprueba su significado |
| Redondear un `decimal` sin indicar `MidpointRounding` | el valor medio se redondea al par por defecto | el arnés detecta casos directos y avisa si duda del tipo. `BannedSymbols.txt` comprueba las sobrecargas decimales. Los cálculos de píxeles con `double` quedan fuera de esta regla |
| Una lista o un `switch` de monedas o decimales | salen del catálogo | `ReferenceDataHardcodeTests` |
| Enviar `12.5` para representar 12,5 % en un campo definido como fracción | el contrato espera `0.125` | `PercentField.test.tsx` y `parsers.test.ts` convierten el valor visible. `DisplayFormatterTests` comprueba la presentación. `AssistantStateBudgetTests` y `AssistantUsageFinanceTests` contrastan la fracción HTTP con el gasto guardado, incluso por encima del 100 % |
| `ToString("N2")`, `ToString("C")` o `string.Format` con números para mostrar | el formato depende de la cultura | `NoManualFormattingTests` |

| Excepción | Dónde | Motivo |
|---|---|---|
| Redondeo al par (`MidpointRounding.ToEven`), sobre lo ya redondeado | cálculos de un formulario (`FormFormulaEvaluator`) | es como recalcula ARCA: 2,205 da 2,20 y el total cierra con la factura ([Formularios](/features/formularios)) |
| Vista previa en gris de un cálculo en el front | carga de un formulario en la app | misma fórmula y redondeo; al enviar vale el del servidor |
| Monto en `NumberValue` `numeric(28,10)` con su `Currency` | respuestas de Formularios | se filtra y ordena como cualquier número; su moneda fija los decimales |
| Tarifas con hasta 6 decimales y costos con hasta 12 | estimaciones de costo de la IA | precisión técnica, nunca importes comerciales ([ADR 0051](/decisions/0051-precision-tecnica-de-costos-ia)) |
| `VersionWireFormatter` | valores técnicos | no los lee una persona; lo declara `NoManualFormattingTests` |
## Copiá de
- `Domain/ValueObjects/Money.cs` · `Application/Common/Formatting/DisplayFormatter.cs` · `docs/contracts/format-cases.json`
## Lo verifica
- `BannedSymbols.txt` (KAN-689): el build falla con un `Math.Round` o `decimal.Round` de `decimal` sin `MidpointRounding`.
- `DecimalPrecisionTests`: ninguna entidad usa `double` ni `float` y todo `decimal` tiene precisión.
- `MoneyTests`: no se opera entre monedas distintas y el redondeo es `AwayFromZero`.
- `NoManualFormattingTests`: nadie formatea números fuera de `DisplayFormatter` y los serializadores declarados.
- `DisplayFormatterTests`: dinero, decimales y porcentajes según los casos de `format-cases.json`.
- `ReferenceDataHardcodeTests`: ninguna moneda escrita en el código.
## Detalle
[backend.md §18](/architecture/backend-datos#18-representación-y-formato-de-datos-unificado) · el catálogo visual en el front: [formatos](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/../ArquitecturaBaseMutitenantFront/docs/rules/formatos.md)
