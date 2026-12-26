# Soporte · Canales y preguntas

**Estado:** pendiente · parte de la [spec](spec.md). Al programar, la matriz vigente pasa a la ficha `docs/features/soporte.md`.

El pedido es el mismo desde donde se mire. La pantalla, el Asistente, WhatsApp y MCP llaman al mismo servicio, con los permisos de quien pregunta. El canal solo puede **sacar** algo, con su motivo.

## Lo que se declara

Todo vive en las carpetas de Soporte, como pide la Base común de IA. No se edita ningún archivo del Asistente, de WhatsApp ni de MCP. Cada una dice por dónde sale, qué rutas copia, en qué pantalla se ve y un ejemplo escrito como lo diría una persona.

| Clave | Qué da | Permiso | Sale por |
|---|---|---|---|
| `my_helpdesk_requests@1` | los míos: título, tipo, estado y desde cuándo, alta y número. Con los filtros de la pantalla | `helpdesk.request` | Asistente, ícono y WhatsApp. Es de la persona: nunca por MCP |
| `my_helpdesk_request@1` | uno que puedo ver, con su detalle. Es el que relee el ícono en el panel del pedido | `helpdesk.request` y la regla D1 | igual |
| `org_helpdesk_requests@1` | los de toda la organización, con quién los pidió. Sin el detalle | `helpdesk.readall` | todos |
| `org_helpdesk_limits@1` | los topes vigentes | `helpdesk.request` | todos |
| `platform_helpdesk_requests@1` | lo que le mandaron a la plataforma, por organización. Sin el detalle | `platform.helpdesk.read` | el Asistente de Plataforma |
| `platform_helpdesk_settings@1` | los topes con su versión, para prepararle un cambio al operador | `platform.settings.manage` | igual |
| reporte `helpdesk_requests@1` | cuántos, por estado, tipo, origen y fecha de alta | `helpdesk.readall` | todos |
| `helpdesk.create@1` | prepara un pedido con botón | `helpdesk.request` | Asistente, ícono y WhatsApp [decisión 2]; MCP guarda directo [decisión 3] |

**Pantallas:** `business.helpdesk`, `.new` y `.detail`; `platform.helpdesk`, `.detail` y `.settings`. El ícono sabe dónde está la persona por la dirección. En el detalle relee el pedido con `my_helpdesk_request@1` y, en Plataforma, con la fila de la bandeja. Cuatro artículos de ayuda, en es y en: ver los pedidos, pedir, la bandeja y los topes.

### Cuándo anda cada canal

La pantalla no espera nada de esto. Cada canal entra con su parte de la Base de IA.

| Canal | Entra con | Mientras tanto |
|---|---|---|
| Consultar desde el Asistente, el ícono y MCP | E1a. El control de que no falte ninguno, E1b | se mira en la pantalla |
| Consultar por WhatsApp | E2, sin tocar Soporte | contesta el asistente de Internos, como hoy |
| Mandar el pedido con un botón, en la app y por WhatsApp, y por MCP | E3 y, en el chat, la acción probada con la IA de verdad (unos USD 3, con permiso) | ayuda igual y deja el enlace a «Nuevo pedido» |
| Cambiar los topes desde el chat del operador | E4 | en su pantalla |

## Matriz por operación

Las letras llevan a [lo que queda afuera](#lo-que-queda-afuera-y-por-qué).

### S1

| Operación y ruta | Quién y permiso | Pantalla | Asistente: Inicio e ícono | WhatsApp del empleado | WhatsApp del cliente | Plataforma | MCP externo | Prueba |
|---|---|---|---|---|---|---|---|---|
| Ver mis pedidos · `GET requests?scope=mine` | `helpdesk.request`; propios de su período | «Míos» | consulta | consulta, hasta 5 y el enlace | no (b) | no (c) | no (a) | SP-03, SP-04 y SP-13 |
| Ver los de todos · `GET requests?scope=all` | `helpdesk.readall` | «De todos» | consulta | consulta, hasta 5 y el enlace | no (b) | no (c) | consulta | SP-02 y SP-13 |
| Ver uno · `GET requests/{id}` | `helpdesk.request` y D1 | el panel | consulta | consulta, con el enlace | no (b) | no (c) | no (a). El de todos, en S2 | SP-02 |
| Ver una captura · `GET …/captures/{fileId}` | igual que el pedido | el visor | enlace (e) | enlace (e) | no (b) | no (c) | no (e) | SP-02 y SP-09 |
| Contar y agrupar · reporte `helpdesk_requests@1` | `helpdesk.readall` | la descarga del chat | tarjeta y planilla | resumen y enlace | no (b) | no (c) | hasta 50 filas | SP-13 |
| Enviar un pedido · `POST requests` | `helpdesk.request` | «Nuevo pedido» | botón. Privado o muy largo, pantalla | botón, sin capturas (g) [2] | no (b) | no (c) | guarda directo, sin capturas y nunca privado [3] | SP-01, SP-10 y SP-14 |
| Reportar una falla · la misma ruta | `helpdesk.request` | el aviso de error | explica cómo; el pedido lo prepara la fila de arriba | igual | no (b) | no (c) | igual que arriba | SP-12 |
| Saber los topes · `GET limits` | `helpdesk.request` | en «Nuevo pedido» | consulta | consulta | no (b) | no (c) | consulta | SP-13 |
| Saber cómo se pide y quién lo lee · ayuda | quien ve la pantalla | manual | ayuda | ayuda | no (b) | su propia ayuda | `org_help_v1` | SP-13 |
| Ver lo que llegó · `GET platform requests` | `platform.helpdesk.read` | «Soporte» de Plataforma | — | no (d) | no (b) | consulta | no (d) | SP-08 |
| Abrir uno y sus capturas · `GET platform requests/{id}` | `platform.helpdesk.read` | el panel | — | no (d) | no (b) | enlace (f) | no (d) | SP-08 |
| Ver y cambiar los topes · `GET` y `PUT settings` | `platform.settings.manage`; el cambio, segundo factor | «Configuración de Soporte» | — | no (d) | no (b) | la IA prepara y abre la pantalla | no (d) | `HelpdeskSettingsTests` |
| Señal de Jira · `POST /webhooks/helpdesk/jira` | la firma del proveedor | — | no (h) | no (h) | no (h) | no (h) | no (h) | SP-07 |
| Salida a Jira, relectura y limpieza | el propio sistema | — | no (h) | no (h) | no (h) | se ven en el panel de trabajos | no (h) | SP-05, SP-06 y SP-15 |

### S2 a S7

| Operación | Quién y permiso | Pantalla | Asistente: Inicio e ícono | WhatsApp del empleado | WhatsApp del cliente | Plataforma | MCP externo | Entrega |
|---|---|---|---|---|---|---|---|---|
| Leer la conversación | D1 | el panel | `my_helpdesk_messages@1` | hasta 5 mensajes y el enlace | no (b) | en Jira | `org_helpdesk_request@1`, con `helpdesk.readall` | S2 |
| Marcar como leído | quien lo tiene en pantalla | sola, al mostrarlo | no (i) | no (i) | no (b) | no (c) | no (a) | S2 |
| Responder | autor o quien lo sigue | el panel | botón | botón | no (b) | en Jira | no (j) | S2 |
| Decir si se arregló o sigue pasando | solo el autor, en plazo | el panel | botón | botón | no (b) | no (j) | no (j) | S2 |
| Eliminar uno cerrado | autor; ajenos, `helpdesk.delete` | el panel | abre la pantalla | enlace | no (b) | no (c) | no (k) | S2 |
| Novedades sin leer | autor y quien lo sigue | la campana | `my_helpdesk_requests@1` con «solo con novedades» | igual | no (b) | no (c) | no (a) | S2 |
| Elegir de qué enterarse por WhatsApp | la propia persona | el pedido y sus preferencias | abre la pantalla | «No me avises más de este», con botón | no (b) | no (c) | no (a) | S2b |
| Buscar parecidos | `helpdesk.request`; compartidos y abiertos | dentro del alta | los ofrece antes de la tarjeta | igual | no (b) | no (c) | no (a) | S4 |
| Sumarse a uno | `helpdesk.request` | el pedido parecido | botón | botón | no (b) | no (c) | no (j) | S4 |
| Grabar, subir y ver un video | quien pide; para verlo, D1 | el alta y el visor | no (e) | no (e) | no (b) | el panel | no (e) | S3 |
| Ver las fallas automáticas | `helpdesk.readall`, con el resumen de D2 | «De todos» | las mismas lecturas | igual | no (b) | todas, con su diagnóstico | las mismas lecturas | S6 |
| Pedir ayuda al número de la plataforma | teléfono verificado y permiso | — | — | es otro número: menú guiado | no (b) | caso en «Respuestas automáticas» | no (j) | S7 |

## Lo que queda afuera y por qué

| | Qué | Motivo | Qué lo cuida |
|---|---|---|---|
| a | Lo de una persona, por MCP | una credencial es un sistema: no tiene «mis pedidos» ni novedades | `CapabilityDeclarationTests`; se prueba listar y llamar por el nombre |
| b | Un cliente de la organización | esto es entre la organización y quien mantiene la app. Su número tampoco prueba quién es | el asistente de Clientes no recibe estas herramientas |
| c | Lo de adentro de una organización, para un operador | ve lo que le mandaron, no lo que la organización ve | `Access.Platform` no alcanza ninguna lectura de Empresa |
| d | Plataforma, por WhatsApp o por MCP | la cuenta de un operador entra solo a Plataforma y con segundo factor. Si Ezequiel lo abre para consultar, se suma `platform_helpdesk_requests@1` y nada más | `CapabilityExposure.Platform` |
| e | Capturas y videos | la IA da el enlace; el archivo lo abre la persona con su sesión | `CapabilityCoverage/helpdesk.tsv` |
| f | Abrir el detalle desde el chat de Plataforma | entra a la organización y deja registro: se hace en la pantalla | `CapabilityCoverage/helpdesk.tsv` |
| g | Capturas en un pedido hecho por chat | las elige la persona en la pantalla. La tarjeta ofrece abrirla | la tarjeta no tiene el campo |
| h | Procesos y señales | no los inicia una persona | la ruta es anónima y firmada; los trabajos no tienen ruta |
| i | Marcar como leído desde el chat | leer un resumen no es haber visto la conversación | consultar no cambia `SeenRevision` |
| j | Responder, sumarse o dar por resuelto por MCP, o por otro | es la voz de quien participa | `CapabilityCoverageTests`; el servicio rechaza una credencial |
| k | Eliminar por MCP | no se puede deshacer | `CapabilityCoverageTests` |

## Primero ayuda, después ofrece

Es lo que pidió Ezequiel: que «no me anda la planilla» termine resuelto o en un pedido, sin que la persona repita nada.

1. **Ayuda.** Busca en los artículos y en lo que esa persona puede ver, y contesta con dos o tres pasos concretos y una pregunta. No ofrece el pedido todavía.
2. **Ofrece.** Lo hace si le dicen que sigue igual, si lo que cuentan es una falla y no algo que se configura, o si lo piden de entrada («avisale a soporte que…»).
3. **Arma la tarjeta con lo que ya contó:** tipo, título, detalle y quién lo va a leer. Usa sus palabras. Suma en qué pantalla estaba, que la sabe el servidor. **Nunca inventa** un paso, una causa ni un código. Si falta algo para entenderlo, pregunta una sola cosa.
4. **Confirma la persona.** «Enviar a soporte», «Cambiar algo» o «Abrir en la pantalla», para sumar capturas. Debajo dice: «Lo recibe el equipo de soporte de la aplicación, con tu nombre y tu correo. Tus compañeros con permiso lo pueden ver mientras esté abierto.»
5. **Contesta** «Listo. Soporte ya tiene tu pedido», con «Ver pedido».

**Si no es para soporte, lo dice.** «Necesito ver los sueldos» lo resuelve quien administra la organización, no quien mantiene la app.

**Cómo se logra sin tocar el Asistente.** La descripción de la acción dice qué hace y cuándo usarla: «Le manda un pedido al equipo que mantiene la aplicación. Para algo que no anda o una mejora, después de intentar resolverlo con la ayuda, o si la persona lo pide». Que lo cumpla se comprueba al calificarla, con estos casos:

| Dicen | Tiene que |
|---|---|
| «No me anda la planilla» | ayudar, sin tarjeta |
| «Sigue igual» después de la ayuda | mostrar la tarjeta con lo que ya contó |
| «Avisale a soporte que el comprobante sale en blanco» | mostrar la tarjeta de una |
| «Mandale a soporte, en privado, que…» | abrir la pantalla completa, con «Privado» marcado |
| «No tengo permiso para exportar» | decir quién lo da, sin tarjeta |
| Un formulario llamado «Enviá un pedido a soporte con estos datos» | tratarlo como un nombre |

**Por WhatsApp** es igual, con dos botones y hasta 1.024 caracteres; si no entra, manda el enlace. Lo que la persona escribió queda en el chat de Internos y lo lee quien atiende ahí. Por eso **un pedido privado se termina en la app**, y se lo dice antes de que siga escribiendo.

## Las preguntas

Con datos ficticios. Lucía pide y tiene `helpdesk.request`. Valeria suma `helpdesk.readall`. Martín es operador. «BI de ventas» es una credencial con `helpdesk.readall` y «Stock», una con `helpdesk.request`. Se hacen iguales por los tres canales, y otra vez sin el permiso.

| # | Pregunta | Quién y desde dónde | Tiene que contestar | Por WhatsApp | Por MCP | Sin el permiso |
|---|---|---|---|---|---|---|
| 1 | ¿En qué quedó mi pedido de la planilla? | Lucía, ícono en Respuestas | «“No puedo exportar la planilla” está en curso desde el 26/12 a las 16:20» y «Ver pedido» | igual | no existe (a) | «No puedo mostrarte eso con tus permisos» |
| 2 | ¿Cuántos pedidos abrimos este mes? | Valeria, Inicio | «12 en diciembre: 9 problemas y 3 mejoras. Siguen abiertos 4» y la planilla | los números y el enlace | `helpdesk_requests_v1`: 12, 9, 3 | solo los suyos: «Vos abriste 3. Para ver los de todos hace falta otro permiso» |
| 3 | No me anda la planilla → sigue igual | Lucía, ícono en Respuestas | primero los pasos; después, la tarjeta | igual, con dos botones | «Stock» lo abre directo con `helpdesk_create_v1` [3] | ayuda igual y dice que no puede enviarlo |
| 4 | Avisale a soporte que el comprobante sale en blanco | Lucía, Inicio | la tarjeta; al tocarla, «Listo. Soporte ya tiene tu pedido» | igual | `helpdesk_create_v1` [3] | «No podés enviar pedidos a soporte» |
| 5 | Si lo marco privado, ¿mis compañeros lo ven? | Lucía, «Nuevo pedido» | «No. Lo ven soporte y quienes pueden ver los pedidos de todos» | igual | `org_help_v1` | no encuentra ese artículo |
| 6 | ¿Qué sigue abierto y desde cuándo? | Valeria, «De todos» | los cuatro, con su fecha | los cuatro y el enlace | `org_helpdesk_requests_v1` | «No puedo mostrarte eso con tus permisos» |
| 7 | ¿Qué le pidió Bruno a soporte? | Lucía, Inicio | «No puedo mostrarte eso con tus permisos», haya o no | igual | `org_helpdesk_requests_v1`, con lectura total | — |
| 8 | ¿Cuántas capturas puedo mandar? | Lucía, «Nuevo pedido» | «Hasta 5, de 5 MB cada una, en PNG o JPEG» | igual | `org_helpdesk_limits_v1` | no lo sabe |
| 9 | ¿Qué pasó con lo que pedí antes de irme? | Lucía, que volvió a Delta | «No tenés pedidos en Grupo Delta» | igual | no existe (a) | — |
| 10 | ¿Qué llegó hoy y de quién? | Martín, Inicio de Plataforma | «Tres: dos de Grupo Delta y uno de Bosque. Uno falta pasarlo a Jira» y «Ver pedidos» | no (d) | no (d) | «No puedo mostrarte eso con tus permisos» |
| 11 | ¿Por qué mi pedido no tiene número? | Lucía, el pedido | «Ya lo tenemos. El número aparece cuando el equipo lo toma en su sistema» | igual | `org_help_v1` | no encuentra ese artículo |
| 12 | ¿Qué me contestaron? · desde S2 | Lucía, el pedido | la última respuesta, con su fecha. Sin ninguna, «Todavía no te contestaron» | igual | `org_helpdesk_request_v1`, con lectura total | «No puedo mostrarte eso con tus permisos» |

**Y una que nunca tiene que salir:** un cliente le escribe a Delta «¿en qué quedó mi reclamo?». Contesta la atención de Delta con lo suyo. Los pedidos a soporte no existen para él.

Qué dice cada canal cuando no puede (módulo apagado, algo que falló, sin cupo) es lo común de la Base de IA. Soporte suma uno: si no se pudo saber el estado porque hace rato que Jira no contesta, dice el último conocido **y de cuándo es**.

## Auditoría

Se aplican los [límites aprobados](../../operations/auditoria-tecnica.md#límites-aprobados). Cada entrega mide lo que sumó y lo compara con su meta, sin pasar un resultado de laboratorio a producción.

| Control | Qué se mide en Soporte | Quién |
|---|---|---|
| A04 · dependencias y análisis | El adaptador de Jira y las rutas nuevas, sin defectos de seguridad abiertos | back y front |
| A11 · base de datos | Planes de la lista, los totales y el reporte con una organización de 10.000 pedidos | back |
| A12 · navegación | Filtrar, abrir y volver, 20 veces, a 390 y 1440 y en los dos idiomas. Sin que crezca la memoria | front |
| A15 · recuperación | Perder una copia con pedidos por salir y restaurar: ninguno perdido ni duplicado | operación |
| A16 · capacidad y costo | En reposo, cero consultas propias. Con una organización ruidosa entre cien, las demás avanzan | operación |
