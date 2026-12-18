# P1 · Conversación y catálogo común · Especificación

**Estado:** pendiente · propuesta de diseño. [Plan](../2026-12-18-ia-p1-capacidades.md) · [Plan maestro](../2026-12-18-ia-plan-maestro.md).

## Qué leer ✓

[Asistente](../../features/asistente.md), [acciones](../../features/asistente-acciones.md), [turnos](../../features/asistente-turnos.md) y [ejecución](ia-empresas-parte-ejecucion.md). Aplicar el contrato común del maestro y la [guía de desarrollo](../../guides/nuevo-desarrollo.md).

## Qué se construye

Conversar con naturalidad y agregar funciones sin reprogramar el asistente.

Las fuentes IReadCapabilitySource, IReportDatasetSource e IAssistantActionSource existen. KAN-335 cubre reportes y KAN-341 el ingreso técnico. El archivo qualified-actions.json está vacío en el corte auditado. El catálogo filtra por modelo. La quinta petición de herramientas puede terminar en ProviderUnavailable aunque se agotó el turno. Fail y FailByProvider tienen efectos distintos. H-01, H-02, H-07 y H-08.

## Pantallas ✓

**Identidad por canal.** IdCuenta, IdPolitica e IdOperador, en escritorio y celular. Propuesta pendiente de aprobación.

**Contexto.** CtxRol y CtxLista. Usar la familia IA-Ctx del [inventario](../2026-12-18-ia-plan-maestro.md#inventario-de-diseño) y sus pares móviles. Propuesta sujeta a revisión visual.

Inicio conserva hilo, tarjetas, acciones, fuentes, tablas, paginado, audio y recuperación. Reusar AssistantWorkspace y AssistantThread. En Internos mostrar solo las empresas elegibles y cómo cambiar. ConversarMCP y DetalleUsoMCP se integran con P2 y P5.

Guías de escritorio y teléfono en el [inventario de diseño](../2026-12-18-ia-plan-maestro.md#inventario-de-diseño) · empleado, flujoorg, flujoplat, agente.

## Contrato ✓

[Identidad por canal](ia-p1-capacidades-parte-identidad.md). Este plan es dueño del contrato de identidad compartido. P1 establece resolución del actor, habilitación del canal, validación del ámbito y decisión de acceso por herramienta. Mi cuenta administra los accesos propios. El administrador de organización solo reduce el conjunto habilitado. No copiar roles al número ni confiar en permisos enviados por un modelo. Exigir actor vigente aun si el turno se inició en otra réplica. La integración de cada protocolo y su interfaz específica pertenecen al plan de ese canal.

**Coordinación de canales.** La web declara la tarea visible. Abrir el panel es local y no dispara una llamada facturable. Para cada mensaje proponer una referencia opcional de versión conocida con pantalla, tipo e identificador opaco del objeto, revisión, filtros tipados, modo de selección e IDs acotados. Los borradores usan una selección de campos consentida aparte. Si falta referencia, Inicio mantiene sus contratos actuales. Una referencia inválida nunca amplía a toda la base. Si la versión del servidor no soporta este alcance, deshabilitar el envío contextual.

Mantener conversaciones, mensajes, propuestas y confirmación por la API del área. La selección interna toma actor validado, acceso, empresa, canal, asistente, versión de política y pregunta. Cada resultado tiene identificador opaco ligado a origen, operación y revisión, descripción localizada, argumentos tipados, permiso, costo y ejecutor. El modelo nunca fija identidad, destino ni credenciales.

En cada turno devolver respuesta, pedido de aclaración, derivación, propuesta pendiente o límite explícito con criterios y origen permitidos. Distinguir Assistant.Turn.StepLimitReached de indisponibilidad. Contar título, llamadas fallidas y reintentos dentro del presupuesto. Reservar síntesis sin herramientas si alcanza. Al agotarse, informar lo pendiente y ofrecer reformulación.

**Caso de extensibilidad.** En el circuito de `POST assistant/conversations/{id}/messages`, registrar una lectura sintética nueva con los metadatos de su módulo. Verificar que aparece en Inicio y en el catálogo de los canales autorizados, queda ausente en los demás y desaparece al deshabilitar el módulo. Un cliente externo usa `tools/list` y `tools/call` cuando corresponda. Inicio y WhatsApp resuelven el mismo servicio en proceso, sin llamada HTTP al propio `/mcp`. Si dos conectores ofrecen «buscar usuarios», aclarar origen antes de mandar argumentos.

### Una intención hablada o escrita

- Tratar una nota de voz como otra entrada del mismo turno. Conservar el identificador para deduplicar, transcribir una sola vez, permitir corregir y preguntar si hay dudas sobre nombres, números, ámbito o destinatarios. Interrumpir o corregir antes de confirmar invalida la propuesta anterior. Una transcripción incompleta jamás autoriza una acción.
- «Este rol» usa la referencia visible. «El anterior» exige un antecedente vigente en el mismo hilo y acceso. Sin antecedente preguntar cuál. Al decir «sacá la referencia» volver a consulta general. Navegar entre dos pestañas no cambia la referencia del turno iniciado en la primera.
- Permitir responder con texto y, como ampliación a validar, lectura en voz alta voluntaria de contenido permitido. En un cliente externo, el cliente maneja su micrófono y presentación. Probar falta de audio, interrupción, ruido, transcripción disputada y alternativa escrita. Nunca leer en voz alta secretos o contenido privado automáticamente.
- Conservar un único ciclo controlado de selección, ejecución y respuesta, con resultados identificados por fuente. La consulta conversacional puede dar varios pasos. Saludo sin lectura, ayuda sin información privada, consulta de solo lectura sin confirmaciones innecesarias y edición revisable son rutas distintas del mismo agente.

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
| Resolver pantalla, filtros y selección | Usuario con módulo y permiso del objeto | Mostrar alcance antes de preparar cambios | Releer universo acotado por servidor | No transferir al cliente por defecto | Referencia · Filtro y selección discrepantes |
| Consultar y revocar vínculos personales | Cuenta activa y titular de la concesión | Revisión y revocación expresa en Seguridad | Metadatos propios paginados | Sin inventario de otras autorizaciones | Autorización · Revocar una conexión y preservar otra |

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
