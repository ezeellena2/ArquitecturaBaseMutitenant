---
name: plan-etapa
description: Arma el plan ejecutable de una etapa (contrato; back y front en paralelo; lo que recorre su verificación, el segundo hito) con el texto listo para cada chat que programa, y resuelve con el usuario lo que queda abierto en tandas de preguntas, cada una con opciones y una recomendada. Usala cuando pidan planificar una etapa o una funcionalidad nueva.
---

# /plan-etapa <etapa o tema>

El plan tiene que poder ejecutarse sin adivinar. Las decisiones de producto las toma el usuario. Las técnicas las toma quien planifica, y quedan anotadas en el plan.

**[Ciclo de vida](../../../docs/rules/ciclo-de-vida.md).** Incorporá el paso 3 por familia en K0 y K1. Enlazá cada estrategia de crecimiento a tarea, lector, índice, política, ensayo de sesgo y reversión. Al cerrar contrastá los resultados con el código de ambos repos.

## Qué hacer

Para un desarrollo nuevo, después de consultar el manual, empezá por [Premisas](../../../docs/guides/nuevo-desarrollo.md#premisas-del-plan). Desde el back usá `node scripts/arneses/alinear-etapas/premisas.mjs docs/plans/<área>/plan.md --crear "Título"` o `--actualizar` sobre su plan abierto. Mostrá los pendientes al planificar, resolvé los rojos antes de programar y verificá con `--cierre` contra código y pruebas al entregar. Respetá las respuestas y tareas existentes. Los bugs y arreglos quedan fuera.

**Paso 2.** Al apagar o retirar el módulo, comprobar que desaparezca de Claude y del Asistente, incluso al invocar por nombre. **Paso 7. Usarlo desde Claude u otra IA.** Por operación de cada función o módulo, indicar quién y responder sí con vista, no con motivo o después con tarea. Conservar en MCP el contrato técnico. Seguir la matriz de la guía y cotejar permisos, efectos, errores y auditoría al cerrar.

Antes de fijar el contrato [ubicá la tarea en el manual](../../../docs/rules/documentacion.md#entregables-de-un-desarrollo) y aplicá [evaluar-alternativas](../evaluar-alternativas/SKILL.md). En K0 anotá la evidencia y en K1 la decisión o prueba pendiente, con el tramo que condiciona. Conservá las decisiones vigentes si no cambiaron sus premisas.

1. **Prepará la spec.** Si falta, creala como `spec.md` junto al plan con [la plantilla](../../../docs/plans/plantilla.md) y enlazala. Aplicá los [controles de nuevo desarrollo](../../../docs/guides/nuevo-desarrollo.md) y completá la matriz por operación. Corré `node scripts/arneses/arnes.mjs alinear-etapas --detectar`. Comprobá que el detector incluye la clave, la spec y sus partes. Si las omite, registrá la brecha y asigná la corrección con su prueba antes de acreditar la etapa. Resolvé los hallazgos propios.
2. **Leé las fuentes:**
   - la spec de la etapa ubicada desde `docs/plans/README.md`, empezando por su sección «Qué leer»;
   - las decisiones de la §5 de la hoja de ruta de formularios que aplican;
   - las fichas de `docs/rules/` que aplican, con la tabla de `AGENTS.md`;
   - la sección de la etapa en `docs/plans/plan-de-desarrollo.md`;
   - las ADR de `docs/decisions/`, con su índice;
   - el lienzo vigente (`docs/design/lienzo/` del front) y sus recorridos guiados (`docs/design/recorridos/`);
   - la guía `docs/guides/etapa-en-paralelo.md`;
   - como modelo del largo (unas 4.000 palabras) y del texto para cada chat, el plan de la 11, que ya se retiró (`git show ed39e63e:docs/plans/2026-10-13-etapa-11-whatsapp.md`), sin su «Integración y puerta», que ya no va (paso 5).
3. **Si falta un tablero, pedilo antes de escribir el plan.** Lo dibuja «Multitenant · Diseño», la única que toca el lienzo. Si no le podés escribir, dale el texto al usuario.
4. **Contrastá la spec con el código real.** Revisá cada fila de «Qué verificar al arrancar». Si la spec ya trae contrato, datos y pasos, el plan no los reescribe: los toma como están y anota solo lo que cambió.
   **Los planes del bloque de formularios se escriben todos antes de programar** (pedido del usuario, 2026-11-08). Lo que deja una etapa anterior todavía no existe: sale de su spec y de su plan, y va a la tarea **K0 · Lo que dejó la etapa anterior**, una lista cerrada que el chat del contrato confirma al arrancar. Lo que difiera se anota en «Cambios al contrato» antes de programar.
5. **Escribí el plan en `docs/plans/<área>/etapas/<clave>/plan.md`, corto (unas 4.000 palabras como mucho, sin historial; `AGENTS.md`, «Velocidad y cierre liviano») y con estas secciones:**
   - **Forma de trabajo:** modo rápido, con las cinco fases del conductor ([conducir una etapa](../../../docs/guides/conducir-una-etapa.md)): programar (el contrato y después back y front a la vez, cada tarea con su test dirigido y el build); la revisión en paralelo, con los tests enteros y los detectores; los arreglos; la última revisión de código, y el cierre, que deja el código listo. Después, la verificación de la etapa, mientras se programa la siguiente. No hay puerta por etapa ni tareas de integración (I1, I2, I3).
   - **Contrato:** rutas, cuerpos, códigos de error y permisos. Va primero y completo.
   - **Back** y **Front:** tareas con sus archivos, el archivo real del que se copia y sus tests. Cada parte lleva el texto listo para pegar en su chat. Marcá las tareas que llevan revisión adversarial: las que tocan datos, permisos, efectos fuera del sistema o el aislamiento entre organizaciones (`AGENTS.md`, «Forma de trabajo»). Una tarea la siguen hasta seis agentes de unos 80 pasos cada uno (ADR 0071); la que no entra en seis se parte en dos.
   - **IA, reportes y MCP de la etapa ([ADR 0068](../../../docs/decisions/0068-acciones-del-asistente.md) y [ADR 0074](../../../docs/decisions/0074-ia-integral-reportes-y-mcp.md)):** las tareas que declaran a la par del desarrollo: (a) las acciones `<Área>ActionSource` de todas las pantallas de la etapa que crean, editan, dan de baja, reactivan o eliminan ([receta](../../../docs/guides/agregar-una-accion-al-asistente.md)), (b) las herramientas de lectura y, cuando la etapa suma registros operativos consultables, sus fuentes semánticas de reportes en `READ ONLY`, y (c) su cobertura en el inventario MCP una vez habilitado ese borde. Pasá [`/arquitectura-ia`](../arquitectura-ia/SKILL.md) para comprobar que no quede ningún hueco ni ficha de `docs/features/` sin actualizar. Si una etapa puntual no agrega ninguno de los tres, el plan lo deja explícito en una línea.
   - **Revisión y cierre:** sin tareas, porque los hace el conductor. Dice solo lo propio de la etapa: lo que la revisión suma a su lista de control (los riesgos de la [prueba integral de ArquitecturaBase](../../../docs/backlog.md#lo-que-vio-la-prueba-integral-de-arquitecturabase) que la tocan), lo que el cierre suma a la documentación (`docs/features/` y los `AGENTS.md` nuevos) y lo que queda para la I1 de la 10.
   - **Verificación de la etapa:** lo que su verificación tiene que recorrer, el segundo hito, que corre sobre una copia del corte mientras se programa la siguiente (`verificar-etapa.js`, pedido del usuario del 2026-11-27): los casos del E2E real con su script, los pasos del recorrido con su script y los tableros de la galería con su JSON, a 1440, 390 y 320; y lo que pida un teléfono, una corrida con un proveedor real o quitar el módulo con la base vacía. Cuando el cierre retira el plan, esta sección pasa a `docs/backlog.md`, a «Verificación de la etapa <clave>», y de ahí la lee la verificación. La última etapa del bloque suma la revisión de arquitectura de Formularios y la prueba integral con el usuario, la pasada final.
   - **Relación con otras etapas:** «Usa de las anteriores» y «Deja para las siguientes», con nombres concretos, para cruzar los planes.
   - **Cambios al contrato:** vacía; la usan los chats si algo cambia.
   - **Para decidir:** cada punto con opciones y una recomendada.

   En las tareas asigná las filas de la matriz y sus pruebas, el alta o actualización de la ficha funcional, el manual y la publicación. Para workers por evento indicá familia RabbitMQ, señal, recuperación y prueba de reposo sin sondeo. Para estado compartido indicá la autoridad y la prueba con varias réplicas, pérdida parcial de Redis y recuperación.
6. **Revisá el plan antes de dárselo al usuario.** Tiene que aplicar las ADR nuevas, el contrato tiene que estar completo y nada puede quedar condicional.
   - **La etapa usa solo lo que dejaron las anteriores** (pedido del usuario, 2026-10-25). Lo que usa, prueba o dibuja tiene que estar hecho antes. Lo que necesita una etapa posterior pasa a esa etapa.
   - **Lo que suma la etapa aparece en todas las pantallas que ya existen.** Por ejemplo, un tipo de pregunta nuevo se ve en la planilla, el detalle y el PDF, si ya están.
   - **Cada flujo nuevo pasa las preguntas de escala** de [rendimiento](../../../docs/rules/rendimiento.md#las-preguntas-de-escala), con cientos de organizaciones, la hora pico y el tope de la spec: qué ocupa un lugar compartido mientras espera, si una organización puede frenar a las demás, qué pasa si llega 1.000 veces o con muchas personas a la vez, y qué crece con el total. Un diseño que falla una se cambia en el plan (caso `KAN-469`: descargas de Meta de 90 s planeadas en la cola `work`). Cada tarea con colas, proveedores, trabajos de fondo o tablas que crecen lleva en una línea la respuesta que la cubre.
7. **Resolvé «Para decidir» con el usuario:**
   - en tandas de cuatro preguntas como mucho, con opciones y la recomendada primero;
   - al usuario se le preguntan solo las decisiones de producto: lo que ve o puede hacer una persona. Las técnicas las decide quien planifica y las anota en una línea del plan. Si una de producto tiene una parte técnica, primero explicá qué es, para qué sirve y un ejemplo real del repo;
   - anotá cada respuesta en el plan, y también en una ADR si cambia una regla;
   - commiteá solo esos archivos.
8. **Entregá el orden de los chats y sus textos.** Primero el Contrato. Después Back y Front pueden avanzar en paralelo con reservas compatibles. El conductor y `verificar-etapa.js` mantienen a su cargo la revisión, los arreglos, el cierre y la verificación. La Guía abre las sesiones de Claude Code con esos textos. Para coordinar los chats, seguí [«Sesiones y cupo»](../../../AGENTS.md#forma-de-trabajo) de `AGENTS.md`. Revisá el cupo semanal antes de abrirlos y archivá los que terminaron solo con el visto bueno del usuario.

## Nunca

- **Programar** desde el chat que planifica.
- **Decidir por el usuario** algo que cambia lo que ve o puede hacer una persona.
- **Dejar condicionales** del estilo «si el usuario quiere…»: el plan sale cerrado.
- **Planificar algo que dependa de una etapa posterior,** ni un tablero que muestre algo que todavía no existe.
