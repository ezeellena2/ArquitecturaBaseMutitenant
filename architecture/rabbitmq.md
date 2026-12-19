---
title: "RabbitMQ · Mensajes y reintentos"
---

Cuando un pedido genera trabajo, la API registra el evento en PostgreSQL dentro de la transacción del cambio. Si falla el registro, el cambio también se revierte. El evento identifica el trabajo y su organización. El contenido de un correo, un audio o una respuesta permanece en los registros de negocio.

## Del pedido al consumidor

1. `DispatchMessageQueue` comprueba el alcance y la definición del catálogo. Las funciones en `messaging` deciden la ruta en la base titular. Una ruta pausada impide confirmar nuevas entregas.
2. La confirmación despierta por `LISTEN/NOTIFY` al publicador. Una sola copia por origen publica a RabbitMQ. Al tomar el relevo o recuperar la conexión, primero escucha y luego drena. Si una señal se pierde con la conexión sana, el evento puede quedar pendiente hasta la próxima señal, reconexión o recuperación explícita.
3. El publicador espera la confirmación del broker. RabbitMQ distribuye las referencias de trabajo entre las copias suscritas a cada cola. Para entregas diferidas y reintentos se conserva la fecha correspondiente.
4. El receptor valida el origen, la versión, el contrato y la organización. Reclama el efecto antes de invocar al servicio en su propio alcance. Un mensaje confirmado en RabbitMQ puede estar todavía pendiente de ejecución. Ante una reentrega se comprueba la revisión y el estado del efecto.

El registro de un mensaje y su efecto externo se verifican por separado. Si se pierde la respuesta del proveedor, comprobá la aceptación antes de reintentar. Un disparo de difusión se puede repetir porque cada destinatario conserva su estado. Una campaña vencida deja en pausa a los pendientes para que un operador decida si corresponde reprogramarla.

## Cómo verificar una entrega

| Qué encontraste | Qué verificar |
|---|---|
| Evento sin publicación confirmada | Origen activo, linaje, ruta, conexión del publicador, fecha de reintento y cuarentena |
| Evento publicado sin efecto terminado | Consumidores habilitados, entrega diferida, reserva y revisión vigente |
| Efecto en revisión o mensaje en `failed.*` | Historial del destinatario, intentos y confirmación del proveedor. Conciliar antes de autorizar otro envío |
| Reinicio con pendientes del transporte anterior | Conservar la base y el broker. Drenar con la última versión compatible antes de actualizar |

Consultá el [procedimiento de arranque, pausa y recuperación](/despliegue/base-de-datos#escuchas-de-wolverine-y-reversión-en-el-corte-local), el [inventario](/architecture/trabajos-de-fondo), el [consumo por copia](/architecture/workers-y-consumo) y la [ADR 0083](/decisions/0083-transporte-rabbitmq). El arranque local de Aspire mantiene un control de pendientes históricos. Las tablas de versiones anteriores se conservan hasta completar la transición de todas las bases.
