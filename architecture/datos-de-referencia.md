---
title: "Datos de referencia"
sidebarTitle: "Resumen"
icon: "compass"
description: "Monedas, países, zonas, idiomas y documentos: de dónde salen y cómo se usan."
---

Las listas que usa todo el sistema: monedas, países, zonas horarias, idiomas y tipos de identificación fiscal (ADR 0036). Salen de estándares oficiales y viven en la base con sus traducciones. **Regla de oro: nada de esto se escribe a mano en el código.** Sumar una moneda o un país es cambiar datos.

## De la fuente oficial a la pantalla

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Fuentes oficiales: ISO, IANA y CLDR"] --> B["Un generador arma los archivos"]
  B --> C["Al arrancar, se cargan en la base"]
  C --> D["La API los entrega traducidos"]
  D --> E["La pantalla arma sus listas y sus formatos"]
  C --> F["El backend valida lo que llega"]
```

**Por ejemplo:** hoy se ofrecen el peso y el dólar, y las demás monedas están cargadas sin habilitar. Para ofrecer el real, se habilita en `scripts/datos-de-referencia/habilitados.json` y se regeneran los archivos. El próximo arranque lo carga.

Esta página explica lo común a los cinco catálogos. Cada uno tiene la suya, con sus tablas, su fuente, cómo se usa y cómo se suma un valor. Cómo se muestra cada dato está en [`backend.md`](/architecture/backend) §11, §12 y §18 y en `formatos.md` del front.

| Catálogo | Página | Fuente oficial |
|---|---|---|
| Monedas | [Monedas](/architecture/datos-de-referencia-monedas) | ISO 4217 (lista vigente) |
| Países | [Países](/architecture/datos-de-referencia-paises) | ISO 3166-1 |
| Zonas horarias | [Zonas horarias](/architecture/datos-de-referencia-zonas-horarias) | IANA tzdb (zonas canónicas y países asociados) + CLDR (nombres de ciudad) |
| Culturas (idioma + región) y su formato | [Culturas y formato](/architecture/datos-de-referencia-culturas) | CLDR, con los ajustes del producto en la propia fila |
| Tipos de identificación fiscal | [Identificación fiscal](/architecture/datos-de-referencia-identificacion-fiscal) | normativa de cada país (AFIP para Argentina) |

## 1. Qué es dato de referencia y qué no

| Tema | Dónde vive | Fuente oficial |
|---|---|---|
| Los cinco catálogos de arriba | tablas del esquema `platform`, cada una con su tabla de traducciones | la de cada catálogo |
| Textos de la interfaz | `.resx` (back) y `src/locales/<idioma>/*.json` (front) | — (es la práctica estándar: no van a la base) |
| Reglas de teléfono | `libphonenumber` (back: `libphonenumber-csharp`; front: `libphonenumber-js`) | los metadatos de Google, que se actualizan con la librería |
| Offsets y horario de verano | ICU / `TimeZoneInfo` (back) e `Intl` (front) | tzdb, que se actualiza con el sistema |

**Lo que nunca se guarda:** el offset de una zona (cambia con el horario de verano, se calcula al mostrar), los formatos armados ("27/09/2026") y los tipos de cambio (la plantilla no convierte monedas).

## 2. Las tablas (esquema `platform`, globales, sin RLS)

Las columnas de cada tabla están en la página de su catálogo. Lo que comparten:

- **Los cinco catálogos principales** tienen `IsEnabled` (qué se ofrece en los selectores) y `SortOrder` opcional donde corresponde, para destacar los más usados.
- **Las traducciones** tienen la clave `(código, cultura de visualización)` y caen a la cultura por defecto si falta una.
- **Un registro sin los datos necesarios** para seleccionarse en una entrada nueva queda `IsEnabled = false`. Las FK se verifican solo cuando su valor no es `null`.
- **Las demás tablas apuntan con FK:** `Money.Currency`, `TenantSettings.DefaultCulture` / `DefaultTimeZoneId` / `DefaultCurrency`, `Companies.TimeZoneId`, `Companies.TaxIdType`, y `ApplicationUser.Culture` y `TimeZoneId`.

## 3. De dónde salen los datos (seed)

- **Cinco salidas generadas**, versionadas en `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Seed/ReferenceData/`: `currencies.json`, `countries.json`, `time-zones.json`, `cultures.json` y `tax-id-types.json`, con las traducciones adentro. Sus entradas editables viven en `scripts/datos-de-referencia/`, junto al generador.
- **Se generan con un script** (`scripts/datos-de-referencia/generar.mjs`) a partir de fuentes fijadas. La generación normal lee las fuentes locales y verifica sus hashes, sin red; solo `--refresh` actualiza los snapshots, el lock y los JSON desde los orígenes. **Nunca se edita un JSON generado:** se regenera.
- **Qué fija cada versión:** `sources.lock.json` registra URL, versión y SHA-256 de los tres snapshots; `package-lock.json` fija CLDR, libphonenumber y el parser XML; `.node-version` fija Node para el generador en local y en CI.
- **Habilitación:** `habilitados.json` declara habilitación y `SortOrder`. Puede estar vacío, porque lo predeterminado de cada catálogo se habilita solo (cada página dice qué). `habilitados.json` permite overrides de esas selecciones y de `SortOrder`; no hay listas de códigos en C#.
- **Reproducibilidad:** `generar.test.mjs` usa fixtures locales sin red, rechaza hashes incorrectos y compara byte a byte los cinco JSON al regenerar dos veces con las mismas fuentes fijadas. `.gitattributes` conserva los bytes originales de los snapshots (SIX publica XML con CRLF) y mantiene LF en los JSON generados, para que hashes y comparación sigan válidos tras un checkout en Windows.
- **Una versión nueva de SIX, CLDR, IANA o libphonenumber** entra con el refresh explícito: se revisa el diff de snapshots, lock y JSON y se corren esos tests. La versión de Node también se actualiza explícitamente, no por el ambiente del desarrollador.
- **`ReferenceDataSeeder`** hace un upsert por clave y nunca borra: lo que sale de la fuente queda deshabilitado. Lo corre el seed idempotente de cada arranque (`SeedDatabaseAsync`, coordinado por `DatabaseSeeder`) y, en Development, también el bootstrap de la base (`DatabaseBootstrapExtensions`).

## 4. Cómo se usan

- **Back:** un puerto por catálogo en `Application/Interfaces/ReferenceData/` (`ICurrencyCatalog`, `ICountryCatalog`, `ITimeZoneCatalog`, `ICultureCatalog`, `ITaxIdTypeCatalog`). Los implementa `ReferenceDataReader`, que lee las tablas y guarda cada catálogo en la caché compartida (`p:ref:<catálogo>`, 1 h) con la etiqueta de referencias, que el seed avanza cuando cambia algo. `JsonReferenceDataCatalog` lee los JSON solo para el seed y para el exportador del contrato OpenAPI, que arma el host sin base.
- **Validación:** `ValidationRules` suma `ValidCurrency()`, `ValidCountry()`, `ValidTimeZone()`, `ValidCulture()` y `ValidTaxIdType()`, siempre contra los catálogos. Un código deshabilitado es inválido para un dato nuevo, y uno ya guardado se sigue mostrando.
- **API:** `GET /api/reference-data` es anónimo (`[AllowAnonymous]`, en la lista de `AccessDeclarationTests`) y devuelve **todas** las filas de los cinco catálogos, traducidas a la cultura del pedido y con `isEnabled`, `ETag` y caché del navegador. Las rutas por catálogo (`/api/reference-data/currencies`…) también incluyen filas deshabilitadas en la búsqueda, para recuperar metadatos de valores ya guardados.
- **Front:** `shared/referenceData` carga todas las filas una vez al arrancar (TanStack Query, `staleTime: Infinity`) y las pasa a `useFormat` y a los campos (`CurrencySelect`, `CountrySelect`, `TimeZoneSelect`, `CultureSelect`, `TaxIdField`). Los selectores filtran `isEnabled = true` para un dato nuevo; los formateadores consultan cualquier fila para mostrar un dato ya guardado. Mientras no llegan, los campos muestran su estado de carga. Nada de listas escritas en el front.

## 5. Traducciones de la interfaz (no son datos de referencia)

Los textos de las pantallas van en `.resx` y en `src/locales/`, no en la base. Cómo se habilitan los idiomas, la paridad de claves y la cadena de caída están en [Culturas y formato](/architecture/datos-de-referencia-culturas#traducciones-de-la-interfaz).

## 6. Sumar un idioma, un país o una moneda

Cada página dice cómo se suma su valor: [una moneda](/architecture/datos-de-referencia-monedas#sumar-o-habilitar-una-moneda), [un país](/architecture/datos-de-referencia-paises#sumar-o-habilitar-un-país), [una zona](/architecture/datos-de-referencia-zonas-horarias#sumar-una-zona), [un idioma o una cultura](/architecture/datos-de-referencia-culturas#sumar-un-idioma-o-una-cultura) y [un tipo fiscal](/architecture/datos-de-referencia-identificacion-fiscal#sumar-un-tipo). En ningún caso cambia código de negocio ni se edita a mano un JSON generado.

## 7. `format-cases.json`

El contrato común de formato del back y el front está en [Culturas y formato](/architecture/datos-de-referencia-culturas#format-casesjson).
