# Trabajos de fondo

Mensajería con RabbitMQ, recuperación, limpiezas y tareas programadas de Plataforma.

Para identificar qué corre hoy, consultá el [inventario de trabajos](../../architecture/trabajos-de-fondo.md) y las [limpiezas y retención](../../architecture/limpiezas-y-retencion.md). Para verlos y administrarlos desde Plataforma hay un solo desarrollo, con una [spec](10-tareas-de-plataforma/spec.md) para los dos paneles, el de horarios y el de colas.

| Trabajo | Tareas | Especificación |
|---|---|---|
| E10 · Mensajería por eventos | [Plan](10-mensajeria/plan.md) | [Contrato técnico](10-mensajeria/contrato-tecnico.md) |
| Trabajos de Plataforma · los dos paneles, sin esperar la etapa 10 | [Plan](10-tareas-de-plataforma/plan.md) | [Spec](10-tareas-de-plataforma/spec.md), [catálogo](10-tareas-de-plataforma/spec-parte-catalogo.md), [canales](10-tareas-de-plataforma/spec-parte-canales.md), [contrato](10-tareas-de-plataforma/spec-parte-contrato.md), [casos](10-tareas-de-plataforma/spec-parte-casos.md) y [cómo se cierra](10-tareas-de-plataforma/spec-parte-cierre.md) |

**Fichas de los 20 trabajos, un archivo por job:**

- [Job 1 · Retención del Outbox](10-tareas-de-plataforma/job-01-retencion-del-outbox.md)
- [Job 2 · Bajas y retenciones por RabbitMQ](10-tareas-de-plataforma/job-02-bajas-y-retenciones-por-rabbitmq.md)
- [Job 3 · Retención de identidad](10-tareas-de-plataforma/job-03-retencion-de-identidad.md)
- [Job 4 · Auditoría de invitaciones vencidas](10-tareas-de-plataforma/job-04-auditoria-de-invitaciones-vencidas.md)
- [Job 6 · Lecturas de la campana](10-tareas-de-plataforma/job-06-lecturas-de-la-campana.md)
- [Job 7 · Limpieza de contadores vencidos](10-tareas-de-plataforma/job-07-limpieza-de-contadores-vencidos.md)
- [Job 8 · Limpieza de claves de idempotencia](10-tareas-de-plataforma/job-08-limpieza-de-claves-de-idempotencia.md)
- [Job 9 · Archivos](10-tareas-de-plataforma/job-09-archivos.md)
- [Job 10 · Integraciones](10-tareas-de-plataforma/job-10-integraciones.md)
- [Job 11 · Chats esperando](10-tareas-de-plataforma/job-11-chats-esperando.md)
- [Job 12 · Difusiones de WhatsApp](10-tareas-de-plataforma/job-12-difusiones-de-whatsapp.md)
- [Job 13 · Retiro de formularios en WhatsApp](10-tareas-de-plataforma/job-13-retiro-de-formularios-en-whatsapp.md)
- [Job 14 · Limpieza de sesiones de formularios de WhatsApp](10-tareas-de-plataforma/job-14-limpieza-de-sesiones-de-formularios-de-whatsapp.md)
- [Job 15 · Sincronización de plantillas de WhatsApp](10-tareas-de-plataforma/job-15-sincronizacion-de-plantillas-de-whatsapp.md)
- [Job 16 · Retención de mensajes de WhatsApp](10-tareas-de-plataforma/job-16-retencion-de-mensajes-de-whatsapp.md)
- [Job 17 · Documentos de Formularios](10-tareas-de-plataforma/job-17-documentos-de-formularios.md)
- [Job 18 · Avisos de presupuesto del Asistente](10-tareas-de-plataforma/job-18-avisos-de-presupuesto-del-asistente.md)
- [Job 19 · Retención del Asistente](10-tareas-de-plataforma/job-19-retencion-del-asistente.md)
- [Job 20 · Copias temporales del Asistente](10-tareas-de-plataforma/job-20-copias-temporales-del-asistente.md)
- [Retención del transporte](10-tareas-de-plataforma/retencion-del-transporte.md)
- [Panel de Plataforma · Cotejo de las vistas de los 20 trabajos](10-tareas-de-plataforma/jp1-cotejo-de-tableros.md)

[E10-R](../almacenamiento/10-historicos/plan.md) coordina la retención de efectos con los trabajos, el archivo y la reconstrucción de estadísticas.

[Todas las áreas](../README.md) · [Hoja de ruta](../plan-de-desarrollo.md)
