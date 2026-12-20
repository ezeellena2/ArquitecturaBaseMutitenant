# Etapa 10 · Despliegue y operación

_Fecha de origen · 2026-10-16_

**Estado:** pendiente · E25 verificada el 13/12/2026. Quedan los requisitos de cierre del bloque E12–E25. [Orden aprobado](../../plan-de-desarrollo.md#orden-aprobado-del-traspaso-22). [Hoja de ruta](../../plan-de-desarrollo.md#etapa-10-despliegue-y-operación) · [Decisiones de infraestructura y costos](../../../despliegue/azure.md#lo-decidido)

E10 debe permitir desplegar, actualizar, recuperar y trasladar organizaciones sin interrumpir a las demás. Primer despliegue compartido y pruebas locales también en bases dedicadas con todos los módulos.

## Qué falta y en qué orden

Cerrar los requisitos previos, completar H01 y publicar K1. Desde allí, back y front en paralelo. Solapar las filas 3 a 7 según sus dependencias.

| Orden | Tema | Qué hay que conseguir | Tareas |
|---|---|---|---|
| 1 | [Preparación](#preparación) | Terminar el bloque anterior y revisar las garantías existentes | Revisiones y prueba integral |
| 2 | [Datos y contrato](#datos-y-contrato) | Definir qué puede separarse y qué verá una persona al pedir sus datos o encontrar su organización en mantenimiento | H01 → K1 |
| 3 | [Infraestructura](#infraestructura) | Arrancar la API en Azure, migrar PostgreSQL y publicar el front y el back juntos | B11, B7, B4, F3 |
| 4 | [Archivos y privacidad](#archivos-y-privacidad) | Guardar archivos privados en Azure y permitir descargar los datos propios desde Cuenta | B3, B1, B2, F1, F2 |
| 5 | [Continuidad del servicio](#continuidad-del-servicio) | Actualizar con dos versiones activas, tolerar fallas y apagar módulos sin perder datos y configurar tareas | B6, B12, B13, F6, F8 |
| 6 | [Seguridad y monitoreo](#seguridad-y-monitoreo) | Proteger el ingreso y el origen, medir rechazos y detectar fallas | B8, B9, F7, B10 |
| 7 | [Almacenamiento híbrido](#almacenamiento-híbrido) | Distribuir organizaciones, trasladarlas y recuperar una falla sin duplicar efectos | H02–H10 |
| 8 | [Operación y pruebas reales](#operación-y-pruebas-reales) | Ensayar restauración, probar proveedores y verificar el producto antes de promover la imagen | B5, F4, I1, I2 |

B indica back, F front, H almacenamiento híbrido e I integración y verificación. [B6, B7 y F3 parciales](../10-arranque-y-copias/plan.md#1-lo-que-ya-está-hecho-no-se-vuelve-a-programar). F5 pasó a E12. Resto pendiente.

## Preparación

### Antes de programar

Continuar [mensajería](../../trabajos-de-fondo/10-mensajeria/plan.md) y [ampliaciones locales](../../traspasos/22/spec.md#secuencia-de-implementación) sin esperar Azure. Relevar datos para H01 en paralelo. Gestionar [KAN-858](https://ezequielellena0003.atlassian.net/browse/KAN-858) desde ahora para el alta embebida real de I1.

- [x] E23, E24 y E25 verificadas según la [hoja de ruta](../../plan-de-desarrollo.md). Las pruebas con proveedores reales siguen en I1.
- [ ] Conservar los casos de verificación compatibles de [mensajería y Hangfire](../../../backlog.md#verificación-de-la-etapa-2026-12-07-base-wolverine-hangfire) y de la [migración de los trabajos](../../../backlog.md#verificación-de-la-etapa-2026-12-07-migracion-trabajos-de-fondo).
- [ ] Revisar la arquitectura de Formularios, realizar la prueba integral local de E12–E25 con el usuario (incluye Acciones, Costuras y los pendientes de E12 y de la revisión externa según la decisión 313) y revisar el núcleo, WhatsApp y el Asistente. Incorporar los arreglos de «Hoy» según la [ADR 0059](../../../decisions/0059-revision-de-arquitectura.md).

### Decisiones y recursos del usuario

| Momento | Falta resolver |
|---|---|
| Para definir archivos y retención | Retención de respuestas de Formularios y antivirus del almacenamiento. |
| Para las pruebas en Azure | Suscripción, región, presupuesto y dominio propio. Validar primero ICU en un servidor de descarte antes de comprar más recursos. |
| Para integrar proveedores | Cuenta de Cloudflare, portafolio y marca de Meta, número y app de producción. Autorizar las pruebas reales de Meta e IA. |

Se puede trabajar en local con emuladores y preparar la imagen sin publicar mientras se reúnen las cuentas. Los [hallazgos de la revisión](../../../backlog.md#de-la-revisión-del-plan-de-la-etapa-10-contra-el-código-2026-12-12) sobre alertas del Asistente y degradación con más copias permanecen en el backlog.

**Reactivación resuelta por la decisión 323.** KAN-57 cubre los mensajes y ecos nuevos durante el apagado. [KAN-825 en Módulos](../../modulos-y-suscripciones/spec-parte-pasos-y-verificar.md#kan-825--reactivación-de-whatsapp) cubre entradas aceptadas antes de la suspensión. E10 verifica la compatibilidad de la entrega y la recuperación sin respuesta automática retroactiva. MS clasifica mensajes, ecos y Flows. El Flow válido se registra una sola vez.

### Puerta de costos en producción (obligatoria)

**Antes del primer despliegue real y de promover cada imagen**, revisar [KAN-842](https://ezequielellena0003.atlassian.net/browse/KAN-842) con `parent = KAN-842 AND statusCategory != Done` y KAN-27. Cada pendiente requiere arreglo o descarte escrito del usuario. Aplicar las [mediciones por entrega](../10-contrato/plan.md#rendimiento-y-costos) de KAN-835–841 y KAN-859.

## Datos y contrato

1. **H01.** Inventariar dependencias entre bases antes de elegir dónde se confirma cada operación. Ver [tareas y dependencias de E10-H](../../almacenamiento/10-almacenamiento-hibrido/plan.md#back).
2. **K1.** Publicar en ambos repos el [contrato de exportación, tareas y despliegue](../10-contrato/plan.md), los [errores temporales](../../almacenamiento/10-almacenamiento-hibrido/plan.md#contrato--k1-con-h01) y [Turnstile](../10-borde-y-bots/plan.md#32-contrato-va-en-k1). Ver [cambios al contrato](#cambios-al-contrato).

Las rutas abreviadas del back parten de `src/ArquitecturaBaseMultitenant.<Capa>/` y las de tests de `tests/ArquitecturaBaseMultitenant.<Proyecto>/`. Las de front parten de `../ArquitecturaBaseMutitenantFront/`. Cada tarea incluye su referencia y su prueba dirigida.

## Infraestructura

[Arranque, copias y nube portable](../10-arranque-y-copias/plan.md) reúne los requisitos de arranque y capacidad. Preparar el migrador antes de promover la imagen.

### B11 · Preparar PostgreSQL y RabbitMQ

Aplicar las [condiciones de salida de mensajería](../../trabajos-de-fondo/10-mensajeria/plan.md#condiciones-de-salida-a-producción) en B11, B6 e I1–I2. Incluir la [retención de eventos y efectos](../../trabajos-de-fondo/10-tareas-de-plataforma/plan.md#jp4--retención-del-transporte) en B13. El retiro de tablas históricas se evalúa aparte tras I2.

**Arranque en producción** ([arranque §2](../10-arranque-y-copias/plan.md#2-sin-esto-la-api-no-arranca-en-producción-b11)): el comando migrador de la imagen (migraciones de EF y después `HangfireSchemaInstaller`, como `mt_owner`, serializado), `Migrations:ConnectionString` en `DesignTimeApplicationDbContextFactory` y validación de los roles, el origen, las rutas y las suscripciones de RabbitMQ antes de abrir el ingreso.

- **Referencia.** `Infrastructure/Persistence/DatabaseBootstrapExtensions.cs` (cómo llama a Hangfire), `Infrastructure/Scheduling/HangfireSchemaInstaller.cs`, `Infrastructure/Queues/QueuesRegistration.cs`
- **Prueba.** `MigratorCommandTests` y el arranque con rutas completas y la detección de rutas faltantes ([arranque §2.1 y §2.2](../10-arranque-y-copias/plan.md#21-el-paso-migrador))

### B7 · Dimensionar las conexiones y validar Azure (parcial)

Habilitar `GRANT mt_owner TO <admin>` y las extensiones `unaccent`, `pg_trgm` y `btree_gist` en Azure antes de InitialSchema. Verificar permisos del migrador. Aplicar el [presupuesto de conexiones](../10-arranque-y-copias/plan.md#33-la-cuenta-de-conexiones-b7) por servidor incluyendo H10, dos versiones y todos los destinos. Una réplica en B1ms, revisar B2s antes de una segunda. Evitar PgBouncer en modo transacción por el estado de sesión. Probar Origin CA, comodín y red de Envoy en I1. Conservar los controles de migración, Redis y contratos ya implementados.

- **Referencia.** `Infrastructure/Persistence/PersistenceRegistration.cs`, `Infrastructure/Caching/CacheOptions.cs`, `scripts/check-contracts.mjs` del front
- **Prueba.** El test de migraciones; `DeploymentConfigurationTests` con `MaxPoolSize` (la validación de Redis en Production queda en `CacheOptionsValidatorTests`); la I1 con el comodín, la IP detrás de Envoy y `CREATE EXTENSION` de `unaccent`, `pg_trgm` y `btree_gist` con el rol del bundle

### B4 · Publicar la imagen y automatizar el despliegue

**Aceptación de B4 con B11 y F3.** Adaptar la [publicación por huella](https://github.com/ezeellena2/ArquitecturaBase/commit/c3b1e07be), las [credenciales separadas](https://github.com/ezeellena2/ArquitecturaBase/commit/7885c8231) y el [control de nombres](https://github.com/ezeellena2/ArquitecturaBase/commit/66500c841). Asociar al artefacto los dos commits y el contrato. Resolver y verificar el digest del manifiesto publicado. Promover la misma imagen por digest al migrador y a las réplicas. Probar que mover una etiqueta no cambia el despliegue ni la vuelta atrás. Solo el publicador escribe en el registro. La identidad de ejecución solo lee.

Simular dos aplicaciones del provisionador. Con los mismos identificadores debe conservar recursos y reaplicar los parámetros de Redis aunque no cambie la imagen. Ante entorno, identidad o nombres incompatibles detenerse antes de modificar recursos. Verificar permisos mínimos y ausencia de secretos en paquete y logs. Separar credenciales de ambientes, Plataforma y conexiones de organización. Evitar una instalación o un registro por cliente.

Imagen con `PublishContainer` (sin Dockerfile, como ArquitecturaBase) y el [control de mensajería](../10-arranque-y-copias/plan.md#22-rabbitmq-en-la-imagen), `.github/workflows/deploy.yml`, `scripts/deploy/{proveer,desplegar}` y configuración de P1 ([arranque §4](../10-arranque-y-copias/plan.md#4-nube-portable-b3-y-b4)); el migrador es B11 y release de dos repos; Previous en IdentityRegistration/OpenIddictRegistration. Ajustes mínimos en `.github/workflows/ci.yml` y scripts/secretos para verificar nombres productivos, incluidos los de WhatsApp (P8), y la CSP del SDK de Facebook en el dominio principal. Compresión (nunca `text/event-stream`), caché de `/assets`, los tres probes exigidos y `terminationGracePeriodSeconds: 45`. Ya están `index.html` con `no-cache`, `/alive`, `/health` y la CSP de Meta

- **Referencia.** `Api/Program.cs`, `Api/DependencyInjection.cs`, `Api/Hosting/SpaExtensions.cs`, `Api/Hosting/ForwardedHeadersExtensions.cs`; `Infrastructure/Persistence/DatabaseBootstrapExtensions.cs` para SQL ICU/roles (no invocar su recreación Development en Production) y `Infrastructure/Persistence/DesignTimeApplicationDbContextFactory.cs`; `Infrastructure/Identity/OpenIddict/CertificateLoader.cs`; `.github/workflows/ci.yml` para acciones fijadas
- **Prueba.** Nuevos DeploymentConfigurationTests, con los probes; ampliar Hosting/SpaHostingTests (caché y compresión, también en un subdominio) y Auth/StartupConfigurationTests. Imagen sin SDK/secretos, rutas profundas/404/405, proxy/issuer/subdominio; bundle dos veces y migración previa→actual, mt_app sin DDL/bypass; restauración y rotación entre réplicas

### F3 · Verificar los contratos del front en CI (parcial)

Ya baja el back hermano y corre `contracts:check` con `persist-credentials: false`; falta que `check-contracts.mjs` falle si falta el hermano en CI. `.github/workflows/ci.yml`, `scripts/check-contracts.mjs`, pruebas y release coordinada con B4; build con issuer de P5

- **Referencia.** `scripts/generate-contracts.mjs`, `scripts/validation-contracts.test.mjs`, `.github/workflows/ci.yml`
- **Prueba.** Ausencia de hermano en CI falla; archivo/schema/validation divergentes fallan, checkout privado sin permiso falla; caso válido compara ambos; build/issuer/subdominio, sin saltar chequeo

## Archivos y privacidad

Desde Cuenta una persona solicita sus datos, recibe un correo y descarga el archivo con su propia sesión. El enlace vence a las 48 horas. Ver [contenido y restricciones](../10-contrato/plan.md#contenido-y-preparación) y [estados de pantalla](#tableros-lienzo-v135).

### B3 · Guardar archivos privados en Azure Blob

Infrastructure/Files: adaptador y opciones de P4, registro explícito/ValidateOnStart, e `IFileStorageStatus` en verdadero con el adaptador (ya existe desde la E18, con `LocalFileStorageStatus`); `LocalFileStore` falla al arrancar fuera de Development y Testing; diario de no confirmados con objetos marcador ([arranque §3.4 y §4](../10-arranque-y-copias/plan.md#34-archivos-en-el-disco-de-una-copia-b3)); versiones sólo Directory.Packages.props Cubrir el borrado condicional por ETag del listado donde corresponda.

- **Referencia.** `Application/Interfaces/Integrations/Files/IFileStore.cs`, `IFileStoreMaintenance.cs` de esa carpeta y `Infrastructure/Files/LocalFileStore.cs`; `Application/Modules/Assistant/Services/AssistantAttachmentService.cs` para subir/confirmar
- **Prueba.** Suite de contrato común **contra los puertos**, con Local y Azurite: Put/OpenRead/Delete, bytes exactos, keys ajenas/inválidas, confirmación/huérfanos acotados; Asistente sube/lee/borra sin cambio HTTP y nada público; smoke contra cuenta aislada real

### B1 · Recibir la solicitud de exportación

Domain/Legal/DataExport.cs y errores; Application/Services/Legal, modelos/validator/puertos; Infrastructure/Persistence, migración y Api/Controllers/Account/DataExportsController.cs. POST, ownership, estados, idempotencia y fuentes de cuenta/Personal

- **Referencia.** `Application/Services/Roles/RoleService.cs` para validación/OperationLog/UoW; `Api/Controllers/Account/AccountDeletionController.cs` para acceso propio; `Application/Services/Legal/AccountDeletionProcessingService.cs` para fases/scopes; `Domain/Files/PlatformStoredFile.cs` para el archivo de cuenta; `Application/Modules/Forms/Services/FormsAccountDeletionParticipant.cs` para la sección de Formularios
- **Prueba.** Nuevos DataExportContractTests y DataExportTests: dos cuentas, Consumer/Business, ajeno 404, no datos de empresa, correo Email/Google, sin correo, clave/replay/carrera; clasificación global, capas, acceso y resources

### B2 · Preparar el archivo, avisar y eliminarlo

Preparación por `IMessageQueue`, outbox y señal según [ADR 0083](../../../decisions/0083-transporte-rabbitmq.md). Recuperar por identidad. Fuentes neutrales de Asistente, WhatsApp y Formularios, `AccountNotice`, plantilla de correo, participante de baja y `StoredFiles`.

- **Referencia.** `Application/Interfaces/Integrations/Legal/IAccountDeletionParticipant.cs` para composición; `Infrastructure/Messaging/Email/EmailAccountNoticeChannel.cs` para correo; `Infrastructure/Modules/Assistant/Retention/AssistantRetentionJob.cs` para borrado fuera de UoW; `Application/Models/Auth/NotifyAccountRecovery.cs` con `Application/Services/Auth/AccountRecoveryNoticeService.cs` para el mensaje, e `Infrastructure/BackgroundJobs/AccountRecoverySafetyNetParticipant.cs` con `StartupRecoveryCoordinator.cs` para su rescate
- **Prueba.** Nuevos DataExportProcessingTests: dos copias, reinicio, archivo parcial, expiración exacta de 48 h, reintentos sin segundo aviso; baja durante preparación/descarga, limpieza fallida durable; módulos apagados, retiro por guardas, teléfono reciclado; SMTP sólo correo

### F1 · Pedir los datos desde Cuenta

`src/areas/personal/account/pages/AccountPage.tsx`, API/estado de exportación y locales es/en. Botón Privacidad, key al abrir operación, 202 sin polling, estados de envío/error y falta de correo con motivo

- **Referencia.** `src/shared/api/useIdempotentMutation.ts`, `src/areas/personal/account/pages/AccountPage.tsx` y `src/shared/ui/ImportantNotice.tsx`
- **Prueba.** AccountPage.test.tsx: doble clic/red/replay, sin correo/Google, desmontar, 429 sin reenvío automático, error por code, teclado/axe y móvil

### F2 · Descargar desde el enlace del correo

Cuenta procesa query dataExport tras login, descarga autenticada y errores/expiración; limpia estado al cambiar cuenta/acceso

- **Referencia.** `src/shared/api/httpClient.ts` con api.response; patrones de `src/modules/assistant/api/export.ts` y `src/modules/assistant/lib/privateDownload.ts`, con contexto/errores de cuenta y sin importar el módulo; `src/auth/SessionRecovery.tsx` para vuelta a sesión
- **Prueba.** Nuevos DataExportDownload tests: enlace de correo, sesión ausente/distinta, expired/notReady/503, no guardar tokens/JSON, cancelar stream y revocar object URL, sin descargar un error como archivo

## Continuidad del servicio

Coordinar las pruebas de varias copias con H06 y H07. Distinguir el mantenimiento de un fallo del proxy con resultado desconocido.

### B6 · Actualizar y restaurar sin repetir efectos (parcial)

Completar [apagado y convivencia de versiones](../10-arranque-y-copias/plan.md#31-los-avisos-en-vivo-cortan-al-apagar-b6). Cortar avisos y stream del asistente con `ApplicationStopping`, evitar que el seed retroceda, reencolar trabajos desconocidos y probar orden del outbox entre dos hosts. Exigir proxies y 45 s de gracia en ACA para el apagado de 30 s. Con KAN-462, apagar Hangfire, el publicador y los receptores de RabbitMQ mediante `BackgroundExecution:Enabled` al restaurar. Leer el formato antes de deserializar `FormDraft` y tolerar enums desconocidos en SecurityEventReader y OrganizationAuditReader. Aplicar la [ADR 0060](../../../decisions/0060-dos-versiones-conviven.md) también en WhatsApp. Revisar `ResourceParityTests` sin lista manual y la actualización de la CLI local de Aspire con autorización.

- **Referencia.** `Infrastructure/Messaging/OutboxDispatchStore.cs`, `Domain/Forms/FormDraft.cs`, `Infrastructure/Persistence/Readers/SecurityEventReader.cs`, `Api/Hosting/ForwardedHeadersExtensions.cs`, `ServiceDefaults/Extensions.cs`
- **Prueba.** Dos hosts contra la misma base: un trabajo corre en uno, dos salidas al mismo destinatario salen en orden, un tipo desconocido vuelve a la cola y un `FormDraft` con `format` superior o un `SecurityEvent` con valor desconocido no tiran 500 en la copia anterior. Production sin proxies no arranca. `GracefulShutdownTests` (con un aviso en vivo abierto para en mucho menos de 30 s) y dos versiones del seed en los dos órdenes. Lleva revisión adversarial

### B12 · Apagar y retirar módulos

**Módulos en producción** ([arranque §5](../10-arranque-y-copias/plan.md#5-módulos-en-producción-b12)): retiro en dos despliegues en las cuatro guías `quitar-*`; el test «apagar no borra» de Integraciones; `FeatureManagement:<clave>=false` respetado en todas las rutas de cada módulo; la ficha de módulos habilitados corregida

- **Referencia.** `docs/guides/migracion.md#convivencia-de-versiones`; los `*ModuleOffKeepsDataTests` existentes; `Api/Modules/Assistant/AssistantApiModule.cs` para el interruptor
- **Prueba.** `IntegrationsModuleOffKeepsDataTests`; el interruptor apaga todas las rutas de Formularios e Integraciones; `ModuleRemovalGuideTests` sigue verde

### B13 · Gestionar tareas de Plataforma (319)

Seguir el [desglose JP0–JP7 de B13 y F8](../../trabajos-de-fondo/10-tareas-de-plataforma/plan.md). Adelantar el inventario y la matriz de Producto en paralelo al cierre del bloque. J1–J3 corresponden al calendario ya verificado. Usar su resultado una sola vez.

Tras H01 y K1, implementar la [política y sus pruebas](../10-contrato/plan.md#tareas-configurables-de-plataforma) sobre `ScheduledJobRegistration` y `ScheduledJobLocks`. Revisión adversarial de permisos, persistencia y efectos. Incluir migración aditiva, catálogo, traducciones, auditoría y compatibilidad con la versión anterior. `ScheduledJobClusterTests` con J1–J3 y B6.

1. Inventariar los [trabajos instalados](../../../architecture/trabajos-de-fondo.md#3-trabajos-por-reloj) por ID estable. Separar las obligaciones de los pasos opcionales en trabajos mixtos. Proteger la seguridad, la retención obligatoria, la recuperación y las conciliaciones obligatorias. Aplicar la [matriz aprobada de JP1](../../trabajos-de-fondo/10-tareas-de-plataforma/plan.md#criterio-para-revisar-los-demás-jobs). Configurar cada limpieza por separado. Al pausarla, mantener activos los borrados por RabbitMQ y los avisos de vencimiento de credenciales. Sin política guardada se conserva el cron de la versión instalada.
2. Implementar los permisos separados y las tres operaciones del contrato. Guardar política, versión, motivo y auditoría en la misma transacción. Aplicar los cambios por evento y reconciliar al iniciar con `ScheduledJobCatalogSync`. Una réplica que reinicia no debe restablecer el cron original. No habilitar la edición hasta que todas las versiones que puedan ejecutar la tarea reconozcan la política.
3. En `ScheduledJobDispatcher`, verificar estado y revisión al tomar un trabajo. Una pausa impide un disparo viejo y respeta una ejecución ya aceptada. La ejecución manual y el vencimiento simultáneo comparten una única ocurrencia. Distinguir solicitud, omisión, éxito, fallo parcial y resultado incierto en el historial. Verificar reinicio, convivencia, autorización revocada, cambios de zona, reentrega y caída tras aceptar con dos réplicas. Medir por separado el costo del servidor de Hangfire, que sigue activo aunque se pause una tarea.

### F8 · Configurar y ejecutar tareas (319)

Desde el contrato de tareas de K1 (JP2), en paralelo con B13, lista, detalle, edición, historial y confirmación según `T22R-Tareas` y `T22R-Horario`. Integrar los [horarios editables](../../trabajos-de-fondo/10-tareas-de-plataforma/plan.md#horarios-desde-plataforma) en escritorio y teléfono. Probar en MSW cambio de diario a varios días por semana, vista previa y próxima fecha confirmada, zona horaria, modos sin programación, permisos, conflicto y recuperación. Verificar que ejecutar ahora conserva el calendario y no duplica un vencimiento coincidente. F4 verifica el recorrido.

### F6 · Explicar qué pasó cuando falla el servicio

Un 5xx sin `traceId` (el 502 o el 504 del ingress, o un cuerpo que no es ProblemDetails) no lo armó la API. Hoy dice «Algo salió mal. Probá de nuevo en un rato.» sin pedir código. En una escritura pasa a decir que no sabemos si se hizo o si se guardó, y en una lectura que el servicio no responde ([ADR 0058](../../../decisions/0058-sin-redis-la-copia-sigue-en-el-trafico.md)). `src/shared/api/errorFeedback.ts` (nuevo), `src/shared/api/errorMessage.ts`, `src/shared/api/queryClient.ts` y `src/locales/{es,en}/errors.json`

- **Referencia.** El commit `20698a7f` de `../ArquitecturaBaseFront` (`src/shared/api/errorFeedback.ts`, textos `unavailable`, `unavailableWrite` y `unavailableSave`)
- **Prueba.** `errorMessage.test.ts`: 5xx con y sin `traceId`, en una lectura y en una escritura

## Seguridad y monitoreo

El [plan de borde y bots](../10-borde-y-bots/plan.md) describe el proxy, las pantallas afectadas y las comprobaciones previas al lanzamiento.

### B8 · Cerrar el acceso directo al origen

**Cloudflare delante de la Api** ([borde §2](../10-borde-y-bots/plan.md#2-cloudflare-como-proxy-b8)): `EdgeClientAddressMiddleware` para la IP real, `ForwardedHeaders:EdgeNetworks`, el origen cerrado a las IP de Cloudflare en `scripts/deploy` y el certificado Origin CA

- **Referencia.** `Api/Hosting/ForwardedHeadersExtensions.cs`
- **Prueba.** `EdgeClientAddressTests` ([borde §2.4](../10-borde-y-bots/plan.md#24-archivos-copiá-de-y-tests))

### B9 · Validar los pedidos de código

**Turnstile en el back** ([borde §3.1 a §3.4](../10-borde-y-bots/plan.md#3-turnstile-en-los-pedidos-de-código-b9-y-f7)): `IHumanVerification`, su adaptador, el filtro `[HumanCheck]` en las cinco acciones con la cuota `loginCode`, la CSP, las opciones y `humanCheckSiteKey`

- **Referencia.** `Api/RateLimiting/RateLimitAttribute.cs`, `Api/Idempotency/IdempotencyFilter.cs`, `Api/Modules/WhatsApp/Hosting/MetaContentSecurityPolicySource.cs`
- **Prueba.** `HumanCheckTests` ([borde §3.4](../10-borde-y-bots/plan.md#34-back-b9-archivos-copiá-de-y-tests))

### F7 · Mostrar Turnstile cuando corresponda

**Turnstile en los cuatro formularios de ingreso, alta y recuperación** ([borde §3.5](../10-borde-y-bots/plan.md#35-front-f7-archivos-copiá-de-y-tests)): el widget si hay `humanCheckSiteKey`, el token en `X-Human-Check`, uno nuevo por envío y el error que lo reinicia

- **Referencia.** `src/areas/public/auth/components/EmailCodeForm.tsx`, `src/modules/whatsapp/numbers/signup/embeddedSignup.ts`
- **Prueba.** `HumanCheck.test.tsx` y los de cada pantalla ([borde §3.5](../10-borde-y-bots/plan.md#35-front-f7-archivos-copiá-de-y-tests))

### B10 · Detectar errores y abusos

**Métricas y alertas de seguridad** ([borde §4](../10-borde-y-bots/plan.md#4-métricas-y-alertas-b10)): rechazos por cuota y resultado de Turnstile, y las alertas del runbook Incorporar exportación OTLP y alerta de 5xx del [backlog](../../../backlog.md#lo-que-vio-la-prueba-integral-de-arquitecturabase).

- **Referencia.** `Infrastructure/Caching/CacheMetrics.cs`
- **Prueba.** Las métricas se suman con su etiqueta, sin IP ni identidad

## Almacenamiento híbrido

[Decisiones aprobadas](../../../decisions/0081-almacenamiento-hibrido.md) · [Plan técnico y matriz por módulo](../../almacenamiento/10-almacenamiento-hibrido/plan.md)

| Orden después de H01 | Entrega comprobable |
|---|---|
| H02–H04 | Catálogo, bases compartidas y dedicadas, migraciones y conexiones. Cada organización usa únicamente su destino. |
| H05–H07 | Transacciones, aislamiento, caché, auditoría, idempotencia y trabajos. Una copia desactualizada no puede escribir en el origen retirado. |
| H08 | Herramienta administrativa para trasladar con mantenimiento por organización, reanudar y recuperar una interrupción. |
| H09–H10 | Todos los módulos funcionan en ambos modos. Probar traslado de ida y vuelta, entre compartidas y entre servidores, con otra organización activa. |

El panel, la distribución automática y las mudanzas sin interrupción quedan para después.

## Operación y pruebas reales

**Antes de promover.** Cruzar [reposo y recuperación](../../trabajos-de-fondo/10-mensajeria/plan.md#escala-revisión-y-verificación) con [Auditoría](../../auditoria/plan.md) y KAN-850, 853–857. Medir consultas por rol, memoria, consumo de Redis, conexiones, logs y trazas sin usuario, con SSE abierto y con carga. Separar costos por réplica y por destino de los costos por operación. Probar registro de recurrentes con bloqueo abandonado y arranque sin servidor de trabajos. El estado de preparación exige registro correcto donde corresponde. El panel técnico sigue de solo lectura.

I1 conserva KAN-654. Probar KAN-810 y KAN-667. KAN-858 condiciona el alta de números nuevos. Los dobles no certifican a Meta. Con B13/F8 verificar ejecución única y recuperación entre réplicas.

Preparar manual y verificación en paralelo, con recursos aprobados y entorno aislado.

### B5 · Documentar y ensayar la operación

Completar [Despliegue](../../../despliegue/azure.md) con los comandos concretos de P1–P8 y responsables: los pasos de Meta de P8 y el dominio de producción en el cliente de Google (orígenes de JavaScript y URI de redirección); configuración, feature identidad/inventarios y fichas afectadas

- **Referencia.** `docs/despliegue/`, `scripts/secretos/verificar.ps1`, `Infrastructure/Persistence/Rls/RuntimeRoleValidator.cs`
- **Prueba.** Ensayo de backup/restore y checklist de lanzamiento en I1; detector en 0. Guardas de configuración/contrato cubren lo ejecutable; no tests que comparen párrafos

### F4 · Preparar el recorrido de las pantallas

Verificar F8 en cuatro marcas con los pasos 319 de `ajustes-traspaso22-escritorio.json` y `ajustes-traspaso22-telefono.json`. Conservar los casos compatibles de los recorridos originales de 319 sin repetir pasos. Incluir permisos separados, horario, confirmación, historial y resultado incierto.

MSW, e2e, captura/galería y recorrido E10, documentación de la conducta cambiada

- **Referencia.** `src/areas/personal/account/pages/AccountPage.test.tsx` y scripts vigentes de galería/recorrido E11
- **Prueba.** Recorrido I1, tests focales/lint/tsc durante trabajo; suites completas en puerta

### I1 · Integración en un entorno aislado

Probar ICU `es-AR` en servidor de descarte según la [lista de arranque](../10-arranque-y-copias/plan.md#6-más-pruebas-en-la-i1). Envíos reales solo con autorización y destinatarios de prueba.

| Grupo | Qué comprobar |
|---|---|
| Despliegue | Imagen, migrador `mt_owner`, runtime `mt_app`, RLS, dos versiones, conexiones bajo carga, Redis, apagado y avisos en vivo. Ensayar restauración con anillo y objetos, rotación PFX y vuelta a la imagen anterior. Incluir la [verificación híbrida](../../almacenamiento/10-almacenamiento-hibrido/plan.md#despliegue-y-verificación). |
| Acceso y perímetro | Emisor principal y dos subdominios sin cruce, cookies, TOTP, Google y SMTP. Seguir la [lista de Cloudflare y Turnstile](../10-borde-y-bots/plan.md#5-antes-del-primer-despliegue-i1-y-lanzamiento), incluida la prueba de origen cerrado, IP real, Meta, Google, MCP, límites y ZAP en modo base. Incluir Cloudflare en privacidad al lanzar. |
| Cuenta y archivos | Pedir exportación, recibir correo sin registrar el enlace, ingresar y descargar JSON. Probar otra cuenta (404), vencimiento a 48 h con reloj aislado, baja concurrente, módulo apagado y Blob real. |
| WhatsApp | Probar el código de ingreso, bot, plantilla fuera de ventana y alta embebida de una organización que recibe y responde. Comprobar el [eco desde el teléfono](../../../backlog.md#verificación-de-la-etapa-arreglos-revision) y el nombre del contacto. |
| Formularios E14–E17 | Probar [publicación](../../../backlog.md#para-después-de-la-etapa-14-formularios), [datos personales en dos zonas](../../../backlog.md#para-después-de-la-etapa-16-datos-de-las-personas) y [baja, reactivación, borrado y copia](../../../backlog.md#para-después-de-la-etapa-17-ciclo-de-vida). |
| E18–E20 | Comprobar [antivirus, adjunto de 100 MB mientras se piden códigos y aviso 131052](../../../backlog.md#para-después-de-la-etapa-18-fotos-y-documentos), [condiciones y cálculos](../../../backlog.md#para-después-de-la-etapa-19-condiciones-calculos-y-lineas) y [ubicación por WhatsApp](../../../backlog.md#para-después-de-la-etapa-20-cargar-desde-la-web). |
| E21–E25 | Antes de habilitar envíos, probar [plantilla con PDF](../../../features/formularios.md), [copia de biblioteca](../../../backlog.md#para-después-de-la-etapa-22-biblioteca), [Casos](../../../backlog.md#verificación-de-la-etapa-23-asistente), [varios asistentes](../../../backlog.md#verificación-de-la-etapa-24-varios-asistentes) con Meta e IA y [archivo precargado en un Flow](../../../features/formularios.md). |
| [318, 321 y 317](../../traspasos/22/spec.md#secuencia-de-implementación) | Calificar proveedor, ambas plantillas, confirmación y recuperación sin repetir efectos. Para capacidades posteriores, piloto autorizado antes de activarlas. Conservar el alcance original de E12–E25. |

Sumar los casos manuales y bloqueados del informe del front en `docs/design/capturas/e2e-completo/2026-10-20/`. Corregir en E10 los fallos de etapas cerradas.

### I2 · Cierre

- **Código listo.** Revisar los dos repos con las suites completas una vez. Build sin advertencias, tests con Docker, build, lint y tests de front, detectores y contratos. Conservar las guardas de retiro de módulos ya verificadas.
- **Costos.** Antes de promover la imagen, pasar la [puerta de costos](#puerta-de-costos-en-producción-obligatoria): ningún ticket abierto de KAN-842 sin arreglar o sin descartar por el usuario.
- **Verificada.** Aplicar `/puerta` y `/recorrido` al corte con la integración de I1. Contrato cruzado, E2E real y galería de Cuenta, tareas y estados cambiados. Corregir con la prueba afectada. Dejar las salidas en `.local/`, tabla final corta y apagar Aspire. Promover el mismo artefacto verificado con cuentas y presupuesto aprobados.

## Instrucciones para implementar

Leer el plan y sus cuatro anexos, respetar las reglas y los [dos hitos](../../../../AGENTS.md). Avisar al coordinador antes de publicar cambios contractuales.

- **Coordinación.** Resolver H01, publicar K1 en ambos repos, coordinar back y front, registrar los cortes y reunir las cuentas para I1.
- **Back.** Implementar B1–B13 y H02–H10 con pruebas dirigidas. Usar el emulador y un solo adaptador de nube. Aislar lo propio de Azure en `scripts/deploy/proveer`. Mantener los leases, la unidad de trabajo y la privacidad de los módulos. Referir secretos solo por nombre.
- **Front.** Regenerar tipos tras K1. Cubrir F1–F4, F6–F8 y errores de E10-H. Sesión como prueba de identidad, sin historial nuevo ni URL pública. Usar Cuenta, M-Cuenta, Mensajes y los pares de F8. Presentar solo cambios visuales nuevos.

## Relación con otras etapas

- **[Módulos y suscripciones](../../modulos-y-suscripciones/plan.md).** Preparar contratos en paralelo. Acreditar ubicación, aislamiento y entrega durable antes del código comercial dependiente. E10 y MS preceden a N0. Cobro real tras facturación de Plataforma.
- **319.** B13 y F8 reutilizan el [calendario J1–J3](../../trabajos-de-fondo/10-mensajeria/plan.md#escala-revisión-y-verificación). B5 documenta y F4 verifica.

- **E9:** recibe TOTP, opciones, cuotas y telemetría; conserva 0052, el Redis dentro de ACA sin TLS de la decisión 297 (con `Cache:AllowInsecureInternalConnection`) y el anillo compartido, con la adaptación de generaciones prevista en H06.
- **E8b/E11:** nube sirve al Asistente; exportación respeta autoría y retención del inventario WhatsApp. WhatsApp funciona en producción desde la 10 (P8), y el acceso del alta embebida de producción no vence.
- **E12–E25.** Operar Formularios, adjuntos de E18 e `IStructured*` ya implementados. Verificar exportación de respuestas propias y aislamiento. F5 pasó a E12.

## Tableros (lienzo v135)

Los aprobó el usuario el 2026-10-20 en `Cuenta` y `M-Cuenta` (front 6bf8ec65), con el recorrido «Pedir mis datos». El correo «Exportación de datos lista» de Mensajes no cambia. Aplicar sus estados y textos con la actualización de F5 para el 429.
- **Pidiendo:** el botón dice «Pidiendo…» y queda apagado.
- **202:** aviso verde, «Recibimos tu pedido. Te mandamos tus datos por correo cuando estén listos.».
- **Sin red:** aviso rojo con «Reintentar» y ✕, «No pudimos conectarnos. Revisá tu conexión.».
- **429:** aplicar la regla de espera vigente de la base de E12. Conservar el texto del botón deshabilitado y mostrar la espera en el aviso según `docs/rules/errores.md` del front.
- **400 `EmailRequired`:**
  - «Exportar» queda apagado, con un ⓘ junto al rótulo; los dos abren el motivo «No podemos mandarte tus datos»;
  - el motivo dice «Agregá y verificá un correo para recibir tus datos.»;
  - en qué hacer, ofrece «Agregá un correo en «Cómo entrás»» o «O vinculá tu cuenta de Google», con el botón «Entendido».
- **Desde el enlace del correo:** el cartel «Descargando tus datos…» y después el aviso verde «Descargamos tus datos.».
- **Avisos rojos:**
  - `Expired`: «Este enlace venció. Volvé a pedir tus datos.»;
  - `NotFound`: «No encontramos esos datos en tu cuenta. Si los pediste con otra, entrá con esa.» (no dice si el pedido existe);
  - `StorageUnavailable` (503): «No pudimos descargar tus datos. Probá de nuevo.», con «Reintentar».

## Cambios al contrato

- Turnstile (B9, F7), en K1: `GET /api/auth/methods` suma `humanCheckSiteKey` (texto o `null`); las cinco acciones con la cuota `loginCode` aceptan el encabezado `X-Human-Check` y devuelven 400 `Security.HumanCheck.Failed` ([borde §3.2](../10-borde-y-bots/plan.md#32-contrato-va-en-k1)).
