# P5 · MCP propio, externo y local

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · propuesta sin autorización de implementación. [Plan maestro](../../plan-maestro.md).

**Spec:** [P5 · contrato y escenarios](spec.md)

Exponer capacidades propias y conectar otras sin mezclar identidades, canales ni permisos. Alcance original · IA-07 e IA-08 · B9/F9, B10/F10, B11/F11 y A5.

## Forma de trabajo

Tras autorización, contrato primero y luego back y front en paralelo. Seguir las cinco fases de [conducción](../../../../guides/conducir-una-etapa.md) y los dos hitos del maestro. Cada tarea lleva test dirigido y build del repo afectado. Referencias de partida · McpCapabilityCatalog y el área de Integraciones.

## Contrato

**Aceptación T23 · 28/12/2026.** En la prueba de delegación sumar cliente simulado con recurso cambiado, revocación y sesión vencida. Mantener KAN-476 como cliente saliente independiente.

Aplicar el [contrato transversal de identidad por canal](../ia-p1-capacidades/spec-parte-identidad.md) en la tarea «Delegación por cliente».

Aplicar [un motor de preguntas, varios canales](../../plan-maestro.md#un-motor-de-preguntas-varios-canales). Ver la tarea Resolución y el alcance específico de la spec. Se conserva la funcionalidad del área con el panel cerrado o el módulo apagado.

Aplicar el [contrato de la spec](spec.md#contrato-) y el [contrato común](../../plan-maestro.md#contrato-común). En K1 cotejar rutas, cuerpos, errores, cuotas, permisos, versiones y estados del front con OpenAPI. Mantener el comportamiento anterior hasta habilitar la capacidad.

## Tareas

| ID | Responsable | Trabajo y prueba de aceptación | Estado |
|---|---|---|---|
| K0 | Contrato | Verificar alcance de KAN-341 y KAN-476, autenticación de Integraciones, McpToolEndpoint, McpCapabilityCatalog, ExternalHttpClientExtensions y K0 por cliente. Contrastar 0079 con los cambios propuestos antes de ampliar exposición. | Pendiente |
| K1 | Contrato y diseño | Separar entrada técnica, delegación personal, salida remota y puente. Revisar cada límite de ADR 0079. Partir de McpCapabilityCatalogTests y McpActionInvokerTests para comparar listar, invocar y revocar sin republicar. Fijar el contrato, la matriz y las diferencias de diseño antes de dividir tareas. | Pendiente |
| Entrada | Back y front B9/F9 | En Api/Modules/Integrations/Mcp y área de integraciones probar clientes técnicos existentes, catálogo por rol, operador aislado, módulo ausente y herramienta nueva sin editar el asistente. | Pendiente |
| Delegación | Identidad y front B9/F9 | Tras K0 extender autorización separada y consentimiento. Probar token de portal, audiencia ajena, revocación y error de callback. Mostrar URL, alcance y desconexión por cliente. | Pendiente |
| Salida | Back B10 | Consumir KAN-476 en el módulo quitable Modules/McpClient según ADR 0079, por puerto remoto sin transacción local. Probar DNS cambiado, redirección, esquema modificado, cuota, tiempo y 12 llamadas lentas sin bloquear B. | Pendiente |
| Método | Back y front B10/F10 | En administración de conexiones y asignaciones probar cada método del anexo, rotación, pérdida de vínculo y ausencia de sustitución de titular. Separar compatibilidad inicial de ampliaciones. | Pendiente |
| Local | Back y front B11/F11 | Preparar ADR y contrato de instalación antes del puente. Probar firma, instalación ajena, desconexión y baja inmediata local aunque el equipo no responda. Mostrar estado recuperable. | Pendiente |
| Canales | Back y front A5 | Tras enmienda verificar asignación por asistente en WhatsApp, Inicio y Plataforma. Simular homónimos, instrucción engañosa en descripción y revocación en vuelo sin reintentar un efecto incierto. | Pendiente |
| Resolución | Integraciones y front | En McpCapabilityCatalog, selector de herramientas y Centro MCP probar dos operaciones homónimas, un tercero no disponible y una publicación con menos campos. Verificar el listado y la invocación directa. Un adaptador nuevo no agrega casos al agente. | Pendiente |
| Delegación por cliente | Identidad e Integraciones | En la superficie /mcp, el centro de conexiones y el portal aprobar por cliente y destinatario. Simular cliente personal y técnico, salida con identidad individual y puente. Probar token web, recurso incorrecto, vínculo ausente y baja local con proveedor inaccesible. | Pendiente |
| Cierre | Responsables de área | Actualizar mcp, asistente, guía de clientes, autenticación y soporte de instalación. Comprobar enlaces, caso «Para probar», manual por acceso y publicación en Mintlify cuando se entregue la funcionalidad. | Pendiente |

## Texto para los chats

**En cada tarea, también al retomarla.** Aplicar [revisión previa y alternativas](../ia-p0-preparacion/spec.md#revisión-previa-por-tarea) para P5. Leer las fichas de las rutas tocadas y vincular la operación con un ejemplo real, su prueba y el control manual que falte. Conservar las decisiones vigentes.

- **Contrato.** «Leé el maestro, ia-p5-mcp y sus referencias. Confirmá K0 y K1 del tramo autorizado. Detené solo el tramo sin evidencia o decisión, sin ampliar alcance».
- **Back.** «Aplicá el contrato para la entrada, la salida y los métodos de acceso. Seguí las filas de back y compartidas. Probá denegación y recuperación en la capa dueña. No uses proveedores reales sin permiso».
- **Front.** «Usá el contrato y las guías propio, operacion, flujoorg, flujoplat. Cubrí los estados asignados a P5 en ambos anchos, permisos y errores, preservando los tableros aprobados. Probá también la navegación directa.»

## Revisión y cierre

Revisar uso real, entradas hostiles, volumen, reglas y diferencias con la spec. Revisión adversarial de las filas que toquen identidad, permisos, efectos externos, datos o aislamiento. Aplicar [cierre común](../../plan-maestro.md#cierre-y-regresiones). No acreditar un caso pendiente con un doble de proveedor.

## Verificación de la etapa

Comprobar IdAutorizar, IdConexion, IdPolitica e IdCorte en las guías ia-identidad-escritorio e ia-identidad-telefono. Verificar la denegación con permisos retirados en el caso de esta etapa.

Sumar CtxOrigen en las guías ia-contexto-escritorio y ia-contexto-telefono del Estudio. Probar volver y quitar referencia sin guardar ni perder filtros. Contrastar interfaz, voz y texto con la misma autorización donde corresponda. Distinguir simulación, experiencia en dispositivo y prueba real.

En Inicio invitar por acción interna y en otro turno consultar un servidor externo simulado. Conectar y revocar clientes, comprobar que el catálogo propio nunca enumera la herramienta de terceros. Verificar cada cliente real solo con autorización.

Usar en el front scripts/test-e2e-real-assistant.mjs, scripts/recorrido-usuario.mjs y scripts/capturar-etapa.mjs. Incorporar antes el mapeo de ia-p5-mcp a las guías y tableros del inventario, sin asumir que el selector ya admite la clave. Galería a 1440, 390 y 320, con revisión intermedia a 768.

## Relación con otras etapas

Usa P1 para selección. KAN-476 es independiente de SQL y de completar 318. Solo delegación espera K0-OAuth-MCP. Entrega a P6 la proyección de publicaciones autorizadas.

## Cambios al contrato

## Para decidir

Recomiendo HTTPS primero y conservar el puente local como entrega separada para servidores exclusivamente stdio. Alternativa, anticipar el puente con su ciclo completo de soporte. Para Plataforma empezar por lecturas propias.
