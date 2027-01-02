---
title: "Mensajería, colas y trabajos"
sidebarTitle: "Todas las de este tema"
icon: "list"
description: "RabbitMQ, horarios, correo y lo que no se sabe si salió."
---

- **0014**. Correo y WhatsApp salen por un outbox persistente (`OutboxMessages`). Un mensaje de RabbitMQ (0083) despierta el drenaje. La 0066 explica los envíos de resultado incierto.
- **[Topes de correo](/decisions/0063-topes-de-correo-de-la-plataforma)** (0063, enmendada). Topes de correo en 24 horas: uno global por debajo del cupo de la cuenta, con aviso al 80 % y reserva para invitaciones, y uno de invitaciones por persona y otro por organización, compartidos entre copias.
- **[Lo que no se sabe si salió](/decisions/0066-lo-que-no-se-sabe-si-salio)** (0066, enmendada). Lo que no se sabe si salió queda «Sin confirmar» y no se repite solo: lo revisa una persona. Lo que seguro no salió se reintenta, cada falla tiene un código estable y todo envío vence.
- **[Mensajes y horarios](/decisions/0076-mensajeria-y-trabajos-programados)** (0076, enmendada, programada: parcial). Los eventos se guardan en la misma transacción para RabbitMQ (0083). Hangfire revisa el calendario cada minuto por defecto y ejecuta cada trabajo una vez entre copias. Un operador va a poder cambiar un horario o correr uno a pedido (sin programar).
- **[Pasar a RabbitMQ](/decisions/0083-transporte-rabbitmq)** (0083, programada: parcial (E10)). Las diez familias de mensajes usan RabbitMQ con outbox local a cada base y señal transaccional. El mantenimiento por calendario sigue en Hangfire.
- **[Piezas comunes](/decisions/0077-patrones-transversales-pre-e18)** (0077, enmendada, programada: parcial (E10)). Costuras comunes: el turno del Asistente despierta por señal, los trabajos recurrentes descubren antes qué organizaciones tienen trabajo, una sola pieza de idempotencia durable y un solo registro de clientes HTTP externos.
- **[Un turno por organización](/decisions/0080-turno-por-organizacion-en-las-colas)** (0080, enmendada, programada: parcial). Lo que una organización puede mandar en ráfaga se encola como un turno por organización, con lo pendiente en la tabla del módulo, así ninguna frena a las demás. Cada mensaje declara su reparto.
