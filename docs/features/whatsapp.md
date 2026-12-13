# WhatsApp

**Revisado:** 2026-12-13

Módulo quitable que conecta los números de WhatsApp de Plataforma y de cada organización con la API Cloud de Meta. Lo usan quienes atienden chats y difusiones en una organización, los operadores de Plataforma con sus consultas y las personas en «Mensajes»; el núcleo lo usa además como canal de códigos, invitaciones y avisos.

Se instala con `AddWhatsAppModule` en cada capa y el núcleo nunca lo referencia ([módulos](../rules/modulos.md), [quitar WhatsApp](../guides/quitar-whatsapp.md)). Cómo se usa: [manual de WhatsApp](../manual/whatsapp/index.mdx). Cómo se configura Meta, la app y los secretos: [WhatsApp y Meta](../despliegue/whatsapp-y-meta.md). La decisión de producto es la [ADR 0038](../decisions/0038-whatsapp-de-atencion.md).

## Rutas y permisos

Todas las rutas de organización llevan `[Access(Business)]` y `[FeatureGate("whatsapp")]`; las de Plataforma, `[Access(Platform)]` y la ruta instalada del módulo; las personales, `[Access(Consumer)]` y la feature. El contrato completo está en el [OpenAPI](../contracts/openapi.json).

| Ruta (después de /api/) | Permiso | Además |
|---|---|---|
| `organization/whatsapp/customers/conversations*`, `contacts*` | `whatsapp.customers` | |
| `organization/whatsapp/internal/conversations*` | `whatsapp.internal` | |
| `organization/whatsapp/broadcasts*` | `whatsapp.broadcasts` | |
| `organization/whatsapp/numbers*` (y `…/{id}/bot`), `teams*`, `templates*` | `whatsapp.manage` | `teams/{id}/assistant` pide la feature `assistant` |
| `organization/whatsapp/assistant/agents*`, `attention`, `unanswered-topics*` | `whatsapp.manage` | features `whatsapp` y `assistant` |
| `organization/whatsapp/{bandeja}/conversations/{id}/assistant-mode` | `whatsapp.manage` y el de la bandeja | feature `assistant` |
| `organization/whatsapp/untaken` | ninguno propio | cuenta solo las bandejas que la persona puede ver |
| `organization/whatsapp/phone-imports*` («Cargar teléfonos») | `users.invite` | |
| `organization/whatsapp/settings` | `settings.read` (GET), `settings.manage` (PUT) | |
| `platform/whatsapp/number*`, `bot`, `teams*`, `templates*` | `platform.whatsapp.manage` | |
| `platform/whatsapp/conversations*`, `untaken` | `platform.whatsapp.attend` | |
| `platform/whatsapp/settings` | `platform.settings.manage` | |
| `me/whatsapp/conversations*` («Mensajes»), `chats*` (vincular desde Mi cuenta) | acceso personal | |
| `GET/POST /webhooks/whatsapp` | anónima | sin feature de organización; 404 común sin los dos secretos del webhook |

- Solo el Dueño recibe de entrada los cuatro permisos de organización; son de organización, no de empresa. Los dos de Plataforma se suman a quien tiene `platform.operators.manage` ([permisos](../rules/permisos.md)).
- Las bandejas, «Mensajes» y «Sin tomar» se actualizan con los avisos en vivo del tema `whatsapp` ([ADR 0078](../decisions/0078-avisos-en-vivo-por-sse.md)), sin sondeo.
- Los errores salen como ProblemDetails con `code` y `traceId`; los textos es/en los aporta el módulo por `IErrorTextSource` (`WhatsAppTexts.resx`).
- Cada pantalla con permiso tiene su artículo de ayuda es/en en `Infrastructure/Modules/Assistant/Help/Articles/whatsapp/`, con el permiso y el módulo de su pantalla.

## Webhook y entrada durable

- `WhatsAppWebhookFilter` corta el cuerpo real en 5 MiB (413) y verifica la firma `X-Hub-Signature-256` sobre los bytes originales antes del binder (401 `WhatsApp.Webhook.InvalidSignature`); un JSON firmado pero inválido es 400 `WhatsApp.Webhook.InvalidPayload`. El cuerpo original no se guarda ni se loguea.
- La cuota del POST es el perfil `WhatsAppWebhook` por IP y la del GET de verificación, `loginVerify`; los valores iniciales están en `PlatformRateLimits` y Plataforma los edita en pantalla ([cuotas](../rules/cuotas.md)). El rechazo es 429 `WhatsApp.Webhook.TooManyRequests`.
- `WhatsAppWebhookReader` procesa solo los campos `messages`, `smb_message_echoes`, `message_template_status_update`, `template_category_update`, `account_update` y `phone_number_quality_update`. Todo otro campo se ignora: `history` (el historial previo a conectar) y **`standby`**, por donde llegan los mensajes cuando el agente de IA de Meta es el primer respondedor del número; por eso ese agente va apagado ([WhatsApp y Meta](../despliegue/whatsapp-y-meta.md)).
- `WhatsAppWebhookWriter` guarda solo lo que llega a un número vigente (de Plataforma o de una organización). La organización sale siempre del canal persistido del número de destino, nunca del remitente, del host ni del payload.
- El 200 sale después del commit. El índice único `(PhoneNumberId, Wamid, EventType)` deduplica; una colisión revierte y repite en un scope nuevo. Un mensaje entrante nunca crea una sesión ni una identidad.
- Con el módulo apagado en una organización, sus mensajes y ecos se descartan con 200 (`WhatsAppModulePolicy`) y sus estados de entrega se siguen anotando; lo que ya estaba en la cola se conserva sin gastar intentos.
- `WhatsAppInboundService` reclama la cola con `SKIP LOCKED` y un lease durable, procesa dentro de una transacción y revalida el lease al terminar: si venció, revierte y reintenta con espera. Lo despierta la señal de Wolverine `DrainWhatsAppInbound` que el webhook encola en su transacción; la red de seguridad la reencola al arrancar y cada 15 minutos. Una copia con `WhatsApp:ProcessInboundInBackground=false` la devuelve a la cola compartida.
- Un contacto avanza en orden: no se reserva su entrada si queda antes otra suya sin procesar. Los mensajes y ecos van antes que los estados de entrega, así una difusión grande no demora lo que escribe una persona.
- La entrada de una organización se procesa en un scope propio como esa organización (`ITenantAccessInitializer`) y escribe en `tenant.WhatsAppChats`, `WhatsAppChatMessages` y `WhatsAppCustomers`; la copia global en `identity.WhatsAppMessages` pierde el texto al procesarse.
- Solo el texto humano permitido se guarda cifrado: un código de cuatro dígitos o más, un enlace o un token quedan fuera y no alimentan al bot (`WhatsAppSafeTextPolicy`).
- Un mensaje de un tipo que esta versión no conoce se guarda como «Otro»; lo que una versión no entiende se deja para otra copia ([ADR 0060](../decisions/0060-dos-versiones-conviven.md)).

## Números y su salud

- `identity.WhatsAppChannels` guarda cada número conectado, de una organización o de Plataforma (organización nula), con su token y su PIN cifrados y su estado. Es global e `IGlobalSecurityAudited`: cada cambio deja `TenantFeaturesChanged` o `PlatformSettingsChanged` en la misma transacción.

| Estado | Qué lo causa | Qué deja de hacer |
|---|---|---|
| `Connected` | el alta o la reconexión | — |
| `PaymentMissing` | un 131042 de Meta, por el webhook o al enviar | plantillas y difusiones; responde dentro del cupo gratis |
| `ReconnectRequired` | un 190, 401 o código 0 al enviar, sincronizar, leer el tope o «Comprobar» | responder, plantillas y difusiones |
| `Restricted` | `account_update`: `ACCOUNT_RESTRICTION` de tipo `RESTRICTED_BIZ_INITIATED_MESSAGING` (los otros tipos se ignoran) o `DISABLED_UPDATE` con `DISABLE` | plantillas y difusiones hasta el vencimiento |
| `Disconnected` | «Desconectar» | todo; los chats quedan para leer |

- **Conectar:** el alta embebida canjea el código, suscribe la app, registra el número (salvo en coexistencia) y lee `primary_funding_id`, todo fuera de la transacción. Si la cuenta trae varios números y el alta no dice cuál, responde 202 con un `selectionToken` sellado con Data Protection que vence a los 10 minutos (`WhatsApp.Number.SelectionExpired`); un número, canal u organización distintos dan 400 `WhatsApp.Number.SelectionInvalid`.
- **Una cuenta de Meta, una dueña:** una WABA con números vigentes pertenece a una sola organización o a Plataforma; otra recibe 409 `WhatsApp.Waba.AlreadyConnected`. Lo sostiene la exclusión `EX_WhatsAppChannels_WabaId_Owner`. Un identificador de número vigente vive en un solo lugar (409 `WhatsApp.Number.AlreadyConnected`).
- **Volver a conectar** un número vigente de la misma organización lo actualiza en el lugar: conserva canal, bot, chats y contador, y cambia token, empresa, cuenta y coexistencia; el evento marca qué cambió, nunca los valores. Se registra con el PIN guardado (`IWhatsAppChannelPinReader`): un PIN distinto da 133005 (`WhatsApp.Number.TwoStepVerification`), y otro número elegido en Meta, `WhatsApp.Number.ReconnectMismatch`.
- **Desconectar** descarta el token, conserva el PIN para una reconexión de la misma dueña (nunca entre organizaciones) y, después del commit y como mejor esfuerzo, desuscribe la WABA si quedó sin números vigentes; un alta simultánea de otro número de esa cuenta la vuelve a suscribir.
- **Restricciones y calidad:** con varias restricciones gana el vencimiento más lejano y una sin vencimiento es permanente; `ACCOUNT_REINSTATED` o `DISABLED_UPDATE` con `REINSTATE` la levantan. Cada `account_update` se ordena por el `time` de su entrada (`AccountEventAtUtc`) y se descarta si es más viejo que el aplicado; uno sin `time` se aplica igual. `phone_number_quality_update` actualiza `QualityRating`.
- **Un lock por número:** el webhook, el alta, el cambio de empresa, la revisión del medio de pago y el rechazo del outbox toman, en orden, los locks de cada número vigente y de su cuenta.
- **«Comprobar»** (`POST …/numbers/{id}/check`) relee en Meta el medio de pago y la calidad; un token que no se puede descifrar responde 503 y deja el número como estaba.
- **Cupo gratis:** `identity.WhatsAppChannelUsages` cuenta por mes los mensajes de servicio entregados y los que Meta cobra (`pricing.type = regular`). Sin medio de pago, un número responde hasta `WhatsAppFeature.FreeServiceMessagesPerMonth` por mes y después da `PaymentRequired`; el bot deja de mandar pero sigue anotando consentimiento, vínculo y pase a equipo. El mes se corta en la zona de la organización (en Plataforma, UTC).
- «Para resolver» suma los números para reconectar, restringidos y sin medio de pago, y las difusiones pausadas; el Inicio muestra la tarjeta `whatsapp` con la cantidad de números.

## Número de Plataforma

- Si `WhatsApp:PhoneNumberId` está configurado y no hay número de Plataforma, el arranque crea uno con el actor System (`WhatsAppPlatformChannelBootstrap`). Conectarlo desde la pantalla lo reemplaza; el mismo número se reconecta en el lugar. No tiene «Desconectar»: se cambia conectando otro.
- Cada copia lo tiene en memoria (`WhatsAppPlatformChannelState`) y lo relee después de cada cambio propio o cuando una lectura pasa `WhatsApp:ChannelRefreshSeconds`.
- Manda códigos, invitaciones y avisos de la cuenta con las plantillas del sistema ([plantillas del sistema](../operations/whatsapp-plantillas.md)). Sin número conectado no se ofrece WhatsApp para ingresar; sin medio de pago, códigos, invitaciones y avisos van por correo.
- Con «Atiende consultas» prendido, la entrada queda en `platform.PlatformWhatsAppChats` con sus equipos, plantillas «Para consultas» (solo Utility) y bandeja; apagado, responde solo el bot de ingreso.
- El webhook depende solo de sus dos secretos, no del número de Plataforma.

## Países habilitados

- Los países que reciben códigos de ingreso por WhatsApp los fija Plataforma en Configuración › WhatsApp (`PUT /api/platform/whatsapp/settings`, `WhatsAppPlatformSettings.AllowedCountries`, de 1 a 250 códigos ISO alfa-2). Mientras Plataforma no guardó su configuración vale `WhatsApp:AllowedCountries` (por defecto `AR`), que solo sirve de semilla ([ADR 0060](../decisions/0060-dos-versiones-conviven.md)). El valor de cada pedido lo da `WhatsAppSettingsResolver.AllowedCountriesAsync`.
- Guardar exige que al menos un país tenga tarifa vigente de Meta en Marketing, Utility y Authentication: si no, 400 `WhatsApp.Settings.CountriesWithoutRates` en `allowedCountries`.
- La lista decide, por el país real del E.164 (`IWhatsAppChannelSettings.ValidateNewDestination`):
  - el alta o la verificación de un teléfono nuevo para ingresar (400 `WhatsApp.Phone.CountryNotAllowed` en `phone`); un teléfono ya verificado sigue entrando aunque se retire su país;
  - los países que publica `GET /api/auth/methods` para el canal WhatsApp (`ILoginCodeChannel.CountriesAsync`);
  - si el bot de Plataforma le ofrece a un desconocido «Crear mi cuenta» (registro abierto y país habilitado) o la variante cerrada;
  - qué filas de «Cargar teléfonos» se invitan: un número de otro país queda «No se carga»;
  - la tarifa de respaldo del estimador de costos (`WhatsAppCostResolver`): el primer país habilitado con tarifa vigente, y si ninguno la tiene, la primera tarifa vigente de la tabla (marcada como respaldo).
- No limita los números que una organización conecta ni los contactos que la atienden: la importación de contactos interpreta el teléfono con el país de la organización.
- Las tarifas viven en `platform.WhatsAppRates` (país, categoría, monto, moneda y vigencia), cargadas del JSON versionado `Infrastructure/Modules/WhatsApp/ReferenceData/meta-rates-<fecha>.json` (`WhatsAppRateSeed`) y leídas por `IWhatsAppRateReader`; hoy traen Argentina.

## Bot

- Hay uno por número (`tenant.WhatsAppBots`, auditado) y uno de Plataforma (`platform.PlatformWhatsAppBots`). Sin configurar responde con los valores iniciales (textos en la cultura de la organización, de lunes a viernes de 9 a 18 en su zona, sin menú); el primer cambio lo guarda.
- El bot no se apaga, y «Bienvenida» y «Fuera de horario» se editan pero no se apagan. Nunca responde pasadas las 24 horas ni desde un número desconectado.
- Una conversación empieza cuando la ventana de 24 horas estaba cerrada y vuelve a pasar por el bot, sin equipo ni quien la tome; no hay botón para cerrarla. Excepción: si en las 24 horas anteriores un operador mandó una plantilla en ese chat y sigue tomado o en un equipo, la respuesta sigue ahí, sin bot; una difusión no cuenta.
- Un teléfono verificado de un miembro activo (`IActiveMemberPhoneReader`) va directo al equipo de Internos elegido, sin menú; si dejó de ser miembro, a Clientes.
- Los clientes reciben la bienvenida o «Fuera de horario» con el menú como lista interactiva (filas `bot.option.<id>`, hasta `WhatsAppFeature.MaxMenuOptions`). Cada opción pasa a un equipo de Clientes o contesta un texto; ahí termina el bot.
- «Preguntar por promociones» pregunta una sola vez por contacto (`bot.promotions.yes|no`, origen `Bot`). Una respuesta escrita antes de una baja procesada primero no la pisa (`WhatsAppCustomer.AnswerPromotions`).
- Lo que dice el bot queda en la conversación sin autor y no cuenta como respuesta de una persona. Pasado el cupo gratis sin medio de pago, no manda nada y no da por hecha una pregunta que no salió.
- **Bot de Plataforma:** cuenta común recibe el botón «Entrar a mi cuenta» hacia `/login`, sin enlace secreto, y su nombre solo si el número sigue siendo suyo y la cuenta está activa; un operador recibe solo la frase neutra «Para entrar, usá la web.».
- **Desconocido en el bot de Plataforma:** un desconocido recibe «Crear mi cuenta» hacia `/registro?channel=whatsapp` (sin teléfono en la URL) o, con el registro cerrado o su país fuera de la lista, los botones `bot.sign-in` y `bot.recover`. Con las consultas prendidas, el menú empieza por «Entrar a mi cuenta», que ocupa un lugar de los diez. Los textos usan el nombre de la app que guarda Plataforma (`PlatformSettings.AppName`). Detalle del ingreso: [Identidad](identidad.md#sin-enlaces-de-ingreso).
- El bot decide con la cuenta y el método originales de la entrada (`OriginalUserId`, `OriginalMethodId`), tomados bajo lock; nunca se apropia de historia de otro dueño del número.

## Equipos y atención

- Un equipo de organización (`tenant.WhatsAppTeams`) atiende una bandeja, Clientes o Internos, y sus integrantes son miembros activos (hasta `WhatsAppFeature.MaxTeamMembers`); uno de Plataforma (`PlatformWhatsAppTeams`), operadores activos, mostrados con su correo si no tienen nombre (`IPlatformOperatorDisplayReader`). El nombre es único sin distinguir mayúsculas (`WhatsApp.Team.NameTaken`). Borrar un equipo lo saca del bot y deja sus chats sin equipo.
- Quien tiene el permiso de una bandeja la ve entera; los equipos ordenan a quién le llega y filtran. Los conteos son de la bandeja entera.
- **Tomar** usa el lock de la fila: el segundo recibe `TakenByOther` con el nombre de quien la tomó, y su mensaje no sale. Responder sin tomar toma.
- **Responder** pasada la ventana da `WindowClosed`; con el número desconectado, `ReadOnly`; sin medio de pago y con el cupo gastado, `PaymentRequired`. Las notas nunca salen.
- **Pasar** a un equipo deja el chat sin tomar ahí; a una persona, tomado por ella, solo si su cuenta está activa y puede atender esa bandeja (`WhatsAppAttendancePolicy`, que lee estados y permisos efectivos sin caché). Si no, 400 en `memberId`.
- **Pérdida de acceso:** `IMemberAccessObserver` avisa en la misma transacción cuando a alguien lo suspenden, lo quitan o le cambian los roles, y `WhatsAppMemberAccessObserver` devuelve a «Sin tomar» los chats de la bandeja que ya no puede atender. En Plataforma lo hace `IPlatformOperatorAccessObserver`. Una suspensión de la cuenta en toda la plataforma suelta sus chats en cada organización después del commit (`IAccountSuspensionObserver`), una organización por vez; una que falla queda en el log.
- **Plantillas en el chat:** se puede mandar una aprobada en la cuenta del número del chat en cualquier momento; Marketing solo a un contacto que acepta promociones (en Internos y en Plataforma, solo Utility), y siempre con medio de pago. Queda en el chat con sus valores.
- **«Chats esperando»:** Wolverine agenda `CheckWhatsAppWaitingNotices` para el plazo de cada equipo, con `WhatsAppWaitingNoticeJob` de respaldo. Cuando el chat sin tomar más viejo pasa ese plazo, sale un correo por integrante activo, a su correo principal y en su cultura, armado con el renderizador común de avisos (`WhatsAppWaitingEmailRenderer`). No se repite hasta que la bandeja se vacía (`WhatsAppTeamNotices`); «No avisar» deja al equipo afuera. En Plataforma es «Consultas esperando».
- **Coexistencia:** cada eco de `smb_message_echoes` queda como saliente del chat, cifrado, sin autor, una vez por id de Meta y con `SentFromPhone` («Enviado desde el celular»). Cuenta como respuesta: frena «Chats esperando», sin disparar el bot, abrir la ventana ni cambiar quién lo tiene. Un mensaje del cliente anterior a un eco que llegó primero no deja el chat esperando ni hace saludar al bot.

## Modo de atención y asistentes

Requiere el módulo Asistente; la configuración de los casos, los topes y los asistentes está en [Asistente](asistente.md).

- Cada bandeja de organización tiene su modo inicial y su regla de retorno (`WhatsAppInboxAttention`; «por inactividad», de 5 a 1440 minutos). Una conversación fijada conserva su modo.
- Tomar o responder pasa el chat a atención manual, quita «Necesita una persona» e invalida el turno pendiente. Pasar a Asistente pide `whatsapp.manage` además del permiso de la bandeja. El menú del bot se usa en Clientes en atención manual.
- Los mensajes entrantes agrupan la ráfaga; el turno es el mensaje durable `RunWhatsAppAssistantTurn`, que comprueba ventana, módulo, modo y la entrada que abrió la ráfaga. Si una persona tomó el chat mientras tanto, la respuesta queda como borrador.
- Los topes de respuestas y ofrecimientos se cuentan por chat y día en la zona de la organización; el de IA, por organización y mes. Cada derivación muestra su motivo. Los audios se transcriben antes de evaluar el caso (`ISpeechTranscriber`) y el texto vence con el chat.
- El historial de cambios de modo guarda fecha, motivo y cuenta cuando intervino una persona; la baja de cuenta borra esa atribución.
- «Preguntas sin respuesta» agrupa temas sin nombres ni mensajes; quien tiene `whatsapp.manage` los revisa o descarta con su versión, y una consulta posterior puede reabrir uno descartado.
- **Asistente por equipo:** cada equipo usa uno de la organización o el principal. En Clientes, con varios activos, el menú elige equipo; si la persona escribe en vez de elegir, el bot reenvía el menú una vez y después contesta el principal. Al pasar de equipo, la ráfaga siguiente usa el asistente del destino. Dar de baja un secundario pasa sus equipos al principal, y una respuesta suya en curso se descarta.

## Contactos

- Cada contacto guarda nombre, etiquetas (hasta `WhatsAppFeature.MaxContactTags`), número y consentimiento de promociones con su origen (`Bot`, `Import`, `Manual`, `Unsubscribe`) y fecha. «Atender clientes» los ve, los edita con versión y cambia el consentimiento a mano; una baja solo la deshace la persona.
- Un contacto sin nombre toma el de su perfil de WhatsApp una sola vez, al pasar a la organización; el nombre del perfil se guarda cifrado.
- La lista filtra por etiqueta y consentimiento y busca por nombre y número. La ficha lista sus conversaciones y las difusiones que le salieron.
- **Importar** (.xlsx, o .csv en UTF-8 separado por coma, punto y coma o tabulación) reconoce las columnas por su encabezado en cualquier cultura habilitada (`SpreadsheetHeaderNormalizer`), interpreta el teléfono con el país de la organización y se revisa antes sin guardar (`import/preview`). Cada fila rechazada lleva su número y su motivo (`WhatsApp.Import.Reason.*`). Sin «Sí» queda «Sin respuesta»; importar no deshace una baja.
- Los topes del archivo son los del escáner común de planillas (`SpreadsheetScanner`) y las filas, `WhatsAppFeature.MaxImportRows`; pasado uno, 400 `WhatsApp.Import.InvalidFile` o `WhatsApp.Import.TooManyRows`.
- El alta de contactos de una organización se serializa con un lock por organización, y la entrada y la importación bloquean la fila que actualizan.

## Cargar teléfonos

- `phone-imports/preview` decide por fila, sin guardar: un teléfono verificado de un miembro activo «ya es miembro»; uno inactivo, inválido, repetido o de un país no habilitado no se carga; cualquier otro se invita. Un número con cuenta que no es miembro se ve igual que uno sin cuenta.
- `phone-imports` invita en una transacción con la plantilla `invitacion_organizacion`, la empresa y los roles elegidos (los roles van solo con empresa); una invitación pendiente de ese teléfono se reemplaza. Pide `consentConfirmed: true` (400 `WhatsApp.PhoneImport.ConsentRequired`) y guarda quién lo confirmó y cuándo.
- Sin el número de Plataforma o sin su medio de pago responde 503 `Invitations.Invitation.ChannelUnavailable`. El pedido admite hasta `WhatsAppFeature.MaxPhoneImport` teléfonos.
- Las invitaciones por WhatsApp tienen dos topes de 24 horas móviles, por organización y de toda la plataforma (`WhatsAppQuotaOptions`, contados en `identity.MessageQuotaBuckets` por `WhatsAppPhoneImportQuotaGuard`): si no entra, 429 `WhatsApp.PhoneImport.DailyLimit` con `retryAfter`; una carga mayor que el menor de los dos, 400 `WhatsApp.PhoneImport.TooManyInvitations`. Reenviar una invitación por WhatsApp desde Usuarios o una empresa cuenta igual (`IInvitationAdmission`). Cuándo subirlos: [WhatsApp y Meta](../despliegue/whatsapp-y-meta.md).

## Plantillas

- La organización crea Utility o Marketing y se mandan a Meta en la cuenta de cada número vigente; sin uno, 409 `WhatsApp.Template.NumberRequired`. El nombre de Meta sale del visible (minúsculas, sin acentos, con guiones bajos) y es único por organización (`WhatsApp.Template.NameTaken`).
- Una Marketing lleva el botón «No recibir más» en su idioma. La plantilla guarda si se creó con el botón y el envío decide por eso, no por la categoría que Meta le ponga después: una Utility que Meta pasó a Marketing sale sin botón en un chat y no sirve para difusiones.
- Lo que Meta dice de cada plantilla por cuenta vive en `identity.WhatsAppTemplateStates`: lo escriben la creación, los webhooks de estado y categoría y `WhatsAppTemplateSyncJob` (una sola copia por hora, una transacción por cuenta), que además crea las que le falten a una cuenta vigente y trae las del sistema. Una plantilla queda rechazada si alguna cuenta la rechazó, pausada si alguna la pausó y aprobada solo si la aprobaron todas.
- Borrarla la quita de Meta; si una cuenta falla queda `PendingDeletion` y la sincronización reintenta. Un estado que la app no emitió (`IsUnowned`) nunca aprueba una plantilla propia.
- Plataforma ve «Para consultas» (solo Utility) y «Del sistema», solo de lectura. El inventario y los textos para cargar en Meta están en [plantillas del sistema](../operations/whatsapp-plantillas.md).
- Una plantilla con encabezado de documento PDF se crea solo con `WhatsApp:EnableDocumentTemplateCreation` (`WhatsAppTemplateDocumentUpload`).

## Difusiones

- **Crear y estimar:** solo con una Marketing aprobada creada con el botón (si no, 409 `WhatsApp.Broadcast.TemplateWithoutUnsubscribe`) que algún número conectado pueda mandar, y solo a los contactos que aceptan promociones, todos o los de una etiqueta (`WhatsApp.Broadcast.NoRecipients`). La estimación usa la tarifa vigente del país de cada número (`WhatsAppCostResolver`, redondeado a la moneda); sin tarifa, la de respaldo. Los destinatarios se fijan al crearla.
- **Cómo sale:** una señal de Wolverine la dispara a su hora, con `WhatsAppBroadcastJob` de respaldo. El despacho (`WhatsAppBroadcastDispatchService`) la manda en tandas respetando el tope de Meta por 24 horas y vuelve a mirar el consentimiento. Cada mensaje recibe su segundo de salida (80 por segundo, 20 en coexistencia, `WhatsAppFeature`) y, al mandar, un contador compartido por número (`WhatsAppBroadcastPacer`, Redis con respaldo en `platform.RateLimitCounters`) posterga sin gastar intento lo que se pase. Las respuestas, los códigos y los avisos no pasan por ese contador.
- **Baja:** el botón `bot.unsubscribe` o un mensaje que es solo una frase de baja («baja», «stop», «no recibir más»…, sin importar mayúsculas, acentos ni signos de los bordes, `WhatsAppOptOutPolicy`) dan de baja al contacto y al destinatario; escribir en los 7 días siguientes cuenta como respuesta.
- **Pausa:** si el número pide reconectar, está restringido, no tiene medio de pago o dejó de estar disponible, la difusión queda `Paused` con su motivo y lo que estaba en la cola vuelve a pendiente; `WhatsAppCloudClient` no manda un mensaje de una difusión pausada o cancelada. Si Meta no devuelve el tope, la difusión espera a la vuelta siguiente; a la tercera vuelta seguida queda pausada con `ChannelUnavailable` (`WhatsAppBroadcastLimitGuard`; ese contador es de cada copia, distinto del de ritmo).
- **Reanudar** (`POST …/broadcasts/{id}/resume`, con versión) la devuelve a `Sending` solo si la plantilla sigue aprobada y hay un número que la mande (`WhatsApp.Broadcast.NotPaused` si no estaba en pausa). **Cancelar** vale programada o en pausa (`WhatsApp.Broadcast.NotCancellable`); lo que queda en la cola lo retira la vuelta siguiente.
- **Módulo apagado:** la difusión queda en pausa, sin cancelarse; el trabajo retira de la cola lo que no salió (`IOutbox.WithdrawAsync`) y, al prenderlo, sigue sola mirando otra vez el consentimiento y el tope.
- El estado de cada destinatario sale del envío: Mandado, Entregado, Leído, Respondió, Se dio de baja, No llegó o Sin confirmar (que se cuenta aparte en `uncertain` y no se revisa).

## Archivos del chat

- Cada adjunto que llega queda pendiente en `WhatsAppChatFiles` y la organización recibe un turno `DownloadChatMedia` en la cola `whatsapp` que baja de a pocos y vuelve al final si queda trabajo ([ADR 0080](../decisions/0080-turno-por-organizacion-en-las-colas.md)); `WhatsAppChatMediaRescueJob` reencola un turno perdido. Se verifica contenido y hash antes de asociarlo.
- Tipos y topes: `WhatsAppChatMediaPolicy` (en MB decimales, como Meta). Lo que no entra queda `Skipped`, sin bajarse. Una reacción no entra como mensaje.
- Salida: `POST …/conversations/{id}/attachments` con idempotencia, en las tres bandejas. El archivo sube primero a `/media` (si falla, no salió nada y se reintenta) y después va a `/messages`. Las descargas comprueban permiso y vínculo al abrir.
- El texto de un audio se anota como otro mensaje del chat, con el mismo autor y su propio envío.

## Formularios por WhatsApp

Formularios y WhatsApp se hablan solo por los puertos de `Application/Interfaces/Integrations/StructuredData/` (`IStructuredFormChannel`, `IStructuredFormSource`, `IStructuredRecordSink`, `IStructuredRecordSource`, `IStructuredContactSource`, `IStructuredDocumentConversation`), con su versión apagada si falta uno de los dos módulos. La conducta del formulario está en [Formularios](formularios.md).

- **Publicar** arma un Flow por versión y por cuenta de Meta (`WhatsAppFlowBinding`, `WhatsAppFlowClient`); ver [Lo que exige Meta en un Flow](#lo-que-exige-meta-en-un-flow).
- **Enviar formulario** desde Clientes o Internos (`GET`/`POST …/conversations/{id}/forms`): el `GET` trae con cada formulario lo que impide mandarlo (`Forms.Offer.*`). El envío crea una `WhatsAppFlowSession` con su token y la oferta cifrada, que vence según el plazo de la Configuración de WhatsApp de la organización (`flowSessionHours`, hasta el máximo de Plataforma).
- **Pedido de ubicación:** un formulario puede pedir una ubicación antes de abrir el Flow; el chat muestra si llegó o se omitió y la ubicación se valida con la versión sellada.
- **La respuesta** llega como `nfm_reply`, se guarda cifrada, nunca pasa por el bot y se verifica contra la oferta antes de capturarse; una falla técnica se reintenta con espera, y una respuesta que no se puede abrir se asienta como no reconocida. `WhatsAppFormMessageStateBuilder` y `WhatsAppFormCardBuilder` arman la tarjeta del chat; ver los valores pide `formrecords.read`.
- **Respuesta perdida:** el aviso `131052` programa `ResendLostFlowReply`, que reenvía la misma versión si el remitente original sigue con permiso y la ventana abierta, sin tomar el chat.
- **Avisos de reglas:** los avisos automáticos de Formularios salen detrás de las respuestas del mismo chat; dentro de la ventana, texto o PDF directo; fuera, una plantilla vigente (con documento si corresponde). Un PDF se abre bajo la organización del outbox y se sube a `/media`. Los avisos con PDF o mapa los habilita `Forms:EnableDocumentNotices`.
- **Retiro de los Flows:** dar de baja, borrar o reemplazar una versión, o una publicación fallida, deprecan sus Flows cuando vence el último envío abierto (`WhatsAppFlowDeprecationService`, señal de Wolverine y `WhatsAppFlowDeprecationJob`), con reintentos acotados; borrar un formulario con envíos abiertos da `Forms.Definition.HasOpenSends`. `WhatsAppFlowSessionCleanupJob` borra las ofertas vencidas.
- **Documentos recibidos** (con Formularios y Asistente): una foto, PDF, Word o Excel puede alimentar la lectura de un formulario publicado; en Internos se comprueban cuenta activa, teléfono verificado y `formrecords.create`. El Flow puede ir prellenado o con el original adjunto (perfil r14). Una ubicación o un contacto compartido pueden completar el último formulario pendiente. La autoría por WhatsApp muestra un resumen con acciones que se vuelven a comprobar al crear (`WhatsAppAuthoringButtonPolicy`). Detalle: [Formularios](formularios.md) y [Asistente](asistente.md).
- La prueba real con Meta de estos envíos es de la I1 de la E10 ([e2e de WhatsApp](../guides/e2e-whatsapp.md)).

## Lo que exige Meta en un Flow

Lo arma `WhatsAppFlowBuilder` (partes `.Screens`, `.Logic`, `.LogicPlan`, `.Conditions`, `.Prefill` y `.Documents`) con los topes de `WhatsAppFlowLimits`; lo publica y verifica `WhatsAppFlowClient` y lo manda `WhatsAppCloudClient`. Es Flow JSON `7.3` estático (sin endpoint), en la versión de Graph de `WhatsApp:GraphApiVersion`.

**Perfiles** (`WhatsAppFlowBinding`). Cada binding guarda el suyo y la respuesta se verifica con él; se aceptan respuestas de r9 a r14, y una de un perfil desconocido se deja para otra copia y, pasado un día, se rechaza.

| Perfil | Qué lleva |
|---|---|
| `flow-static-7.3-r9` · `r10` | pantallas `FORM`, `FORM_A`…: el layout de una columna de Meta (tipo SingleColumnLayout) > `Form` > controles + `Footer`; la última hace `complete` con `field_<GuidN>`. r10 suma fotos y documentos |
| `r11` · `r12` | condiciones y bloque, con `routing_model`; r12 con una pregunta Correo |
| `r13` | el que se publica hoy (`BuildPublishedProfile`): el que corresponda, más valores iniciales |
| `r14` | r13 con el original de un documento adjunto a la sesión |

**Componentes.** Texto corto: `TextInput` con `max-chars` (Correo, `input-type: email`). Texto largo: `TextArea`. Número: `TextInput` con `WhatsAppFlowBuilder.NumberPattern`. Fecha: `CalendarPicker`. Sí/no: `RadioButtonsGroup` (`true`/`false`). Elegir una: `Dropdown`. Elegir varias: `CheckboxGroup`. Foto y documento: `PhotoPicker` y `DocumentPicker`. Títulos: `TextSubheading`. Los topes van como números JSON.

**Límites** (`WhatsAppFlowLimits`, en UTF-16; no se recorta: «Comprobar» marca la pregunta): largo de etiqueta, ayuda, opción, título, botón y nombre del Flow; cantidad de preguntas, opciones, componentes por pantalla (`TooManyComponents`) y 1 MiB de JSON. Una «elegir una» con ayuda frena (`WhatsApp.Flow.UnsupportedConfiguration`). La respuesta tiene un presupuesto de 16 KiB (64 KiB con archivo o bloque) calculado sobre el peor caso; si se pasa, no se publica (`ResponseTooLarge`).

**Publicar** (con `InFlight` commiteado antes de cada POST):
1. `GET {waba}/phone_numbers`: números y ninguno sin medio de pago;
2. `POST {waba}/flows` con `categories: ["OTHER"]`;
3. `POST {flow}/assets` con `asset_type=FLOW_JSON`; cada `validation_errors[].pointers[].path` se ubica en su pregunta;
4. `POST {flow}/publish`;
5. verificar el Flow (`status`, WABA, `health_status`) y, publicado, bajar el asset solo de `mmg.whatsapp.net` o `*.fbcdn.net`, sin redirecciones y hasta 1 MiB, con SHA-256 igual a `FlowJsonHash`. `DRAFT`, `PENDING` y `THROTTLED` se vuelven a mirar; `DEPRECATED` y `BLOCKED` fallan.

El nombre del Flow es único en la cuenta: formulario, versión y los últimos 8 caracteres del id de la publicación («Visita a cliente · v4 · ab63a1f9»).

**Errores de Meta.** Inciertos, que se verifican y no se repiten: 5xx, 429, tiempo agotado, cuerpo ilegible (salvo un 401), un Create 2xx sin id. Definitivos: los demás 4xx y `validation_errors` (`ValidationFailed` o `ValidationUnlocated`). El 141006 (sin medio de pago) es `WhatsApp.Flow.AccountUnavailable`.

**Vista previa.** `GET {flow}?fields=preview.invalidate(false)` da `preview_url` (https de `business.facebook.com`). `WhatsAppFlowPreviewLinkBuilder` quita `debug`, suma `interactive=true`, `flow_action=navigate` y `flow_action_payload`; Meta decodifica el payload dos veces, así que cada `%` del JSON va como `%`. El enlace no pasa de 6.000 caracteres. El marco lo habilita `MetaContentSecurityPolicySource`.

**El mensaje.** `interactive.type: flow` con `flow_message_version: "3"`, `flow_id`, `flow_token`, `flow_cta`, `flow_action: navigate` y `flow_action_payload: {screen: "FORM", data?}`; `data` vacío no se manda, porque Android no abre el Flow.

**La respuesta.** `nfm_reply` con `response_json`. Elegir varias y archivos llegan como arreglos; una opcional vacía llega omitida. Un número se lee con el separador del idioma de la sesión (lo ambiguo da `WhatsApp.Flow.NumberAmbiguous`); una fecha, `yyyy-MM-dd`.

**Condiciones e ítems.** Cada `If` lleva una sola comparación (Meta rechaza `&&` y `||`), anidadas hasta 3; una pantalla lee otra con `${screen.<pantalla>.form.<campo>}`; ninguna pantalla que envía navega a otra rama: el cierre envía todo lo visitado; cada ítem del bloque usa `field_<GuidN>_r<n>`. Lo que no se puede mostrar frena con `WhatsApp.Flow.ConditionNotSupported` y su `reason` (`number`, `date`, `multiple`, `file`, `email`, `catalogValues`, `chain`, `unansweredConditional`).

**Lo que ya costó aprenderlo:** ningún texto fijo lleva una coma seguida de `]` o `}`, porque el cliente de los Flows la borra; los topes van como números; no se declara `data` vacío.

## Operación y entrega

- El outbox del núcleo cifra destino y payload, reclama con lease, manda a Meta fuera de la transacción y confirma en otra; `Sent` es aceptación, no entrega. Cada envío lleva como `OrderingKey` el HMAC del número que manda y el que recibe; el operador, el bot, los códigos y las confirmaciones van con prioridad 0, y difusiones, invitaciones y avisos de la cuenta con 1.
- `WhatsAppCloudClient` clasifica cada intento solo por el código de Meta ([ADR 0066](../decisions/0066-lo-que-no-se-sabe-si-salio.md)), con el mapeo compartido `WhatsAppSendFailures`:

| Resultado | Cuándo | Qué pasa |
|---|---|---|
| No salió | sin conexión, circuito abierto, 429, límites de Meta (4, 80007, 130429, 131048, 131056), 131057, 5xx con 131000, 131016, 2 o 133004, o una falla antes del POST | vuelve a la cola hasta los intentos del canal `whatsapp`; al final, `RateLimited` o `Unavailable` |
| Sin confirmar | espera vencida, respuesta cortada, 5xx sin código, 200 sin id | no se repite; sin `wamid` no se reconcilia solo |
| Definitivo | `NotAllowed` (131030), `WindowClosed` (131047 o ventana vencida antes de llamar), `Undeliverable` (131026), `PaymentRequired` (131042), `MarketingLimit` (131049), `TokenInvalid` (0, 190, 401), `PermissionMissing` (3, 10, 200–299, 403), `ReadOnly`, `Rejected` | «No se pudo mandar» con su motivo |

- Un `failed` que llega por el webhook usa el mismo mapeo, salvo los temporales, que son `FailedAfterAccepted` porque Meta ya había aceptado. Entregado, leído y fallido llegan en vivo al chat y al destinatario de la difusión (en una organización, como eventos de la cola de entrada procesados en su alcance) y nunca retroceden: una falla solo pisa lo enviado o «Sin confirmar».
- **Revisar** un «Sin confirmar» (`POST {bandeja}/conversations/{id}/messages/{messageId}/review`) lo hace cualquiera que puede enviar en esa bandeja, sin tomar el chat; guarda quién y cuándo, no reenvía, y lo que no está sin confirmar da 409 `WhatsApp.Message.NotUncertain`.
- Un reply libre lleva el cierre de su ventana (`LastInboundAtUtc + 24 h`) y el cliente lo vuelve a mirar antes del POST; las plantillas no usan la ventana.
- El cliente de mensajes usa la espera del canal `whatsapp` del outbox, sin circuito común entre organizaciones. El de plantillas (`WhatsAppTemplateClient`) espera 30 s, reintenta solo la lista y el límite y responde 503 `WhatsApp.Number.MetaRejected` con `metaCode` `timeout` o `unavailable`. El del alta (`WhatsAppGraphClient`) no lleva resiliencia.
- Apagar la Api devuelve a la cola lo que no llamó a Meta y deja «Sin confirmar» lo que se cortó después. Las métricas van sin organización ni número ([logs](../rules/logs.md)).

## Vínculos y privacidad

- **Vínculo con la cuenta** (`engagement.WhatsAppConversationLinks`, dato compartido con RLS de partes): un mensaje desde el teléfono verificado de una cuenta crea un vínculo `Unlinked`. Se pasa a `Linked` con el botón `bot.link` del bot («Ofrecer vincular su cuenta», una vez por titular del número) o desde Mi cuenta con un código al número de ese chat (`me/whatsapp/chats/{linkId}/code` y `/link`, que comparte el cupo de códigos). Desvincular vuelve a `Unlinked` y borra las copias.
- Solo un `Linked` copia a `engagement.WhatsAppLinkedMessages` lo que escribe la persona, lo que responde la organización y el bot (nunca notas ni autor), y solo mientras el número siga verificado en esa cuenta: un número reciclado no suma nada. La persona lo lee en «Mensajes»; es también la fuente `whatsapp` de `IConsumerInteractionSource`. Mi cuenta muestra hasta cuándo le llegan avisos (`noticesUntilUtc`, último mensaje más 24 h).
- `WhatsAppPhoneLinkObserver` (puerto `IPhoneLinkObserver`) recibe el teléfono ya verificado y vincula solo un contacto libre o el propio; quitar el teléfono en Mi cuenta borra los vínculos de ese número y esa cuenta (`WhatsAppContactRemover.RemoveMethodAsync`).
- **Baja de la cuenta** (`WhatsAppAccountDeletionParticipant`): en cada organización sus respuestas, notas y revisiones quedan sin autor y sus chats tomados quedan sin tomar; en su espacio personal se borran sus vínculos y copias; en el paso global se retiran sus contactos propios y su nombre sale de las consultas de Plataforma. `OriginalUserId` y `OriginalMethodId` quedan como ids técnicos.
- **Contenido cifrado** ([ADR 0065](../decisions/0065-contenido-del-chat-cifrado.md)): el texto de los mensajes, notas, lo que dijo el bot, los valores de plantillas y la vista previa se guardan en `bytea` cifrados por `WhatsAppChatContentConverter`, atados a la organización (o con su propósito en `platform` y `engagement`). Quedan en claro el nombre y el número del contacto, el autor, las etiquetas y el consentimiento. El contenido no se busca, ordena ni compara en SQL; lo que el anillo ya no abre se lee vacío.
- **Retención:** el contenido de los chats vence con el plazo de su dueño: la organización lo elige en su Configuración de WhatsApp (de 1 día al máximo de Plataforma, `WhatsAppSettingsLimits`), y Plataforma, el de su número y ese máximo. Un mensaje vencido queda como hecho sin contenido. `WhatsAppMessageRetentionJob` (una vez por día) purga cada organización en su alcance con `TenantJobRunner` y los chats de Plataforma en lotes `SKIP LOCKED`; una organización que falla no frena a las demás. Apagar el módulo no borra nada.
- La copia técnica `identity.WhatsAppMessages` se borra entera a los 90 días de recibida, una vez terminada, después de pasar el estado final de cada envío a sus chats y difusiones; lo que la cola todavía procesa conserva la fila sin texto. El outbox se corta a los 30 días ([ADR 0062](../decisions/0062-retencion-de-los-datos-del-ingreso.md)).
- La exportación de datos de una persona es planeada (E10); su inventario es el de [datos personales](../rules/datos-personales.md).

## Cuota de códigos

Es del número de Plataforma, porque un código no es de una organización. Los valores están en `WhatsAppOptions` y en [WhatsApp y Meta](../despliegue/whatsapp-y-meta.md); el flujo del código, en [Identidad](identidad.md).

- `WhatsApp:DailyAuthCodeLimit` es el único total por día UTC (`identity.WhatsAppCodeQuotas`). `ProtectedAuthCodeFraction` reserva una parte para los ingresos a un teléfono verificado y utilizable del dueño real: los envíos nuevos gastan solo el resto, y hasta `DailyNewAuthCodeIpLimit` por IP y día. La protección es un mínimo, no un techo: sin nuevos, los ingresos usan todo. Pasado el total, 429 `WhatsApp.LoginCode.DailyLimit` con `retryAfter`.
- Desde Mi cuenta, cada cuenta pide además hasta `DailyAccountCodeLimit` códigos en 24 horas móviles (`identity.MessageQuotaBuckets`, cuenta en HMAC): 429 `WhatsApp.LoginCode.AccountDailyLimit`.
- `identity.WhatsAppCodeQuotaIps` guarda solo el contador y un HMAC de la IP canónica (IPv4 y su forma mapped juntas, IPv6 por su /64, sin IP un bucket fijo), con la clave OTP en un dominio propio. El mantenimiento borra los días terminados.
- `LoginCodeIssuer` prepara sin escribir y cada caller admite recién al decidir encolar, dentro de su única transacción: un rechazo no deja código, outbox ni gasto; un rollback no gasta y un replay gasta uno. Borrar una cuenta, un OTP o una fila de IP no devuelve capacidad.

## Puertos del núcleo

| Puerto | Para qué lo usa WhatsApp |
|---|---|
| `ILoginCodeChannel`, `ILoginCodeAdmission` | mandar códigos de ingreso y publicar sus países |
| `IInvitationChannel`, `IInvitationAdmission`, `IAccountNoticeChannel`, `IChannelSender` | invitaciones y avisos de la cuenta por el número de Plataforma |
| `IOutboxDeliveryObserver`, `IOutboxAcceptanceContinuation`, `IOutboxRetentionParticipant` | anotar entrega y pasar el estado final antes de borrar |
| `IPhoneLinkObserver`, `IActiveMemberPhoneReader` | vincular por teléfono verificado y reconocer a los empleados |
| `IMemberAccessObserver`, `IPlatformOperatorAccessObserver`, `IAccountSuspensionObserver`, `IAccountDeletionParticipant` | soltar chats y borrar datos ante cambios de la cuenta |
| `IConsumerInteractionSource`, `INotificationSource`, `IPendingItemSource`, `ILiveNoticeTopicGuard` | «Mensajes», avisos, «Para resolver» y avisos en vivo |
| `IStructured*` | Formularios ([arriba](#formularios-por-whatsapp)) |
| `ISpeechTranscriber`, `IAssistantActionSource`, `IConversationTopicActionReader` | Asistente en los chats |
| `IFeatureDefinitionContributor`, `IPersistenceModelContributor`, `IQueuedMessageContributor`, `IBackgroundSafetyNetParticipant`, `IFileUseContributor`, `IContentSecurityPolicySource`, `IErrorTextSource`, `IAuditTextSource` | enchufar la feature, el modelo EF, las colas, la red de seguridad, los archivos, la CSP y los textos |

Sin el módulo, cada puerto tiene su versión vacía o apagada y el ingreso ofrece solo correo y Google.

## Trabajos de fondo

| Trabajo | Cada cuánto | Qué hace |
|---|---|---|
| `WhatsAppBroadcastJob` | 5 min | respaldo del despacho de difusiones |
| `WhatsAppChatMediaRescueJob` | 5 min | reencola los turnos de descarga perdidos |
| `WhatsAppWaitingNoticeJob` | 15 min | respaldo de «Chats esperando» |
| `WhatsAppFlowDeprecationJob` | 15 min | respaldo del retiro de Flows |
| `WhatsAppFlowSessionCleanupJob` | cada hora, a los :50 | borra ofertas de Flow vencidas |
| `WhatsAppTemplateSyncJob` | cada hora, a los :55 | sincroniza plantillas con Meta, una copia |
| `WhatsAppMessageRetentionJob` | diario, 03:45 | retención de chats y de la copia técnica |

Los disparos inmediatos son mensajes de Wolverine (`DrainWhatsAppInbound`, `CheckWhatsAppWaitingNotices`, `RunWhatsAppAssistantTurn`, `DownloadChatMedia`, `ResendLostFlowReply` y las señales de difusiones y retiros); los recurrentes corren una vez entre copias ([trabajos de fondo](../rules/trabajos-de-fondo.md)).

## Carpetas

| Carpeta | Responsabilidad |
|---|---|
| `src/ArquitecturaBaseMultitenant.Domain/WhatsApp` | entidades, estados, límites y errores del módulo |
| `src/ArquitecturaBaseMultitenant.Application/Modules/WhatsApp` | servicios, puertos propios, modelos, validación y textos |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp` | clientes de Meta, webhook, entrada, trabajos de fondo y persistencia |
| `src/ArquitecturaBaseMultitenant.Api/Modules/WhatsApp` | controllers, contratos, filtros y cuotas |
| `ArquitecturaBaseMutitenantFront/src/modules/whatsapp` | pantallas de WhatsApp |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/WhatsApp` | reglas puras |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/WhatsApp` | casos de uso |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/WhatsApp` | HTTP, entrada real y aislamiento |
| `tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/WhatsApp` | guardas del módulo |

## Lo verifica

- **Contrato y accesos:** `AccessDeclarationTests`, `ModuleControllersTests` y `LoginMethodsCapabilitiesTests` frenan una ruta sin acceso declarado, un controller del módulo fuera de lugar o un canal publicado sin estar disponible.
- **Webhook y entrada:** `WhatsAppWebhookTests` (firma, tamaño, commit, deduplicación y propietario original), `WhatsAppWebhookReaderTests` (campos que se leen y se ignoran) y `WhatsAppInboundProcessorTests` (cola, leases, orden y backoff en PostgreSQL real).
- **Texto y bot:** `WhatsAppSafeTextPolicyTests` frena un código guardado en claro; `WhatsAppBotTests`, una respuesta con token o una apropiación de historia ajena.
- **Números:** `WhatsAppChannelTests` y `WhatsAppNumbersTests` cubren estados, reconexión y dueña única de la cuenta.
- **Configuración y países:** `WhatsAppSettingsServiceTests` cubre plazos, países sin tarifa y el 409 de versión.
- **Difusiones e invitaciones:** `WhatsAppBroadcastTests`, `WhatsAppOptOutPolicyTests` y `WhatsAppPhoneImportQuotaGuardTests`.
- **Salida:** `WhatsAppCloudClientTests` y `WhatsAppOutboxTests` frenan un reply vencido o un reintento de lo que quedó sin confirmar.
- **Privacidad:** `WhatsAppPhoneLinkObserverTests`, `WhatsAppAccountLifecycleTests`, `WhatsAppRetentionTests`, `WhatsAppChatContentIsolationTests` (purga sin cruce entre organizaciones) y `WhatsAppChatContentTests` (contenido nunca consultado en SQL).
- **Avisos:** `WhatsAppWaitingEmailRendererTests` y `WhatsAppWaitingNoticeTests`.
- **Cuota de códigos:** `WhatsAppCodeQuotaTests`, `WhatsAppQuotaEnqueueTests` y `WhatsAppCodeQuotaPersistenceTests`.
- **Formularios y asistente:** `WhatsAppFlowBuilderTests`, `WhatsAppFlowPrefillTests`, `WhatsAppAuthoringButtonPolicyTests`, `FormDocumentRecordTests` y `ConversationActionCatalogTests`.
- **Ayuda:** `WhatsAppHelpArticleTests` frena una pantalla nueva sin su artículo.
