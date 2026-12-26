# Marca de cada organización · Plan

**Estado:** pendiente · cuatro entregas, sin programar. Arranca con los tableros aprobados y el aviso del coordinador.

**Spec:** [principal](spec.md) · [Colores](spec-parte-colores.md) · [Canales](spec-parte-canales.md) · [Tableros MO](../../../../ArquitecturaBaseMutitenantFront/docs/design/estudio/MO-Marca/README.md).

**Resultado exigido.** Una organización elige sus colores y su letra, los ve antes de guardar, los aplica para todos y puede volver atrás. Elija lo que elija, todo se lee. Quien está en dos organizaciones nunca ve mezcladas las dos.

## Las entregas

| Entrega | Sirve para | Tareas | Espera |
|---|---|---|---|
| **1 · Colores y letra** | que cada cliente vea la aplicación con sus colores, desde la pantalla o pidiéndolo por chat | K1, B1–B6, F1–F6 | tableros MO1 a MO4 y MO7; Carpetas en `main` para F2 y F3 |
| **2 · Logo e ícono** | que se vea su logo en el menú y en la pestaña | K2, B7–B9, F7–F8 | la 1 y el tablero MO5 |
| **3 · Hacia afuera** | que sus clientes lo reconozcan en la página, los correos y los PDF | K3, B10–B12, F9–F10 | la 2 y el tablero MO6 |
| **4 · Colores por pieza** | marcas que quieren elegir hasta el borde de un campo (294) | K4, B13, F11 | la 1, un tablero nuevo y haber usado la 1 con marcas reales |

**La primera entrega ya sirve sola,** aunque la Base de IA no esté: el editor, la vista previa y volver atrás no la necesitan. B4, B5 y F5 esperan a la base. La entrega se da por terminada con sus canales.

## Entrega 1 · Colores y letra

### K1 · Contrato (R) · pendiente

> Chat Contrato. Ejecutá K1 de `docs/plans/marca/plan.md`. Contrastá la spec con el código de hoy y anotá las diferencias. Escribí las dos rutas y el campo de `/api/me` en `docs/contracts/openapi.json`, pasá `casos-de-color.json` a `docs/contracts/brand-palette.json` y dejá el cliente generado en el front. No empieces B1 ni F1.

- `GET` y `PUT /api/organization/brand`, en 501 hasta B3, y `organizationBrand` en `MeResponse`, optativo.
- `brand-palette.json` con los veinte casos. El CI del front ya compara contratos con el back hermano.
- **Prueba:** `RouteIsolationMatrixTests` con las dos rutas y `npm run contracts:check`.

### Back

> Chat Back. Desde el commit de K1, ejecutá B1 a B6 en orden. Copiá el archivo que nombra cada fila. Una migración sola, en B2, y avisá al coordinador antes de generarla.

| Tarea | Qué queda | Archivos y de dónde se copia | Espera | Prueba y resultado |
|---|---|---|---|---|
| B1 · La regla · pendiente | Los colores, las letras y la cuenta que los hace legibles, sin base de datos | `Domain/ValueObjects/BrandColor.cs` · `Domain/Branding/` nuevo: `BrandPalette.cs`, `BrandPaletteRule.cs`, `BrandAdjustment.cs`, `BrandFont.cs`, `BrandErrors.cs`. La cuenta, de `<regla>` en `escenas.js` de MO-Marca | K1 | `BrandPaletteRuleTests`: los veinte casos dan **exactamente** esos tokens y avisos. Con 2.000 marcas al azar y semilla fija se cumplen los 21 pares |
| B2 · Guardar y leer (R) · pendiente | Las dos tablas, con su aislamiento, y la lectura con caché | `OrganizationBrand.cs` y `OrganizationBrandRevision.cs`, de `TenantSettings.cs` · `Persistence/Configurations/Tenant/`, `Repositories/`, `Readers/OrganizationBrandReader.cs` con su cargador, de `TenantSettingsReader.cs` · `CacheTags` y su fila en `CacheArchitectureTests` y en la ADR 0052 · la migración con `EnableTenantRls` | B1 | `OrganizationBrandPersistenceTests`: RLS entre dos organizaciones y el tope de diez versiones. `OrganizationBrandCacheTests`: con la caché caliente, un guardado en una copia se ve en la otra, y Acme nunca recibe la de Beta |
| B3 · Rutas y sesión (R) · pendiente | Ver, guardar, volver atrás, `/api/me` y la auditoría en palabras | `Services/Branding/OrganizationBrandService.cs` y su `Writer`, de `OrganizationSettingsService.cs`; el primer guardado, de `PublicPageService.cs` · `OrganizationBrandController.cs`, de `OrganizationSettingsController.cs` · `ProfileSnapshotBuilder.cs`: solo Empresa y miembro activo · `Audit.resx` y `.en.resx`: los siete campos | B2 | `OrganizationBrandEndpointTests`: 200, 400 en su campo, 403, 409 en la edición y en dos primeros guardados a la vez. `MeTests`: `null` en Personal y Plataforma. `OrganizationBrandAuditTests`: «Color principal: antes → después» |
| B4 · Preguntar · pendiente | `org_brand@1`, `org_brand_preview@1`, la pantalla y la ayuda | `Services/Branding/OrganizationBrandReadSource.cs`, de `RoleReadSource.cs` · `OrganizationBrandScreenSource.cs` · `Resources/Branding.resx` y `.en.resx` · `Help/Articles/brand/` | B3 y Base de IA E1a | `OrganizationBrandReadSourceTests` y las preguntas 1, 4, 6, 8 y 10, con y sin permiso |
| B5 · Pedir un cambio (R) · pendiente | `brand.edit@1`, `brand.restore@1` y el escritor de WhatsApp y MCP | `OrganizationBrandActionSource.cs`, de `FormSettingsActionSource.cs`: también es una fila por organización, con versión 0 si no hay · `Api/…/BrandActionWriter.cs`, de `FormSettingsMcpWriter.cs` · sus casos y su escenario | B4 y Base de IA E3 | `BrandActionSourceTests`: cambiar un solo color deja los otros como estaban. La batería común y las preguntas 2, 3, 5 y 7. Dos toques guardan una vez |
| B6 · La imagen de cómo queda · pendiente | Un PNG de la vista previa, para WhatsApp y MCP | puerto `IBrandPreviewRenderer` en `Interfaces/Integrations/Branding/` · `Infrastructure/Branding/BrandPreviewRenderer.cs`, con SkiaSharp y la letra que ya usa el PDF | B1. Para salir, que la base admita la vista previa | `BrandPreviewTests`: la imagen de tres marcas tiene los colores de la regla en puntos fijos, pesa menos de 200 KB y las personas son inventadas. De la organización lleva solo el nombre |

- **B2 suma sus dos tablas** al inventario de almacenamiento, como `central`, y a la clasificación de datos. Lo piden `StorageLocationTests` y `DataClassificationTests`.
- **Nada consulta cada tanto.** No hay trabajos ni mensajes nuevos.

### Front

> Chat Front. Desde el commit de K1, ejecutá F1 a F6. F1 puede ir ya. F2 y F3 tocan el menú y el marco: esperan a Carpetas en `main`. Copiá los tableros MO1 a MO4.

| Tarea | Qué queda | Archivos y de dónde se copia | Espera | Prueba y resultado |
|---|---|---|---|---|
| F1 · Los tokens · pendiente | La hoja de estilos lista para cualquier marca, **sin un solo cambio a la vista** | `src/index.css`: `--marca-boton` y los suyos, `--portada-fin`, `--cab-acento`, `--cabecera-titulo`, con el valor de hoy. Las 15 reglas de Del Sud para la barra pasan de `[data-brand="del-sud"]` a `[data-cabecera]` · `button.tsx`, `Fab.tsx`, `ErrorPageFrame.tsx` y el botón de la página pública usan `--marca-boton` · `docs/architecture/tema.md` | K1 | `theme-tokens.test.ts`: los tokens nuevos valen lo mismo que los de hoy, y un fondo con `--marca-boton` lleva siempre `--marca-boton-tx`. La pasada visual en las cuatro marcas no cambia |
| F2 · Aplicar la marca (R) · pendiente | La app se pinta con la marca de la organización y se despinta al salir | `src/shared/brand/` nuevo: `palette.ts` (la regla), `applyBrand.ts` · `BrandProvider.tsx` y `brandContext.ts`: en Empresa, la de `/api/me`; en Personal, Plataforma y sin sesión, la de siempre · para no parpadear al recargar, los colores de la última quedan en `sessionStorage`, con su organización, y se borran al salir | K1 y Carpetas | `palette.test.ts`: los mismos veinte casos y las 2.000 al azar. `BrandProvider.test.tsx`: Acme → Beta → Personal sin restos, recarga y salida |
| F3 · El editor · pendiente | Administración › Marca completa | `src/areas/business/brand/` nuevo, de `settings/pages/SettingsPage.tsx`: `BrandPage`, `BrandColorField`, `BrandHistory` y `api/brand.ts` · `src/shared/brand/BrandPreview.tsx` · `navigation/business.ts` · `locales/{es,en}/brand.json` | F2 | `BrandPage.test.tsx`: elegir, ejemplo, código inválido, avisos, guardar, deshacer, usar una versión, 409 con lo mío intacto, solo lectura y permiso retirado. Teclado y lector |
| F4 · Las letras · pendiente | Las siete, cada una con su ajuste de ancho | `src/shared/brand/fonts.ts` · los paquetes `@fontsource` · `size-adjust` de cada una | F1 | `fonts.test.ts`: se baja solo la elegida, ninguna pasa el 1 % del ancho de Inter ya ajustada y las cifras miden igual. La pasada visual con la más ancha no corta nada |
| F5 · La tarjeta en el chat · pendiente | La propuesta muestra el antes, el después y la vista previa, con su botón | `areas/business/brand/assistantActions.ts`, de `roles/assistantActions.ts`, con `save` y `refresh` · `app/assistantActionComposition.ts` | F3, B5 y Base de IA E3 | El adaptador dibuja todo lo que se guarda y manda lo que se ve. Abrir en la pantalla carga lo propuesto sin guardarlo |
| F6 · Sacar las muestras · pendiente | Las cuatro marcas de ejemplo ya no están adentro de la aplicación | `Topbar.tsx` y `MorePage.tsx` sin `BrandSelector`. Queda en el ingreso y la portada · `matriz-cierre.mjs` y `prueba-usuarios.mjs` cambian de marca con `organizationBrand` en lugar del selector, y suman cuatro marcas difíciles | F2 y la decisión de Ezequiel | Ninguna pantalla privada muestra el selector. La pasada de cierre recorre ocho marcas y no agrega avisos |

**Antes de dar por buena F2,** pasar la prueba de contraste del diseño sobre la app: quince pantallas, dos anchos y diez marcas. Cero textos nuevos por debajo del mínimo.

## Entrega 2 · Logo e ícono

**K2.** Las cuatro rutas de imágenes, y `logo` e `icon` en `GET /brand` y en `/api/me`: `{ key, width, height, tone }`.

| Tarea | Qué queda | Archivos y de dónde se copia | Espera | Prueba y resultado |
|---|---|---|---|---|
| B7 · Las imágenes (R) · pendiente | El uso `brand:image`, con sus medidas y la luz del logo | `BrandFileUseContributor.cs`, de `FormsFileUseContributor.cs` · columnas en `OrganizationBrand` y su migración · en Infrastructure, con SkiaSharp: volver a dibujar, achicar y medir la luz, declarado en el uso como hoy la miniatura · en el inventario, `StoredFiles` y `StoredFileLinks` pasan a `quien confirma` y salen sus cinco líneas de `StorageCrossings.txt` | la 1 | `BrandImageTests`: un SVG con otro nombre, un archivo dañado, 5 MB, 1 × 5000, un ícono que no es cuadrado. Ninguno entra. Una foto con su ubicación y un PNG con algo pegado al final entran limpios, y un logo de 4.000 px queda en 800 |
| B8 · Subir, quitar y volver (R) · pendiente | Las rutas, la acción de quitar y las exclusiones | `OrganizationBrandController.cs` · `StoredFileWriter` para liberar la que sobra · `StoredFileResults` suma la variante que el navegador puede guardar · `brand.image.remove@1` · `CapabilityCoverage/brand.tsv` | B7 | `BrandImageEndpointTests`: 409 entre subir y guardar colores, 404 con la imagen de otra organización y con una clave vieja. Las exclusiones se prueban llamándolas |
| B9 · El logo de siempre (R) · pendiente | Los logos ya cargados pasan a la marca sin que nadie haga nada | lectura con respaldo en `PublicPageReader`, las dos rutas públicas del logo (sitio y directorio), `FormPdfOrganizationBuilder` y `FormEmailBrandingBuilder` · un trabajo que corre una vez entre todas las copias, por lotes · `PublicPageService` deja de guardar el logo | B8 | `BrandLogoMigrationTests`: dos copias a la vez, corte en el medio y una organización con logo nuevo, que no se pisa. MO-06 |
| F7 · Subirlos · pendiente | «Logo e ícono» en el editor | `BrandImageField.tsx`, con `useFileUpload` · en Página pública, el logo sin botones y «Cambiar en Marca» | K2 y F3 | Lo que está sin guardar en los colores no se pierde. Error debajo del campo, quitar, volver al anterior y borrarlo |
| F8 · Verlos · pendiente | Menú, menú contraído, «Más» y la pestaña | `BrandLogo.tsx`: fondo si se pierde y nombre al lado si es casi cuadrado · título e ícono de la pestaña | F7 | Logo apaisado, cuadrado, oscuro y blanco, en menú claro y oscuro. Si la imagen no carga, se ve el nombre |

**Un despliegue después** se borran `PublicPages.LogoBytes` y `LogoContentType`. Va como tarea aparte, con su fecha.

## Entrega 3 · Hacia afuera

**K3.** `brand` en `GET /api/public-site` y `GET /api/brand-logos/{publicKey}`, anónima.

| Tarea | Qué queda | Archivos y de dónde se copia | Espera | Prueba y resultado |
|---|---|---|---|---|
| B10 · Página pública (R) · pendiente | La marca en el sitio, leída sin sesión y solo si está publicada | `PublicSiteService.cs`, con un alcance como el de `TenantSettingsLoader` y su alta en `TenantScopeUsageTests` · etiqueta `PublicSites` · `NeedsScreen` en las dos acciones cuando está publicada | la 2 | `PublicSiteTests`: borrador, suspendida y bloqueada responden 404 sin la marca. Con sesión de Acme, el sitio de Beta se ve con la de Beta |
| B11 · Correos y PDF · pendiente | El logo entero, el botón en su color y «El de la marca» en los PDF | `EmailNoticeHeader` suma medidas y colores · `EmailTemplateRenderer.cs`: `HeaderHtml` y el botón · `FormPdfOrganizationBuilder.cs`, sin depender de la publicación · `Tenants.PublicBrandKey` y su ruta | B10 | Correos con logo apaisado, cuadrado y sin logo. Un botón amarillo lleva letra oscura. La clave no dice de qué organización es y una suspendida da 404 |
| B12 · Logo de Plataforma · pendiente | Se sube en lugar de escribir una dirección | `PlatformSettings`, `PlatformStoredFiles` y su `SecurityEvent` | B11 y el turno de `PlatformSettings` | Se ve el de antes hasta subir uno. Pide motivo y segundo factor |
| F9 · El sitio con su marca · pendiente | `SiteLayout`, `PublicPageCard`, la página y el directorio | aplica la regla con la marca del sitio, nunca con la de la sesión | K3 y F8 | MO-02 con la sesión de otra organización abierta |
| F10 · Las pantallas que lo eligen · pendiente | El color de la marca en Diseño del PDF y el logo subido en Configuración de Plataforma | `PdfDesignPage.tsx` · `PlatformSettingsPage.tsx` y `EmailPreview.tsx` | B11 y B12 | Un diseño que ya existe no cambia de color. Uno nuevo arranca con el de la marca |

## Entrega 4 · Colores por pieza

**K4.** Suma `pieces` a `GET` y `PUT /brand`: unas 45 claves, cada una con su token de Tema.

| Tarea | Qué queda | Archivos y de dónde se copia | Espera | Prueba y resultado |
|---|---|---|---|---|
| B13 · Piezas · pendiente | La tabla de piezas y sus pares de contraste | `Domain/Branding/BrandPiece.cs` · `tenant.OrganizationBrandPieces` · `brand.pieces.edit@1`, con pantalla | la 1 y su tablero | Un par propio que no se lee da 400 con el color más parecido que sí. Lo automático nunca falla |
| F11 · La lista · pendiente | Los grupos plegables con «Automático» y «Propio» | dentro de `areas/business/brand/` | K4 | «Usar el más parecido» resuelve cada error. Los avisos siguen distinguiéndose entre sí |

**Antes de K4 hay que dibujarla** y nombrar los tokens que faltan: gráficos y burbujas del chat no tienen hoy uno propio.

## Casos y tareas

| Caso | Tareas responsables |
|---|---|
| [MO-01](spec.md#aceptación-de-contrato) | B1, F1–F3 |
| [MO-02](spec.md#aceptación-de-contrato) | B2, B3, B8, B10, F2, F9 |
| [MO-03](spec.md#aceptación-de-contrato) | B2, B3, F3 |
| [MO-04](spec.md#aceptación-de-contrato) | B3, B8, F3 |
| [MO-05](spec.md#aceptación-de-contrato) | B3–B5, F3, F5 |
| [MO-06](spec.md#aceptación-de-contrato) | B9, F7 |

## Qué va a la par y con quién choca

- **Entrega 1:** después de K1, el back entero y F1 y F4 van a la vez. F2 y F3 esperan a Carpetas. B6 va suelta después de B1.
- **Entregas 2 y 4** no se tocan entre sí, salvo la migración. La 3 va después de la 2.

| Dónde | Con quién | Cómo se evita |
|---|---|---|
| `navigation/business.ts`, `common.json`, `Sidebar.tsx`, `MorePage.tsx` | Carpetas, y después Módulos, Notificaciones y Soporte | Marca suma **una** entrada, entre Configuración y Página pública, con Carpetas ya en `main` |
| `Topbar.tsx` | Base de IA (E1a), que suma su ícono en la misma barra | F6 entra antes o en el mismo momento, avisado |
| Migraciones | todos | una por entrega, y dos abiertas como mucho. La segunda en entrar se rehace |
| `openapi.json`, `schema.d.ts` | todos | se regeneran, no se mezclan a mano |
| `PlatformSettings` | Módulos, paneles y Soporte | solo B12, en su turno |
| `EmailTemplateRenderer.cs` | Notificaciones y Soporte | B11 avisa antes: cambia la cabecera que usan todos |
| La ubicación de `StoredFiles` | E10-H, H02 a H09 | B7 avisa antes de cambiarla: suma un lado a las tablas que viven en las dos bases |
| `PublicPages` y el logo | KAN-453 y KAN-334 | B9 resuelve el logo. KAN-453 conserva los adjuntos del Asistente |

## Qué puede salir mal

| Riesgo | Cómo se frena |
|---|---|
| Una pantalla nueva pone letra blanca sobre el color elegido | `theme-tokens.test.ts` exige que `--marca-boton` vaya con su letra, y la pasada de cierre corre con un amarillo |
| El back y el front calculan distinto | el mismo archivo de casos y la misma prueba al azar en los dos repos |
| Quedan colores de la organización anterior | al cambiar se vuelve primero a los de siempre. `BrandProvider.test.tsx` mira que no quede ninguna variable |
| La vista previa tarda al arrastrar el selector | la cuenta tarda unos 5 ms por marca. Se dibuja una vez por cuadro |
| Alguien pone la marca de otra empresa o algo ofensivo | en la app lo ve solo su gente. Hacia afuera, Plataforma ya puede despublicar o suspender |
| Se copia un logo dos veces o se pierde al pasarlo | B9 es repetible, no pisa uno nuevo y no borra la columna vieja hasta el despliegue siguiente |

## Revisión y cierre

La [de siempre](../../guides/conducir-una-etapa.md), una por entrega. Temas de riesgo: **aislamiento** (caché, RLS y el sitio público), **archivos** (entrega 2) y **efectos** (correos, entrega 3).

Con cada entrega: ficha `docs/features/marca.md`, con la matriz vigente; manual `docs/manual/organizacion/marca.mdx`, con «Para probar» y capturas; `tema.md` del front; `organizaciones.md` y `sitio-publico.md` por el logo; el artículo de ayuda y las herramientas MCP con su ejemplo.

## Verificación de la etapa

| Qué | Entrega 1 |
|---|---|
| E2E real | guardar y ver en otra sesión, dos organizaciones con caché caliente, 409, permiso retirado y volver atrás |
| Galería | MO1 a MO4 y MO7, a 1440 y 390 |
| Contraste | la prueba del diseño sobre la app: cero textos nuevos por debajo del mínimo |
| Recorrido | elegir un amarillo, guardar, mirar cinco pantallas, pasar a otra organización y a Personal, deshacer, volver a la de fábrica. Intentar romperla: doble toque, código inválido, dos pestañas y el celular a la vez |
| Las diez preguntas | en los canales que la base tenga prendidos, con y sin permiso |

Las entregas 2 a 4 suman sus tableros, sus casos y las preguntas 6, 9 y 10 con su respuesta nueva.

## Cambios al contrato

Ninguno todavía.
