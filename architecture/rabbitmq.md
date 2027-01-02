---
title: "RabbitMQ · Mensajes y reintentos"
sidebarTitle: "Mensajes con RabbitMQ"
icon: "send"
description: "Qué pasa desde que se guarda un cambio hasta que otro trabajo lo termina."
---

Cuando un pedido genera trabajo, la API registra el evento en PostgreSQL dentro de la transacción del cambio. Si falla el registro, el cambio también se revierte. El evento identifica el trabajo y su organización. El contenido de un correo, un audio o una respuesta permanece en los registros de negocio.

## Del pedido al consumidor

**Cómo viaja un mensaje:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["El cambio y su mensaje se guardan juntos"] --> B["Una copia lo publica en RabbitMQ"]
  B --> C["Una copia lo recibe y lo reserva"]
  C -->|"Ya estaba resuelto"| D["Se da por recibido"]
  C -->|"Falta hacerlo"| E["El servicio hace el trabajo"]
  E -->|"Termina"| D
  E -->|"Falla y se puede repetir"| F["Se entrega de nuevo más tarde"]
  F --> C
  E -->|"Falla y no se puede más"| G["Queda fallido o en revisión"]
```

1. `DispatchMessageQueue` comprueba el alcance y la definición del catálogo. Las funciones en `messaging` deciden la ruta en la base titular. Una ruta pausada impide confirmar nuevas entregas.
2. La confirmación despierta por `LISTEN/NOTIFY` al publicador. Una sola copia por origen publica a RabbitMQ. Al tomar el relevo o recuperar la conexión, primero escucha y luego drena. Si una señal se pierde con la conexión sana, el evento puede quedar pendiente hasta la próxima señal, reconexión o recuperación explícita.
3. El publicador espera la confirmación del broker. RabbitMQ distribuye las referencias de trabajo entre las copias suscritas a cada cola. Para entregas diferidas y reintentos se conserva la fecha correspondiente.
4. El receptor valida el origen, la versión, el contrato y la organización. Reclama el efecto antes de invocar al servicio en su propio alcance. Un mensaje confirmado en RabbitMQ puede estar todavía pendiente de ejecución. Ante una reentrega se comprueba la revisión y el estado del efecto.

El registro de un mensaje y su efecto externo se verifican por separado. Si se pierde la respuesta del proveedor, comprobá la aceptación antes de reintentar. Un disparo de difusión se puede repetir porque cada destinatario conserva su estado. Una campaña vencida deja en pausa a los pendientes para que un operador decida si corresponde reprogramarla.

## Cómo verificar una entrega

Si alguien dice «publiqué un formulario y sigue pendiente», anotá la hora y el identificador de seguimiento. Buscá `forms.execute-publication` en la cola `formpublications` del [inventario de mensajes](/architecture/trabajos-de-fondo#2-mensajes). La cola `forms` atiende las acciones y los documentos. Comprobá que al menos una copia tenga habilitados el despacho (`FileDispatch:Enabled`) y el consumidor de publicaciones (`Forms:PublicationWorkerEnabled`). El control `rabbitmq` de [salud](/despliegue/salud-y-ops) observa las suscripciones de esa copia o, si solo publica, su canal de envío. Para confirmar la publicación, verificá también el estado del formulario. En [Hangfire](/architecture/hangfire#2-leer-el-tablero) vas a ver las corridas del calendario, no una fila por formulario.

En tu PC podés mirar las colas desde el [panel de RabbitMQ](/despliegue/base-de-datos#panel-de-rabbitmq-en-local).

| Qué encontraste | Qué verificar |
|---|---|
| Evento sin publicación confirmada | Origen activo, linaje, ruta, conexión del publicador, fecha de reintento y cuarentena |
| Evento publicado sin efecto terminado | Consumidores habilitados, entrega diferida, reserva y revisión vigente |
| Efecto en revisión o mensaje en `failed.*` | Historial del destinatario, intentos y confirmación del proveedor. Conciliar antes de autorizar otro envío |
| Reinicio con pendientes del transporte anterior | Conservar la base y el broker. Drenar con la última versión compatible antes de actualizar |

### Qué quedó de Wolverine

Con todos los módulos instalados, las diez colas del catálogo usan RabbitMQ. Si se pierde la conexión, el despacho no vuelve automáticamente a Wolverine. Al arrancar en local, Aspire comprueba si hay pendientes históricos de Wolverine. Si aparece ese aviso, seguí el [procedimiento de drenaje, pausa y recuperación](/despliegue/base-de-datos#escuchas-de-wolverine-y-reversión-en-el-corte-local) antes de continuar. Las tablas anteriores se conservan hasta completar la transición de todas las bases.

Para distinguir las consultas del calendario de la espera de mensajes, consultá [un día sin usuarios](/architecture/workers-y-consumo#2-un-día-sin-usuarios). La [ADR 0083](/decisions/0083-transporte-rabbitmq) explica las garantías de entrega y la transición.
