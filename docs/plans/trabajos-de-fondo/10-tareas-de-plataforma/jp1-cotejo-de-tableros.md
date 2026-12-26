# JP1 · Qué cambia en cada tarea de Plataforma

**Estado:** insumo · 2026-12-23 · Decisión 319 · se retira cuando se incorporen las diferencias aprobadas a la verificación de la etapa.

Ezequiel aprobó el 23/12/2026 las [13 parejas de JP1 en Genérico](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/pull/55) para escritorio y teléfono. Incluyen D57–D64, dos variantes de D21, D23, G088 y F061. En el front se conservan las fuentes en `docs/design/estudio/JP1-Tareas/` y los recorridos en `docs/design/recorridos/jp1-escritorio.json` y `docs/design/recorridos/jp1-telefono.json`. La aprobación se limita al diseño presentado. La implementación y sus pruebas siguen pendientes.

La numeración corresponde a las [fichas](plan.md#jobs), no a la posición del [inventario](../../../architecture/trabajos-de-fondo.md#3-trabajos-por-reloj). La ficha 4 incluye el 5. El inventario muestra 15 antes de 14. El calendario del 10 mixto no se hereda para sus comentarios. Las condiciones de la [matriz](../../despliegue/10-contrato/plan.md#matriz-por-tarea) prevalecen sobre los ejemplos.

## Lectura del diseño

En el front, `docs/design/estudio/V7A/README.md` D57–D64 enlaza V2E 17–24 y los pares móviles. Para D57 y D63 prevalecen LC2-V2E-Tareas e Historial en Actividad-Compacta. Conservar el marco de Plataforma y el panel técnico de consulta. En `docs/design/recorridos/` comprobar, en escritorio y teléfono, `actividad-compacta` 51–57, `v2e` 17–24 y 89–128, y el antecedente `ajustes-traspaso22` 18–20 (T22R).

- **D57, listado.** Sirven el buscador, filtros, consulta por nombre, menú y estados de espera, error y acceso. Sustituir tarifas, informes y resúmenes por el catálogo instalado. Una tarea protegida tiene motivo y actividad consultables aun sin configurables. Diferenciar del vacío, filtro sin resultados, módulo retirado e ID desconocido. Validar visualmente la ampliación antes de implementar.
- **D58–60, horario.** Conservar motivo, hora civil repetida una sola vez, primera hora válida si falta, conflicto con borrador y guardado sin ejecución. Separar vigente y borrador, proyectar el próximo turno antes y después del cambio y mostrar zona programada y hora del operador. El borrador semanal sin días no se guarda. Sin próximo automático en manual ni desactivado. En desactivado tampoco se ejecuta a pedido. Reactivar recalcula sin recuperar turnos omitidos.
- **D61–64, ejecución.** Conservar confirmación separada con operador y motivo, aceptación con ID, coincidencia, consulta de la misma solicitud incierta y paginado. Añadir impacto específico, atraso, resultado parcial y omisión con motivo seguro. Mantener lo aceptado. No reintentar a ciegas.
- **Acceso.** Solo operador de Plataforma. Diferenciar consulta, administración sin ejecución y ejecución sin edición en lista, detalle y regreso. Revalidar al cambiar permisos, sin exponer datos al perder lectura. Guardando, con política vencida o sin autorización, impedir ejecutar. No trasladar permisos de horario a plazos, bandejas ni datos de organizaciones. Desde el 26/12 el Asistente de Plataforma usa estos mismos permisos, y se ve en Administración → Trabajos ([canales](spec-parte-canales.md)).

## Contraste por ID

En la tabla, «protegida» implica consulta con motivo, sin cambios ni ejecución. «Flexible» permite, tras la habilitación correspondiente, automático diario inicial o semanal con uno o más días, hora y zona, manual y desactivado sin fecha. Mantener confirmación aparte para ejecutar. Al retirar un barrido, seguir el evento en su ámbito sin reloj ni disparo manual.

| N.º e ID actual | Adaptación de la pareja de tableros |
|---|---|
| 1 · `messaging.outbox-retention` | Protegida, diaria 03:30 UTC. D21 para el plazo y su simulación, sin disparo ni pausa. Si falta la fila, la entrega queda desconocida. |
| 2 · `identity.account-deletion` | Protegida hasta migrar ambos barridos. En D21 cambiar solo bajas nuevas. Reflejar plazo y fecha confirmada en E30 y C24. |
| 3 · `identity.retention` | Protegida diaria. Los plazos de identidad siguen separados en D21. |
| 4 · `invitations.expiry` | Auditoría protegida incluso en organizaciones cerradas. Retiro condicionado a equivalencia. Mantener la validez del enlace independiente. |
| 5 · `invitations.retention` | Limpieza diaria protegida independiente del 4. Señalar la protección por auditoría pendiente y respetar el plazo desde el vencimiento cuando corresponda. |
| 6 · `notifications.read-cleanup` | Protegida. Distinguir el cambio previsto de horaria a diaria. Solo marcas leídas hace más de 90 días. El aviso puede volver a figurar pendiente. |
| 7 · `rate-limit.counter-cleanup` | Flexible. Advertir acumulación de contadores vencidos al apagar. Se mantienen las cuotas. |
| 8 · `idempotency.cleanup` | Flexible, con pausa de hasta siete días en vez de apagado (26/12). La pausa mantiene la protección contra duplicados. Advertir que los vínculos durables pueden reconocer pedidos antiguos. Mostrar cuántas respuestas y vínculos vencidos se acumulan y desde cuándo. |
| 9 · `files.safety-net` | Mixta protegida hasta separar recuperación en todas las copias. Luego flexible solo para cargas sin confirmar. Advertir espacio ocupado por huérfanos. Continúa el borrado de liberados. |
| 10 · `integrations.expiry` | Mixta protegida. Tras separar, limpieza flexible de comentarios con ID propio y 03:30 UTC inicial. Advertir acumulación de comentarios antiguos. Plazo en D21, aviso de credenciales en el Centro. |
| 11 · `whatsapp.waiting-notice` | Fuera del panel tras el corte. Plazo por equipo. Solo espera humana, desde la derivación si atendía el Asistente. |
| 12 · `whatsapp.broadcast` | Protegida hasta el corte. La agenda de campaña permanece en Difusiones. |
| 13 · `whatsapp.flow-deprecation` | Fuera del calendario desde el 25/12/2026. Falta mostrar el retiro de la versión y su resultado por evento. |
| 14 · `whatsapp.flow-session-cleanup` | Flexible, con pausa de hasta siete días en vez de apagado (26/12), después de proteger respuestas recibidas a tiempo y compatibilizar versiones. Advertir acumulación de opciones y ubicaciones sensibles al espaciar o apagar. Continúan respuesta pendiente y limpieza al cerrar. |
| 15 · `whatsapp.template-sync` | Flexible tras separar reintentos. Para apagar exigir recuperación en todas las copias, para ejecutar reserva común. Advertir cambios externos sin conciliar. Mantener webhooks, actualización al abrir o conectar y revisión manual en el ámbito autorizado con cuenta, idioma, ID y motivo. Sin evidencia de titularidad, mantener bloqueada. |
| 16 · `whatsapp.message-retention` | Solo automático diario, 03:45 UTC inicial, hora y zona editables. Pausa acotada y ejecución confirmada durante la pausa. Mostrar eliminados y pendientes protegidos. Antes, proteger pendientes y garantizar lectura de la pausa entre versiones. |
| 17 · `forms.document-retention` | Diaria con hora y zona tras reparto por organización. También manual y desactivado con confirmación. Advertir acumulación de documentos e informar atrasos por organización sin contenido privado. Al terminar la conservación impedir descarga y reapertura aun si el lote se detuvo. |
| 18 · `assistant.budget-alerts` | Fuera del calendario desde el 25/12/2026. Falta mostrar el evento de consumo y resultado del aviso del 80 % o 100 %. Dar visibilidad a inciertos y agotados sin repetir la tanda. |
| 19 · `assistant.retention` | Diaria con hora y zona tras migrar liberados en todas las copias. También manual y desactivado con confirmación. Se acumulan conversaciones y adjuntos. Siguen las bajas, el borrado de liberados y el umbral de 24 h para sueltos. |
| 20 · `assistant.snapshot-retention` | Intervalo entero 1–24 h, inicial 1, minuto 0–59 y zona. Mantener referencia UTC al cruzar medianoche. También manual y desactivado con confirmación de acumulación. Lectura caduca a las 24 h. Mantener 19 y 20 con módulo instalado aunque esté deshabilitado. Requiere permisos, vigencia y lotes comprobados. |

## Casos que faltan dibujar o ajustar

1. **D58 y D61 · 16.** Mantener automático. Fecha futura hasta 168 h desde el inicio continuo, sin reinicio al editar. Mostrar fin local y primer turno elegible, reanudar con motivo y revisión sin ejecutar. Confirmar expresamente cualquier ejecución durante la pausa sin alterar su fin. Si no se comprueba la política, conservar la pausa e informar la omisión. En el módulo, revisión auditada de agotados con permiso de su ámbito y sin copiar contenido. Un incierto exige conciliación.
2. **D21 · 2.** Gracia 7–90 días, inicial 30, hasta cinco avisos opcionales separados y anteriores al vencimiento. Validar anticipación al reducir. Hora local, canales verificados y estrategia. Bloquear los avisos de seguridad. Simular origen, estado, zona y métodos ficticios, omisiones y fechas. Para 01/12 15:00, correo principal y valores iniciales, aviso inmediato, recordatorios 24 y 30/12 10:00, vencimiento 31/12 15:00 y confirmación recién al completar. No adelantar bajas existentes.
3. **Impacto a demanda.** Comparar vigente y propuesto con corte de próxima pasada, o corte explícito sin próxima automática. Mostrar hora del cálculo, candidatos y adicionales, protegidos por motivo, compartidos y conteo acotado. Solo agregados, sin ejecutar ni enviar. La reducción requiere simulación vigente, aviso irreversible, confirmación, motivo y auditoría. Invalidar al editar o cambiar revisión u horario. Con conflicto, conservar borrador, releer y simular de nuevo.
   - **1 · D21** con `platform.settings.manage`, lectura con `platform.settings.read`, prueba reciente. De 30 a 7 días (rango 7–90), conservar cierres de 7 exactos e incluir los de 10. Distinguir total, conservados y candidatos.
   - **16 · D23** con `platform.settings.manage`. Técnicos 30–90 días, inicialmente 90, chat de Plataforma y máximo por organización separados. Impacto por tipo y organizaciones afectadas según plazos efectivos.
   - **17 · G088** con `platform.settings.manage`. Separar topes de propuestas y descartados o sin clasificar. Contar propuestas a descartar y documentos eliminables. La reapertura autorizada durante conservación invalida la selección. Distinguir conservación desde vencimiento o descarte manual. Liberar un vínculo no garantiza borrado físico.
   - **19 · F061** con `PlatformPermissions.Assistant.Configure`. Distinguir inactividad 1–30 días, inicialmente 30, guardadas protegidas, adjuntos y audios sueltos y vínculos liberados sin duplicar archivos.
   - **20 · D58** con administración de calendario. Comparar las dos próximas pasadas, operaciones a vaciar, documentos a eliminar y demora física. Confirmar el horario con motivo sin cambiar la vigencia lógica.
