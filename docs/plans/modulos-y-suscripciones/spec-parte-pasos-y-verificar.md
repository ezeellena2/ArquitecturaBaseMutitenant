# Módulos y suscripciones · WhatsApp de vuelta y qué comprobar (spec, parte)

**Estado:** pendiente · parte de la [spec](spec.md). Las tareas están en el [plan](plan.md). Acá va lo que tiene que respetar la entrega 3, lo que hay que comprobar con Mercado Pago antes de la 4 y lo que se confirma al arrancar cada una.

## Entrega 3 · WhatsApp apagado y de vuelta

Son dos situaciones distintas:

| | Corte de emergencia · KAN-497 | Módulo apagado · KAN-825 |
|---|---|---|
| Quién lo hace | Quien opera el servidor, para todas las organizaciones, con `FeatureManagement:whatsapp=false` | Plataforma, o la fecha de la última vía |
| Qué ve la organización | «No disponible por ahora». Su derecho no cambia | «Apagado», y desde cuándo |
| Lo que llega mientras dura | Se guarda y espera | Se acusa y se descarta, como hoy (KAN-57) |
| Al volver | Sigue solo | Una persona revisa lo que había quedado de antes |

**Aprobado el 31/12/2026 · B13.** Durante el corte técnico o mantenimiento conservar la entrada del número habilitado sin gastar intentos. Al volver, procesar por orden de conversación y revalidar las reglas del canal y las 24 horas al despachar. Una respuesta como máximo aunque el webhook o la señal se repitan y compitan dos copias. Si ya no corresponde responder automáticamente, queda para atención humana. [Decisión 2 del inventario](../almacenamiento/10-almacenamiento-hibrido/inventario.md#decisiones-de-producto). No cambia el derecho al módulo ni se abre E10-H.

### KAN-825 · Reactivación de WhatsApp

[Decisión 323 aprobada](../formularios/hoja-de-ruta.md#decisiones-del-traspaso-22). Va después de comprobar el corte de emergencia (KAN-497) y no espera la etapa 10. B14 calcula cuándo terminó y cuándo volvió el último derecho. B15 clasifica lo que quedó y lo deja para una persona. F12 muestra el estado en `T22R-Reactivar`, la bandeja en `T22R-Pendientes` y, fuera de la ventana, `T22R-Plantilla`, según los [recorridos aprobados 323 y 321](../traspasos/22/spec.md#diseño-aprobado-del-traspaso-22). La revisión vive en la bandeja de WhatsApp, con sus permisos. «Administrar módulos» no alcanza para leer un mensaje.

| Momento | Conducta y control |
|---|---|
| Entrada ya aceptada sin procesar al apagarse | Identificar el intervalo de suspensión y los mensajes previos por organización y número. Detener el procesamiento automático aunque haya una reserva, un reintento o una señal vieja. No gastar intentos. Vale el [corte efectivo y sus recibos](spec-parte-datos-y-contrato.md#restablecer-whatsapp), también si venció solo |
| Mensaje o eco nuevo durante el apagado | Conservar KAN-57: acusar y descartar, sin entrar a revisión. Los estados de entrega de lo que ya había salido se siguen conciliando. Un duplicado no cambia el destino de la entrada original |
| Mensaje común anterior | Al reactivar, crear o recuperar la conversación si el contacto era nuevo, sin `RespondAsync`, `ScheduleAssistantAsync` ni otra salida automática. Clasificar texto, audio, imagen, documento, contacto, ubicación e interacción. Ordenar por conversación y separar de las ráfagas nuevas de la IA. Vencer con motivo según la vigencia aplicable. La ventana de 24 horas solo condiciona cómo responder. Respetar retención y acceso del equipo |
| Flow anterior · precisión aprobada el 16/12 | `WhatsAppInboundDrain` separa `IsFlowReply`. Al reactivar, procesar por `WhatsAppFlowReplyService` y el puerto de Formularios la respuesta aceptada con derecho vigente que siga siendo válida. Revalidar sesión, versión, autoría, alcance y permisos de captura. Registrar una sola vez, conservar aprobaciones y conciliar el recibo si ya existe. Sin acuse saliente retroactivo, sin bot y sin revisión como texto. Si es inválida o venció, registrar el motivo sin crear respuesta |
| Eco anterior y estado de entrega | Incorporar el eco al historial autorizado una vez, sin pendiente humano. Conciliar las entregas de salidas previas aunque el módulo esté apagado |
| Resolución | Descartar o responder a mano por las acciones autorizadas del chat. Volver a comprobar versión, operador, equipo, disponibilidad, baja, vigencia y ventana. Fuera de ventana, plantilla válida y confirmación. Registrar quién resolvió, cuándo, qué y por qué, sin texto privado en los logs. Una resolución por entrada, enlazada a la salida. Conciliar la entrega incierta antes de otro intento |

**Aceptación.** Dos réplicas, dos operadores y dos apagados. Simular una caída tras confirmar, el permiso quitado con el detalle abierto y un webhook duplicado. El vencido no admite respuesta, el vigente se resuelve una vez y el ajeno da 404. El número de Plataforma y el corte de emergencia se prueban aparte. Probar un contacto sin chat, una entrada vigente fuera de ventana, un eco, un Flow con caída antes y después de guardar, dos orígenes de derecho, una reserva anterior, una versión vieja y una señal tardía. Una respuesta válida, ninguna salida automática y ningún efecto duplicado. Ver [contrato y pruebas del canal](../traspasos/22/spec.md#contrato-).

**En los demás módulos.** Lo que estaba esperando no gasta intentos mientras dura el apagado. Al volver se revisa de nuevo a quién pertenece, su vigencia, su permiso y su finalidad, y sale una vez con su clave estable. Una entrega que el destino ya aceptó no se repite aunque se caiga la copia que la mandó. Una alerta vencida no revive (KAN-826).

## Qué comprobar con Mercado Pago

Es la tarea K2 del plan ([KAN-789](https://ezequielellena0003.atlassian.net/browse/KAN-789)) y habilita solo lo que demuestre. Acá Plataforma les cobra a las organizaciones por sus módulos. No es una organización cobrándoles a sus clientes.

### Qué modalidad

| Alternativa | Qué dice Mercado Pago | Qué hacemos |
| --- | --- | --- |
| **[Individual con checkout alojado](https://www.mercadopago.com.ar/developers/es/docs/subscriptions/integration-configuration/subscription-no-associated-plan/pending-payments)** | Se crea pendiente y sin tarjeta. Quien compra elige el medio en el enlace | **La elegida:** es el recorrido aprobado de la pantalla 02. Hay que demostrar el inicio individual, el regreso, el abandono y que se recupera la misma adhesión |
| [Individual con pago autorizado](https://www.mercadopago.com.ar/developers/es/docs/subscriptions/integration-configuration/subscription-no-associated-plan/authorized-payments) | Permite fijar el calendario, con el token de una tarjeta tomado con [CardForm](https://www.mercadopago.com.ar/developers/es/docs/subscriptions/additional-content/cardtoken) | Solo para cambiar la tarjeta (O07). Nunca campos de tarjeta propios |
| [Con plan asociado](https://www.mercadopago.com.ar/developers/es/docs/subscriptions/integration-configuration/subscription-associated-plan) | El plan fija el inicio y la recurrencia. Otra fecha no se toma | Descartada: dos organizaciones con distinta prueba restante necesitan fechas distintas |

### Qué tiene que quedar demostrado

| Prueba | Criterio de salida |
| --- | --- |
| A. Dos organizaciones con 2 y 10 días restantes, y una sin prueba | Fecha pedida y leída, primer cargo observado y renovación, con su zona y un mes corto. Sin período gratis de más, prorrateo ni cuota adelantada. Ver un calendario no demuestra el débito |
| B. Volver, cerrar la pestaña, autorizar tarde, dos pestañas y cotización vencida | Un solo vínculo utilizable, conciliado sin confiar en la vuelta. Si se puede autorizar después de vencida sin recuperar el control, esa variante no se habilita |
| C. Perder la respuesta tras crear, cambiar la tarjeta y cancelar | Se recupera el recurso correcto por identidad y cuenta. No se vuelve a pedir la tarjeta mientras hay dudas. Ninguna cuota duplicada |
| D. Rechazo, reintento, gracia y aumento | La gracia se abre una vez. Qué pago se recupera y por cuánto. El calendario de reintentos es del proveedor. Cotejar la cuota generada y la siguiente |
| E. Firma, cuenta, cambio de claves y orden de llegada | Aviso anterior al alta local, duplicado, inválido, de otro ambiente y recurso inaccesible. 401, 404 sin conexión, reintento ante un fallo y 200 solo después de guardar |
| F. Baja, pausa, volver a contratar, reversión y contracargo | Límite por período cubierto y causa. Una respuesta tardía del vínculo viejo no toca el nuevo. El doble pago queda como incidencia, sin devolución automática |

**Además hay que saber:**

- Si `PUT` cambia el monto de un `preapproval` vivo sin que el suscriptor lo acepte, y hasta qué momento antes del cobro.
- Si se puede cambiar la tarjeta de un `preapproval` vivo con `card_token_id`. Si no, se resuelve antes de habilitar la contratación, conservando la pantalla.
- Qué identifica un aviso, si un reintento lo repite, y si el SDK de .NET valida `x-signature`. Si no la valida, se comprueba el HMAC del manifiesto en tiempo constante y con un `ts` reciente.
- Dónde se configuran los avisos de Suscripciones, porque la documentación se contradice. Lo que no llegue lo levanta la conciliación.
- Qué correo pide como `payer_email`: va el de quien se suscribe, sin guardarlo. La política de privacidad tiene que nombrar a Mercado Pago, y eso se le avisa a Ezequiel.
- Los orígenes exactos de MercadoPago.js para la CSP (script, conexión y marco), con `IContentSecurityPolicySource` y sin comodines.

### Lo que ya se sabe del proveedor

- **`authorized` y `processed` no prueban un pago aprobado.** Hay que mirar el pago vinculado, y buscar solo pagos recurrentes puede saltearse el primero.
- **La cuota ya generada conserva su importe** durante sus reintentos. El cambio se pide antes del día de cobro y se verifica ([gestión](https://www.mercadopago.com.ar/developers/es/docs/subscriptions/subscription-management)). No se reactiva un contrato pausado para subirle el precio.
- **La baja es definitiva.** Volver a contratar es otro vínculo.
- **La [búsqueda de suscripciones](https://www.mercadopago.com.ar/developers/es/reference/online-payments/subscriptions/search-preapproval/get) es libre:** devuelve la referencia externa, sin prometer una sola coincidencia. Se prueba con cero, una y varias. Con dudas, queda en revisión y nunca se repite por descarte.
- **[Los avisos](https://www.mercadopago.com.ar/developers/es/docs/subscriptions/subscription-notifications) son de la aplicación que creó la suscripción.** Hay que anotarse a los de suscripción, cobro autorizado y pago, y comprobar el [identificador firmado](https://www.mercadopago.com.ar/developers/es/docs/subscriptions/additional-content/your-integrations/notifications/webhooks) de la consulta.

### Cómo se hace

- **Dos cuentas de prueba del mismo país,** con las credenciales que Mercado Pago llama «de producción» de la cuenta **vendedora de prueba** ([guía](https://www.mercadopago.com.ar/developers/es/docs/subscriptions/integration-test/payment-approval)). El prefijo de una clave no dice el ambiente. Nunca una cuenta comercial real.
- **Las cuentas las abre Ezequiel y las claves las carga Ezequiel** en la pantalla de conexión. Ninguna pasa por un agente ni queda en un informe. Hace falta una dirección pública de ensayo y su visto bueno para la corrida.
- **Validar una tarjeta puede cobrar un importe mínimo y devolverlo.** El texto de la pantalla 02 lo separa del primer cobro, y se confirma contra lo que se vea.
- **Lo que el entorno no simula, como el paso del tiempo, se anota:** programado no es observado. El proveedor simulado cubre las carreras de la aplicación, no lo que hace el de verdad.
- **Sin evidencia, esa variante queda bloqueada.** Si para que ande hay que cambiar una fecha prometida o volver a pedir la tarjeta, decide Ezequiel.

## Qué verificar al arrancar cada entrega

Lo de la entrega 1 está en la [spec](spec.md#qué-verificar-al-arrancar-).

| Entrega | Qué confirmar | Qué supone esta spec |
| --- | --- | --- |
| 2 | `ModuleLimitResolver` recibe la organización y hoy la descarta | Se suman la excepción y el valor del plan sin tocar los módulos. Si tiene caché, su generación avanza con el valor de la organización y con los precios |
| 2 | Quién más está tocando `PlatformSettings` | Un dueño por vez, con el panel de trabajos, Marca y Soporte |
| 3 | El trabajo 12 en `main`. K1 ya está | La entrada de WhatsApp ya no cambia por otro lado |
| 4 | `RateLimitMiddleware` deja pasar una ruta fuera de `/api` que no declara perfil | El webhook declara uno de los trece, por IP, con su límite en el borde y su prueba de 429. Uno nuevo lleva ADR |
| 4 | Si Plataforma ya puede facturarles a las organizaciones | Todavía no. Real queda apagado y cada primer cobro guarda «Factura pendiente». La hoja de ruta de ARCA tiene que sumar esa factura (KAN-802) |
| 5 | Que apagar un módulo no borra sus datos: `WhatsAppModuleOffKeepsDataTests`, `AssistantModuleOffKeepsDataTests` y `FormsModuleOffKeepsDataTests` | Se suman un exportador y un borrador por módulo, y la prueba que le falta a Integraciones |
| 5 | Dónde vive el archivo si la organización tiene su base | El vínculo es de `StoredFiles` y la exportación, operativa. La intención nace en la central |

## Lo que se prueba en todas

- **La última vía.** En una organización queda una cortesía y vence la suscripción. En otra vence la última. Se prueban el menú, la dirección directa, la API, el catálogo de la IA, los adjuntos, los avisos en vivo, la exportación autorizada y los consumidores. 404 si el módulo está apagado y 403 si está prendido y falta el permiso. Se repite con la misma cuenta en Personal y en otra organización.
- **Los roles.** Guardar, copiar o asignar un rol no pierde los permisos de un módulo apagado que la pantalla no muestra, ni los regala al volver a prenderlo, con sus implicaciones y su alcance de empresa. Lo cuidan `OrganizationDelegationPolicyTests`, `FeatureGateTests` y la prueba de `RoleEditorPage` ([traspaso 22](../traspasos/22/plan.md#módulos-y-permisos)).
- **El retiro.** Quitar el código de un módulo exige resolver antes sus contratos vivos y los datos que se puedan exportar.
