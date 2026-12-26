---
title: "Países"
icon: "map"
description: "Qué trae cada país: su prefijo, su moneda y su zona horaria."
---

Los países salen de ISO 3166-1 y viven en `platform.Countries`, con su nombre por cultura en `CountryTranslations`. Cada país trae, cuando existen, su prefijo telefónico, su moneda y su zona horaria predeterminadas. Lo común a todos los catálogos está en el [resumen](/architecture/datos-de-referencia).

## Las tablas

| Tabla | Columnas |
|---|---|
| `Countries` | `Code` (`AR`, PK, alfa-2), `Alpha3` (`ARG`), `NumericCode`, `CallingCode?` (`54`), `DefaultCurrencyCode?` (FK), `DefaultTimeZoneId?` (FK), `IsEnabled`, `SortOrder` |
| `CountryTranslations` | `CountryCode`, `Culture`, `Name` ("Argentina") |

- **Un territorio ISO puede no tener** prefijo telefónico, moneda o zona propia. Esos tres campos son anulables y no se completan con valores supuestos. Si el registro no alcanza para seleccionarse en una entrada nueva, queda `IsEnabled = false`.
- Las FK se verifican solo cuando el valor no es `null`.

## De dónde salen

- **Fuente fijada:** la validez de regiones de CLDR 48.2 (`sources/cldr-region-validity.xml`, de `release-48-2/common/validity/region.xml`), cruzada con `codeMappings`. La moneda sale de `currencyData`, y los prefijos, de la versión fijada de libphonenumber. Qué se habilita lo decide `habilitados.json`.
- **Cómo se arma la lista ISO 3166-1:** se expanden los rangos del `id type="region" idStatus="regular"` de ese XML y se cruzan con `codeMappings`. Se exige un `_alpha3` de tres letras y un `_numeric` de tres dígitos menor que 900. El estado `regular` solo no alcanza, porque CLDR incluye `XK`; `codeMappings` solo tampoco, porque conserva `AN` y `AA`.
- **Con las fuentes 48.2 fijadas, el cruce da 249 códigos,** sin `AN`, `AA` ni `XK`. La cifra es una prueba de regresión para esa versión, no una lista de países escrita a mano.
- **El generador conserva todos los territorios ISO** aunque les falte un dato oficial: deja `CallingCode`, `DefaultCurrencyCode` o `DefaultTimeZoneId` en `null`. `ReferenceDataCatalogTests` valida las relaciones cuando hay código y no acepta códigos inventados para llenar huecos.
- **Habilitado por defecto:** el país de la cultura por defecto.

## Cómo se usan

- `ValidCountry()` valida contra `ICountryCatalog`. En el front, el campo es `CountrySelect`.
- **Teléfonos:** los países del selector salen de `Countries` y su prefijo, de `CallingCode`, validado con `libphonenumber`. Un teléfono se muestra en formato nacional si su país es el de la cultura (`AR` para `es-AR`) y en internacional si no. La regla completa está en [Teléfonos](/rules/telefonos).
- La zona predeterminada de un país se explica en [Zonas horarias](/architecture/datos-de-referencia-zonas-horarias#de-dónde-salen).

## Sumar o habilitar un país

Si es nuevo en ISO, se actualizan las fuentes fijadas con `--refresh`. Si ya existe, alcanza con modificar `scripts/datos-de-referencia/habilitados.json`. Después se regeneran los JSON, sin tocar código de negocio.
