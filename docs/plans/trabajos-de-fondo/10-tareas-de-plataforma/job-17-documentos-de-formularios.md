# E10 · Job 17 · Documentos de Formularios

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

**Decisión aprobada, pendiente de implementación.** Pasar `forms.document-retention` de cada 15 minutos a una limpieza diaria en Hangfire con hora y zona configurables desde Plataforma. Aplicar el [contrato del simulador de impacto](../../despliegue/10-contrato/plan.md#documentos-de-formularios-y-simulador-de-impacto). Al guardar el horario, mostrar la próxima ejecución sin disparar la limpieza. Permitir apagar con advertencia por acumulación de documentos, reactivar y ejecutar manualmente con permiso y confirmación. Solo se detiene la purga programada.

## Defectos actuales

Están en el código y siguen pendientes. Se corrigen antes de pasar a diario, porque la pasada diaria amplía de 15 minutos a 24 horas la ventana en que se ven.

| Defecto | Hoy |
|---|---|
| Vencidos accesibles | La bandeja, el detalle (`FormDocumentQueryService`, `FormDocumentDetailBuilder`) y la descarga (`FormDocumentFileReader` comprueba vínculo y organización, sin fecha) no aplican el vencimiento efectivo. Una propuesta vencida se muestra como confirmable hasta la pasada y un descartado vencido sigue descargable. La confirmación, la carga automática, la oferta y la campana sí lo validan bajo bloqueo. |
| Plazos reiniciados | `FormDocument.Lifecycle` y `FormDocumentLifecycleService`: `Reopen` revive un descartado ya vencido con un plazo nuevo, y `Discard` sobre un sin clasificar vencido reinicia su plazo. |
| Inicio del plazo | `FormDocument.Retention` inicia el plazo de conservación al correr la limpieza. Para propuestas vencidas usar el vencimiento efectivo, aunque el lote se ejecute después. Conservar la fecha del descarte manual. |
| Reparto | `FormDocumentRetentionJob` procesa organización por organización hasta vaciarla, sin `CleanupDrain`, con diez minutos compartidos. Es la excepción declarada en `CleanupLoopArchitectureTests`. Una organización con atraso se lleva toda la pasada. |
| Descubrimiento | `DiscoverDueFormDocuments` incluye todo documento con vencimiento dentro de 89 días, casi toda la tabla activa, y el orden con `CASE` por organización crece con el atraso. No filtra organizaciones de tipo Empresa. |
| Transacción | Los límites efectivos se leen fuera de la transacción del lote, y los archivos se liberan en orden de fecha de borrado, no por ID. El bloqueo mutuo con el job 16 es un riesgo por probar, no un hecho observado. |

Lo que ya funciona: `StoredFileWriter.ReleaseRetainedAsync` y `StoredFileLinks` protegen un original compartido con una respuesta u otro documento.

## Pasos

1. **Vigencia, reapertura y borrado.** Aplicar los plazos efectivos de `FormSettingsResolver` también a documentos existentes. Distinguir dos instantes en bandeja, conteos, detalle, descarga, simulación y escritura.

   - **Vence la propuesta.** Ya no se puede confirmar. Su descarte automático se considera efectivo al vencer, aunque la limpieza esté apagada. Desde ese instante cuenta el plazo de conservación del documento descartado. En el descarte manual cuenta desde la acción. Respetar descartes ya consolidados sin reiniciar sus plazos.
   - **Mientras se conserva el documento.** Permitir reabrir directamente una propuesta vencida antes o después de la pasada y mantener la reapertura de descartados válidos. Reutilizar `ReopenAsync` y la ruta de reapertura con versión, permiso de Formularios y autorización en la bandeja correspondiente. Auditar actor, organización, fecha UTC, estado previo y nuevo y plazos resultantes. Solo la reapertura autorizada inicia la nueva vigencia según la política efectiva. No genera una respuesta ni repite el procesamiento de IA. Reflejar la misma regla en el Asistente con los mismos permisos.
   - **Vence la conservación.** Desde ese instante impedir descargar, reabrir o volver a descartar para extender el plazo, aunque los bytes sigan almacenados. Devolver conflicto `AlreadyResolved` al intentar cambiar un documento vencido que aún existe. Actualizar la declaración de errores de `FormsContractContributor.Documents` y el estado de los controles en la interfaz.

   Revalidar bajo bloqueo versión, permisos, plazos, estado y vínculo. Una reapertura confirmada invalida la selección anterior. Borrar solo descartados o sin clasificar con conservación cumplida y sin respuesta vinculada. Bloquear y liberar en orden estable por ID. Mantener originales compartidos con J9. Reutilizar `StoredFileWriter.ReleaseRetainedAsync` y un solo encargo de borrado por lote a RabbitMQ.
2. **Capacidad y recuperación.** Migrar `FormDocumentRetentionJob` a `CleanupDrain` con un carril por organización y presupuesto explícito. Hoy el presupuesto común es de cinco minutos y este job usa diez: parametrizarlo sin cambiar el de las demás tareas. Retirar la excepción de `CleanupLoopArchitectureTests`. Aislar fallos y mostrar atrasos por organización. Tras una ejecución omitida, la siguiente pasada retoma desde los más antiguos de cada organización. Si una pasada no alcanza, se informa como parcial con el atraso. Reescribir el descubrimiento con un corte por organización y un índice por organización y vencimiento, medidos con `EXPLAIN`. Medir el volumen de un día y la recuperación tras una ejecución omitida antes del cambio. Comparar las 96 consultas globales de descubrimiento por día con una diaria, separando el SQL por lote. Sin sondeos adicionales.
3. **Pruebas.** Ampliar `FormDocumentRetentionTests`, que hoy tiene una sola prueba y no ejecuta el job, y `ScheduledJobClusterTests`. Agregar el descubrimiento de Formularios a `ScheduledJobRetentionDiscoveryTests`. Antes de pasar a diario, probar una organización con 50.000 documentos vencidos y otra con uno, con presupuesto reducido: la pequeña se procesa y la grande avanza. Cubrir también:
   - vencimiento justo después de la pasada, en bandeja, detalle y descarga;
   - propuesta vencida a las 10:00 con pasada a las 18:00. El plazo cuenta desde las 10:00. Probar reapertura autorizada antes y después de la pasada, sin permiso, con versión vieja y en carrera con la purga. Verificar una sola transición auditada.
   - un segundo antes del fin de conservación y en el instante exacto, con el job desactivado. Impedir descarga y reapertura al vencer, sin extender plazos por descarte. Verificar advertencia, ejecución manual y reactivación con atraso.
   - confirmación concurrente;
   - cambio de topes antes de la limpieza;
   - liberación ordenada de un original compartido;
   - bloqueo cruzado con el job 16;
   - interrupción y dos réplicas.

   A igual corte y datos, verificar simulación contra ejecución y una única liberación por vínculo. Con dos versiones, impedir que la anterior reponga el horario previo. Al tocar los archivos, comprobar la prueba de equivalencia entre los topes del SQL y `ModuleLimitResolver`.
