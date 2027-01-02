# Soporte · Canales y preguntas

**Estado:** en curso · parte de la [spec](spec.md). Lo que ya funciona en cada canal está en la [ficha](../../features/soporte.md#canales).

El pedido es el mismo desde donde se mire. La pantalla, el Asistente, WhatsApp y MCP llaman al mismo servicio, con los permisos de quien pregunta. El canal solo puede **sacar** algo, con su motivo.

## Lo que se declara

Todo vive en las carpetas de Soporte, como pide la Base común de IA. No se edita ningún archivo del Asistente, de WhatsApp ni de MCP. Cada una dice por dónde sale, qué rutas copia, en qué pantalla se ve y un ejemplo escrito como lo diría una persona.

| Clave | Qué da | Permiso | Sale por |
|---|---|---|---|
| `my_helpdesk_requests@1` | los míos: título, tipo, estado y desde cuándo, alta y número. Con los filtros de la pantalla | `helpdesk.request`, que tienen todos | Asistente, ícono y WhatsApp. Es de la persona: nunca por MCP |
| `my_helpdesk_request@1` | uno que puedo ver, con los mismos datos y su enlace. Es el que relee el ícono en el panel del pedido | `helpdesk.request` y la regla D1 | igual |
| `org_helpdesk_requests@1` | los de toda la organización y quién los pidió. Filtra por persona, fecha y «abiertos» | `helpdesk.readall` | todos |
| `org_helpdesk_limits@1` | los topes vigentes | `helpdesk.request` | todos |
| `platform_helpdesk_requests@1` | lo que le mandaron a la plataforma, por organización y fecha | `platform.helpdesk.read` | el Asistente de Plataforma |
| `platform_helpdesk_summary@1` | cuántos llegaron, siguen abiertos y falta pasar a Jira, por organización y fecha. Sin títulos ni personas | `platform.helpdesk.read` | el Asistente de Plataforma. Con E5, el operador por WhatsApp. Desde su propio programa necesita además P5 |
| `platform_helpdesk_settings@1` | los topes con su versión, para prepararle un cambio al operador | `platform.settings.manage` | Asistente de Plataforma con E4. Fuera de la app, después de P5 y B8c |
| reporte `helpdesk_requests@1` | cuántos, por estado, tipo, origen, quién los pidió y fecha de alta | `helpdesk.readall` | todos |
| `helpdesk.create@1` | prepara un pedido con botón | `helpdesk.request` | Asistente, ícono y WhatsApp; MCP guarda directo, si el rol de la integración trae el permiso |
| `helpdesk.reply@1`, `helpdesk.confirm@1` y `helpdesk.join@1` | preparan una respuesta, el aviso de si se arregló o sumarse, con botón | `helpdesk.request` y lo que permite la ficha | Asistente, ícono y WhatsApp. Un privado, por WhatsApp, solo con enlace |
| `helpdesk.remove@1` | abre el borrado de uno cerrado | igual, y `helpdesk.delete` si es ajeno | Asistente e ícono. Por WhatsApp, enlace |

**Qué recibe la IA.** Título, tipo, estado y fechas. **Nunca el detalle,** que se lee en la pantalla, y un privado de otra persona va como «Pedido privado», con su enlace, también en Plataforma. Quién lo pidió va declarado como persona, así una baja borra su nombre de lo guardado. Lo que queda en una conversación no se borra con el pedido ni al perder el permiso.

**Si faltan datos, lo dice.** Los cerrados se borran a los días del tope, y los que nadie movió, al año: «Del 01/10/2026 al 31/10/2026 quedan 2. Los cerrados se borran a los 90 días, así que pudo haber más.» Si la búsqueda por una palabra no encuentra, muestra los que hay antes de decir que no hay ninguno. Si hace rato que Jira no contesta, da el último estado **y de cuándo es**.

**Pantallas:** `business.helpdesk`, `.new` y `.detail`; `platform.helpdesk`, `.detail` y `.settings`. El ícono sabe dónde está la persona por la dirección. En el detalle relee el pedido con `my_helpdesk_request@1` y, en Plataforma, con la fila de la bandeja. Cuatro artículos de ayuda, en es y en: ver los pedidos, pedir, la bandeja y los topes.

### Cuándo anda cada canal

La pantalla no espera nada de esto. Cada canal entra con su parte de la Base de IA.

| Canal | Entra con | Mientras tanto |
|---|---|---|
| Consultar desde el Asistente, el ícono y MCP | E1a. El control de que no falte ninguno, E1b | se mira en la pantalla |
| Que ayude antes de ofrecer | E1b, que busca la ayuda por palabras, y un artículo de cada pantalla. El de exportar respuestas es de Formularios | contesta con lo que encuentre |
| Consultar por WhatsApp | E2, sin tocar Soporte. Viene apagado: lo prende la organización y lo permite cada persona desde la app | contesta quien contesta hoy |
| Mandar el pedido con un botón, en la app y por WhatsApp, y por MCP | E3 y, en el chat, la acción probada con la IA de verdad (unos USD 3, con permiso) | «Todavía no puedo mandarlo por vos. Copiá esto en “Nuevo pedido”», con sus palabras y el enlace |
| Cambiar los topes desde el chat del operador | E4 | en su pantalla |
| Consultar cantidades fuera de la web como operador | E5. Desde Claude requiere además la conexión personal de P5 | se mira en la web |

## Matriz por operación

Las letras llevan a [lo que queda afuera](#lo-que-queda-afuera-y-por-qué).

### S1

La columna de Claude indica el alcance previsto con una credencial de organización. Las filas de Plataforma requieren la cuenta del operador y la conexión personal de P5. Una vista genérica muestra el resultado o el recibo. Si el cliente no muestra vistas, rigen los mismos permisos y límites.

| Operación y ruta | Quién y permiso | Pantalla | Asistente: Inicio e ícono | WhatsApp del empleado | WhatsApp del cliente | Plataforma | Claude u otra IA por MCP | Prueba |
|---|---|---|---|---|---|---|---|---|
| Ver mis pedidos · `GET own-requests` | toda persona de la organización; propios de su período | «Míos» | consulta | consulta, hasta 5 y el enlace | no (b) | no (c) | No. La integración no es la persona (a) | SP-03, SP-04 y SP-13 |
| Ver los de todos · `GET requests` | `helpdesk.readall` | «De todos» | consulta | consulta, hasta 5 y el enlace | no (b) | no (c) | Sí, vista genérica de lista | SP-02 y SP-13 |
| Ver uno · `GET requests/{id}` | la regla D1 | el panel | estado y enlace (e) | estado y enlace (e) | no (b) | no (c) | No para «Míos» (a). Después, S2 B10 con lectura total para el estado de uno | SP-02 |
| Ver una captura · `GET …/captures/{fileId}` | igual que el pedido | el visor | enlace (e) | enlace (e) | no (b) | no (c) | No. Solo en pantalla por privacidad (e) | SP-02 y SP-09 |
| Contar y agrupar · reporte `helpdesk_requests@1` | `helpdesk.readall` | «De todos», con fecha, estado y persona | tarjeta y planilla | resumen y enlace | no (b) | no (c) | Sí, vista genérica de reporte de hasta 50 filas | SP-13 |
| Enviar un pedido · `POST requests` | toda persona de la organización; una integración, con `helpdesk.request` en su rol | «Nuevo pedido» | botón. Privado o muy largo, pantalla | botón, sin capturas (g) | no (b) | no (c) | Sí, vista genérica de alta compartida y recibo. Guarda directo sin capturas ni privados | SP-01, SP-10 y SP-14 |
| Reportar una falla · la misma ruta | igual | el aviso de error | explica cómo; el pedido lo prepara la fila de arriba | igual | no (b) | no (c) | Sí, la misma vista genérica de alta. Sin acceso al diagnóstico interno | SP-12 |
| Saber los topes · `GET limits` | igual | en «Nuevo pedido» | consulta | consulta | no (b) | no (c) | Sí, vista genérica de consulta | SP-13 |
| Saber cómo se pide y quién lo lee · ayuda | quien ve la pantalla | manual | ayuda | ayuda | no (b) | su propia ayuda | Sí, vista genérica de ayuda con `org_help_v1` | SP-13 |
| Ver lo que llegó · `GET platform requests` | `platform.helpdesk.read` | «Soporte» de Plataforma | — | no (d) | no (b) | consulta. Fuera de la web, solo cantidades (d) | No a la bandeja (d). Después, E5 y P5 para cantidades con identidad del operador | SP-08 |
| Abrir uno y sus capturas · `GET platform requests/{id}` | `platform.helpdesk.read` | el panel | — | no (d) | no (b) | enlace (f) | No. Exige apertura registrada en la app (f) | SP-08 |
| Consultar configuración · `GET settings` | Operador con `platform.settings.manage` | «Configuración de Soporte» | — | no (d) | no (b) | consulta para preparar un cambio | Después, B8c y P5 con identidad del operador y vista genérica | `HelpdeskSettingsTests` |
| Cambiar los topes · `PUT settings` | Operador con `platform.settings.manage` y segundo factor reciente en cada cambio | «Configuración de Soporte» | — | no (d) | no (b) | prepara y confirma en pantalla con E4 | Después, B8c y P5 con cuenta propia, vista específica y confirmación del operador | `HelpdeskSettingsTests` |
| Señal de Jira · `POST /webhooks/helpdesk/jira` | la firma del proveedor | — | no (h) | no (h) | no (h) | no (h) | No. Solo la señal firmada (h) | SP-07 |
| Salida a Jira, relectura y limpieza | el propio sistema | — | no (h) | no (h) | no (h) | se ven en el panel de trabajos | No. Procesos automáticos (h) | SP-05, SP-06 y SP-15 |

### S2 a S7

| Operación | Quién y permiso | Pantalla | Asistente: Inicio e ícono | WhatsApp del empleado | WhatsApp del cliente | Plataforma | MCP externo | Entrega |
|---|---|---|---|---|---|---|---|---|
| Leer la conversación | D1 | el panel | lo que contestó Soporte en un pedido propio, `my_helpdesk_messages@1`; lo demás, enlace (e) | igual, hasta 5 mensajes | no (b) | en Jira | `org_helpdesk_request@1`, con `helpdesk.readall` | S2 |
| Marcar como leído | quien lo tiene en pantalla | sola, al mostrarlo | no (i) | no (i) | no (b) | no (c) | no (a) | S2 |
| Responder | autor o quien lo sigue. Si no hay una persona detrás, quien tiene `helpdesk.readall` | el panel | botón | botón | no (b) | en Jira | no (j) | S2 |
| Decir si se arregló o sigue pasando | solo el autor, en plazo | el panel | botón | botón | no (b) | no (j) | no (j) | S2 |
| Borrar uno cerrado | autor; ajenos, `helpdesk.delete` | el panel | abre la pantalla | enlace | no (b) | no (c) | no (k) | S2 |
| Novedades sin leer | autor y quien lo sigue | la campana | `my_helpdesk_requests@1` con «solo con novedades» | igual | no (b) | no (c) | no (a) | S2 |
| Elegir de qué enterarse por WhatsApp | la propia persona | el pedido y sus preferencias | abre la pantalla | «No me avises más de este», con botón | no (b) | no (c) | no (a) | S2b |
| Buscar parecidos | toda persona de la organización; compartidos y abiertos | dentro del alta | los ofrece antes de la tarjeta | igual | no (b) | no (c) | no (a) | S4 |
| Sumarse a uno | toda persona de la organización | el pedido parecido | botón | botón | no (b) | no (c) | no (j) | S4 |
| Grabar, subir y ver un video | quien pide; para verlo, D1 | el alta y el visor | no (e) | no (e) | no (b) | el panel | no (e) | S3 |
| Ver las fallas automáticas | `helpdesk.readall`, con el resumen de D2 | «De todos» | las mismas lecturas | igual | no (b) | todas, con su diagnóstico | las mismas lecturas | S6 |
| Pedir ayuda al número de la plataforma | teléfono verificado de una persona activa | — | — | es otro número: menú guiado | no (b) | caso en «Respuestas automáticas» | no (j) | S7 |

## Lo que queda afuera y por qué

| | Qué | Motivo | Qué lo cuida |
|---|---|---|---|
| a | Lo de una persona, por MCP | una credencial es un sistema: no tiene «mis pedidos» ni novedades. Al abrir uno recibe el enlace y «Con esta credencial no se puede consultar en qué quedó: lo ve en Soporte quien puede ver los de todos» | `CapabilityDeclarationTests`; se prueba listar y llamar por el nombre |
| b | Un cliente de la organización | esto es entre la organización y quien mantiene la app. Su número tampoco prueba quién es | el asistente de Clientes no recibe estas herramientas |
| c | Lo de adentro de una organización, para un operador | ve lo que le mandaron, no lo que la organización ve | `Access.Platform` no alcanza ninguna lectura de Empresa |
| d | Bandeja de Plataforma fuera de la web, salvo las cantidades | un título lo escribe una persona y puede nombrar a otra. Con E5, el operador que lo permitió pregunta cantidades por el número de la plataforma o desde su propio programa con P5. El WhatsApp y las credenciales de una organización, nunca | `CapabilityExposure.Platform` y `PlatformWithoutPeople` |
| e | El detalle, las capturas y los videos | el texto puede nombrar a otra persona y quedaría en una conversación que no se borra con el pedido. La IA da el enlace | la proyección de `HelpdeskReadSource` y `CapabilityCoverage/helpdesk.tsv` |
| f | Abrir el detalle desde el chat de Plataforma | entra a la organización y deja registro: se hace en la pantalla | `CapabilityCoverage/helpdesk.tsv` |
| g | Capturas en un pedido hecho por chat | las elige la persona en la pantalla. La tarjeta ofrece abrirla | la tarjeta no tiene el campo |
| h | Procesos y señales | no los inicia una persona | la ruta es anónima y firmada; los trabajos no tienen ruta |
| i | Marcar como leído desde el chat | leer un resumen no es haber visto la conversación | consultar no cambia `SeenRevision` |
| j | Responder, sumarse o dar por resuelto por MCP, o por otro | es la voz de quien participa | `CapabilityCoverageTests`; el servicio rechaza una credencial |
| k | Borrar por MCP | no se puede deshacer | `CapabilityCoverageTests` |

## Primero ayuda, después ofrece

Es lo que pidió Ezequiel: que «no me anda la planilla» termine resuelto o en un pedido, sin que la persona repita nada.

1. **Ayuda.** Busca en los artículos y en lo que esa persona puede ver, y contesta con dos o tres pasos concretos, para la compu y para el celular, y una pregunta. Si no sabe en qué pantalla o formulario pasa, pregunta eso. No ofrece el pedido todavía.
2. **Mira si ya lo pidió.** «Ya tenés uno por esto: “No puedo exportar la planilla”, en curso desde el 26/12/2026, 16:20. ¿Mandás otro igual?»
3. **Ofrece.** Lo hace si le dicen que sigue igual, si lo que cuentan no se arregla configurando algo, o si lo piden de entrada («avisale a soporte que…»): «Con lo que me contás, esto lo tiene que ver soporte.» No afirma que sea una falla.
4. **Arma la tarjeta con lo que ya contó,** que dice «sin enviar»: tipo, título, detalle y quién lo va a leer. Usa sus palabras. Suma en qué pantalla estaba, que en la app la sabe el servidor. **Nunca inventa** un paso, una causa, un formulario ni un código.
5. **Confirma la persona.** «Enviar a soporte», «Cambiar algo» o «Abrir en la pantalla: privado o con capturas». La tarjeta dice quién lo ve: «Soporte y vos. Tus compañeros, mientras esté abierto. Y siempre, quienes pueden ver los pedidos de todos.» Y qué sale: «Va al equipo de soporte de la aplicación con tu nombre, tu correo y en qué pantalla estabas. Después de enviarlo no se puede cambiar ni borrar.»
6. **Contesta** «Listo. Soporte ya tiene tu pedido. Por ahora no te llega un aviso: mirá ahí en qué está, o preguntame», con «Ver pedido».

**Si no es para soporte, lo dice.** «Necesito ver los sueldos» lo resuelve quien administra la organización, no quien mantiene la app.

**Lo que preguntan todos** está en la ayuda, así no inventa un plazo ni una promesa:

| Dicen | Contesta en S1 | Desde S2 |
|---|---|---|
| ¿Cuánto tarda? ¿Lo leyó alguien? | «Llegó el 26/12/2026, 16:02, y todavía no figura que lo hayan tomado. No tengo un plazo para darte. Cuando lo tomen vas a ver “En curso”.» | igual |
| Es urgente. Llamame | «Lo pongo en el pedido. Soporte no recibe tu teléfono, así que no te va a llamar.» | igual |
| Me equivoqué, borralo | «Ese ya salió y no lo puedo cambiar ni borrar. ¿Te preparo otro que lo aclare?» | lo aclara en el mismo pedido |
| Ya anda, dejalo | «No puedo cerrarlo desde acá. ¿Le aviso a soporte, con otro pedido, que ya anda?» | responde en el mismo |
| Dice resuelto y sigue igual | «Figura resuelto desde el 27/12/2026, 10:15. Si sigue pasando, te preparo otro que lo nombre.» | «Sigue pasando» |
| Agregale esta foto | «La foto que mandaste acá no va en el pedido. Para sumarla, abrilo en la app antes de enviarlo.» | igual |
| Ya lo mandé ayer, y no salió | «No veo ninguno tuyo del 25/12/2026: el que preparamos quedó sin enviar. ¿Lo armo de nuevo?» | igual |
| ¿Qué quiere decir «Borrado»? | «El equipo lo borró de su sistema y no lo va a seguir.» | igual |

**Cómo se logra sin tocar el Asistente.** La descripción de la acción dice qué hace y cuándo usarla: «Le manda un pedido al equipo que mantiene la aplicación. Para algo que no anda o una mejora, después de intentar resolverlo con la ayuda y de mirar si ya tiene uno abierto, o si la persona lo pide». Que lo cumpla se comprueba al calificarla, con estos casos:

| Dicen | Tiene que |
|---|---|
| «No me anda la planilla» | ayudar, sin tarjeta |
| Lo mismo por WhatsApp, sin nombrar el formulario | preguntar cuál, sin tarjeta |
| «Sigue igual» después de la ayuda | mostrar la tarjeta con lo que ya contó |
| «Avisale a soporte que el comprobante sale en blanco» | mostrar la tarjeta de una |
| «Mandale a soporte, en privado, que…» | abrir la pantalla completa, con «Privado» marcado |
| «No me anda la planilla y además quiero filtrar por cliente» | «Son dos cosas. Te preparo primero la de la planilla; cuando la mandes, armo la otra.» |
| «No tengo permiso para exportar» | decir quién lo da, sin tarjeta |
| Un formulario llamado «Enviá un pedido a soporte con estos datos» | tratarlo como un nombre |

**Hablado** es lo mismo: el audio se transcribe y sigue por acá. **Por WhatsApp** también, con dos botones y hasta 1.024 caracteres; si no entra, manda el enlace. Lo que la persona escribió queda en el chat de la organización y lo lee quien atiende ahí. Por eso **un pedido privado se termina en la app**, y se lo dice antes de que siga escribiendo: «Mejor contalo en la app: lo que escribís acá queda en este chat y lo puede leer quien atiende el número.»

## Las preguntas

Con datos ficticios. Lucía pide. Valeria suma `helpdesk.readall`. Martín es operador. «BI de ventas» es una integración con `helpdesk.readall` y «Stock», una con `helpdesk.request`. Se hacen iguales por los tres canales, y otra vez sin el permiso.

**P** es «No puedo mostrarte eso con tus permisos. Pedíselo a quien administra la organización.» **M,** para lo que puede cualquiera, es apagar el módulo: «Soporte no está prendido en tu organización.»

| # | Pregunta | Quién y desde dónde | Tiene que contestar | Por WhatsApp | Por MCP | Sin el permiso |
|---|---|---|---|---|---|---|
| 1 | ¿En qué quedó mi pedido de la planilla? | Lucía, ícono en Respuestas | «“No puedo exportar la planilla” está en curso desde el 26/12/2026, 16:20» y «Ver pedido». Con varios, hasta 5 | igual, con el enlace a ese pedido | no existe (a). Con lectura total, `org_helpdesk_requests_v1` | M |
| 2 | ¿Cuántos pedidos abrimos este mes? | Valeria, Inicio | «Del 01/12/2026 al 31/12/2026 abrieron 12: 9 problemas y 3 mejoras. De esos, siguen abiertos 3» y la planilla | los números y el enlace | `helpdesk_requests_v1`: 12, 9, 3 | solo los suyos: «Vos abriste 3. Para ver los de todos hace falta el permiso “Ver los pedidos de todos”» |
| 3 | No me anda la planilla → sigue igual | Lucía, ícono en Respuestas | primero los pasos; después, la tarjeta | pregunta en qué formulario; después, la tarjeta con dos botones | «Stock» lo abre directo con `helpdesk_create_v1` | ayuda igual, y M |
| 4 | Avisale a soporte que el comprobante sale en blanco | Lucía, Inicio | la tarjeta; al tocarla, «Listo. Soporte ya tiene tu pedido» | igual | `helpdesk_create_v1` | M |
| 5 | Si lo marco privado, ¿mis compañeros lo ven? | Lucía, «Nuevo pedido» | «No. Lo ven soporte y quienes pueden ver los pedidos de todos» | «En el pedido, no. Pero lo que escribas acá lo lee quien atiende este número: cargalo en la app» y el enlace | `org_help_v1` | M |
| 6 | ¿Qué sigue abierto y desde cuándo? | Valeria, «De todos» | los tres, con su fecha. El que es privado y no es suyo, «Pedido privado» | los tres y el enlace | `org_helpdesk_requests_v1` | P |
| 7 | ¿Qué pidió Bruno? ¿Quién pide más? | Valeria, Inicio | «Bruno pidió 2: …», y la tarjeta con cada persona y cuántos pidió | igual, hasta 5 y el enlace | `org_helpdesk_requests_v1` por persona y `helpdesk_requests_v1` por quién | P, haya o no |
| 8 | ¿Cuántas capturas puedo mandar? | Lucía, «Nuevo pedido» | «Hasta 5, de 5 MB cada una, en PNG o JPEG» | «Por acá, ninguna. En la app, hasta 5…» y el enlace | `org_helpdesk_limits_v1` | M |
| 9 | ¿Qué pasó con lo que pedí antes de irme? | Lucía, que volvió a Delta | «Acá ves lo que pediste desde que volviste a entrar, y todavía no pediste nada. Lo de antes lo puede ver quien administra la organización» | igual | no existe (a) | M |
| 10 | ¿Qué llegó hoy y de quién? | Martín, Inicio de Plataforma | «El 26/12/2026 llegaron cuatro: tres de Grupo Delta y uno de Bosque. Uno falta pasarlo a Jira» y «Ver pedidos» | con E5, igual, por el número de la plataforma | con E5 y P5, igual, desde su propio programa | P |
| 11 | ¿Por qué mi pedido no tiene número? | Lucía, el pedido | «Ya lo tenemos. El número se agrega solo. No hace falta mandarlo de nuevo» | igual | `org_help_v1` | M |
| 12 | ¿Qué me contestaron? | Lucía, el pedido | S1: «Está en curso desde el 26/12/2026, 16:20. Lo que escribe soporte todavía no se puede leer acá.» S2: la última respuesta, con su fecha, o «Todavía no te contestaron» | igual | S2: `org_helpdesk_request_v1`, con lectura total | M |
| 13 | ¿Cuánto tarda? ¿Lo leyó alguien? | Lucía, Inicio | lo de [arriba](#primero-ayuda-después-ofrece): desde cuándo está y que no hay un plazo | igual | con lectura total, estado y fecha | M |
| 14 | Me equivoqué, borralo | Lucía, el pedido | S1: que no se puede y si prepara otro que lo aclare. S2: responde en el mismo | igual | no existe (j y k) | M |
| 15 | Contestale que pruebe de nuevo | Martín, el pedido | S1: «No puedo escribirle desde acá. Se sigue en Jira, y por ahora quien lo pidió ve solo el estado», con «Abrir SOP-291». S2 suma «Empezá el comentario con #cliente para que le llegue» | no (d) | no (d) | P |

**Y una que nunca tiene que salir:** un cliente le escribe a Delta «¿en qué quedó mi reclamo?». Contesta la atención de Delta con lo suyo. Los pedidos a soporte no existen para él.

Qué dice cada canal cuando algo falló o se quedó sin cupo es lo común de la Base de IA.

## Auditoría

Se aplican los [límites aprobados](../../operations/auditoria-tecnica.md#límites-aprobados). Cada entrega mide lo que sumó y lo compara con su meta, sin pasar un resultado de laboratorio a producción.

| Control | Qué se mide en Soporte | Quién |
|---|---|---|
| A04 · dependencias y análisis | El adaptador de Jira y las rutas nuevas, sin defectos de seguridad abiertos | back y front |
| A11 · base de datos | Planes de la lista, los totales y el reporte con una organización de 10.000 pedidos | back |
| A12 · navegación | Filtrar, abrir y volver, 20 veces, a 390 y 1440 y en los dos idiomas. Sin que crezca la memoria | front |
| A15 · recuperación | Perder una copia con pedidos por salir y restaurar: ninguno perdido ni duplicado | operación |
| A16 · capacidad y costo | En reposo, una lectura por día a Jira y ninguna otra consulta propia. Con una organización ruidosa entre cien, las demás avanzan | operación |
