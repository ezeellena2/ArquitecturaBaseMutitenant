---
title: "Lo que se hace de una sola forma"
icon: "ruler"
description: "Qué tiene una única manera de hacerse en todo el sistema y qué falta definir."
---

> Inventario de todo lo que tiene **una sola forma de hacerse en todo el sistema**, back y front. Cada estándar definido tiene su ficha en `docs/rules/` y su verificación. Los propuestos esperan la decisión del usuario.

## 1. Definidos (con ficha y verificación)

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
| 20 | **Configuración y secretos** | mismas claves que ArquitecturaBase, user-secrets, validación al arrancar | Options pattern | despliegue |
| 21 | **Caché** | Redis es la única caché: toda clave sale de `CacheKeys` con su alcance (`t:`, `s:`, `u:`, `p:`) y lleva las generaciones de sus etiquetas, que avanza el mismo commit; nadie invalida a mano y nunca guarda secretos ni datos personales | `SharedCache` · Redis | [Caché](/rules/cache) |
| 22 | **Cuotas** | Trece perfiles cerrados (`RateLimitProfile`) que edita Plataforma con motivo; toda petición de la API cuenta por IP real, identidad firmada y organización del claim, y cada ruta suma su perfil. Un rechazo es 429 con `retryAfter` y `Retry-After`; sin Redis cuenta PostgreSQL sin reiniciar el consumo | `RateLimitMiddleware` · Redis | [Límites de uso](/rules/cuotas) |
| 23 | **Navegador** | Encabezados en toda respuesta; CSP por directivas sin scripts en línea ni eval, que un módulo amplía solo con orígenes https validados; cookies Secure, HttpOnly, SameSite Lax como mínimo y sin `Domain` | `UseSecurityHeaders` · `CookiePolicyExtensions` | [Rutas y contratos](/rules/api-http) |
| 24 | **Documentación** | Tres clases según la carpeta: vivo, decisión y de paso; los de paso declaran su estado y, al terminar, se retiran | `estado-docs` | [Documentación](/rules/documentacion) |
| 25 | **Varias copias y dos versiones** | La Api corre en varias copias para todas las organizaciones y en cada despliegue conviven dos versiones: se agrega antes de borrar, un valor nuevo se lee un despliegue antes de escribirse, las colas no pierden lo que una copia no entiende y cada trabajo de fondo que borra o avisa corre una vez entre copias (lease o reserva por fila) | EF Core · PostgreSQL `SKIP LOCKED` | [Cambiar la base](/guides/migracion#convivencia-de-versiones) · [Dos personas a la vez](/rules/concurrencia) · [ADR 0060](/decisions/0060-dos-versiones-conviven) |
| 26 | **Revisión de arquitectura** | Cada desarrollo terminado pasa por 36 criterios (los 30 de ArquitecturaBase y «Que no se mezclen las organizaciones») en dos horizontes, con verificador y registro en `docs/reviews/` | — | [Revisar la arquitectura](/guides/revisar-arquitectura) · [ADR 0059](/decisions/0059-revision-de-arquitectura) |
| 27 | **Reglas de negocio en pantalla** | Todo tope, plazo, cupo o valor por defecto de negocio va en la configuración de su dueño (cada organización dentro del máximo de la plataforma), con mínimo, máximo, revisión y 409, leído de la base en cada uso; en `appsettings` quedan solo secretos, lo técnico y lo de seguridad o abuso | propio | [configuracion](/despliegue/en-pantalla) |
| 28 | **Acciones de la IA** | Crear, editar o eliminar con el asistente es una acción que el área declara (id con versión, requisito de su ruta, campos de su pantalla). La IA la prepara sin escribir, la persona la confirma en la pantalla de siempre y la guarda la ruta de siempre. Las fuentes solo leen, y una batería genérica prueba cada acción | propio | [agregar una acción](/guides/agregar-una-accion-al-asistente) · [ADR 0068](/decisions/0068-acciones-del-asistente) |
| 29 | **Lo que suma una etapa está en su spec** | Lo que no está en la spec no entra: los commits de una etapa (`Tarea: <clave>/`) no suman tablas, columnas, rutas, permisos, códigos de error, funcionalidades, caminos del router ni componentes de `shared/ui` que su plan, su spec y sus partes no nombran. Lo que falta va a «Para después», o a la spec por «Cambios al contrato» si el usuario lo decide. La puerta lo controla con 0 hallazgos | `conformidad` | [arneses](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/arneses/README.md) · [puerta](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.agents/skills/puerta/SKILL.md) |
| 30 | **Código sin copias** | La lógica se escribe una vez: lo que necesitan dos áreas, dos módulos o los dos lados va a la capa común. Un bloque de 100 tokens repetido en `src/` rompe `DuplicateCodeTests`; las 30 copias que había el día que nació se sacaron, y su línea base quedó vacía con el techo en 0 | Roslyn (`Microsoft.CodeAnalysis.CSharp`) | [Código repetido](/rules/duplicacion) |
| 31 | **IA integral, reportes y MCP** | Un solo núcleo en Application para tres canales (Web, Asistente y MCP): paridad total de ABMs por `ActionSource`, reportes a pedido por datasets semánticos en `READ ONLY` sin SQL libre y servidor MCP con credenciales por organización sujetas a `ADR 0061`, cuotas, idempotencia y auditoría | propio · EF Core | [ADR 0074](/decisions/0074-ia-integral-reportes-y-mcp) · [`/arquitectura-ia`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.agents/skills/arquitectura-ia/SKILL.md) |
| 32 | **Clientes HTTP a proveedores externos** | Todo `HttpClient` saliente a un proveedor externo se registra por `ExternalHttpClientExtensions`: sin loggers HTTP crudos, `AllowAutoRedirect = false`, sin `CircuitBreaker` compartido en memoria entre organizaciones y con clasificación uniforme de `Polly.ExecutionRejectedException` | `Microsoft.Extensions.Http.Resilience` | [Capas y flujo](/rules/capas-y-flujo) · [ADR 0077](/decisions/0077-patrones-transversales-pre-e18) |
| 33 | **Rendimiento con volumen** | Índices con `TenantId` adelante, cantidad constante de SQL por pedido sin escanear JSON en listados (`FormCatalogReferences` con `FORCE RLS`), lotes de `1.000` en exportaciones, cero sync-over-async y selectores diferidos con `open` | EF Core · PostgreSQL | [Rendimiento](/rules/rendimiento) · [ADR 0077](/decisions/0077-patrones-transversales-pre-e18) |
| 34 | **Resumen de cada archivo** | Quien abre un archivo entiende para qué existe y por qué sin leerlo entero: lo dice arriba, en una o dos líneas. A los de antes se les escribe cuando se tocan, y la lista de los que faltan solo baja | Roslyn · TypeScript | [Capas y flujo](/rules/capas-y-flujo) · [estructura-y-features del front](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/rules/estructura-y-features.md) |
| 35 | **Integrarse con lo común** | Cada área contesta, por cada pieza común (la IA, la campana, WhatsApp, los archivos), si le sirve, cómo se integra o por qué no. Quien entrega una pieza nueva les pregunta a todas en el mismo PR. Lo que falta queda con su tarea | propio | [integrarse-con-lo-comun](/rules/integrarse-con-lo-comun) |
| 36 | **Ciclo de vida de datos** | Toda lectura o escritura se evalúa a diez años por familia, con acceso operativo, histórico y analítico, retención, aislamiento y prueba de volumen. Exclusión motivada cuando no genera ni consulta datos crecientes | Premisas, revisión y pruebas de arquitectura | [ciclo de vida](/rules/ciclo-de-vida) · [ADR 0084](/decisions/0084-ciclo-de-vida) |
| P1 | **Concurrencia optimista** | Si dos personas editan el mismo usuario o rol, el segundo no pisa al primero sin enterarse: cada entidad editable lleva versión (`IVersioned`, mapeada a `xmin` de Postgres). El front manda esa versión como `version`, un campo obligatorio en el contrato de edición o borrado (nunca como encabezado `If-Match`). Un conflicto da 409 `General.ConcurrencyConflict`, y el front muestra el aviso "Otra persona cambió esto mientras lo editabas" con "Ver lo nuevo" y "Seguir editando". | EF Core + Npgsql (convención `IVersioned` → `xmin` con `IsRowVersion()`) | concurrencia · formularios |
| P2 | **Orden alfabético en español** | El Postgres del contenedor ordena mal "Ñ", los acentos y las mayúsculas ("Álvarez" queda después de "Zapata"). Se resuelve creando toda la base con collation ICU `es-AR` (`LOCALE_PROVIDER icu ICU_LOCALE 'es-AR'`; en Development la crea `DatabaseBootstrapExtensions`, en producción el DBA), sin `COLLATE` por columna; `RuntimeRoleValidator` la verifica al arrancar y `CollationTests` la prueba. | Postgres ICU (incluido) | persistencia-ef ("Orden alfabético") |
| P3 | **Correos electrónicos** | trim + minúsculas + NFC, comparación por el normalizado (único global), dominios internacionales y el mismo validador en back y front | `MailAddress` + FluentValidation · zod `email()` | emails · formularios |
| P4 | **Nombres y textos libres** | trim y Unicode NFC para todo texto; colapso de espacios solo en nombres; largo máximo por tipo (nombre de persona 100; identidad con nombre/apellido opcionales de 100 cada uno y combinado persistido de 201 (ADR 0046), organización 120, descripción 500); sin caracteres de control ni de ancho cero | propio (`TextNormalizer`) | textos-libres |
| P5 | **Identificación fiscal y documentos** | `TaxId` con país y tipo (CUIT, CUIL, DNI; RUT o RUC después), validación del dígito verificador, formato `20-12345678-6`, guardado solo con dígitos | back: propio (la regla de módulo 11 es corta); front: `stdnum` (npm), que valida documentos de decenas de países | identificacion-fiscal · formatos |
| P6 | **Idempotencia** | un `POST` que crea algo acepta `Idempotency-Key`; repetir el mismo pedido (doble clic, reintento de red) devuelve la misma respuesta sin duplicar; en modo `DurableReference`, un vínculo común del núcleo en la misma UoW y un contribuidor chico por caso (`IDurableIdempotencyContributor`) | propio (`platform.IdempotencyKeys`, `DurableIdempotencyBindings` + filtro MVC) | idempotencia · datos-y-api · [ADR 0077](/decisions/0077-patrones-transversales-pre-e18) |
| P7 | **Términos, privacidad y datos personales** | aceptación **versionada** de términos y privacidad al registrarse (quién, cuándo, qué versión) y pedir la baja de la cuenta; exportar mis datos, pendiente (E10). Lo pide el B2C (Ley 25.326 en Argentina) | propio | datos-personales |
| P8 | **Módulos habilitados por organización** | qué funcionalidades tiene prendidas cada organización (o el acceso B2C) (por plan, prueba o permiso de la plataforma); el menú y las rutas se apagan solos | `Microsoft.FeatureManagement` con un filtro por tenant | modulos-habilitados · accesos-y-permisos |
| P9 | **Accesibilidad verificada** | contraste AA y roles; un test automático por pantalla | `vitest-axe` (axe-core) | accesibilidad |
| P10 | **Diseño adaptable (teléfono)** | toda pantalla funciona a 390, 768 y 1440 px (cortes de Tailwind `md` = 768 y `lg` = 1024, sin cortes propios); en el teléfono la tabla muestra solo las columnas `mobile` (`primary` y `status`, más el ⋮), nunca tarjetas ni dos datos apilados en una celda, y el resto se ve al entrar a la fila; filtros debajo del buscador; diálogos como hojas desde abajo; menú lateral que se abre con ☰ por encima del contenido; al editar, "Cancelar" y "Guardar cambios" en una barra fija abajo | Tailwind (ya está) | responsive |
| P11 | **Archivos y adjuntos** | un archivo vive solo en `StoredFiles`: cada módulo declara su uso y guarda solo el vínculo; un solo camino de entrada con el tope contado al leer, el tipo verificado por el contenido (no por la extensión) y la miniatura; claves opacas en un solo almacén privado, sin prefijo por organización; la Api entrega el archivo con el permiso de su uso, nunca una URL firmada ni pública (la 0012 de ArquitecturaBase); el dueño libera y la cola borra | `IFileStore` (hoy disco local, `LocalFileStore`; Azure Blob, pendiente con el despliegue (E10)) · SkiaSharp y OpenMcdf | [Archivos](/rules/archivos) |
| P12 | **Exportar a Excel y CSV** | CSV con `;` y BOM (lo que abre bien Excel en es-AR), XLSX con los formatos de la cultura y `DisplayFormatter`, nombre `<recurso>-<fecha>.xlsx` y límite de filas (10.000 en la descarga de reportes). El PDF y la generación en segundo plano, cuando el producto los necesite | ClosedXML (MIT), y `DocumentFormat.OpenXml` para el que se escribe por partes en un temporal; los dos, detrás de `TabularSpreadsheet` | capas-y-flujo (`TabularSpreadsheet`) · [Reportes](/features/reportes) |
| P18 | **Notificaciones dentro de la app y avisos en vivo** | La campana y los cambios entre pestañas y réplicas viajan por SSE autenticado con `fetch` y token en memoria (`GET /api/live-notices` y `GET /api/platform/live-notices`), publicado post-commit sobre Redis Pub/Sub particionado por alcance sin datos personales, filtrado por `(Access, TenantId, CompanyId, permisos vivos)` y con respaldo `event: resync` cada `30 s` cuando Redis no responde (`ADR 0058`); cero `refetchInterval` en el front | SSE (`fetch`) · Redis Pub/Sub | [Rendimiento](/rules/rendimiento) · datos-y-api · [ADR 0078](/decisions/0078-avisos-en-vivo-por-sse) |
| P19 | **Mensajes y trabajos programados** | Eventos nuevos por RabbitMQ mediante `IMessageQueue`, en la misma transacción que el cambio y sin sondear pendientes. Un productor por familia y destino. Antes de actualizar, conciliar cualquier pendiente del transporte anterior. El consumidor valida el ámbito antes de entrar en la organización. Hangfire ejecuta el calendario sin superposición entre copias, con un advisory lock propio. Pools separados y tablero `/ops/hangfire` de solo lectura para Plataforma | RabbitMQ · Hangfire | [trabajos de fondo](/rules/trabajos-de-fondo) · [ADR 0076](/decisions/0076-mensajeria-y-trabajos-programados) · [ADR 0083](/decisions/0083-transporte-rabbitmq) |

## 2. Adoptados de los propuestos: su decisión

Su fila está en el §1; acá, la decisión que lo adoptó ([índice](/decisions/index)).

| # | ADR |
|---|---|
| P1 | 0023 |
| P2 | 0024 |
| P3, P4 y P5 | 0025 |
| P6 | 0026 |
| P7 | 0027 y 0035 (la baja) |
| P8 | 0028 |
| P9 y P10 | 0029 |
| P11 | 0075 |
| P12 | 0074 |
| P18 | 0078 |
| P19 | 0076 |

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
2. su fila en el §1; si venía del §3, conserva su P# y suma en el §2 su ADR;
3. su verificación (test o analizador);
4. sus casos en `format-cases.json`, si es de presentación;
5. la tarea en la etapa del plan que corresponda.

Todo en el mismo commit.
