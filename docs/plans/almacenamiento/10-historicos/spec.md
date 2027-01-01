# E10-R · Históricos y capacidad (spec)

**Estado:** en curso · 2026-12-31 · Solo se implementan los controles de desarrollo R01–R02 del [plan](plan.md).

## Qué leer

1. [Ubicación H01](../10-almacenamiento-hibrido/inventario.md), [ADR 0081](../../../decisions/0081-almacenamiento-hibrido.md) y [convivencia](../../../decisions/0060-dos-versiones-conviven.md). Las bases dedicadas siguen en pausa.
2. [Retención actual](../../../architecture/limpiezas-y-retencion.md), [auditoría](../../../rules/auditoria.md), [privacidad](../../../rules/datos-personales.md), [archivos](../../../rules/archivos.md) y [aislamiento](../../../rules/multitenancy.md) determinan lo que se puede conservar o retirar.
3. [Persistencia](../../../rules/persistencia-ef.md), [paginado](../../../rules/paginado-y-busqueda.md), [rendimiento](../../../rules/rendimiento.md), [caché](../../../rules/cache.md) y [trabajos](../../../rules/trabajos-de-fondo.md). Copiar el alcance de StorageLocationTests, las medidas de ConstantQueryCountTests y el contrato de preguntas.mjs.
4. [Auditoría técnica](../../../operations/auditoria-tecnica.md) y [carga](../../../../scripts/carga/README.md) fijan los perfiles que ya tienen límites.

## Qué se construye

Cada plan explica cómo crecen sus escrituras y lecturas y qué se conserva. El revisor puede rastrear cada familia hasta el modelo y cada excepción hasta una tarea. Las preguntas se validan en local y en CI. El control mecánico comprueba forma y cobertura. La corrección del diseño, el tamaño de fila y el resultado de la medición se revisan con el cambio. Ningún detector acredita capacidad productiva.

## Pantallas

Sin pantallas nuevas. Mantener «Todo» y «Cargar más» en Auditoría y el contrato de reportes. Cualquier cambio de disponibilidad, permisos, totales o plazos requiere decisión de producto antes de implementar el tramo afectado.

## Contrato

El CLI conserva diez pasos y salidas 0 (sin bloqueos), 2 (incompleto) y 1 (uso incorrecto). Nuevo desarrollo incluye solo front, integraciones, consultas y canales. Los arreglos no crean planes. La migración de planes previos se hace al retomarlos. Al cierre se contrasta evidencia contra rutas y pruebas, sin declarar ejecutado lo derivado.

Sin cambios HTTP, mensajes ni cuotas. Se conservan versiones, permisos y 404 ajeno. Los controles se ejecutan sobre el árbol de trabajo, el índice o las revisiones que corresponden, sin leer conexiones ni datos de clientes.

## Datos

Sin tablas nuevas. Cruzar la autoridad física de H01 y la marca IGrowsWithoutBound con la evaluación por familia. Un candidato sin marca sigue visible hasta resolver su prueba, sin ocultarlo en otra lista de excepciones. Los controles no escriben en base, no precisan locks, Redis ni mensajería. Para las operaciones futuras rige [ADR 0084](../../../decisions/0084-ciclo-de-vida.md).

## Pasos

| # | Qué hace | Archivos | Copia de | Test |
|---|---|---|---|---|
| R01 | Contrastar modelo, índice y estrategia | inventario.md y crecimiento.md | H01 | StorageLocationTests |
| R02 | Validar al crear, retomar y cerrar. Revisar lectores | plantilla.md, alinear-etapas y reglas | preguntas.mjs y listados.mjs | premisas.test.mjs y listados.test.mjs |
| R03–R12 | Ensayar antes de activar cada mecanismo | [tareas y contratos](plan.md) | lectores, políticas y k6 existentes | aceptación por tarea |

Front conserva sus consumidores. Se prueba junto al back cuando cambie una consulta o un contrato. No hay compilación de interfaz nueva en R01–R02.

## Aceptación de contrato

### HR-01 · Plan nuevo

**Cambio.** Agregado

**Prueba.** Omitir la estrategia, luego justificar que solo cambia el color de un botón. Retomar un plan anterior y repetir el cierre sin evidencia.

**Resultado exigido.** Bloquear la omisión. Admitir la exclusión razonada y revisada. Conservar las respuestas anteriores y exigir comprobación antes de cerrar.

### HR-02 · Cobertura de datos

**Cambio.** Agregado

**Prueba.** Quitar una familia del inventario de prueba y materializar directamente una tabla creciente. Comparar con un caso clasificado y acotado.

**Resultado exigido.** Identificar las omisiones comprobables sin prohibir leer un catálogo cerrado. Mantener las excepciones actuales hasta corregir SQL y cliente.

## Acciones del asistente

| Operación y ruta | Acceso, dueño, módulo y permiso | Acción del asistente y confirmación | Lectura interna y reporte | WhatsApp empleado y cliente | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|---|
| Planificar, validar y revisar, sin HTTP | Colaborador del repositorio, sin identidad de producto | No, control interno de Git | Sin dataset de producto | No, sin relación con un usuario final | No, sin herramienta de ingeniería | HR-01 y HR-02, R01–R02 |
| Consultar o exportar un histórico, rutas vigentes | Titular o permiso del recurso, organización y empresa, módulo activo | Mantener operaciones habilitadas, confirmar efectos según contrato | READ ONLY, limitar tiempo, filas y costo | Solo operaciones autorizadas por canal, nunca heredar identidad | Mantener exclusiones y permisos del catálogo | Revocar entre pedido y descarga, R03/R08 |
| Archivar, restaurar o retirar, sin ruta nueva | Mantenimiento con alcance autorizado, sin privilegio global implícito | No, operación interna sin autorización conversacional | Solo métricas sin contenido | No, proceso interno | No, proceso interno | Reinicio, retención y auditoría R06–R07 |

## Premisas

Las diez respuestas por paso y su verificación viven en el [plan](plan.md). Las tareas futuras no se habilitan por aprobar esta especificación.

## Qué verificar al arrancar

Comparar inventario con el modelo actual, versión de cada lector, excepciones de paginado e índices, privacidad y límites contra el mismo corte. Revalidar aislamiento antes de descubrir, ejecutar y entregar, incluso tras cambiar de empresa, perder permisos, apagar el módulo o mover una organización.

## Decisiones tomadas

PostgreSQL compartido, controles sobre los circuitos existentes y adopción por mediciones. Ver [decisión](../../../decisions/0084-ciclo-de-vida.md).

## Fuera de esta etapa

Nuevos módulos de negocio, habilitar proveedores, cambiar las políticas aprobadas o imponer bases dedicadas.

## Cómo se cierra

R01–R02 requieren pruebas dirigidas, control del cambio y cierre de premisas. El primer despliegue verifica su propio subconjunto. El ensayo de una alternativa futura se cierra con medición y reversión reproducibles o descarte documentado. No ejecutar cargas reales desde el PR.

## Particionado

Crear un ensayo aislado con el mismo volumen, índices, rol restringido, distribución y estadísticas para la tabla actual y cada alternativa. Para series con consulta por rango UTC usar RANGE mensual, límites inclusivos al inicio y exclusivos al final. Probar semana solo si la partición mensual excede la ventana de mantenimiento. HASH por TenantId si mejora la distribución entre organizaciones, recordando que no divide una sola muy grande. Subparticionar por hash y tiempo únicamente si mejora el plan global tras contar particiones, planificación, locks e índices. Evitar una partición por organización.

- Verificar poda de particiones con parámetros reales y límites de zona convertidos a UTC. Comparar B-tree local por igualdad, rango y desempate con BRIN en series físicamente correlacionadas por fecha. Medir tamaño, falsos positivos, escrituras, planificación y lecturas por hoja. Ensayar búsquedas sin fecha y por ID siguiendo el registro de la [ADR 0084](../../../decisions/0084-ciclo-de-vida.md).
- Antes del corte verificar constraints, claves idempotentes globales, FK desde el estado vigente, token de concurrencia, mapeo EF, snapshot, RLS forzado, privilegios del padre y acceso directo a hojas denegado al rol de aplicación. Probar el mismo Id en dos períodos, cambios de fecha, referencia ajena y dos versiones escribiendo y leyendo.
- Trabajo de calendario exclusivo por destino con horizonte configurable. Crear hojas antes de recibir datos, cotejar límites, índices, permisos y espacio contra catálogo. Alertar por huecos, atraso o concentración. Ante hoja ausente, detener la transición, mantener el camino vigente o rechazar la escritura sin confirmar el evento y reintentar tras reparar. Probar llegada tardía.
- Migración futura aditiva en sombra. Cargar por lotes con punto de avance y capturar cambios concurrentes de ambas versiones sin doble escritura no atómica. Cerrar escrituras en el corte, drenar cambios, verificar integridad y cambiar lector y escritor juntos. Volver antes de abrir o sincronizar primero el delta inverso. Nunca desacoplar una partición con políticas mixtas, FK sin resolver o períodos aún disponibles. Ensayar restaurar y validar límites antes de adjuntarla.

## Archivo y recuperación

Política versionada por familia y, si está aprobado, organización. Registrar finalidad, dueño, evento que inicia el plazo, clases de datos, conservación mínima, vencimiento máximo, disponibilidad, excepción vigente, referencias, suspensiones y autoridad de baja. Si chocan obligaciones o falta autorización, impedir retiro y escalar el conflicto sin cambiar políticas. Respetar inmutabilidad, privacidad, reglas de adjuntos y plazos configurables de Plataforma.

```mermaid
flowchart TD
  A["Fijar alcance, versión y corte"] --> B["Copiar un lote a destino privado"]
  B --> C{"¿Concuerda la lectura del destino?"}
  C -->|No| D["Aislar intento y repetir desde el último punto"]
  D --> B
  C -->|Sí| E["Probar restauración y publicar el manifiesto"]
  E --> F{"¿Se permite retirar del origen?"}
  F -->|No| G["Conservar, registrar y revisar"]
  F -->|Sí| H["Retirar por lotes y conciliar"]
```

1. Reutilizar [trabajos por calendario y eventos](../../../rules/trabajos-de-fondo.md). Selección indexada, turnos entre organizaciones, señal y outbox para el trabajo nuevo. Identidad única por ámbito, familia, versión de política, corte y lote. Reclamo con vencimiento y generación que invalida al ejecutor anterior. Confirmar punto de avance y auditoría en transacciones cortas. Las llamadas al proveedor van afuera.
2. Seleccionar revisiones estables con marca de agua y desempate. Evitar que datos tardíos se pierdan por fecha de negocio. Registrar incorporaciones o cambios posteriores como delta, revalidar versión y omitir filas modificadas. Comprimir y cifrar objetos inmutables en área privada temporal, con esquema versionado. Reusar claves de lote en reintentos. Aislar fragmentos incompletos y reconciliar objetos sin vínculo.
3. Antes de publicar, releer y descifrar el destino, verificar inventario exacto de IDs y revisiones, cantidades, hashes de contenido canónico, rangos, totales y vínculos incluidos archivos. Probar restauración aislada. Ante diferencia o falta de clave, mantener original y alertar. Publicar mediante cambio atómico del manifiesto con control de versión. La copia sola nunca habilita lectura.
4. Cada lector fija generación y corte. Resolver una única fuente por segmento. Combinar por orden total con cursor opaco que liga filtros, ámbito y versión, deduplicar por identidad y revisión en el solapamiento, sin confundir dos revisiones válidas. Conservar generaciones activas hasta liberar lectores. Si la versión caducó, pedir reinicio explícito. No devolver una historia parcial como completa. Probar cambio durante paginación y caída antes y después de publicar.
5. Antes de retirar, revalidar autorizaciones, vigencia, bloqueo de conservación, referencias, cambios y lectores en vuelo. Separar copia, retiro del origen y eliminación definitiva. Para esta última aplicar también a derivados, manifiestos y objetos, registrar supresiones para restauraciones y respetar caducidad de respaldos. Reanudar tras falla sin repetir un efecto. Nunca borrar por haber agotado reintentos.
6. Recuperar en aislamiento, validar esquema y archivo, cruzar bajas y revocaciones desde el corte, conciliar versiones y adjuntos y volver a publicar atómicamente. Auditar actor técnico, alcance, corte, resultado y cantidades sin datos personales. Monitorizar cola, progreso, edad, discrepancias y reintentos. Usar alertas y procedimiento de [operación](../../../operations/runbook.md).

## Agregados y reportes

- Empezar con consulta acotada. Un contador transaccional solo si necesita exactitud inmediata y no crea una fila disputada. Para tableros repetidos usar resumen por organización, empresa y dimensiones autorizadas. Elegir hora para picos, día civil para tendencias y mes para años. Reagrupar solo medidas aditivas, recalcular distintos y proporciones desde su base. Una vista materializada sirve si refresco y obsolescencia caben en la ventana. Para grandes deltas, tabla incremental antes que refresco total.
- Guardar instante UTC y zona de organización aplicada al período. Probar días cortos y largos, cambios de zona y fronteras de mes. Acordar por informe corte y antigüedad máxima admitida. Medir retraso y declarar el corte. Si se excede, recalcular bajo presupuesto o dejar pendiente, nunca afirmar que está al día.
- Consumir eventos por RabbitMQ con identidad de efecto única por proyección, versión y ámbito. Confirmar recibo, cambio y avance juntos antes de reconocer. Ignorar duplicados, detectar saltos de secuencia y recomponer la ventana afectada ante desorden, corrección retroactiva, baja, cambio de empresa o anulación. Aplicar la cancelación sobre contribuciones previas sin reintroducir información borrada.
- Reconstruir otra generación por rangos autorizados, aplicar el delta hasta el corte y conciliar claves, cantidades e importes exactos por moneda con fuentes permitidas. No depender de eventos eliminados. Si la fuente no permite reconstruir, conservar una base autorizada o descartar el resumen. Intercambiar generación solo tras paridad. Mantener retorno a la anterior compatible con bajas.
- Aplicación, Asistente y MCP usan el mismo alcance semántico, presupuestos, permiso por dataset, topes de filas, grupos, tiempo, concurrencia y exportación. Una dimensión que mezcla permisos obliga a desagregar o denegar. Nada de SQL libre, paginación infinita por herramientas, reintentos que eludan cuotas o caché de otro ámbito. Verificar revocación aun tras producir el archivo.

## Observabilidad y capacidad

Muestrear deltas por intervalo y destino de estadísticas de PostgreSQL y telemetría existente. Usar estimaciones de filas y tamaños por tabla, TOAST, partición e índice. Registrar fecha de estadísticas, reinicios y ventanas faltantes. Crecimiento diario y acumulados mensuales y anuales por familia. Estimar por organización con contadores de escritura, muestra de bytes y tamaño de objetos, conciliar con totales fuera del tráfico. Contabilizar por separado réplicas, backups, WAL y recuperación. Sin COUNT global periódico.

Usar histogramas de duración por operación normalizada, p50/p95/p99, lecturas físicas, buffers, CPU, memoria, E/S, escrituras, WAL, conexiones y espera de pool, bloqueos, saturación, VACUUM, ANALYZE, tuplas muertas y estimación de bloat a confirmar en muestras. Agregar volumen archivado, tiempo de recuperación histórica, costo por organización y por mil solicitudes. Proyectar días hasta consumir margen como espacio utilizable menos reserva dividido por crecimiento neto diario positivo, mostrando bandas típica y pico. Ante tasa desconocida indicar falta de evidencia. Mantener etiquetas de baja cardinalidad, grupos de tamaño y ranking acotado protegido para diagnóstico. No exportar identificadores ni parámetros como etiquetas.

| Señal reproducida con perfil y corte iguales | Acción a comparar con la actual |
|---|---|
| SQL fuera de A11.4, N+1 o filas leídas que crecen para una página fija | Corregir consulta y proyección. Agregar o cambiar índice si baja lectura y el costo adicional de escritura respeta el perfil |
| Con consulta optimizada persiste incumplimiento o mantenimiento excede su ventana | Ensayar partición solo con poda o mantenimiento comprobablemente mejores y sin regresión de búsquedas por Id |
| Datos de baja frecuencia comprometen reserva o presupuesto | Comparar archivo contra ampliar almacenamiento. Exigir costo total menor y recuperación dentro del plazo acordado |
| CPU, memoria, disco o conexiones comprometen A11.4 o A16.4 | Dimensionar recursos después de corregir trabajo evitable. Probar réplica solo si domina lectura tolerante a demora y se mide el lag. Leer del primario tras escritura o ante autorización incierta |
| Analítica degrada rutas aun con resúmenes | Evaluar almacén analítico aislado con costo, réplica de bajas, permisos y reconciliación. Retirar desvío y volver al resumen si falla |
| Una organización hace fallar al grupo pequeño incluso tras turnos y cuotas | Comparar aislamiento de recursos y destino dedicado con el mismo escenario. Solo ante necesidad de cliente, reabrir H02–H10 y R09 |

## Ensayo reproducible

1. **R11a**. Ampliar el [generador y escenarios k6](../../../../scripts/carga/README.md) en laboratorio desechable. Rechazar un destino no aislado. Registrar versiones, semilla fija, instante y zona, distribución, bytes y vínculos por fila, índices, recursos, configuración y cuotas. Usar proveedores simulados y usuarios ficticios con permisos distintos. Datos recientes y diez años de profundidad. Generar también un oráculo independiente de IDs, totales y permisos.
2. **R11b**. Escalones por familia de 100 mil, 1 millón, 10 millones, 50 millones, 100 millones, 500 millones y 1.000 millones solo si el entorno lo permite. Para cada uno comparar distribución uniforme y sesgada entre muchas organizaciones pequeñas, medianas y una gigante. Registrar proporciones exactas y concentración. Mantener fija la página y variar la profundidad. Restaurar la misma semilla entre variantes. Hacer ANALYZE, medir en frío y caliente, repetir bajo idéntico perfil con y sin organización dominante.
3. **R11c**. Ejecutar bandeja, listado, webhook, ingreso y vecino-ruidoso. Agregar escritura y lectura simultáneas, primeras y últimas páginas, año anterior y rango completo autorizado, informe anual, exportación, consulta bajo API, IA y MCP concurrentes. Comparar conteos y planes actuales, con rol real, RLS y planificador normal. Usar EXPLAIN (ANALYZE, BUFFERS) solo en SELECT seguros de laboratorio y pg_stat_statements si está habilitado. Separar tiempos del cliente, SQL y espera. No inferir percentiles de un promedio.
4. **R11d/R12**. Mientras se escribe y pagina, interrumpir copia, publicación y recuperación. Simular caída de réplica, cola, objeto o Redis, reentrega, bloqueo, revocación y restauración anterior a una baja. Verificar un solo escritor, cero duplicados visibles, huecos, fugas, efectos repetidos o pérdidas de operaciones confirmadas al perder una réplica. Medir degradación por grupo respecto del control sin carga vecina.
5. **Aceptación**. Reutilizar [límites por perfil](../../../operations/auditoria-tecnica.md) y scripts/auditoria/limites.mjs. A11.4 SQL interactivo p95 hasta 100 ms y adquisición hasta 50 ms con su ocupación. A12.4 para el cliente. A16.4 con al menos 50 operadores, 30 % de margen y menos de 1 % de errores, incluidos costos. En vecino-ruidoso respetar metas de k6 para chicas y grande, p95 de 500 y 1.500 ms respectivamente y más de 99 % de comprobaciones correctas. Verificar alertas A16.3 y desastre A15.4 (RTO 60 minutos, RPO 5 minutos). La espera de acceso COLD es otra decisión. Para perfiles nuevos fijar presupuesto antes del ensayo, incluyendo degradación admisible. Sin presupuesto o sin muestra, dejar pendiente. Detener ante falla y no extrapolar el último escalón válido.

## Requisitos previos

Datos sintéticos, entorno aislado y perfil aprobado antes de R11. Aplicar la guía de migraciones a cualquier DDL posterior.
