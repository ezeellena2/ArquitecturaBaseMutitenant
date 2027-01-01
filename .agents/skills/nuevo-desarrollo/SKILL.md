---
name: nuevo-desarrollo
description: Usá esta skill al iniciar, diseñar, planificar o implementar una funcionalidad, área, integración o módulo nuevo en ArquitecturaBaseMultitenant, también al adaptar un desarrollo de ArquitecturaBase o trabajar solo en el front. Aplica las reglas vigentes a cada flujo, define pruebas y arneses y conecta la documentación con Mintlify. Para un ticket KAN individual manda la guía de ticket.
---

# Empezar un desarrollo multitenant

Tomá como raíz el back donde vive esta skill. Si arrancaste en el front, está en `../ArquitecturaBaseMutitenant`. Leé el [AGENTS del back](../../../AGENTS.md) y, si hay interfaz o contrato, el de `../ArquitecturaBaseMutitenantFront`. Aplicá la [guía de desarrollo](../../../docs/guides/nuevo-desarrollo.md) durante el trabajo. Esa guía es también la que se publica en Mintlify.

**[Ciclo de vida](../../../docs/rules/ciclo-de-vida.md).** Antes de la spec evaluá por familia las altas y lecturas, bytes, diez años, estado actual, historia, análisis, índices, retención, recuperación, aislamiento y prueba de volumen. Revalidá al cierre también una exclusión.

## 1. Elegí el alcance antes de editar

Para un desarrollo nuevo, después de consultar el manual, empezá por [Premisas](../../../docs/guides/nuevo-desarrollo.md#premisas-del-plan). Desde el back usá `node scripts/arneses/alinear-etapas/premisas.mjs docs/plans/<área>/plan.md --crear "Título"` o `--actualizar` sobre su plan abierto. Mostrá los pendientes al planificar, resolvé los rojos antes de programar y verificá con `--cierre` contra código y pruebas al entregar. Respetá las respuestas y tareas existentes. Los bugs y arreglos quedan fuera.

**Paso 2.** Al apagar o retirar el módulo, comprobar que desaparezca de Claude y del Asistente, incluso al invocar por nombre. **Paso 7. Usarlo desde Claude u otra IA.** Por operación de cada función o módulo, indicar quién y responder sí con vista, no con motivo o después con tarea. Conservar en MCP el contrato técnico. Seguir la matriz de la guía y cotejar permisos, efectos, errores y auditoría al cerrar.

[Consultá la documentación de la tarea](../../../docs/rules/documentacion.md#entregables-de-un-desarrollo) antes de proponer una pantalla o escribir código.

- **Ticket KAN individual.** Empezá por [ticket](../ticket/SKILL.md) y su `preparar` antes de tomarlo o editar. Respetá su reserva, verificación y entrega sin commit directo. Usá la guía de desarrollo para el diseño dentro de ese alcance.
- **Análisis, traspaso o planificación.** Si pidieron solo eso, entregá la comparación o el plan solicitado con los controles previstos. Dejá el código, las migraciones y la ejecución de la etapa para cuando se pidan. Para el plan ejecutable usá [plan-etapa](../plan-etapa/SKILL.md).
- **Implementación.** Para una etapa seguí [la conducción de etapas](../../../docs/guides/conducir-una-etapa.md). Para una tarea acotada, aplicá los pasos pertinentes sin crear una etapa ni abrir otras sesiones.

Comprobá cupo, sincronización con GitHub, CI, trabajo compartido y procesos según la forma de trabajo de cada repo. Preservá cambios ajenos. Con la app levantada no edites `src` del front.

## 2. Bajá el pedido a casos verificables

Leé la ficha del área, decisiones vigentes, spec y plan si existen, los punteros de las carpetas y el código real que resuelve un caso parecido. Si te dieron un chat o un traspaso, recuperá lo decidido y contrastalo con ambos lados de la implementación. Distinguí lo vigente de lo propuesto. No vuelvas a consultar decisiones tomadas. Resolvé lo técnico y consultá solo cambios de producto o contradicciones con reglas escritas.

Para un desarrollo nuevo, **creá o actualizá la spec antes del código** con la [plantilla](../../../docs/plans/plantilla.md). Enlazala desde la hoja de ruta o el índice correspondiente. Si ampliás un área, integrá el cambio en su spec vigente. Para una etapa prepará el plan ejecutable con [plan-etapa](../plan-etapa/SKILL.md) cuando estén resueltas sus dependencias y el diseño. Una revisión de solo lectura queda en el chat. Un arreglo puntual sigue su flujo.

En la spec indicá qué cambia, para quién, qué queda fuera y qué puede fallar. Agrupá flujos que compartan controles.

| Acción y acceso | Dueño del dato y dependencias | Regla y archivo real de referencia | Falla y resultado esperado | Prueba o control que lo demuestra |
|---|---|---|---|---|

Recorré las preguntas de la guía y la tabla «Si vas a…» de cada repo. Leé las fichas que se activan, incluso por efectos indirectos. Si falta cobertura, decidí qué prueba o arnés agregar. Retomá esta comprobación cuando cambie el alcance. Si el pedido incluye implementar, seguí de corrido con lo resuelto.

## 3. Controles que se deciden antes del contrato

Aplicá [evaluar-alternativas](../evaluar-alternativas/SKILL.md) antes de fijar tecnología o arquitectura. Al ejecutar cada tarea, incluso al retomarla, contrastá rutas y riesgos con las fichas vigentes. Identificá qué prueba dirigida fallaría si se rompe la regla y qué queda para revisión humana. Reutilizá la decisión del plan si sigue vigente.

Para cada operación completá la [matriz de la guía](../../../docs/guides/nuevo-desarrollo.md#matriz-por-operación). Asigná a cada control una tarea y una prueba. Si un control no aplica, explicá por qué.

- **Límites de auditoría.** Cruzá cada operación con los [límites aprobados](../../../docs/operations/auditoria-tecnica.md#límites-aprobados) de A04.2–4, A11.4, A12.4, A15.4 y A16.3–4. La fuente ejecutable es [limites.mjs](../../../scripts/auditoria/limites.mjs). En la spec indicá el perfil, la muestra reproducible, la unidad, el riesgo y quién verifica cada resultado. Considerá plazos de avisos y licencias al incorporar componentes, carga de 50 operadores, ciclos de navegación, recuperación, alertas, margen de capacidad y costo por volumen. Usá los límites vigentes sin volver a decidirlos en cada desarrollo.
- **Licencias.** Comprobá el alcance del dictamen para las versiones y el uso previstos. La autorización de pruebas internas no habilita redistribución ni contratación comercial. Antes de distribuir, exigí una nueva revisión del responsable con los avisos y los términos de los componentes incluidos.

- **Aislamiento y permisos.** Definí acceso, dueño, alcance, RLS, módulo y permiso efectivo. Cubrí dos organizaciones, dos empresas, el mismo usuario cambiando de acceso y una revocación con trabajo en vuelo. Revalidá también en colas, archivos, avisos, reportes y MCP.
- **Workers.** Para trabajo nuevo por evento usá RabbitMQ mediante el puerto común, outbox transaccional y señal. Cero consultas periódicas a la base para buscar pendientes. Distinguí calendario y familias en transición según [ADR 0083](../../../docs/decisions/0083-transporte-rabbitmq.md). Probá reposo, caída, reconexión y reentrega.
- **Escalado horizontal.** Diseñá para varias API y consumidores sin afinidad. Identificá qué garantiza PostgreSQL y qué comparte Redis. Probá competencia, caída parcial, cambio de primario y recuperación según [caché](../../../docs/rules/cache.md). No des por probado un conjunto de nodos con una prueba de un solo Redis.
- **Asistente, reportes y MCP.** Aplicá [arquitectura-ia](../../../.agents/skills/arquitectura-ia/SKILL.md) en todo módulo, al planificar y al cerrar. Inventariá acciones, lecturas internas, datasets y exposición externa. Implementá las capacidades admitidas junto al desarrollo, con pruebas de autorización y exclusiones explícitas.

## 4. Ejecutá y comprobá

- Contrastá las mediciones aplicables contra el mismo corte y perfil con el [motor de auditoría](../../../docs/operations/auditoria-tecnica.md). Entregá valores y límites, separando laboratorio de producción. Conservá lo desconocido como pendiente y el fallo como hallazgo. Un ticket o una prueba del evaluador no demuestra cumplimiento del producto. Antes de registrar hallazgos en KAN, verificá autorización y duplicados.

- Definí el contrato antes de separar back y front. Para tableros seguí [Diseño](../../../.agents/skills/diseno-multitenant/SKILL.md). Si usás una copia local, mandan las skills versionadas del back.
- Seguí la guía para desarrollar con prueba dirigida, verificar las dependencias opcionales, revisar el diff y documentar. Ante una falla comprobá la causa y los caminos hermanos. Corregí lo propio sin aflojar guardas ni aumentar líneas base.
- Con la implementación, creá o actualizá la ficha en `docs/features/`, su matriz vigente, el manual y los demás [documentos del cambio](../../../docs/rules/documentacion.md). Comprobá que los arneses reconocen la spec, las rutas y las pruebas. Compará la matriz con el código y el catálogo real. Un control sin cobertura queda pendiente.
- Entregá el resultado frente a los casos pedidos, las decisiones técnicas relevantes, los controles ejecutados y sus límites. Enlazá spec, ficha y manual según el alcance. Diferenciá pruebas previstas de pruebas que pasaron y documentación local de publicación verificada. Para una etapa mantené separados «Código listo» y «Verificada».

**Ejemplos de alcance**

- «Revisá Soporte de ArquitecturaBase y armá el traspaso, sin programar». Contrastá los flujos de origen y destino, cubrí el apagado y el retiro, identificá riesgos y decisiones abiertas, y terminá en la planificación.
- «Agregá paginado a la bandeja». Seguí la consulta desde los permisos hasta la pantalla, probá empates y última página y verificá el contrato. Conservá los límites del módulo al que pertenece.
