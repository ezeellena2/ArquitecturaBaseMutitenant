# E10 · Job 12 · Difusiones de WhatsApp

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

Retirar el barrido de `whatsapp.broadcast` siguiendo [J12.1–J12.6](../10-mensajeria/plan.md#job-12--difusiones-de-whatsapp). Mantenerlo protegido hasta demostrar recuperación por RabbitMQ sin perder destinatarios ni repetir envíos. Después del corte quitarlo del catálogo de Hangfire. La programación, el vencimiento y la reprogramación de cada campaña siguen en Difusiones.
