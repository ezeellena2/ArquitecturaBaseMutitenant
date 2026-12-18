# P4 · Identidad y gestiones guiadas

**Estado:** pendiente · propuesta sin autorización de implementación. [Plan maestro](2026-12-18-ia-plan-maestro.md).

**Spec:** [P4 · contrato y escenarios](formularios/ia-p4-gestiones.md)

Completar una gestión y consultar datos propios con identidad comprobada. Alcance original · IA-06 · A3 y A4.

## Forma de trabajo

Tras autorización, contrato primero y luego back y front en paralelo. Seguir las cinco fases de [conducción](../guides/conducir-una-etapa.md) y los dos hitos del maestro. Cada tarea lleva test dirigido y build del repo afectado. Referencias de partida · IStructuredContactSource y AgentTestPanel.

## Contrato

Aplicar el [contrato transversal de identidad por canal](formularios/ia-p1-capacidades-parte-identidad.md) en la tarea «Titularidad».

Aplicar [un motor de preguntas, varios canales](2026-12-18-ia-plan-maestro.md#un-motor-de-preguntas-varios-canales). Ver la tarea Edición asistida y el alcance específico de la spec. Se conserva la funcionalidad del área con el panel cerrado o el módulo apagado.

Aplicar el [contrato de la spec](formularios/ia-p4-gestiones.md#contrato-) y el [contrato común](2026-12-18-ia-plan-maestro.md#contrato-común). En K1 cotejar rutas, cuerpos, errores, cuotas, permisos, versiones y estados del front con OpenAPI. Mantener el comportamiento anterior hasta habilitar la capacidad.

## Tareas

| ID | Responsable | Trabajo y prueba de aceptación | Estado |
|---|---|---|---|
| K0 | Contrato | Revisar decisión 317, 321, IStructuredContactSource, límites de Formularios y WhatsApp, consentimiento y disponibilidad del portal. Identificar qué fuente puede demostrar titularidad. Verificar que la API de Persona no depende de permiso Business. | Pendiente |
| K1 | Contrato y diseño | Separar ayuda pública, prueba del titular y entrega privada. Contrastar AssistantConversationIsolationTests con el mismo usuario en ambos accesos, vínculo vencido y recurso ajeno. Fijar el contrato, la matriz y las diferencias de diseño antes de dividir tareas. | Pendiente |
| Vínculo | Back A3 | En identidad, puertos del núcleo y adaptadores WhatsApp implementar desafío de uso único. Prueba de integración con dos consumidores, número reciclado, acceso Business, dos réplicas y expiración simultánea. | Pendiente |
| Lectura | Back A3 | En servicio dueño del dato y AssistantToolResolver validar titular antes y después de leer. Probar IDs iguales en dos empresas, vínculo revocado, portal apagado y acceso por operador sin permiso. | Pendiente |
| Flujo | Back A4 | En Modules/Forms y puertos existentes modelar 317 por versión. Probar salto condicional, corrección, baja, cancelación, salida humana y reanudación sin dependencia directa entre módulos. | Pendiente |
| Entrega | Back y front | Reusar confirmación, idempotencia, StoredFiles y recibo. Probar dos confirmaciones, corte al enviar, archivo ajeno, plantilla fuera de ventana y módulo retirado sin perder la gestión ya guardada. | Pendiente |
| Portal | Front A3/A4 | En portal personal, src/modules/whatsapp y formularios representar los estados de la spec. Probar cambio de cuenta, volver sin sesión, rechazo, lectura mínima y continuidad sin revelar datos a la bandeja. | Pendiente |
| Edición asistida | Forms y portal | En editor de Forms, adjuntos y confirmación de Persona probar que el manual funciona sin leer borrador, compartir un solo campo, editar tras la propuesta y cancelar. Probar mismo identificador bajo otra cuenta. | Pendiente |
| Titularidad | Portal personal y Forms | En identidad, WhatsApp y lectura del recurso probar una cuenta con ambos accesos, objeto ajeno y número sin vincular. Verificar que el portal confirma una única operación y que los datos privados no aparecen en el resumen de la bandeja. | Pendiente |
| Cierre | Responsables de área | Actualizar formularios-integracion, formularios-personas, whatsapp-privacidad y ayuda de la persona. Comprobar enlaces, caso «Para probar», manual por acceso y publicación en Mintlify cuando se entregue la funcionalidad. | Pendiente |

## Texto para los chats

**En cada tarea, también al retomarla.** Aplicar [revisión previa y alternativas](formularios/ia-p0-preparacion.md#revisión-previa-por-tarea) para P4. Leer las fichas de las rutas tocadas y vincular la operación con un ejemplo real, su prueba y el control manual que falte. Conservar las decisiones vigentes.

- **Contrato.** «Leé el maestro, ia-p4-gestiones y sus referencias. Confirmá K0 y K1 del tramo autorizado. Detené solo el tramo sin evidencia o decisión, sin ampliar alcance».
- **Back.** «Aplicá el contrato para la identidad y las gestiones con Forms. Seguí las filas de back y compartidas. Probá denegación y recuperación en la capa dueña. No uses proveedores reales sin permiso».
- **Front.** «Usá el contrato y las guías agente, atencion. Cubrí los estados asignados a P4 en ambos anchos, permisos y errores, preservando los tableros aprobados. Probá también la navegación directa.»

## Revisión y cierre

Revisar uso real, entradas hostiles, volumen, reglas y diferencias con la spec. Revisión adversarial de las filas que toquen identidad, permisos, efectos externos, datos o aislamiento. Aplicar [cierre común](2026-12-18-ia-plan-maestro.md#cierre-y-regresiones). No acreditar un caso pendiente con un doble de proveedor.

## Verificación de la etapa

Comprobar IdPersona e IdWhatsApp en las guías ia-identidad-escritorio e ia-identidad-telefono. Verificar la denegación con permisos retirados en el caso de esta etapa.

Sumar CtxBorrador y CtxPersona en las guías ia-contexto-escritorio y ia-contexto-telefono del Estudio. Probar volver y quitar referencia sin guardar ni perder filtros. Contrastar interfaz, voz y texto con la misma autorización donde corresponda. Distinguir simulación, experiencia en dispositivo y prueba real.

Completar dos gestiones, una por texto y otra con adjunto. Reutilizar el enlace desde otra cuenta, vencer durante la consulta y pedir una persona. Validar un único recibo tras una reentrega y ausencia de respuestas privadas en el pase.

Usar en el front scripts/test-e2e-real-assistant.mjs, scripts/recorrido-usuario.mjs y scripts/capturar-etapa.mjs. Incorporar antes el mapeo de ia-p4-gestiones a las guías y tableros del inventario, sin asumir que el selector ya admite la clave. Galería a 1440, 390 y 320, con revisión intermedia a 768.

## Relación con otras etapas

Usa P3 para pausa y continuidad, 317 después de 321 en el orden aprobado. Puede usar Anthropic dentro de ventana. Lecturas de origen externo solo tras P5/P6 y habilitación expresa de una operación por titular.

## Cambios al contrato

## Para decidir

Recomiendo verificar solo al solicitar datos privados y resolver en portal lo sensible. Alternativa inicial, asistencia pública y derivación hasta disponer de un vínculo verificable. Definir por operación qué respuesta puede mostrarse en el canal.
