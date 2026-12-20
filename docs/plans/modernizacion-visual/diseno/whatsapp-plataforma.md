# WhatsApp de Plataforma · Diseño V2F

_Fecha de origen · 2026-12-16_

**Estado:** insumo · se retira cuando la decisión visual se incorpore a los lienzos y las fichas y se asignen las pruebas pendientes a la implementación.

[Modernización progresiva](../plan-maestro.md#v2f-aprobada) · Diseño aprobado el 16/12/2026 con las mejoras de 15, 27 y 32. Las catorce fuentes históricas quedan para comparación. El [Estudio del front](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/79a8d3b04666eeb1ada1346b044d456b5c3ecc2a/docs/design/estudio/V2F-WhatsApp/README.md) reúne 32 pantallas y 146 situaciones adicionales, en escritorio y celular con Genérico, Nexobyte, Tower Travel y Del Sud. Cada paso representa una tarea o una decisión, incluidos diálogos y hojas móviles. Se mantienen las seis rutas actuales. No se programa la aplicación ni se opera sobre Meta.

## Alcance por acceso y origen

Operador de Plataforma con permisos individuales. No se ingresa en ninguna organización. Leer [WhatsApp](../../../features/whatsapp.md), [Atención](../../../features/whatsapp-atencion.md), [Números](../../../features/whatsapp-numeros.md), [Plantillas](../../../features/whatsapp-plantillas-y-difusiones.md), [entrega](../../../features/whatsapp-entrega.md), [privacidad](../../../features/whatsapp-privacidad.md), [ADR 0038](../../../decisions/0038-whatsapp-de-atencion.md) y [ADR 0049](../../../decisions/0049-precisiones-whatsapp-y-asistente.md). Los componentes citados viven bajo `src/modules/whatsapp` del front. Conservar el aislamiento del módulo y las rutas instaladas. Si se retira, desaparecen las entradas y el resto de la navegación continúa.

| Pasos | Ruta a partir de `/plataforma/whatsapp` | Permiso y pieza del front | Fuentes y capítulos de V1E |
|---|---|---|---|
| 01–02 | Raíz | `platform.whatsapp.attend` · `PlatformChatsPage` y `ChatsWorkspace` | `Plat-WA-Chats` en ambas vistas. 01–03, 09–11. |
| 03–08 | `/consultas/:conversationId` | Atención · `ConversationView`. Para abrir una cuenta vinculada exigir además `platform.accounts.read`. | `Plat-WA-Chats` y `M-Plat-WA-Conversacion`. Base2 complementa el resultado incierto. 04, 07, 09–11. |
| 09–16 | `/numero` | `platform.whatsapp.manage` · `PlatformNumberPage`, `useConnectNumber` y avisos de pago, restricción y reconexión | `Plat-WA-Numero` y `Plat-WA-Alta` con ambas parejas. 04–08, 11. |
| 17–20 | `/bot` | Administración de WhatsApp · `PlatformBotPage`, `BotScreen` | `Plat-WA-Bot` en ambas vistas, `Plat-WA-Bot-Recorrido` y pestaña Recorrido del celular. 04–07, 10. |
| 21–24 | `/equipos` | Administración de WhatsApp · `PlatformTeamsPage`, `TeamDialog` | `Plat-WA-Equipos` y su par móvil. 03–06, 10–11. |
| 25–32 | `/plantillas` | Administración de WhatsApp · `PlatformTemplatesPage`, `TemplateDialog` | `Plat-WA-Plantillas` y su par móvil. 03–09, 11–12. |

Las fuentes Base2 no se descuentan dos veces. Su clasificación se conserva en V6. Los países habilitados para códigos y la retención se administran con `platform.settings.manage` en [V2D](administracion-global.md). El acceso de atención no concede administración, ni a la inversa. Comprobar los dos permisos juntos y por separado. Las bandejas, contactos, difusiones, asistentes y formularios de Organización, los mensajes personales y N7 mantienen sus propios recorridos.

## Recorrido y casos

En el visor elegí el paso y después la situación. La numeración de casos corresponde al PDF adicional. En los dos PDF la primera página de cada entrada es cuatro veces el índice anterior más uno. Las marcas se presentan en el orden del encabezado. El visor permite desplazarse y el PDF conserva el primer encuadre. La referencia se elige por tarea cuando el estado no tenía un lienzo propio.

| Paso | Tarea | Acción y resultado esperados | Casos adicionales |
|---|---|---|---|
| 01 | Consultas | Buscá por nombre o número. En escritorio se ven lista y conversación. En celular se abre primero la lista. | 01 Cargando consultas · 02 Sin consultas · 03 Error de lectura · 04 Sin permiso de atención · 05 Límite de solicitudes · 06 Nombre largo |
| 02 | Filtros de consultas | Combiná equipo y estado. Al volver del chat se mantienen los filtros y el total de la bandeja. | 07 Solo sin tomar · 08 Sin coincidencias · 09 Equipo de soporte · 10 Sin leer |
| 03 | Tomar una consulta | Una consulta sin tomar se puede tomar o responder. Si otra persona se adelanta, el mensaje propio no sale. | 11 Tomando la consulta · 12 Otra persona la tomó · 13 Conversación no disponible · 14 Error al cargar el historial |
| 04 | Responder y dejar notas | Compará la respuesta a Lucía con la nota interna. La nota solo queda en el equipo. | 15 Nota interna · 16 Nota guardada · 17 Mensaje entregado · 18 Mensaje vacío · 19 Archivo recibido · 20 Contenido vencido · 21 Número desconectado |
| 05 | Acciones del chat | Ver la cuenta exige una cuenta vinculada y permiso de lectura. No hay bandejas de Organización ni acciones del Asistente. | 22 Sin vínculo de cuenta · 23 Sin lectura de cuentas · 24 Acceso a la ficha · 25 Permiso revocado |
| 06 | Pasar una consulta | Enviar a un equipo la deja sin tomar. Pasarla a un operador activo y autorizado se la asigna. | 26 Operadores disponibles · 27 Pasada a un equipo · 28 Pasada a una persona · 29 Sin destinos · 30 Operador inactivo |
| 07 | Ventana cerrada | Al pasar 24 horas se bloquea el texto libre. Continuá con una plantilla aprobada y revisá los datos. | 31 Elegir plantilla · 32 Vista previa y costo · 33 Sin plantillas aprobadas · 34 Tarifa no disponible · 35 Dato obligatorio · 36 Envío solicitado · 37 Sin medio de pago |
| 08 | Envío sin confirmar | Revisá la entrega de un mensaje pendiente. Marcarlo como revisado no lo vuelve a enviar ni acredita entrega. | 38 Por qué quedó sin confirmar · 39 Revisado por el operador · 40 No permitido · 41 Ventana vencida · 42 No entregado · 43 Demasiados envíos · 44 Reconexión necesaria · 45 Permiso de Meta · 46 Proveedor no disponible · 47 Mensaje rechazado |
| 09 | Número de Plataforma | Un único número para códigos, invitaciones y avisos. Conectar otro lo reemplaza. No hay acción de desconexión. | 48 Menú del número · 49 Cargando el número · 50 No se pudo consultar · 51 Sin administración · 52 Nombre comercial extenso |
| 10 | Atención de consultas | Compará la atención habilitada y deshabilitada. El ingreso y los avisos del sistema se mantienen. | 53 Consultas habilitadas · 54 Guardando la atención · 55 Se modificó el número · 56 Espera antes de guardar |
| 11 | Medio de pago y consumo | Diferenciá los mensajes de servicio dentro del cupo de los códigos y avisos que requieren medio de pago. | 57 Cupo agotado · 58 Comprobando el pago · 59 Sigue faltando el pago · 60 Pago verificado |
| 12 | Reconectar el número | La reconexión del mismo número mantiene su identidad. Una restricción de Meta requiere otro tratamiento. | 61 Número restringido · 62 Acciones de reconexión · 63 Reconectando · 64 Mismo número reconectado · 65 No se pudo reconectar |
| 13 | Primer número | Verificá disponibilidad del alta integrada y la salida si la conexión no está configurada. | 66 Alta no configurada · 67 Preparar la conexión |
| 14 | Conectar con Meta | Ventana externa representada localmente. No ingreses credenciales. Compará cancelación, vencimiento y conectando. | 68 Cancelación en Meta · 69 Autorización vencida · 70 Error de Meta · 71 Conectando |
| 15 | Reemplazar el número | Revisá qué número se reemplaza antes de continuar. La conexión anterior se conserva si se cancela. | 72 Conservar el número · 73 Autorizar otro número |
| 16 | Resultado de conexión | Solo se cambia la ficha cuando hay resultado confirmado. Revisá errores y número o cuenta de Meta ya vinculados. | 74 Número ocupado · 75 Cuenta de Meta ocupada · 76 Alta sin respuesta · 77 Conexión comprobada |
| 17 | Bot de Plataforma | La bienvenida y el mensaje fuera de horario siempre existen. El primer lugar del menú pertenece al ingreso. | 78 Editar bienvenida · 79 Cargando el bot · 80 Falló la carga · 81 Sin acceso al bot · 82 Bot guardado |
| 18 | Bienvenida y horarios | Revisá zona, días, horarios de atención y mensaje alternativo. Abrí un día para editar su tramo. | 83 Editar un día · 84 Día cerrado · 85 Intervalo inválido · 86 Texto obligatorio · 87 Conflicto de horarios |
| 19 | Opciones del menú | Cada opción puede pasar a un equipo o responder un texto. La opción de ingreso es fija y ocupa un lugar. | 88 Responder un texto · 89 Editar opción · 90 Quitar opción · 91 Cambiar de acción · 92 Sin equipos · 93 Menú completo · 94 Versión anterior |
| 20 | Recorrido del bot | Contrastá una cuenta activa, un operador y una persona sin registrar según el país y la política de registro. | 95 Operador de Plataforma · 96 Registro abierto · 97 Registro cerrado · 98 País sin alta · 99 Fuera de horario · 100 Consultas apagadas |
| 21 | Equipos | Los equipos agrupan operadores y distribuyen consultas. No conceden permisos para leer la bandeja. | 101 Sin equipos creados · 102 Cargando equipos · 103 Error de lectura · 104 Sin acceso a equipos · 105 Nombre extenso |
| 22 | Crear equipo | Elegí operadores activos y configurá el aviso por correo cuando nadie toma la consulta. | 106 Elegir operadores · 107 Sin operadores disponibles · 108 Nombre obligatorio · 109 Equipo creado |
| 23 | Editar equipo | Validá nombre único, integrantes, aviso y concurrencia. Un equipo de Plataforma no usa roles de empresa. | 110 Nombre ocupado · 111 Sin integrantes · 112 Aviso desactivado · 113 Edición simultánea · 114 Equipo actualizado |
| 24 | Borrar equipo | Confirmá el efecto sobre el bot y las conversaciones. Los chats quedan sin equipo y mantienen su historia. | 115 Borrando el equipo · 116 Equipo borrado · 117 No se pudo borrar |
| 25 | Plantillas para consultas | Separá las plantillas de Utilidad de las plantillas del sistema. Buscá por nombre y compará el estado en Meta. | 118 Sin plantillas · 119 Búsqueda sin resultados · 120 Cargando plantillas · 121 Error al leer plantillas · 122 Sin acceso a plantillas · 123 Vista de una plantilla |
| 26 | Nueva plantilla | Escribí el nombre y el cuerpo en el idioma elegido. En Plataforma solo se crea una plantilla de Utilidad. | 124 Falta conectar un número · 125 Campos obligatorios · 126 Nombre ya usado · 127 Duplicar y corregir |
| 27 | Variables y vista previa | Cada variable requiere nombre y ejemplo. Compará el texto de origen con la vista previa antes de mandarlo. | 128 Falta el nombre · 129 Falta el ejemplo · 130 Así llega |
| 28 | Revisión de Meta | La recepción de una plantilla para revisión no implica aprobación. El listado muestra el último estado conocido. | 131 Enviando a revisión · 132 Meta no recibió el pedido · 133 Aprobada · 134 Pausada · 135 Límite de solicitudes |
| 29 | Plantilla rechazada | Consultá el motivo, duplicá y corregí. Conservá la plantilla original hasta obtener una nueva decisión. | 136 Rechazo sin motivo · 137 Texto corregido |
| 30 | Eliminar plantilla | Revisá la plantilla elegida. Si el borrado no se confirma, conservar el estado pendiente sin repetirlo. | 138 Borrado pendiente · 139 Borrado confirmado · 140 Error al borrar |
| 31 | Plantillas del sistema | Inventario protegido de mensajes del núcleo. Navegación por páginas, idioma y estado. Sin altas ni borrado. | 141 Segunda página · 142 Sin coincidencias del sistema · 143 Cargando el inventario |
| 32 | Detalle del sistema | Vista de consulta con ejemplo enmascarado. Sin acciones de edición, duplicación, envío ni borrado. | 144 Texto en inglés · 145 Aviso de método · 146 Invitación de organización |

## Criterios de aceptación para revisar

### Consultas y atención

- En escritorio mantener la lista junto al hilo. En teléfono, abrir el hilo a pantalla completa y regresar al criterio anterior. Probar nombre, teléfono, equipo, todas, sin tomar y propias. Sin leer es un indicador. El conteo de sin tomar corresponde a la bandeja, independiente del filtro. Un equipo no recorta permisos de lectura.
- Usar la conversación de Lucía para recorrer la simulación. Los otros contactos son ejemplos de lista. Contrastar dos operadores sobre la misma consulta. Si uno toma primero, el otro ve quién lo hizo y su mensaje no se envía. Una respuesta directa toma la consulta. Una nota se presenta con autor, identificación interna y sin confirmación de entrega externa.
- Al pasar a un equipo dejar sin tomar. Al pasar a una persona verificar su estado y permiso vigentes. Si desaparece el destino, conservar la consulta sin reasignar. Verificar revocación durante la vista, baja del operador, mensaje vencido sin contenido y acceso denegado sin información residual.
- Pasadas 24 horas verificar que el texto libre no se pueda enviar. Consultar las plantillas utilizables en esa cuenta. Mostrar destinatario, variables, vista previa y costo cuando esté disponible. No inferir gratuidad por falta de tarifa. En la vista sin tarifa conservar la acción de mandar, sujeta a las validaciones de envío del servidor.
- Ante resultado incierto no repetir. Separar «revisado» de «entregado». Mantener motivo seguro y salida específica para restricción, vencimiento, falta de permiso, error de proveedor o cuota. El estado ilustrado no genera un segundo envío.

### Número y conexión

- Un solo número vigente. No ofrecer desconexión. Encender o apagar consultas cambia la atención, conserva el bot de ingreso y los servicios del núcleo. Mostrar la última lectura confirmada y releer ante conflicto de versión. Sin medio de pago deben distinguirse el correo para códigos y avisos y el cupo disponible para consultas. Mes de Plataforma en UTC. Límites y tarifas de ejemplo no constituyen configuración.
- Probar primera alta disponible e indisponible, cancelación, autorización vencida, conflicto de número o cuenta, espera y respuesta perdida. No mostrar dueño ajeno, PIN, identificadores sensibles ni credenciales. Reconectar el mismo número y reemplazarlo por otro tienen consecuencias distintas. Verificar la conexión antes de declarar éxito. No confundir una restricción de Meta con una autorización vencida.
- En 15, antes de continuar a Meta, identificar el número vigente y explicar el efecto del reemplazo en los servicios. Al cancelar se conserva la conexión actual. La ventana externa es una representación local sin formulario de credenciales. La integración real exige pruebas autorizadas específicas.

### Bot y equipos

- Verificar mensajes obligatorios, horario civil y zona. En el menú el botón de ingreso queda primero, protegido y ocupa una de diez posiciones. Probar texto frente a derivación, cambio de acción, menú lleno y conflicto. El bot no se apaga. No incluir la sección de promociones de Organización.
- Contrastar cuenta activa, operador y desconocido. El operador recibe la respuesta neutra. Un desconocido recibe alta si registro y país lo permiten, en caso contrario ingreso y recuperación. No mostrar vínculos secretos ni incorporar teléfonos a la URL. La maqueta representa las ramas sin ejecutar el bot.
- Solo operadores activos. Nombre único y al menos un integrante. Los avisos se configuran por equipo. Verificar que no se repitan mientras siga la misma espera. Eliminar exige entender el efecto en el menú y en las conversaciones. La pertenencia a un equipo no habilita el acceso a Consultas.

### Plantillas

- Plataforma crea Utilidad para consultas. No incorporar Marketing, difusiones ni encabezados de documento del editor de Organización. Verificar nombre, variables consecutivas, ejemplos y número vigente. Se aprobó extender la vista previa de 27 a Utilidad de Plataforma. Los datos de la muestra se reinician al navegar.
- Diferenciar recepción en Meta, revisión, aprobación, rechazo, pausa y eliminación sin confirmar. Una plantilla rechazada se duplica y corrige con otro nombre. Conservar la original y no confundir una sincronización con una orden de envío.
- El inventario de sistema es de lectura. En 32 se aprobó inspeccionar el contenido por idioma disponible con datos de ejemplo y códigos enmascarados. No incluir códigos, botones de edición o duplicación, borrado ni envío. Cotejar nombres, idiomas y categorías con [el catálogo del sistema](../../../operations/whatsapp-plantillas.md). Los seis ejemplos no sustituyen el inventario completo.

## Entrega y límites

Los recorridos de [escritorio](http://127.0.0.1:4202/?tablero=V2F-Consultas&marca=generico) y [celular](http://127.0.0.1:4202/?tablero=M-V2F-Consultas&marca=generico) del Estudio contienen 178 pasos cada uno. Para ubicar un caso de la última columna, sumar 32 a su número. En 15 comparar V2F-Reemplazar y su par con prefijo M-, en 27 V2F-Variables y en 32 V2F-Detalle. La aprobación visual no acredita que las tres mejoras estén implementadas. Mantenerlas fuera del manual operativo hasta probarlas.

Revisar las dos vistas de 1440 × 900 y 390 × 844, redistribución a 768 y 320, nombres largos, botones compactos y controles alcanzables, desplazamiento de la hoja, retorno y foco. El prototipo ilustra estados y enlaces locales. Verificar en implementación las autorizaciones en servidor, concurrencia real, paginación, accesibilidad con lector, textos en inglés, teclado virtual, errores del proveedor, idempotencia y entrega entre réplicas. Las pruebas de Meta quedan fuera del diseño.
