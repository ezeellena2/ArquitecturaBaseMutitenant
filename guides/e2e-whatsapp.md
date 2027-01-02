---
title: "Navegador real de WhatsApp en Testing"
sidebarTitle: "Probar WhatsApp sin Meta"
icon: "smartphone"
description: "Recorrer los chats en un navegador real, con mensajes de prueba."
---

Hay dos formas de manejar WhatsApp desde un navegador real sin Meta, las dos con la API en el entorno **Testing**, PostgreSQL real, OIDC y el outbox cifrado:

| Forma | Quién la levanta | Para qué |
|---|---|---|
| [La fixture independiente](#la-fixture-independiente) | `RealE2ESetup --whatsapp-browser` | El E2E del front contra un Kestrel propio, en `localtest.me:5176` |
| [El host del recorrido](#el-host-del-recorrido-en-aspire) | el AppHost con `MT_E2E_ISOLATED=1` | El recorrido de usuario y el E2E real, en `localtest.me:5174` |

Las dos verifican el encaje entre el front y el back. El envío real por Meta y su `delivered` no se prueban acá: van con un teléfono, en la verificación de la etapa.

## La fixture independiente

Con Docker y los dos checkouts, con `MT_E2E_ISOLATED=1` en el proceso:

```text
dotnet run --project tools/ArquitecturaBaseMultitenant.RealE2ESetup -- --whatsapp-browser <ruta-absoluta-del-runner-Front.mjs>
```

Reutiliza `ApiFactory` desde `TestFeatures/WhatsAppBrowser`, crea y migra su PostgreSQL de Testcontainers, levanta HTTPS en un puerto propio y corre Node con el front como carpeta de trabajo. No usa Aspire, user-secrets, conexiones de Development ni el callback de Meta; reemplaza los senders y no tiene despachador externo. Al terminar borra los certificados temporales, apaga su Kestrel y descarta el contenedor. Se corta a los 30 minutos.

Node recibe `API_HTTPS` y `services__api__https__0` con la dirección de la API, `VITE_AUTH_ISSUER=https://localtest.me:5176/`, `MT_E2E_ISOLATED=1` y las rutas temporales `E8_CERT` y `E8_KEY`. Vite sirve HTTPS en `localtest.me:5176`, con los callbacks `/auth/callback`, `/silent-renew.html` y el logout en `/`. El certificado es de prueba: el navegador puede usar `ignoreHTTPSErrors` solo en este entorno.

**Cuotas.** La fixture fija `DailyAuthCodeLimit=1000`, `ProtectedAuthCodeFraction=0.2`, `DailyNewAuthCodeIpLimit=1000`, espera entre reenvíos 0 y ventana de 100 pedidos, con margen para todos los escenarios de la corrida. La corrida entera comparte su registro de códigos: no se reinicia por escenario ni se cambia la IP para evadirlo. Este perfil prueba el encaje y la sesión, no los valores por defecto, que prueban `WhatsAppQuotaEnqueueTests` y `WhatsAppCodeQuotaTests`.

### El protocolo por stdin

Node escribe en su salida `CHECK <resultado sanitizado>` o `FIXTURE <JSON>`. El back pasa cada CHECK al log y contesta cada FIXTURE con una línea JSON por la entrada de Node, con una sola orden pendiente a la vez. El runner nunca imprime una respuesta, un cuerpo HTTP, un código, un teléfono, un ticket ni una URL con fragmento; stderr no se publica. No hay ninguna ruta HTTP de control de pruebas.

Cada orden lleva `kind`, `scenario` y `phone`. El escenario es ASCII alfanumérico con guion o guion bajo, de 1 a 80 caracteres y único en la corrida. Los destinos son sintéticos: `+54911345678XX`. `begin` va **antes** de la acción en la pantalla, para tomar el cursor UTC; un escenario no se reinicia ni cambia de destino, y un paso posterior del mismo teléfono abre otro escenario antes de pedir el código nuevo. Se espera la respuesta HTTP que confirma el commit antes de leer el outbox.

| kind | Qué hace y qué devuelve |
|---|---|
| `begin` | Ata el escenario, el destino y el cursor UTC. `{ "ok": true }` |
| `code` | El último código `codigo_ingreso` del outbox cifrado para ese destino y escenario. `{ "proof": "…" }` |
| `operatorCode` | El código por correo del operador `e8-operator@example.test`; pide el teléfono `+5491134567899`. Lo lee del párrafo del correo, sin despacharlo. `{ "proof": "…" }` |
| `methodEmailCode` | Recibe además `email` y el `methodId` del POST real de «Agregar correo». Solo para `backup-email-1440` y `backup-email-390`, con `e8-backup-1440@example.test` y `e8-backup-390@example.test`. `{ "proof": "…" }`, sin despachar |
| `recoveryNotice` | Recibe además el `recoveryId` que vio la pantalla de Plataforma. Exige un pedido Pending creado después del cursor cuyo teléfono **nuevo** coincide. Llama al `IAccountRecoveryNoticeService.NotifyAccountsAsync` real y devuelve solo la marca, la cantidad de avisos y la versión antes y después. No decide el pedido |
| `inbound` | Un POST real firmado al webhook, con el texto «Hola» y un id estable por escenario (repetirlo prueba la deduplicación). `{ "status": 200 }` después de guardar |
| `bot` | Procesa la cola durable y devuelve el último enlace del bot al destino, leído del outbox cifrado. `{ "proof": "…" }` |
| `events` | Los mensajes guardados del contacto después del cursor, sin cuerpos. `{ "events": [ … ] }` |
| `expireTicket` | Recibe además `ticket`. Vence solo ese ticket, emitido después del cursor para el dueño del teléfono y sin usar; no cambia el reloj, las cookies ni otros tickets. `{ "ok": true }` |
| `orgNumber` y los `org*` | Un número de organización conectado sin Meta (`orgNumber`, con `tenantId`), lo que la persona escribe o manda a ese número (`orgInbound`, `orgInboundPhoto`, `orgInboundAudio`, `orgInboundReceipt`, `orgInboundUnknownDocument`, `orgFormReply`, `orgLostFormReply`), el turno del bot con el worker real (`orgProcess`), el despacho de los envíos pendientes del chat (`orgDeliver`) y lo que salió de la conversación, sin textos (`orgOutbound`). La lista cerrada está en `WhatsAppBrowserRequest.IsValid` |

Ejemplo sin secreto: `FIXTURE {"kind":"begin","scenario":"signup-1440","phone":"+5491134567880"}`. Después del alta en la pantalla y su commit, `code` con el mismo escenario. Para el bot: `begin` → `inbound` → `events` → `bot`, y se abre en el navegador la URL que devuelve.

**Recuperaciones.** El pedido se genera y verifica en la pantalla, el operador entra y aprueba o rechaza en la pantalla: la fixture no resuelve la recuperación. `begin` va antes del pedido y se ata al teléfono nuevo. Con el diálogo Pending abierto y su versión leída, `recoveryNotice` usa el id de ese GET: el aviso sale por RabbitMQ (`identity.notify-account-recovery`), y la orden confirma que la marca y el outbox quedaron asentados sin cambiar `xmin`. La primera llamada da la marca y avisos > 0; la repetida, la marca y cero avisos. La versión del pedido sigue sirviendo para aprobar o rechazar. El servicio procesa una tanda de hasta 50 pedidos de toda la base aislada, no solo los del escenario.

**Correo de respaldo.** `begin` va antes de «Agregar correo». El escenario toma el dueño verificado principal del teléfono y sus métodos, y rechaza un método viejo, ajeno o ya verificado, o un teléfono que cambió de dueño. `methodEmailCode` pide el método de correo pendiente exacto, el código de verificación de ese dueño y un outbox posterior al cursor. Esta lectura no usa `PickupCodeReader`, porque ese helper despacha el outbox.

El operador tiene permisos de Plataforma y teléfono verificado, sin perfil Personal: entra por correo con `operatorCode` y por WhatsApp con `code`. Una fixture compilada no es un E2E aprobado: el resultado lo da el runner del front.

## El host del recorrido en Aspire

Con `MT_E2E_ISOLATED=1`, el AppHost corre `RealE2ESetup --recorrido-host` como el recurso `api`: la API real en **Testing**, que además prepara los datos del recorrido (`E7Preparation`) con sus propios servicios. Usa el PostgreSQL efímero de Aspire con las tres conexiones bootstrap, owner y runtime; `ApiFactory.ForIsolatedDatabase` no crea ni borra un contenedor. Sin la variable, el AppHost levanta la API en Development, como siempre. El front sigue en `https://localtest.me:5174/`, con el issuer y los callbacks en ese origen y el correo en archivos `.eml`.

- **Configuración.** Las claves de PostgreSQL son aleatorias y propias de la corrida. El host carga solo `appsettings.json` y su configuración sintética: ni JSON de Development, ni user-secrets, ni variables de proveedores. Comparte el anillo de Data Protection guardado en su base, para emitir y validar una cookie vieja real. El operador es `e2e-operator@example.test`, y sus códigos se leen de los `.eml`.
- **Google.** Usa un ClientId y un ClientSecret sintéticos. El registro de Persona o Empresa arma el desafío real (antiforgery, state y callback `https://localtest.me:5174/signin-google`) y abre `accounts.google.com`: prueba la navegación, no el ingreso con Google, que se comprueba a mano.
- **Lo que no corre solo.** `ApiFactory` apaga `Messaging:Outbox:DrainInBackground` y Testing no levanta el servidor de Hangfire. Una bomba controlada reclama solo el canal de correo y lo entrega con el sender real `PickupDirectory`; nunca reclama WhatsApp, y el sender de WhatsApp falla si se lo llama. No hay recibos de Meta.
- **El puente por archivos.** El runner usa `env.command('whatsapp', request)` sobre `mt-e2e-*.whatsapp.json`, al lado del archivo `.ready`. El host publica la misma respuesta de `WhatsAppBrowserControl` en `.whatsapp.json.done`, con un `.tmp` y un rename atómico. La orden no pasa de **2048 bytes**, hay una sola pendiente y las rutas son absolutas dentro de la carpeta temporal del runner (`mt-e2e-*`, `arquitecturabase-recorrido-*` o `arquitecturabase-e2e-*`). Rechaza enlaces del sistema de archivos y cualquier orden fuera de Testing aislado. Quien llama borra la orden y la respuesta al usarlas; códigos, tickets, cookies y enlaces quedan solo en ese canal privado. El host no incorpora `TestControllerApplicationPart` ni sus rutas `test/*`.
- **Escenarios y cuotas.** `begin`, `code`, `inbound`, `bot`, `events` y `recoveryNotice` aceptan escenarios `walkthrough-*` con el mismo formato. El correo de respaldo usa los `.eml` y no necesita `methodEmailCode`. El perfil conserva los topes de códigos de WhatsApp de la fixture, una ventana de 100 pedidos y todas las cuotas de `RateLimitProfile` con el tope máximo (`TestRateLimits`), solo en Testing. La espera entre reenvíos es la real, **60 segundos**: el recorrido pide el código por correo de Empresa, prueba un intento erróneo (400 `Auth.LoginCode.Invalid`, `attemptsLeft: 4`) y vuelve a pedirlo enseguida, que da 429 `Auth.LoginCode.ResendTooSoon` con `retryAfter` y `Retry-After`. Los reenvíos de WhatsApp de este host esperan ese plazo; la fixture independiente sigue con 0.
- **Quitar un módulo en una copia.** `E7Preparation` y `TestFeatures/Recorrido` tienen el núcleo de la preparación, el correo y la configuración. `RecorridoWhatsAppModule`, `WhatsAppFileBridge` y su llamada en `RecorridoHost` son lo de WhatsApp que se retira. La referencia de la herramienta a la integración no se quita a ciegas: también sostiene el host del núcleo.

## Probar un rechazo aislado del asistente

Ejecutá estas pruebas desde el back con la base de pruebas aislada. Usan datos ficticios, sin abrir WhatsApp, enviar mensajes ni consumir crédito.

```sh
dotnet test --project tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/ArquitecturaBaseMultitenant.Api.IntegrationTests.csproj -- --filter-method "*.WhatsAppChannelEvaluationTests.Batch_*" --filter-method "*.WhatsAppChannelEvaluationTests.Adapter_*"
```

Las pruebas `Batch_*` simulan al agente. Las `Adapter_*` usan el agente real y simulan la respuesta del proveedor. Cada turno de texto toma la identidad del mensaje que lo inició y el vencimiento de la ráfaga en UTC. La hora local corresponde al mismo instante en la zona de la organización.

| Qué sucede en el segundo caso | Resultado esperado |
|---|---|
| El proveedor mezcla una oferta de formulario con una respuesta | El agente devuelve `NoAction`. El evaluador registra `SecondInconclusive` sin puntaje y califica el tercer caso. Hay tres llamadas simuladas. |
| El proveedor no está disponible | El agente devuelve `ProviderFailed`. La tanda se detiene en la segunda llamada. |
| Falta el vencimiento o el identificador del turno difiere del mensaje | La oferta mixta no se puede atribuir a esa ráfaga. Se detiene la tanda. |

El evaluador informa los casos inconclusos al final. Una respuesta incorrecta en el tercer caso debe fallar por su propia evidencia. Una cancelación o un presupuesto agotado detienen la tanda. La salida del rechazo incluye solo el nombre de prueba y el estado.

## Probar el menú de WhatsApp en la PC

Usá copias hermanas del back y el front que incluyan el lector, el proveedor simulado del recorrido y el guion `menu-whatsapp`. Instalá las dependencias del front y comprobá que los puertos del recorrido estén libres. Si están ocupados, esperá el turno sin interrumpir la aplicación en uso.

1. Desde el back principal, pedí un turno con `node scripts/arneses/carril.mjs fila --dir "<copia del front>" "node scripts/recorrido-usuario.mjs --etapa=menu-whatsapp --width=1440"`. Para teléfono usá `--width=390`. Con el back ya compilado en esa misma versión podés añadir `--no-build` al recorrido.
2. Abrí `docs/design/capturas/recorrido/<fecha>-menu-whatsapp/index.html` de la copia del front. Revisá el saludo, la opción Horarios, la consulta doble con un dato faltante, la opción retirada y el pedido de una persona, el tope mensual y la falla simulada. La captura muestra la bandeja. El control de entrega comprueba los textos y las opciones que recibió el destinatario ficticio.
3. Verificá los seis pasos y el cierre del entorno en el índice. La organización, la base, los mensajes y el consumo del ejercicio son de prueba. No hacen falta credenciales de Meta ni de un modelo.

Los guiones `menu-whatsapp` y `fotos-whatsapp` piden `MT_E2E_MENU_WHATSAPP=1` al AppHost aislado. `RecorridoHost` usa la API en Testing con el Asistente del producto, proveedor de IA simulado y transporte ficticio. El guion `menu-whatsapp` comprueba el emisor de Menú y exige Fotos apagado. `orgDeliver` revalida la salida del Asistente antes de simular el envío. El escenario puede contestar los botones y filas que recibió, sin revelar el token de un formulario.

Para la vuelta atrás, el host predeterminado conserva el lector y deja de ofrecer opciones nuevas. `WhatsAppResponseMenuTests.The_reader_accepts_pending_choices_without_emitting_new_menus` verifica una selección pendiente en otra copia y la retirada de una opción. El recorrido no cambia la configuración de la aplicación en uso.

## Probar Fotos sin formulario en la PC

Usá las mismas copias y el turno del apartado anterior. Ejecutá `node scripts/recorrido-usuario.mjs --etapa=fotos-whatsapp --width=1440` en la copia del front y repetí con `--width=390`. Guardá el índice de cada ancho antes de iniciar el siguiente en la misma fecha.

El host de Testing comprueba el transporte simulado y habilita la lista de adjuntos solo para la organización ficticia del recorrido de Fotos. El Asistente también usa un proveedor simulado. La prueba no requiere un celular ni credenciales externas.

Revisá los cuatro pasos en `docs/design/capturas/recorrido/<fecha>-fotos-whatsapp/index.html`. La foto y el PDF quedan en sus chats, sin documentos de Formularios. Elegir Horarios entrega una respuesta, incluso si se repite la elección. Al retirar la última opción, el chat explica cómo pedir ayuda y conserva la atención automática.

El permiso de prueba vive en memoria hasta apagar el entorno. La composición habitual sigue leyendo elecciones pendientes con la emisión apagada.

## Desde el celular

Para abrir la app de desarrollo en un teléfono real (la cámara, la ubicación, los recuadros de los ítems), sin exponer nada en internet:
1. Conectar un Android por USB, con la depuración USB prendida.
2. En la PC, abrir `chrome://inspect` › **Port forwarding** y reenviar el puerto `5174` a `localhost:5174`.
3. En el Chrome del teléfono, abrir `https://localtest.me:5174` (o `https://<slug>.localtest.me:5174` para el sitio de una organización): resuelve a 127.0.0.1 también ahí, y el proxy de Vite pasa el `Host` tal cual.
4. El certificado de desarrollo no cubre `localtest.me`: Chrome avisa una vez por host, y se sigue con «Configuración avanzada».

Si el DNS del teléfono filtra las direcciones privadas, probar con los datos móviles o sin el DNS privado de Android. Con un iPhone no hay reenvío de puertos desde Windows.

## Lo verifica

- `WhatsAppBrowserFixtureTests`, `WhatsAppBrowserControlTests` y `WhatsAppBrowserPrivateCommandsTests`: las guardas del protocolo, el aislamiento entre escenarios y el rechazo fuera de Testing.
- `WhatsAppFileBridgeTests`: las guardas del puente por archivos, su formato, su límite y la concurrencia.
- `RecorridoUnifiedHostTests`, con PostgreSQL real y la conexión externa a la misma base: alta y verificación, correo en archivos, webhook firmado y deduplicación, bot durable, cookie vieja, rutas de prueba ausentes, el aviso de recuperación con su versión, su repetición y la aprobación, y la cadena del correo de Empresa (intento erróneo y reenvío rechazado con la espera de 60 s, sin otro correo encolado).

Son pruebas focales: el recorrido de usuario y el E2E real del front siguen siendo la comprobación final.
