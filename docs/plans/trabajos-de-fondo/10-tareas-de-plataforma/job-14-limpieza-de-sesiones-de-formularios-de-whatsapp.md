# E10 · Job 14 · Limpieza de sesiones de formularios de WhatsApp

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

**Decidido por Ezequiel el 26/12/2026:** se pausa hasta siete días, no se desactiva sin plazo ni pasa a «a pedido», porque lo que borra son ubicaciones. Donde esta ficha dice «desactivar», vale la pausa.

**Decisión aprobada, pendiente de implementación.** Mantener `whatsapp.flow-session-cleanup` en Hangfire. Pasar de cada hora a una vez al día por defecto. En Plataforma permitir cambiar frecuencia, días, hora y zona, previsualizar la próxima ejecución, ejecutar a mano con confirmación, desactivar y reactivar. Advertir que al espaciar o apagar la tarea se conservan datos sensibles por más tiempo. La pausa solo afecta al lote. Mantener la limpieza inmediata al cerrar cada respuesta y las obligaciones de privacidad.

En `WhatsAppFlowSessionCleanupJob` conservar lotes de 100, exclusión entre réplicas y alcance por organización, incluidas las suspendidas o cerradas. Borrar solo las opciones y ubicaciones temporales cuando sea seguro. Conservar la sesión y el registro de Formularios. Ni la falta de vínculo con la sesión ni un día adicional bastan para descartar una respuesta a tiempo aún en cola, en captura, con archivos o reintentos. Resolver el ingreso simultáneo sin sondeos ni consultas por sesión.

## Medición pendiente

Medir con `EXPLAIN` el predicado de entradas en cola sobre `identity."WhatsAppMessages"` que usan la limpieza y el retiro del Flow (`WhatsAppFlowSessionQueryFilters`). Agregar el índice parcial solo si la medición lo pide.

## Calendario configurable

Habilitar los modos aprobados de la [matriz por tarea](../../despliegue/10-contrato/plan.md#matriz-por-tarea) después de JP3, que impide que una copia anterior reimponga `50 * * * *` o reactive una pausa. Pasar a diario ahorra unas 23 consultas baratas por día. La razón del cambio es operativa, no de costo. Con la tarea apagada se acumulan opciones y ubicaciones cifradas con nombres y lugares de personas (ADR 0082 T19), y la pantalla lo advierte. Medir con datos representativos la capacidad de una pasada diaria y tras varios días apagada antes de habilitar la desactivación. Opcional: retirar el índice redundante `IX_WhatsAppFlowSessions_ActiveOffer` y la transacción vacía extra por organización al tocar el job.

Probar en `BackgroundCatalogTests` y `WhatsAppFlowSessionRetentionTests` el calendario, pausa, ejecución manual, reactivación con acumulación y dos réplicas. Con adjuntos en la respuesta, intercalar una limpieza entre recepción y captura y exigir una única respuesta registrada, sin afectar otras organizaciones. Medir capacidad diaria y demora hasta liberar datos.
