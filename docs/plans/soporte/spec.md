# Soporte de la app · Especificación de producto

**Estado:** pendiente · [D1–D5 aprobadas el 16/12/2026](../formularios/hoja-de-ruta.md#decisiones-de-soporte-d1-a-d5). Antes de ARCA, con el período de membresía entregado y sin esperar todo el Centro de avisos. [Diseño aprobado y plan S1–S7](plan.md). Programación pendiente.

**Partes de esta spec.** [Contratos y pruebas H1–H9 y X1–X5](spec-parte-contratos-y-pruebas.md) y [matriz por operación y auditoría](spec-parte-matriz-y-auditoria.md). Aplicar ambas a K0, K1 y S1–S7.

## Qué leer ✓

1. [304 y 305](../formularios/hoja-de-ruta.md#5-decisiones-de-producto), [hoja de ruta](../plan-de-desarrollo.md), [revisión](revision.md) y [traspaso 21](traspaso.md). Este último aporta los detalles de los siete recorridos, rangos y ejemplos de origen. Resolver las diferencias según esta spec y las reglas locales. Transferir las reglas definitivas a las fichas antes de retirar los insumos.
2. Para los límites entre áreas, [módulos](../../rules/modulos.md), [habilitación](../../rules/modulos-habilitados.md), [permisos](../../rules/permisos.md), [multitenancy](../../rules/multitenancy.md), [guardado](../../rules/guardado.md) y [ubicación de datos](../../rules/persistencia-ef.md).
3. Para la interfaz, [HTTP](../../rules/api-http.md), [concurrencia](../../rules/concurrencia.md), [repetición segura](../../rules/idempotencia.md), [cuotas](../../rules/cuotas.md), [datos personales](../../rules/datos-personales.md), [archivos](../../rules/archivos.md), [búsqueda](../../rules/paginado-y-busqueda.md) y [rendimiento](../../rules/rendimiento.md).
4. Para efectos, [trabajos](../../rules/trabajos-de-fondo.md), [caché](../../rules/cache.md), [avisos](../../features/notificaciones-integracion.md), [IA](../../decisions/0064-reglas-de-toda-la-ia.md), [acciones](../../decisions/0068-acciones-del-asistente.md) y [reportes y MCP](../../decisions/0074-ia-integral-reportes-y-mcp.md). Las referencias de código para cada tarea figuran en Pasos.

## Decisiones tomadas

- **304.** Soporte del proveedor pertenece al acceso Empresa de la organización activa. Un solo Jira Cloud Software `SOP`, Error para problema y Tarea para mejora. Credencial de Plataforma en secretos del despliegue. Etiquetas opacas y estables de organización y pedido. Lectura local. El asistente prepara y la persona confirma en la misma pantalla que el alta manual. Plataforma fija topes.
- **305.** Desde S2 los avisos por WhatsApp usan el número de Plataforma. Texto dentro de la ventana de 24 horas de esa conversación y plantilla del sistema aprobada fuera de ella. Conservar las apps separadas de desarrollo y producción (303). Ningún envío comercial de N7 consume ese número.
- La integración se ofrece mediante un módulo quitable `helpdesk` de ámbito Business. Aplicar el catálogo y los derechos efectivos de 0069 sin deducir precios ni crear un plan comercial. Sin conexión, ocultar capacidad y rutas de negocio. Con configuración parcial, detener el arranque. Sin IA, WhatsApp, automatizaciones o archivos, conservar las funciones independientes.

## Qué se construye

### Visibilidad y privacidad

`[Access(Access.Business)]`, `[FeatureGate("helpdesk")]` y permisos de organización. `helpdesk.delete` incluye `helpdesk.readall`, que incluye `helpdesk.request`. Agregar catálogo, es/en, roles de sistema, delegación de 0061 y verificación en cada ruta, canal y enlace. El acceso a otra empresa dentro de la misma organización no crea un nuevo ámbito de Soporte. No aceptar `tenantId`, autor, estado ni clave de Jira como autoridad del cliente.

| Quién, con permiso efectivo | Puede ver | Puede hacer |
|---|---|---|
| Solicitante del período vigente | Propios desde el 202 y novedades propias | Responder con clave mientras no esté eliminado. Confirmar su problema resuelto en plazo. Borrar los propios cerrados según reglas de retención. |
| Seguidor del período vigente | Seguidos en «Míos», incluso al resolverse | Responder y leer sus novedades. Nunca confirmar en nombre del autor. |
| Compañero | Abiertos humanos compartidos y recibidos de su organización | Buscar, abrir y adherirse una vez. Leer sin consumir novedades de otro. |
| Lectura total | «De todos», incluidos privados, cerrados, en envío y fallas propias con estado, fecha, referencia y resumen seguro | Inspeccionar sin responder por otro. Diagnóstico técnico y fallas globales reservados a Plataforma. |
| Borrado de ajenos | Igual a lectura total | Además, eliminar cerrados autorizados. Nunca borrar el ticket remoto. |
| Persona, sitio público o Plataforma | Sin acceso a las rutas empresariales | Plataforma gestiona topes y el ámbito global independiente. Toda intervención operativa sobre una organización exige autorización, `SecurityEvent` e `ITenantScope.Enter` fuera de transacción. |

Aplicar la misma política a adjuntos, consultas por id, búsqueda, totales, sugerencias, conteos, avisos, reportes y exportaciones. Revalidar cuenta, período de membresía de N1, legales, módulo, acceso y recurso al ejecutar y al entregar. D5-A separa la autoría histórica del acceso vigente. Al reingresar no se heredan pedidos ni seguimientos. Suspender corta el acceso sin cambiar de período. No transferir la autoría al siguiente ocupante de un correo o teléfono.

Antes de enviar, mostrar al autor audiencia interna y datos que salen al proveedor. «Privado» limita la lectura interna al autor y a quienes tienen lectura total. Excluirlo siempre de similares y adhesiones. Derivar nombre y contacto verificable de la cuenta, admitir identidad sin nombre ni correo y nunca sustituirlos por el teléfono. Sanitizar ruta con el patrón de navegación, sin identificadores personales, query ni fragmento. Solo traza W3C del mismo acceso. Excluir secretos, texto, PII, URLs firmadas y cuerpos de logs, auditoría técnica, caché compartida y telemetría. Incluir baja, exportación, anonimización de identidad, índice de búsqueda y copias del canal en el inventario de datos. Documentar tratamiento y plazo en Jira por separado del borrado local.

## Pantallas ✓

**V3F aprobada el 17/12/2026.** [Las 18 parejas vigentes](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/92d8f23fe37a5193783a39699a02937bd1f97d7e/docs/design/estudio/V3F-Soporte/README.md) están en Genérico, Nexobyte, Tower Travel y Del Sud, escritorio y teléfono, es/en. Cada ID incluye su par `M-`. En [Diseño](diseno-v3f.md) usar `v3f` (279 pasos), `v3f-avisos` (39) y `v3f-origen` (36), sufijo `-escritorio` o `-telefono` y `-en` para la comparación en inglés. En 04–06 cruzar N8 por recurso y canal con el emisor de Plataforma de N11.

Los [originales del 16/12](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/tree/24953655b71d7cc289874c6ecc8dd7d3c78e2e46/docs/design/estudio/SO-Pedidos) y sus recorridos se conservan para comparar.

**Decisión 327 · 19/12/2026.** En 01, 05 y 11 rigen las [listas compactas](diseno-v3f.md#listas-compactas) para identificar filas, consultar y mostrar acciones en Genérico, escritorio y teléfono. V3F conserva estados, edición y retorno. Se mantienen navegación, permisos y alcance D1–D5.

| Recorrido | Tableros multitenant aprobados | Adaptación y estados obligatorios |
|---|---|---|
| S1 · Pedir | `V3F-Pedidos` (consulta `LC3-V3F-Pedidos`), `V3F-Nuevo`, `V3F-Inicio` | Menú, «Míos / De todos», vacío inicial y tras reingreso, filtros en URL, selección, anterior/siguiente entre páginas, envío y retorno. Alta con «Privado», aviso de audiencia, capturas, previsualización, quitar, duplicada, campo inválido, 429 y resultado incierto. Inicio abre el mismo editor con propuesta revisable. En teléfono, revisar destinatario y audiencia antes de enviar. |
| S2 · Seguir | `V3F-Detalle`, `V3F-Avisos` (consulta `LC3-V3F-Avisos`), `V3F-Preferencias` | Panel y enlace directo, indicador accesible, mensajes y autor opcional, lectura parcial, acceso a Jira sin verificar, eliminación confirmada, respuesta pendiente o fallida. Campana, preferencias, avisos agrupados D4 y apertura desde WhatsApp. |
| S3 · Video | `V3F-Grabacion`, `V3F-Video`, `V3F-Limites`, `V3F-Borrar` | Antes de capturar, explicar qué se comparte y exigir la acción voluntaria de iniciar seguida del permiso nativo. Barra visible al navegar, detener, corte y regreso, cámara/galería, permiso denegado, navegador incompatible, previsualizar, quitar, reanudar, renovar permiso y descargar. Configuración de Plataforma, conflicto y confirmación de borrado. |
| S4 · Sumarse | `V3F-Similares` (consulta `LC3-V3F-Similares`), `V3F-Adhesion` | Sugerencias tras una pausa, ver conservando borrador, «A mí también me pasa», ya seguido, cierre concurrente y visibilidad D1. |
| S5 · Clasificar | `V3F-Clasificacion` | Indicar quién ordena solo si corresponde. No exponer prioridad, componente ni motivo al cliente. |
| S6 · Resolver | `V3F-Falla`, `V3F-Sistema`, `V3F-Resolucion` | Aviso con código, cancelar o volver al origen, pregunta de cierre, reabrir, nueva resolución, vencimiento, Sistema según D2, ajuste de días. |
| S7 · WhatsApp | `V3F-WhatsApp`, `V3F-Agente` | Entrada por Plataforma con consultas activas y sin operador, selección de organización y privacidad, caso del agente, previsualización, cambiar, confirmar, propuesta vieja, derivar, acuse y enlace. Origen visible en detalle. |

En las siete familias, escritorio y teléfono, teclado y foco de retorno, lector de pantalla, es/en, fechas en zona local, carga, vacío, error, sin permiso y módulo apagado. Sin desplazamiento horizontal de la página. Limpiar la memoria de borrador, contexto de error, consultas, URLs de objetos y pistas de grabación al cerrar sesión o cambiar de acceso. Abortos y respuestas tardías no repueblan la vista.

## Contrato ✓

Propuesta K1. Tomar los cuerpos y códigos base de la [matriz de origen](traspaso.md#contrato-de-referencia-para-back-y-front) con estos cambios locales. Prefijo `/api/organization/helpdesk`, permiso `helpdesk.request` salvo restricción adicional. Toda respuesta privada con `no-store`. Registrar en `docs/contracts/openapi.json` y generar el cliente antes de dividir el trabajo.

| Ruta relativa | Entrada y resultado |
|---|---|
| `GET limits` y `GET requests` | 200. Topes efectivos, tipos y versión de aplicación. Lista paginada con filtros de origen y orden por número, fecha, tipo, título, solicitante o estado, desempate id. `scope=all` exige lectura total. |
| `POST requests` | Multipart con `type,title,description,screenName,screenPath,lastTraceId?,files[],videoKey?` y `visibility` (`shared` o `private`) elegida al crear. 202 con `id,ticketKey?,type,title,createdAtUtc,state`. Acepta trabajo local sin esperar a Jira. |
| `GET requests/similar` | `title` acotado, 200 con hasta tres resúmenes autorizados. Evitar registrar valores de búsqueda. |
| `GET requests/{id}` y `GET requests/{id}/messages` | 200. Cabecera, `jiraAccess`, visibilidad, versión, corte de novedades y acuse H5, origen, autor opcional, vínculo propio/seguido, acciones permitidas y archivos. Mensajes por cursor estable fecha/id, dirección, tipo, autor opcional y estado de entrega. |
| `PUT requests/{id}/seen` | `seenRevision` y `receipt` del tramo mostrado (H5). 204 sin retroceso. 409 si excede el corte acreditado. |
| `POST requests/{id}/joins`, `/replies` y `/confirmation` sobre el mismo id | Adhesión con contexto y texto opcional, respuesta con texto, confirmación con `fixed` y texto obligatorio si sigue fallando. Incluir versión del caso o resolución correspondiente. 202 con mensaje. Revalidar bajo bloqueo. |
| `DELETE requests/{id}` | Versión, pertenencia o permiso de borrado y estado válido. 204. Bloquear efectos pendientes o inciertos antes de purgar. |
| `POST videos`, `POST requests/{id}/captures/{fileId}/playback` y `GET requests/{id}/captures/{fileId}` | H6. `previousGrantId` al renovar. 200 con concesión o referencia verificada, 204 con permiso de reproducción, 200/206 al leer, 416 por rango imposible. Sin almacenamiento, 409 al pedir subida. |
| `POST refresh` | `requestId?` autorizado o ronda agrupada. 200 con `syncRevision,syncing,lastSyncFailed`. `statusOnly` consulta sin disparar otra ronda. Acotar la señal a lo visible para el receptor. |
| `POST /webhooks/helpdesk/jira` | Señal firmada de Plataforma (H2). 204 al admitir o descartar de forma definitiva. Sin sesión humana. |
| `GET/PUT /api/platform/helpdesk/settings` | `[InstalledModuleRoute]`, acceso Plataforma y `PlatformPermissions.Settings.Manage`. GET 200 con versión y límites. PUT solo manual con segundo factor reciente, `version`, motivo y valores, 200 con `VersionResponse`. Sin cambios, mantener versión. Incluir altas, capturas, permisos de video, tamaño, minutos, retención, días de confirmación y tope de Sistema por ámbito. |

Errores ProblemDetails con `code` y `traceId`. 400 por campos o clave faltante, 401 sin sesión, 403 por permiso, 404 indistinguible para módulo apagado o recurso invisible, 409 por adhesión inválida, confirmación vencida, borrado pendiente o `General.ConcurrencyConflict`, 413 por tamaño, 429 con espera y 503 por indisponibilidad operativa. Jira caído conserva la lectura local.

`[Idempotent]` en POST humanos con efecto, incluido refresco que encola. Webhook por identidad del evento firmado, sin clave humana. Aplicar `DurableReference` y `IDurableIdempotencyContributor` a altas y mensajes privados. Mismo multipart normalizado, misma clave. `Request.InProgress` da 409 y `Request.IdempotencyKeyReused` da 422. Al borrar conservar marca técnica y responder 404 al repetir. Nunca almacenar SAS o cookies para repetir un permiso. Vincular concesión a cuenta, sesión, organización y objeto. La repetición autorizada conserva el vencimiento y no vuelve a contar cupo. Aplicar perfiles existentes y sumar el tope de negocio distribuido bajo bloqueo por organización y actor a web, Inicio y chat, después de deduplicar.

## Datos ✓

- En el destino operativo de [0081](../../decisions/0081-almacenamiento-hibrido.md), esquema `tenant`, `ITenantOwned`, filtros, `FORCE RLS`, rol restringido e inmutabilidad incluso en base exclusiva. Identificadores UUID, fechas UTC, estados cerrados, versión `xmin` para ediciones. Claves foráneas compuestas por organización y recurso. Identidad, permisos, asignación de destino y configuración de Plataforma permanecen centrales. Sin transacciones distribuidas ni FK entre bases.
- Pedido con autor y período de creación salvo Sistema, origen, tipo, título, descripción, contexto, visibilidad obligatoria en altas humanas, marca de propuesta, estado de envío, incidencia externa estable, clave visible, estado del ticket, resolución, confirmación, ocurrencias, revisión de novedades y proyección de búsqueda. Unicidad por ámbito para propuesta, vínculo externo y huella aplicable. Índices con organización primero para autor/período/fecha/id, ordenamientos, retención y vencimientos. `ApplySearch` y trigramas en listados. Prefijos normalizados y GIN para similares con política de visibilidad antes de ordenar.
- Participantes únicos por pedido, actor y período con última revisión vista. Mensajes por pedido/fecha/id, respuesta saliente con identidad durable y comentario entrante único por incidencia e id de Jira. Adjuntos por posición y `FileId`. Clasificación con instantánea acotada, operación y vencimiento. Sincronización por organización, progreso por ticket y bloqueo por recurso. Índices parciales para reservas, reintentos y candidatos. Incidentes globales separados en Plataforma sin organización ficticia.
- Registro de negocio, vínculos de repetición, hechos del Centro y outbox operativo en el mismo commit cuando corresponda. Particionar caché y señales por ámbito, actor y permiso. Generaciones en el commit y lectura directa en transacción. Solo opciones técnicas comunes por sitio/proyecto/tipo/cuenta, sin token. Ninguna copia compartida de conversaciones.
- Migración aditiva. Desplegar lectores tolerantes de campos, estados, origen, acción del agente, contratos de cola y capacidades antes de habilitar escritores. En una reversión mantener consumidores compatibles y pendientes. En traslados bloquear lecturas y escrituras de la organización, cercar el origen, mover ids, archivos, cursores, obligaciones y reservas, renovar linaje al restaurar y conciliar antes de emitir. Sin destino válido, fallar cerrado.

## Pasos ✓

Todas las filas quedan pendientes. Cada fila B y F se desarrolla contra el contrato publicado de su alcance. Nombres de archivos nuevos orientativos en `Domain/Helpdesk`, `Modules/Helpdesk` de Application, Infrastructure y Api, y `src/modules/helpdesk` del front. Aplicar [etapa en paralelo](../../guides/etapa-en-paralelo.md) sin copiar código de ArquitecturaBase.

| Orden | Back y modelo local | Front y modelo local | Prueba dirigida que debe fallar primero |
|---|---|---|---|
| K0 y K1 | Verificar prerrequisitos. Publicar DTO, errores es/en, permisos y ejemplos como `BusinessFormCatalogsController` y `PlatformFormSettingsController`. | Generar contratos, preparar fixtures y registro de rutas como Formularios. | Contrato, permisos y aislamiento de todas las rutas, incluidas versiones anteriores. |
| B1/F1 | `HelpdeskRequestService`, privacidad D1, períodos H3/D5, persistencia, contribuidor de módulo, admisión, Jira, despachador y acción de Inicio. Modelos `RoleActionSource`, `FormsFileUseContributor` y `BusinessFormCatalogsController`. | Lista, editor, detalles y adaptador como `RolesPage.tsx`, `assistantActions.ts` y `useFileUpload.ts`. | Dos hosts, mismo multipart, A y B con el mismo actor, Jira incierto, revocación y reingreso. |
| B2/F2 | `HelpdeskSyncService`, H1/H2, respuestas, agrupación D4, acuses H5, guardia SSE y origen del Centro como `FormsLiveNoticeGuard` y contrato N1–N12. | Panel, mensajes, avisos y preferencias con `useLiveNotices.ts`. | Comentario privado, edición, retirada, página incompleta, doble entrega y cambio durante lectura. |
| B3/F3 | Concesión, renovación y rangos H6 en núcleo, ajustes y purga con `StoredFileWriter` y `PlatformFormSettingsController`. | Grabador en shell, visor compartido y ajustes como `PlatformFormSettingsPage.tsx`. | Reutilización, corte, revocación entre rangos, dos purgas y respuesta pendiente. |
| B4/F4 | `HelpdeskSimilarReader` y adhesión como búsqueda de `FormCatalogReader` y bloqueo de Roles. | Candidatos, lectura y adhesión con los controles comunes de selección. | Prefijos, acentos, privacidad, nueva adhesión tras reingreso, dos adhesiones simultáneas y cierre concurrente. |
| B5/F5 | Puerto neutral de clasificación y adaptador del motor según `IAssistantDurableService`. | Indicador en la revisión de datos del alta. | Límite de tiempo, id inválido, doble señal, un cargo, un ticket. |
| B6/F6 | Confirmación, reapertura y proyección segura D2/H4 con `IQueuedMessageConsumer` y servicios transaccionales separados. | Aviso global, retorno y estados de confirmación y Sistema. | Dos resoluciones, transición ya aplicada, fallo global y tormenta acotada. |
| B7/F7 | Entrada D3/H7 por Plataforma. Puerto neutral con implementación apagada y adaptadores en WhatsApp y Asistente. Revisar `PlatformWhatsAppInboundWriter` y `IWhatsAppAssistantTurnService`. | Caso de agente, simulación y enlace al panel. | Foto sola, propuesta mixta, botón antiguo, operador, vencimiento, membresía revocada y reentrega. |

El [plan ejecutable](plan.md) contiene las instrucciones de cada carril, los criterios de aceptación y el cierre.

### Entrega y recuperación

1. **Jira.** Validar gateway, proyecto, tipos, cuenta técnica y permisos mínimos, transición disponible y rotación. Sin loggers HTTP ni reintentos transparentes. Separar reserva, efecto sin transacción y confirmación del dueño vigente. Persistir id externo y clave apenas se conocen. En recuperación, exigir proyecto, etiquetas de organización y pedido, identidad de origen y vínculo local compatibles. Doble coincidencia, cambio de proyecto o evidencia contradictoria pasan a revisión sin enviar datos.
2. **Resultado incierto.** Respetar espera, `Retry-After` y retroceso creciente con dispersión. Una búsqueda vacía aislada no demuestra ausencia. Conciliar por efecto, verificar autor y marca estructurada de comentario, archivo por nombre determinista y evidencia de tamaño, transición por estado y episodio. Ante 413 o respuesta perdida verificar si quedó el adjunto. Separar transitorio, rechazo definitivo e incierto. Fallos persistentes visibles y recuperables con diagnóstico y reanudación auditada. Sin repetir efectos confirmados.
3. **Sincronización.** H1 y H2 distinguen pérdida de acceso, eliminación y novedades tardías. Agrupar entradas y consultas manuales. Recuperar historial y comentarios públicos por ticket, con cursor y solapamiento. No avanzar sobre huecos ni borrar por una página parcial. Señalar por SSE los cambios autorizados. Sin sondeo del front.
4. **Transporte.** [0080](../../decisions/0080-turno-por-organizacion-en-las-colas.md) y [0083](../../decisions/0083-transporte-rabbitmq.md). `IMessageQueue`, un productor por familia según E10, lecturas compatibles y salida reversible. Turnos `PerOrganizationTurn` por organización y carril, lotes y tiempo acotados, concurrencia local y global, presupuesto compartido de Jira. Separar video lento de respuestas. No ocupar `work` ni retener conexión de negocio durante HTTP. Señal transaccional, escucha antes del drenaje, reanudación al arrancar, reconectar y reactivar. Confirmar consumo solo tras resultado durable o continuación recuperable. Cola de fallidos, conciliación explícita y métricas sin contenido. Hangfire para limpieza por calendario.
5. **Archivos.** Contribuir usos a `IFileUseContributor`. Inicializar carga privada de una clave sin listado ni lectura. Bloques de 4 MiB con progreso, tres intentos por paso transitorio, cierre condicional y renovación previa al vencimiento. Validar versión inmutable, firma, tamaño y hash antes de registrar con el núcleo. Controlar CORS, CSP, cuota de bytes temporales, limpieza de huérfanos y streaming. `IStoredFileService` y `StoredFileResults` con doble autorización, rangos, `nosniff` y sin caché. Copia independiente del chat. Retención y borrado liberan vínculos por el núcleo.
6. **Sistema.** Captura acotada sin bloquear el registro, contadores de descartes, categoría y ruta parametrizada. Nunca cuerpo, excepción completa o credenciales. Incluir RabbitMQ en exclusiones. Identificar ámbito técnico confiable al capturar y revalidarlo al consumir. Una huella por ámbito, contador concurrente, control por día UTC y protección global. Consultar estado ante recurrencia. Una reapertura automática por resolución. Alertas de infraestructura independientes.
7. **IA y chat.** Clasificar mediante operación durable con clave estable, cupo antes de usar el modelo, financiación efectiva y señal de finalización o vencimiento. Recortar descripción antes que opciones, cancelar resultados tardíos y validar solo contra la instantánea. Sin IA, seguir el despacho. En el número de Plataforma, entrar explícitamente a Soporte y verificar identidad. Sin organización elegible, no crear. Con varias, pedir elección. Mostrar siempre organización y privacidad al confirmar. Sellarlas con propuesta, cuenta, número, conversación, versión y fotos. Revalidar al confirmar, deduplicar antes de cobrar o copiar y conservar marca al borrar. No inferir organización por texto. Sin sesión autorizada, orientar sin enumerar membresías. Validar el vínculo central y transferir una intención mínima al destino operativo con acuse durable. Correlacionar la respuesta sin copiar el chat central. La organización decide el acceso con su propia autorización vigente. Mantener el orden con Formularios y aislar la espera de Jira.

### Origen del Centro de avisos

| Ficha N1, N2 y N8 | Soporte desde S2 |
|---|---|
| Autoridad, episodio y salida | Confirmar `support.reply.published@1` o cambio de estado con id de pedido, episodio, id externo y revisión. Solo comentarios publicados. Edición o retiro invalida contenido y pasos cancelables. Reabrir inicia otro episodio. |
| Destinatarios y campos | Autor y seguidores con período vigente según preferencias. En privados solo el autor vigente. Revalidar al proyectar, enviar y abrir. Solo referencia opaca, tipo y estado. |
| Acciones y condiciones | Abrir con acceso correcto. Responder o confirmar vuelve al servicio de Soporte. Preferencias y políticas del Centro. Bandeja independiente de `automations`. No reutilizar una aceptación comercial. |
| Entrega y plantillas | WhatsApp por respuesta pública nueva, resolución y reapertura. Agrupar cambios del episodio por destinatario y canal sin perder identidad por hecho. Ediciones y cambios menores solo en la app. Número de Plataforma por puerto autorizado, sin transacción cruzada. Incorporar `soporte_novedad` es/en al [inventario](../../operations/whatsapp-plantillas.md) en S2, registrar y aprobar antes de enviar. Recalcular ventana al despachar. Sin plantilla, autorización o canal, mantener bandeja y motivo. Conciliar recibos y envíos inciertos. |
| Consulta y retiro | Proyección por lote y métricas agregadas autorizadas. Al apagar, ocultar el origen, suspender salidas y preservar obligaciones inciertas. Reanudar solo las vigentes. |

## Acciones del asistente ✓

| Base comprobada | Pendiente de Soporte |
|---|---|
| `RoleActionSource` y adaptador de Roles | Preparar alta, adhesión, respuesta, confirmación y borrado. Excluir ajustes de Plataforma por prueba reciente (0068). Solo lectura al preparar. Confirmación humana y envío por la ruta real con versión y clave. No aceptar permisos ni archivos inventados por el modelo. |
| `RoleReadSource`, `FormCatalogDatasetSource` | Lectura autorizada sin marcar leído. Dataset `READ ONLY` con RLS, conteos por estado, tipo, origen y fecha, sin contenido ni identidad. Filtrar antes de agregar y exportar. |
| `McpCapabilityCatalog` y `IMcpActionWriter` | Aplicar [H8 por operación](spec-parte-matriz-y-auditoria.md#matriz-por-operación). Exigir credencial vigente, `integrationCall`, permisos, auditoría e idempotencia por credencial. |
| Fichas de Asistente, reportes, MCP y WhatsApp | Actualizar junto al contrato vivo de Soporte, ejemplos, manual, privacidad, despliegue y retiro. Calificar capacidades antes de ofrecerlas. |

## Qué verificar al arrancar ✓

Verificar perfil de auditoría, licencias, descubrimiento H9, ubicación E10-H, transporte y reversión, módulos, archivos, motor IA, canal, etapas N0–N12, períodos, plantillas y tableros. Comprobar webhook y permisos de historial en SOP. Registrar diferencias antes de K1.

## Requisitos previos

El período de membresía y Diseño. De [Almacenamiento](../almacenamiento/10-almacenamiento-hibrido/plan.md), [mensajería](../trabajos-de-fondo/10-mensajeria/plan.md), [Módulos y suscripciones](../modulos-y-suscripciones/spec.md) y el [Centro N0–N12](../notificaciones/plan-maestro.md) usa lo que ya esté entregado, sin esperar el resto. Deja a las áreas siguientes un ejemplo de extensión del Centro y entrega privada al proveedor.

## Fuera de esta etapa

Atención B2C, Jira por cliente, formularios de biblioteca, automatizaciones de desarrollo, dejar de seguir, adjuntar en respuestas o adhesiones, múltiples videos, grabar audio, video o parecidos en chat y borrado remoto.

## Cambios al contrato

K1 debe incluir H1–H8 y aplicar D5-A. H9 comprueba el alcance antes del contrato.

## Aceptación de D1 a D5

- **D1.** Crear privados en app, Inicio y chat. Un compañero recibe 404 por id y archivo, sin rastros en búsqueda, avisos ni reportes. Lectura total permite abrir, nunca adherirse a un privado.
- **D2.** Misma falla en A, B y Plataforma. Verificar tres ámbitos independientes y ausencia de diagnóstico en respuestas empresariales.
- **D3.** Probar cero, una y varias membresías, identidad sin verificar y revocación antes de confirmar. Rechazar botones viejos sin redirigir el pedido.
- **D4.** Respuesta pública y resolución juntas producen un aviso agrupado. Reapertura inicia otro episodio. Reentrega, edición, nota interna, acuse y llegada de clave no generan otro WhatsApp. Probar baja de seguidor por pérdida de acceso y preferencias desactivadas.
- **D5.** [Reingreso y suspensión](spec-parte-contratos-y-pruebas.md#d5-historial-al-volver-a-la-organización). Verificar «Míos», privados, permisos y avisos tras cada transición.

## Cómo se cierra ✓

**Código listo.** Test dirigido y build por tarea. Revisión conjunta de datos, permisos, efectos, aislamiento y volumen. Suites completas una vez, contrato sin 501, ficha con Carpetas y Lo verifica, manual con capturas, guía de retiro y operación. Transferir esta verificación al backlog al retirar el plan.

**Verificada.** En copia del corte, contrato y E2E con tres personas, dos organizaciones y una cuenta común. Ejecutar la [matriz de pruebas](traspaso.md#adaptaciones-y-pruebas-para-cerrar-la-etapa), incluidos duplicados, revocación y cambio de acceso en vuelo. Recorrido S1–S7 a 1440 y 390, galería V3F y [consultas de la decisión 327](diseno-v3f.md#listas-compactas) también a 320 en cuatro marcas y ambos idiomas. Quitar el módulo una vez con base vacía. Verificar dos binarios, dos hosts, base compartida y exclusiva, traslado y vuelta, caída de Redis, broker y Jira, y restauración con efecto incierto.

Medir contra línea base con y sin módulo. Sin vínculos ni trabajo, cero sondeos de pendientes, consultas a Jira o refrescos periódicos propios durante más de dos intervalos de origen. Medir aparte la conciliación H2 con cerrados retenidos. Con actividad, medir llamadas, consultas, planes SQL, conexiones, memoria, CPU, cola y p95 por organización. Inyectar 1.000 entregas repetidas y una organización ruidosa entre cientos. Comprobar progreso de las demás, memoria acotada y un efecto por identidad.

Con visto bueno y máquina libre, repetir contra Jira, Azure, IA y Meta de desarrollo. Incluir dos cuentas reales, grabación y reproducción en dispositivo compatible, fallo controlado con reapertura, ventana de WhatsApp vencida y permisos mínimos. No acreditar estos casos con simulaciones.
