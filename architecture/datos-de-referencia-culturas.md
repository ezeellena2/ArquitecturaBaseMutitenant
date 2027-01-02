---
title: "Culturas y formato"
sidebarTitle: "Idiomas y formatos"
icon: "languages"
description: "Cómo se escriben las fechas y los números en cada idioma y región."
---

Una cultura es un idioma con su región (`es-AR`, `en-US`). Vive en `platform.Cultures` junto con sus patrones de formato, que son la única fuente de `DisplayFormatter` en el back y de `shared/format` en el front. Lo común a todos los catálogos está en el [resumen](/architecture/datos-de-referencia).

## Las tablas

| Tabla | Columnas |
|---|---|
| `Cultures` | `Code` (`es-AR`, PK), `LanguageCode` (`es`), `CountryCode` (FK), `DatePattern` (`dd/MM/yyyy`), `TimePattern` (`HH:mm`), `DateTimePattern`, `LongDatePattern`, `AmDesignator`, `PmDesignator`, `DecimalSeparator`, `GroupSeparator`, `CurrencyPattern` (`$ n` / `-$ n`), `PercentPattern`, `FallbackCulture`, `IsEnabled`, `IsDefault`, `SortOrder?` |
| `CultureTranslations` | `CultureCode`, `DisplayCulture`, `Name` (por ejemplo, "Español (Argentina)" en es y "Spanish (Argentina)" en en); clave `(CultureCode, DisplayCulture)` |

`CultureTranslations` llama `DisplayCulture` a la segunda columna de la clave, para distinguirla del código de la cultura traducida. Apuntan con FK a `Cultures`: `TenantSettings.DefaultCulture` y `ApplicationUser.Culture`.

## De dónde salen

- **Los nombres** salen de `cldr-localenames-full` (idiomas, territorios y patrón de locale), sin `Intl.DisplayNames`. **Los patrones** los decide el producto en `cultures.source.json`.
- **Los patrones de formato** son CLDR con los ajustes del producto, por ejemplo 24 h en `es-AR`. Reemplazan a los perfiles escritos a mano.
- **Los designadores de mañana y tarde** (`AmDesignator`, `PmDesignator`) también salen de `Cultures`: el patrón `tt` los usa sin heredar la configuración regional del host. El perfil del back fija calendario gregoriano, separadores `/` y `:` y signo negativo `-`, para que un mismo dato produzca el mismo texto en todos los entornos.
- **Habilitadas por defecto:** las culturas soportadas.

## Traducciones de la interfaz

Los textos de las pantallas no son datos de referencia: no van a la base, que es la práctica estándar.

- **En el back** van en un `.resx` por área (`Errors`, `Validation`, `Permissions`, `Notifications`, `Audit`…) con su `.en.resx`. **En el front** van en `src/locales/<idioma>/<namespace>.json`, con i18next.
- **Se habilitan las culturas de la tabla `Cultures`:** el back arma `RequestLocalizationOptions` desde `ICultureCatalog`, y el front toma la lista de `GET /api/reference-data`.
- **Paridad obligatoria:** `ResourceParityTests` y `parity.test.ts` exigen las mismas claves en todos los idiomas habilitados.
- **Cadena de caída:** la cultura pedida, después su `FallbackCulture` y por último la cultura por defecto.

## `format-cases.json`

`docs/contracts/format-cases.json` es el contrato común de formato: `{ "now": "2026-09-27T15:00:00Z", "cases": [{ "id", "type", "culture", "timeZone", "input", "expected" | "error" }] }`, con `now` fijo para los tiempos relativos.

- Cada caso tiene exactamente uno de `expected` (el texto) o `error` (el código de validación esperado). Los casos con `error` los tienen que rechazar los dos lados.
- Tiene al menos un caso válido por tipo de dato y por cultura habilitada, con monedas de 0, 2 y 3 decimales y teléfonos nacionales e internacionales.
- Lo recorren `DisplayFormatterTests` en el back y `formatters.test.ts` en el front, y los dos tienen que dar exactamente el mismo texto en los casos válidos. Los patrones salen de los mismos datos de `cultures.json`.

## Sumar un idioma o una cultura

1. Su entrada en `scripts/datos-de-referencia/cultures.source.json`, con sus patrones; después se regenera `cultures.json`.
2. Los `.resx` y la carpeta `src/locales/<idioma>`, con las mismas claves, porque lo exigen los tests de paridad.
3. Los nombres traducidos: se regeneran los catálogos, que traen la columna de ese idioma.
4. Sus casos en `format-cases.json`.
5. El texto legal en `LegalDocumentContents`.
6. Las plantillas de correo y de WhatsApp en ese idioma ([whatsapp-plantillas.md](/operations/whatsapp-plantillas)).

## Seguí con

[Textos y traducciones](/rules/textos-y-traducciones), la regla para todo texto que ve el usuario.
