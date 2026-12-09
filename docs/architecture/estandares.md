# Estándares transversales: qué está definido y qué falta

> Inventario de todo lo que tiene **una sola forma de hacerse en todo el sistema**, back y front. Cada estándar definido tiene su ficha en `docs/rules/`, y su verificación entra en la etapa que lo construye. Los propuestos esperan la decisión del usuario.

## 1. Definidos (con ficha; la verificación entra en su etapa)

| # | Estándar | Qué fija | Librería | Dónde |
|---|---|---|---|---|
| 1 | **Fechas, horas y zonas** | UTC con `Z`, `DateOnly`, `TimeOnly`, zona IANA efectiva, `TimeProvider`, formato fijo por cultura (24 h en es-AR) | BCL `TimeZoneInfo`; `Intl` en el front | fechas-y-zonas · formatos |
| 2 | **Números y decimales** | `decimal` con precisión explícita, separadores por cultura, alineación a la derecha | BCL; `Intl.NumberFormat` | numeros-y-moneda |
| 3 | **Moneda** | `Money` (monto + ISO 4217), redondeo `AwayFromZero` en el back, el front no calcula | propio | numeros-y-moneda |
| 4 | **Porcentajes** | fracción (`0.125`) en la API, `12,5%` en pantalla, pegado al número (decisión 208) | propio | numeros-y-moneda |
| 5 | **Teléfonos** | E.164, país con bandera, formato al escribir, el 9 argentino, `PhoneUsage` (`Any` o `Mobile`; los países de WhatsApp los controla el módulo) | libphonenumber-csharp · libphonenumber-js · country-flag-icons | telefonos |
| 6 | **Idioma, región y traducciones** | cultura `es-AR`/`en-US`, resx + i18next con paridad, voseo, enums traducidos | .NET resx · i18next | textos-y-traducciones |
| 7 | **Paginado, orden y búsqueda** | 10 por defecto, cursor para tablas que solo crecen, búsqueda sin acentos, índices con tenant | Npgsql `unaccent` + `pg_trgm` | paginado-y-busqueda |
| 8 | **Errores** | `Result`, códigos `Area.Entidad.Motivo` (salvo una lista cerrada de claves reservadas), ProblemDetails, decidir por `code` | propio | result-y-errores · errores |
| 9 | **Validación** | un validador por request, mensajes traducidos, errores por campo | FluentValidation · zod | validacion · formularios |
| 10 | **Vacíos, enums, estados y booleanos** | `—`, `EnumText`, `StatusBadge` con tonos centrales, Sí/No | propio | formatos |
| 11 | **Zona horaria e idioma en pantalla** | "Buenos Aires (GMT−3)", "Español (Argentina)", nunca el código | `Intl.DisplayNames` | formatos |
| 12 | **Tamaños de archivo y duraciones** | `1,5 MB`, `2 h 15 min` | `Intl` | formatos |
| 13 | **Guardado y transacciones** | una sola forma de guardar | propio | guardado |
| 14 | **Accesos y multitenancy** | acceso B2C/B2B/plataforma, tres clases de datos, RLS, `[Access]` (o `[PublicSite]` solo en el subdominio; `[AllowAnonymous]` solo en la lista de rutas anónimas del dominio principal), rutas sin "tenant", páginas públicas por subdominio | EF + Postgres | multitenancy |
| 15 | **Permisos** | catálogos (los de la organización sin prefijo, los de plataforma con `platform.`), atributos, nunca roles | ASP.NET Core authorization | permisos |
| 16 | **Auditoría** | marcas, rastro de cambios, eventos de seguridad | propio | auditoria |
| 17 | **Logs** | `[LoggerMessage]`, `OperationLog`, datos enmascarados | M.E.Logging + OpenTelemetry | logs |
| 18 | **Contratos de API** | contratos de entrada, tipos generados, status fijos | OpenAPI + openapi-typescript | api-http · datos-y-api |
| 19 | **Pantallas** | `Page`, listados, ficha, diálogo o pantalla, tokens | shadcn/ui + Tailwind | pantallas-y-ui |
| 20 | **Configuración y secretos** | mismas claves que ArquitecturaBase, user-secrets, validación al arrancar | Options pattern | operations/configuracion |
| 21 | **Caché** | Redis es la única caché: toda clave sale de `CacheKeys` con su alcance (`t:`, `s:`, `u:`, `p:`) y lleva las generaciones de sus etiquetas, que avanza el mismo commit; nadie invalida a mano y nunca guarda secretos ni datos personales | `SharedCache` · Redis (E9) | [cache](../rules/cache.md) |
| 22 | **Cuotas** | Doce perfiles cerrados que edita Plataforma con motivo; toda petición de la API cuenta por IP real, identidad firmada y organización del claim, y cada ruta suma su perfil. Un rechazo es 429 con `retryAfter` y `Retry-After`; sin Redis cuenta PostgreSQL sin reiniciar el consumo | `RateLimitMiddleware` · Redis (E9) | [cuotas](../rules/cuotas.md) |
| 23 | **Navegador** | Encabezados en toda respuesta; CSP por directivas sin scripts en línea ni eval, que un módulo amplía solo con orígenes https validados; cookies Secure, HttpOnly, SameSite Lax como mínimo y sin `Domain` | `UseSecurityHeaders` · `CookiePolicyExtensions` (E9) | [api-http](../rules/api-http.md) |
| 24 | **Documentación** | Tres clases según la carpeta: vivo, decisión y de paso; los de paso declaran su estado y, al terminar, se retiran | `estado-docs` | [documentacion](../rules/documentacion.md) |
| 25 | **Varias copias y dos versiones** | La Api corre en varias copias para todas las organizaciones y en cada despliegue conviven dos versiones: se agrega antes de borrar, un valor nuevo se lee un despliegue antes de escribirse, las colas no pierden lo que una copia no entiende y cada trabajo de fondo que borra o avisa corre una vez entre copias (lease o reserva por fila) | EF Core · PostgreSQL `SKIP LOCKED` | [migracion](../guides/migracion.md#convivencia-de-versiones) · [concurrencia](../rules/concurrencia.md) · [ADR 0060](../decisions/0060-dos-versiones-conviven.md) |
| 26 | **Revisión de arquitectura** | Cada desarrollo terminado pasa por 36 criterios (los 30 de ArquitecturaBase y «Que no se mezclen las organizaciones») en dos horizontes, con verificador y registro en `docs/reviews/` | — | [revisar-arquitectura](../guides/revisar-arquitectura.md) · [ADR 0059](../decisions/0059-revision-de-arquitectura.md) |
| 27 | **Reglas de negocio en pantalla** | Todo tope, plazo, cupo o valor por defecto de negocio va en la configuración de su dueño (cada organización dentro del máximo de la plataforma), con mínimo, máximo, revisión y 409, leído de la base en cada uso; en `appsettings` quedan solo secretos, lo técnico y lo de seguridad o abuso (decisión 270, sin programar) | propio | [configuracion](../operations/configuracion.md#reglas-de-negocio-en-pantalla-270) |
| 28 | **Acciones de la IA** | Crear, editar o eliminar con el asistente es una acción que el área declara (id con versión, requisito de su ruta, campos de su pantalla). La IA la prepara sin escribir, la persona la confirma en la pantalla de siempre y la guarda la ruta de siempre. Las fuentes solo leen, y una batería genérica prueba cada acción | propio | [agregar una acción](../guides/agregar-una-accion-al-asistente.md) · [ADR 0068](../decisions/0068-acciones-del-asistente.md) |
| 29 | **Lo que suma una etapa está en su spec** | Lo que no está en la spec no entra: los commits de una etapa (`Tarea: <clave>/`) no suman tablas, columnas, rutas, permisos, códigos de error, funcionalidades, caminos del router ni componentes de `shared/ui` que su plan, su spec y sus partes no nombran. Lo que falta va a «Para después», o a la spec por «Cambios al contrato» si el usuario lo decide. La puerta lo controla con 0 hallazgos | `conformidad` | [arneses](../../scripts/arneses/README.md) · [puerta](../../.agents/skills/puerta/SKILL.md) |
| 30 | **Código sin copias** | La lógica se escribe una vez: lo que necesitan dos áreas, dos módulos o los dos lados va a la capa común. Un bloque de 100 tokens repetido en `src/` rompe `DuplicateCodeTests`; las 30 copias que había el día que nació se sacaron, y su línea base quedó vacía con el techo en 0 | Roslyn (`Microsoft.CodeAnalysis.CSharp`) | [duplicacion](../rules/duplicacion.md) |
| 31 | **IA integral, reportes y MCP** | Un solo núcleo en Application para tres canales (Web, Asistente y MCP, E14–E25): paridad total de ABMs por `ActionSource`, reportes a pedido por datasets semánticos en `READ ONLY` sin SQL libre y servidor MCP con credenciales por organización sujetas a `ADR 0061`, cuotas, idempotencia y auditoría | propio · EF Core | [ADR 0074](../decisions/0074-ia-integral-reportes-y-mcp.md) · [`/arquitectura-ia`](../../.agents/skills/arquitectura-ia/SKILL.md) |
| 32 | **Clientes HTTP a proveedores externos** | Todo `HttpClient` saliente a un proveedor externo se registra por `ExternalHttpClientExtensions`: sin loggers HTTP crudos, `AllowAutoRedirect = false`, sin `CircuitBreaker` compartido en memoria entre organizaciones y con clasificación uniforme de `Polly.ExecutionRejectedException` (pre-E18, `KAN-458`) | `Microsoft.Extensions.Http.Resilience` | [ADR 0077](../decisions/0077-patrones-transversales-pre-e18.md) |
| 33 | **Rendimiento con volumen** | Índices con `TenantId` adelante, cantidad constante de SQL por pedido sin escanear JSON en listados (`FormCatalogReferences` con `FORCE RLS`), lotes de `1.000` en exportaciones, cero sync-over-async y selectores diferidos con `open` (pre-E18, `KAN-473`) | EF Core · PostgreSQL | [rendimiento](../rules/rendimiento.md) · [ADR 0077](../decisions/0077-patrones-transversales-pre-e18.md) |
| P1 | **Concurrencia optimista** | Dos personas editan el mismo usuario o rol: hoy el segundo pisa al primero sin enterarse. Con esto, cada entidad editable lleva versión (`IVersioned`, mapeada a `xmin` de Postgres). El front manda esa versión como `version`, un campo obligatorio en el contrato de edición o borrado (nunca como encabezado `If-Match`). Un conflicto da 409 `General.ConcurrencyConflict`, y el front muestra el aviso "Otra persona cambió esto mientras lo editabas" con "Ver lo nuevo" y "Seguir editando". | EF Core + Npgsql (convención `IVersioned` → `xmin` con `IsRowVersion()`) | concurrencia · formularios |
| P2 | **Orden alfabético en español** | El Postgres del contenedor ordena mal "Ñ", los acentos y las mayúsculas ("Álvarez" queda después de "Zapata"). Se resuelve creando toda la base con collation ICU `es-AR` (`LOCALE_PROVIDER icu ICU_LOCALE 'es-AR'`; en Development la crea `DatabaseBootstrapExtensions`, en producción el DBA), sin `COLLATE` por columna; `RuntimeRoleValidator` la verifica al arrancar y `CollationTests` la prueba. | Postgres ICU (incluido) | persistencia-ef ("Orden alfabético") |
| P3 | **Correos electrónicos** | trim + minúsculas + NFC, comparación por el normalizado (único global), dominios internacionales y el mismo validador en back y front | `MailAddress` + FluentValidation · zod `email()` | emails · formularios |
| P4 | **Nombres y textos libres** | trim y Unicode NFC para todo texto; colapso de espacios solo en nombres; largo máximo por tipo (nombre de persona 100; identidad con nombre/apellido opcionales de 100 cada uno y combinado persistido de 201 (ADR 0046), organización 120, descripción 500); sin caracteres de control ni de ancho cero | propio (`TextNormalizer`) | textos-libres |
| P5 | **Identificación fiscal y documentos** | `TaxId` con país y tipo (CUIT, CUIL, DNI; RUT o RUC después), validación del dígito verificador, formato `20-12345678-6`, guardado solo con dígitos | back: propio (la regla de módulo 11 es corta); front: `stdnum` (npm), que valida documentos de decenas de países | identificacion-fiscal · formatos |
| P6 | **Idempotencia** | un `POST` que crea algo acepta `Idempotency-Key`; repetir el mismo pedido (doble clic, reintento de red) devuelve la misma respuesta sin duplicar; en modo `DurableReference`, un vínculo común del núcleo en la misma UoW y un contribuidor chico por caso (`IDurableIdempotencyContributor`, pre-E18, `KAN-457`) | propio (`platform.IdempotencyKeys`, `DurableIdempotencyBindings` + filtro MVC) | idempotencia · datos-y-api · [ADR 0077](../decisions/0077-patrones-transversales-pre-e18.md) |
| P7 | **Términos, privacidad y datos personales** | aceptación **versionada** de términos y privacidad al registrarse (quién, cuándo, qué versión), exportar mis datos y pedir la baja de la cuenta. Lo pide el B2C (Ley 25.326 en Argentina) | propio | datos-personales |
| P8 | **Módulos habilitados por organización** | qué funcionalidades tiene prendidas cada organización (o el acceso B2C) (por plan, prueba o permiso de la plataforma); el menú y las rutas se apagan solos | `Microsoft.FeatureManagement` con un filtro por tenant | modulos-habilitados · accesos-y-permisos |
| P9 | **Accesibilidad verificada** | contraste AA y roles; un test automático por pantalla | `vitest-axe` (axe-core) | accesibilidad |
| P10 | **Diseño adaptable (teléfono)** | toda pantalla funciona a 390, 768 y 1440 px (cortes de Tailwind `md` = 768 y `lg` = 1024, sin cortes propios); en el teléfono la tabla muestra solo las columnas `mobile` (`primary` y `status`, más el ⋮), nunca tarjetas ni dos datos apilados en una celda, y el resto se ve al entrar a la fila; filtros debajo del buscador; diálogos como hojas desde abajo; menú lateral que se abre con ☰ por encima del contenido; al editar, "Cancelar" y "Guardar cambios" en una barra fija abajo | Tailwind (ya está) | responsive |
| P11 | **Archivos y adjuntos** | un archivo vive solo en `StoredFiles` (E18): cada módulo declara su uso y guarda solo el vínculo; un solo camino de entrada con el tope contado al leer, el tipo verificado por el contenido (no por la extensión) y la miniatura; claves opacas en un solo contenedor privado, sin prefijo por organización (E10); la Api entrega el archivo con el permiso de su uso, nunca una URL firmada ni pública (la 0012 de ArquitecturaBase); el dueño libera y la cola borra | `IFileStore` (Azure Blob en la E10) · SkiaSharp y OpenMcdf | [archivos](../rules/archivos.md) |
| P12 | **Exportar a Excel y CSV** | CSV con `;` y BOM (lo que abre bien Excel en es-AR), XLSX con los formatos de la cultura y `DisplayFormatter`, nombre `<recurso>-<fecha>.xlsx` y límite de filas (10.000 en la descarga de reportes, KAN-335). El PDF y la generación en segundo plano, cuando el producto los necesite | ClosedXML (MIT), detrás de `TabularSpreadsheet` | capas-y-flujo (`TabularSpreadsheet`) · [reportes](../features/reportes.md) |
| P18 | **Notificaciones dentro de la app y avisos en vivo** | La campana y los cambios entre pestañas y réplicas viajan por SSE autenticado con `fetch` y token en memoria (`GET /api/live-notices` y `GET /api/platform/live-notices`), publicado post-commit sobre Redis Pub/Sub particionado por alcance sin datos personales, filtrado por `(Access, TenantId, CompanyId, permisos vivos)` y con respaldo `event: resync` cada `30 s` cuando Redis no responde (`ADR 0058`); cero `refetchInterval` en el front (pre-E18, `KAN-474`) | SSE (`fetch`) · Redis Pub/Sub | [rendimiento](../rules/rendimiento.md) · datos-y-api · [ADR 0078](../decisions/0078-avisos-en-vivo-por-sse.md) |
| P19 | **Mensajes y trabajos programados** | Lo que dispara un hecho es un `IQueuedMessage` de Wolverine que se encola en la misma transacción que el cambio y se consume con `ITenantScope.Enter`; lo que corre por reloj es un `IScheduledJob` de Hangfire que corre una vez entre copias sin superponerse, con un advisory lock propio. Ningún `PeriodicWorker` nuevo; esquemas `messaging` y `hangfire` con pools separados; tablero `/ops/hangfire` de solo lectura para Plataforma | WolverineFx · Hangfire (base de la E18) | [trabajos-de-fondo](../rules/trabajos-de-fondo.md) · [ADR 0076](../decisions/0076-mensajeria-y-trabajos-programados.md) |

## 2. Adoptados de los propuestos: etapa y decisión

P1 a P10 se adoptaron el 2026-09-27. Su fila está en el §1; acá, la etapa en que entra cada uno y su decisión ([índice](../decisions/README.md)):

| # | Etapa | ADR |
|---|---|---|
| P1 | **Sí, en E2.** Las pantallas de edición con "Cambios sin guardar" lo necesitan | 0023 |
| P2 | **Sí, en E2.** Es invisible hasta que alguien lo ve mal en producción | 0024 |
| P3 | **Sí, en E1** (value object `Email`, que parte del de ArquitecturaBase; lo usan el registro y los métodos de ingreso de E3) | 0025 |
| P4 | **Sí, en E1.** Barato, y evita duplicados como "Grupo  La Cosecha" | 0025 |
| P5 | **Sí, en E6** (la empresa ya tiene CUIT en el lienzo) | 0025 |
| P6 | **Sí, en E1**, al menos para altas e invitaciones | 0026 |
| P7 | **Sí, en E3**: aceptación base de términos y privacidad en el registro (3a), bloqueo ante una versión nueva (3b) y baja de la cuenta; E10 suma exportar mis datos | 0027 y 0035 (la baja) |
| P8 | **Sí, en E5.** Es la base para vender módulos B2B y B2C por separado | 0028 |
| P9 | **Sí, en E0** (una línea por test de pantalla) | 0029 |
| P10 | **Sí, en E1** (front, punto 8: `DataTable` con columnas `mobile`, `FilterBar`, `Dialog` como hoja y `columns-mobile.test.ts`) y en E7 (el B2C se dibuja primero a 390 px). Los tableros del teléfono (M-*, a 390 px) ya están en el lienzo | 0029 |
| P11 | **Sí, en la E18** (2026-12-07): una sola pieza del núcleo para todos los usos, sobre la base de Wolverine y Hangfire (310) | 0075 |
| P12 | **Sí, en KAN-335** (2026-12-06): CSV y XLSX en la descarga de reportes; el PDF y el segundo plano quedan para cuando el producto los necesite | 0074 |
| P18 | **Sí, en la Parte 3 previa a la E18** (`KAN-474`): SSE autenticado sobre `fetch` + Redis Pub/Sub sin PII con respaldo `event: resync` cada `30 s` sin Redis, retirando los 7 `refetchInterval` del front | 0078 |
| P19 | **Sí, en la base de mensajería y trabajos programados** (código listo el 2026-12-07): Wolverine para los mensajes y Hangfire para los trabajos recurrentes; los 23 `PeriodicWorker` se migraron con KAN-398 (código listo el 2026-12-08) | 0076 |

## 3. Propuestos: se suman **cuando el producto los necesite** (quedan escritos para que nadie invente otro)

Un P# sale de esta tabla cuando se adopta: pasa al §1 con el mismo número.

| # | Estándar | Qué fijaría | Librería |
|---|---|---|---|
| P13 | **Direcciones** | país ISO 3166-1, provincia ISO 3166-2, localidad y código postal; en Argentina, normalizadas contra el servicio Georef | Georef (datos.gob.ar, gratis) · `Intl.DisplayNames` |
| P14 | **Rangos de fechas y filtros predefinidos** | "Hoy", "Últimos 7 días", "Este mes", calculados en la zona efectiva con `GetDayRangeUtc`, y un `DateRangeField` | propio |
| P15 | **Días hábiles y feriados** | vencimientos y plazos "en días hábiles" de Argentina | Nager.Date (verificar licencia) o una tabla propia de feriados |
| P16 | **Cotizaciones y conversión de moneda** | tipo de cambio con fecha y fuente guardadas junto al importe convertido; nunca convertir en el front | API del BCRA |
| P17 | **Unidades de medida** | kg, litros, km: guardado en unidad base y mostrado con `Intl` `style: "unit"` | `UnitsNet` si hay conversiones |
| P20 | **Búsqueda global** | `Ctrl+K` para ir a cualquier pantalla o entidad | `cmdk` (lo usa shadcn) |
| P21 | **Deshacer** | "Deshacer" en el aviso después de una acción destructiva simple, en lugar de otro diálogo de confirmación | `sonner` (ya está) |
| P22 | **Identificadores legibles** | número correlativo por tenant (`#1024`) para lo que la gente nombra en voz alta (pedidos, comprobantes), además del Guid | propio (secuencia por tenant) |

## 4. Cómo se agrega uno

Decidido un estándar:
1. su ficha en `docs/rules/` (y en el front si corresponde);
2. su fila en el §1; si venía del §3, conserva su P# y anota en el §2 la etapa en que entra y su ADR;
3. su verificación (test o analizador);
4. sus casos en `format-cases.json`, si es de presentación;
5. la tarea en la etapa del plan que corresponda.

Todo en el mismo commit.
