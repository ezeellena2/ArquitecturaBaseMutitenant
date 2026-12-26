# Exportar mis datos · KAN-65

**Estado:** insumo · se retira cuando el contrato y los casos de aceptación pasen al desarrollo posterior al lanzamiento de E10.

La [decisión del 29/11/2026](https://ezequielellena0003.atlassian.net/browse/KAN-65) difiere el autoservicio. En el lanzamiento rige el [procedimiento manual](../../../operations/runbook.md). Las claves originales B1, B2, F1 y F2 se conservan para retomar el trabajo. Quedan fuera de K1, ARCHIVOS e I1. B3 sigue en [E10](plan.md#archivos-y-privacidad).

**Por decidir antes de programarla:** si se entrega lo que una persona le respondió a una empresa. Acá figura que sí. La [regla](../../../rules/datos-personales.md) y la [atención manual](../../../operations/runbook.md) dicen que solo lo de su cuenta, su espacio personal y su lado de lo compartido. Conviene verlo con quien asesore en datos personales.

## Contrato previsto

### Exportar mis datos

Base `D = /api/me/data-export`. `[Access(Consumer, Business)]`, sólo la cuenta autenticada: ni `userId` ni `tenantId` de entrada, sin permiso de empresa y sin roles nuevos. Como las demás acciones propias, no pide reautenticación (0045). Estar en Business no convierte sus datos empresariales en personales. Plataforma no solicita exportaciones de otra persona.

| Método/ruta | Entrada | Éxito | Errores específicos |
|---|---|---|---|
| POST D | JSON `{}`; `Idempotency-Key: UUID` obligatorio | 202 `{id:uuid,state:"Queued",requestedAtUtc:datetime}`; Location con la ruta de descarga | 400 `Identity.DataExport.EmailRequired`; 409 `Identity.DataExport.AccountUnavailable` |
| GET D/{id}/download | UUID propio; sin body ni token en URL | 200, archivo JSON UTF-8, `Content-Disposition: attachment; filename="mis-datos.json"` | 404 `Identity.DataExport.NotFound` / `Identity.DataExport.Expired`; 409 `Identity.DataExport.NotReady` / `Identity.DataExport.Failed`; 503 `Identity.DataExport.StorageUnavailable` |

POST usa `[Idempotent]` con respuesta sólo técnica: mismo cuerpo/clave conserva id, fecha y 202 y no repite trabajo/correo; dos claves son dos solicitudes. GET no consume el archivo: se puede volver a descargar durante su vigencia. No hay historial ni polling nuevo.

El aviso se manda **sólo por correo**. Se elige el principal utilizable con correo verificado (`Email` o `Google.ContactEmail`); luego otro correo verificado utilizable, orden estable por id, sin duplicarlo. Sin destinatario, 400: «Agregá y verificá un correo para recibir tus datos.» No se elige un teléfono ni se usa directamente `AspNetUsers.Email`. Se revalida la propiedad/utilidad del método al preparar y enviar el aviso, siguiendo el outbox existente.

Al terminar el JSON se fija `readyAtUtc` y `expiresAtUtc = readyAtUtc + 48 horas`, con TimeProvider. En la misma UoW se marca Ready y se encola «Exportación de datos lista», con enlace al dominio principal `/cuenta?dataExport={id}` y vencimiento formateado por DisplayFormatter, cultura/zona explícitas. El enlace no contiene credenciales: al abrirlo exige iniciar sesión con la misma cuenta y descarga mediante httpClient autenticado. No entrega URL pública del bucket ni SAS/presigned URL. La demora del correo no amplía las 48 horas. El correo sigue el tablero Mensajes, variante «Exportación de datos lista».

Todos los errores son ProblemDetails con `code`, `traceId` y resources es/en. Además: 400 `Request.Invalid`/`Validation.Failed`; 401 `Http.Unauthorized`; 403 `Tenancy.Access.Wrong`, `Http.Forbidden` o `Legal.AcceptanceRequired`; 429 `Security.RateLimit.Exceeded` con `retryAfter` y Retry-After, heredado de E9. Idempotencia conserva 400 `Request.IdempotencyKeyRequired`, 409 `Request.InProgress`, 422 `Request.IdempotencyKeyReused`. POST declara 202/400/401/403/409/422/429; GET, 200/400/401/403/404/409/429/503. Recurso ajeno/revocado siempre 404 NotFound; vencimiento propio dice «Este enlace venció. Volvé a pedir tus datos.»; NotReady, «Todavía estamos preparando tus datos.»; Failed, «No pudimos preparar tus datos. Volvé a pedirlos.»; AccountUnavailable, «Tu cuenta no permite preparar una exportación ahora.»; StorageUnavailable, «No pudimos descargar tus datos. Probá de nuevo.» GET y correo nunca exponen el estado de otra cuenta. Respuestas de descarga, errores y navegación del enlace: `Cache-Control: no-store`, sin caché Redis.

### Contenido y preparación

Archivo con `{schemaVersion:1,requestedAtUtc,generatedAtUtc,account,personal,shared,modules}`: contrato de archivo versionado, sin versionar la API (0005). `account`: nombre/apellido, preferencias, métodos propios sin credenciales, consentimientos y fechas; `personal`: preferencias y datos propios, null sin espacio Personal; `shared`: sólo copias del lado de la persona; `modules`: secciones aportadas por los módulos instalados. JSON invariante: instantes UTC Z, fechas civiles YYYY-MM-DD, null sin dato y Money con moneda. Se leen lotes/cursor y se escribe un stream temporal privado, sin cargar toda la exportación en memoria. `generatedAtUtc` identifica el cierre de la lectura; no se promete un snapshot histórico anterior a los cambios del usuario.

- Asistente: conversaciones/mensajes propios del acceso Personal y metadatos de sus adjuntos; nunca conversaciones Business ni Plataforma, presupuestos empresariales o claves. No cambia las retenciones de 0048/0051.
- WhatsApp: inventario personal de identidad/Personal de la feature vigente y B7 de E11: contactos y vínculos propios, mensajes propios por propietario original o copia personal autorizada, metadatos/estados y texto todavía retenido. No se infiere dueño por el titular actual de un teléfono ni se exporta la bandeja de la empresa. Reasignar un contacto no transfiere historia.
- Formularios: las respuestas y documentos propios de la persona, con el mismo criterio de autoría que su participante de baja (`FormsAccountDeletionParticipant`). Integraciones: B1 comprueba si guarda datos personales (credenciales y comentarios son de la organización) y, si guarda, suma su sección.
- No incluye datos privados empresariales, secretos, tokens, hashes, enlaces de acceso, payloads de outbox ni adjuntos binarios dentro del JSON. Un módulo apagado conserva su obligación de exportar datos personales retenidos; retirarlo elimina su contribuidor, sin referencias del núcleo a sus tipos.

`platform.DataExports` es metadato global de cuenta: propietario, estado, fechas y deduplicación del aviso; nunca el JSON. **El archivo va en `StoredFiles` como un `PlatformStoredFile`** ([ADR 0075](../../../decisions/0075-archivos-en-el-nucleo.md), [archivos](../../../rules/archivos.md)): la exportación guarda solo el vínculo, y la confirmación, los huérfanos y el borrado son los de `StoredFileCleanupService` y `StoredFileSafetyNetJob`, sin limpieza propia. Se clasifica por tipo exacto en las guardas de persistencia; cada consulta filtra propietario. Estados internos Queued→Processing→Ready, con Failed/Revoked/Expired. La preparación usa `IMessageQueue`, outbox en la base de origen y señal a RabbitMQ según [ADR 0083](../../../decisions/0083-transporte-rabbitmq.md). Recuperar por identidad los estados Queued y Processing vencidos sin descubrimiento periódico. Opciones ValidateOnStart: máximo de intentos, lotes de 100 y plazo de rescate. El servicio público abre una UoW por fase y libera la transacción antes de leer o escribir almacenamiento. Cada fuente de datos entra únicamente al scope Personal derivado de la cuenta; no recorre Business para leerlo como datos personales.

Decisiones técnicas: nuevo puerto neutral `IAccountDataExportSource` en Application para contribuciones del núcleo/módulos, siguiendo la composición de `IAccountDeletionParticipant`; sin helpers genéricos ni nuevos puertos de formularios. Cuenta, estado y propiedad se revalidan antes de publicar y antes de abrir el stream. Un participante de baja revoca exportaciones al pedir la baja y registra eliminación durable del archivo; la limpieza física va después del commit, con reintentos y Delete idempotente, sin IO externo dentro de la UoW. El vencimiento aplica aunque el borrado físico tarde; un corte entre subir y confirmar lo recoge la limpieza de `StoredFiles`. No se marca Ready ni se manda correo por archivo incompleto. Auditoría técnica sin JSON, contacto completo ni storageKey.

## Tareas posteriores al lanzamiento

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

## Verificación integrada

Pedir la exportación, recibir el correo sin registrar el enlace, iniciar sesión y descargar el JSON. Comprobar otra cuenta (404), vencimiento a las 48 horas de estar listo, baja concurrente, módulo apagado, propiedad histórica y archivo privado. Contrastar cobertura por módulo con H01 y la retención de KAN-573.
