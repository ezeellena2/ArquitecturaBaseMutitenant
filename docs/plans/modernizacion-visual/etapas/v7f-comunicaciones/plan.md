# V7F · WhatsApp, Asistente e integraciones

_Fecha de origen · 2026-12-23_

**Estado:** en curso · adopción de la decisión 333 por familias.

**Spec:** [Alcance, matriz y pruebas](spec.md)

## Forma de trabajo

Seguir la tabla F y sus 146 parejas. Una tarea agrupa las variantes que comparten anfitrión. Reutilizar componentes del front, validar el comportamiento y contrastar el resultado contra el lienzo. La distribución no modifica el alcance de los perfiles.

| Tarea | Alcance | Estado |
|---|---|---|
| K0 y K1 | V7E, inventario y contrato vigente | Bases comprobadas |
| B1 | Manual y verificación de cambios visibles | WhatsApp (#178), historial (#179) y consultas rápidas (#181) publicados. Resto en curso |
| F1 | Consultas, bandejas y conversación. F002–F009, F070–F081, F112–F113 y F125–F126 | Integrada en el front (#67) |
| F2 | Equipos y plantillas. F022–F033 y F102–F104, F106–F109 | Integrada en el front (#67) |
| F3 | Contactos, teléfonos y difusiones. F082–F089, F110–F111, F127 y F133 | Integrada en el front (#67) |
| F4 | Números y conexiones. F010–F017, F090–F097 | Integrada en el front (#67). Conexión externa pendiente |
| F5 | Bots, política y pendientes. F018–F021, F098–F101, F105, F114–F116, F128, F132 | Integrada en el front (#67) salvo F114–F116, que dependen de la decisión 323. La lista compacta de «Preguntas sin respuesta» la toma V7G |
| F6 | F001 y cruce de asistencia a organizaciones | Permisos de la ficha contrastados. La lista compartida va con F8. El pedido de asistencia con hora de fin (F141) es una función nueva y queda afuera |
| F7 | Asistente. F034–F069, F117–F124 y F129–F131 | En curso. Integrados el historial (#68) y las consultas rápidas (#69). La conversación y las propuestas van en una entrega. La configuración, en otra, con la configuración operativa |
| F8 | Integraciones y consumo. F134–F146 | En curso. Integraciones, con la conversación. Consumo, con la configuración. F142, F145 y F146 son funciones nuevas y quedan afuera |

## Contrato

### K0 · Dependencias y alternativas

La integración de Identidad y cuenta se comprobó en los dos repositorios. Usar los anfitriones y clientes actuales. La alternativa de montar otra aplicación por marca duplicaría la sesión, la navegación y los controles. Mantener la selección de marca, las consultas y los permisos de la sesión actual.

### K1 · Operaciones autorizadas (R)

Usar la [matriz](spec.md#matriz-por-operación). Verificar que el perfil y la bandeja elegidos siguen autorizados al confirmar. Mantener la diferencia entre una lectura del estado, una propuesta y un envío. Marcar como parciales los anfitriones condicionados por otras decisiones.

## Back

### B1 · Manual y verificación (R)

Actualizar el manual de cada tarea afectada, captura con datos de prueba y sección Para probar. Validar impacto, enlaces y sitio. Probar con servidor y transporte de pruebas sin proveedores. No cambiar servicios, permisos ni contrato.

## Front

### F1 · Atención y Mensajes (R)

En `src/modules/whatsapp`, partir de ChatsWorkspace, ConversationItem, ConversationView y MessagesPage. Mantener selección en escritorio y regreso en teléfono. Si el panel de escritorio no admite dos columnas, abrir el hilo por su ruta y volver a la lista con los filtros, sin seleccionar ni leer el primero automáticamente. Probar cambio rápido de bandeja, consulta no tomada, transferencia, nota interna, adjunto, sesión sin ventana, entrega incierta y Flow. Comprobar las pruebas de chats y mensajes personales.

### F2 · Equipos y plantillas (R)

TeamsPage y TemplatesPage de ambos ámbitos. Aplicar H10 y H11. Verificar con sus pruebas la identidad, el detalle, los motivos de inhabilitación, el último equipo, la revisión y la protección de las plantillas de sistema. No confundir las acciones de Plataforma con permisos de Organización.

### F3 · Contactos, carga y difusiones (R)

ContactsPage, ContactPage, LoadPhonesPage, BroadcastsPage, NewBroadcastPage y BroadcastPage. Aplicar H08 y H09. Verificar lista, regreso, promociones, origen y fecha, conflicto al editar, consentimiento, exclusión de destinos y entrega incierta. Usar las pruebas de cada página y el cruce con invitaciones.

### F4 · Números (R)

PlatformNumberPage y NumbersPage. Aplicar H13. Comprobar el número sin conexión, primer alta, reemplazo, asignación y desconexión. Distinguir calidad, cobro y estado de autorización. Usar los fixtures de conexión sin abrir Meta.

### F5 · Bot y configuración (R)

BotPage, PlatformBotPage, WhatsAppSettingsPage y UnansweredTopicsPage. Conservar los horarios por zona, límites del acceso, cambios sin guardar y versión actual. Verificar el modo consulta, el cambio de número y la vuelta desde el editor. Comparar las acciones de pendientes con la decisión 323 antes de ofrecerlas.

### F6 · Cruce de integraciones (R)

Contrastar el acceso de Plataforma desde la organización, estado, sesión de asistencia, enlace de regreso y límites de lectura. Usar la ficha existente y sus pruebas. No ampliar los permisos de F141.

### F7 · Asistente (R)

Después del tramo de WhatsApp, relevar en el código integrado los cambios del punto 10. Revisar conversación, historial, propuestas, retenidos, cuotas y consumo. Probar exclusiones, revocación y cancelación. Conservar el acceso de cada cuenta y los recursos es/en.

### F8 · Integraciones y consumo (R)

Después de F7, usar IntegrationList, IntegrationSecretDialog, PlatformIntegrationTab y las vistas vigentes de permisos y consumo. Probar vuelta, cambio de actor, caducidad, rotación y ausencia de permisos. No guardar imágenes con credenciales ni acceder a proveedores.

## IA, reportes y MCP de la etapa

Mantener las capacidades actuales. Distinguir las herramientas permitidas de la integración habilitada. La asistencia no hereda permisos de los clientes. Aplicar la spec para los límites de P2, P5 y 323.

## Revisión y cierre

Pruebas dirigidas por tarea y compilación conjunta, lint, traducciones, tema y detectores. Coordinar revisión independiente e integración. Evitar repetir verificaciones aprobadas. Documentar las diferencias visuales y pruebas físicas pendientes.

## Verificación de la etapa v7f-comunicaciones

Contrato, galería y recorrido en ambos tamaños. Revisar foco, teclado, textos largos, errores y destino. Comprobar 320, 390, 767, 768 y 1440, con Genérico, Nexobyte, Tower Travel y Del Sud. Diferenciar datos simulados, servidor local y controles físicos. La prueba del transporte real requiere autorización separada.

| Comprobación | Alcance |
|---|---|
| WhatsApp con servidor local | 15 pasos en escritorio y 15 en celular con transporte controlado. Incluye recarga del número y privacidad de notas. Los ajustes posteriores de ancho se verifican en navegador con datos simulados. |
| Proveedores y accesibilidad | Sin prueba de Meta real. Teléfono físico, lector y zoom nativo diferidos. |
| Cierre | Pendiente de las familias restantes. La pasada visual en las cuatro marcas es una sola, con V7H. |

## Relación con otras etapas

V7E integrado habilita el tramo inicial. V7G conserva las carpetas para E26. V7H verifica el inventario transversal, en especial H08–H11 y H13.

## Cambios al contrato

Ninguno.
