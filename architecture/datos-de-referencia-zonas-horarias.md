---
title: "Zonas horarias"
icon: "clock"
description: "Por qué se guarda la zona y nunca la diferencia de horas."
---

Las zonas horarias salen de la base IANA (tzdb) y viven en `platform.TimeZones`, con sus países en `TimeZoneCountries` y el nombre de su ciudad en `TimeZoneTranslations`. El offset nunca se guarda: cambia con el horario de verano, así que se calcula al mostrar. Lo común a todos los catálogos está en el [resumen](/architecture/datos-de-referencia).

## Las tablas

| Tabla | Columnas |
|---|---|
| `TimeZones` | `Id` (`America/Argentina/Buenos_Aires`, PK), `IsEnabled`, `SortOrder` |
| `TimeZoneCountries` | `TimeZoneId` (FK), `CountryCode` (FK), `IsEnabled`; clave compuesta `(TimeZoneId, CountryCode)`, para conservar todos los países de una fila IANA |
| `TimeZoneTranslations` | `TimeZoneId`, `Culture`, `City` ("Buenos Aires") |

Apuntan con FK a `TimeZones`: `TenantSettings.DefaultTimeZoneId`, `Companies.TimeZoneId` y `ApplicationUser.TimeZoneId`.

## De dónde salen

- **Fuente fijada:** el snapshot IANA `sources/iana-zone1970.tab`, los `primaryZones` de `cldr-core` 48.2 y los alias de `cldr-bcp47` 48.2. La ciudad sale de `exemplarCity` de CLDR.
- **Países de una zona:** cada zona de `time-zones.json` lleva `CountryCodes[]` con todos los códigos de su fila IANA, sin perder las asociaciones compartidas. Una asociación que deja de figurar en IANA queda deshabilitada en `TimeZoneCountries`, no se borra.
- **Zona predeterminada de un país:** si tiene una sola zona, esa. Si tiene varias, la principal de CLDR normalizada a IANA, o `null` si no hay ninguna. `habilitados.json` puede fijarla.
- **Ciudad de una zona:** `exemplarCity` de CLDR, buscando el ID IANA y sus alias históricos. Después puede prevalecer `ciudades.<idioma>.json` (New_York → Nueva York), y el último tramo del ID es la reserva final.
- **`UTC`** entra como zona IANA sin país (`CountryCodes: []`): `zone1970.tab` lista zonas vinculadas a territorios y no trae esa zona global. El test del generador comprueba que esté, sin asignarle un país supuesto.
- **Habilitadas por defecto:** las zonas cuya fila IANA incluya un país habilitado, más `UTC`.
- `ReferenceDataCatalogTests` verifica que cada `CountryCodes[]` apunte a países del catálogo y que una zona compartida conserve todos sus códigos.

## Cómo se usan

- **La API** entrega el ID IANA, los `CountryCodes[]` y la ciudad traducida. El offset se calcula al mostrar con el reloj actual: en el back con ICU y `TimeZoneInfo`, y en el front con `Intl`, que siguen la tzdb del sistema.
- **Se muestra así:** "Buenos Aires (GMT−3)". La ciudad sale de la tabla y el offset lleva el signo menos tipográfico.
- **Los selectores ordenan** por `SortOrder`, después por offset y después por ciudad. En el front, el campo es `TimeZoneSelect`.
- `ValidTimeZone()` valida contra `ITimeZoneCatalog`.

## Sumar una zona

Se regenera el catálogo. Si su ciudad necesita traducción, se suma en `ciudades.<idioma>.json`.

## Seguí con

[Fechas y zonas](/rules/fechas-y-zonas), la regla para guardar y mostrar fechas y horas.
