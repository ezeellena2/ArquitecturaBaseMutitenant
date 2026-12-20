# E10 · Retención del transporte

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

La limpieza diaria del job 1 alcanza a `platform.OutboxMessages`. Planificar por separado en B13 la de `dispatch.dispatch_events` y `dispatch.dispatch_effects`, preservando también las entregas pendientes del job 2. Los 20 trabajos de JP0 son el inventario instalado. Esta operación todavía no corre.

1. **JP1–JP2.** Medir crecimiento por destino e índices. Aprobar plazo, lote y frecuencia antes de borrar. Contar desde el cierre del efecto y cubrir reentregas, fallidos, restauraciones, convivencia de versiones y deduplicación. Sin un límite seguro, conservar la clave y el historial necesario. Simular primero y contar candidatos y exclusiones por motivo.
2. **Elegibilidad.** Exigir publicación confirmada, efecto `done` conciliado y ausencia de referencias vigentes para el origen, organización, clave y revisión. Excluir pendientes, diferidos, reservas, cuarentena, fallidos, revisión y resultados externos inciertos. Conservar las revisiones que impiden repetir un efecto. Verificar cada lote de archivos, sus miembros en `dispatch.file_members` y la vista `dispatch.file_history`. Conservar el historial de archivos aún liberados y de todo lote con un miembro pendiente.
3. **Ejecución.** Usar Hangfire y la exclusión existente por tarea y destino. Dar permisos mínimos al mantenimiento. Recorrer por índice en lotes acotados y transacciones breves. Bloquear y revalidar cada conjunto antes de eliminar miembros elegibles, eventos y efectos sin referencias. Omitir filas ocupadas. Si falla, revertir el lote, registrar avance y causa sin contenido sensible y continuar en la próxima ejecución. Evitar sondeos de pendientes.
4. **Aceptación de JP6 e I1.** Probar dos copias, dos organizaciones, un lote parcial de archivos, una reentrega tardía y una caída entre borrados. Verificar reversión, reanudación, idempotencia y restauración sin nuevos envíos ni cobros. Comparar filas, espacio, duración, bloqueos y plan SQL con volumen representativo. Ante inconsistencias suspender la purga y alertar.
