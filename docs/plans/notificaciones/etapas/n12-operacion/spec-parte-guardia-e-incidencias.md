# N12 · Guardia, incidencias y cierre

**Estado:** pendiente · parte de la [spec](spec.md). Son las decisiones D1 y D2 del 20/12 y las pruebas del cierre del programa, sin cambios de fondo.

## Guardia de Plataforma

**D1 aprobada para N12.** E10 conserva el monitor y receptor de guardia independientes de la aplicación. Una caída total debe avisarse aunque fallen API, broker o campana. Ingerir solo cambio de nivel, servicio o familia, período, cobertura y recuperación acreditada. Deduplicar con la misma referencia de incidente al volver. La comunicación al cliente requiere evaluación separada de impacto y texto N5. Nunca exponer trazas, excepciones, IP, consultas, claves, contadores globales o nombres de otros clientes.

| Autoridad | Qué observar | Quién lo ve |
|---|---|---|
| `ScheduledJobDispatcher`, `ScheduledJobCatalogSync` | Omisión frente al calendario efectivo, error, atraso, recuperación, política pausada. Distinguir sin ejecución prevista de vencida y de medición ausente. | Operación. Consultar las tareas configurables y protegidas en [JP1](../../../trabajos-de-fondo/10-tareas-de-plataforma/plan.md). Separar la limpieza del job 10 de los avisos de credenciales que asume el Centro. En N7 respetar el circuito de chats en espera del job 11 sin otro disparo. |
| Jobs de cuenta, identidad, invitaciones, archivos, idempotencia, cuotas, lecturas y outbox | Baja, expiración, limpieza, retención o rescate incompleto. Incluir documentos Forms, historial y snapshots IA, mensajes y sesiones Flow, transporte JP4 cuando exista. | Guardia por incumplimiento sostenido. Ninguna alerta concede reejecutar, cancelar purga o explorar filas. |
| Procesos por evento o calendario de presupuesto, credencial, espera, plantillas, difusión, retiro Flow y rescates de turno o multimedia | Separar fallo del proceso de la alerta de negocio que intenta producir. Confirmar vigencia con el dueño por ciclo. | Salud agregada a guardia. Solo resultado propio al gestor o titular. |
| `DispatchMetrics`, `OutboxMetrics`, `OrganizationTurnMetrics`, `CacheMetrics` y HealthChecks | Atraso inmediato, fallos, rechazo, incertidumbre, saturación, pérdida de señal y recuperación por destino. PostgreSQL, Redis, RabbitMQ, correo, WhatsApp e IA. | Guardia y diagnóstico local saneado cuando exista impacto demostrado. |
| `ServiceDefaults/Extensions.cs` y monitor de E10 | OTLP condicional, API caída, 5xx, CPU, memoria, conexiones y gasto. Usar tabla de `docs/operations/auditoria-tecnica.md`, A16.3–4. | Guardia técnica. La existencia del exportador no demuestra receptor, alarmas ni despliegue. |

### Un caso de punta a punta

**Plataforma · D1.** La operadora elige 5xx de API con cobertura completa, umbral crítico de 5 % durante cinco minutos continuos conforme A16.3. Simula un pico breve, persistencia y recuperación. Publica con el control exigido. Al activar, agrupar por servicio y episodio y avisar a guardia vigente por el camino independiente E10, con reflejo en campana y correo solo si no duplica la obligación. Medir recepción crítica en hasta 120 segundos desde activación. «Servicio degradado · revisar operación» abre detalle protegido. Sin acuse al plazo configurado escalar al reemplazo autorizado. Sin muestras, indicar desconocido. Tras recuperación confirmada cerrar y cancelar pendientes. Si hubo impacto, preparar comunicado N5 para organizaciones afectadas y aprobarlo por separado.

## Centro de incidencias

**Recorrido vigente en el diseño.** Abrir campana → historial N1 con búsqueda, área, tipo, estado, guardados y cursor de fecha e ID → detalle → recurso. Priorizar pendientes vivos y completar con novedades. La entrada 51 sigue en historial. `GET /api/notifications/links/{ref}` exige ingreso y selección explícita del acceso sin adelantar asunto. Resolver destino interno y reautorizar allí. Mostrar fuente parcial sin inferir cierre. Guardar no prolonga retención. Descartar banda N11 no marca leído ni acusa.

**Tres perspectivas.** La incidencia agrupa hechos de un episodio. El comunicado N5 tiene audiencia, versiones y primer acuse único por organización e incidente sobre revisión vigente. Una actualización conserva el comprobante anterior sin simular lectura nueva. La campana muestra mi trabajo. N3 `…/automations/deliveries` y N12 `…/results/{id}/timeline` muestran obligación, canal, intento, destino enmascarado, fecha, motivo, evidencia y próximo paso. Distinguir preparado, suprimido, aceptado, entregado, rechazado, incierto y lectura acreditada. Un resultado técnico nunca resuelve el negocio.

**D2 aprobada.** Desde Operación o Resultados filtrar además por período, prioridad, origen, responsable, empresa autorizada, acuse y canal. Tomar o reasignar a alguien elegible, reconocer, abrir recurso, resolver allí y ver cierre confirmado. Si el responsable pierde permiso, liberar sin exponer contenido. Solo cerrar manualmente una incidencia puramente operativa con motivo y evidencia del dueño. Reaparición tras cierre abre otro episodio enlazado.

**Estados y responsabilidad.** Una incidencia nace abierta y sin asignar, salvo asignación autorizada por la regla. Confirmar recepción registra persona, instante y revisión. Tomar o asignar cambia el responsable y deja el caso en atención. Reasignar conserva la cronología. Si ya hay responsable, exigir permiso de reasignación y versión vigente. La condición de escalamiento distingue «sin acuse», «sin responsable» y «sin resolver». Silenciar una comunicación opcional no altera esos estados. El cierre del origen cancela los pasos pendientes, conserva lo ya aceptado y registra quién o qué lo confirmó. El acuse institucional N5 conserva su propia identidad. Para B2B aplicar Automations y acceso vivo al objeto incluso en la vista compartida. Para Plataforma limitar la proyección al ámbito operativo autorizado.

## Los diez casos del cierre

Preparar áreas, organizaciones, miembros, contactos con y sin cuenta, empresas y proveedores ficticios independientes. Cada escenario tiene una variación positiva y otra de exclusión. Las cantidades son datos de laboratorio, no límites incorporados al producto. No se envían pruebas masivas reales.

| Caso | Preparación y acción | Resultado a contrastar |
|---|---|---|
| 1 · Comunicado B2B | Seleccionar 5.000 organizaciones entre activas, suspendidas y cerradas. Una sin responsable, una dedicada en traslado y otra sin suscripción. Actualizar el incidente. | Objetivos únicos, estados explicables, acuse por organización. No incluir altas posteriores, miembros de otras organizaciones ni detalles privados en cobertura. Mantenimiento ordinario omitido durante suspensión. |
| 2 · Decisión en el plazo | Poner una demora ficticia de 48 h, avanzar el reloj y ejecutar Forms y escalamiento en dos réplicas en ambos órdenes. | El cierre primero descarta el aviso. La admisión primero obliga a revalidar antes de emitir. Lo ya aceptado se contabiliza una sola vez. |
| 3 · Campaña B2C | Preparar 100.000 contactos, cambiar un destino, retirar autorizaciones y simular caída, rebote, queja y señal tardía. | Corte materializado por páginas, exclusiones verificables y ningún alta tardía. Reserva y consumo por moneda. No usar el perfil de acceso como alternativa. |
| 4 · Propuesta e integración | Confirmar una campaña preparada por el Asistente. Con otra credencial modificar el segmento o una plantilla referenciada y repetir la solicitud. | La revisión aprobada no se modifica en el lugar. El nuevo contenido vuelve a autorización y el mandato original no ejecuta la ampliación. |
| 5 · Fuente remota | Consultar vencimientos por ambos túneles con posición estable. Cortar en la página dos, repetir registros y devolver una página truncada. | Sin históricos al crear línea base. Posición conservada al último lote completo, sin cierre por vacío técnico ni efecto repetido al volver. |
| 6 · Cambio de destino | Mudar una organización con obligaciones abiertas, aceptación sin respuesta y baja posterior al respaldo. Intentar escribir desde la versión vieja. | Barrera y generación rechazan escritura obsoleta. Reconciliar por identidad, impedir envíos inciertos y propagar retiros antes de abrir. |
| 7 · Una cuenta, cinco relaciones | Tres organizaciones laborales, dos relaciones como cliente. Cambiar de acceso con SSE abierto, caché caliente, un aviso guardado y una respuesta en vuelo. | Invalidación selectiva. Sin referencias del acceso anterior en título, contador, búsqueda, detalle o retorno. Nueva membresía no hereda el período anterior. |
| 8 · Escala | Modelar diez réplicas, provocar pérdida de Redis y desconectar el consumidor después de iniciar la entrega. Ejecutar solo en topología presupuestada. | Sin locks locales autoritativos. Diferenciar desconexión recuperable de terminación del host. Reponer señales sin repetir una llamada incierta ni agotar el pool común. |
| 9 · Suscripción | Suspender y cancelar con campañas, resúmenes y observaciones activas. Recibir una baja en ese intervalo y volver a contratar. | El núcleo sigue atendiendo preferencias y bajas. Solo vuelve lo retenido, en pausa. Revalidar credenciales, alcance y vigencia. Cero disparos históricos. |
| 10 · Extensión | Registrar Soporte ficticio, una respuesta pública y una interna. Simular dos versiones, un canal sin recibos y retirar la extensión. | Solo la respuesta autorizada produce hecho. Evaluador intacto, sin opción de lectura no soportada ni referencias duras al módulo. |

## Carga y fallos

La carga siguiente es sintética. Los límites de negocio se leen del panel de Plataforma. Los objetivos de latencia y capacidad se fijan con la línea base del entorno de despliegue y el presupuesto real de E10 antes de habilitar producción.

1. **Línea base.** Medir hechos por segundo, obligaciones por hecho, p50, p95 y p99 desde el vencimiento hasta la admisión, demora externa, edad máxima por organización, CPU, memoria, conexiones activas, locks, páginas y bytes. Separar hora pico de recuperación tras suspensión. Registrar la distribución y las exclusiones del cálculo.
2. **Vertical.** Una copia con recursos mínimos y máximos del entorno. Multiplicar destinatarios manteniendo igual tamaño de página. Inspeccionar el plan de consulta y compararlo con un historial diez veces mayor. La memoria de una vuelta y las lecturas de contexto dependen del lote, sin cargar la audiencia entera ni disparar una consulta por fila.
3. **Horizontal.** Dos réplicas y luego el máximo presupuestado, incluida convivencia de versiones. Encolar 600 ítems de Delta y uno de Bosque. Repetir un hecho 1.000 veces con varias claves HTTP. No debe haber efecto doble, bloqueo global por el proveedor lento ni agotamiento de conexiones. Comprobar avance de Bosque antes de vaciar Delta con turnos alternables.
4. **Calendario.** Probar fecha A → B → A, salto y repetición de hora, fin de mes, zona modificada, silencio nocturno, actualización de plantilla y decisión en el plazo exacto. Si gana el cierre, ninguna admisión nueva. Si gana el aviso, revalidar antes de salir y conservar aceptación real. Un período genera a lo sumo un resumen.
5. **Interrupciones.** Cortar antes y después de cada commit, después de enviar y antes de confirmar, con Redis caído, broker desconectado, credencial revocada y devolución tardía. Verificar monotonía del resultado, recuperación por clave y detención de alternativas en incertidumbre.
6. **Traslado.** Base compartida y dedicada, 3A interrumpido, versión anterior escribiendo al destino viejo, restauración y reanudación. Un destino en mantenimiento no consume intentos. Comprobar barrera, linaje, bajas, posiciones, efectos, SSO, SSE y claves de caché antes de abrir.
7. **Despliegue.** Expandir esquema por destino, desplegar lectores tolerantes y recién en el siguiente despliegue emitir tipos nuevos. Probar lectura antigua, desactivación del productor y drenaje antes de contraer. Si el presupuesto de emergencia se excede, detener admisión y conciliar. Nunca borrar una obligación pendiente para hacer pasar la prueba.

### Antes de habilitar

- **Con cuánto se mide:** 100, 1.000 y 10.000 organizaciones, con historial corto y de varios años. Una con un millón de obligaciones y otra con una sola.
- **Cuánto tarda en vaciarse una cola:** lo pendiente dividido por lo que sale menos lo que entra. Si sale menos de lo que entra, se frena lo de menor prioridad y no se promete una fecha.
- **Conexiones:** se suman los máximos de las dos versiones, las de afuera del pool, las escuchas, los locks y las de operación, contra el límite del servidor. Lo que da el perfil chico no vale para más copias.
- **Se acuerdan antes de probar** el tiempo de cada familia, cuánto dato se puede perder y en cuánto se vuelve.
- **No se habilita si** el atraso crece con carga sostenida, una organización chica no avanza, falta la reserva de los códigos de ingreso, alguien sin acceso sigue recibiendo, un recibo repetido cobra dos veces, lo dudoso sale por otro lado o el gasto se pasa del presupuesto.
