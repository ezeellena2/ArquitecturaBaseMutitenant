# Etapa 10 · Contrato K1 y preparación del despliegue

_Fecha de origen · 2026-10-16_

**Estado:** pendiente · parte del [plan principal de E10](../10-despliegue/plan.md). Incorporar el [contrato de E10-H](../../almacenamiento/10-almacenamiento-hibrido/plan.md#contrato--k1-con-h01) después de H01.

## Contrato · K1

El Coordinador publica `docs/contracts/openapi.json`, DTO HTTP, stubs 501 sin efectos, errores/textos es/en y pruebas de contrato. Front ejecuta `npm run contracts`. Las rutas existentes incorporan los errores temporales de E10-H. No se agrega administración de exportaciones. Turnstile suma un encabezado y un error a cinco rutas sin cambiar sus cuerpos ([borde §3.2](../10-borde-y-bots/plan.md#32-contrato-va-en-k1)).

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

### Tareas configurables de Plataforma

[Decisión 319](../../formularios/hoja-de-ruta.md#decisiones-del-traspaso-22) · K1, B13, F8 e I1 de [E10](../10-despliegue/plan.md). [Diseño aprobado de la decisión 319](../../traspasos/22/spec.md#diseño-aprobado-del-traspaso-22) en `T22R-Tareas` y `T22R-Horario` con sus pares móviles. Conservar el panel técnico de solo lectura. En Configuración de Plataforma ofrecer únicamente los trabajos que el registro declare configurables, con operaciones y frecuencias permitidas por tarea. Sin invocación arbitraria por nombre, código o parámetros libres. Las obligaciones de seguridad, retención, recuperación y conciliación no se pueden anular. Los horarios propios de una organización siguen en su módulo.

**Limpiezas configurables.** Declarar políticas independientes para [contadores vencidos](../../trabajos-de-fondo/10-tareas-de-plataforma/job-07-limpieza-de-contadores-vencidos.md) (`rate-limit.counter-cleanup`), [claves de idempotencia](../../trabajos-de-fondo/10-tareas-de-plataforma/job-08-limpieza-de-claves-de-idempotencia.md) (`idempotency.cleanup`) y [cargas sin confirmar](../../trabajos-de-fondo/10-tareas-de-plataforma/job-09-archivos.md) (`files.safety-net`). Habilitar la edición de esta última solo cuando todas las copias hayan separado la recuperación de borrados. Admitir los modos automático con [horario editable](../../trabajos-de-fondo/10-tareas-de-plataforma/plan.md#horarios-desde-plataforma) y frecuencia diaria inicial, manual y desactivado sin fecha de reactivación. Con permiso de administración se puede apagar o reactivar cada tarea. En modo desactivado rechazar el disparo manual. La aplicación de límites, la protección contra duplicados y los borrados por RabbitMQ siguen activos.

**[Comentarios de integraciones](../../trabajos-de-fondo/10-tareas-de-plataforma/job-10-integraciones.md).** Dar a la limpieza diaria un ID estable propio y los mismos modos y permisos de las otras limpiezas. Exponerla solo tras separarla del aviso de vencimiento. Conservar el plazo de retención en Configuración de Plataforma. El Centro gestionará la anticipación del aviso como una política independiente editable desde Plataforma.

**[Sesiones de formularios de WhatsApp](../../trabajos-de-fondo/10-tareas-de-plataforma/job-14-limpieza-de-sesiones-de-formularios-de-whatsapp.md).** Incluir `whatsapp.flow-session-cleanup` con los mismos modos y permisos de las limpiezas configurables y frecuencia diaria inicial. La programación afecta solo al mantenimiento por lotes. Conservar siempre el procesamiento de respuestas pendientes y la limpieza inmediata al cerrar la respuesta.

**[Plantillas de WhatsApp](../../trabajos-de-fondo/10-tareas-de-plataforma/job-15-sincronizacion-de-plantillas-de-whatsapp.md).** Habilitar los mismos modos, horarios y permisos para la conciliación diaria de `whatsapp.template-sync` cuando todas las copias recuperen altas y bajas por RabbitMQ incluso con la tarea desactivada.

Contrato previsto bajo `/api/platform/scheduled-jobs`, con acceso exclusivo de operador y permisos individuales separados para consultar, administrar y ejecutar. Declararlos en catálogo, traducciones y contrato. No usar roles de organización.

| Operación | Efecto y aceptación |
|---|---|
| `GET /api/platform/scheduled-jobs` y `GET /api/platform/scheduled-jobs/{id}` | Estado efectivo, modos y frecuencias admitidas, horario vigente, zona, última ejecución con resultado y próxima ejecución UTC (nula en manual o desactivado). Historial paginado por fecha e identificador, con resultado y motivo seguro. Sin datos privados de organizaciones. |
| `PUT /api/platform/scheduled-jobs/{id}` | Modo, frecuencia, hora civil, zona, días de semana o intervalo cuando corresponda, versión y motivo. Validar en servidor las combinaciones admitidas por tarea. Ante 409 conservar borrador y mostrar la revisión nueva. Guardar devuelve la política y la próxima ejecución recalculada sin disparar la tarea. |
| `POST /api/platform/scheduled-jobs/{id}/runs` | Confirmación separada con permiso de ejecución, motivo, versión e Idempotency-Key. Aceptar una vez y devolver identificador consultable. Ante pérdida de respuesta recuperar el resultado. No crear una segunda ejecución si el vencimiento ya tomó el trabajo. |

**B13 y F8.** H01 asigna política e historial de control a `platform` en la base central y los recibos de efecto al destino correspondiente. La política versionada de Plataforma es la autoridad. Registrar horario civil, zona, revisión y próximo vencimiento UTC. Conservar por ejecución la tarea, el destino, la ocurrencia, el solicitante, el motivo y el estado. Serializar el disparo manual y el automático por tarea y destino. Usar la misma ocurrencia si coinciden. Con una hora local repetida ejecutar una sola vez y con una hora inexistente tomar el primer instante válido posterior. Un cambio de programación invalida avisos anteriores y respeta lo ya aceptado. Sin bloqueo largo durante el efecto. El historial se conserva durante el plazo de retención aplicable.

**Compatibilidad.** Una copia anterior nunca escribe el horario ni el estado de una tarea con política guardada. Publicar la lectura de la política un despliegue antes de habilitar la edición, porque hoy cada copia reescribe su cron al arrancar y al apagarse. Una ejecución con fallos en algún destino se informa como parcial, no como exitosa. Volver a la política anterior es una nueva revisión auditada y no repite efectos ya aceptados.

**Integración.** Reutilizar el calendario de [mensajería](../../trabajos-de-fondo/10-mensajeria/plan.md). Publicar el cambio por outbox y señal. No crear un planificador paralelo ni agregar consultas de descubrimiento. Separar la aceptación en Plataforma de la reserva del efecto en cada destino. Probar restauración, versión anterior, traslado y resultado incierto sin repetir efectos.

**Prueba contractual.** Un operador de lectura no edita ni ejecuta. Una cuenta B2B o B2C no entra. No exponer tareas de módulos retirados. Probar cambio horario, disparo doble, actualización durante ejecución, revocación, fallo y relevo según [mensajería](../../trabajos-de-fondo/10-mensajeria/plan.md#escala-revisión-y-verificación). No anunciar éxito de negocio al aceptar una ejecución. Incluir el trabajo desconocido de B6 durante dos revisiones. Verificar que la copia anterior lo difiera sin perder la ocurrencia y que el relevo no repita el efecto.

### Matriz por tarea

Fuente única de los modos por ID para JP1, JP2, B13 y F8. Reúne los modos ya aprobados. Lo marcado «pendiente» espera la decisión del dueño y no se habilita hasta entonces. Las tareas que no figuran se listan en solo lectura con el motivo.

| ID · job | Frecuencia inicial | Programación editable | Pausa y desactivación | Ejecutar ahora | Se habilita cuando |
|---|---|---|---|---|---|
| `rate-limit.counter-cleanup` (7), `idempotency.cleanup` (8), `files.safety-net` (9) y la limpieza de comentarios de integraciones (10) | Diaria | Frecuencia, días, hora y zona | Desactivado sin fecha y reactivación | Sí | JP3. El 9, cuando todas las copias separaron la recuperación de borrados. El 10, tras separarse del aviso. |
| `whatsapp.flow-session-cleanup` (14) | Diaria | Frecuencia, días, hora y zona | Desactivado sin fecha y reactivación, con advertencia por datos sensibles acumulados | Sí | JP3 y el arreglo inmediato que protege respuestas recibidas a tiempo. |
| `whatsapp.template-sync` (15) | Diaria | Frecuencia, días, hora y zona | Desactivado sin fecha y reactivación | Sí | JP3. La desactivación, cuando todas las copias recuperan altas y bajas por RabbitMQ con la tarea apagada. «Ejecutar ahora», tras reemplazar el ciclo exclusivo de una hora por la reserva común. |
| `whatsapp.message-retention` (16) | Diaria, 03:45 UTC | Hora y zona | Pausa hasta una fecha con reactivación automática. Sin desactivación indefinida. Tope de duración: pendiente. | Sí | JP3 y la pausa guardada en la política, evaluada por el despachador. |
| `forms.document-retention` (17) | Diaria | Hora y zona | Pendiente | Pendiente | JP3 y el reparto por organización del job 17. |
| `assistant.retention` (19) | Diaria | Hora y zona | Pendiente | Pendiente | JP3 y el borrado de archivos liberados por RabbitMQ en todas las copias. |
| `assistant.snapshot-retention` (20) | Cada hora | Intervalo, minuto y zona. Mínimo y máximo del intervalo: pendientes. | Pendiente | Pendiente | JP3 y la corrección del borrado de documentos (J20.1). |
| `whatsapp.flow-deprecation` (13) y `assistant.budget-alerts` (18) | Barrido actual | No | No | No | Solo lectura mientras el barrido siga protegido. Tras el corte salen del calendario. |

**Para toda tarea configurable.**
- Política versionada y persistida con modo, frecuencia, días, hora, minuto o intervalo según la fila, zona, pausa con su fecha y revisión. Guardar no ejecuta y devuelve la próxima ejecución.
- La pausa y la reactivación sobreviven a reinicios y a una copia anterior.
- Se muestran la última ejecución con resultado (éxito, parcial, fallo u omisión), la próxima ejecución en la zona del operador, el atraso y los fallos parciales.
- Consultar, administrar el horario y ejecutar son permisos independientes del calendario. Los plazos de retención siguen en su pantalla y con su permiso: `platform.settings.manage` para el Outbox, WhatsApp y Formularios, y `PlatformPermissions.Assistant.Configure` para el Asistente.
- Cada cambio se audita con operador, fecha UTC, valores anterior y nuevo y motivo.
- Probar reinicio y cambio de versión con la política guardada, hora local repetida e inexistente, dos ediciones concurrentes con 409, y disparo manual coincidente con el automático en un solo efecto.

**Tareas por evento (13 y 18).** Al retirar el barrido, el seguimiento pasa al evento. La pantalla muestra qué lo dispara y el resultado del trabajo concreto, sin frecuencia de Hangfire ni «Ejecutar ahora».

**Forma común de los simuladores (jobs 1, 16, 17, 19 y 20).**
- Consulta a demanda sin efectos: sin escrituras, reservas, purgas ni sondeos, y sin datos privados ni identificadores de personas.
- Recibe los valores propuestos y la revisión vigente.
- Devuelve:
  - la fecha de corte de la próxima ejecución;
  - totales agregados de candidatos, protegidos por motivo, candidatos adicionales y archivos compartidos;
  - la versión de la política y la revisión del horario usadas;
  - un comprobante de simulación.
- Calcula con un predicado SQL por tipo de dato, compartido con la ejecución, y un conteo acotado que muestra «más de N». Nunca consulta registro por registro.
- Confirmar una reducción exige el comprobante vigente. Cualquier cambio de valores, versión u horario lo invalida, y ante 409 se vuelve a simular.
- Rutas propuestas para JP2, con nombre ajustable al implementar:

  | Job | Ruta | Permiso |
  |---|---|---|
  | 16 | `POST /api/platform/whatsapp/settings/retention-preview` | `platform.settings.manage` |
  | 17 | `POST /api/platform/forms/settings/document-retention-preview` | `platform.settings.manage` |
  | 19 | `POST /api/platform/assistant/settings/retention-preview` | `PlatformPermissions.Assistant.Configure` |
  | 20 | `POST /api/platform/scheduled-jobs/assistant.snapshot-retention/preview` | Administrar el calendario |

### Retención del Outbox y simulador de impacto

**JP2 · [Job 1](../../trabajos-de-fondo/10-tareas-de-plataforma/job-01-retencion-del-outbox.md).** En «Privacidad y retención», incorporar `outboxRetentionDays` a `GET` y `PUT /api/platform/settings` con `platform.settings.read` y `platform.settings.manage`, respectivamente. Inicialmente 30 días. Validar en pantalla y servidor enteros de 7 a 90 inclusive. Conservar el valor si un cliente anterior omite el campo.

**Simular impacto.** Antes de confirmar, consultar a demanda con `platform.settings.manage`, sin sondeo, escrituras, reservas ni purgas. Comparar plazo vigente y propuesto sobre las filas actuales para la próxima limpieza. Mostrar hora del cálculo y próxima ejecución en la zona del operador, totales almacenados, conservados y candidatos estimados, distinguiendo candidatos adicionales. Excluir protegidos. Advertir que las comprobaciones al ejecutar pueden cambiar el resultado.

**Confirmación.** Para reducir, exigir simulación del valor y versión actuales, advertencia de borrado irreversible y confirmación explícita. Invalidar la vista previa al editar. Aplicar prueba reciente, motivo y versión de [Configuración](../../../features/plataforma-configuracion.md). Auditar operador, fecha UTC, valor anterior, nuevo y motivo junto con el cambio. Ante 409 conservar borrador, releer y repetir la simulación. Guardar solo cambia el plazo.

**Prueba al corte.** Al reducir de 30 a 7 días, conservar cierres de 7 días exactos y contar los de 10 como candidatos. Al ampliar a 60, proteger los de 31 aún presentes.

### Retención de WhatsApp y simulador de impacto

**[Job 16](../../trabajos-de-fondo/10-tareas-de-plataforma/job-16-retencion-de-mensajes-de-whatsapp.md).** En Configuración de Plataforma → WhatsApp, sumar `technicalMessageRetentionDays` a la lectura y edición de `/api/platform/whatsapp/settings` con el permiso de administración existente. Validar enteros de 30 a 90 días, inicialmente 90. Si un cliente anterior omite el campo, conservar el valor. Aplicar en la próxima limpieza a registros técnicos existentes y nuevos desde su recepción UTC. Conservar separados el plazo del chat de Plataforma, el máximo de organizaciones y el plazo efectivo de cada organización.

Reutilizar las [garantías del simulador del Outbox](#retención-del-outbox-y-simulador-de-impacto) al reducir cualquiera de los tres valores de Plataforma. Calcular a demanda para la próxima ejecución, sin leer conversaciones ni mostrar datos privados. Comparar política vigente y propuesta por tipo de dato, protegidos por motivo, candidatos adicionales y organizaciones afectadas según sus plazos efectivos. Mostrar espacio estimado solo si es fiable, sin contar archivos que conservan otro vínculo. La programación, la pausa con fecha, la forma común del simulador y su ruta están en la [matriz por tarea](#matriz-por-tarea). Exigir simulación vigente, motivo, confirmación irreversible y auditoría del cambio. Invalidar al editar o ante conflicto de versión. Guardar no purga ni recupera contenido eliminado.

### Documentos de Formularios y simulador de impacto

**[Job 17](../../trabajos-de-fondo/10-tareas-de-plataforma/job-17-documentos-de-formularios.md).** Configurar la ejecución diaria en Tareas de Plataforma con los permisos del calendario. Mantener los dos topes en `/api/platform/forms/settings` con `platform.settings.manage`. Cada organización conserva sus plazos de vencimiento de propuestas y retención de descartados o sin clasificar, inicialmente 90 días cada uno, sujetos a los máximos efectivos. Reutilizar `FormDocumentLimits` y el cálculo del módulo.

Simular a demanda para la próxima ejecución, con las [garantías del simulador del Outbox](#retención-del-outbox-y-simulador-de-impacto). Comparar topes vigentes y propuestos por organización en forma agregada, sin leer archivos ni exponer contenido. Separar propuestas que pasarían a descartadas, documentos eliminables, protegidos y candidatos adicionales. Un descarte nuevo inicia su propio plazo. Distinguir la liberación de un vínculo del borrado físico de un archivo compartido. Al reducir un tope, exigir simulación vigente, confirmación y auditoría. Invalidarla si cambian valores, versión u horario. Guardar no descarta ni elimina documentos. El comprobante incluye la versión de los topes y la revisión del horario, que se administran con permisos distintos. La [forma común y la ruta](#matriz-por-tarea) están en la matriz.

### Retención del Asistente y simulador de impacto

**[Job 19](../../trabajos-de-fondo/10-tareas-de-plataforma/job-19-retencion-del-asistente.md).** En Tareas de Plataforma permitir cambiar la hora y la zona de la limpieza diaria y mostrar la próxima ejecución. Conservar en `/api/platform/assistant/settings` el permiso `PlatformPermissions.Assistant.Configure` y el plazo global existente de 1 a 30 días de inactividad, inicialmente 30. El horario no modifica el umbral de 24 horas de los adjuntos y audios sin vincular ni posterga el borrado de archivos liberados por una baja o eliminación manual.

Reutilizar las [garantías del simulador del Outbox](#retención-del-outbox-y-simulador-de-impacto) con el permiso de configuración del Asistente. Comparar a demanda el plazo vigente y el propuesto para la próxima limpieza. Mostrar por separado conversaciones eliminables, guardadas protegidas, adjuntos y audios sueltos, vínculos que se liberarían y candidatos adicionales, sin exponer contenido privado ni contar dos veces un archivo. No equiparar la liberación del vínculo con el borrado físico. Al reducir exigir simulación vigente, confirmación y auditoría. Invalidar al cambiar plazo, versión u horario. Guardar no purga ni recupera lo eliminado. El comprobante incluye la versión del plazo y la revisión del horario, que se administran con permisos distintos. La [forma común y la ruta](#matriz-por-tarea) están en la matriz.

### Copias temporales del Asistente y simulador de impacto

**[Job 20](../../trabajos-de-fondo/10-tareas-de-plataforma/job-20-copias-temporales-del-asistente.md).** En Tareas de Plataforma configurar el intervalo, el minuto de ejecución y la zona de `assistant.snapshot-retention` con los permisos del [calendario](#tareas-configurables-de-plataforma). Frecuencia inicial de una hora. Mostrar última ejecución, resultado parcial, retrasos y próxima ejecución local. La vigencia lógica de 24 horas desde la creación se mantiene aunque se retrase el borrado. Separar esta política de las conversaciones y archivos del job 19.

En JP5 reutilizar el [simulador de impacto](#retención-del-outbox-y-simulador-de-impacto) a demanda. Comparar el horario vigente y el propuesto sobre las copias existentes a la hora de cada próxima pasada. Distinguir contenido de operaciones que se vaciaría, resultados de documentos que se borrarían, protegidos y candidatos adicionales. Mostrar totales sin contenido ni identificadores privados. Advertir la demora física estimada y confirmar el cambio con motivo, revisión y auditoría. Invalidar la simulación al editar o ante conflicto. Simular y guardar dejan los datos intactos. El horario cambia solo cuándo se borra físicamente: la vigencia lógica de 24 horas no se mueve. Para distinguir operaciones de documentos sin entrar en cada ámbito, evaluar al implementar una columna aditiva de tipo en el índice global, con un valor de reserva para las filas históricas. La [forma común y la ruta](#matriz-por-tarea) están en la matriz.

### Bajas de cuenta y simulador

**Decisiones aprobadas · JP2, B13 y F8.** En Plataforma → Configuración → Privacidad y retención → Baja de cuentas, usar `GET` y `PUT /api/platform/settings` con los permisos y controles de [Configuración](../../../features/plataforma-configuracion.md). Preservar campos omitidos por clientes anteriores. Aplicar al [job 2](../../trabajos-de-fondo/10-tareas-de-plataforma/job-02-bajas-y-retenciones-por-rabbitmq.md) las mismas reglas para solicitudes de la persona y de Plataforma.

| Ajuste | Valor inicial | Validación en servidor y pantalla |
|---|---|---|
| Gracia (`accountDeletionGraceDays`) | 30 días | Entero de 7 a 90 inclusive. |
| Recordatorios | Activos, 7 y 1 días antes | De 0 a 5. Cada anticipación es un entero desde 1 hasta la gracia menos un día. Separación mínima de un día civil. Desactivar equivale a cero. |
| Hora local | 10:00 | En la zona de la persona, sobre la fecha civil del vencimiento menos la anticipación. Resolver cambios de hora como en el calendario de E10. |
| Canales | Correo y WhatsApp | Habilitables por separado. Con recordatorios activos exigir una estrategia compatible con los canales seleccionados. |
| Estrategia | Método principal con alternativa | También todos los disponibles, solo correo o solo WhatsApp. |

Si reducir la gracia invalida recordatorios, señalar cuáles y bloquear el guardado hasta corregirlos. Por ejemplo, con 7 días de gracia ya no se admite avisar 7 días antes. La hora de aviso nunca modifica el vencimiento.

**Comunicaciones.** Mostrar los avisos de seguridad bloqueados. Al solicitar la baja, distinguir quién la inició y comunicar inmediatamente la fecha y cómo cancelarla cuando corresponda. Una cuenta suspendida no puede cancelar mientras siga suspendida. Avisar también al cancelar. En ambos casos usar todos los métodos verificados disponibles sin duplicar destinos. Al completar la eliminación, confirmar al principal. La política opcional de recordatorios no modifica estos envíos.

Para recordatorios, exigir destinos verificados y habilitados. WhatsApp requiere módulo activo y plantilla disponible. Usar la alternativa solo ante indisponibilidad del principal, nunca tras aceptación o resultado incierto. Con todos los canales, procesar cada destino una vez. Registrar omisiones sin depender de la campana tras revocar sesiones.

El [Centro de avisos](../../notificaciones/plan-maestro.md) gestiona plantillas, textos, variables, traducciones es/en, historial, estado de entrega y la alerta interna opcional configurable ante errores de eliminación. Reutilizar la política y programación de E10. Mantener fuera de la pantalla las reservas y reintentos técnicos, el adelanto de bajas aceptadas y la desactivación de garantías.

**Simulador antes de guardar.** «Ver simulación» usa el borrador, fecha y hora ficticias, zona, origen, estado y métodos ficticios. Compartir con producción el cálculo y la selección de destinos. Mostrar una cronología con fecha local, evento, canal y motivo de omisión. Distinguir vencimiento de confirmación tras el cierre. Sin cuentas reales, escrituras, encolado ni envíos. Advertir que solo afecta solicitudes nuevas.

**Aceptación.** Simular el 1/12 a las 15:00 con los valores iniciales y correo principal. Esperar aviso inmediato, recordatorios el 24 y 30/12 a las 10:00, vencimiento el 31/12 a las 15:00 en zona sin cambio horario y confirmación al completar. Comparar con el procesamiento bajo reloj controlado. Probar límites y valores inválidos, las cuatro estrategias, WhatsApp ausente, cambio horario, suspensión, cancelación, reentregas y dos ediciones concurrentes.

Antes de confirmar, mostrar la gracia efectiva sin exigir acceso a Configuración. Si cambió, refrescar y volver a confirmar. Al aceptar, fijar fecha UTC y revisión de avisos. Preservar ambas al editar o migrar, junto con las retenciones de cada módulo. Al implementar, enmendar la gracia fija de [ADR 0035](../../../decisions/0035-baja-de-cuenta.md) y [ADR 0045](../../../decisions/0045-mi-cuenta-sin-codigo-de-confirmacion.md) y actualizar fichas y manual.

### Rendimiento y costos

Distribución aprobada el 16/12. Comparar el mismo perfil y corte con los [límites de auditoría](../../../operations/auditoria-tecnica.md). Registrar resultados medidos y mantener abierta cualquier comprobación sin evidencia. Sigue vigente la [puerta de producción](../10-despliegue/plan.md#puerta-de-costos-en-producción-obligatoria).

| Entrega | Comprobación |
|---|---|
| Cierre E12–E25, en paralelo | KAN-839 debe acotar la escritura final de Excel. Medir memoria, primer byte, cancelación y concurrencia al máximo admitido. KAN-859 mide la lista por separado con 50 operadores, 2.000 contactos y 40.000 mensajes. Repetir el escenario de bandeja y exigir p95 menor a 800 ms sin degradar contador, detalle ni errores. |
| 318 y 317 | KAN-835 vuelve a medir consultas, cancelación y relevo tras sustituir el sondeo de dos segundos por señales. KAN-838 mide escrituras y volumen por respuesta durante checkpoints de 250 ms, recuperación y continuidad sin duplicar consumo. |
| B10 y B7 antes de I1 | KAN-836 y 837 limitan logs y trazas por operación, preservando errores, alertas y auditoría. KAN-840 mide accesos a PostgreSQL y Redis con cuotas calientes, rechazos 429 e invalidación entre réplicas. Mantener generaciones y evitar excepciones locales. KAN-841 prueba poda diferenciada de tokens de acceso y renovación, con revocación inmediata y recuperación de sesión. |
| I1 | Contrastar consumo y margen por réplica con el perfil Azure elegido. Medir reposo, carga, dos revisiones y degradación. Las proyecciones de precio y memoria siguen siendo estimaciones hasta el ensayo. |

### Contenedor y operación

Una imagen Linux .NET 10 contiene la API y el build Vite en `wwwroot`, mismo origen por host (0031), sin servidor Vite productivo ni CORS nuevo. **Se arma como en ArquitecturaBase, con `dotnet publish /t:PublishContainer` y sin Dockerfile:** la tubería compila antes el front (con ambos repos hermanos y SHAs explícitos) y lo copia a `wwwroot`, y verifica [RabbitMQ en la imagen](../10-arranque-y-copias/plan.md#22-rabbitmq-en-la-imagen). La imagen base es la `aspnet` completa (no *chiseled* sin `-extra`), que trae ICU y tzdata; issuer principal público en `VITE_AUTH_ISSUER` al compilar y `Authentication:Issuer` al ejecutar, idénticos. Nada de issuer desde Host ni `localtest.me` en el producto. Usuario sin privilegios, ICU disponible, fuentes actuales del PDF y directorio temporal privado fuera de wwwroot; secretos fuera de capas/argumentos de build. Una réplica mínima siempre activa para outbox/trabajos; las réplicas mantienen leases existentes. La Api comprime con Brotli o gzip el SPA y el JSON, también por HTTPS, **nunca `text/event-stream`** (los avisos en vivo y el stream del asistente), y cachea un año como `immutable` lo de `/assets`, con hash; el resto va `no-cache`, también `silent-renew.html`. Igual en cada subdominio (0031).

El despliegue exige los tres probes (corta antes de subir si falta alguno): Startup y Liveness en `/alive`, Readiness en `/health` (todos sus chequeos: PostgreSQL, Redis, `ai-keyring` y la cola de mensajes muertos). Sin Redis, `/health` da 200 Degraded ([ADR 0058](../../../decisions/0058-sin-redis-la-copia-sigue-en-el-trafico.md)): alertar por `Degraded` o métricas de caché, no por código HTTP. Startup cubre el seed. Trazas (`OTEL_EXPORTER_OTLP_ENDPOINT` en `ServiceDefaults`) y RUM se cotizan con P1. Forwarded headers (`X-Forwarded-For`/`X-Forwarded-Proto`) sólo desde proxy conocido; en Container Apps, la excepción del [Despliegue](../../../despliegue/azure.md): confía en el ingress sin lista y toma solo la dirección de la derecha (`ForwardLimit = 1`), porque sus IP internas cambian y, con una red propia, Azure no documenta su rango (decisión técnica del 2026-11-29); proxy/CDN preservan `Host` (no `X-Forwarded-Host`) y lo incluyen en la clave de caché. HTTPS, cookies y CSP de E9 (Google y Facebook). DNS principal y `*.<principal>` al mismo ingreso con certificado wildcard; subdominio sólo público, tenant privado por claim. Sin endpoint nuevo de operación.

**Base:** antes de comprar nada más, se prueba ICU `es-AR` en Azure ([arranque §2.3](../10-arranque-y-copias/plan.md#23-crear-la-base-en-azure)). PostgreSQL 18 compatible con los tests actuales, ICU `es-AR` al crear la base, RLS forzado y separación mt_owner/mt_app. El DBA/bootstrap del proveedor crea roles y base; **un job migrador con mt_owner antes de cada revisión, que aplica las migraciones de EF y después crea el esquema de Hangfire** ([arranque §2.1](../10-arranque-y-copias/plan.md#21-el-paso-migrador)), una ejecución serializada por ambiente; la API usa sólo mt_app, no migra en Production. El seed idempotente existente se conserva. La factory de diseño admite `Migrations:ConnectionString` desde el ambiente del job, en lugar de su conexión fija; sin esa variable conserva el scaffolding offline. El migrador no corre dentro de la API que atiende tráfico ni recibe secretos por argumentos impresos. dotnet-ef usa la versión EF central, sin otra versión independiente.

**Archivos:** implementar Azure Blob de P4 como IFileStore **e IFileStoreMaintenance**, con la suite de conformidad escrita contra los puertos para que un adaptador S3 futuro sea pasar la misma suite ([arranque §4](../10-arranque-y-copias/plan.md#4-nube-portable-b3-y-b4)); disco sólo Development/Testing, y `LocalFileStore` no arranca fuera de ellos. Mantener keys opacas, longitud exacta, borrado idempotente, confirmación y búsqueda acotada de huérfanos por categoría/fecha. Contenedor/bucket privado, TLS, cifrado en reposo e identidad de carga de trabajo del host con permisos mínimos; no ACL públicas ni fallback a disco en Production. La capa elegida no altera contratos de Asistente y conserva los adjuntos ya implementados en E18. **Sin prefijo ni contenedor por organización:** las claves siguen opacas en un solo contenedor privado. El aislamiento lo dan la metadata de cada módulo, con RLS, y la Api, y borrar lo de una organización recorre esa metadata.

**CI/CD:** front descarga el back hermano y corre contracts:check obligatoriamente; eliminar la salida exitosa por repo ausente. Token de checkout `secrets.CONTRACTS_READ_TOKEN || github.token`: lector de la contraparte para privados, lectura pública con el token estándar; `persist-credentials:false`. Jobs de PR sin secretos privilegiados, sin pull_request_target ejecutando código del PR; un checkout fallido no da verde. Release toma dos SHAs verificados, construye imagen/bundle y despliega por digest usando GitHub Actions/OIDC de P1. `id-token:write` sólo en despliegue, trust con audience y subject reales de repo/ref y rol por ambiente; sin claves cloud permanentes. Con los repos públicos (298), producción es un environment con el usuario como revisor obligatorio, limitado a `main`. Promoción manual del artefacto verificado, sin recompilarlo; bundle antes de tráfico y rollback de imagen compatible, nunca downgrade automático de base.

**Secretos/certificados:** claves existentes de configuracion.md y scripts/secretos (`verificar.ps1` suma `Authentication:Issuer`, `Authentication:Certificates:*`, `ConnectionStrings:appdb`, `ConnectionStrings:cache`, `Migrations:ConnectionString` y las de Turnstile, que hoy no cubre), PFX distintos para firma/cifrado OpenIddict y Data Protection, anillo persistido compartido; Redis dentro del entorno, con contraseña y sin TLS (297). Gestor de secretos por ambiente, sin valores en logs/artefactos. B4 agrega listas `Previous` de `{Base64,Password}` en `Authentication:Certificates:{Signing,Encryption}` y `DataProtection:Certificate`: se emite con el actual y se valida/descifra con los anteriores; probar entre réplicas y no retirar uno mientras existan tokens o datos que dependan de él. Correo de producción (P6): el SMTP de Gmail que ya se usa, con prueba de entrega; el resto, en «Al lanzar un producto» del [Despliegue](../../../despliegue/azure.md). Nada nuevo de IA, formularios o negocio.

### Lo que ya anduvo en ArquitecturaBase (traspaso 20)

Se toma la receta de su `docs/deploy/`, no el código:
- un script que se puede volver a correr crea la infraestructura y genera adentro de Azure las contraseñas, la clave HMAC y los PFX, como secretos de la Container App; nunca regenera un PFX ni un anillo, y GitHub no guarda secretos;
- la tubería guarda el paquete 30 días para promoverlo sin recompilar; al publicar corta sin probes, migra con un acceso temporal a PostgreSQL, **recién después** crea la revisión, espera que quede sana y prueba desde Internet `/health`, `/`, `/silent-renew.html` y el discovery;
- la imagen se arma con `dotnet publish /t:PublishContainer`, sin Dockerfile, y la migración con `dotnet ef migrations bundle`; acá el migrador es un comando de la imagen porque también crea el esquema de Hangfire;
- en el runner, `tzdata-legacy`; en Git Bash, `MSYS_NO_PATHCONV=1`; un secreto cambiado pide reiniciar la revisión activa.

### WhatsApp en producción (P8)

Desde la 10, producción tiene WhatsApp: el número real de la plataforma, con los códigos de ingreso, el bot y los avisos del sistema de la E8, y el alta embebida para que cada organización conecte el suyo (E11). No se cambia código de WhatsApp: son configuración, secretos y verificación. Qué lleva la app de producción, el número de la plataforma, los límites de Meta y los secretos: [Despliegue](../../../despliegue/azure.md).

### Borde y bots (2026-12-12)

**Todo el detalle está en [Etapa 10 · Borde y bots](../10-borde-y-bots/plan.md), que es parte de este plan: quien programe B8, B9, B10, F7 o la I1 lee los dos archivos.** En corto: Cloudflare como proxy, con el origen cerrado a sus IP y la IP real del cliente bien leída (B8); Turnstile, el captcha casi invisible de Cloudflare, en las cinco rutas con la cuota `loginCode`: cuatro mandan un código y una dice si una cuenta existe (B9 y F7); métricas y alertas de seguridad (B10); y su prueba real en la I1, con una pasada de OWASP ZAP. Cambia P5 del runbook: de «solo DNS» a proxy.

Fuentes técnicas: [bundles EF](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying#bundles), OIDC de GitHub para [AWS](https://docs.github.com/en/actions/how-tos/secure-your-work/security-harden-deployments/oidc-in-aws) y [Azure](https://docs.github.com/en/actions/how-tos/secure-your-work/security-harden-deployments/oidc-in-azure), y [disponibilidad de ambientes GitHub](https://docs.github.com/en/actions/how-tos/deploy/configure-and-manage-deployments/manage-environments). Se aplican los parámetros aprobados en P1–P7, no se construyen dos plataformas, pero lo propio de Azure queda aislado en los scripts de «proveer» para que mudarse sea solo escribir otros ([arranque §4](../10-arranque-y-copias/plan.md#4-nube-portable-b3-y-b4)).
