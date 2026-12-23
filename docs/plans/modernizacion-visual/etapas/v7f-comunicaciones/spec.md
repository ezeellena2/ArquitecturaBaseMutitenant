# V7F · WhatsApp, Asistente e integraciones

_Fecha de origen · 2026-12-23_

**Estado:** en curso · diseño aprobado por la decisión 333. [Plan y verificación](plan.md).

## Qué leer

[Decisión y límites](../v7a-modernizacion-visual/spec.md#cierre-visual-de-v7f), [WhatsApp](../../../../features/whatsapp.md), [atención](../../../../features/whatsapp-atencion.md), [números](../../../../features/whatsapp-numeros.md), [contactos](../../../../features/whatsapp-contactos.md), [difusiones](../../../../features/whatsapp-plantillas-y-difusiones.md), [entrega](../../../../features/whatsapp-entrega.md), [Flows](../../../../features/whatsapp-flows.md), [Asistente](../../../../features/asistente.md) y [MCP](../../../../features/mcp.md).

## Qué se construye

Adoptar en los anfitriones actuales las 146 parejas y 1.157 situaciones de referencia por dispositivo. Primero WhatsApp, luego el Asistente, por último integraciones y consumo. La aprobación de una escena no habilita acciones ni concede acceso. Conservar los módulos quitables y la navegación del acceso activo.

## Pantallas

La tabla F de `docs/design/estudio/V7A/README.md` del front identifica las fuentes. Las variantes LC3 y LC4 definen la composición compacta. La identidad abre la conversación o el detalle según la tarea. En listas de gestión, reservar ⋮ a las acciones disponibles. Una fila de consulta sin operaciones conserva su identidad accionable, sin menú vacío. Volver conserva búsqueda, página, filtros, selección y foco si siguen autorizados.

| Familia | Tareas | Parejas | Situaciones |
|---|---|---|---|
| WhatsApp | F001–F033, F070–F116, F125–F128, F132–F133 | 86 | 571 |
| Asistente y propuestas | F034–F069, F117–F124, F129–F131 | 47 | 261 |
| Integraciones y consumo | F134–F146 | 13 | 325 |

## Contrato

Sin nuevas rutas ni DTO. La bandeja y el acceso determinan el cliente. Reutilizar identificadores, filtros, paginado, cultura, zona, clave de idempotencia y versión. No crear un segundo envío por reapertura del diálogo, regreso, cambio de marca o entrega incierta. Las vistas que presentan un plazo usan la hora de la operación y la zona del servicio. La interfaz no deduce el consentimiento ni la entrega de un mensaje.

## Matriz por operación

| Acción y acceso | Autoridad | Control | Aceptación |
|---|---|---|---|
| Leer y atender consultas de Plataforma | platform.whatsapp.attend | No mezclar con atención de una organización. Consultar una cuenta requiere su propio permiso | Sin gestión del número se puede atender. Revocar atención retira conversación y acciones |
| Administrar número, bot, equipos y plantillas de Plataforma | platform.whatsapp.manage y para configuración platform.settings.manage | Diferenciar las plantillas protegidas de las de consulta | Detalle protegido sin edición, cierre con foco, costo y calidad según respuesta |
| Leer y atender chats de Organización | whatsapp.customers o whatsapp.internal según bandeja. Para cambiar modo, también whatsapp.manage | Conservar el destinatario al abrir, comprobar vigencia al confirmar y descartar resultados tardíos de otra bandeja | Dos responsables intentan tomar. El perdedor relee. La nota no se envía al cliente |
| Adjuntar, responder o enviar Flow | Permiso de la conversación y autorización vigente del formulario | Distinguir consentimiento, ventana, última respuesta y estado de guardado | Cierre de ventana, envío sin confirmar, respuesta guardada y rechazo sin repetición automática |
| Consultar contactos y difusiones | whatsapp.customers y whatsapp.broadcasts, respectivamente | Mostrar baja promocional, terminación de número, estado y fecha. Distinguir cero y ausencia de dato | Homónimos, filtro y retorno. Una baja posterior invalida la muestra anterior |
| Administrar recursos de Organización | whatsapp.manage. Para configuración settings.read y settings.manage. Cargar teléfonos requiere users.invite | Separar la administración de la lectura del chat. Respetar estado actual y conflictos de edición | Variantes por idioma, equipo en uso, desconexión, demora, pérdida de permiso y confirmación |
| Leer Mensajes personales | Sesión personal y vínculo actual | Conservar conversación en su organización de origen. No exponer notas internas | Cambio de perfil y desvinculación sin contenido anterior |
| Consultar y proponer con el Asistente | Cuenta, acceso, módulo, operación y ámbito efectivos | Distinguir cuota de uso, costo, proveedor, borrador y confirmación | Cambio de actor, propuesta desactualizada, cancelación, rechazo y cupo agotado |
| Administrar integraciones entrantes | Permisos del anfitrión y asistencia vigente cuando corresponda | Secreto de entrega única. Distinguir permisos de herramientas, permiso de rol y habilitación del operador | Volver no revela el secreto. Caducidad, rotación y baja no amplían alcance |

## Datos

Conservar los campos de referencia de cada tarea. H08 muestra contacto, promociones y número enmascarado. H09 separa estado y fecha. H10 separa bandeja y plazo del equipo. H11 identifica plantilla, estado e idioma. H13 identifica terminación, estado y atención. Las personas del equipo, el tipo y la fecha de la plantilla, el consumo y el nombre verificado del número corresponden al detalle autorizado. No suplir campos ausentes con datos ficticios en producto.

## Pasos

1. Ingresar con la cuenta y el perfil de la tarea. Comprobar menú, submenú, título y contexto.
2. Buscar, abrir desde el nombre y volver. Abrir ⋮ con teclado y desde la superficie táctil. Cerrar y comprobar el foco.
3. Probar un cambio de ámbito o de permisos mientras carga. Revisar los efectos de una confirmación desde otra sesión.
4. Probar error, vacío, dato largo, espera y reintento. Comprobar el destino y una única acción efectiva cuando el servidor la admite.

## Aceptación de contrato

Verificar en el entorno local el destino, los códigos de respuesta y la relectura de lo cambiado. Separar los escenarios de componentes de la evidencia del servidor. Usar el transporte de pruebas. No iniciar servicios externos ni presentar datos del arnés como evidencia de entrega por Meta.

## Acciones del asistente

Conservar el registro de herramientas, las exclusiones humanas y los permisos vigentes. La interfaz no ejecuta propuestas al abrirlas. Sin modificación de la arquitectura de IA, del contrato de herramientas, de reportes ni de MCP.

## Qué verificar al arrancar

Confirmar V7E integrado, ausencia de reservas incompatibles, vigencia de cada anfitrión y coincidencia con la tabla F. Revisar las rutas del punto 10 antes del segundo tramo. Comparar los cambios sobre las fuentes integradas.

## Fuera de esta etapa

F114–F116 conservan el límite de la decisión 323. F141 requiere asistencia vigente. F143–F144 mantienen los permisos de sus anfitriones. F145–F146 usan la consulta existente. Sin reactivación de módulos, nuevos modelos de P2, salidas de P5, nuevas capacidades MCP ni cambios de producto derivados de los ejemplos.

## Cómo se cierra

Comparar ambos tamaños y cuatro marcas, probar en español e inglés, confirmar contrato y retorno, manual y controles por tramo. La revisión conjunta, la integración y la verificación se acreditan por separado. El control físico diferido no se acredita con un navegador.
