# P3 · Asistentes y atención humana

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · propuesta sin autorización de implementación. [Plan maestro](../../plan-maestro.md).

**Spec:** [P3 · contrato y escenarios](spec.md)

Configurar la atención y pasar de IA a una persona y luego a otra sin perder el hilo. Alcance original · IA-04 e IA-05 · A1, A2 y A4.

## Forma de trabajo

Tras autorización, contrato primero y luego back y front en paralelo. Seguir las cinco fases de [conducción](../../../../guides/conducir-una-etapa.md) y los dos hitos del maestro. Cada tarea lleva test dirigido y build del repo afectado. Referencias de partida · WhatsAppConversationEditor y ChatComposer.

## Contrato

**Atención · decisión 340 del 28/12/2026, 16:22.** P3 conserva la respuesta y el menú del [motor anterior a E2](../ia-base-comun/plan.md#motor). El 29/12/2026 Ezequiel aprobó los seis momentos de [T23-Aclaracion y M-T23-Aclaracion](../../../traspasos/23/plan.md#diseños-por-confirmar), incluidos falla y tope. Un saludo solo también ofrece el menú. En Continuidad y Pase comprobar respuesta con y sin dato, persistencia de «Cualquier otra cosa», pedido humano, regla expresa de la organización, toma durante la espera, falla, tope y ventana vencida. En el cambio funcional actualizar docs/features/asistente-whatsapp.md y docs/manual/whatsapp/asistentes.mdx con las únicas causas de pase.

Aplicar el [contrato transversal de identidad por canal](../ia-p1-capacidades/spec-parte-identidad.md) en la tarea «Teléfono».

Aplicar [un motor de preguntas, varios canales](../../plan-maestro.md#un-motor-de-preguntas-varios-canales). Ver la tarea Continuidad y el alcance específico de la spec. Se conserva la funcionalidad del área con el panel cerrado o el módulo apagado.

Aplicar el [contrato de la spec](spec.md#contrato-) y el [contrato común](../../plan-maestro.md#contrato-común). En K1 cotejar rutas, cuerpos, errores, cuotas, permisos, versiones y estados del front con OpenAPI. Mantener el comportamiento anterior hasta habilitar la capacidad.

## Tareas

| ID | Responsable | Trabajo y prueba de aceptación | Estado |
|---|---|---|---|
| K0 | Contrato | Comparar WhatsAppChat.Attention, WhatsAppAssistantTurnIssuer, WhatsAppAssistantTurnService y WhatsAppConversationEditor con la ficha y los permisos reales. Confirmar ventana, reclamos, avisos, equipos alternativos y datos visibles a toda la bandeja. | Pendiente |
| K1 | Contrato y diseño | Separar ingreso, agrupación, sugerencia privada, toma y envío. Extender los casos de AssistantDynamicAuthorizationTests para cambio de teléfono, toma humana y pérdida de permiso con respuesta en curso. Fijar el contrato, la matriz y las diferencias de diseño antes de dividir tareas. | Pendiente |
| Perfil | Back y front A4 | Extender OrganizationWhatsAppAssistantController, ConversationAgentService y AgentTestPanel. Probar dos perfiles, baja, duplicado, cambio concurrente, simulación gratuita y prueba explícita. | Pendiente |
| Cola | Back A1 | En WhatsAppAttentionBotWriter y WhatsAppHandoffWriter comprobar saludo único, ruta general, audio incompleto, pedido humano prioritario, mensaje duplicado y fuera de horario con WhatsAppAttentionBotTests. | Pendiente |
| Ayuda | Back A2 | En emisor, consumidor y dominio separar ráfaga automática de solicitud privada. WhatsAppAssistantTurnTests debe probar toma durante red, cambio de rol, mensaje nuevo, respuesta tardía, modo apagado y cero envíos a outbox. | Pendiente |
| Pase | Back A2 | En WhatsAppConversationEditor y WhatsAppAttentionService probar doble toma, equipo, pase fallido y devolución sin reenvío con WhatsAppChatAttentionTests. Un corte entre commit y señal conserva espera y orden. | Pendiente |
| Interfaz | Front A2 | En src/modules/whatsapp/chats ampliar ChatsPage.test.tsx y MessageThread.test.tsx. Probar edición, sugerencia descartable, conflicto 409, siguiente asesor sin borrador, devolución y espera accesible. | Pendiente |
| Web | Producto y front | Presentar en AtWeb el alcance de atención humana web. Si se amplía, especificar cola, aceptación del cliente y vínculo explícito. Probar cambio de sesión y negativa sin copiar chats. | Pendiente |
| Continuidad | Canal y front | En WhatsAppAssistantTurnIssuer, servicio de turnos, AssistantThread y ChatComposer distinguir audio nuevo, conversación vinculada, panel del asesor y pase humano. Simular token consumido, falta de cuenta, baja de empresa y reasignación durante la respuesta. | Pendiente |
| Teléfono | WhatsApp y cuenta | Cruzar WhatsAppOrganizationInboundWriter, ActiveMemberPhoneReader y edición de Mi cuenta. Distinguir vínculo de historial, control del número y acceso interno. Revalidar al consumir la ráfaga y antes del envío, incluso tras cambio de titular o retiro del rol. | Pendiente |
| Cierre | Responsables de área | Actualizar whatsapp-atencion, asistente-whatsapp, privacidad y ayuda del asesor. Comprobar enlaces, caso «Para probar», manual por acceso y publicación en Mintlify cuando se entregue la funcionalidad. | Pendiente |

## Texto para los chats

**En cada tarea, también al retomarla.** Aplicar [revisión previa y alternativas](../ia-p0-preparacion/spec.md#revisión-previa-por-tarea) para P3. Leer las fichas de las rutas tocadas y vincular la operación con un ejemplo real, su prueba y el control manual que falte. Conservar las decisiones vigentes.

- **Contrato.** «Leé el maestro, ia-p3-atencion y sus referencias. Confirmá K0 y K1 del tramo autorizado. Detené solo el tramo sin evidencia o decisión, sin ampliar alcance».
- **Back.** «Aplicá el contrato para la cola, la ayuda y la transferencia. Seguí las filas de back y compartidas. Probá denegación y recuperación en la capa dueña. No uses proveedores reales sin permiso».
- **Front.** «Usá el contrato y las guías agente, atencion, operador. Cubrí los estados asignados a P3 en ambos anchos, permisos y errores, preservando los tableros aprobados. Probá también la navegación directa.»

## Revisión y cierre

Revisar uso real, entradas hostiles, volumen, reglas y diferencias con la spec. Revisión adversarial de las filas que toquen identidad, permisos, efectos externos, datos o aislamiento. Aplicar [cierre común](../../plan-maestro.md#cierre-y-regresiones). No acreditar un caso pendiente con un doble de proveedor.

## Verificación de la etapa

Comprobar IdWhatsApp, IdCuenta e IdPolitica en las guías ia-identidad-escritorio e ia-identidad-telefono. Verificar la denegación con permisos retirados en el caso de esta etapa.

Sumar CtxCanal y CtxPersona en las guías ia-contexto-escritorio y ia-contexto-telefono del Estudio. Probar volver y quitar referencia sin guardar ni perder filtros. Contrastar interfaz, voz y texto con la misma autorización donde corresponda. Distinguir simulación, experiencia en dispositivo y prueba real.

Recorrer Camila → asistente → Ana → Marcos → asistente. Repetir con ayuda apagada, sin saldo y con toma simultánea. En teléfono autorizado validar texto, nota de voz y ausencia de salida tardía.

Usar en el front scripts/test-e2e-real-assistant.mjs, scripts/recorrido-usuario.mjs y scripts/capturar-etapa.mjs. Incorporar antes el mapeo de ia-p3-atencion a las guías y tableros del inventario, sin asumir que el selector ya admite la clave. Galería a 1440, 390 y 320, con revisión intermedia a 768.

## Relación con otras etapas

Usa P1 para nuevas capacidades y P2 para nuevas modalidades. La atención existente puede mejorar antes. Exige KAN-667 y 321 para salida fuera de ventana. Deja toma y pausa para P4.

## Cambios al contrato

## Para decidir

Recomiendo ayuda a demanda en bandejas nuevas, con opciones automática y apagada. Alternativa, automática de entrada. Recomiendo continuidad por motivo y pasos confirmados, con resumen generado opcional. Definir si la bandeja humana web se incluye en esta entrega o en una ampliación.
