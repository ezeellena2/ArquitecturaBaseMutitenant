# Módulos y suscripciones: datos y contrato de las entregas 2 a 5 (spec, parte)

**Estado:** pendiente · parte de la [spec](spec.md). El contrato y los datos de la entrega 1 están allá y no se repiten. Los identificadores O, P y T son los de siempre.

## Qué suma cada entrega

**El cobro es del núcleo,** no un módulo que se pueda quitar. Va en `Billing`, en Domain y Application, y el proveedor en `Infrastructure/Payments/MercadoPago`. Ningún módulo pregunta por precios ni suscripciones.

### Entrega 2 · Prueba, precios y topes

- **Probar gratis:** una confirmación, sin tarjeta, una sola vez por organización y módulo aunque cambien las personas. El acceso empieza en el acto. En la zona de la organización, el primer día completo es el del alta si ocurre a las 00:00 y el siguiente en otro horario. Se muestra el último día incluido antes de aceptar. El fin exclusivo es el comienzo del día siguiente. Con 14 días, el alta del 1/1 a las 18:00 cubre hasta el 15/1 incluido. A las 00:00 cubre hasta el 14/1 incluido. La confirmación, la ficha y los avisos conservan ese día y su zona aunque cambie la configuración. Si termina sin suscripción, llega el aviso, y el módulo sigue solo si lo sostiene otra vía. Una cortesía de Plataforma no la gasta (D1).
- **Precio publicado:** en pesos, por mes. Nunca se edita. Uno nuevo pide monto, desde qué día rige (como pronto, los días de aviso), los topes que incluye y el motivo. La organización ve el que rige y el que viene. No se retira uno ya publicado. La fecha civil empieza a las 00:00 de Buenos Aires (`America/Argentina/Buenos_Aires`) en un único instante para todas las organizaciones. Mostrar la zona. El preaviso vence al comenzar la fecha de vigencia menos los días de aviso en esa zona. El límite exacto se admite. Una publicación posterior exige otra fecha. Se conserva la cobertura pagada y [el preaviso por contrato](spec-parte-invariantes.md#cobros-y-contrato-con-el-proveedor).
- **Topes incluidos:** el valor del plan, solo sobre los límites que declara el módulo y entre su mínimo y el máximo de Plataforma. Una excepción por organización lleva motivo y puede vencer.

### Entrega 4 · Suscribirse

- **Suscribirme.** Se revisan el precio por mes, la prueba que queda, los topes, el primer cobro (hoy o al terminar la prueba) y el aumento anunciado, si hay. La casilla «Autorizo los cobros mensuales indicados hasta que dé de baja el módulo. La baja rige al final del período pagado, sin reembolso» empieza vacía y habilita «Continuar con Mercado Pago». Si algo cambia, se vacía y se vuelve a aceptar. En el alta no se pide la tarjeta.
- **Al volver,** mientras no haya confirmación dice «Estamos confirmando tu suscripción» y muestra el derecho que rige de verdad. Reabrir la página recupera el estado sin repetir el alta. Un rechazo confirmado muestra un motivo de una lista cerrada.
- **Cambiar la tarjeta:** con la suscripción viva. Es lo primero que se ofrece ante un cobro rechazado.
- **Dar de baja:** dice hasta cuándo funciona y que no hay reembolso. Se le pide a Mercado Pago en el momento y se conservan lo pagado y toda prueba aparte. **No se deshace:** al terminar el período se puede volver a suscribir.
- **Sin conexión con Mercado Pago,** «Suscribirme» no aparece y el webhook responde 404. En producción aparece solo en modo Real. En los demás ambientes, también en Prueba.
- **Cada primer cobro de un período** queda con «Factura pendiente» en su ambiente, hasta que la emita la etapa de ARCA que hace comprobantes. **Un cobro repetido** se marca y se devuelve a mano en Mercado Pago.
- **La organización no ve su historial de cobros:** Mercado Pago le manda el comprobante de cada uno.

### Entrega 5 · Exportar y borrar

- **Exportar:** con el módulo apagado y los datos guardados. Se arma en segundo plano, avisa al terminar y lo baja desde la pantalla solo quien lo pidió, con el permiso vigente (D6). Hay **una exportación por módulo:** la nueva reemplaza a la anterior y se va con los datos.
- **Cuánto se guardan** es la decisión de KAN-573. Los plazos de abajo son los aprobados el 16/12 y rigen cuando se confirme.

### De dónde se copia

| Pieza | Copia de |
| --- | --- |
| Un precio que no se edita | `Domain/Legal/LegalDocument.cs` y `PlatformLegalService.cs` |
| Claves cifradas en pantalla | `AssistantPlatformSettings.cs`, `AssistantSettingsService.cs` e `IAssistantKeyProtector.cs` |
| Aviso firmado y su bandeja | `WhatsAppWebhookController.cs`, `WhatsAppMessage.cs` y `WhatsAppInboundDrainService.cs` |
| Orígenes del proveedor en la CSP, y su SDK | `MetaContentSecurityPolicySource.cs` y, en el front, `embeddedSignup.ts` |
| «Para resolver» | `OrganizationDomainPendingItems.cs` |
| Qué exportar y borrado por lotes | `AssistantExportService.cs` y `AccountDeletionProcessor.cs`. Armar el archivo en segundo plano es una pieza nueva: hoy ninguna exportación lo hace |

## Contrato ✓

Valen las reglas de la entrega 1: rutas del núcleo sin `[FeatureGate]`, la organización sale del claim, un recurso ajeno da 404 y qué se puede hacer lo dice el servidor en `can`.

### La organización

Van en `OrganizationModulesController.cs`, bajo `/api/organization/modules`, con `[Access(Business)]` y `modules.manage`. Para O02, O05 y O06 hace falta oferta vigente. O07 a O11 siguen andando sobre lo propio aunque se haya dejado de ofrecer (D2).

| Entrega | Ruta | Pide | Devuelve |
| --- | --- | --- | --- |
| 2 | O05 `POST /{key}/trial` `[Idempotent]` | `{days, timeZoneId, endsOn}` revisados | 201 `selfTrial`, con `Location` a O01 y su `key` |
| 4 | O02 `GET /{key}/checkout` | Sin parámetros para cotizar. Con `subscriptionId` para recuperar la continuación de O06 | 200 cotización `{quoteId, priceId, price, firstChargeOn, zone, validUntilUtc, consentRevision, includedLimits[], trialEndsOn?, announcedPrice?, effectiveOn?, noticeDays?, firstAdjustedChargeOn?, coverage, mode}` o continuación `{state, checkoutUrl?}` |
| 4 | O06 `POST /{key}/subscription` `[Idempotent]` | `{quoteId, priceId, consent, consentRevision}` | 201 `{id, state}` con identificador local y `Location` a O01. Admite `Pending`. Sin enlace ni token en el replay |
| 4 | O07 `PUT /{key}/subscription/card` | `{version, cardToken}` | 200 `VersionResponse` |
| 4 | O08 `POST /{key}/subscription/cancel` `[Idempotent]` | `{version}` | 200 `VersionResponse` |
| 5 | O09 `POST /{key}/exports` `[Idempotent]`. O09 a O11 piden además el permiso de lectura de los datos de ese módulo | `{}` | 202 `{id}`, con el enlace a O10 |
| 5 | O10 `GET /exports/{id}` | — | 200 `{id, key, state, readyAtUtc?, sizeBytes?, canDownload, version}` |
| 5 | O11 `GET /exports/{id}/file` | — | 200 `.zip`, adjunto, `no-store` y `nosniff` |

**Lo que se suma a `OrganizationModuleResponse`,** siempre opcional:

- **Entrega 2:** `price?` y `nextPrice?` (`Money`, y el segundo con `startsOn`), `trial?` `{allowed, days, used, endsAtUtc?}` y `limits[]` `{key, name, value, unit}` con el valor que rige. `sources[]` admite `Trial`. `can` suma `trial`.
- **Entrega 4:** `subscription?` `{id, state, nextChargeOn?, endsOn?, graceUntilUtc?, cardLast4?, cardPublicKey?, version}`. `state` suma `Subscribed`, `Grace`, `Ending`, `Pending` y `UnderReview`. `sources[]` admite `Subscription`. `can` suma `subscribe`, `changeCard` y `cancel`.
- **Entrega 5:** `data?` `{offSinceUtc, cycleId, retentionState, purgeOn?, purgeBlocked, export?: {id, state, canDownload}}`. `state` suma `Suspended` y `Purging`. `can` suma `export`. El archivo de otra persona no muestra su identificador.

**Vista previa de O05.** O01 suma `trialOffer? {today, days, timeZoneId, endsOn}` y `selfTrial? {id, startedAtUtc, days, timeZoneId, endsOn, endsAtUtc}`. La oferta exige permiso de gestión y disponibilidad. `today` es la fecha civil de la organización al consultar y solo se usa para mostrar el inicio. Al confirmar, el servidor relee las reglas y la hora bajo bloqueo. Si cambió la promesa, devuelve 409 `General.ConcurrencyConflict` sin gastar la prueba. Volver a leer y revisar antes de aceptar. El cliente nunca decide la duración ni calcula el vencimiento.

**Precio del catálogo.** O01 y P02 suman `currentPrice?` y `nextPrice?` con `{id, amount, startsOn, startsAtUtc, timeZoneId, noticeDays, noticeDueAtUtc, limits}`. El importe es `Money` y cada tope se lee como `{key, name, unit, value}` con cantidad o `Money`. P02 aporta `earliestStartsOn`, `timeZoneId` y `noticeDays` para publicar. El conteo de organizaciones suscriptas espera los contratos de la entrega 4. P04 vuelve a validar la fecha con el reloj del servidor. El catálogo no indica la primera cuota alcanzada.

**Alta alojada, condicionada a KAN-789.** Los importes son `Money`, las fechas de cuota son civiles en `zone` y el vencimiento es UTC. `coverage` describe la cobertura vigente según O01. Sin aumento se omiten los campos del cambio. Con aumento se sella importe, fecha publicada y días de aviso, y la primera cuota afectada solo si está determinada. O06 exige `consent=true`, la revisión exacta y una cotización vigente del actor, la organización y el módulo. Rechaza `cardToken`. Un cambio de precio o de revisión deja la casilla vacía al recotizar.

**Continuación de O02.** Pedir por `subscriptionId` excluye cotizar. Tras O06, el destino se obtiene en una lectura privada y sin caché. Se revalidan sesión, permiso, actor, organización, módulo, oferta, vigencia, cuenta del proveedor y ambiente. Una referencia ajena devuelve 404. Solo se devuelve una URL HTTPS de origen exacto permitido para esa cuenta y ambiente, si la misma intención todavía admite continuar y la URL se puede recuperar con seguridad. Nunca se acepta un destino del cliente. El enlace no se guarda en idempotencia, base, logs, trazas, cola ni en el navegador. Si falta certeza, se omite la URL y se concilia con O01. La consulta no crea adhesiones. K2 tiene que demostrar que el destino se recupera por identidad antes de habilitar este contrato.

**Regreso.** La ruta de vuelta es de la aplicación e ignora el resultado que sugiere la URL. Se consulta O01 al volver o recargar, sin sondeo continuo. Confirma la consulta autenticada al proveedor y el aviso verificado. Abandono, salida sin confirmar y enlace vencido no equivalen a una cancelación remota. La intención se cierra solo con evidencia, y una confirmación tardía se trata antes de permitir otra alta.

**Cambio de tarjeta.** Solo O07 usa `cardToken`. El token y su contrato sobrescriben `ToString()`: nunca se loguea, guarda ni audita. O01 entrega `cardPublicKey` solo con `can.changeCard` y contrato vivo, incluso sin oferta. Es la clave pública del proveedor para ese contrato y no sale por la IA ni por MCP.

### Plataforma

Todas llevan `[Access(Platform)]`. Los cambios piden motivo y dejan su `SecurityEvent`.

| Entrega | Ruta | Permiso | Pide | Devuelve |
| --- | --- | --- | --- | --- |
| 2 | P02 `GET /api/platform/modules/{key}` | `platform.modules.read` | página, tamaño y orden de los precios | 200, con precios paginados |
| 2 | P04 `POST /api/platform/modules/{key}/prices` `[Idempotent]` | `platform.modules.manage` | `{amount, startsOn, limits[{key, value}], reason}` | 201 `{id}`, con `Location` a P02 y `?priceId=` |
| 2 | P13 `GET /api/platform/tenants/{id}/limits` | `platform.tenants.read` | — | 200 `[{key, module, platformMax, planValue?, override?, effective, source, version}]` |
| 2 | P14 `PUT /api/platform/tenants/{id}/limits/{key}` | `platform.tenants.manage` | `{value, expiresOn?, version, reason}` | 200 `VersionResponse` |
| 2 | P15 `DELETE /api/platform/tenants/{id}/limits/{key}` | `platform.tenants.manage` | `{version, reason}` | 204 |
| 2, 4 y 5 | P16 y P17 `GET` y `PUT /api/platform/settings` (cambian) | `platform.settings.read` y `.manage` | los plazos de esa entrega | como hoy |
| 4 | P09 `GET /api/platform/modules/subscriptions/paged` y P10 `/filter-counts` | `platform.modules.read` | estado, módulo y organización | una página, y sus conteos |
| 4 | P11 `GET /api/platform/modules/subscriptions/{id}` | `platform.modules.read` | página de los cobros | 200, con cobros paginados, conciliación e incidencia por cuota |
| 4 | P18 `GET /api/platform/payments/mercadopago` | `platform.settings.manage` | — | `{publicKey?, accessTokenLast4?, webhookSecretLast4?, mode, webhookUrl, liveAvailable, version}` |
| 4 | P19 `PUT /api/platform/payments/mercadopago` | `platform.settings.manage` | `{publicKey, accessToken{action, value?}, webhookSecret{action, value?}, mode, version, reason}` | 200 `VersionResponse` |

- **Las claves** usan `action` (`keep`, `replace` o `clear`), como las del Asistente. `replace` valida el token con Mercado Pago antes de abrir la transacción.
- **Los conteos** salen con los mismos filtros y la misma visibilidad que la lista.
- **P13** trae versión cero sin excepción.
- **P12** suma en la 2 la vía de la prueba gratis, y en la 4 el estado de cada vía, con el fin de la gracia y de la suspensión. Ninguna de las dos se edita desde la ficha.
- **P11** incluye causa, período, resultado, estado fiscal y referencia para revisar a mano, sin datos de tarjeta completos.

### Los plazos

Se guardan en la configuración de Plataforma con motivo, versión y 409, y se leen de la base en cada uso. Un cambio rige para lo que empieza después: lo prometido a una organización se cumple. Cada uno entra con la entrega que lo usa.

| Valor | De entrada | Mínimo | Máximo | Entrega |
| --- | --- | --- | --- | --- |
| Días de prueba gratis | 14 | 1 | 90 | 2 |
| Días de aviso de un precio nuevo | 30 | 1 | 90 | 2 |
| Días de gracia después de un cobro rechazado | 10 | 1 | 30 | 4 |
| Días que se guardan los datos de un módulo apagado | 90 | 30 | 365 | 5, y la revisa KAN-573 |
| Días de aviso antes de borrar esos datos | 7 | 1 | 30 | 5 |

### El webhook

T01 `POST /webhooks/mercadopago` va en `Api/Controllers/Billing/MercadoPagoWebhookController.cs`, con `[AllowAnonymous]`, `[RequestSizeLimit]` y su controller en la lista de `AccessDeclarationTests`.

- **Recibe** el cuerpo de Mercado Pago (`id`, `type`, `action`, `data.id`), el identificador firmado de la consulta y los encabezados `x-signature` y `x-request-id`.
- **Responde** 200 sin cuerpo después de guardar en la bandeja, también si el aviso ya estaba. 401 con la firma inválida. 404 sin conexión configurada. Si no pudo guardar, no contesta éxito.
- **Nunca llama a Mercado Pago** en el pedido. Lo hace un consumidor después.

### Errores

Los textos van en `Billing.resx` y `.en.resx`, que nacen con la entrega 4. Los de la entrega 2 van junto a los de la 1.

| Código | Tipo | Cuándo |
| --- | --- | --- |
| `Features.Trial.NotAllowed` | 409 | el módulo no se puede probar, o ya está prendido |
| `Features.Trial.AlreadyUsed` | 409 | esa organización ya lo probó |
| `Features.Price.Invalid` | 400 | monto, topes o fecha fuera de rango |
| `Features.Price.Duplicate` | 409 | ya hay un precio de ese módulo desde ese día |
| `Features.LimitOverride.UnknownLimit` | 404 | ningún módulo declara esa clave |
| `Features.LimitOverride.OutOfRange` | 400 | bajo el mínimo o sobre el máximo de Plataforma |
| `Billing.Price.NoticeInsufficient` | 409 | con suscripciones vivas, la fecha no deja el aviso completo |
| `Billing.Subscription.NotAllowed` | 409 | el módulo no admite suscripción |
| `Billing.Subscription.AlreadyExists` | 409 | ya hay una suscripción viva de ese módulo |
| `Billing.Subscription.Unavailable` | 409 | no hay conexión, o el modo no permite cobrar en ese ambiente |
| `Billing.Subscription.PriceChanged` | 409 | `priceId` ya no es el vigente. Lleva el nuevo |
| `Billing.Subscription.QuoteExpired` | 409 | venció la cotización |
| `Billing.Subscription.Reconciling` | 409 | hay una operación sin confirmar |
| `Billing.Subscription.CardRejected` | 400 | O07 informa el rechazo en `card` con un motivo de lista cerrada. O06 lo presenta en el estado de la contratación |
| `Billing.Subscription.ProviderUnavailable` | 503 | Mercado Pago no respondió antes de crear nada |
| `Billing.Subscription.NotActive` | 409 | cambiar la tarjeta o dar de baja una que no está viva o ya tiene la baja pedida |
| `Billing.Subscription.NotFound` | 404 | no existe o es de otra organización |
| `Billing.Connection.KeyRejected` | 400 | Mercado Pago no aceptó el token |
| `Billing.Connection.LiveRequiresInvoicing` | 409 | el modo «Real» sin facturación de ARCA |
| `Billing.Connection.PendingOperations` | 409 | quitar la conexión con cobros, bajas o avisos sin conciliar |
| `Billing.Webhook.InvalidSignature` | 401 | la firma no es válida o el `ts` es viejo |
| `Billing.Export.ModuleOn` | 409 | exportar con el módulo prendido |
| `Billing.Export.DataPurged` | 409 | los datos ya se borraron |
| `Billing.Export.InProgress` | 409 | ya hay una exportación de ese módulo en curso |
| `Billing.Export.NotFound` | 404 | no existe, es ajena, se reemplazó o se perdió el permiso |
| `Billing.Retention.Purging` | 409 | se está borrando y todavía no se puede volver a dar de alta |

**La suscripción:** el front crea la clave de idempotencia al abrir la página. Con 409 en curso o duda de red conserva la intención, consulta O01 y concilia. Otro cuerpo con la misma clave da 422. Solo tras un fallo definitivo vuelve a cotizar y a pedir aceptación y clave nuevas.

### Restablecer WhatsApp

[Decisión 323 · KAN-825](spec-parte-pasos-y-verificar.md#kan-825--reactivación-de-whatsapp). Es de la entrega 3.

- **Qué identifica un apagado:** organización, módulo y el instante en que terminó el último derecho. Cambiar de vía sin perder el último no inicia otro. Si venció por reloj, el instante sale de la vigencia, aunque el trabajo corra tarde. Con permisos superpuestos vale el fin más tardío.
- **Qué se comunica:** al prender, el escritor del derecho manda ese instante en su mensaje. Una señal tardía o repetida no levanta otro apagado. El mensaje no lleva contenido privado.
- **Qué decide WhatsApp:** cada entrada anterior se identifica por su aceptación guardada, nunca por la hora del teléfono ni por cuándo llegó la señal. Cuentan también las que nadie tomó todavía. La [API de revisión](../traspasos/22/spec.md#contrato-) usa los permisos de la bandeja. Las rutas de módulos no muestran conversaciones.
- **Dónde vive:** la entrada, en la central (`identity.WhatsAppMessages`). La decisión y su resultado, en la operativa. Se une por organización, número, entrada y operación, sin consulta que las junte. Se recupera leyendo el recibo antes de reintentar, y una captura no se repite al cambiar de apagado ni de base.

## Datos ✓

Las tablas comerciales son centrales, en `platform`. La exportación y el avance del borrado son operativas y privadas, con RLS forzada. El [anexo](spec-parte-invariantes.md) completa columnas e índices del cobro.

- **Cada tabla** entra al inventario, a `DataClassificationTests` y a la retención, con su motivo.
- **La organización lee** solo por readers que toman la organización del contexto, nunca de un dato del pedido.
- **Todas** llevan versión (`xmin`), quién y cuándo. Las migraciones son aditivas.

| Entrega | Tabla | Columnas | Claves e índices |
| --- | --- | --- | --- |
| 2 | `ModuleOffers` (suma) | `AllowsRequest`, que arranca prendido en lo que ya se ofrece, y `AllowsTrial`. En la 4, `AllowsSubscription` | — |
| 2 | `ModulePrices` | `Id`, `FeatureKey`, `Amount` (`numeric(18,2)`), `Currency` (ARS), `Interval` (`Month`), `StartsOn`, `TimeZoneId` y `StartsAtUtc`, `Limits` (jsonb `[{key, value}]`), `NoticeDays`, `NoticeDueAtUtc`, `TermsRevision` y `Reason` (≤500) | única por `(FeatureKey, StartsOn)`; índice `(FeatureKey, StartsAtUtc)`. Nunca cambian el monto, la fecha ni los topes |
| 2 | `ModuleTrials` | `Id`, `TenantId`, `FeatureKey`, `StartedAtUtc`, `Days`, `TimeZoneId`, `EndsOn`, `EndsAtUtc`, `StartedByUserId` y `EndNoticeSentAtUtc?` | única por `(TenantId, FeatureKey)`, para siempre: es el registro de las pruebas |
| 2 | `TenantLimitOverrides` | `Id`, `TenantId`, `LimitKey` (≤80), `Value` (`numeric(18,4)`), `ExpiresOn?`, `ExpiresAtUtc?` y `Reason` | única `(TenantId, LimitKey)`. Vencida, el resolvedor la ignora |
| 4 | `ModuleSubscriptions` | `Id`, `TenantId`, `FeatureKey`, `PriceId`, `Provider`, `ProviderSubscriptionId?` (≤64), `State`, `TrialEndsAtUtc?`, `CurrentPeriodEndUtc?`, `NextChargeAtUtc?`, `CancelAtPeriodEnd`, `CancelRequestedAtUtc?`, `ProviderCanceledAtUtc?`, `CanceledAtUtc?`, `CancelReason?` (`Organization`, `Provider`, `OrganizationClosed` o `CreationFailed`), `PastDueSinceUtc?`, `CardLast4?`, `ConsentAtUtc`, `SubscribedByUserId`, `NextReconcileAtUtc`, `LeaseId?` y `LeaseUntilUtc?` | única parcial `(TenantId, FeatureKey)` con `State <> 'Canceled'`; única `(Provider, Mode, AccountRef, ProviderSubscriptionId)`; índice `(NextReconcileAtUtc)` |
| 4 | `SubscriptionCharges` | `Id`, `SubscriptionId`, `TenantId`, `Provider`, `ProviderPaymentId` (≤64), `AccountRef`, `Mode`, `Amount`, `Currency`, `Status` (`Pending`, `Approved`, `Rejected`, `Refunded`, `ChargedBack` o `Duplicate`), `PeriodStartUtc`, `PeriodEndUtc`, `ChargedAtUtc?`, `RejectionCode?`, `InvoiceStatus` (`NotApplicable`, `Pending` o `Issued`) e `InvoiceId?` | única `(Provider, Mode, AccountRef, ProviderPaymentId)`; única parcial `(SubscriptionId, PeriodStartUtc)` con `Status = 'Approved'`: el segundo aprobado del período queda `Duplicate`; índice `(TenantId, ChargedAtUtc)` |
| 4 | `PaymentWebhookInbox` | `Id`, `Provider`, `EventKey` (≤128), `Topic`, `ResourceId`, `ReceivedAtUtc`, `Status`, `Attempts`, `LeaseId?`, `LeaseUntilUtc?`, `NextAttemptAtUtc?`, `ProcessedAtUtc?` y `LastErrorCode?` | única `(Provider, Mode, AccountRef, EventKey)`; índice `(Status, NextAttemptAtUtc, LeaseUntilUtc)`. No guarda el cuerpo |
| 4 | `PaymentProviderSettings` | `Provider`, `PublicKey?`, `EncryptedAccessToken?` y `EncryptedWebhookSecret?` (bytea, `[NotAudited]`), `AccessTokenLast4?`, `WebhookSecretLast4?` y `Mode` (`Test` o `Live`) | una fila por proveedor; cada cambio deja su `SecurityEvent` con motivo en la misma transacción |
| 5 | `ModuleDataRetentions` | `Id`, `TenantId`, `FeatureKey`, `OffSinceUtc`, `PurgeDueAtUtc`, `NoticeSentAtUtc?`, `PurgedAtUtc?`, `State` (`Kept`, `NoticeBlocked`, `Noticed`, `Purging`, `Purged` o `Reopened`), `LeaseId?` y `LeaseUntilUtc?` | única parcial `(TenantId, FeatureKey)` con `State` en `Kept`, `NoticeBlocked`, `Noticed` o `Purging` |

**`tenant.ModuleDataExports`** (entrega 5) es privada (`ITenantOwned`, con RLS forzada).

- **Columnas:** `Id`, `TenantId`, `FeatureKey`, `State` (`Pending`, `Building`, `Ready` o `Failed`), `RequestedByUserId`, `StoredFileId?` (vínculo a `StoredFiles`), `CycleId`, `OperationId` único, `AssignmentVersion`, `SizeBytes?`, `ReadyAtUtc?`, `LeaseId?` y `LeaseUntilUtc?`.
- **Clave:** única parcial `(TenantId, FeatureKey)` con `State` en `Pending` o `Building`.
- **Una por módulo:** publicar la nueva invalida la anterior y libera su vínculo. La fallida conserva la previa. Descargar exige el mismo solicitante vigente y el ciclo activo.

**`platform.TenantFeatures`.** La entrega 2 suma la vía `SelfTrial`: primero se lee, después se escribe. La entrega 4 suma `State` (`Active`, `Grace`, `Suspended` o `Ended`), `SourceRefId?`, `GraceUntilUtc?`, `SuspendedAtUtc?` y `EndedAtUtc?`. `Enabled` y `ExpiresAtUtc` siempre dicen lo mismo que el estado, porque hay funciones de la base y una versión anterior que leen solo esas dos.

**Cómo queda la fila `Subscription`** en cada cambio, dentro de la misma transacción:

| La suscripción pasa a | La fila queda |
| --- | --- |
| `Pending`: creada, sin confirmar | sin nueva habilitación. Al vencer la prueba se agota también la cobertura de `Trialing` |
| `Trialing`: autorizada, con el primer cobro al fin de la prueba | `Active` hasta el fin de la prueba |
| `Active`: cobro aprobado | `Active` hasta el límite cubierto. Una baja propia conserva el fin pagado |
| `PastDue`: cobro rechazado | `Grace` hasta el primer rechazo más los días de gracia |
| `Paused` | `Suspended` |
| `Canceled` | `Suspended`: en el acto si cancela Mercado Pago, o al fin del período si se dio de baja |

Al vencer la gracia, `Grace` pasa a `Suspended`, y al borrarse los datos, a `Ended`. `Canceled` es terminal: volver a suscribirse crea otra suscripción, que toma la misma fila. Un cobro aprobado de la contratación y la cuota vigentes vuelve a `Active` desde `PastDue` o desde la suspensión por gracia.

**Datos personales** (ADR 0062):

- **Vínculos indirectos:** las referencias de pago y la bandeja son restringidas. La evidencia de cobro se conserva aparte del borrado del módulo y de los contactos. La bandeja se purga a los 30 días de procesado cada aviso, con `Billing:Inbox:RetentionDays`, un valor técnico.
- **Con el id de una persona:** `StartedByUserId`, `SubscribedByUserId` y `RequestedByUserId` guardan solo el id, como la auditoría, porque la baja anonimiza la cuenta.
- **El archivo de una exportación** lleva datos de la organización: lo borran el borrado del módulo y la exportación siguiente.
- **Nunca se guarda** la tarjeta, el token ni el correo que se manda a Mercado Pago.
