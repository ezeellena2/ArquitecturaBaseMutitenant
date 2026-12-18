# P1 · Conversación y catálogo común

**Estado:** pendiente · propuesta sin autorización de implementación. [Plan maestro](2026-12-18-ia-plan-maestro.md).

**Spec:** [P1 · contrato y escenarios](formularios/ia-p1-capacidades.md) · [Identidad por canal](formularios/ia-p1-capacidades-parte-identidad.md)

Conversar con naturalidad y agregar funciones sin reprogramar el asistente. Alcance original · IA-01 y IA-03 · B12/F12, A1 y A5.

## Forma de trabajo

Tras autorización, contrato primero y luego back y front en paralelo. Seguir las cinco fases de [conducción](../guides/conducir-una-etapa.md) y los dos hitos del maestro. Cada tarea lleva test dirigido y build del repo afectado. Referencias de partida · AssistantTurnRunner.cs y AssistantWorkspace.

## Contrato

Aplicar el [contrato transversal de identidad por canal](formularios/ia-p1-capacidades-parte-identidad.md) en la tarea «Autorización».

Aplicar [un motor de preguntas, varios canales](2026-12-18-ia-plan-maestro.md#un-motor-de-preguntas-varios-canales). Ver la tarea Referencia y el alcance específico de la spec. Se conserva la funcionalidad del área con el panel cerrado o el módulo apagado.

Aplicar el [contrato de la spec](formularios/ia-p1-capacidades.md#contrato-) y el [contrato común](2026-12-18-ia-plan-maestro.md#contrato-común). En K1 cotejar rutas, cuerpos, errores, cuotas, permisos, versiones y estados del front con OpenAPI. Mantener el comportamiento anterior hasta habilitar la capacidad.

## Tareas

| ID | Responsable | Trabajo y prueba de aceptación | Estado |
|---|---|---|---|
| K0 | Contrato | Revisar AssistantTechnicalLimits, AssistantActionCatalog, AssistantToolResolver, AssistantTurnRunner y McpCapabilityCatalog. Inventariar en KAN-334 por módulo las acciones faltantes, sus diálogos y calificaciones por modelo. Comparar con KAN-335 y KAN-341 sin reabrir lo cubierto. | Pendiente |
| K1 | Contrato y diseño | Seguir una consulta y una propuesta desde AssistantHome hasta AssistantTurnRunner. Comparar el catálogo y la referencia de pantalla con AssistantActionDeclarationTests y AssistantHome.test.tsx. Probar una capacidad desconocida y el permiso revocado. Fijar el contrato, la matriz y las diferencias de diseño antes de dividir tareas. | Pendiente |
| Catálogo | Back B12 | Extender AssistantTurnToolBuilder, AssistantToolResolver y el registro de módulos. Probar una fuente nueva sin editar el motor, retirada de módulo, homónimos, búsqueda bilingüe y presupuesto de tokens. | Pendiente |
| Motor | Back A1 | En AssistantTurnRunner y AssistantTechnicalLimits separar límite de ronda, herramientas, tiempo y costo. Probar quinta llamada, exceso de herramientas, cierre sin inventar, título y reentrega RabbitMQ sin segundo cobro. | Pendiente |
| Ámbito | Back A5 | En AssistantChannelTurnBuilder, WhatsApp y CapabilityReadOnlyScope separar selección y ejecución local/remota. Con pool App de 10 simular 12 esperas de A mientras B lee. Revocar en otra réplica y exigir cero entregas. | Pendiente |
| Acciones | Back y front | Cubrir KAN-334 por operación en Modules/Assistant/Actions y diálogos de cada área. Test de omisión en catálogo y confirmación duplicada. Calificar modelo por modelo en I1 autorizada antes de habilitar. Conservar recorrido manual. | Pendiente |
| Interfaz | Front F12 | En src/modules/assistant y whatsapp mostrar origen, aclaración, empresa y límite recuperable. Probar teclado, dictado incompleto, tarjeta vencida y cambio de acceso en AssistantThread y AssistantWorkspace. | Pendiente |
| Referencia | Back y front | En useAssistantSession, AssistantWorkspace, marco compartido y SendAssistantMessageRequest agregar la referencia opcional y su resolución por módulo. Probar dos pestañas, selección vacía, borrador, navegación, memoria y regreso. No perder Inicio ni clientes anteriores. | Pendiente |
| Autorización | Back y front · núcleo | Reusar IExecutionActorFactory, política de permisos y catálogo por módulo. Validar al listar y al invocar directamente, antes de un efecto, al recuperar y al entregar. En Mi cuenta vincular y revocar por cliente. Probar dos empresas, sesión ajena y cambio de rol en vuelo. | Pendiente |
| Cierre | Responsables de área | Actualizar asistente, asistente-acciones, asistente-turnos y guía de alta de capacidades. Comprobar enlaces, caso «Para probar», manual por acceso y publicación en Mintlify cuando se entregue la funcionalidad. | Pendiente |

## Texto para los chats

**En cada tarea, también al retomarla.** Aplicar [revisión previa y alternativas](formularios/ia-p0-preparacion.md#revisión-previa-por-tarea) para P1. Leer las fichas de las rutas tocadas y vincular la operación con un ejemplo real, su prueba y el control manual que falte. Conservar las decisiones vigentes.

- **Contrato.** «Leé el maestro, ia-p1-capacidades y sus referencias. Confirmá K0 y K1 del tramo autorizado. Detené solo el tramo sin evidencia o decisión, sin ampliar alcance».
- **Back.** «Aplicá el contrato para el selector, el límite y las propuestas. Seguí las filas de back y compartidas. Probá denegación y recuperación en la capa dueña. No uses proveedores reales sin permiso».
- **Front.** «Usá el contrato y las guías empleado, flujoorg, flujoplat, agente. Cubrí los estados asignados a P1 en ambos anchos, permisos y errores, preservando los tableros aprobados. Probá también la navegación directa.»

## Revisión y cierre

Revisar uso real, entradas hostiles, volumen, reglas y diferencias con la spec. Revisión adversarial de las filas que toquen identidad, permisos, efectos externos, datos o aislamiento. Aplicar [cierre común](2026-12-18-ia-plan-maestro.md#cierre-y-regresiones). No acreditar un caso pendiente con un doble de proveedor.

## Verificación de la etapa

Comprobar IdCuenta, IdPolitica e IdOperador en las guías ia-identidad-escritorio e ia-identidad-telefono. Verificar la denegación con permisos retirados en el caso de esta etapa.

Sumar CtxRol y CtxLista en las guías ia-contexto-escritorio y ia-contexto-telefono del Estudio. Probar volver y quitar referencia sin guardar ni perder filtros. Contrastar interfaz, voz y texto con la misma autorización donde corresponda. Distinguir simulación, experiencia en dispositivo y prueba real.

Saludar, pedir una invitación, revisarla y confirmar una vez. Usar dos orígenes simulados con el mismo nombre, revocar uno en vuelo, repetir en Internos y volver al hilo sin datos cruzados.

Usar en el front scripts/test-e2e-real-assistant.mjs, scripts/recorrido-usuario.mjs y scripts/capturar-etapa.mjs. Incorporar antes el mapeo de ia-p1-capacidades a las guías y tableros del inventario, sin asumir que el selector ya admite la clave. Galería a 1440, 390 y 320, con revisión intermedia a 768.

## Relación con otras etapas

Usa E8b, E23 y E24. Entrega selección y ejecución a P3, P5 y P6. P2 puede avanzar con el contrato de consumo actual.

## Cambios al contrato

## Para decidir

Recomiendo pedir empresa cuando haya más de una en el número compartido. Alternativa segura, dejar las operaciones de empresa en Inicio hasta definir el selector.
