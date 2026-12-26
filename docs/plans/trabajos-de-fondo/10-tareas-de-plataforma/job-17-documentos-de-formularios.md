# E10 · Job 17 · Documentos de Formularios

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

**Decisión aprobada.** `forms.document-retention` corre en Hangfire **una vez al día**, a las 04:00 UTC, desde el 26/12/2026. Hasta esa pasada, un documento que terminó su conservación no se ve ni cuenta como repetido. Queda poder elegir la hora y la zona desde Plataforma. Aplicar el [contrato del simulador de impacto](../../despliegue/10-contrato/plan.md#documentos-de-formularios-y-simulador-de-impacto). Al guardar el horario, mostrar la próxima ejecución sin disparar la limpieza. Permitir apagar con advertencia por acumulación de documentos, reactivar y ejecutar manualmente con permiso y confirmación. Solo se detiene la purga programada.

## Pasos

1. **Capacidad.** Una pasada limpia unas siete veces lo que junta un día intenso de mil organizaciones, con cincuenta documentos cada una (`CleanupCapacityTests`, medido el 26/12/2026). Queda mostrar en Plataforma el atraso por organización. Sin sondeos adicionales. El bloqueo mutuo con el job 16 es un riesgo por probar, no un hecho observado.
2. **Pruebas.** Cubrir lo que falta, sobre `FormDocumentRetentionTests` y `ScheduledJobClusterTests`:

   - job desactivado: advertencia, vencimiento en lectura, ejecución manual y reactivación con atraso;
   - bloqueo cruzado con el job 16;
   - interrupción y dos réplicas.

   A igual corte y datos, verificar simulación contra ejecución y una única liberación por vínculo. Con dos versiones, impedir que la anterior reponga el horario previo. Al tocar los archivos, comprobar la prueba de equivalencia entre los topes del SQL y `ModuleLimitResolver`.
