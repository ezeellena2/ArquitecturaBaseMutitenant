# Soporte · Contratos y pruebas de los nueve hallazgos

**Estado:** pendiente · Parte de la [especificación de Soporte](spec.md), con las mismas dependencias y cierre. Diseño aprobado. El [plan](plan.md) asigna las pruebas a tareas pendientes. H1–H9 son controles de S1–S7, no etapas adicionales. La [revisión](revision.md#contraste-de-los-nueve-hallazgos) identifica el código que motiva cada cambio.

## Controles previos a K1

### H1 · Inaccesibilidad y eliminación en Jira · B2/F2, B3/F3 y B6/F6

Separar en lista y detalle el estado de negocio de la disponibilidad del vínculo externo. K1 agrega `jiraAccess` con valores `available` y `unverified`, junto con las acciones permitidas por el servidor. Un 404 remoto no cambia por sí solo el estado del ticket, la fecha de cierre ni la posibilidad de purga. El 404 de la API local por falta de visibilidad mantiene su significado.

| Evidencia | Resultado durable | Qué ve la persona |
|---|---|---|
| 404 puntual, pérdida de permisos o vínculo contradictorio | Marcar acceso sin verificar, conservar la copia y pendientes. Suspender despacho, transiciones, borrado y purga de ese caso. Una caída transitoria sigue el reintento normal. | Último estado conocido y aviso de verificación pendiente. Sin acciones que necesiten Jira ni borrado. |
| Vuelve el acceso | Contrastar sitio, proyecto, id externo estable, organización y pedido. Recuperar historial y conciliar cada efecto de resultado desconocido antes de reanudar los faltantes en orden. | Desaparece el aviso al validar. No nace otro pedido. |
| Eliminación acreditada | Exigir evento de eliminación autenticado y vinculado al id correcto o confirmación documentada del proveedor verificada por Plataforma. Cerrar pendientes con resultado explícito y resolver los inciertos antes de habilitar retención. | `deleted`, sin nuevas respuestas. La limpieza local respeta las obligaciones abiertas. |

El consumidor de Soporte revalida por señal o reintento identificado. Si persiste la duda, el operador autorizado de Plataforma concilia con motivo, evidencia, versión y auditoría. Usar el procedimiento operativo de E10, sin inventar una facultad de administrador de organización. Registrar `SecurityEvent` antes de entrar al ámbito. Ni el paso del tiempo ni varios 404 equivalen a prueba de borrado.

**Prueba.** Con dos hosts y una respuesta ya aceptada en Jira cuyo acuse se perdió, simular 404, vencer retención y recuperar permisos. Sigue la misma fila, el comentario aparece una vez y sale solo lo faltante. Repetir con un caso Sistema, eliminación confirmada y reasignación de clave. El proceso de limpieza debe volver a comprobar el estado bajo bloqueo.

### H2 · Novedades después del cierre · B2/F2 y B6/F6

La ventana de confirmación determina si se puede contestar «¿Se arregló?». La recepción de cambios de Jira dura mientras exista el vínculo local, incluso para una mejora cerrada, un problema confirmado o uno con plazo vencido.

1. **Entrada.** Preparar en el despliegue del proveedor un [webhook administrativo firmado de Jira Cloud](https://developer.atlassian.com/cloud/jira/platform/webhooks/) para cambios de incidencia y comentarios de SOP. Acotar en origen al despliegue mediante etiqueta técnica adicional. Si el filtro no separa instalaciones para algún evento, exigir una señal mínima del proveedor antes de habilitarlo. Validar en K0 permisos de administración, alcance efectivo y eventos disponibles. No ampliar el token de servicio ni registrar un webhook por organización. Probar qué datos entrega el sitio compartido y descartar en el borde cualquier contenido interno o de otra instalación.
2. **Contrato técnico.** `POST /webhooks/helpdesk/jira` como `WhatsAppWebhookController`, con `[InstalledModuleRoute]`, fuera de sesiones Business. Limitar bytes y declarar `RateLimitProfile.Ip` explícitamente al estar fuera de `/api`. Probar 429 entre réplicas antes de acceder al proveedor. Verificar firma sobre bytes originales antes de interpretar. Sin logs del cuerpo, títulos, notas ni datos personales. Firma inválida, 401. Cuerpo inválido, 400. Exceso de tamaño o tasa, 413 o 429. Aceptar con 204 solo tras admisión durable, deduplicación o descarte definitivo de evento ajeno. Si falla la persistencia devolver 503. El remitente nunca elige organización.
3. **Destino.** Índice técnico de Plataforma por sitio, proyecto e id inmutable con referencia opaca al vínculo y generación. Alimentarlo desde el outbox del alta, conservando la autoridad del pedido en su base operativa. Si la señal llega antes del vínculo, la confirmación del alta agenda lectura de recuperación. En traslado, diferir hasta resolver titular vigente. Revalidar el vínculo bajo RLS antes de leer comentarios, publicar o enviar. No transmitir el payload a las colas.
4. **Reconstrucción.** La señal despierta un turno acotado. Leer el [historial paginado de Jira](https://developer.atlassian.com/cloud/jira/platform/rest/v3/api-group-issues/#api-rest-api-3-issue-issueidorkey-changelog-get) y los comentarios completos. Resolver categorías de los estados del historial, con sus ids y fechas. Procesar en orden y deduplicar cada transición por id de cambio y cada publicación por comentario y revisión. Una edición de un comentario ya público no cuenta como publicación nueva. La primera incorporación de `#cliente` sí lo publica. Conservar huecos recuperables si falta una página o no se puede resolver una categoría. Una foto del estado final no reconstruye un cierre y una reapertura intermedios.
5. **Recuperación sin tráfico humano.** Conservar cursor con solapamiento y registro de fallos por ticket. Al arrancar, reactivar, recuperar permisos o detectar una interrupción, conciliar desde el último corte completo. Para una señal perdida sin indicio, incorporar a la pasada diaria de retención una conciliación incremental por despliegue, solo con vínculos conservados, antes de purgar. Consultar cambios por páginas y campos mínimos, con filtro del despliegue, sin recorrer organizaciones vacías. Repartir por turnos solo el trabajo comprobado. No buscar pendientes de la cola por reloj. Sin vínculos, cero llamadas a Jira. Medir aparte esta recuperación y comprobar el costo con cientos de organizaciones.
6. **Avisos.** Agrupar hechos aún pendientes del mismo caso, episodio, destinatario, período y canal. Cerrar el grupo al despachar y conservar qué hechos cubrió. Una respuesta posterior tiene su propia identidad aunque pertenezca al mismo episodio. Reabrir inicia otro episodio. Una edición, retirada o nota interna no genera un WhatsApp. Aplicar D4 y preferencias vigentes antes de salir. Un hecho ya entregado no se vuelve a enviar al recuperar.

**Prueba.** Sin abrir la app ni tener otros tickets abiertos, provocar respuesta tardía, resolución y reapertura entre lecturas. Repetir con webhook duplicado, desordenado y ausente, permiso perdido y traslado. Verificar ambos cambios, una entrega por grupo, otra ante una respuesta posterior y cero divulgación de notas internas. Probar también la recuperación previa a la purga. Un webhook perdido puede demorar el aviso hasta la conciliación. No prometer entrega inmediata ni reconstruir contenido retirado que el proveedor ya no devuelve.

### H3 · Período de membresía · S1–S7

Consumir el período de membresía antes de K1. Notificaciones lo entrega aparte, antes que la bandeja de [N1](../notificaciones/etapas/n01-bandeja/spec.md). Resolver `MembershipPeriodId` y generación en servidor. Incluirlos en destinatarios, entregas, preferencias, autoría, seguimiento, acuses, propuestas, autorizaciones de subida y reproducción, enlaces, cursores privados y estado del front. No usar la fecha de ingreso ni pedir el período en el formulario. Mantener estable la identidad de los efectos externos ya realizados. Un reingreso no habilita duplicarlos.

Distinguir suspensión temporal, que impide operar mientras dura, de fin de pertenencia, que cierra el período. Revalidar antes de aceptar, ejecutar, mostrar y enviar. Cerrar entregas cancelables, conservar los resultados inciertos para conciliación y descartar respuestas de la sesión anterior. Las referencias viejas no se reasignan por teléfono, correo, usuario ni miembro.

**Prueba.** Quitar y reinvitar a la misma cuenta en la misma organización con una propuesta, una carga y un aviso diferidos. No reactivar botones, permisos temporales, destinatarios, preferencias ni acuses anteriores, aun con el mismo rol. Probar también suspensión y vuelta sin reemplazar el período. Aplicar también las pruebas de [D5](#d5-historial-al-volver-a-la-organización).

### H4 · Proyección de Sistema · B6/F6 y H8

Generar en el ámbito de la organización solo referencia opaca, fecha, estado y resumen seguro de D2. Reservar a Plataforma cualquier diagnóstico técnico, traza, categoría, ruta y tipo de excepción. Mantener separadas las claves técnicas de agrupación. Construir la búsqueda y la ordenación desde los campos visibles antes de filtrar, paginar, calcular totales, agrupar, emitir SSE o exportar. No alimentar el título, la descripción ni el índice empresarial con diagnóstico. Aplicar el mismo criterio a comentarios de recurrencia, archivos y avisos.

**Prueba.** Sembrar una palabra única solo en el diagnóstico. Como lector total, comparar búsqueda, orden, conteos, filtros, sugerencias, exportaciones, IA, reportes y MCP con el mismo escenario sin esa palabra. Ningún resultado, diferencia de totales ni error debe permitir inferirla. La inspección técnica de Plataforma exige su propio permiso.

## Controles del contrato y la verificación

### H5 · Acuse de novedades · B2/F2

La cabecera identifica el corte de lectura y el último acuse del participante. Cada página de mensajes lleva el mismo corte y un cursor vinculado a caso, período y lector. Entregar una referencia opaca de acuse solo hasta la última revisión consecutiva cubierta por cabecera y novedades entregadas. Incluir ediciones de mensajes antiguos, aunque queden fuera de la primera página. Un cambio solo de estado puede acreditarse con la cabecera. No exigir recorrer el historial ya leído.

El panel solo manda `PUT requests/{id}/seen` con `seenRevision` y `receipt` después de mostrar el tramo correspondiente. No adelantar la marca si falla la carga o hay un hueco. Validar la referencia y avanzar bajo bloqueo hasta el máximo acreditado. Un acuse anterior válido es inocuo (204), uno futuro o incoherente da 409 y una referencia ajena da 404. Una revisión posterior queda pendiente. Actualizar la lista tras confirmar el acuse. Leer la campana, hacer una precarga o pedir un reporte no marca el caso.

**Prueba.** Fallar la segunda página, editar un mensaje antiguo, recibir una novedad entre consultas y cruzar dos pestañas con respuestas invertidas. Intentar adelantar la revisión y reutilizar el acuse desde otra cuenta. Conservar todo lo aún no mostrado.

### H6 · Video · B3/F3

Para KAN-813 comprobar consentimiento antes de grabar. Abrir el pedido o tener un permiso previo de cámara no inicia captura. Exigir la acción explícita del solicitante informado y la autorización del navegador. Cancelar o denegar deja cero pistas activas y ningún archivo enviado. Mantener la alternativa de adjuntar un archivo y la previsualización con descarte.

- **Repetir.** `POST videos` identifica una concesión por clave HTTP, objeto, actor, acceso, período y sesión. El 200 discrimina `granted` (id, clave, URL y vencimiento) de `verified` (referencia verificada sin URL). Repetir dentro del plazo devuelve permiso equivalente sobre el mismo objeto y vencimiento sin descontar otro cupo. No persistir la URL firmada. Vencida, 409 y opción de renovar.
- **Renovar.** Mismo endpoint con clave nueva y `previousGrantId`. Revalidar autorización, confirmar primero si el cierre anterior se aplicó y serializar la sustitución. Si ya existe un objeto íntegro, devolver 200 con referencia ya verificada y sin URL de carga. En caso contrario emitir una concesión nueva, contarla una vez, inhabilitar el vínculo de la anterior y reiniciar bloques sobre una clave de objeto distinta. Al vencer durante la carga, seguir esta misma secuencia. Un 409/412 del almacenamiento exige cotejar versión, tamaño e integridad. Nunca heredar bloques de otra clave. La limpieza de abandonos corresponde al núcleo.
- **Reproducir.** Mantener la doble autorización y cabeceras del núcleo. Si el flujo no permite posicionarse, extender el puerto común para lectura parcial nativa del objeto inmutable. Responder 206 con rango y longitud exactos o 416 para rango inválido. No cargar primero el archivo completo en memoria o disco. Probar con un doble no posicionable que cuente bytes y posteriormente con el proveedor de desarrollo autorizado.

**Prueba.** Cortar después de subir y antes de recibir confirmación. Repetir, renovar dos veces en paralelo, vencer a mitad de bloque y retirar acceso entre rangos. Comprobar un solo vínculo final, cuota por concesión efectiva, limpieza de huérfanos y rechazo del permiso anterior aunque se vuelva a la misma organización.

### H7 · Entrada de Plataforma · B1/F1 y B7/F7

Aplicar [0038](../../decisions/0038-whatsapp-de-atencion.md) y [0049](../../decisions/0049-precisiones-whatsapp-y-asistente.md). Con «Atiende consultas» apagado conservar el bot de ingreso. Con consultas activas y chat tomado, respetar al operador. Solo con atención automática, Soporte disponible y elección explícita, iniciar D3. Revalidar el dueño del turno al confirmar. Un mensaje entrante tiene una única resolución por número e id de mensaje, también frente a botones viejos de Formularios. La opción de consultas no gobierna los avisos salientes de D4.

**Prueba.** Sin conexión configurada o módulo apagado, ocultar Soporte y conservar ingreso y demás canales. Con configuración parcial, fallar validación del arranque. Con Jira temporalmente caído y configuración válida, aceptar localmente y recuperar sin duplicados. Apagar en una organización durante una propuesta, tomar el chat con un operador y probar el mismo mensaje en dos copias. No aceptar una propuesta vieja al reactivar.

### H8 · Matriz de acceso para K1

La [matriz detallada por operación](spec-parte-matriz-y-auditoria.md) asigna el control y su prueba a cada método de la [tabla HTTP](spec.md). La propuesta siempre termina en confirmación humana. Aplicar a la credencial solo sus permisos vigentes, independientemente de quien la creó.

| Ruta o capacidad | Sesión humana | Asistente y reportes | MCP |
|---|---|---|---|
| GET limits | Empresa habilitada | Datos para preparar | Sin herramienta técnica de UI |
| GET requests, detalle y messages | Visibilidad del caso | Lectura autorizada sin acuse | Lectura de organización solo con permiso propio y proyección autorizada. Sin «Míos» ni identidad prestada |
| GET similar | Solo compartidos admitidos | Consulta para preparar | Sin adhesión ni sugerencias personales |
| POST requests, joins, replies y confirmation | Autor o participante según acción | Preparar la acción aplicable | Excluir escrituras que exigen identidad humana. No crear como el titular de la credencial |
| DELETE requests/{id} | Autor o permiso de borrado | Proponer y confirmar | Inventariar borrado de ajenos por permiso propio según 0074. Nunca por autoría prestada |
| PUT seen y POST refresh | Lector humano | Sin efectos al consultar | Excluir acuses y controles de UI |
| POST videos, playback y GET captures | Permiso temporal o lectura del vínculo | Sin permisos temporales del usuario | Sin sesión de reproducción delegada |
| GET/PUT settings | Plataforma, `Settings.Manage` y segundo factor reciente en PUT | Formulario humano. `RecentPlatformProof` excluye la escritura de las acciones de 0068 | Fuera de Business |
| Webhook y propuesta del chat | Integración autenticada o identidad del canal | Propuesta de chat según D3 | Sin exposición como operaciones de credencial |
| Dataset de Soporte | Alcance del lector | Agregados autorizados en solo lectura | Aplicar identidad propia, D1 y D2 antes de agregar |

K1 registra ruta exacta, permisos, actor, idempotencia y cada writer habilitado o motivo de exclusión. Pasar `AssistantActionDeclarationTests`, `CapabilityCoverageTests` y `McpDocumentationTests`. Probar descubrimiento, invocación por nombre sin descubrimiento, revocación y exportación con credenciales de distinto alcance. Una credencial sin lectura total no hereda privados ni siquiera si su creador es el autor.

### H9 · Descubrimiento del plan · K0

En K0 verificar que la clave `soporte` identifica un [plan](plan.md), una [spec](spec.md) con sus dos partes y siete recorridos funcionales S1–S7. El registro común parte de S1 tras el período de membresía. Comprobar por separado el descubrimiento documental y la cobertura visual. El filtro de tableros de `alinear-etapas` limitado a FRM y WA deja fuera Soporte. Si persiste al arrancar, el responsable de K0 debe extender el detector común y probarlo antes de acreditar K0.

**Inventario visual.** En el front cotejar los IDs y revisiones de cada `docs/design/estudio/<carpeta>/canvas.json` con los tableros y los archivos de `docs/design/recorridos/`. La etiqueta histórica de los manifiestos `soporte.md · S…` corresponde a `docs/plans/soporte/spec.md`. Resolver por clave y fase. Verificar cada pareja de escritorio y teléfono con el prefijo `M-` para celular.

- **V3F-Soporte.** [18 parejas vigentes](diseno-v3f.md) y 288 variantes principales en cuatro marcas y dos idiomas. Por dispositivo, `v3f` recorre 279 situaciones y `v3f-avisos` cubre 39 cruces con el Centro. Cada guía `v3f-origen` compara 36 pasos, también en su versión `-en`.
- **Comunicacion-Compacta.** En `comunicacion-compacta` comprobar los siguientes pasos por dispositivo. La [decisión 327](diseno-v3f.md#listas-compactas) rige la consulta y las [acciones representadas](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4c956f06a55c5698906de04e5be65c94d8930a39/docs/design/estudio/Comunicacion-Compacta/README.md?plain=1#L86-L88). Conservar menú, panel, permisos y estados de V3F. Comprobar también el paso con acciones ocultas.
- **SO-Pedidos.** Los 36 tableros originales del 16/12, sus 288 variantes y 28 guías `soporte-s01` a `soporte-s07` (144 pasos en total) sirven para comparar el alcance original. Contarlos aparte. Su presencia nunca acredita V3F ni LC3.

| Fase y pantalla | Lista y pasos LC3 | Resultado esperado |
|---|---|---|
| S1 · 01 | `LC3-V3F-Pedidos` · 111–114 | Abrir conversación o configurar avisos. Mantener selección, filtros y período vigente. |
| S2 · 05 | `LC3-V3F-Avisos` · 115–118 | Abrir pedido o configurar avisos. Revalidar acceso y distinguir una novedad posterior a la entrega agrupada. |
| S4 · 11 | `LC3-V3F-Similares` · 119–122 | Abrir solo pedidos humanos compartidos, abiertos y recibidos de la organización. Preservar el borrador. |

**Prueba prevista.** En una copia válida comprobar el inventario completo. Omitir por separado una referencia, cada parte, un tablero V3F, un par LC3, una marca, un idioma y un recorrido. Exigir fallo con ruta exacta incluso si todos los originales siguen presentes. Probar cero resultados y colisión de claves. Restaurar la copia y exigir detección positiva por familia. Hasta entonces comprobar manualmente la cobertura. Un informe vacío no la acredita.

## D5 Historial al volver a la organización

**Opción A aprobada el 16/12/2026.** [Registro de decisiones](../formularios/hoja-de-ruta.md#decisiones-de-soporte-d1-a-d5). Si quitan a una persona y la reincorporan a la misma organización, los pedidos de su período anterior permanecen en la organización según la retención vigente. El nuevo período empieza sin recuperar esos pedidos en «Míos».

- **Autoría y seguimiento.** Conservar el autor histórico. Resolver pertenencia a «Míos», novedades, respuestas, confirmaciones y borrado propio por organización, actor y período activo de N1. Aplicar el filtro antes de unir propios y seguidos, contar u ordenar. La misma cuenta, incluso con el mismo rol, no recupera facultades por su participación anterior.
- **Acceso actual.** Aplicar D1. Puede abrir un compartido abierto como compañero y adherirse de nuevo si cumple las reglas actuales. Esa adhesión pertenece al período nuevo. Solo una lectura total vigente permite abrir un privado anterior. No confiere facultades de autor. El borrado de ajenos requiere su propio permiso y las condiciones del caso.
- **Canales.** Revalidar el período en detalle, archivos, permisos temporales, avisos, acuses, propuestas, Inicio, WhatsApp, reportes y exportaciones. No heredar preferencias, enlaces de entrega, botones, borradores ni resultados en caché. Invalidar el acceso al contenido anterior sin duplicar efectos externos ya confirmados. Las obligaciones de otros participantes vigentes continúan.
- **Suspensión temporal.** Impedir el acceso mientras dure. Al reactivar, conservar el mismo período y los vínculos aún vigentes, sujetos a permisos y retención. Revalidar la sesión y toda concesión temporal.

### Pruebas de aceptación de D5-A

| Prueba prevista | Resultado esperado |
|---|---|
| B1/F1 y B4/F4 · Crear un privado, uno compartido y seguir otro. Quitar y reinvitar a la misma cuenta con permiso básico. | «Míos» sin filas anteriores ni conteos heredados. Privado y sus archivos devuelven 404. El compartido abierto solo permite acciones de compañero. La adhesión nueva incorpora únicamente ese caso. |
| B1/F1 y B6/F6 · Otorgar lectura total después del reingreso y luego retirarla. | El histórico retenido se ve en «De todos» mientras rige el permiso. Nunca se ofrece confirmar ni borrar como antiguo autor. Al revocar, el privado deja de ser visible también por enlace. |
| B2/F2, B3/F3 y B7/F7 · Reentregar aviso, acuse, permiso de video y botón del período cerrado en otra réplica. | Ninguna entrega, lectura o alta nueva por esas referencias. Se conservan el caso, su vínculo Jira y los derechos de los demás participantes. |
| B1/F1 y B2/F2 · Suspender y reactivar sin quitar a la persona. | Durante la suspensión no accede. Al volver, mantiene los propios y seguidos aún autorizados del mismo período. |

## Pruebas cruzadas de las siete fases

K1 prepara los escenarios con reloj controlado, dos réplicas y proveedores simulados. Cada tarea indicada completa su parte y conserva la prueba en la suite del área. Son condiciones de aceptación de las decisiones vigentes.

### X1 · Repetición de una operación privada · B1, B2 y B6

En `HelpdeskIdempotencyTests` perder la respuesta del 202, dar de baja y reinvitar con el mismo rol. Repetir desde otra réplica el multipart y la clave originales. `IdempotencyStore.FindAsync` puede encontrar la misma combinación de organización, cuenta y clave. Comprobar período, recurso y permiso **antes** de entregar la respuesta reciente y al resolver `DurableReference`. El privado invisible da 404 sin título, id ni vínculo. La clave ya consumida impide otra alta, cargo, reserva o envío a Jira. Repetir con respuesta al pedido y con borrado local. Control positivo con suspensión y reactivación del mismo período, sin acceso durante la suspensión y un único resultado autorizado al volver.

### X2 · Retirada y hueco simultáneos · B2 y B6

En `HelpdeskPublicationTests` acreditar la retirada de `#cliente` en la primera página, fallar la siguiente con un aviso pendiente y repetir en orden inverso. Invalidar de inmediato la publicación retirada, sus acuses y salidas cancelables, también en detalle, Asistente, MCP, reportes y exportación. Una ausencia en una página parcial jamás acredita retirada. Conservar el hueco, reanudar desde el último corte completo y comprobar que no se duplica el aviso ni se pierde la respuesta siguiente.

### X3 · Autoridad sobre cada entrega · B2, B4 y B7

En `HelpdeskDeliveryTests` evaluar en orden participación vigente y acceso al pedido por Soporte, seguimiento o silencio del objeto por N8 y autorización del canal por N11 para organización, período, emisor de Plataforma y finalidad. Una restricción vigente impide la salida correspondiente. Seguir nunca abre privados. N1 configura el resumen. Mantener la bandeja según su política, independiente de la automatización comercial. En K0 contrastar el selector con el [contrato por canal de N8](../notificaciones/etapas/n08-secuencias/spec.md#seguimiento-por-canal). En K1 probar lectura, silencio hasta el vencimiento y restablecimiento del canal sin alterar otra elección del objeto. Incluir dos versiones concurrentes y un cliente anterior sin canal. Contrastar las variantes de [V3F](diseno-v3f.md#cruces-con-notificaciones) sin atribuir a la maqueta persistencia real.

Con la misma cuenta en A y B y un grupo D4 ya en cola, desactivar WhatsApp solo en A. Al despachar, conservar la bandeja autorizada, cancelar la salida A y entregar B una sola vez por el número de 305. Repetir con silencio, vencimiento, baja y nuevo período.

### X4 · Redis aislado en una sola API · K1, B1 y B2

En `HelpdeskIsolationTests` calentar ambas cachés, cortar Redis solo en una réplica y revocar `helpdesk.readall` desde la sana. Verificar que el privado ajeno desaparece también por enlace, descarga, SSE y herramientas. Fallar de forma cerrada cuando no se pueda verificar el acceso. Disputar el último cupo entre ambas y repetir al cambiar de primario en la topología multinodo. Una reserva local de `RedisExclusiveSlots` no concede autoridad. PostgreSQL conserva el tope y los efectos únicos.

### X5 · Pérdida del broker · K1 y B1–B7

En `HelpdeskRecoveryTests` perder el broker después de publicar y antes del acuse. Para cada familia del inventario K1 comprobar contrato, versión, dueño, generación de destino y clave del efecto con el procedimiento E10 y la lista admitida por `scripts/despliegue/recuperar-colas.sql`. Cubrir también versiones desconocidas y cambio de base. Recuperar pendientes desde la autoridad durable, saltar confirmados y separar inciertos para conciliar con el proveedor. Retener contradicciones para intervención auditada. Verificar un solo efecto externo por operación en Jira y WhatsApp, sin duplicar archivos ni cargos y sin buscar pendientes mediante sondeo SQL. Documentar diagnóstico, reanudación y reversión en la guía operativa.
