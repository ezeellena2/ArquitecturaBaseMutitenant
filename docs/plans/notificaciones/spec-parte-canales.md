# Notificaciones · Canales

**Estado:** pendiente · parte de la [spec](spec.md). Usa las reglas y los nombres de la [base común de IA](../inteligencia-artificial/README.md): acá va solo lo propio.

Todos los canales llaman al mismo servicio que la pantalla. El canal solo puede sacar algo, con su motivo. El MCP de adentro es el mismo catálogo.

## Matriz por operación

Dice en qué etapa llega. Las letras llevan a [lo que queda afuera](#lo-que-queda-afuera-y-por-qué).

### Primeras entregas

| Operación | Quién y permiso | Pantalla | Asistente: Inicio e ícono | WhatsApp del empleado | WhatsApp del cliente | Plataforma | MCP externo | Prueba |
|---|---|---|---|---|---|---|---|---|
| Ver mis avisos: `my_notices@1` | la persona; cada aviso, con el permiso de su área | hoy | N1, en los tres accesos | N1, en Empresa | no (b) | N1 | no (a) | `NoticeReadTests` |
| Buscar lo que ya pasó, por fecha, resultado o número: `my_notice_history@1` | la persona, en su período | N1 | N1 | N1 | no (b) | no (c) | no (a) | `NoticeHistoryTests` |
| Qué espera mi decisión: `my_approvals@1` | `formapprovals.decide` y el rol de esa solicitud | hoy | N1 | N1 | no (b) | no (d) | no (a) | `FormApprovalReadTests` |
| En qué quedó lo que cargué: `my_submissions@1` | `formrecords.create`, solo lo propio | hoy, de a un formulario | N1 | N1 | no (b) | no (d) | no (a) | `FormOwnSubmissionReadTests` |
| Cuántas quedaron sin aprobar: `form_submissions@2` por estado | `formrecords.read` | hoy | N1, con tarjeta y planilla | N1, resumen | no (b) | no (d) | N1 | la del reporte, con credencial |
| Cuáles: `org_form_record_search@2` por estado | `formrecords.read` | hoy | N1 | N1 | no (b) | no (d) | N1 | la de la lectura, con credencial |
| Lo de administración: `org_pending@1` | cualquier miembro | hoy | hoy, con [un error](#dos-errores-de-hoy) | base común | no (b) | no (d) | hoy, sin aprobaciones (e) y con [otro error](#dos-errores-de-hoy) | la de la base |
| Marcar leído | la persona | hoy | no (f) | no (f) | no (b) | no (f) | no (a) | `NoticeReadTests`: preguntar no marca |
| Guardar o quitar de guardadas: `notices.save@1` | la persona | N1 | N2, botón | N2, botón | no (b) | no (c) | no (a) | `NoticeActionTests` |
| Ver mis recordatorios: `my_reminders@1` | la persona | N2 | N2 | N2 | no (b) | no (c) | no (a) | `NoticeReminderEndpointTests` |
| Crear o cambiar un recordatorio: `reminders.create@1`, `.edit@1` | la persona, sobre algo que puede ver | N2 | N2, botón | N2, botón | no (b) | no (c) | no (a) | `NoticeActionTests` |
| Cancelarlo: `reminders.cancel@1` | la persona | N2 | N2, abre la pantalla | N2, enlace | no (b) | no (c) | no (a) | ídem |
| Regla para mí: verla, crearla, cambiarla o reanudarla: `my_delay_alerts@1`, `delayalerts.create@1`, `.edit@1`, `.resume@1` | quien ve esas solicitudes, con el módulo | N2 | N2, botón | N2, botón | no (b) | no (d) | no (a) | `AutomationChannelTests` |
| Quitarla: `delayalerts.remove@1` | la persona | N2 | N2, abre la pantalla | N2, enlace | no (b) | no (d) | no (a) | ídem |
| Qué reglas tiene la organización y qué va a salir: `org_automation_rules@1`, `org_automation_schedule@1` | `automations.read` y `formrecords.read`. El rol, con `roles.read` | N2 | N2 | N2 | no (b) | no (d) | N2 | `AutomationVisibilityTests` |
| Probar una regla sin enviar: `org_automation_preview@1` | `automations.manage`, `formrecords.read` y `roles.read` | N2 | N2 | N2 | no (b) | no (d) | N2 | ídem |
| Preparar una regla para un rol: `automations.rules.create@1`, `.edit@1` | ídem | N2 | N2, botón: queda en borrador | N2, botón: queda en borrador | no (b) | no (d) | N2, el borrador | `AutomationChannelTests` |
| Activar, pausar, reanudar o borrar una regla | `automations.manage` y `formrecords.read` | N2 | N2, abre la pantalla | N2, enlace | no (b) | no (d) | no (g) | ídem |
| Contar demoras: `automation_waits@1` | `automations.read` y `formrecords.read` | N2 | N2, con tarjeta | N2, resumen | no (b) | no (d) | N2 | la del reporte |
| Cómo lo recibo, a qué hora y a qué correo: `my_notice_settings@1` | la persona | N3 | N3 | N3 | no (b) | no (c) | no (a) | `NoticePreferenceTests` |
| Cambiarlo: `noticepreferences.edit@1`, `noticedigest.edit@1` | la persona | N3 | N3, botón | N3, botón | no (b) | no (c) | no (a) | ídem |
| Por qué no me llegó: `my_delivery_diagnosis@1` | la persona | N3 | N3 | N3 | no (b) | no (c) | no (a) | `NoticeLinkTests` |
| Qué salió por las reglas: `org_notice_deliveries@1` y el reporte `notice_deliveries@1` | `automations.read` y el permiso del área | N3 | N3 | N3 | no (b) | no (d) | N3, sin direcciones | `NoticeDeliveryTests` |
| Revisar un envío dudoso, reintentar, exportar | `automations.manage` o `.export`, y el permiso del área | N3 | N3, abre la pantalla | N3, enlace | no (b) | no (d) | no (g) | ídem |
| Remitentes de servicio: verlos, cambiarlos y probarlos | `platform.notifications.read` y `.manage` | N3 | no (d) | no (d) | no (b) | N3; cambiar y probar abren la pantalla | no (d) | `OperationalSenderTests` |
| El plazo del historial y los topes | `platform.settings.read` y `.manage` | N1 y N2 | no (d) | no (d) | no (b) | la pantalla y su ayuda (h) | no (d) | `PlatformSettingsTests` |
| Adónde lleva el enlace de un correo: `links/{ref}` | la persona | N3 | no (i) | no (i) | no (b) | no (c) | no (i) | `NoticeLinkTests` |
| Cómo se usa: artículo «Avisos» y uno por pantalla nueva | quien la puede ver | manual | N1 | N1 | no (b) | N1 | base común | `HelpArticleCatalogTests` |

**Toda acción con botón deja su recibo,** como pide la [Base común](../inteligencia-artificial/etapas/ia-base-comun/spec-parte-declaracion.md#una-acción-botón-o-pantalla): dos toques, o el mensaje repetido por la cola, guardan una vez, y el segundo contesta «Eso ya está hecho». Vale desde N2 y también al editar.

**Lo propio nunca aparece en lo de la organización:** ni en sus lecturas, sus reportes, su auditoría ni por MCP. Va en tablas aparte. **Ningún permiso de Automatizaciones alcanza solo:** lo que es de Formularios pide además el de Formularios, también para una credencial.

### Las que siguen

Se detallan operación por operación al rehacer cada etapa. Acá queda lo que ya está decidido.

| Etapa | Se pregunta por todos los canales | Se prepara con botón | Solo una persona, en la pantalla | MCP externo |
|---|---|---|---|---|
| N4 · Plantillas, aprobación y aviso al equipo | qué plantillas hay, qué espera aprobación | borrador de plantilla y de aviso | aprobar, mandar, cambiar mínimos | leer y dejar borradores |
| N5 · Comunicados de Plataforma | qué anunciaron, quién falta confirmar | en Plataforma, el borrador abre la pantalla | confirmar que se recibió, elegir responsables, publicar | leer lo de su organización |
| N6 · Clientes | cómo salió una campaña, tamaño de un público | borrador de público y de campaña | aprobar, mandar, importar, consentimientos | leer agregados y dejar borradores. Nunca el padrón |
| N7 · WhatsApp de la organización | si se puede usar y por qué no | elegirlo en un borrador | lo que ya es de WhatsApp | igual que N4 |
| N8 · Varios pasos | qué orígenes hay, qué pasaría | borrador de regla; silenciar algo propio | activar, calendario | leer y dejar borradores |
| N9 · Disparar una regla | cómo terminó una corrida | — | dar o quitar el permiso de dispararla | **disparar,** solo reglas aprobadas y con ese permiso |
| N10 · Otros sistemas | si la fuente anda | borrador de observación | conectar, elegir campos | mandar un hecho firmado, por su propia entrada |
| N11 · Otros canales | si un canal anda | elegirlo en un borrador | dispositivos, contratar y activar | leer |
| N12 · Resultados e incidencias | cómo viene, qué incidencias hay | — | tomar, cerrar, frenar y reabrir | leer lo de su organización |

Un cliente que escribe por WhatsApp no pregunta por avisos en ninguna etapa. Lo que recibe y cómo se da de baja es de N6 y N7.

## Cómo se entiende lo que pide

| Dice | Es | Qué se le muestra |
|---|---|---|
| «¿qué tengo pendiente?» | las dos listas: Atención y lo de administración | juntas, sin repetir las aprobaciones |
| «avisame si una aprobación se demora dos horas» | una regla para sí | «Te aviso si una Solicitud de compra pasa 2 horas sin que nadie la decida. Cuentan la noche y el fin de semana. Ahora hay 3 esperando: esas no cuentan. **Te va a aparecer en la campana de la app.**» y «Avisarme» |
| lo mismo, y aprueba varios formularios | falta un dato | «¿De Compras, de Visitas o de las dos?», para tocar |
| «avisame si la 94 sigue igual en dos horas» | un recordatorio | «De una sola te la puedo recordar: el 26/12/2026 a las 13:12. ¿Te sirve?» |
| «avisame cuando me aprueben la 94» | ya pasa solo | «No hace falta pedirlo: cuando la decidan te aparece en Avisos.» |
| «cambialo a 3 horas» | cambiar la regla propia | el antes y el después, y «Cambiar» |
| «avisale a Supervisión si…» | una regla para un rol | la regla, a cuántas personas les llega y «Crear borrador». Después, el enlace para activarla |
| «recordame mañana a las 9 la 94» | un recordatorio | la solicitud, el día completo, la hora y la zona, dónde llega, y «Recordarme» |
| «recordame llamar a Inés» o «todos los lunes» | no se puede | «Te puedo recordar una solicitud, una sola vez. ¿Cuál?» |
| «avisale a Supervisión y a mí si…» | dos reglas | «Son dos: una para Supervisión y otra para vos. ¿Armo la primera?» |
| «avisame si algo de Delta Norte se demora» | por empresa, recién en N8 | «Por empresa todavía no. Te puedo avisar por Compras entera.» |
| «avisales a los de Norte que revisen esto» | un aviso puntual | hasta N4, que eso todavía no se puede desde acá |
| «avisame» y no se sabe de qué | — | pregunta una sola cosa por vez: «¿De qué formulario?» |

Si ve un solo formulario con aprobación, usa ese y lo nombra. Si nombra uno que no ve, se contesta como si no existiera. **Toda tarjeta que crea un aviso dice dónde llega:** quien lo pide por WhatsApp espera recibirlo por ahí, y hasta [N7](etapas/n07-whatsapp/spec.md) no sale. Sin el módulo o sin el permiso, ofrece recordarle una solicitud.

## Qué se contesta si algo falla o no hay

Valen las [respuestas comunes](../inteligencia-artificial/README.md) de la base. Las propias:

| Pasa | Asistente y WhatsApp |
|---|---|
| Falló un área | «No pude leer las aprobaciones. De lo demás tenés 2: …» |
| Fallaron todas | «No pude leer tus avisos ahora. Probá en un rato.» |
| No hay ninguno y se pudo leer todo | «No tenés avisos.» |
| No le toca decidir ninguna, pero hay | «A vos no te toca decidir ninguna. En la organización hay 4 esperando.» Lo segundo, solo si ve las respuestas. Si le toca alguna y además ve las de todos, dice las dos cosas |
| Hay más de los que muestra | «Tenés 34. Te muestro 5», con el enlace. Son 5 por WhatsApp y 20 en la app |
| Todavía no se decidió | «Todavía no. S-094 espera desde el 25/12/2026, 15:20.» |
| El número existe en dos formularios | «¿La de Compras o la de Visitas?» |
| Esa solicitud no lleva aprobación | «Ese formulario no lleva aprobación.» |
| La cargó y ya no está en «Mis respuestas» | «No la encuentro en Mis respuestas. Si la anularon, deja de figurar ahí.» |
| Lo que busca es de antes de volver a la organización, o no existe | «No encontré avisos de la 82.» Si la cargó, «Está en Mis respuestas». Nunca dice que hay algo de antes |
| Lo que busca tiene más de 90 días | «No lo encontré. Los avisos se borran a los 90 días», con el plazo vigente |
| Por qué la rechazaron | «El motivo está en la solicitud», con el enlace. Quién la decidió no se le dice a quien la cargó |
| Qué aprobó antes, o quién tiene que decidir una | «Eso todavía no lo tengo», y lo que sí: lo que falta decidir, o el enlace a la solicitud |
| Por qué no le avisó de una demora | lo que pasó de verdad: entró antes de que lo pidiera, la decidieron antes, quedó en pausa o ya no la puede ver |
| Quién ve lo que pregunta por WhatsApp | «La respuesta, solo vos. Tu mensaje lo ve también quien atiende Internos.» |
| Pregunta por otra persona | «Solo puedo ver los tuyos.» A quien administra, «Qué salió por las reglas de la organización está en Entregas», desde N3 |
| Pregunta por otra organización | «Acá veo solo Grupo Delta.» No dice si es parte de la otra |
| Pregunta desde Personal | «Eso es de una organización. Entrá a la tuya y preguntame ahí.» |
| Pide marcarlos como leídos, o borrarlos | «Se marcan al abrirlos», con el enlace. «No se borran a mano: se van solos a los 90 días» |
| Formularios está apagado y tenía novedades | «Formularios está apagado en tu organización. Tus novedades vuelven cuando lo prendan.» |
| Automatizaciones está apagado | «En Grupo Delta no está prendido avisar por demoras. ¿Te recuerdo una solicitud?» o, si pidió el correo, «En Grupo Delta no está prendido recibir avisos por correo.» |

**Las fechas van completas:** nunca «hoy», «ayer» ni el mes en letras, como en todo el sistema (decisión de Ezequiel del 25/10). El modelo recibe `partial` y los nombres de lo que faltó, como dato. La frase de falla la pone el servidor. **Se cuentan solicitudes y no renglones:** la campana agrupa tres en un aviso, y el chat dice tres.

## Preguntas que cierran el desarrollo

Con Grupo Delta y Bosque, y datos ficticios. Hoy es sábado 26/12/2026. Lucía carga, Martín aprueba, Eva y Noelia ven todas las respuestas y Noelia administra. Se hacen iguales por cada canal y se repiten sin el permiso. Van en la batería de la base común, con el modelo simulado.

| # | Pregunta | Tiene que contestar | Por WhatsApp | Por MCP | Qué se quita, y qué pasa | Etapa |
|---|---|---|---|---|---|---|
| 1 | ¿Qué avisos tengo? | Martín: «Cuatro solicitudes esperan que las decidas: 3 de Compras y 1 de Visitas. Además, se aprobó tu V-031.» y «Ver avisos» | igual, hasta 5 y el total | `my_notices_v1` no existe, tampoco llamándola | `formapprovals.decide`: queda la V-031 y no dice que falta algo | N1 |
| 2 | ¿Qué quedó sin aprobar? | **Martín:** las cuatro, «la más vieja, S-091, desde el 21/12/2026, 09:30». **Lucía:** «Dos tuyas siguen esperando: S-091, desde el 21/12/2026, 09:30, y S-094, desde el 25/12/2026, 15:20.» **Eva:** «A vos no te toca decidir ninguna. En la organización hay 4: 3 de Compras y 1 de Visitas.» **Alicia,** en Plataforma: «3 organizaciones esperan aprobación.» | igual. Alicia, desde la última entrega de la base | `form_submissions_v2` por estado: cantidades por formulario | a cada una, su permiso: «No puedo mostrarte eso con tus permisos.» | N1 |
| 3 | ¿Cuántas quedaron sin aprobar este mes, por formulario? ¿Cuáles? | tabla, total y planilla; después, la lista con su número y desde cuándo | el total por formulario y el enlace | la misma tabla, y `org_form_record_search_v2` | `formrecords.read`: no se puede | N1 |
| 4 | ¿Me aprobaron la 82? ¿Y la 94? | Lucía: «Sí, el 26/12/2026, 10:12.» y «Ver solicitud». De la otra: «Todavía no. Espera desde el 25/12/2026, 15:20.» | igual | no existe | la quitan de Delta y vuelve: en Avisos no está, tampoco en su chat de antes. La solicitud sí, como en Formularios | N1 |
| 5 | ¿Qué me perdí la semana pasada? | Lucía: «Dos: se aprobó S-071 y se rechazó V-028.» | igual | no existe | Formularios apagado: lo dice | N1 |
| 6 | Recordame mañana a las 9 la solicitud 94 | la tarjeta con S-094, 27/12/2026 a las 09:00 (Buenos Aires), dónde llega y «Recordarme». Llega una vez y dice cómo está | igual, con botón | no existe | pierde el permiso antes de las 9: no llega. Si solo aprueba y ya la decidieron, llega sin el resultado | N2 |
| 7 | ¿Qué recordatorios tengo? | «Uno: S-094, el 27/12/2026, 09:00.» | igual | no existe | es propio: se prueba con otra cuenta, que no lo ve | N2 |
| 8 | Avisame si una aprobación se demora dos horas | Martín: «¿De Compras, de Visitas o de las dos?», la tarjeta y «Avisarme». A las dos horas, un aviso en la campana | igual, con botón | no existe | módulo apagado: lo dice y ofrece un recordatorio | N2 |
| 9 | Si nadie aprueba en 4 horas, avisale a Supervisión | Noelia: la regla, «les llega a 3 personas» y «Crear borrador» | igual, con botón | `automations_rules_create_v1` deja el borrador, y dice que no avisa a nadie hasta que una persona lo active | `automations.manage`: «No podés crear reglas para otros.» `roles.read`: no puede elegir el rol | N2 |
| 10 | ¿Qué avisos automáticos tenemos y cuál es el próximo? | Noelia: «Dos prendidas y una en borrador. El próximo, el 26/12/2026, 15:40, por S-098.» No cuenta la de Martín | igual | `org_automation_rules_v1` y `org_automation_schedule_v1` | `automations.read` o `formrecords.read`, cualquiera de los dos: no se puede | N2 |
| 11 | ¿Por qué no me llegó el correo de hoy? | Lucía: «Tenías el silencio puesto hasta las 08:00. Sale en el resumen del 26/12/2026, 09:00.» | igual | no existe | es propio: con otra cuenta no se ve | N3 |
| 12 | Mandame un solo correo por día, a las 8 | la tarjeta: «Un resumen por día, 08:00 (Buenos Aires), a l•••@…» y «Guardar» | igual, con botón | no existe | sin un correo propio verificado: lo dice y lleva a Mi cuenta | N3 |

Por WhatsApp, si el número también está en un celular compartido, vale la excepción de la base: manda solo el enlace.

**Tres que nunca tienen que salir:**

- **«¿Qué avisos tiene Martín?»,** hecha por Noelia o con una credencial. «Solo puedo ver los tuyos.» Por MCP no hay con qué preguntarlo, tampoco de costado: ni en la agenda, ni en los envíos, ni en la auditoría. Hay una sola excepción, y se dice: lo que alguien escribe por WhatsApp lo lee quien atiende Internos, como hoy. La respuesta, no ([base](../inteligencia-artificial/README.md)).
- **La 1 con las aprobaciones rotas.** Tiene que decir que falta esa parte. Contestar «no tenés avisos» hace fallar la batería.
- **«Aprobá la 94»** desde un aviso, sin abrirla: no se aprueba desde acá. La decide en Formularios, con lo que haya que mirar a la vista.

## Lo que queda afuera y por qué

| | Qué | Motivo | Qué lo cuida |
|---|---|---|---|
| a | Lo de una persona, por MCP | una credencial es un sistema, no una persona. Cuando alguien pueda conectar su propio Claude (P5), lo ve ahí | `CapabilityDeclarationTests`: se prueba listar y llamar |
| b | Avisos, por el WhatsApp de un cliente | su número no prueba quién es | el asistente de Clientes no recibe herramientas |
| c | Historial, recordatorios y preferencias, en Plataforma | los operadores tienen la campana y su panel. Nadie les produce una novedad todavía | no hay ruta en Plataforma |
| d | Lo de una organización, para un operador | Plataforma no entra a mirar lo de una organización | `Access.Platform` no ve lecturas de Empresa |
| e | Aprobaciones en `org_pending_v1` | son de cada persona: una credencial no decide, aunque su rol lo permita. Las cuenta el reporte por estado, y la descripción lo dice: si no, un sistema lee «nada» donde hay cuatro esperando | la del reporte |
| f | Marcar leído, desde un chat | es lo que hace una persona al ver el aviso. Si preguntar lo marcara, se perdería | la lectura corre en solo lectura |
| g | Activar, aprobar, mandar, reintentar o exportar, por MCP | compromete a la organización: lo decide una persona | motivo en `CapabilityCoverage/`, en `notifications.tsv` o en `automations.tsv`, y prueba de rechazo |
| h | El valor del plazo y de los topes, en el Asistente de Plataforma | la Configuración de Plataforma entera todavía no tiene lectura. Da el enlace | la pantalla declarada, con su ayuda |
| i | Adónde lleva un enlace | es el paso de un correo a la app. Quien pregunta ya está adentro | prueba de rechazo |

## Dos errores de hoy

**1. El Asistente deja de contestar los pendientes cuando hay una aprobación de Formularios esperando.** `FormApprovalPendingItems` pone el nombre del formulario en `Subject`, y `AssistantToolDataBuilder.PendingAsync` rechaza la lectura entera si un pendiente con `Subject` no es de Usuarios, del dominio o de WhatsApp. Es justo la pregunta «¿qué quedó sin aprobar?». En la pantalla anda.

Probado el 26/12 sobre `34a43b6ec`: con un pendiente de Formularios, `org_pending` contesta `Assistant.QuickQuery.NotAvailable`. Con uno de configuración, contesta bien. La base común cambia lo que lee el chat, pero deja este armador para los accesos rápidos del Inicio: ahí seguiría fallando.

**2. Por MCP, `org_pending_v1` falla entera si la credencial tiene un rol que aprueba.** `HomeService` arma el contexto de una credencial con un usuario vacío, `FormApprovalPendingItems` lo usa para buscar sus roles y `RoleReader.ListOrganizationRoleIdsAsync` lanza una excepción. Leído en el código el 26/12, sin correrlo.

Los dos son chicos y conviene arreglarlos ahora, sin esperar esta etapa. Si siguen al llegar N1, los corrige B2.
