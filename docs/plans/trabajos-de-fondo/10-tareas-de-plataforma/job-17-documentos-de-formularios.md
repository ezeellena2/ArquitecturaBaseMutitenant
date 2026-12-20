# E10 · Job 17 · Documentos de Formularios

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

**Decisión aprobada, pendiente de implementación.** Pasar `forms.document-retention` de cada 15 minutos a una limpieza diaria en Hangfire con hora y zona configurables desde Plataforma. Aplicar el [contrato del simulador de impacto](../../despliegue/10-contrato/plan.md#documentos-de-formularios-y-simulador-de-impacto). Al guardar el horario, mostrar la próxima ejecución sin disparar la limpieza.

## Defectos actuales

Están en el código y siguen pendientes. Se corrigen antes de pasar a diario, porque la pasada diaria amplía de 15 minutos a 24 horas la ventana en que se ven.

| Defecto | Hoy |
|---|---|
| Vencidos accesibles | La bandeja, el detalle (`FormDocumentQueryService`, `FormDocumentDetailBuilder`) y la descarga (`FormDocumentFileReader` comprueba vínculo y organización, sin fecha) no aplican el vencimiento efectivo. Una propuesta vencida se muestra como confirmable hasta la pasada y un descartado vencido sigue descargable. La confirmación, la carga automática, la oferta y la campana sí lo validan bajo bloqueo. |
| Plazos reiniciados | `FormDocument.Lifecycle` y `FormDocumentLifecycleService`: `Reopen` revive un descartado ya vencido con un plazo nuevo, y `Discard` sobre un sin clasificar vencido reinicia su plazo. |
| Inicio del plazo | `FormDocument.Retention` cuenta la retención de una propuesta vencida desde la hora de la pasada, no desde el vencimiento efectivo que fija la decisión vigente. Con la pasada diaria suma hasta 24 horas y la simulación no coincide con la ejecución. |
| Reparto | `FormDocumentRetentionJob` procesa organización por organización hasta vaciarla, sin `CleanupDrain`, con diez minutos compartidos. Es la excepción declarada en `CleanupLoopArchitectureTests`. Una organización con atraso se lleva toda la pasada. |
| Descubrimiento | `DiscoverDueFormDocuments` incluye todo documento con vencimiento dentro de 89 días, casi toda la tabla activa, y el orden con `CASE` por organización crece con el atraso. No filtra organizaciones de tipo Empresa. |
| Transacción | Los límites efectivos se leen fuera de la transacción del lote, y los archivos se liberan en orden de fecha de borrado, no por ID. El bloqueo mutuo con el job 16 es un riesgo por probar, no un hecho observado. |

Lo que ya funciona: `StoredFileWriter.ReleaseRetainedAsync` y `StoredFileLinks` protegen un original compartido con una respuesta u otro documento.

## Pasos

1. **Vigencia y borrado.** Aplicar los plazos efectivos de `FormSettingsResolver` también a documentos existentes. Validar el vencimiento efectivo en bandeja, conteos, detalle, descarga, reapertura, descarte y confirmación aunque el lote no haya corrido. Un documento con plazo cumplido no se reabre ni reinicia su plazo: responde `AlreadyResolved`. Conservar la decisión vigente: al descartar una propuesta vencida, la retención cuenta desde el descarte efectivo, es decir, desde su vencimiento y no desde la pasada. Borrar solo descartados o sin clasificar con plazo cumplido y sin respuesta vinculada. Revalidar política, estado, plazo y vínculo dentro de la transacción. Bloquear y liberar en orden estable por ID. Conservar respuestas y originales compartidos con J9. Reutilizar `StoredFileWriter.ReleaseRetainedAsync` con un único encargo de borrado por lote y el borrado de archivos por RabbitMQ. Si se puede reabrir directamente una propuesta vencida antes de la pasada es una decisión pendiente.
2. **Capacidad y recuperación.** Migrar `FormDocumentRetentionJob` a `CleanupDrain` con un carril por organización y presupuesto explícito. Hoy el presupuesto común es de cinco minutos y este job usa diez: parametrizarlo sin cambiar el de las demás tareas. Retirar la excepción de `CleanupLoopArchitectureTests`. Aislar fallos y mostrar atrasos por organización. Tras una ejecución omitida, la siguiente pasada retoma desde los más antiguos de cada organización. Si una pasada no alcanza, se informa como parcial con el atraso. Reescribir el descubrimiento con un corte por organización y un índice por organización y vencimiento, medidos con `EXPLAIN`. Medir el volumen de un día y la recuperación tras una ejecución omitida antes del cambio. Comparar las 96 consultas globales de descubrimiento por día con una diaria, separando el SQL por lote. Sin sondeos adicionales.
3. **Pruebas.** Ampliar `FormDocumentRetentionTests`, que hoy tiene una sola prueba y no ejecuta el job, y `ScheduledJobClusterTests`. Agregar el descubrimiento de Formularios a `ScheduledJobRetentionDiscoveryTests`. Antes de pasar a diario, probar una organización con 50.000 documentos vencidos y otra con uno, con presupuesto reducido: la pequeña se procesa y la grande avanza. Cubrir también:
   - vencimiento justo después de la pasada, en bandeja, detalle y descarga;
   - reapertura y descarte de un documento vencido;
   - confirmación concurrente;
   - cambio de topes antes de la limpieza;
   - liberación ordenada de un original compartido;
   - bloqueo cruzado con el job 16;
   - interrupción y dos réplicas.

   A igual corte y datos, verificar simulación contra ejecución y una única liberación por vínculo. Con dos versiones, impedir que la anterior reponga el horario previo. Al tocar los archivos, comprobar la prueba de equivalencia entre los topes del SQL y `ModuleLimitResolver`.
