# Marca de cada organización · Plan

> Premisas · 🔴 0 · 🟡 0

**Estado:** en curso · segunda y tercera entrega programadas, falta integrarlas y el recorrido en el navegador. Quedan B5 y el botón de F5, que esperan E3 de la Base de IA, el pase del logo viejo, que va un despliegue después, y el logo de los correos de Plataforma (B12), que no tiene tablero aprobado. La cuarta espera su diseño.

**Quién:** el código de la segunda y la tercera lo hizo un agente del 02/01/2027 en la rama `claude/marca`. Lo revisa otro, contra la especificación y la [condición de cierre](../../guides/condicion-de-cierre.md). El guardado directo en el chat y la restauración por conversación dependen de Base de IA E3. Hasta entonces, la propuesta se confirma en la pantalla.

**Spec:** [principal](spec.md) · [Colores](spec-parte-colores.md) · [Imágenes](spec-parte-imagenes.md) · [Canales](spec-parte-canales.md) · [Cómo se cierra](spec-parte-cierre.md) · [Tableros MO](../../../../ArquitecturaBaseMutitenantFront/docs/design/estudio/MO-Marca/README.md).

**Resultado exigido.** Una organización elige sus colores y su letra, los ve antes de guardar, los aplica para todos y puede volver atrás. Elija lo que elija, todo se lee. Quien está en dos organizaciones nunca ve mezcladas las dos.

**Control de integración.** Con Exportar, Avisos y MOTOR instalados, la selección parte de las herramientas autorizadas. Mantener las dos lecturas, la edición, sus explicaciones y el límite de 32.700. Probar Auditoría sin Marca entre las lecturas iniciales, Formularios con cuarenta preguntas y diez usuarios, y la consulta de Marca en español e inglés. El proveedor local de prueba permite verificar la selección y los datos enviados. Evaluar las respuestas de un modelo real requiere autorización aparte.

**Qué sigue en B5 y F5.** Hasta E3 la propuesta abre el editor. El guardado por MCP usa el escritor vigente y compara la versión. Para confirmar en la conversación o restaurar por herramienta faltan el escritor común, la autorización al confirmar, el recibo en la misma transacción y la recuperación ante un corte. F5 requiere además revalidar versión y permisos al tocar el botón y al entregar la respuesta. WhatsApp del empleado espera E2 para consultar y E2 más E3 para cambiar. No habilitar este flujo con la identidad de un cliente.

**Claude u otra IA.** [Operaciones y exclusiones](spec-parte-canales.md#matriz-por-operación) de Empresa. En esta entrega la integración con permiso recibe datos y puede guardar una versión. El detalle visual se revisa en Marca. La confirmación en la conversación y la restauración por herramienta esperan B5 y F5.

## Las entregas

| Entrega | Sirve para | Tareas | Espera |
|---|---|---|---|
| **1 · Colores y letra** | que cada cliente vea la aplicación con sus colores, desde la pantalla o pidiéndolo por chat | K1, B1–B5, F1–F6 | El aviso del coordinador. Carpetas, que esperaban F2 y F3, ya está en `main`, y los tableros MO1 a MO4 y MO7, aprobados |
| **2 · Logo e ícono** | que se vea su logo en el menú, en la pestaña y donde hoy sale el de Página pública | K2, B7–B9, F7–F8 | la 1, los tableros MO5 y MO6 (el logo en Página pública) y Base de IA E1b |
| **3 · Hacia afuera** | que sus clientes lo reconozcan en la página, los correos y los PDF | K3, B10–B12, F9–F10 | la 2 y el tablero MO6 |
| **4 · Colores por pieza** | marcas que quieren elegir hasta el borde de un campo (294) | K4, B13, F11 | la 1, un tablero nuevo y haber usado la 1 con marcas reales |

**La edición en pantalla funciona sin IA.** B4 usa E1a y E1b. El cierre de los canales queda abierto hasta B5 y el botón de F5.

**Decidido el 31/12/2026:** solo «Cambiar la configuración» cambia el logo, y sale en correos y PDF aunque la página no esté publicada, salvo bloqueo de Plataforma o suspensión.

## En todas las tareas

Rigen las [reglas que no se negocian](../../../AGENTS.md#reglas-que-no-se-negocian). Lo que acá se olvida fácil:

- **La [receta de un área](../../guides/agregar-un-area.md):** puerto en `Interfaces/`, servicio con su `Registration`, validador en `Validation/Branding/`, una sola unidad de trabajo por guardado, `OperationLog` en cada método público y `ToString()` sin datos en los pedidos.
- **Cada carpeta nueva** lleva su `AGENTS.md` de una línea, su `CLAUDE.md` y su fila en `arbol.md`: `Branding` en Domain, en Application y en Infrastructure; `shared/brand` y `business/brand` en el front (`HarnessTests` y `harness.test.ts`).
- **Cada archivo con lógica** dice arriba, en una o dos líneas, para qué existe.
- **El núcleo no nombra módulos** (`CoreTextsNeutralTests`). Quién guardó sale de los textos de Auditoría, y los correos y los PDF son «lo que manda la organización».
- **Cada commit que se nota** trae su manual con «Para probar» y su prueba, o `QA-interno` (`scripts/docs-site/impacto.mjs`).
- **Ninguna prueba se afloja ni sube una línea base.** Si algo no entra en `MethodSizeTests` o `DuplicateCodeTests`, se parte o se comparte.

## Entrega 1 · Colores y letra

**Carga inicial.** Para mantener el límite de 440 kB de Empresa se cargan a demanda la paleta y la tabla de Inicio cuando hay pendientes. Si la sesión cambia durante la descarga, se descarta la marca anterior.

### K1 · Contrato (R) · hecha

- `GET` y `PUT /api/organization/brand`, implementadas en B3 y retiradas de las excepciones de `ClosedStageNo501ContractTests`. `organizationBrand` en `MeResponse`, optativo. La respuesta del `PUT` lleva `[ResponseVersion("Version")]`. El `openapi.json` lo escribe el build.
- Límites y errores del contrato: `maxItems`, 10 en `revisions` y 8 en `adjustments`, y `BrandErrors.cs` con sus dos textos en `Errors.resx` y `.en.resx`. El error de un color nombra cuál, `colors.{piece}`, y la descripción de los colores dice `#RRGGBB` y que `null` es «Automático».
- `brand-palette.json` con los casos, los pares y la lista de tokens. Lo cuidan `BrandPaletteRuleTests` en el back y `palette.test.ts` en el front, que lee el archivo del repo hermano.
- **Prueba:** `ExplicitRouteInventoryTests`, `VersionedContractTests`, `GrowingCollectionContractTests`, `ErrorCodeTests` y `npm run contracts:check`.

### Back

**Back.**

> K1 y B1 están hechas. Ejecutá B2 a B5 en orden. Copiá el archivo que nombra cada fila. Una migración sola, en B2, y avisá al coordinador antes de generarla.

| Tarea | Qué queda | Archivos y de dónde se copia | Espera | Prueba y resultado |
|---|---|---|---|---|
| B1 · La regla · hecha | Los colores, las letras y la cuenta que los hace legibles, sin base de datos | `Domain/ValueObjects/BrandColor.cs` · `Domain/Branding/` nuevo: `BrandPalette.cs`, `BrandPaletteRule.cs`, `BrandAdjustment.cs`, `BrandFont.cs`. La cuenta, de `<regla>` en `escenas.js` de MO-Marca, con `AwayFromZero` · las carpetas `Branding` en `scripts/tocado/destinos.mjs` | K1 | `BrandPaletteRuleTests`: los veinte casos dan **exactamente** esos tokens y avisos. Con 2.000 marcas al azar y semilla fija se cumplen los 22 pares. `destinos.test.mjs` |
| B2 · Guardar y leer (R) · hecha | Las dos tablas, con su aislamiento, y la lectura con caché | `OrganizationBrand.cs`, de `TenantSettings.cs` · `OrganizationBrandRevision.cs`, de `FormPdfDesignRevision.cs`: sin `IAuditable`, con persona o integración · `Persistence/Configurations/Tenant/`, `Repositories/`, `Readers/OrganizationBrandReader.cs` con su cargador, de `TenantSettingsReader.cs` · `UniqueKeys`, para el 409 de dos primeros guardados · `CacheTags`, `CacheKeys` y su fila en la ADR 0052. La marca avanza también `PublicSites`: la etiqueta va un despliegue antes que quien la lee · la migración con `EnableTenantRls` y el `GRANT` a `mt_app` | B1 | `OrganizationBrandPersistenceTests`: RLS entre dos organizaciones y el tope de diez versiones. `OrganizationBrandCacheTests`: con la caché caliente, un guardado en una copia se ve en la otra, Acme nunca recibe la de Beta y con Redis caído se lee de la base |
| B3 · Rutas, sesión y MCP (R) · hecha | Ver, guardar, volver atrás, `/api/me`, la auditoría en palabras y la acción con su escritor | `Services/Branding/OrganizationBrandService.cs` y su `Writer`, de `OrganizationSettingsService.cs`; el primer guardado, de `PublicPageService.cs` · `UpdateOrganizationBrandRequestValidator.cs` · `OrganizationBrandController.cs`, de `OrganizationSettingsController.cs`: las dos rutas salen del 501 y de su lista · el área `marca` y sus respuestas en [integrarse con lo común](spec-parte-cierre.md#con-qué-se-integra) · la marca se lee en `ProfilePreferencesResolver.cs`: `ProfileSnapshotBuilder` ya tiene sus ocho dependencias · `Audit.resx` y `.en.resx`: los siete campos · `brand.edit@1` en `OrganizationBrandActionSource.cs`, de `FormSettingsActionSource.cs` (también una fila por organización, versión 0 si no hay), y su escritor, de `FormSettingsMcpWriter.cs`, al lado de `RoleMcpWriter.cs`, con su ejemplo en `docs/features/mcp.md` · `Resources/Branding.resx` y `.en.resx` | B2 | `OrganizationBrandEndpointTests`: 200, 400 en su campo, 403, 409 en la edición y en dos primeros guardados a la vez; guardar lo mismo no suma versión y veinte de un programa cuentan una. `MeTests`: `null` en Personal, Plataforma y organización suspendida. `OrganizationBrandAuditTests`: «Color principal: antes → después», en **un** renglón. `CapabilityCoverageTests`, `McpDocumentationTests` y `CommonPieceIntegrationTests`. `BrandActionSourceTests`: cambiar un solo color deja los otros como estaban |
| B4 · Preguntar · lecturas y ayuda verificadas con MOTOR | `org_brand@1`, `org_brand_preview@1`, la pantalla y la ayuda | `Services/Branding/OrganizationBrandReadSource.cs`, de `RoleReadSource.cs` · `OrganizationBrandScreenSource.cs` · `Help/Articles/brand/`, para cualquier miembro | B3 y Base de IA E1a; las palabras de la ayuda, E1b | `OrganizationBrandReadSourceTests`, `OrganizationBrandTurnTests` y las preguntas 1, 4, 6, 8 y 10 con y sin permiso. La evaluación de redacción con un proveedor real queda para la batería autorizada |
| B5 · Confirmar con el botón (R) · pendiente | `brand.edit@1` con botón y `brand.restore@1` | `OrganizationBrandActionSource.cs` y su escritor, que pasa a `IAssistantActionWriter`, sirve también para WhatsApp y deja su recibo con `BindReceipt` en la misma transacción · sus casos y su escenario | B4 y Base de IA E3 | La batería común y las preguntas 2, 3, 5 y 7. Dos toques guardan una vez, y el segundo contesta «Eso ya está hecho». Con un «volvé» y la tarjeta sin confirmar no propone la anterior |

**Controles que B2 tiene que dejar en verde** porque hay tablas y un cargador nuevos: `StorageLocationTests` (las dos tablas, `central`, en el inventario), `DataClassificationTests`, `TableRetentionTests` (se conservan: una fila y hasta diez, no crecen con el uso), `PersonalDataPurgeTests` (quién guardó), `CacheArchitectureTests` y `TenantScopeUsageTests` (el cargador entra a la organización). Nada consulta cada tanto: no hay trabajos ni mensajes nuevos.

### Front

**Front.**

> F1 y F4 están hechas. Ejecutá F2, F3, F5 y F6. F2 y F3 tocan el menú y el marco, sobre lo que dejó Carpetas en `main`. Copiá los tableros MO1 a MO4.

| Tarea | Qué queda | Archivos y de dónde se copia | Espera | Prueba y resultado |
|---|---|---|---|---|
| F1 · Los tokens · hecha | La hoja de estilos lista para cualquier marca, **sin un cambio a la vista** salvo dos textos que ganan contraste | `src/index.css`: `--marca-boton` y los suyos, `--portada-fin`, `--cab-acento` y `--cabecera-titulo`, con el valor de hoy · las seis reglas de [la barra de color](spec-parte-colores.md#la-barra-de-arriba-de-color), y `data-cabecera` en la muestra Del Sud · `button.tsx`, `Fab.tsx`, `ErrorPageFrame.tsx` y el botón de la página pública usan `--marca-boton` · `DataTable.tsx`: la columna que ordena · `PhoneHomeSheet.tsx`, `OptionsDialog.tsx` y `CatalogFieldsDialog.tsx`: los dos arreglos de contraste · sobre un encabezado `--cab`, `--marca-tx` vale `--cab-acento`: una sola regla en `index.css`, para los de hoy y los que vengan · con `[data-enlaces]`, lo que lleva `text-[var(--marca-tx)]` **y** `hover:underline` va siempre subrayado: un nombre de un listado o un botón, no. Se suma la segunda clase a `PendingIdentity.tsx`, `PhoneHome.tsx`, la acción de la barra del celular, en `Page.tsx`, los botones que `List.tsx` vuelve texto en el celular y la acción de un aviso pasajero · `docs/architecture/tema.md`, que es donde mira quien arma otra pantalla | K1 | `theme-tokens.test.ts`: los tokens nuevos valen lo mismo que los de hoy, un enlace de texto en `--marca-tx` lleva `hover:underline`, un fondo con `--marca-boton` lleva siempre `--marca-boton-tx`, `--t3` no va sobre `--cab`, cada forma de pintar `--cab` tiene su regla para el texto de marca, y se actualiza la línea que fija el degradé. La pasada visual en las cuatro marcas no cambia |
| F2 · Aplicar la marca (R) · hecha | La app se pinta con la marca de la organización y se despinta al salir | `src/shared/brand/` nuevo: `palette.ts` (la regla), `palette.json` (los ejemplos y los valores de fábrica) y `applyBrand.ts`. Escribe una hoja dentro de `@media screen`, con más peso que `:root[data-brand]`: en línea le ganaría a la de impresión · `BrandProvider.tsx` y `brandContext.ts`: en Empresa, la de `/api/me`; en Personal, Plataforma y sin sesión, la de siempre, y también en las páginas públicas (portada, directorio, términos y privacidad), aunque la sesión sea de Empresa. Pone `data-enlaces` si la regla lo pide y la letra en `--font-sans`. **Con sesión, `data-brand` es siempre `generico`:** hoy la muestra elegida en el ingreso queda pegada adentro. Nada se guarda en el navegador | K1 y Carpetas | `palette.test.ts`: los mismos veinte casos, los 22 pares con 2.000 al azar y solo los tokens de la lista. `BrandProvider.test.tsx`: Acme → Beta → Personal sin restos, dos pestañas, recarga, salida, y muestra elegida en el ingreso. Los valores de `palette.json` son los de `index.css`: así `theme-tokens.test.ts` no se afloja, y frena también `oklab`, `lab`, `lch`, `hwb` y `color()`. `npm run tamano`: la entrada no pasa su tope. En el navegador, con Poppins, la letra de `body` es Poppins |
| F3 · El editor · hecha | Administración › Marca completa | `src/areas/business/brand/` nuevo, de `settings/pages/SettingsPage.tsx`: `BrandPage`, `BrandHistory` y `api/brand.ts`, con `useEditPage`, `ConcurrencyBanner` y `Picker` para la letra · `shared/ui/fields/ColorField.tsx`, nuevo, sobre `ParsedTextField`: hoy el único color se elige de una lista · «Nueva» y «La de ahora» son dos vistas de lo mismo: `SegmentedControl`, sumada a `picker-usage.test.ts` · `src/shared/brand/BrandPreview.tsx`, que no hereda nada de la marca puesta y se redibuja una vez por cuadro: arrastrar el selector no la traba · `navigation/business.ts` y `src/app/routes.tsx` · `locales/{es,en}/brand.json` | F2 | `BrandPage.test.tsx`: elegir, ejemplo y «Volver a lo que tenías», código inválido, avisos, guardar, deshacer, usar una versión, 409 con lo mío intacto, solo lectura y permiso retirado. Con una barra de color puesta, la vista previa de «la de fábrica» sale sin ella. Cargando, error con «Reintentar» y sin permiso. **axe** en cada estado, teclado, y a 390 y 320 |
| F4 · Las letras · hecha | Las siete, cada una con su ajuste de ancho | `src/shared/brand/fonts.ts` · los paquetes `@fontsource` · el ancho y el alto de cada una, ajustados a Inter · `src/index.css`: `--font-sans` en `@theme` y no en `@theme inline`, que copia el valor y deja la app siempre en Inter · la licencia de las siete, en `public/licencias-letras.txt` | F1 | `fonts.test.ts`: se baja solo la elegida, ninguna pasa el 1 % del ancho de Inter en las cuatro gruesas que usa la app (400 a 700), un renglón mide lo mismo y las cifras también. La pasada visual no corta nada |
| F5 · La propuesta en el chat · editor listo · botón pendiente de B5 | Primero, abrir Marca con lo propuesto cargado, como hoy. Después, la tarjeta con el antes, el después, la vista previa y su botón | `areas/business/brand/assistantActions.ts`, de `roles/assistantActions.ts` · `app/assistantActionComposition.ts` · después, `save` y `refresh` | F3 y B3; el botón, B5 y Base de IA E3 | `coverage.test.ts` pide un adaptador por acción: la primera parte entra **junto con el contrato de B3**. El adaptador dibuja todo lo que se guarda y manda lo que se ve |
| F6 · Sacar las muestras · hecha | Las cuatro marcas de ejemplo ya no están adentro de la aplicación | `Topbar.tsx` y `MorePage.tsx` sin `BrandSelector`. Queda en el ingreso y la portada · `matriz-cierre.mjs` y `prueba-usuarios.mjs` cambian de marca con `organizationBrand` en lugar del selector, y suman cuatro marcas difíciles | F2. Ezequiel lo aprobó el 26/12/2026 | Ninguna pantalla privada muestra el selector. La pasada de cierre recorre ocho marcas y no agrega avisos |

**Antes de dar por buena F2,** pasar la prueba de contraste del diseño sobre la app (`pruebas/contraste.mjs` de [MO-Marca](../../../../ArquitecturaBaseMutitenantFront/docs/design/estudio/MO-Marca/README.md#la-regla-de-colores)), que desde F1 ya no simula nada: quince pantallas, dos anchos y doce marcas, y otra vez con `dialogos`, que abre cada diálogo y menú de las galerías. Cero textos nuevos por debajo del mínimo.

## Entrega 2 · Logo e ícono

**Permiso del logo · decisión del 31/12/2026.** Solo «Cambiar la configuración» sube, quita o restaura el logo, aunque la página esté publicada. Página pública lo muestra y lleva a Marca. MO5 y MO6 aprobados en los dos tamaños.

**K2.** Las rutas de imágenes, y `logo` e `icon` en `GET /brand` y en `/api/me`. El detalle, en [Imágenes](spec-parte-imagenes.md#rutas).

| Tarea | Qué queda | Archivos y de dónde se copia | Espera | Prueba y resultado |
|---|---|---|---|---|
| B7 · Las imágenes (R) · hecha | El uso `brand:image`, redibujado, con sus medidas y la luz del logo, la tabla y su auditoría | `BrandFileUseContributor.cs`, de `FormsFileUseContributor.cs` · `OrganizationBrandImage.cs`, auditable, y su tabla, nueva y en una sola migración. Avanza las mismas etiquetas que la marca · `Audit.resx` y `.en.resx`: logo e ícono · volver a dibujar la imagen es la pieza «limpiar la imagen» de `FileUseDefinition` y `FileIntake.cs`, que [hace Soporte](../plan-de-desarrollo.md#seis-desarrollos-en-tandas) (S1, B2). Acá se le suma, con SkiaSharp, achicar y medir la luz. Si Soporte todavía no entró, la hace esta tarea · en el inventario, `StoredFiles` y `StoredFileLinks` pasan a `quien confirma` y salen sus líneas de `StorageCrossings.txt`, también las que haya sumado Soporte | la 1 | `BrandImageTests`: un SVG con otro nombre, un archivo dañado, 5 MB, 1 × 5000 y un ícono que no es cuadrado no entran. Una foto con su ubicación y un PNG con algo pegado al final entran limpios. Un logo de 4.000 píxeles queda en 800. Auditoría dice qué imagen cambió y quién, también si fue el sistema. Los controles de B2, otra vez |
| B8 · Subir, quitar y volver (R) · en curso, falta probar la acción del Asistente | Las rutas, la acción de quitar y las exclusiones | `OrganizationBrandImagesController.cs` · `BrandUploadSlotAttribute.cs`, de `FormsEntryUploadSlotAttribute.cs`, con `[RequestSizeLimit]`, `[RequestFormLimits]`, sus dos 429 y su fila en [cuotas](../../rules/cuotas.md): el tope por defecto es 1 MB para todo el pedido · `StoredFileWriter` para liberar la que sobra · `StoredFileResults` suma la variante con ETag · `brand.image.remove@1` · `CapabilityCoverage/brand.tsv` | B7 y Base de IA E1b: hoy la lista de motivos está llena | `BrandImageEndpointTests`: dos subidas a la vez, 404 con la imagen de otra organización, con una clave vieja y con una quitada, 304 si no cambió, y la anterior solo con `settings.read`. `RequestBodyLimitTests`. Las exclusiones se prueban llamándolas |
| B9 · El logo de siempre (R) · en curso, falta repetir las pruebas del logo viejo y el pase | El de la marca sale donde hoy sale el de Página pública, y los ya cargados pasan solos | `PublicPages` guarda el identificador de la imagen vigente, y de ahí salen `DirectoryReader.cs`, `logoUrl`, `?v=` y el ETag · crear la página copia la imagen vigente, si ya hay una · `PublicSiteService.cs` y la ruta del directorio entran a esa organización para abrir el archivo, con su alta en `TenantScopeUsageTests` · respaldo en `PublicPageReader`, `FormPdfOrganizationBuilder` y `FormEmailBrandingBuilder` · en `EmailTemplateRenderer.cs`, el logo con su proporción y su fondo · `BrandLogoWriter` escribe en los dos lugares y pasa el viejo: lo usan el primer cambio en Marca y, un despliegue después, el pase | B8 | `BrandLogoMigrationTests`: dos copias a la vez, corte en el medio, organización con logo nuevo, quitar antes y después, página en borrador, bloqueada y creada después del logo. **La versión anterior, leyendo la misma base, muestra el logo nuevo y no uno quitado.** Con un logo nuevo, quien ya visitó la página lo ve. MO-06 |
| F7 · Subirlos · hecha | «Logo e ícono» en el editor | `BrandImageField.tsx`, con `useFileUpload` · en Página pública, el logo sin botones y, según el permiso, «Cambiar en Marca» o quién lo cambia | K2 y F3 | Dice que se guarda al subirlo. Lo que está sin guardar en los colores no se pierde. Error debajo del campo, quitar, volver al anterior y borrarlo |
| F8 · Verlos · hecha | Menú, menú contraído, «Más» y la pestaña | `BrandLogo.tsx`: fondo si se pierde y nombre al lado si es casi cuadrado. Pide la imagen con `httpClient` y la pinta como `data:` · título e ícono de la pestaña, que vuelven a los de siempre al salir | F7 | Logo apaisado, cuadrado, oscuro y blanco, en menú claro y oscuro. Si la imagen no carga, se ve el nombre. **Con la política de seguridad de producción,** como `pdf-preview-csp.test.mjs` |

**Los pasos que siguen** para el logo viejo van en tareas aparte, con su fecha: el pase un despliegue después de B9 (sin reloj: al arrancar, una señal, y un mensaje por organización que tenga uno sin pasar, de `WhatsAppFlowRetirementSafetyNetParticipant.cs`, con su alta en `BackgroundCatalogTests`), dejar de leer y escribir la columna con cero pendientes, y borrarla recién en el siguiente. Si se borra antes, falla la versión anterior, que todavía atiende.

## Entrega 3 · Hacia afuera

**K3.** `brand` en `GET /api/public-site`, `GET /api/public-site/icon` y las rutas del logo de Plataforma.

| Tarea | Qué queda | Archivos y de dónde se copia | Espera | Prueba y resultado |
|---|---|---|---|---|
| B10 · Página pública (R) · hecha | Los colores, la letra y el ícono en el sitio, leídos sin sesión y solo si está publicada | `PublicSiteService.cs`, con el alcance que dejó B9 y clave de caché `s:` · etiqueta `PublicSites` · `brand.edit@1` y `brand.restore@1` pasan a `ConfirmIn = Screen` | la 2 | `PublicSiteTests`: borrador, suspendida y bloqueada responden 404 sin la marca. Con sesión de Acme, el sitio de Beta se ve con la de Beta |
| B11 · Correos y PDF (R) · en curso, falta repetir el bloqueo sin página | El logo adentro del correo de una regla, la línea de color y «El de la marca» en los PDF, con el freno de Plataforma | `EmailMessage` suma el logo y `EmailChannelSender.cs` lo abre al despachar, como un adjunto · `MimeMessageFactory.cs`: imagen adentro del cuerpo · `EmailTemplateRenderer.Notice.cs`: la cabecera · `OrganizationLetterheadBuilder`, del núcleo, en lugar de `FormEmailBrandingBuilder` y `FormPdfOrganizationBuilder`: [la toma cualquier área](spec-parte-cierre.md#un-correo-o-un-pdf-de-otra-área), sin depender de la publicación y sí del bloqueo · `PdfRenderer.cs`: el encabezado que hoy dibuja `FormPdfRenderer.cs` · `PlatformPublicSiteWriter.cs`: bloquear sin página creada · `FormPdfDesignPolicy.cs`: un dato aparte para «El de la marca», porque el color vacío ya quiere decir el del sistema. Valida con `BrandColor`, no con su expresión propia. Sin principal elegido la regla no devuelve `--marca`: va el de fábrica. Los dos se aprenden a leer un despliegue antes: el canal, a poner el logo, y el PDF, a tomar el color | B10 | Correos con logo apaisado, cuadrado, claro y sin logo; bloqueada entre encolar y mandar. La invitación y los códigos salen idénticos a hoy. Un diseño viejo no cambia de color. `CommonPieceIntegrationTests` con `membrete`. MO-07 |
| B12 · Logo de Plataforma · pendiente | Se sube en lugar de escribir una dirección, y va adentro del correo | `PlatformSettings` con su vínculo en dos migraciones, `PlatformStoredFiles` y su `SecurityEvent` | B11 y el turno de `PlatformSettings` | Se ve el de antes hasta subir uno. Pide motivo y segundo factor. `EmailLogoUrl` se deja de leer un despliegue después y se borra en el siguiente |
| F9 · El sitio con su marca · hecha | `SiteLayout`, `PublicPageCard`, la página y su pestaña | aplica la regla con la marca del sitio, nunca con la de la sesión: ahí no hay `BrandProvider` | K3 y F8 | MO-02 con la sesión de otra organización abierta |
| F10 · Las pantallas que lo eligen · el PDF, hecho · Plataforma, pendiente con B12 | El color de la marca en Diseño del PDF y el logo subido en Configuración de Plataforma | `PdfDesignPage.tsx` · `PlatformSettingsPage.tsx` y `EmailPreview.tsx` | B11 y B12 | Un diseño que ya existe no cambia de color, y uno nuevo arranca como hoy |

**Sin probar al 02/01/2027.** Está programado y compila. Antes de dar por hecha la entrega hay que correrlo y completar las filas de cierre con su resultado.

- `OrganizationBrandImageTests`: cambiaron después de la última corrida el logo viejo en `OrganizationBrandService.GetAsync`, quitar uno que ya no se puede leer y los diez años de subidas.
- `AssistantActionContractTests` con `brand.image.remove@1`, de `OrganizationBrandImageActionSource.cs`.
- `PublicPageModerationTests`: bloquear sin página daba 500. Se corrigió en `PlatformActionGuard.cs` y no se volvió a correr.
- `OrganizationBrandTurnTests` venció tres veces con la PC al 100 %. No se sabe si es la carga.
- El recorrido en el navegador y la comparación con MO5 y MO6.

**Cómo quedó, donde se apartó de lo escrito.**

- **Dos filas por organización y no cuatro:** cada una guarda la puesta y la anterior, y así la versión es una por imagen.
- **El correo no espera dos despliegues.** La cabecera viaja con el nombre y una marca. El canal busca el logo al mandar y la reemplaza. Una versión vieja manda el nombre, y un logo que se quitó o se bloqueó mientras esperaba no sale.
- **El ícono público sale de la marca de la sesión del sitio,** sin otra columna en `PublicPages`: solo el directorio necesita saber de antemano qué logo hay.
- **El logo viejo se ve también en el menú y en Marca** hasta que alguien lo cambie, para que haya uno solo. El pase solo lo va a mudar de lugar.
- **Con la página bloqueada, el equipo sigue viendo su logo adentro.** Afuera queda el nombre.
- **El PDF** cambió el encabezado y el color. El cuerpo sigue como estaba, sin la tabla de dos columnas que dibuja la lámina.
- **Migración:** `20270102171500_OrganizationBrandImages`.

## Entrega 4 · Colores por pieza

**K4.** Suma `pieces` a `GET` y `PUT /brand`: unas 45 claves, cada una con su token de Tema. **Si no llega, las piezas quedan como están:** un front viejo guarda sin borrarlas.

| Tarea | Qué queda | Archivos y de dónde se copia | Espera | Prueba y resultado |
|---|---|---|---|---|
| B13 · Piezas · pendiente | La tabla de piezas y sus pares de contraste | `Domain/Branding/BrandPiece.cs` · `tenant.OrganizationBrandPieces` · `brand.pieces.edit@1`, con pantalla | la 1 y su tablero | Un par propio que no se lee da 400 con el color más parecido que sí. Lo automático nunca falla. Las versiones incluyen las piezas: volver a una las trae, y la de fábrica las borra |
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
| [MO-07](spec.md#aceptación-de-contrato) | B9, B11 |

## Qué va a la par y con quién choca

- **Entrega 1:** después de K1, el back y F1 y F4 van a la vez. F2 y F3 van sobre lo que dejó Carpetas. B3 y la primera parte de F5 entran juntas.
- **Entregas 2 y 4** no se tocan entre sí, salvo la migración. La 3 va después de la 2.

| Dónde | Con quién | Cómo se evita |
|---|---|---|
| `navigation/business.ts`, `common.json`, `Sidebar.tsx`, `MorePage.tsx` | Carpetas, y después Módulos, Notificaciones y Soporte | Marca suma **una** entrada, justo antes de Página pública, con Carpetas ya en `main` |
| `Topbar.tsx` | Base de IA (E1a), que suma su ícono en la misma barra | F6 entra antes o en el mismo momento, avisado |
| Migraciones | todos | una en cada una de las entregas 1, 2 y 4, y dos en la 3. Dos abiertas como mucho en todo el proyecto. La segunda en entrar se rehace |
| `openapi.json`, `assistant-actions.json`, `schema.d.ts` | todos | se regeneran, no se mezclan a mano |
| `PlatformSettings` | Módulos, paneles y Soporte | solo B12, en su turno |
| El correo: `EmailTemplateRenderer`, `EmailChannelSender` | Notificaciones y Soporte | B9 y B11 avisan antes: es la pieza que usan todos |
| La ubicación de `StoredFiles` | El inventario de datos (H01) | B7 suma ahí el lado nuevo de las dos tablas. No espera a nadie ni se prueba con varias bases: mudar organizaciones está frenado |
| `PublicPages` y el logo | KAN-453 y KAN-334 | B9 resuelve el logo. KAN-453 conserva los adjuntos del Asistente |

## Revisión y cierre

La [de siempre](../../guides/conducir-una-etapa.md), una por entrega, con [cómo se cierra](spec-parte-cierre.md) fila por fila. Temas de riesgo: **aislamiento** (caché, RLS y el sitio público), **archivos** (entrega 2) y **efectos** (correos, entrega 3).

Con cada entrega: ficha `docs/features/marca.md`, con la matriz vigente; manual `docs/manual/organizacion/marca.mdx`, con «Para probar» y capturas, y el de Integraciones, porque un programa con «Cambiar la configuración» recibe solo la herramienta nueva; `tema.md` del front; `organizaciones.md` y `sitio-publico.md` por el logo; el artículo de ayuda y las herramientas MCP con su ejemplo.

## Verificación de la etapa

| Qué | Entrega 1 |
|---|---|
| E2E real | `scripts/recorrido-usuario-marca.mjs` del front con `--etapa=marca` y los casos de API y persistencia. Comprobar guardar y ver en otra sesión, dos organizaciones con caché caliente, 409, permiso retirado y volver atrás |
| Galería | MO1 a MO4 y MO7, a 1440 y 390, y a 320 contra el de 390. A 768, el salto |
| Contraste | la prueba del diseño sobre la app: cero textos nuevos por debajo del mínimo |
| Recorrido | elegir un amarillo, guardar, mirar cinco pantallas, pasar a otra organización y a Personal, deshacer, volver a la de fábrica, imprimir una respuesta. Intentar romperla: doble toque, código inválido, dos pestañas y el celular a la vez |
| Las diez preguntas | en los canales que la base tenga prendidos, con y sin permiso, y lo que una persona también dice |

Las entregas 2 a 4 suman sus tableros, sus casos y las preguntas 6, 9 y 10 con su respuesta nueva.

## Cambios al contrato

- **K1 (26/12/2026).** Los topes y los dos errores entraron con el contrato, y no en B3 y B1 como decía este plan: sin ellos, K1 no puede entrar solo.


## 1. Qué es

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Qué resuelve y para quién](../../rules/documentacion.md) | Sí | MO01P · F3 · El equipo comparte colores y letra | front/src/areas/business/brand/pages/BrandPage.tsx | BrandPage muestra la elección antes de guardarla | Hecho · front/src/areas/business/brand/pages/BrandPage.tsx · BrandPage muestra la elección antes de guardarla |
| ★ [Qué queda afuera](../../rules/capas-y-flujo.md) | Después | B12 · Logo de los correos de Plataforma, B13 · Colores por pieza y el pase del logo viejo, un despliegue después de B9 |  |  | Derivado · B12 |
| ★ [Qué puede fallar](../../rules/result-y-errores.md) | Sí | MO03P · B3 · Distinguir un código inválido de automático | tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Organization/OrganizationBrandEndpointTests.cs | La API devolvió 400 por campo y no guardó | Hecho · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Organization/OrganizationBrandEndpointTests.cs · La API devolvió 400 por campo y no guardó |

## 2. Módulo

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Va en el núcleo o es un módulo](../../rules/modulos.md) | No | Pertenece al núcleo de Empresa |  |  | Revisado · Funciona sin contratar un módulo de Marca |
| ★ [Se quita sin romper nada](../../rules/modulos.md) | Sí | MO05P · B3 · Aislar la edición de los canales opcionales y comprobar su [retiro](spec-parte-canales.md#retiro-de-canales) | src/ArquitecturaBaseMultitenant.Application/Services/Branding/OrganizationBrandService.cs | Al retirar el canal, impedir el descubrimiento y la llamada por nombre. Revalidar antes de entregar y conservar el editor web | Hecho · src/ArquitecturaBaseMultitenant.Application/Services/Branding/OrganizationBrandService.cs · ModuleIsolationTests verificó las capas. IntegrationToolsEndpointTests y AssistantTurnRevocationTests cubrieron el retiro de acceso y la entrega |
| ★ [A quién necesita y quién lo necesita](../../rules/modulos.md) | Sí | MO06P · F2 · Recibir únicamente la selección del perfil | src/ArquitecturaBaseMultitenant.Application/Services/Profile/ProfileSnapshotBuilder.cs | ProfileServiceTests cubrió los tres accesos | Hecho · src/ArquitecturaBaseMultitenant.Application/Services/Profile/ProfileSnapshotBuilder.cs · ProfileServiceTests cubrió los tres accesos |
| ☆ [Se prende por organización](../../rules/modulos-habilitados.md) | No | La organización elige los valores sin suscribirse |  |  | Revisado · Inter y colores de fábrica también funcionan sin guardar |
| ☆ [Podría separarse como servicio](../../rules/capas-y-flujo.md) | No | El perfil necesita una lectura local de configuración |  |  | Revisado · Un servicio remoto agregaría latencia al ingreso |

## 3. Datos y seguridad

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [De quién es cada dato](../../rules/multitenancy.md) | Sí | MO09P · B2 · Separar marca e historial por organización | src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Configurations/Tenant/OrganizationBrandConfiguration.cs | OrganizationBrandPersistenceTests confirmó aislamiento | Hecho · src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Configurations/Tenant/OrganizationBrandConfiguration.cs · OrganizationBrandPersistenceTests confirmó aislamiento |
| ★ [Permisos](../../rules/permisos.md) | Sí | MO10P · B3 · Separar lectura y gestión | src/ArquitecturaBaseMultitenant.Api/Controllers/Organization/OrganizationBrandController.cs | Miembro sin permiso recibió 403 en GET y PUT | Hecho · src/ArquitecturaBaseMultitenant.Api/Controllers/Organization/OrganizationBrandController.cs · Miembro sin permiso recibió 403 en GET y PUT |
| ★ [Base y migración, con dos versiones a la vez](../../rules/persistencia-ef.md) | Sí | MO11P · B2 · Agregar dos tablas sin exigir filas previas | src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Migrations/20261228220042_OrganizationBrands.cs | Snapshot coincidió y la reversión protege datos existentes | Hecho · src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Migrations/20261228220042_OrganizationBrands.cs · Snapshot coincidió y la reversión protege datos existentes |
| ★ [Datos personales, exportar, baja de la cuenta y fin de la membresía](../../rules/datos-personales.md) | Sí | MO12P · B2 y B7 · Resolver autor sin copiar datos personales, y quitar de la imagen los datos escondidos y el nombre del archivo | src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Readers/OrganizationBrandReader.cs | PersonalDataPurgeTests con las tres tablas clasificadas, y una foto con su ubicación entra limpia | Hecho · src/ArquitecturaBaseMultitenant.Infrastructure/Files/FileImageSanitizer.cs · tests/ArquitecturaBaseMultitenant.ArchitectureTests/PersonalDataPurgeTests.cs · PersonalDataPurgeTests pasó con las tres tablas |
| ★ [Auditoría](../../rules/auditoria.md) | Sí | MO13P · B3 · Mostrar el cambio de una selección | src/ArquitecturaBaseMultitenant.Application/Services/Auditing/OrganizationAuditEntryBuilder.cs | La API mostró una entrada con el color anterior y el nuevo | Hecho · src/ArquitecturaBaseMultitenant.Application/Services/Auditing/OrganizationAuditEntryBuilder.cs · La API mostró una entrada con el color anterior y el nuevo |
| ★ [Crecimiento e históricos a diez años](../../rules/ciclo-de-vida.md) | Sí | B7 · Crecimiento limitado por organización, dos filas de imágenes de 250 B por registro, cuatro archivos de hasta 512 KB, diez revisiones y una copia del logo de hasta 512 KB en la página. Solo Auditoría suma una fila por cambio · Escala 10 años con 10.000 organizaciones, 20.000 filas (5 MB) y 20 GB de archivos como máximo, que no dependen del tiempo. Con un cambio por mes, 120 entradas de auditoría por organización · Operación lee la fila vigente y su resumen en caché, sin recorrer el historial · Historia en Auditoría, con su cursor y su política · Índices únicos por organización y clase, y por cada archivo · Retención de la puesta y la anterior. La que sobra se libera en la misma transacción y la borra la cola común, y borrar la anterior es definitivo · Aislamiento RLS, misma organización en la clave del archivo y lugar de subida por persona y organización | src/ArquitecturaBaseMultitenant.Application/Services/Branding/OrganizationBrandImageWriter.cs | Volumen de diez años con un cambio por mes, 120 subidas seguidas: queda una fila y dos archivos en uso |  |

## 4. Reglas del negocio

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Validaciones y errores](../../rules/validacion.md) | Sí | MO14P · B3 · Validar los seis colores y la letra | src/ArquitecturaBaseMultitenant.Application/Validation/Branding/UpdateOrganizationBrandRequestValidator.cs | Se informaron los seis campos inválidos, letra y versión | Hecho · src/ArquitecturaBaseMultitenant.Application/Validation/Branding/UpdateOrganizationBrandRequestValidator.cs · Se informaron los seis campos inválidos, letra y versión |
| ★ [Dos personas a la vez y no repetir](../../rules/concurrencia.md) | Sí | MO15P · B3 · Comparar versión aun sin cambios | src/ArquitecturaBaseMultitenant.Application/Services/Branding/OrganizationBrandWriter.cs | Dos primeras escrituras distintas dieron un 200 y un 409 | Hecho · src/ArquitecturaBaseMultitenant.Application/Services/Branding/OrganizationBrandWriter.cs · Dos primeras escrituras distintas dieron un 200 y un 409 |
| ☆ [Fechas, montos, monedas, teléfonos e identificación fiscal](../../rules/fechas-y-zonas.md) | Sí | MO16P · F3 · Mostrar las fechas de revisión en la zona elegida | front/src/areas/business/brand/components/BrandHistory.tsx | La captura de historial mostró hora local y autor | Hecho · front/src/areas/business/brand/components/BrandHistory.tsx · La captura de historial mostró hora local y autor |
| ☆ [Límites que se cambian en pantalla](../../rules/validacion.md) | No | El máximo de diez revisiones forma parte del contrato de almacenamiento |  |  | Revisado · No se agrega una cuota comercial ni un plazo configurable |

## 5. Pantallas

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Diseño aprobado](../../rules/documentacion.md) | Sí | MO18P · F3 · Usar MO1 a MO4 y el ingreso MO7 | front/src/areas/business/brand/pages/BrandPage.tsx | El editor permitió comparar, restaurar y revisar propuestas | Hecho · front/src/areas/business/brand/pages/BrandPage.tsx · El editor permitió comparar, restaurar y revisar propuestas |
| ★ [Textos y traducciones](../../rules/textos-y-traducciones.md) | Sí | MO19P · F3 · Traducir editor y estados | front/src/locales/es/brand.json | Paridad de claves y textos en inglés y español | Hecho · front/src/locales/es/brand.json · ResourceParityTests, keys.test.ts y AssistantActionCard.test.tsx comprobaron los recursos y los campos en ambos idiomas |
| ★ [Paginado, búsqueda y filtros](../../rules/paginado-y-busqueda.md) | No | La selección es única y el historial nunca supera diez filas |  |  | Revisado · La lectura ordena y toma hasta diez versiones |
| ★ [Celular y accesibilidad](../../rules/tests.md) | Sí | MO21P · F3 · Habilitar teclado y edición móvil | front/src/areas/business/brand/pages/BrandPage.test.tsx | Pasaron los casos dirigidos con axe a 320, 390 y 1440 | Hecho · front/src/areas/business/brand/pages/BrandPage.test.tsx · Pasaron los casos dirigidos con axe a 320, 390 y 1440 |
| ☆ [Marca](../../rules/integrarse-con-lo-comun.md) | Sí | MO22P · F2 y F6 · Aplicar la marca vigente por sesión | front/src/layouts/BrandProvider.tsx | La paleta se retira al cambiar de cuenta, sin descarga tardía que la reponga | Hecho · front/src/layouts/BrandProvider.tsx · BrandProvider.test.tsx retira la marca y descarta la descarga tardía. Empresa carga 434,7 de 440 kB |
| ☆ [Inicio](../../rules/integrarse-con-lo-comun.md) | No | La edición termina en Configuración |  |  | Revisado · No agrega tareas a Inicio |
| ☆ [Ver cambios sin recargar](../../rules/concurrencia.md) | No | El resto del equipo recibe la marca al refrescar el perfil |  |  | Revisado · El guardado actualiza la sesión actual sin emitir mensajes |

## 6. Avisos

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Campana y «Para resolver»](../../rules/integrarse-con-lo-comun.md) | No | Elegir la paleta no exige acciones de otra persona |  |  | Revisado · El aviso de guardado es local y permite deshacer |
| ☆ [Correo](../../rules/emails.md) | Sí | B11 · El correo de una regla lleva el logo adentro y la línea de color. Con bloqueo, solo el nombre | src/ArquitecturaBaseMultitenant.Infrastructure/Messaging/Email/EmailChannelSender.cs | Bloquear entre encolar y mandar deja solo el nombre. La invitación no cambia |  |
| ☆ [WhatsApp](../../rules/integrarse-con-lo-comun.md) | Después | B5 · Confirmar por el canal interno con recibo tras E2 y E3 |  |  | Derivado · B5 |
| ☆ [Recordatorios y demoras](../../rules/trabajos-de-fondo.md) | No | La edición no tiene vencimiento |  |  | Revisado · No hay mensajes programados ni sondeo |

## 7. IA

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Preguntar](../../rules/capas-y-flujo.md) | Sí | MO29P · B4 · Consultar o simular sin escribir | src/ArquitecturaBaseMultitenant.Application/Services/Branding/OrganizationBrandReadSource.cs | Con MOTOR y Avisos, consultar, simular y releer en español e inglés | Hecho · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Assistant/OrganizationBrandTurnTests.cs · Pasaron ambas culturas con proveedor simulado. La vista previa conservó la versión y el contenido. AssistantTurnRoomTests comprobó margen y separación de Auditoría |
| ★ [Pedir que lo haga](../../rules/capas-y-flujo.md) | Sí | MO30P · B3 y F5 · Preparar la edición en pantalla | src/ArquitecturaBaseMultitenant.Application/Services/Branding/OrganizationBrandActionSource.cs | MO7 verificó propuesta válida, inválida y cambio de sesión | Hecho · src/ArquitecturaBaseMultitenant.Application/Services/Branding/OrganizationBrandActionSource.cs · MO7 verificó propuesta válida, inválida y cambio de sesión |
| ★ [Ícono en la pantalla](../../rules/capas-y-flujo.md) | Sí | MO31P · B3 · Vincular Marca con el panel contextual | src/ArquitecturaBaseMultitenant.Application/Services/Branding/OrganizationBrandScreenSource.cs | El catálogo generado declaró la ruta de Empresa | Hecho · src/ArquitecturaBaseMultitenant.Application/Services/Branding/OrganizationBrandScreenSource.cs · El catálogo generado declaró la ruta de Empresa |
| ★ [Ayuda](../../rules/documentacion.md) | Sí | MO32P · B4 · Explicar la marca a los miembros | src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/Help/Articles/brand/brand.es.md | HelpArticleCatalogTests encuentra la ayuda por colores y tipografía en ambos idiomas | Hecho · src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/Help/Articles/brand/brand.es.md · HelpArticleCatalogTests y McpBrandTests verificaron las instrucciones y el acceso a la ayuda |
| ★ [MCP](../../rules/api-http.md) | Sí | MO33P · B3 · Aplicar cambios parciales con autorización vigente | src/ArquitecturaBaseMultitenant.Api/Modules/Integrations/Mcp/Writers/OrganizationBrandMcpWriter.cs | McpBrandTests verificó el escritor local y el alcance | Hecho · src/ArquitecturaBaseMultitenant.Api/Modules/Integrations/Mcp/Writers/OrganizationBrandMcpWriter.cs · McpBrandTests verificó el escritor local y el alcance |
| ☆ [Por WhatsApp](../../rules/permisos.md) | Después | B5 · Revalidar identidad y confirmar una sola vez por WhatsApp interno |  |  | Derivado · B5 |
| ☆ [Reportes](../../rules/paginado-y-busqueda.md) | No | No hay conjunto de datos aparte de la configuración |  |  | Revisado · Auditoría conserva el detalle de cambios |
| ★ [Usarlo desde Claude u otra IA](../../rules/integrarse-con-lo-comun.md) | Sí | MO53P · B3 y B4 · Empresa autorizada según la [matriz de operaciones](spec-parte-canales.md#matriz-por-operación). Vista genérica de datos y detalle de color en Marca | tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Integrations/McpBrandTests.cs | Comparar consulta, simulación, cambio parcial, versión vencida y rechazo al invocar por nombre con la pantalla y el Asistente | Hecho · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Integrations/McpBrandTests.cs · El cliente local simuló sin escribir, guardó un campo, rechazó la versión anterior y denegó la llamada sin permiso. Sin cliente externo real |

## 8. Por detrás

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ☆ [RabbitMQ](../../rules/rabbitmq.md) | No | El guardado termina dentro del pedido |  |  | Revisado · No hay trabajo de cola ni entrega externa |
| ☆ [Hangfire](../../rules/trabajos-de-fondo.md) | No | No hay horarios ni períodos de ejecución |  |  | Revisado · Se limita la cantidad de revisiones al guardar |
| ☆ [Caché en Redis](../../rules/cache.md) | Sí | MO38P · B2 · Cachear el resumen sin nombres por organización | src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Readers/OrganizationBrandReader.cs | OrganizationBrandCacheTests pasó con Redis aislado | Hecho · src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Readers/OrganizationBrandReader.cs · OrganizationBrandCacheTests pasó con Redis aislado |
| ☆ [Cuotas](../../rules/cuotas.md) | Sí | MO39P · B3 · Respetar las cuotas de rutas autenticadas | src/ArquitecturaBaseMultitenant.Api/Controllers/Organization/OrganizationBrandController.cs | Contrato de lectura y escritura declara la respuesta 429 | Hecho · src/ArquitecturaBaseMultitenant.Api/Controllers/Organization/OrganizationBrandController.cs · Contrato de lectura y escritura declara la respuesta 429 |
| ☆ [Archivos](../../rules/archivos.md) | Sí | B7-archivos · Uso común `brand:image`, con una limpieza por destino y su política de lectura | src/ArquitecturaBaseMultitenant.Application/Services/Branding/BrandFileUseContributor.cs | Un SVG, un archivo cortado, 5 MB, 1 × 5000 y un ícono que no es cuadrado no entran |  |
| ☆ [Formularios](../../rules/integrarse-con-lo-comun.md) | No | Las siete entradas y su vista previa son fijas |  |  | Revisado · También se usan con Formularios desactivado |
| ★ [Paneles de Plataforma, si hay trabajos](../../rules/trabajos-de-fondo.md) | No | La edición no inicia procesos diferidos |  |  | Revisado · No agrega filas al panel de trabajos |
| ★ [Registros](../../rules/logs.md) | Sí | MO43P · B3 · Registrar operación sin contenido personal | src/ArquitecturaBaseMultitenant.Application/Services/Branding/OrganizationBrandService.cs | OperationLogTests verifica el servicio | Hecho · src/ArquitecturaBaseMultitenant.Application/Services/Branding/OrganizationBrandService.cs · OperationLogTests verificó las operaciones del servicio |
| ★ [Volumen y varias copias](../../rules/rendimiento.md) | Sí | MO44P · B2 · Proteger dos primeras escrituras y agrupar revisiones | src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Repositories/OrganizationBrandRepository.cs | Persistencia y concurrencia pasaron en PostgreSQL | Hecho · src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Repositories/OrganizationBrandRepository.cs · Persistencia y concurrencia pasaron en PostgreSQL |

## 9. Código

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Capas](../../rules/capas-y-flujo.md) | Sí | MO45P · B3 · Separar controlador y regla de dominio | src/ArquitecturaBaseMultitenant.Domain/Branding/BrandPaletteRule.cs | Las veinte paletas compartidas pasaron en front | Hecho · src/ArquitecturaBaseMultitenant.Domain/Branding/BrandPaletteRule.cs · Las veinte paletas compartidas pasaron en front |
| ★ [SOLID y responsabilidades](../../rules/capas-y-flujo.md) | Sí | MO46P · B3 · Separar construcción y guardado | src/ArquitecturaBaseMultitenant.Application/Services/Branding/OrganizationBrandBuilder.cs | ServiceDependencyCountTests respeta el máximo | Hecho · src/ArquitecturaBaseMultitenant.Application/Services/Branding/OrganizationBrandBuilder.cs · ServiceDependencyCountTests verificó el límite de dependencias |
| ★ [Patrones y piezas que ya existen](../../rules/duplicacion.md) | Sí | MO47P · B2 · Usar piezas comunes sin duplicación | src/ArquitecturaBaseMultitenant.Application/Interfaces/Persistence/IOrganizationBrandRepository.cs | DuplicateCodeTests pasó con los cambios de Marca | Hecho · src/ArquitecturaBaseMultitenant.Application/Interfaces/Persistence/IOrganizationBrandRepository.cs · DuplicateCodeTests pasó con los cambios de Marca |
| ★ [Inyección de dependencias](../../rules/capas-y-flujo.md) | Sí | MO48P · B3 · Registrar los canales por sus interfaces | src/ArquitecturaBaseMultitenant.Application/Services/Branding/BrandChannelsRegistration.cs | La prueba de integración descubrió Marca sin cambiar el agente | Hecho · src/ArquitecturaBaseMultitenant.Application/Services/Branding/BrandChannelsRegistration.cs · La prueba de integración descubrió Marca sin cambiar el agente |
| ☆ [Librería antes que código propio](../../rules/duplicacion.md) | No | Se usan los controles comunes y las fuentes aprobadas en F4 |  |  | Revisado · No se agrega dependencia para calcular contrastes |

## 10. Cierre

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Pruebas que pueden fallar](../../rules/tests.md) | Sí | MO50P · B3 · Probar errores, permisos y carreras | tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Organization/OrganizationBrandEndpointTests.cs | Pasaron los cinco casos contra la API local | Hecho · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Organization/OrganizationBrandEndpointTests.cs · Pasaron los cinco casos contra la API local |
| ★ [Manual y documentación](../../rules/documentacion.md) | Sí | MO51P · F3 · Publicar instrucciones y casos para probar | docs/manual/organizacion/marca.mdx | El sitio local generó la guía con capturas de la aplicación | Hecho · docs/manual/organizacion/marca.mdx · El sitio local generó la guía con capturas de la aplicación |
| ★ [Qué se le muestra a Ezequiel](../../rules/tests.md) | Sí | MO52P · F6 · Mostrar los ejemplos y límites de la primera entrega | front/src/shared/brand/BrandPreview.tsx | 510 capturas sin avisos en la muestra de 15 pantallas | Hecho · front/src/shared/brand/BrandPreview.tsx · 510 capturas sin avisos en la muestra de 15 pantallas |
