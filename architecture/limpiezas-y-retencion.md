---
title: "Limpiezas y retención de datos"
sidebarTitle: "Qué se borra y cuándo"
icon: "trash-2"
description: "Cuánto se guarda cada dato y qué trabajo lo borra."
---

**Un vencimiento y un borrado pueden ocurrir en momentos distintos.** Una invitación vencida ya no permite entrar, aunque todavía figure en la base. La aplicación conserva el registro durante un plazo para poder consultar qué pasó. Después, una limpieza lo elimina por lotes.

**Cómo se pasa de un vencimiento a un borrado:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Vence un dato, por ejemplo una invitación"] --> B["Deja de valer, pero sigue en la base"]
  B --> C["Se conserva durante su plazo"]
  C -->|"Llega la pasada de limpieza"| D["Se borran lotes, uno tras otro"]
  D -->|"Queda algo al llegar al tope"| E["Sigue en la próxima pasada"]
  E --> D
```

Las tablas muestran los **valores iniciales** con los módulos instalados. Para investigar un caso, consultá los [plazos configurados en pantalla](/despliegue/en-pantalla), la configuración efectiva de la instalación y el [calendario de trabajos](/architecture/trabajos-de-fondo#3-trabajos-por-reloj). Todas las horas de esta guía son UTC. El plazo indica desde cuándo se puede procesar el dato. El momento efectivo depende de la siguiente pasada y del atraso que haya.

El inventario por familia de [E10-R](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/almacenamiento/10-historicos/crecimiento.md) enlaza estas políticas con los accesos y riesgos a escala. Las alternativas de archivo no cambian las limpiezas vigentes.

## 1. Cuentas, acceso y avisos

| Qué se conserva y por qué | Cuándo se procesa | Qué pasa si se demora |
|---|---|---|
| **Baja de cuenta.** La persona tiene inicialmente 30 días para cancelarla. Las copias que deben conservarse tienen su propia fecha de retención. | En su fecha, con un [aviso](/architecture/trabajos-de-fondo#avisos-con-fecha) por cuenta que entra solo a las organizaciones donde la persona dejó algo. Las copias retenidas tienen su propio aviso para el fin del plazo y se recorren de a 100. | Si algo falla, se registra y se vuelve a intentar cada hora hasta que se cumpla. Una cuenta con varios accesos puede requerir más de un paso. |
| **Códigos de ingreso e historial de accesos.** Se conservan para investigar incidentes. Los plazos iniciales son 30 días desde la creación del código y 12 meses desde el ingreso. | A diario a las 03:10, `identity.retention` elimina por lotes de 500. También borra los comprobantes para cancelar una baja que ya vencieron. | Crecen el historial y los datos personales guardados. Un código vencido sigue vencido. |
| **Tokens y autorizaciones.** Se conservan registros para revocar sesiones y detectar la reutilización de credenciales. | En esa misma pasada, la poda toma como corte la fecha de creación anterior a 14 días más la duración del token de renovación. Con 30 días de renovación, el corte es de 44 días. Avanza por tramos de hasta un día, 5.000 tokens o 5.000 autorizaciones sin tokens, y OpenIddict determina qué puede eliminar. | Un token de acceso de 15 minutos puede ocupar espacio durante semanas. La duración del acceso se controla por separado. |
| **Invitaciones.** Se conserva el resultado de las aceptadas, revocadas o vencidas. | En el minuto en que vence, un [aviso](/architecture/trabajos-de-fondo#avisos-con-fecha) registra todo lo vencido de esa organización, también si está suspendida o cerrada. A las 03:20, `invitations.retention` elimina invitaciones cerradas hace más de 30 días, de a 500, y de a una las que vencieron hace más de 30 días sin que nadie las aceptara. Esa persona sale de Usuarios, igual que al revocarla. Si tiene datos cargados en Formularios, su invitación se conserva hasta que alguien la resuelva o le vacíe los datos. | Puede faltar el registro del vencimiento o quedar historial viejo. Probá por separado si el enlace vencido permite entrar. |
| **Campana.** Las marcas de lectura evitan volver a presentar avisos como nuevos. | A diario a las 03:25, `notifications.read-cleanup` elimina marcas de más de 90 días en lotes de 1.000, hasta terminar o gastar los cinco minutos de la corrida. | Quedan marcas antiguas. Esta tarea actúa sobre la lectura, no elimina el hecho que originó el aviso. |

## 2. Contadores, envíos e integraciones

| Qué se limpia y por qué | Frecuencia y alcance | Qué pasa si falla |
|---|---|---|
| Contadores de cuotas que ya salieron de su ventana de uso | A diario a las 03:00, `rate-limit.counter-cleanup` elimina vencidos en PostgreSQL en lotes de 1.000, con un turno para los globales y uno por organización afectada, hasta terminar o gastar los cinco minutos de la corrida. A las 03:10, la limpieza de identidad elimina también contadores horarios de mensajes anteriores a 25 horas, de a 500. | Crecen las tablas de contadores, sobre todo si se está usando la base como respaldo de Redis. |
| Claves que impiden repetir una operación al reenviar un pedido | A diario a las 03:35, `idempotency.cleanup` revisa las claves comunes, con 24 horas de validez inicial, y los vínculos durables, con 30 días de retención. Trabaja en lotes de 5.000, con un turno para las claves, uno para Plataforma y uno por organización, hasta terminar o gastar los cinco minutos de la corrida. | Se acumulan claves viejas. Una clave vencida deja de contar a las 24 horas aunque siga guardada. Acortar la ventana sin revisar los reintentos puede permitir efectos repetidos. |
| Historial de correos y WhatsApp de la cola de salida | A las 03:30, `messaging.outbox-retention` toma de a 100 envíos con más de 30 días de terminados. Excluye reservas activas, reintentos pendientes y referencias de invitaciones protegidas. Antes de borrar consolida el resultado en el área correspondiente. | Si falla la consolidación, conserva las filas afectadas. Un resultado incierto requiere comprobar la entrega antes de reenviar. |
| Devoluciones de integraciones | A las 03:30, `integrations.feedback-retention` purga las antiguas, con 90 días iniciales, de a 1.000, también donde el módulo está apagado. El aviso de una credencial por vencer sale aparte, [a su hora](/architecture/trabajos-de-fondo#avisos-con-fecha). | Queda historial viejo. Las credenciales no dependen de esta pasada. |

## 3. WhatsApp, Formularios y Asistente

| Datos | Regla y frecuencia | Efecto de un atraso |
|---|---|---|
| **WhatsApp · ofertas y ubicaciones de Flow** | A diario a las 03:50, `whatsapp.flow-session-cleanup` limpia contenido protegido de a 100. Respeta las sesiones en recepción y las que tienen una respuesta recibida a tiempo sin terminar de procesar. Al contestar, el contenido se vacía en el momento. La pasada queda para lo que venció sin respuesta. | Queda contenido sensible más tiempo. La fila de sesión puede seguir existiendo después de la limpieza. |
| **WhatsApp · entradas, chats y archivos** | A las 03:45, `whatsapp.message-retention` procesa en lotes de 100 mensajes y textos globales a los 90 días. Para eliminar entradas exige que no haya reserva ni próximo intento. Elimina las IP de cuotas de días anteriores. Los chats de Plataforma y de cada organización tienen plazo propio, inicialmente 90 días. Incluye adjuntos, vistas previas y contenido relacionado. Lo global y los chats de las organizaciones van en dos tandas de cinco minutos, así ninguna le saca el tiempo a la otra. | Crecen mensajes y archivos. Si no se puede consolidar un resultado, puede quedar pendiente para la próxima pasada. |
| **Formularios · documentos recibidos** | A diario a las 04:00, `forms.document-retention` vence propuestas y elimina descartados o sin clasificar sin respuesta vinculada cuando llega su fecha de borrado. Son dos plazos configurables, inicialmente de 90 días cada uno. Procesa de a 100 y comparte 10 minutos entre organizaciones. | Si una organización consume el tiempo disponible, las siguientes esperan otra pasada. Un documento vencido deja de verse, de descargarse y de contar como repetido aunque siga guardado. El documento puede vencer primero y liberar el archivo más adelante. Esta tarea no purga las respuestas aceptadas. |
| **Asistente · conversaciones y adjuntos** | A diario a las 04:20, `assistant.retention` elimina conversaciones sin guardar tras 30 días de inactividad por defecto. Revisa adjuntos y audios sin vincular tras 24 horas. Procesa páginas de 100, cuatro espacios u organizaciones a la vez. Los archivos que se sueltan, por esta limpieza o porque una persona borró la conversación, salen del almacén enseguida por RabbitMQ. | Una conversación vencida sale de la lista en el momento, aunque siga guardada hasta la pasada. Un archivo que no se pudo borrar se reintenta durante un día y después lo vuelve a pedir la pasada diaria. Las conversaciones guardadas quedan fuera de esta regla. Los archivos sin confirmar se buscan en todas las organizaciones a la vez antes de borrarlos. |
| **Asistente · vistas guardadas de operaciones** | Cada hora al minuto 07, `assistant.snapshot-retention` busca vistas con 24 horas desde su creación, las junta por organización y vacía hasta 100 en cada transacción, sin leer su contenido. | Se conserva más tiempo la vista de una operación. Su plazo es independiente del de la conversación. |

## 4. Cuándo desaparece un archivo

Supongamos que se elimina un documento de un formulario. Para saber por qué todavía ocupa espacio, seguí el recorrido del [archivo compartido](/rules/archivos).

**Cómo se borra un archivo:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["El módulo suelta el archivo"] -->|"Nadie más lo usa"| B["Se pide su borrado en la cola de archivos"]
  B --> C["Se intenta borrar el archivo y su miniatura"]
  C -->|"Sale bien"| D["Se elimina su registro"]
  C -->|"Falla"| E["El mensaje se reintenta durante un día"]
  E -->|"Sigue sin borrarse"| F["Una pasada diaria lo vuelve a pedir"]
  F -->|"Hasta diez veces"| B
  F -->|"El décimo tampoco alcanza"| G["No se rescata más: se revisa a mano"]
```

1. El módulo libera su referencia. Mientras el archivo conserve un uso válido, hay que preservarlo.
2. Cuando queda liberado, se pide su eliminación en la cola `files` de [RabbitMQ](/architecture/rabbitmq). El consumidor verifica qué archivos del lote siguen liberados, borra cada original y su miniatura si existe, y después elimina los registros que completó. Si falla un archivo, los demás pueden terminar.
3. Si falla el almacén, el mismo mensaje sigue intentando durante un día, con una hora de espera como mucho. Aparte, a diario a las 04:15, al arrancar cada copia, una hora después y al volver RabbitMQ, `files.safety-net` vuelve a encolar archivos liberados hace más de una hora que nadie está borrando: los que no tienen historial de borrado y los que tienen el último intento fallado, en revisión, con la reserva vencida o perdido con la cola de RabbitMQ. Uno se da por perdido un día después de cuando se esperaba. En los tres últimos casos cierra ese intento y emite el siguiente. No rescata un borrado con la reserva vigente ni uno que espera su próximo intento. Va de a 100 por dueño y por turno, hasta terminar o gastar los cinco minutos de la pasada, o uno al arrancar. El décimo y último rescate de un archivo genera una advertencia. Si sigue sin borrarse, requiere revisión manual.
4. El trabajo diario revisa también el diario de archivos escritos hace más de 24 horas cuya confirmación faltó. Comprueba referencias en el ámbito dueño. Si el archivo sigue en uso, confirma el registro del diario. Si quedó huérfano, lo borra.

Por ejemplo, un archivo liberado a las 10:20 puede borrarse enseguida. Si el almacén no contesta hasta las 16:00, se borra solo antes de las 17:15. Si se cortó la copia que lo tenía reservado, RabbitMQ se lo entrega a otra. Si el aviso se perdió con la cola, lo vuelve a pedir la primera pasada que encuentra cumplido un día, o antes el [procedimiento manual](/despliegue/base-de-datos#recuperación-manual-de-archivos-si-se-pierde-rabbitmq).

## 5. Historial técnico y copias de seguridad

El historial del trabajo tiene su propio vencimiento. Que una ejecución desaparezca del tablero no demuestra que se haya eliminado un dato de la aplicación.

| Registro | Conservación y limpieza | Si se demora |
|---|---|---|
| Hangfire | Las ejecuciones finalizadas normalmente se conservan un día por defecto. Las fallidas, 14 días por configuración inicial. El mantenimiento horario elimina vencidos por lotes de 1.000. | Aumenta el historial técnico. Contrastá el contador de fallos con las ejecuciones que todavía tienen detalle. |
| Mensajes de [RabbitMQ](/architecture/rabbitmq) | El consumidor confirma la entrega tras registrar el resultado o confirmar el aviso diferido. Los rechazos se derivan a `failed.<cola>` en la configuración local. | La aplicación no programa una purga de esas colas. Revisá los rechazos y el resultado registrado antes de repetir un envío. |
| Historial de transporte en PostgreSQL | `dispatch.dispatch_events`, `dispatch.dispatch_effects` y el historial de archivos permiten identificar entregas repetidas, reservas y revisiones. El calendario actual no incluye una limpieza de ese historial. | El historial crece con el volumen. Medí el tamaño y la antigüedad de los registros. La limpieza de `OutboxMessages` solo alcanza envíos de negocio. |
| Copias de seguridad | Cada instalación aplica su política de respaldo y restauración. El borrado en la base activa no modifica una copia anterior. Consultá el [plan de restauración de Azure](/despliegue/azure#la-restauración). | Tras restaurar, revisá las bajas pendientes y los efectos externos antes de habilitar los envíos. |

Estas tareas tampoco establecen un plazo general para la auditoría, los eventos de seguridad o los registros financieros. Verificá la política del dato concreto antes de prometer una fecha de eliminación.

## 6. Cómo investigar una limpieza atrasada

1. Identificá el dato, la organización o Plataforma, la fecha que inicia el plazo y el valor efectivo. Calculá la primera pasada UTC que podía procesarlo.
2. Abrí el [tablero de Hangfire](/architecture/hangfire#2-leer-el-tablero) con permiso de auditoría de Plataforma. Compará la última ejecución, la duración de la anterior, los trabajos en espera y los fallidos.
3. Revisá cuántas filas elegibles quedan y la edad de la más antigua. Una pasada puede terminar bien después de alcanzar un tope o registrar un error parcial. Si la cantidad baja, está recuperando atraso. Si la fila más antigua sigue siendo la misma, buscá una reserva, una referencia vigente o un error repetido.
4. Si falta un borrado físico o un aviso, seguí también la [cola de RabbitMQ](/architecture/rabbitmq) y [la salud del servicio](/despliegue/salud-y-ops). Conservá el identificador de seguimiento y la hora, sin copiar datos personales ni contenido de archivos.

La próxima fecha del calendario vuelve a buscar lo que siga pendiente. Evitá borrar filas a mano o reenviar mensajes para destrabar la cola. Podrías perder el vínculo con el archivo o repetir un envío.
