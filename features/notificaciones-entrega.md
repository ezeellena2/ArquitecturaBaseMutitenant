---
title: "Entrega, escala y recuperación"
sidebarTitle: "Entrega y recuperación"
icon: "truck"
description: "Cómo se avisa a mucha gente y qué pasa cuando algo falla."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/identidad/avisos) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Para investigar la aplicación actual, consultá [trabajos de fondo](/architecture/trabajos-de-fondo), [transporte RabbitMQ](/decisions/0083-transporte-rabbitmq), [Hangfire](/architecture/hangfire) y [limpieza y retención](/architecture/limpiezas-y-retencion). Lo que sigue es el diseño de la entrega para [N2 a N12](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/notificaciones/plan.md): no está programado. Con la base única de hoy no espera la etapa 10. Mudar organizaciones de una base a otra está frenado hasta que un cliente lo necesite: lo que habla de dos bases o de un traslado no se programa ni se prueba.

## Tres registros distintos

| Registro | Pregunta que resuelve | Qué sobrevive a un fallo |
|---|---|---|
| Hecho del origen | ¿Qué ocurrió y en qué episodio? | La transición confirmada y su identidad. Una transacción revertida no deja avisos. |
| Obligación de negocio | ¿A quién corresponde avisar, por qué y hasta cuándo? | Ocurrencia, revisión, alcance, destinatario, plazo, reserva, estado y motivo seguro. |
| Entrega técnica | ¿Quién aceptó transportar el encargo y cuál fue el resultado? | Identidad de efecto, referencia de aceptación, intento y resultado confirmado o incierto. |

La señal SSE solo invita a volver a leer. La confirmación del broker significa recepción técnica. La aceptación del proveedor, la entrega al dispositivo, la lectura, el acuse y la resolución del caso son hechos diferentes. Un canal puede desconocer varios de ellos.

## RabbitMQ y operaciones directas

Esta es la arquitectura prevista para el programa. La API guarda los eventos en PostgreSQL y publica sus referencias en RabbitMQ. El [plan de mensajería E10](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/trabajos-de-fondo/10-mensajeria/plan.md) describe las condiciones del despliegue. La [ADR 0083](/decisions/0083-transporte-rabbitmq) define el corte y la vuelta atrás. Antes de operar, comprobar el productor activo de la familia. Una instalación del broker o una prueba local no acreditan el traspaso.

| Operación | Qué confirma la respuesta | Qué queda a cargo de otro proceso |
|---|---|---|
| Consultar bandeja, buscar o ver diagnóstico | Lectura directa y autorizada en el acceso actual. | Una señal SSE posterior al commit invita a releer. Al reconectar se recupera el estado persistido. |
| Marcar leído, guardar preferencias, regla o borrador | El servicio valida permisos y versión y confirma el cambio local. | Si genera trabajo, lo registra en la misma transacción. Guardar un borrador no habilita entregas. |
| Recibir un hecho de Formularios, otro módulo o una integración | El origen confirma el hecho y registra el trabajo durable en su outbox local. Si revierte, no se avisa. | Un consumidor autorizado evalúa la regla y expande el alcance por páginas con progreso recuperable. |
| Programar o escalar | Se conserva la revisión, el episodio, el calendario y la condición de salida. | Hangfire conserva los trabajos de calendario. Al vencer, el transporte activo distribuye el trabajo. La entrega diferida técnica no reinterpreta una recurrencia civil. |
| Avisar por campana, correo u otros canales | Se puede informar que el pedido quedó admitido. | El núcleo registra la entrada local que corresponda. Cada adaptador externo informa su propio resultado. La petición original no queda esperando al proveedor. |
| Recibir un comprobante o resolver una duda | Se vincula la evidencia autenticada al intento existente. | La conciliación actualiza el estado una vez y conserva conflictos. Consultar un intento no autoriza volver a enviarlo. |

Application resuelve destinatarios, permisos, propósito y estrategia. El productor escribe referencias opacas y una versión de contrato conocida. El consumidor recupera los datos mínimos dentro del ámbito autorizado. Nunca usar una clave de enrutamiento para otorgar acceso, incluir credenciales o direcciones en el nombre de cola ni conceder publicación directa al Asistente, MCP o conectores. Se aplican los mismos [contratos de integración](/features/notificaciones-integracion) cualquiera sea el origen.

Infrastructure adapta el transporte. Para una familia transferida, la señal transaccional despierta al publicador del outbox. Este espera confirmación de RabbitMQ y comprueba la ruta. El consumidor da acuse solo cuando tiene conclusión durable o continuación recuperable. Una caída entre ambos puntos admite reentrega. Separar concurrencia y capacidad por familia y canal según carga, con turnos por organización. La distribución entre réplicas no requiere una cola por cliente. El [corte de transporte](#transporte-y-traslado) conserva la identidad del efecto y un único productor activo.

## Una regla con varios destinos (N2–N12)

**Qué se autoriza.** La revisión fija emisor y ámbito, finalidad, definición del público y su corte cuando corresponda, condiciones de pertenencia, canales, contenido por variante, orden, tiempos, salida, presupuesto y aprobadores. Plataforma determina mínimos por riesgo. La organización puede endurecerlos. El Asistente y las integraciones pueden proponer borradores o disparar reglas aprobadas. Una ampliación de público exige confirmación humana y nueva revisión. Revalidar puede reducir el alcance, nunca ampliarlo por conveniencia del transporte.

**Cómo se separan los resultados.** Para cada episodio y paso, identificar al sujeto dentro del ámbito, su período de pertenencia o autorización y la finalidad. Unificar coincidencias del mismo destinatario y efecto dentro de ese paso. Evitar la deduplicación global por teléfono o correo entre organizaciones, propósitos o accesos distintos. Dos canales deliberadamente acumulativos tienen efectos propios. Los candidatos alternativos compiten por satisfacer una misma obligación. Registrar la versión del destino, el intento y su reserva por separado. Ni cambiar de réplica ni recibir otra vez el turno crea una autorización nueva.

| Estrategia configurable prevista | Decisión y condición de salida |
|---|---|
| Simultánea | Si se autorizaron campana **y** correo, cada uno progresa por separado. Un fallo de correo no repite la campana. No se promete simultaneidad de recepción. |
| Alternativa | Si se autorizó uno **u** otro, seguir el [orden de reemplazo](#proveedor-alternativo-y-canal-alternativo). Frenar ante aceptación o duda. Una baja no habilita un desvío. |
| Secuencial | Cada paso espera la condición declarada del anterior. Un acuse técnico no satisface una condición de lectura o de resolución. |
| Escalonada | Al vencer el plazo volver a consultar el caso y el responsable elegible. Solo abrir otra obligación si persiste la condición aprobada, por ejemplo falta de acuse. |
| Por preferencia | Elegir dentro de los canales autorizados para ese emisor y finalidad. Si ninguno corresponde, registrar la exclusión. |
| Por disponibilidad | Antes del primer intento, descartar candidatos no certificados o suspendidos. Si ya hubo intento, rigen las restricciones de reemplazo. |
| Por urgencia | La política del tema define prioridad, ventana y tratamiento de silencios. La urgencia por sí sola no habilita otro destinatario, canal o propósito. |
| Agrupada | Consolidar ráfagas o resúmenes según [la ventana elegida](#varias-señales-para-una-misma-persona). Revalidar cada referencia antes de incluirla. |

La elección queda limitada por las capacidades de cada etapa. N2 incorpora recordatorios propios por campana y escalamiento interno. N3 suma correo de miembros elegibles. N4 fija políticas y revisiones. N5 dirige comunicaciones institucionales a responsables por tema y canal verificado. N6 admite cuentas vinculadas y contactos externos autorizados para esa organización, canal y finalidad. N7 incorpora WhatsApp de la organización. N8 orquesta secuencias. N11 certifica los demás adaptadores y sus alternativas. La tabla guía el diseño de estas etapas, sin dar por disponibles todos los controles desde N2.

### Ejemplo de una solicitud pendiente

Para S-082, suponer una regla futura con estos plazos ilustrativos configurados en el panel. Cada fila se evalúa sobre el episodio vigente. El instante inicial es la admisión del caso, no el último reintento.

| Momento | Decisión prevista | Si cambia la situación |
|---|---|---|
| Al admitir | Campana y correo al responsable autorizado. | Si el correo E-418 queda sin confirmar, conservar la campana y conciliar solo el correo. |
| A los 30 minutos | WhatsApp al responsable únicamente como paso independiente aprobado por persistencia del pendiente, con número y plantilla habilitados. | Si estaba definido como reemplazo del correo, la incertidumbre de E-418 lo bloquea. |
| A las 2 horas | Campana y correo a supervisión si la tarea sigue pendiente y el rol conserva permiso sobre ella. | Si se resolvió antes, cancelar lo recuperable. Si nadie es elegible, registrar el motivo sin elegir otro rol. |
| A las 4 horas | Correo a gerencia solo si la regla autorizó ese nivel y persiste la condición. | Una corrección que reemplaza el episodio invalida los pasos viejos. |
| Al resolver | Cerrar el escalamiento. Una regla de resolución puede avisar al solicitante por su canal permitido. | No retirar mensajes ya aceptados ni crear un aviso de cierre donde no esté autorizado. |

Pausar una regla de N2 cancela sus pendientes recuperables. Al reanudar, solo entran hechos nuevos. Distinguir esa operación de la pausa de una campaña de N6 y de la interrupción técnica de una réplica. Un intento externo incierto sigue necesitando conciliación aunque el caso haya cerrado.

### Casos de aceptación pendientes

| Prueba | Resultado exigido |
|---|---|
| N2–N3 · Revertir la transacción y repetir luego con dos réplicas | Tras revertir no hay salida ni SSE. Tras confirmar, una reentrega conserva el efecto y un intento vencido no pisa al vigente. |
| N3 · Cortar después de la aceptación en otra base y recibir dos comprobantes tardíos | Recuperar la misma aceptación. No duplicar envío, reserva ni consumo. La campana permanece disponible. |
| N4–N6 · Ampliar el público, retirar una autorización e importar otra vez | Los nuevos requieren decisión humana. El retiro sigue vigente. Una organización no puede consultar el resultado de otra. |
| N7–N11 · Simular rechazo seguro, aceptación y tiempo agotado | Solo el rechazo que acredita falta de aceptación habilita un reemplazo permitido tras revalidar. La falta de acuse se prueba como condición independiente. |
| N8 · Resolver justo al vencer o pausar y reanudar | El orden de bloqueo del origen decide qué llegó a iniciarse. No reabrir pendientes cancelados ni perder la trazabilidad del intento ya iniciado. |
| E10 y N12 · Cambiar de productor, recuperar con broker vacío y volver atrás | Reconciliar contra registros durables, preservar turnos y efectos, evitar publicación doble y comprobar reposo sin sondeo en la familia transferida. |

## De la operación al proveedor (N2–N3)

1. El origen confirma transición, obligación local y trabajo durable en la misma base. En rollback no hay efecto. La marca de turno se libera por el mecanismo transaccional. La publicación SSE solo sale después del commit.
2. Un consumidor resuelve el ámbito autorizado y fija el destino y su versión. Reclama un lote por vencimiento e ID con reserva y token de intento. El cierre de un intento viejo nunca pisa el del nuevo.
3. Revalida revisión, tarea vigente, permisos, consentimiento, zona, cuota, módulo y plazo. Para escalar coordina el mismo orden de locks del módulo dueño. No retiene locks mientras espera al proveedor.
4. Si la aceptación ocurre en la misma base, registrar obligación aceptada y mensaje en una sola UoW. Si H01/H07 separan los destinos, la autoridad de entrega registra en una transacción local la clave única y el mensaje. Ante repetición con la misma identidad y contenido devuelve la aceptación previa. Ante contenido distinto detiene el efecto y pide conciliación.
5. Guardar la referencia devuelta en otra operación local recuperable. Si se corta la comunicación después del commit receptor, repetir la consulta por clave. Mientras no haya certeza, no crear un segundo envío. Confirmar al transporte solo con conclusión durable o continuación recuperable.
6. Antes de entregar se consulta de nuevo la autorización del destinatario y la validez del destino. Si cambiaron datos protegidos, cancelar antes de salir o producir contenido nuevo bajo otra autorización. Usar contenido mínimo. Una revocación posterior a la aceptación externa no retira el mensaje.
7. Conciliar recibos autenticados con la entrega que los originó. Un recibo tardío se registra una vez y no hace retroceder un estado más cierto. Ante evidencia incompatible, conservar ambos hechos mínimos para revisión.

El `IOutbox` actual requiere una transacción y genera su identificador. Su índice de rotación y `ContinuationOf` no deduplican un `DeliveryId` externo. La aceptación durable entre destinos es un requisito de N3. [ADR 0081](/decisions/0081-almacenamiento-hibrido) excluye transacciones distribuidas.

## Qué hacer según el resultado

| Observación | Resultado y operación permitida |
|---|---|
| Falló antes de contactar al proveedor y hay certeza | Reintentar con espera acotada, misma obligación y plazo original. |
| El proveedor confirmó rechazo definitivo | Registrar fallo seguro. Una persona puede ordenar un nuevo intento autorizado. Una alternativa preaprobada exige que el rechazo garantice que no se aceptó el envío. |
| Hubo corte después de iniciar la llamada, venció una reserva externa o no se sabe si salió | «Sin confirmar». Detener repetición, cambio de canal y liberación automática de consumo incierto. Conciliar o revisar. Revisar no vuelve a enviar. |
| Ya existe una aceptación | Recuperar el identificador, comprobar su resultado y evitar otra reserva o mensaje. |
| Se revocó el permiso, se resolvió el caso o venció | Cancelar, omitir o vencer las obligaciones recuperables. Para las ya iniciadas, conservar el resultado real. |
| Se alcanzó un límite | Mostrar alcance y próximo momento admisible. Postergar solo dentro del plazo. Nunca trasladar el consumo a otra organización. |

[ADR 0066](/decisions/0066-lo-que-no-se-sabe-si-salio) rige también para correo, WhatsApp y adaptadores nuevos. La deduplicación de una obligación local no garantiza que todo proveedor externo ejecute exactamente una vez.

## Tiempo y programación (N2, N3 y N8)

- Guardar el instante UTC, la zona IANA y la regla civil para recurrencias. Resolver con el servicio de zonas del producto. Fecha ambigua, primer instante válido. Hora inexistente, primer instante posterior válido. El período civil mantiene una sola identidad aunque cambie la zona después de ejecutar.
- Al pasar una cita de A a B y volver a A, crear tres ocurrencias distintas. Las dos primeras quedan superadas. El consumidor valida la identidad vigente y el episodio, además de la fecha.
- Una pausa no renueva el vencimiento. Cada cambio funcional genera una revisión. Si una versión reemplaza la anterior cancela sus pasos recuperables. Reanudar no genera obligaciones históricas por defecto.
- Para un resumen, guardar referencias y volver a resolver visibilidad y destino. Quitar lo resuelto, lo vencido y lo que perdió permiso. El resumen vacío no sale. Un atraso técnico consolida como máximo un resumen vigente. La suspensión comercial descarta períodos vencidos durante el bloqueo.
- El vencimiento efectivo es el primero entre la vigencia de Plataforma, propósito, episodio, ventana del canal y autorización. KAN-475 fija la vigencia al encolar. Ningún reintento debe extenderla.

## Escalado vertical y horizontal

| Recurso | Antes de agrandarlo | Con varias copias |
|---|---|---|
| CPU y memoria | Medir serialización, proyección y memoria por lote. Acotar campos, destinatarios y pasos. | Consumidores sin estado local autoritativo. Dividir expansiones por páginas y volver al final del turno. |
| PostgreSQL | Inspeccionar plan de consulta, índices parciales de trabajo activo, filas visitadas, locks, retención y esperas por pool. | Resolver destino una vez por operación. Reutilizar pools acotados por uso y destino. Barrera y versión en cada escritura, incluso SQL directo. |
| Colas | Separar esperas externas de `work` y trabajos largos de cortos. Medir la edad del pendiente más viejo por organización. | `PerOrganizationTurn`, reservas y exclusión por carril. Con Redis caído pueden sobrar sobres. Las restricciones durables siguen mandando. |
| Proveedores | Presupuestar mensajes, costo, velocidad y tiempo de espera por canal y credencial. | Concurrencia compartida y admisión por organización. Un destino lento libera las conexiones locales y no consume todos los lugares. |
| SSE y caché | Agrupar invalidaciones por audiencia y tema. Claves por propietario y generaciones. | Revalidación de sesión y autorización, reconexión y `resync`. Evitar un refresco por destinatario en todos los clientes. |

Para dimensionar, multiplicar hechos por destinatarios elegibles y canales, separar el pico de la media y medir nuevamente con la organización más grande. Ejemplo sintético, 1.000 hechos con 100 destinatarios y dos canales pueden generar 200.000 obligaciones antes de consolidar. Limitar el trabajo por vuelta y guardar la posición, incluso cuando un solo hecho genera miles de filas.

La base de cálculo general de [ADR 0076](/decisions/0076-mensajeria-y-trabajos-programados) tiene 21 conexiones con pool por copia más locks. El [perfil opcional B1ms](/despliegue/base-de-datos) calcula por separado 33 de 35 sesiones en convivencia. Recalcular el máximo de las dos revisiones, titulares, receptores, locks y herramientas por servidor antes de introducir otra copia o destino. Medir con App y Cache reducidos y un proveedor demorado. Nunca reservar una conexión por regla.

## Transporte y traslado

**Turnos por organización.** Aplicar [ADR 0080](/decisions/0080-turno-por-organizacion-en-las-colas). El trabajo queda en filas. El turno lleva solo los identificadores permitidos. El rescate usa descubrimiento indexado previo de organizaciones con atraso. El límite temporal impide comenzar nuevos ítems y no garantiza un máximo de espera para otra organización.

**Transporte de los eventos.** Aplicar [ADR 0083](/decisions/0083-transporte-rabbitmq). Titular único por origen, linaje y generación, escucha antes del drenaje, señal local transaccional y confirmación individual. Los lectores se despliegan antes de cambiar productor. No publicar por ambos caminos ni sondear pendientes técnicos por cron. El calendario crea ocurrencias de negocio y mantiene limpiezas. Ante una señal perdida, reconectar o iniciar recuperación explícita y conciliar. El silencio no demuestra que esté vacío.

**Traslado 3A.** Autorizar antes de informar mantenimiento. Cerrar lecturas, escrituras, caché, SSE y admisión de jobs del destino afectado. Drenar operaciones y reservas. Conciliar incertidumbres o detener el corte. Copiar identidades, claves de efecto, cuotas, versiones, auditoría y obligaciones sin reproducir envíos. Verificar la barrera anterior, cambiar asignación y generaciones, recargar ediciones viejas y retomar lo vigente sin gastar intentos por mantenimiento. Después del primer cambio de negocio en el nuevo destino, volver exige el procedimiento de traslado inverso. Ante restauración, aislar el origen viejo, renovar linaje y conciliar bajas, revocaciones y efectos posteriores al respaldo.

## Operación cotidiana y salida de servicio

El panel previsto distingue atraso de programación, espera de transporte, espera del proveedor y conciliación pendiente. Muestra tasas con período, denominador y datos faltantes. Para investigar, usar identificador opaco de correlación, revisión, motivos seguros y tiempos por fase. Sin destinatarios ni contenido en etiquetas de métricas o logs.

Ante un pico de fallos, detener nuevas admisiones del canal afectado, conservar las obligaciones, confirmar el estado del proveedor, reparar el contrato o credencial y reabrir por lotes bajo cuota. Ante una baja, revocar de inmediato, invalidar suscripciones y completar la limpieza por destino. Purgar también en organizaciones suspendidas o cerradas. La evidencia mínima de deduplicación debe durar el horizonte de reproducción. Una obligación abierta no se borra para vaciar una cola.

Ver [guardia, casos del cierre y carga](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/notificaciones/etapas/n12-operacion/spec-parte-guardia-e-incidencias.md) y la [matriz por operación](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/notificaciones/spec-parte-canales.md#matriz-por-operación).

## Cómo interviene cada control antes de salir (N3–N12)

La decisión se toma con la hora efectiva, la revisión sellada y el contexto vigente. Una comparación desconocida, como la falta de evidencia de consentimiento, no autoriza una salida.

| Orden | Control | Qué hacer si falla |
|---|---|---|
| 1 | Destino actual, autoridad, asignación, generación y barrera de traslado | Detener por mantenimiento sin gastar un intento de proveedor. |
| 2 | Emisor habilitado, módulo, estado de organización y frenos aplicables | Registrar supresión o pausa según motivo. Mantener operativos retiro e identidad. |
| 3 | Revisión, episodio, mandato, audiencia y visibilidad vigente del recurso | Invalidar la intención recuperable. No redirigir automáticamente. |
| 4 | Vinculación, autorización del contacto, supresión transversal, destino y formato | Omitir o volver a revisión. Un retiro posterior invalida cualquier reserva de salida pendiente. |
| 5 | Vigencia, calendario, silencio, agrupación y preferencia | Calcular el próximo instante autorizado. Vencer si queda fuera del plazo. |
| 6 | Límite de frecuencia, saldo, cupo y reserva del costo máximo | Reservar de forma atómica por emisor, sujeto y ventana. Aplazar solo mientras sea admisible. |
| 7 | Adaptador, proveedor, identidad de efecto y resultado previo | Recuperar aceptación o iniciar el primer intento permitido. Ante duda, conciliar. |

La frecuencia se determina sobre la ventana de salida efectiva. Una previsión anterior al horario silencioso no reserva indefinidamente el cupo. Dos campañas de Delta comparten el límite del destinatario en Delta sin consultar el padrón de Bosque. Los topes se fijan en el panel con unidad, vigencia y ámbito. La reserva se confirma al conocer el resultado y se libera solo con evidencia compatible.

### Varias señales para una misma persona

**Agrupación de ráfagas.** Recibir varias actualizaciones del mismo expediente dentro de una ventana corta permite consolidarlas por emisor, asunto, episodio, destinatario y finalidad. La primera llegada fija el máximo de espera. Una actualización posterior no puede posponer indefinidamente la salida.

**Resumen periódico.** Se determina por suscripción y día civil. Puede reunir asuntos distintos del mismo ámbito. Solo incorpora las referencias que aún se pueden consultar. Un aviso urgente no entra en el resumen si su finalidad exige entrega inmediata.

**Interacción y seguimiento.** Las señales de visto, leído, acuse y resolución tienen productores distintos. Un canal sin evidencia de lectura devuelve desconocido. Seguir un objeto no supera una baja del canal. Silenciarlo afecta solo la comunicación que admite esa preferencia.

### Proveedor alternativo y canal alternativo

Primero se evalúan proveedores certificados del mismo canal. Solo después puede considerarse otro canal explícitamente incluido en la revisión. Cada intento revalida costo, remitente, autorización, vigencia y efecto. Una aceptación o una incertidumbre detienen ambas alternativas. Un escalamiento previsto para el caso de ausencia de acuse es otra obligación y conserva su propia condición de salida.

| Canal | Aceptación que se puede registrar | Prueba de retiro o fallo |
|---|---|---|
| Campana | Entrada durable disponible para el período activo. SSE invita a consultar. | Miembro retirado antes de abrir y origen apagado. |
| Correo | Aceptación técnica, rebote, queja y rechazo son resultados distintos. | Dominio suspendido, baja automática y queja posterior a aceptación. |
| WhatsApp | Mensaje propio del módulo y eventos autenticados del proveedor. | Perder plantilla o vínculo, cierre de ventana y baja. |
| Banda interna | Contenido autorizado con vencimiento y referencia de episodio. | Descartar no acusa ni resuelve. |
| Push web | Instalación vinculada y señal sin datos privados. | Cambiar de cuenta entre señal y apertura. |
| Push móvil | Instalación de app registrada y token rotado. | Probar pantalla bloqueada en teléfono y retirar dispositivo. |
| SMS | Segmentos presupuestados, estado del proveedor y baja por el mecanismo del canal. | Un cambio de codificación que supera el presupuesto cancela admisión. |
| Webhook | Evento versionado, autenticado y con identidad de repetición. | Destino retirado, respuesta tardía y evento repetido. |
| Chat | Espacio y canal de equipo previamente registrados. | Una pérdida de pertenencia deja el destino fuera del conjunto elegible. |

### Correo masivo, quejas y bajas

Separar credenciales y capacidad de códigos e invitaciones, avisos operativos y campañas. Exigir identidad de remitente comercial verificada, control de costo y confirmación de autenticación del dominio antes de habilitar el tráfico. Para actualizaciones del mismo incidente, conservar referencias de hilo solo cuando coincidan audiencia autorizada, emisor y destinatario y el canal lo permita.

La pantalla de preferencias permite gestionar el contacto. La baja de un clic para clientes de correo usa otro POST conforme al [RFC 8058](https://www.rfc-editor.org/rfc/rfc8058.html). La política de [Gmail para remitentes](https://support.google.com/a/answer/81126?hl=en) distingue tráfico masivo y mensajes de marketing o suscripción. Probar por separado apertura automática de un GET, confirmación manual y baja automática repetida. Ninguna prueba de retiro se incluye en trazas, registros de proxy ni analítica.

En Argentina, el control previo de publicidad incluye revisar el artículo 27 de la [Ley 25.326](https://www.argentina.gob.ar/normativa/nacional/64790/actualizacion) y el aviso y mecanismo de retiro de la [Disposición 4/2009](https://www.argentina.gob.ar/normativa/nacional/disposici%C3%B3n-4-2009-151221/texto). El responsable del canal debe validar aplicabilidad, textos, vigencia y jurisdicción antes de habilitarlo. Una certificación técnica no acredita por sí misma cumplimiento jurídico.

| Evento autenticado | Decisión |
|---|---|
| Rebote temporal | Guardar motivo y consultar estado del proveedor. Reintentar solo con certeza de que corresponde, dentro del plazo. |
| Destino inválido permanente | Suprimir el destino afectado. Exigir evidencia para una dirección nueva. |
| Queja o retiro | Bloquear admisiones compatibles y propagar la supresión aun con módulo suspendido. |
| Duplicado o señal fuera de orden | Comprobar identidad y conservar la evidencia más completa sin revertir una baja. |
| Resultado contradictorio | Separar la entrega para conciliación y mantener la reserva que siga sin confirmarse. |

## Guía de incidente y recuperación (N12)

1. Abrir el diagnóstico con una referencia opaca y confirmar la fase afectada. Distinguir demora de origen, cola, receptor y proveedor.
2. Aplicar el freno de menor alcance suficiente. Una suspensión de organización y otra del proveedor pueden coexistir. Levantar una no elimina la otra.
3. Identificar obligaciones sin admitir, reservadas, inciertas y aceptadas. Preservar recibos y claves. En restauración, aislar primero la copia antigua y cambiar linaje.
4. Conciliar asignación y posición, restaurar retiros posteriores al respaldo y obtener evidencia del proveedor. Eliminar la incertidumbre o mantener cerrado el subconjunto afectado.
5. Validar lectura, permisos y cupo en un tramo controlado. Comparar efectos únicos y costo por moneda con el período esperado. Reabrir por bloques solo con motivo, permisos e identidad comprobados.
6. Detener otra vez si reaparece la causa. Registrar tiempo de detección, alcance, recuperación y campos pendientes sin publicar contenido personal.

El panel distingue población seleccionada, elegibles, exclusiones, admisiones, aceptaciones, entregas confirmadas, incertidumbres y acuses. La cobertura de un incidente usa organizaciones objetivo como denominador. La tasa de entrega confirmada identifica los canales que reportan entrega. El costo reservado no se suma al costo consumido de la misma obligación. Una comparación de dos audiencias pequeñas no debe revelar a un contacto.

## Pruebas de entrega y recuperación (N3, N11 y N12)

Para AV-12A partí de lo que admite [recuperar-colas.sql](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/despliegue/recuperar-colas.sql) y de su [procedimiento](/despliegue/base-de-datos). Contrastar el registro de la versión desplegada antes de elegir el procedimiento. La existencia de una cola no certifica la recuperación de cualquier efecto.

### Una obligación y sus intentos (AV-03A y AV-03B)

El emisor conserva lo que debe hacer. La autoridad que recibe confirma localmente su comprobante y el trabajo de salida. Si están en bases diferentes, cada una usa su propia transacción. La referencia del efecto permite preguntar por lo que ya se aceptó, incluso al trasladar la organización. La generación impide escribir desde una réplica que perdió su turno. Un cambio de generación no vuelve a crear el aviso.

**Para probar.** La campana ya figura en Delta y se perdió la respuesta al enviar el correo. Desde la pantalla 11 se distingue el comprobante interno del resultado del proveedor. La conciliación recupera el resultado original. Nadie vuelve a emitir la campana ni usa un canal alternativo por la sola falta de respuesta.

La exportación de la 11 contiene entregas permitidas por los filtros y la fecha de corte, sin direcciones privadas. La de resultados de la 58 agrupa indicadores. En ambas se vuelve a comprobar quién pide, genera, consulta y descarga. Si se pierde autorización sobre una parte, la persona debe preparar un corte nuevo. No se devuelve el archivo anterior ni una dirección de almacenamiento.

### Certificación por familia (AV-11A y AV-11B)

La certificación vale para un perfil y entorno concretos. Una prueba local no habilita la salida real. La preferencia de un miembro distingue organización, período, emisor y tema.

| Canal | Caso que debe superar antes de habilitarse |
|---|---|
| Push web | Cerrar sesión en navegador compartido. El vínculo anterior ya no abre el dato privado. |
| Push móvil | Revocar la instalación y repetir desde otra cuenta. No exponer el registro ni entregar contenido al vínculo anterior. |
| SMS | Recalcular segmentos y costo con el texto final. Si supera el presupuesto, detener antes de llamar al proveedor. |
| Mensaje dentro de la aplicación | Descartar desde dos pestañas sin duplicar el estado ni marcar resuelta la tarea. |
| Webhook | Validar receptor y recibo. Repetir el identificador deja un resultado y un solo costo. |
| Chat | Retirar autorización al espacio entre preparación y entrega. No publicar ni elegir otro espacio por defecto. |

**Pantalla 54.** Si el primer proveedor rechazó sin aceptar, se revalidan las condiciones del segundo. Si su resultado queda en duda, la cadena se detiene. Cambiar de canal requiere estar incluido en la revisión y volver a comprobar las autorizaciones.

### Recuperación por tramos (AV-12A y AV-12B)

1. Desde la 60, abrir la entrega de la 11 y volver con la evidencia del recibo tardío. Mantener el incidente seleccionado.
2. Verificar el corte del informe, atraso y cobertura. Comparar aceptaciones y costos por moneda. Un dato faltante no es un cero y una aceptación tampoco significa lectura.
3. En la 61, validar generación, ámbito y tramo. Si faltan bajas por conciliar, evidencia o posiciones, mantener el freno. Repetir la misma orden no avanza dos veces.
4. Abrir solo el tramo autorizado y comprobar que el siguiente sigue bloqueado. Una evidencia anterior no se reutiliza para un tramo diferente.

## Carpetas

`Application/Services/Messaging/` administra el despacho. `Infrastructure/Notifications/` implementa los avisos en vivo y `Infrastructure/Queues/` reúne el transporte. La ubicación definitiva de los nuevos registros depende del inventario de E10-H.

## Lo verifica

`LiveNoticesMultiCopyTests` comprueba los avisos en vivo. `ConnectionBudgetTests` y `QueuedMessageFairnessArchitectureTests` controlan restricciones de infraestructura. Las nuevas pruebas de entrega y de corte están especificadas en los planes de N0–N12.
