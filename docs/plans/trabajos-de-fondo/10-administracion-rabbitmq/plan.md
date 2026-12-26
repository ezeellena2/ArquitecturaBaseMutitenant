# IMPORTANTE - ADMINISTRACIÓN RABBITMQ

**Estado:** pendiente · ARQ, 2026-12-20. Alcance aprobado para E10 local. Diseño en revisión, sin implementar. [Especificación](spec.md) · [Vista con datos ficticios](spec.md#vista-de-ejemplo) · [Área](../README.md) · [Hoja de ruta](../../plan-de-desarrollo.md).

**Primera entrega aprobada.** Ver qué función está detenida y qué evidencia falta sin poder alterar el trabajo. Cubrir los contratos instalados a nivel técnico y seguir hasta el efecto en Difusiones, Presupuesto de IA y Archivos donde haya evidencia. Una cola vacía puede coexistir con diez destinatarios pendientes. Resolver esa pregunta justifica construir la vista. Ningún desarrollo, gasto o cambio de infraestructura está autorizado por este plan.

## Alcance y costo

Estimación de ingeniería en jornadas-persona de ocho horas. Líneas propias netas nuevas o modificadas a mano, incluidos tests, sin generados, capturas, documentación ni código de jobs ya presupuestado. Sumar por alcance, sin descontar simultaneidad. Las esperas de aprobación, nube, redistribución y proveedores reales quedan aparte.

| Tramo pendiente | Entregable y dependencia | Jornadas | Líneas propias |
|---|---|---:|---:|
| P0 · K0/K1/D1 | Contrato, prueba de fuentes y validación de cinco pares de lectura en Estudio | 3–5 | 250–500 |
| P1 · B1/I1a | Catálogo, diagnóstico por copia y adaptador opcional de lectura, tras K1 | 4–6 | 700–1.200 |
| P1 · B2 | Consulta por caso y tres lectores, con referencias actuales, tras K1 | 5–8 | 1.000–1.700 |
| P1 · F1/V1 | Lista, detalle, navegación, pruebas y cierre, tras contrato y diseño | 5–8 | 950–1.600 |
| **Primera entrega P0 + P1** | **Solo lectura local** | **17–27** | **2.900–5.000** |
| P2 · B3/F2 | Revisión y conciliación con evidencia, previa, orden y seguimiento. Requiere P1 y recibo del dueño | 7–11 | 1.400–2.400 |
| P3 · B4/F3 | Recuperación individual de Archivos tras J9 y P2 | 5–8 | 900–1.600 |
| P4 · B5/F4 | Fuera del alcance aprobado. Pausa y reanudación para una función compatible tras P2 y ensayo de dos versiones | 6–10 | 1.200–2.000 |
| **Segunda entrega P2 + P3** | **Revisión, conciliación y recuperación selectiva de Archivos** | **12–19** | **2.300–4.000** |
| I1b · opcional | Historial técnico y alertas con infraestructura ya disponible de Auditoría | 2–4 | 150–400 |
| I2a · destino | Pruebas específicas del panel en E10 sobre entorno provisto por B11/B6 | 2–4 | 150–350 |

Total de las dos entregas aprobadas **29–46 jornadas y 5.200–9.000 líneas**. P4 llevaría el total a 35–56 jornadas y 6.400–11.000 líneas. No iniciar P4 sin una nueva decisión. Estimación por descomposición, confianza media en lectura y baja en acciones. P1 supone lecturas indexables y permisos de proyección acotados. Si falta un vínculo durable, indicar desconocido. Para agregar proyección y reconstrucción por origen estimar 3–6 jornadas y 500–1.000 líneas por dominio, solo cuando no lo cubra su job. Cada recuperador adicional requiere demostrar idempotencia y conciliación propias, estimar 3–7 jornadas y 500–1.200 líneas. No incluye reenvío de comunicaciones ni repetición de gastos de IA. Reestimar tras K0 sobre volumen y permisos reales.

## Forma de trabajo

Seguir [contrato primero y ejecución paralela](../../../guides/etapa-en-paralelo.md) y [conducción](../../../guides/conducir-una-etapa.md) por alcance autorizado. Primero diseño y contrato, después back y front en paralelo con dobles. TDD dirigido y build de solución o `tsc -b` y lint por tarea. Revisión conjunta con suites y detectores, arreglos dirigidos, revisión final y cierre «Código listo». Verificación del corte aparte. No activar P2–P4 por haber cerrado P1.

## Contrato

### K0 · Punto de partida

Corte local `4830a618b` más documentos en traslado. Verificación estática, sin conexión a servicios. No hay pantalla ni permiso específico de Colas en `PlatformPermissions`, `PlatformAuditController` o `src/layouts/navigation/platform.ts`. Configuración contiene vigencias de Outbox. [Tareas](../10-tareas-de-plataforma/plan.md) administra el calendario y [Mensajería](../10-mensajeria/plan.md) el transporte. [N12](../../notificaciones/etapas/n12-operacion/spec.md) ya proyecta acciones de comunicaciones. Este plan reúne el diagnóstico entre áreas y remite a esos contratos.

**Recuento reproducible.** Agrupar `QueuedMessageDefinition.For` de los seis contribuyentes por `Queue`, incluyendo el valor por defecto. Validar con [QueuedMessageCatalog](../../../../src/ArquitecturaBaseMultitenant.Infrastructure/Queues/QueuedMessageCatalog.cs), registros `AddQueuedMessageListener` y `AddQueuedMessageCopySwitch`. Repetir en K0 con el catálogo efectivo. Los números son una foto de control, nunca constantes de la pantalla.

| Origen | Familias y tipos declarados | Total |
|---|---|---:|
| Auth, Archivos y Mensajería | work 1, files 1, outbox 1 | 3 |
| WhatsApp | whatsapp 6, whatsappinbound 1, whatsappassistant 4, whatsapptranscription 1, work 2 | 14 |
| Formularios | forms 8, formpublications 1 | 9 |
| Asistente | assistant 2 | 2 |

Con todo instalado, **28 tipos, 10 familias**. Incluye contratos antiguos para drenaje. [DispatchHost](../../../../src/ArquitecturaBaseMultitenant.Infrastructure/Queues/DispatchHost.cs) arma nueve escuchas dedicadas y `work` en el corte local. Fuera de él parte de `files` y `AdditionalQueues`. [DispatchDevelopment](../../../../src/ArquitecturaBaseMultitenant.Infrastructure/Queues/DispatchDevelopment.cs) prepara diez `dispatch.*` quorum y diez `failed.*`. [DispatchSubscription](../../../../src/ArquitecturaBaseMultitenant.Infrastructure/Queues/DispatchSubscription.cs) declara en desarrollo/pruebas dos auxiliares `dispatch.work.whatsapp.check-waiting-notices` y `dispatch.work.whatsapp.resend-lost-flow-reply`. Si una copia no atiende ese tipo, confirma la copia a la auxiliar antes del acuse. Comparten `failed.work`. Total previsto **22 colas físicas**, sin afirmar que existan o tengan consumidores.

[LocalResources](../../../../src/ArquitecturaBaseMultitenant.AppHost/LocalResources.cs) pide `file-broker` con etiqueta 4.4. Versiones declaradas de [paquetes](../../../../Directory.Packages.props) RabbitMQ.Client 7.2.2 y Aspire.Hosting.RabbitMQ 13.6.5. Sin declaración explícita de panel ni plugin de métricas. [ServiceDefaults](../../../../src/ArquitecturaBaseMultitenant.ServiceDefaults/Extensions.cs) registra medidor Messaging, fuente Dispatch y exportación OTLP condicionada. [DispatchMetrics](../../../../src/ArquitecturaBaseMultitenant.Infrastructure/Queues/DispatchMetrics.cs) cuenta señales, tomas de titularidad, confirmaciones, reintentos, inválidos, desconexiones, relevos, reentregas, rechazos, fallas, diferidos y selecciones. Sin dimensión de cola. `owners` no mide titulares simultáneos. [RabbitMqHealthCheck](../../../../src/ArquitecturaBaseMultitenant.Infrastructure/Queues/RabbitMqHealthCheck.cs) compara suscripciones locales activas y esperadas o canal de publicación si no espera ninguna. No acredita progreso, auxiliares ni salud del conjunto.

[DispatchMessageQueue](../../../../src/ArquitecturaBaseMultitenant.Infrastructure/Queues/DispatchMessageQueue.cs) usa `messaging.route_message` o `route_files`. [DispatchPublisher](../../../../src/ArquitecturaBaseMultitenant.Infrastructure/Queues/DispatchPublisher.cs) escucha antes de drenar, toma turno por origen y página de hasta 64. [DispatchWire](../../../../src/ArquitecturaBaseMultitenant.Infrastructure/Queues/DispatchWire.cs) envía ID de 16 bytes, contrato, linaje y demora opcional `x-opt-delivery-time`. [DispatchReceiver](../../../../src/ArquitecturaBaseMultitenant.Infrastructure/Queues/DispatchReceiver.cs) reclama y cierra por token y revisión. Ningún contador identifica por sí solo un incidente. El receptor inicia una traza de consumidor cuando hay escucha de actividades. La confirmación contada en el publicador no identifica de forma durable la copia que publicó. Mostrar el servicio responsable y dejar la réplica como desconocida si falta traza. Ver [recorridos](spec.md#tres-recorridos-reales).

### K1 · Alternativas y contrato a congelar

Aplicar al mismo caso D42 vencido con una salida incierta. En orden de preferencia por responsabilidad:

| Opción y fuente oficial | Qué resuelve y qué pierde | Operación, soporte y costo marginal |
|---|---|---|
| [Aspire](https://aspire.dev/dashboard/configuration/) ya usado | Recursos locales, logs, trazas y métricas instrumentadas. Memoria limitada, sin historial durable ni resultado por destinatario garantizado | Reutilizar en desarrollo, sin otro servidor. Acceso técnico privado. Depende de instrumentación y retención del proceso |
| [Panel nativo 4.4](https://www.rabbitmq.com/docs/management) | Inspección puntual de conexiones, canales, consumidores y colas. Historial corto. Tiene controles destructivos y desconoce la campaña | Para infraestructura en red privada con cuentas separadas. Plugin mantenido con el broker, estadísticas consumen CPU y RAM. Evitar incrustarlo o dar acceso al operador funcional |
| [API HTTP 4.4](https://www.rabbitmq.com/docs/http-api-reference) | Inventario y muestras actuales para cruzar con lo esperado. No correlaciona miembros ni confirma entrega | Adaptador opcional de servidor solo GET. Depende del plugin, versión, red y permisos. Validar costo con muchas colas. Sin él mantener lectura parcial |
| [Prometheus y Grafana 4.4](https://www.rabbitmq.com/docs/prometheus) y [monitoreo](https://www.rabbitmq.com/docs/monitoring) | Series, saturación, tendencias y alertas. Tampoco distinguen aceptación y entrega. Evitar series por operación | Reusar laboratorio de [Auditoría](../../auditoria/plan.md) donde esté disponible. En destino comparar servicios gestionados con operación propia, parches, disco, respaldo y guardia. PromQL y paneles portables, identidad y alertas del proveedor requieren adaptación |
| Plataforma mínima | Vincula causa de negocio, último efecto, acceso y siguiente paso. Sin reconstruir métricas ausentes ni implementar una consola del broker | Equipo de Plataforma mantiene contrato y controles. Cada módulo provee sus lectores. Más desarrollo, sin servicio nuevo obligatorio ni dependencia de Azure |

**Elección.** Diagnóstico local con Aspire y vista funcional. Solo monitoreo técnico ahorra el panel pero deja la correlación, el aislamiento y la conciliación en manos de soporte. [Confirmaciones de RabbitMQ](https://www.rabbitmq.com/docs/confirms) y [quorum](https://www.rabbitmq.com/docs/quorum-queues) no prueban recepción humana. Descartar CDC del contenido, réplica de todos los eventos y servicio separado por costo, datos sensibles y doble autoridad. Evaluar aislamiento del colector solo ante saturación medida o segregación de red obligatoria.

**Costo operativo.** P1 sin plugins nuevos tiene cero servicios adicionales previstos, más CPU, índices, lecturas y almacenamiento a medir. Para series locales medir memoria, CPU, disco de [Prometheus](https://prometheus.io/docs/prometheus/latest/storage/) y paneles, con y sin recolección. Ejemplo hipotético de 300 series totales a 30 s durante 30 días, 25,92 millones de muestras. En [Azure Monitor](https://azure.microsoft.com/en-us/pricing/details/monitor/) multiplicar 2,592 por tarifa de diez millones ingeridas y sumar consultas procesadas, colector, red y alertas. [Managed Grafana](https://azure.microsoft.com/en-us/pricing/details/managed-grafana/) suma plan, horas y usuarios activos aplicables. Cotizar región y moneda en B11 frente a capacidad existente. Ejemplo de comparación local, 300 series × 2.880 muestras diarias por serie. Validar tamaño real en disco y consumo del colector, sin convertir el ejemplo en una cotización. Descartar ampliación si supera el presupuesto total ideal USD 100, máximo USD 150 sin una decisión sobre el desvío. Verificar inventario, licencias y [condiciones de Grafana](https://grafana.com/licensing/) antes de distribuir.

**Entregable de K1.** Congelar [rutas, errores y ejemplos](spec.md#contrato) por fase, OpenAPI y dobles. Versionar la descripción desde `QueuedMessageDefinition` y sus contribuyentes con clave funcional estable, recursos es/en, responsable, unidad, módulo, vínculo opcional a tarea/lector, estado histórico y capacidades declaradas. Las políticas de reintento, interrupción, turno y habilitación se leen de su registro. Nunca duplicarlas en React. Contrato sin lector aparece como «solo transporte». Prueba de arranque y arquitectura rechaza identidad repetida, dueño ausente o escucha imposible. Mantener familia compartida para trabajo breve compatible en concurrencia, orden, permisos y latencia. Dedicada solo ante saturación, dependencia lenta, aislamiento o escala independiente probada y presupuesto de conexiones. No crear colas por organización.

> Contrato · Recontá catálogo y permisos, contrastá K0 con la instalación y las reglas. Cerrá K1 con ejemplos completos, parciales y conflictos, matriz, cuotas y dobles. No autorices las fases posteriores ni agregues dependencias.

## Back

Rutas relativas a `src/ArquitecturaBaseMultitenant.` y `tests/`. Aplicar [capas](../../../rules/capas-y-flujo.md), [HTTP](../../../rules/api-http.md), [paginado](../../../rules/paginado-y-busqueda.md), [rendimiento](../../../rules/rendimiento.md) y [logs](../../../rules/logs.md). Todas requieren revisión adversarial de permisos, datos y aislamiento. B3–B5 también de efectos.

| Tarea | Archivos y modelo real | Prueba dirigida y fallo que bloquea |
|---|---|---|
| B1 · R1–R2 | `Domain/Authorization/PlatformPermissions.cs`, recursos, `Application/Models/Messaging/QueuedMessageDefinition.cs`, `Infrastructure/Queues/`, nuevos `PlatformDispatchController`, `IPlatformDispatchService` y servicio siguiendo `Api/Controllers/Platform/PlatformAuditController.cs` y `Application/Services/Platform/PlatformAuditService.cs` | Extender `QueuedMessageContractTests`, `QueuedMessageCopySwitchTests`, `DispatchHealthTests`, `PlatformPermissionAssignmentTests` y `ResourceParityTests`. Alta automática, permiso individual y ausencia de secretos |
| B2 · R3–R4 | Puerto en `Application/Interfaces/Persistence` y lectores por dueño en `Infrastructure/Persistence/Readers`. Seguir `DispatchSql.cs` solo para identidad e índices, `WhatsAppBroadcastSettlementWriter.cs`, `AssistantBudgetNotifier.cs` y `StoredFileCleanupService.cs` para efectos. Módulos opcionales por contribución, sin referencias del núcleo | Nuevos `PlatformDispatchReadTests` y extensión de `WhatsAppBroadcastTests`, `AssistantBudgetOutboxValidityTests` y `StoredFileLifecycleTests`. Cursor estable, huecos de retención, lote parcial, dos ámbitos |
| B3 · A0–A2/A6 | Órdenes, versión y auditoría en `Application/Services/Platform` y persistencia aditiva por destino. Copiar controles de `PlatformSettingsService.cs` y cierre por token de `OutboxDispatchService.cs`. [Guardado](../../../rules/guardado.md), [concurrencia](../../../rules/concurrencia.md), [idempotencia](../../../rules/idempotencia.md) | `PlatformDispatchOrderTests` nuevo. Evidencia falsa, clave repetida, permiso revocado y aceptación sin respuesta. Sin recibo verificable solo revisión |
| B4 · A3 | Adaptador en `Application/Services/Files` sobre `StoredFileCleanupService.cs` y liberación de `StoredFileWriter.cs`. Tras J9, solicitar al dueño nueva revisión vinculada al fallo elegible. Sin modificar evento anterior | `StoredFileLifecycleTests` y `DispatchCutoverTests`. Lote de 100, original sin miniatura, cancelación y reentrega. Bloquear ante miembro activo |
| B5 · A4–A5 | Barrera del dueño y continuación transaccional en su servicio. Modelo de turnos de `Infrastructure/Queues/QueuedMessageRunner.cs` y `dispatch.turn_reservations`. Primera candidata, borrados diferibles de Archivos sin obligaciones legales urgentes | `DispatchTurnHandoffTests` y nuevos `DispatchPauseTests`. Competencia, expiración, límites de acumulación, continuidad y versión antigua. Descartar la pausa si no puede recuperarse sola |

B3–B5 usan [migración compatible](../../../guides/migracion.md), `[Idempotent]` en órdenes y control único durable adicional. Órdenes locales síncronas cuando alcance una transacción. Para trabajo diferido usar `IMessageQueue` y señal después del commit, familia del dueño para recuperar, `work` solo para coordinación breve. No implementar consultas externas largas en `work`. Sin temporizador para redescubrir órdenes.

> Back · Implementá solo las filas de la fase habilitada. Usá los servicios del dueño, probá doble entrega, exclusiones y revocación antes del efecto. Medí consultas y conexiones sin activar proveedores reales.

## Infraestructura e indicadores

**I1a.** Servidor con destino cerrado, red privada, TLS y secreto rotado fuera del repo. Identidad distinta del publicador, sin permisos de configurar, publicar o consumir. Limitar vhost y caminos de lectura en el borde, probar denegación efectiva, sin proxy arbitrario. Si el plugin exige privilegios excesivos, dejarlo desconectado. La disponibilidad del panel jamás condiciona el despacho.

| Indicador y unidad | Fuente, frecuencia y costo propuesto | Alcance y límite |
|---|---|---|
| Contratos, paralelismo, escuchas y desactivación | Catálogo, opciones y eventos de suscripción, en memoria al arrancar o cambiar conexión. Cero SQL adicional | Por copia y familia. Comparar con manifiesto de despliegue. Falta de réplica observada no prueba apagado voluntario |
| Publicaciones, reintentos, rechazos, reentregas, caídas y latencia | Contadores actuales por operación, duración nueva por histograma, deltas OTLP por intervalo. I1b a 30 s como hipótesis. Sin SQL | Por servicio y familia solo al instrumentarla. Reinicio corta la serie. No usar intentos como casos |
| Listos, sin acuse, fallidos físicos, estado y tipo | HTTP `GET /api/queues/{vhost}` paginado con `disable_stats=true` y `enable_queue_totals=true`. Una página por acción y detalle puntual por cola para consumidores cuando exista ese campo | Por vhost y cola. Validar campos en 4.4. Sin inspección de mensajes. No restar totales para inferir diferidos |
| Tendencias, velocidad y consumidores | I1b opcional `/metrics/detailed` por nodo con vhost y familias `queue_coarse_metrics` y `queue_consumer_count`, cada 30 s. Medir bytes y tiempo | Solo colas conocidas, evitar sumar copias del mismo dato. Distinguir serie ausente de cero |
| Ruta, publicación pendiente, cuarentena, demora y reserva | `dispatch.routes`, eventos y efectos por origen. Consulta explícita al abrir o actualizar. Una página indexada y cabecera, sin contar toda la tabla | Por destino y ámbito. Separar `retry_at` del publicador, entrega mínima y `not_before`. Antigüedad desde elegibilidad, última evidencia, intentos y causa saneada |
| Vencidos, aceptados, inciertos, parciales y próxima acción | Outbox, observadores y registros del dueño al abrir la sección. Lectura por lote de referencias, sin consulta por fila ni petición al proveedor | Por caso y miembro. No deducir gasto, alcance ni destinatarios de una señal |
| Incidente y consumo | Enlaces autorizados a N12, uso del módulo y Auditoría. Sin precarga ni refresco | Por ámbito y período de la fuente. Sin replicar historial ni facturación |

**Cruce.** Comparar topología prevista, `messaging.route_message` y `route_files`, rutas activas, linaje y generación, manifiesto de versiones y muestra observada. Revisar destino de fallidos, tipo quorum y ruta por nombre en exchange predeterminado. Marcar «desactivado» solo con configuración explícita, «sin consumidor» si esperado y cero observado, «sin datos» si falta evidencia. Comparar auxiliares aparte del estado de `work`. `ProcessesInbound` condiciona las cuatro escuchas de WhatsApp y ambos interruptores de `work`. Detectar también `FileWorkerEnabled`, `DrainInBackground` y los interruptores de Formularios. Agregar réplicas mediante telemetría o inventario del despliegue. Sin ellos rotular «esta copia». Inventario parcial no prueba ausencia. Una cola sobrante puede ser de drenaje o módulo retirado. Confirmar propietario y versiones antes de alertar, nunca eliminarla.

**Presupuesto.** Dos réplicas completas y un origen, hasta 20 conexiones AMQP de escucha, 40 canales de suscripción y hasta dos conexiones adicionales de publicación. Las auxiliares reutilizan canales. PostgreSQL mantiene dos sesiones directas del publicador más dos pools de receptor de máximo uno cada uno según `DatabaseConnections.DispatchReceiver`. Sumar pools de API, calendario, salud, migración y solapamiento real en B11. El panel agrega cero sesiones permanentes de PostgreSQL y cero conexiones AMQP. Una conexión del pool de aplicación por petición a la vez, liberada antes de HTTP. Objetivo incremental de dos consultas de negocio por página y tres por detalle, medir aparte autenticación, ámbito y auditoría. Sin consulta por cola. Validar planes e índices `ix_dispatch_fresh` y `ix_dispatch_retry`. No asumir que sirven para filtrar por función. Probar índice parcial por destino, ámbito, estado, fecha e ID antes de agregarlo.

**I1b/I2a.** Nada de sondeo SQL, ni desde salud, alertas o navegador. No refrescar por foco, intervalo o reconexión automática de la vista. Recolección técnica independiente con etiquetas cerradas, nunca usuario, organización, evento, excepción o referencia. Para alertar sin tráfico usar series de progreso y observaciones de vencimientos registradas al producir, reclamar y cerrar. Un agregado de operaciones terminadas no detecta el último trabajo detenido. Ensayar reloj de métricas sobre una fecha conocida, sin consultar tablas. Si reinicio o pérdida de señales impiden reconstruirla, declarar cobertura incompleta y no certificar A16 hasta resolver la detección. Diagnóstico indexado a demanda.

> Infraestructura · Relevá permisos, instrumentación y presupuesto en una copia autorizada. Probá el adaptador con doble y sin plugin. Reservá operación real, credenciales, alertas y restauración para [B11/B6 e I1–I2](../../despliegue/10-despliegue/plan.md).

## Front

**D1 · Diseño en revisión.** Siete pares editables en `docs/design/estudio/ARQ-Trabajos/canvas.json` del front y dos recorridos `arq-escritorio` y `arq-telefono`. Ver [estados y fuentes](spec.md#pantallas). Partir de T22R-Tareas para diagnóstico y NA-Operacion/NA-Operativa para retorno a la incidencia. Aplicar V1E, V7H, menú MN, lista compacta y comparación A21 según la intención. Mostrar primero estado, responsable y salida. Reservar nombres técnicos para detalle. Probar cuatro marcas, 1440 × 900, 390 × 844, adaptación a 768 y 320, estados excepcionales y navegación por teclado. Registrar recorrido y aprobación humana por par antes de implementar. D1 cubre lectura y una simulación separada de la segunda entrega. No incluye controles de P4. El boceto de esta spec no constituye tablero aprobado.

| Tarea | Archivos del front y referencia | Prueba |
|---|---|---|
| F1 · R1–R4 | `src/layouts/navigation/platform.ts`, `src/areas/platform/dispatch/{api,pages,components}` y locales es/en. Copiar `src/areas/platform/audit/pages/SecurityAuditPage.tsx` y `api/securityEvents.ts` con `Page`, `FilterBar`, `CursorTable`, `ListCard` y `DetailGrid` | MSW y `DispatchPage.test.tsx` nuevo, filtros, fechas, teclado, retorno, contraste, sin plugin, sin acceso, permiso retirado, caché limpia y 20 navegaciones sin solicitudes en reposo |
| F2 · A0–A2/A6 | Mismo cliente tipado y detalle. Referencia `src/areas/platform/settings/pages/PlatformSettingsPage.tsx` y `PlatformSettingsRateLimits.test.tsx` | Previa, confirmación, caducidad, 409 sin perder selección, lector sin controles y respuesta perdida |
| F3 · A3 | Selección de miembros y resumen de excluidos en el detalle de F2 | Doble clic, cero elegibles, parcial y cancelación |
| F4 · A4–A5 | Estado de pausa, reservas y acumulación sobre el mismo detalle de F2 | Dos versiones, reanudación y retorno a la misma ficha |

> Front · Usá el contrato generado, los dobles y los pares aprobados de la fase. Ocultá destinos sin autorización. Probá que abrir, volver y cerrar no lancen acciones ni consultas recurrentes.

## IA, reportes y MCP

Aplicar [matriz](spec.md#acciones-del-asistente), [ADR 0068](../../../decisions/0068-acciones-del-asistente.md) y [ADR 0074](../../../decisions/0074-ia-integral-reportes-y-mcp.md). B1–B5 comprueban que ningún controlador nuevo se ofrezca por Inicio, voz, WhatsApp, `IAssistantActionSource`, `IReadCapabilitySource`, `IReportDatasetSource` o `McpCapabilityCatalog`. Exigir prueba negativa de descubrimiento, ejecución y entrega con credenciales vigentes y revocadas, además de `CapabilityCoverageTests` y `McpDocumentationTests`. Conservar las capacidades de negocio existentes con sus propios permisos.

## Revisión y cierre

**Brecha del programa.** La clave propuesta ARQ no está registrada en `scripts/arneses/coordinador/programa.mjs`. `porSpec` no reconoce esta ruta. K0 debe incorporar el par con dependencias reales en el programa antes de acreditar la etapa. Extender `programa.test.mjs` y `alinear-etapas/escenarios.test.mjs` con descubrimiento, escenario omitido y referencia rota. Comprobar las dos direcciones. El detector de escenarios sí lee los cuatro casos por ruta y sus tareas, incluso antes del registro. No acredita la etapa.

Probar objetivos con una organización concentrando el 90 % de las entregas. Si bloquea al resto, ajustar turnos y capacidad antes de separar una cola. Revisar fugas por agregados, referencias cruzadas, lectores con privilegios excesivos, acciones con versiones mixtas, ocupación de conexiones y retirada de módulo. Actualizar ficha de Plataforma, [manual](../../../manual/plataforma/auditoria.mdx), QA, guía operativa y permisos al implementar. Verificar publicación de documentación en el cierre autorizado y trasladar verificación pendiente al backlog.

## Verificación de la etapa

| Caso | Tareas responsables |
|---|---|
| [ARQ-01](spec.md#arq-01--separación) | K1, B1–B5 y F1–F4 por fase |
| [ARQ-02](spec.md#arq-02--diagnóstico) | B1, B2, F1, I1a y V1 |
| [ARQ-03](spec.md#arq-03--continuidad) | B2–B4, I1a, I2a y V1 |
| [ARQ-04](spec.md#arq-04--intervención) | B3–B5, F2–F4 e I2a |

**V1.** Copia aislada, datos sintéticos, dos organizaciones con dos empresas, plataforma y dos réplicas sin afinidad. Ejecutar `DispatchTransportTests`, `DispatchHandoverTests`, `DispatchReceiverTests` y `DispatchInterruptionTests` ampliados. Cortar canal antes del acuse, perder primario de Redis, reiniciar una copia y reconstruir suscripciones. Verificar PostgreSQL como autoridad, límites compartidos recuperados, una organización saturada y otra con progreso. Con broker reemplazado, aislar el anterior y detener transportes del origen. Solo procedimiento de [base de datos](../../../despliegue/base-de-datos.md) por responsable autorizado. Un evento confirmado sin efecto no vuelve solo a selección. Sin linaje íntegro prohibir reemisión. Probar restauración sin otros cambios ni nuevas altas. Repetir retirada del módulo en base vacía, sin dependencia del núcleo.

**Medición previa a aceptar.** Mismo corte y semilla, control sin panel y comparación cerrado, abierto inactivo y uso activo, ventanas de 10 y 35 minutos. Cargar 100 organizaciones, 1.000 entregas con reentregas, demoras largas, fallos parciales y 50 operadores. Medir diferencias de consultas por origen con `pg_stat_statements`, esperas, planes, sesiones, canales, tráfico HTTP, memoria y caudal. Cero consultas periódicas adicionales con panel abierto inactivo o cerrado. Aislar el piso existente de Hangfire. Separar medición técnica de la carga funcional.

Auditoría compara [límites A04, A11, A12, A15 y A16](../../../operations/auditoria-tecnica.md#límites-aprobados) con control y candidato. SQL interactivo P95 ≤100 ms, conexión ≤50 ms, ocupación media ≤70 % y ≤85 % en 60 s, dos conexiones libres en B1ms. Filtro P95 ≤750 ms y retorno ≤1 s. Margen ≥30 %, errores <1 %, costo por mil pedidos. Alertar a 30/120 s de pendiente inmediato y 1/5 fallidos en cinco minutos, verificar recuperación y aviso crítico en ≤120 s. RTO ≤60 min, RPO ≤5 min y ninguna operación confirmada perdida al caer una réplica. Bloquear salida si falla o falta evidencia. En I1–I2 repetir en destino y versiones solapadas con autorización.

**Pantallas.** Al programar, crear `scripts/test-e2e-real-dispatch.mjs` y `scripts/recorrido-usuario-dispatch.mjs`. Vincular los recorridos existentes `docs/design/recorridos/arq-{escritorio,telefono}.json` a galería y verificación tras aprobar los pares. Recorrer filtro → caso → miembro → retorno y en fases posteriores previa → conflicto → nueva consulta → resultado. Proveedores simulados. Validación real separada y autorizada.

## Relación con otras etapas

**Usa de las anteriores.** Transporte local y dominio instalado. JP, J9, J12, J18, [J19](../10-tareas-de-plataforma/job-19-retencion-del-asistente.md) y N12 conservan sus entregables. Comprobar y conectar cada capacidad solo al estar disponible.

**Deja para las siguientes.** Evidencia y presupuesto para B11, B6, B13, I1–I2 y Auditoría. Sin alterar el orden aprobado.

**Reversión.** Deshabilitar órdenes, terminar o conciliar las en curso y mantener barreras hasta reanudación explícita con versión compatible. Impedir volver a una versión que ignore pausas. Después retirar navegación y lector opcional, conservar esquema aditivo, historial, deduplicación y consumidores compatibles hasta drenar. No purgar, restaurar un productor viejo en paralelo ni correr scripts privilegiados desde la API.

## Cambios al contrato

## Decisiones de producto · 20/12/2026

1. **Lectura aprobada.** Trabajos → Colas con Difusiones, Presupuesto de IA y Archivos, detalle por caso y diagnóstico técnico desplegable.
2. **Visibilidad aprobada.** Resumen técnico global y detalle de una sola organización o ámbito de Plataforma autorizado por vez.
3. **Intervenciones aprobadas para la segunda entrega.** Revisión, conciliación y recuperación selectiva de Archivos. Pausar y reanudar sigue pendiente de decisión. La aprobación del alcance no implica aprobación visual ni permiso para programar.
