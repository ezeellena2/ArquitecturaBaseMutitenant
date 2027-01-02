---
title: "Monedas"
icon: "coins"
description: "De dónde salen, cómo se nombran y cómo se guarda un monto."
---

Las monedas salen de ISO 4217 y viven en `platform.Currencies`, con sus nombres y símbolos por cultura en `CurrencyTranslations`. La plantilla no convierte entre monedas, así que nunca guarda un tipo de cambio. Lo común a todos los catálogos está en el [resumen](/architecture/datos-de-referencia).

## Las tablas

| Tabla | Columnas |
|---|---|
| `Currencies` | `Code` (`ARS`, PK, char(3)), `NumericCode` (`032`), `MinorUnits` (ARS 2, CLP 0, BHD 3), `Symbol` (`$`), `IsEnabled`, `SortOrder` |
| `CurrencyTranslations` | `CurrencyCode`, `Culture`, `Name` ("Peso argentino"), `NamePlural`, `DisplaySymbol` (símbolo para esa cultura, derivado de CLDR; ARS: `$` en es-AR, `ARS` en en-US) |

`Money.Currency` apunta con FK a `Currencies.Code`, igual que `TenantSettings.DefaultCurrency`.

## De dónde salen

- **Fuente fijada:** el snapshot SIX ISO 4217 List One (`sources/iso4217-list-one.xml`). Los nombres y los símbolos por cultura salen de CLDR. Qué se habilita lo decide `habilitados.json`.
- **Moneda nueva sin traducción CLDR:** la lista vigente de SIX también incluye fondos y puede adelantarse a CLDR. Se conserva el código con sus unidades menores numéricas. Si falta su traducción para una cultura habilitada, se usa el nombre oficial de SIX y el código como símbolo de reserva, la moneda queda `IsEnabled = false` y un override no puede habilitarla hasta completar las traducciones. Las filas con unidades `N.A.` no reciben decimales supuestos.
- **Una moneda que sale de ISO** pasa a `IsEnabled = false`: `ReferenceDataSeeder` nunca borra.
- **Habilitada por defecto:** la moneda del país de la cultura por defecto.

## Cómo se usan

- **Límite entre capas:** `Domain/ValueObjects/CurrencyCode.Create(code)` valida solo la sintaxis alfa-3 y no referencia a Application. La existencia, la vigencia y el `IsEnabled` del código para un dato nuevo se verifican en Application con `ICurrencyCatalog` y `ValidCurrency()`. `Money.Round(minorUnits)` recibe desde Application los `MinorUnits` del catálogo: Domain no consulta catálogos ni infraestructura.
- **Un código ya guardado** se sigue leyendo y mostrando aunque después quede deshabilitado.
- **El símbolo visible depende de la cultura:** `CurrencyTranslations.DisplaySymbol` acompaña al patrón de `Cultures`. El `Symbol` global de `Currencies` no lo sustituye.
- **Espaciado monetario:** al aplicar `CurrencyPattern`, un `DisplaySymbol` alfabético pegado al número recibe un espacio, según la regla de espaciado de CLDR. Un símbolo gráfico como `$` conserva el patrón sin ese espacio. Así `en-US` muestra `ARS 1,234.50` y `$1,234.50` con el mismo perfil, sin una excepción por código en el formateador.
- `format-cases.json` fija los textos exactos de ARS y USD en es-AR y en-US, con monedas de 0, 2 y 3 decimales, para los dos formateadores. Ver [Culturas y formato](/architecture/datos-de-referencia-culturas#format-casesjson).
- **En el front**, el campo es `CurrencySelect`.

## Sumar o habilitar una moneda

Si es nueva en ISO, se actualizan las fuentes fijadas con `--refresh`. Si ya existe, alcanza con modificar `scripts/datos-de-referencia/habilitados.json`. En los dos casos se regeneran los JSON. No cambia código de negocio y no se edita a mano un JSON generado.

## Seguí con

[Números y moneda](/rules/numeros-y-moneda), la regla para montos, decimales y porcentajes.
