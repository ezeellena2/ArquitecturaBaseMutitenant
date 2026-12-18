# P1 · Conversación y catálogo común · Especificación

**Estado:** pendiente · propuesta de diseño. [Plan](../2026-12-18-ia-p1-capacidades.md) · [Plan maestro](../2026-12-18-ia-plan-maestro.md).

## Qué leer ✓

[Asistente](../../features/asistente.md), [acciones](../../features/asistente-acciones.md), [turnos](../../features/asistente-turnos.md) y [ejecución](ia-empresas-parte-ejecucion.md). Aplicar el contrato común del maestro y la [guía de desarrollo](../../guides/nuevo-desarrollo.md).

## Qué se construye

Conversar con naturalidad y agregar funciones sin reprogramar el asistente.

Las fuentes IReadCapabilitySource, IReportDatasetSource e IAssistantActionSource existen. KAN-335 cubre reportes y KAN-341 el ingreso técnico. El archivo qualified-actions.json está vacío en el corte auditado. El catálogo filtra por modelo. La quinta petición de herramientas puede terminar en ProviderUnavailable aunque se agotó el turno. Fail y FailByProvider tienen efectos distintos. H-01, H-02, H-07 y H-08.

## Pantallas ✓

Inicio conserva hilo, tarjetas, acciones, fuentes, tablas, paginado, audio y recuperación. Reusar AssistantWorkspace y AssistantThread. En Internos mostrar solo las empresas elegibles y cómo cambiar. ConversarMCP y DetalleUsoMCP se integran con P2 y P5.

Guías de escritorio y teléfono en el [inventario de diseño](../2026-12-18-ia-plan-maestro.md#inventario-de-diseño) · empleado, flujoorg, flujoplat, agente.

## Contrato ✓

Mantener conversaciones, mensajes, propuestas y confirmación por la API del área. La selección interna toma actor validado, acceso, empresa, canal, asistente, versión de política y pregunta. Cada resultado tiene identificador opaco ligado a origen, operación y revisión, descripción localizada, argumentos tipados, permiso, costo y ejecutor. El modelo nunca fija identidad, destino ni credenciales.

En cada turno devolver respuesta, pedido de aclaración, derivación, propuesta pendiente o límite explícito con criterios y origen permitidos. Distinguir Assistant.Turn.StepLimitReached de indisponibilidad. Contar título, llamadas fallidas y reintentos dentro del presupuesto. Reservar síntesis sin herramientas si alcanza. Al agotarse, informar lo pendiente y ofrecer reformulación.

**Caso de extensibilidad.** En el circuito de `POST assistant/conversations/{id}/messages`, registrar una lectura sintética nueva con los metadatos de su módulo. Verificar que aparece en Inicio y en el catálogo de los canales autorizados, queda ausente en los demás y desaparece al deshabilitar el módulo. Un cliente externo usa `tools/list` y `tools/call` cuando corresponda. Inicio y WhatsApp resuelven el mismo servicio en proceso, sin llamada HTTP al propio `/mcp`. Si dos conectores ofrecen «buscar usuarios», aclarar origen antes de mandar argumentos.

## Datos ✓

Reutilizar conversación, turno, propuesta, catálogo y registro de consumo. Separar correlación por acceso, canal, actor y empresa. Invalidar selección ante baja o nueva revisión. La evidencia de terceros dura como máximo el turno según P2. La caché nunca concede permisos.

## Pasos ✓

1. Saludar o aclarar sin herramientas. Contestar hechos desde fuente confirmada. Entender audio con el circuito vigente o pedir texto si falta información. Derivar ante pedido humano. No inferir precios, horarios ni resultados.
2. Resolver identidad y empresa antes de descubrir. Si Internos admite varias, pedir elección autenticada. Si se cambia de empresa, descartar contexto operativo, resultados y propuestas anteriores. En Clientes solo datos públicos o capacidades de titular de P4.
3. Filtrar por módulo, permisos, canal, origen y revisión. Con pocos candidatos ofrecer solo sus esquemas. Con muchos, buscar localmente por nombre, etiquetas y sinónimos es/en y traer esquemas bajo demanda. Medir aciertos, tokens y latencia con 5, 20 y 200 herramientas y nombres iguales. Pedir aclaración entre orígenes equivalentes. Escalar la búsqueda solo si falla la medición.
4. Ejecutar lecturas locales en el alcance de solo lectura vigente. Para red, preparar una autorización breve, liberar transacción y conexión, exigir RequireNoTransaction, ejecutar por puerto separado y revalidar antes de incorporar evidencia y entregar. Mantener separadas las herramientas de escritura y los resultados externos. Conservar límites de P5 y P6.
5. Proponer la invitación a un usuario. Abrir el diálogo real, revisar datos y confirmar con autorización actual e idempotencia. Si no hay modelo calificado ofrecer el camino manual. Una función nueva registra su API, capacidades, traducciones y pruebas en su módulo.

## Acciones del asistente ✓

| Operación y ruta | Acceso, dueño, módulo y permiso | Acción del asistente y confirmación | Lectura interna y reporte | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|
| Conversar y preguntar en Inicio | Organización, assistant.use y permiso del recurso | Responder o aclarar | Lecturas autorizadas, datasets existentes | Solo lista autorizada de P5 | Motor · saludo y límite |
| Elegir empresa en Internos | Miembro B2B activo y vinculado | Exigir elección inequívoca | Solo su empresa, sin informe nuevo | Sin publicación | Ámbito · cambio en vuelo |
| Proponer users.invite@1 | Permiso real de invitar y alcance vigente | Confirmar en Usuarios | Sin dataset de escritura | Solo propuesta si se autoriza P5 | Acciones · doble confirmación |
| Registrar capacidad y reporte | Módulo dueño y permiso original | Alta por desarrollo del módulo | Dataset tipado cuando aplica | Elegibilidad explícita | Catálogo · fuente nueva |

## Qué verificar al arrancar ✓

Revisar AssistantTechnicalLimits, AssistantActionCatalog, AssistantToolResolver, AssistantTurnRunner y McpCapabilityCatalog. Inventariar en KAN-334 por módulo las acciones faltantes, sus diálogos y calificaciones por modelo. Comparar con KAN-335 y KAN-341 sin reabrir lo cubierto.

## Decisiones tomadas

Una función se incorpora desde el módulo dueño. Los permisos se comprueban en el servidor y las escrituras se confirman en la pantalla real. Las alternativas de producto siguen en [Para decidir](../2026-12-18-ia-p1-capacidades.md#para-decidir).

## Fuera de esta etapa

Conectar un servidor real, ampliar el límite global a ciegas o habilitar altas automáticas. La prueba de conectores aquí usa dobles.

## Cómo se cierra ✓

Saludar, pedir una invitación, revisarla y confirmar una vez. Usar dos orígenes simulados con el mismo nombre, revocar uno en vuelo, repetir en Internos y volver al hilo sin datos cruzados. Aplicar los controles de regresión del maestro y trasladar a documentación vigente únicamente lo comprobado.

## Requisitos previos

Usa E8b, E23 y E24. Entrega selección y ejecución a P3, P5 y P6. P2 puede avanzar con el contrato de consumo actual.
