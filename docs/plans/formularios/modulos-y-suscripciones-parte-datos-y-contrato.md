# Módulos y suscripciones: datos y contrato (spec, parte)

**Estado:** pendiente · parte de la [spec de Módulos y suscripciones](modulos-y-suscripciones.md), que dice qué leer, qué se construye y cómo se cierra.

## Contrato ✓

### Restablecimiento del acceso

[Decisión 323 · KAN-825](modulos-y-suscripciones-parte-pasos-y-verificar.md#kan-825--reactivación-de-whatsapp). La transición de disponibilidad efectiva se identifica por organización, módulo y ciclo. En la transacción del cambio registrar el corte de suspensión o su reactivación. Propagar una señal idempotente por el puerto de activación. Un cambio de origen sin pérdida del último derecho no inicia otro ciclo. Conservar el orden para que una señal tardía no levante otra suspensión. Si un derecho vence por reloj, reconstruir desde su vigencia el instante efectivo de pérdida del último derecho, aunque el trabajo de ciclo se ejecute tarde. No elegir la fecha más temprana de permisos superpuestos.

El núcleo comunica el identificador de ciclo y el instante de corte. El módulo de WhatsApp conserva los mensajes, la decisión por entrada y el enlace al resultado. Identificar cada entrada anterior con su aceptación durable, sin depender de la hora del teléfono ni del momento en que llegue la señal. Incluir en la comprobación las entradas aún no reclamadas. Si el destino está en traslado, reanudar desde el mismo corte. La [API de revisión](ampliaciones-traspaso-22.md#contrato-) usa los permisos de la bandeja. Las rutas de suscripción no exponen conversaciones.

**Entrega recuperable.** H01 determina la ubicación de `identity.WhatsAppMessages`, `tenant.WhatsAppChats` y la captura de Formularios. Si se separan, confirmar el evento con outbox local de origen y el efecto con recibo en el destino autorizado, sin unión ni transacción entre bases. Identificar el efecto por organización, número, entrada durable y operación. Conservar el ciclo para ordenar señales, sin repetir una captura al cambiar de ciclo o destino. Recuperar por recibo antes de reintentar. No exponer contenido privado en la señal.

### La organización

Las rutas van en `Api/Controllers/Organization/OrganizationModulesController.cs`, bajo `/api/organization/modules`, con `[Access(Business)]` y `[HasPermission(Permissions.Modules.Manage)]`. No llevan `[FeatureGate]`: son del núcleo y responden con el módulo apagado. `{key}` es la clave del módulo: si es ajena o desconocida se responde 404. Para O02, O03, O05 y O06 se exige oferta vigente. D2 permite O01, O04 y O07–O11 sobre recursos propios históricos con condición específica de la operación. O07 requiere contrato vivo que admita cambio de tarjeta.

| Ruta | Pide | Devuelve |
| --- | --- | --- |
| `GET /` | — | 200 `[OrganizationModuleResponse]` |
| `GET /{key}/checkout` | Sin parámetros para cotizar. Con `subscriptionId` para recuperar la continuación de O06 | 200 cotización `{quoteId, priceId, price, firstChargeOn, zone, validUntilUtc, consentRevision, includedLimits[], trialEndsOn?, announcedPrice?, effectiveOn?, noticeDays?, firstAdjustedChargeOn?, coverage, mode}` o continuación `{state, checkoutUrl?}` |
| `POST /{key}/requests` `[Idempotent]` | `{}` | 201 `{id}` |
| `DELETE /requests/{id}` | `{version}` | 204: cancela un pedido pendiente |
| `POST /{key}/trial` `[Idempotent]` | `{}` | 201 `{id, endsAtUtc}` |
| `POST /{key}/subscription` `[Idempotent]` | `{quoteId, priceId, consent, consentRevision}` | 201 `{id, state}` con identificador local. Admite `Pending`. Sin enlace ni token en el replay |
| `PUT /{key}/subscription/card` | `{version, cardToken}` | 200 `VersionResponse` |
| `POST /{key}/subscription/cancel` `[Idempotent]` | `{version}` | 200 `VersionResponse` |
| `POST /{key}/exports` `[Idempotent]` | `{}` | 202 `{id}` |
| `GET /exports/{id}` | — | 200 `{id, key, state, readyAtUtc?, sizeBytes?, canDownload, version}` |
| `GET /exports/{id}/file` | — | 200 `.zip`, adjunto, `no-store` y `nosniff` |

**`OrganizationModuleResponse`:**
- `{key, state, offered, usage, sources[], effectiveLimits[], nextMilestone?, price?, nextPrice?, trial, request?, subscription?, data?, can[]}`;
- `usage` separa `Available`, `Unavailable` y `Maintenance`. `sources[]` muestra origen y fin, sin ids internos. `nextMilestone` contiene tipo y fecha. La vista conserva el estado comercial aunque otra fuente permita usar. `data` suma `cycleId`, `retentionState`, `canDownload` y `purgeBlocked`. Ocultar identificadores de exportaciones ajenas.
- `state` es `Off`, `Trial`, `Requested`, `On`, `Subscribed`, `Grace`, `Ending`, `Suspended`, `Pending`, `UnderReview` o `Purging`;
- `price` es `Money` (`{amount, currency}`), y `nextPrice` suma `startsOn`;
- `trial` es `{id?, allowed, days, used, endsAtUtc?}`;
- `request` es `{id, state, publicReason?, version}`, con el motivo del rechazo;
- `subscription` es `{id, state, nextChargeOn?, endsOn?, graceUntilUtc?, cardLast4?, cardPublicKey?, version}`;
- `data` es `{offSinceUtc, purgeOn, export?: {id, state}}`;
- `can` trae `request`, `cancelRequest`, `trial`, `subscribe`, `changeCard`, `cancel` y `export`, y lo calcula el servidor.

**Alta alojada.** Propuesta de contrato para K1, condicionada a KAN-789. Los importes son Money, las fechas de cuota son civiles en `zone` y el vencimiento es UTC. `coverage` describe la cobertura vigente según O01. En ausencia de aumento omitir los campos del cambio. Con aumento sellar importe, fecha publicada y días de aviso, además de la primera cuota afectada solo si está determinada. O06 exige `consent=true`, la revisión exacta y cotización vigente del actor, organización y módulo. Rechazar `cardToken` en O06. Un cambio de precio o revisión deja la casilla vacía al recotizar.

**Continuación de O02.** La selección por `subscriptionId` local de O06 u O01 es excluyente con cotizar. Tras O06, obtener el destino en lectura privada y sin caché. Revalidar sesión, permiso, actor, organización, módulo, oferta, vigencia, cuenta del proveedor y ambiente. Una referencia ajena devuelve 404. Solo devolver URL HTTPS de origen exacto permitido para esa cuenta y ambiente si la misma intención aún admite continuar y se puede recuperar la URL con seguridad. Nunca aceptar un destino suministrado por el cliente. No guardar el enlace en idempotencia, base, logs, trazas, cola ni estado persistente del navegador. Si falta certeza, omitir URL y conciliar con O01. La consulta no crea adhesiones. K0 debe demostrar recuperación del destino por identidad antes de habilitar este contrato.

**Regreso.** Ruta de interfaz controlada por la aplicación. Ignorar el resultado sugerido por la URL. Consultar O01 al volver o recargar, sin sondeo continuo. Confirmación por consulta autenticada al proveedor y conciliación del aviso verificado. Abandono, salida sin confirmar y vencimiento del enlace no equivalen a cancelación remota. Cerrar la intención solo con evidencia y tratar toda confirmación tardía antes de permitir otra alta.

**Cambio de tarjeta.** Solo O07 utiliza `cardToken`. El token y su contrato sobrescriben `ToString()`. Nunca se loguea, guarda ni audita. O01 entrega `subscription.cardPublicKey` solo con `can.changeCard` y contrato vivo, incluso sin oferta. Es la clave pública del proveedor para ese contrato. No exponerla en D7 ni exigir otra cotización.

### Plataforma

Todas las rutas llevan `[Access(Platform)]`. Los cambios piden motivo y dejan su `SecurityEvent` (`PlatformActionGuard`).

| Ruta | Permiso | Pide | Devuelve |
| --- | --- | --- | --- |
| `GET /api/platform/modules` | `platform.modules.read` | — | 200 `[PlatformModuleResponse]` |
| `GET /api/platform/modules/{key}` | `platform.modules.read` | — | 200, con precios paginados e hitos de aplicación |
| `PUT /api/platform/modules/{key}` | `platform.modules.manage` | `{offered, allowsRequest, allowsTrial, allowsSubscription, version, reason}` | 200 `VersionResponse` |
| `POST /api/platform/modules/{key}/prices` `[Idempotent]` | `platform.modules.manage` | `{amount, startsOn, limits[{key, value}], reason}` | 201 `{id}` |
| `GET /api/platform/modules/requests/paged` y `/filter-counts` | `platform.modules.read` | estado y organización | una página |
| `POST /api/platform/modules/requests/{id}/approve` `[Idempotent]` | `platform.modules.manage` | `{version, reason, expiresOn?}` | 200 `VersionResponse` |
| `POST /api/platform/modules/requests/{id}/reject` `[Idempotent]` | `platform.modules.manage` | `{version, reason, publicReason}` | 200 `VersionResponse` |
| `GET /api/platform/modules/subscriptions/paged` y `/filter-counts` | `platform.modules.read` | estado, módulo y organización | una página |
| `GET /api/platform/modules/subscriptions/{id}` | `platform.modules.read` | — | 200, con cobros paginados, conciliación e incidencia por cuota |
| `GET /api/platform/tenants/{id}/features` (cambia) | `platform.tenants.read` | — | suma `rows[{source, state, expiresAtUtc?, graceUntilUtc?, suspendedAtUtc?}]` |
| `GET /api/platform/tenants/{id}/limits` | `platform.tenants.read` | — | 200 `[{key, module, platformMax, planValue?, override?, effective, source, version}]` |
| `PUT /api/platform/tenants/{id}/limits/{key}` | `platform.tenants.manage` | `{value, expiresOn?, version, reason}` | 200 `VersionResponse` |
| `DELETE /api/platform/tenants/{id}/limits/{key}` | `platform.tenants.manage` | `{version, reason}` | 204 |
| `GET` y `PUT /api/platform/settings` (cambian) | `platform.settings.manage` | suman los cinco plazos | como hoy |
| `GET /api/platform/payments/mercadopago` | `platform.settings.manage` | — | `{publicKey?, accessTokenLast4?, webhookSecretLast4?, mode, webhookUrl, liveAvailable, version}` |
| `PUT /api/platform/payments/mercadopago` | `platform.settings.manage` | `{publicKey, accessToken{action, value?}, webhookSecret{action, value?}, mode, version, reason}` | 200 `VersionResponse` |

- **Los permisos nuevos:** `platform.modules.read` y `platform.modules.manage`. El segundo entra en `RequiringRecentProof`.
- **Las claves** usan `action` (`keep`, `replace` o `clear`), como las del asistente. `replace` valida el token con Mercado Pago antes de abrir la transacción.
- **Al aprobar,** `expiresOn` es una fecha civil que se convierte al fin del día en la zona de la organización, como en `PUT /features`.

### Precisiones de respuesta

Los identificadores O, P y T corresponden a la [matriz](../2026-12-16-modulos-matriz-de-operaciones.md). O03, O05 y O06 devuelven `Location` hacia O01 con `?key={key}` y el identificador del recurso creado en la representación filtrada. P04 apunta a P02 con `?priceId={id}`. O09 incluye enlace de seguimiento O10. Cada GET reautoriza y permite reencontrar solo el recurso propio, incluido el precio histórico. Incorporar `id` de prueba en O05 y `trial`. O01 admite `?key` en el mismo acceso, sin listar otras claves.

P05 y P09 devuelven páginas. P06 y P10 devuelven conteos por valor bajo iguales filtros y visibilidad, sin aplicar paginado. P02 y P11 reciben página, tamaño y orden de la colección hija con desempate por id. P11 incluye causa, período, resultado, estado fiscal y referencia para revisión manual, sin datos de tarjeta completos. P13 trae versión cero sin excepción y versión actual al editar. P08 separa motivo de seguridad y texto de rechazo obligatorio para la organización. Nunca propagar la nota interna. En P07 comunicar resultado y plazo.

Agregar errores 409 `Billing.Subscription.QuoteExpired`, `Billing.Subscription.Reconciling`, `Billing.Retention.Purging`, `Billing.Connection.PendingOperations` y `Billing.Price.NoticeInsufficient`. Una lectura de archivo revocada o reemplazada da 404. Errores con `code`, `traceId` y mensajes es/en. 429 incluye `Retry-After`. Versionar valores nuevos en dos despliegues.

### El webhook

`POST /webhooks/mercadopago` va en `Api/Controllers/Billing/MercadoPagoWebhookController.cs`, con `[AllowAnonymous]`, `[RequestSizeLimit]` y su controller en la lista de `AccessDeclarationTests`.
- **Qué recibe:** el cuerpo de Mercado Pago (`id`, `type`, `action`, `data.id`) y los encabezados `x-signature` y `x-request-id`.
- **Qué responde:**
  - 200 sin cuerpo, después de guardar en la bandeja, también si el aviso ya estaba;
  - 401 con la firma inválida;
  - 404 sin conexión configurada.
- **Qué no hace:** nunca llama a Mercado Pago en el pedido.

### Errores

Los textos van en `Billing.resx` y `.en.resx`.

| Código | Tipo | Cuándo |
| --- | --- | --- |
| `Billing.Module.NotFound` | NotFound | clave desconocida o alta sin oferta vigente. Para gestión de derechos anteriores aplicar D2 |
| `Billing.ModuleRequest.NotAllowed` | Conflict | el módulo no se puede pedir |
| `Billing.ModuleRequest.AlreadyPending` | Conflict | ya hay un pedido pendiente de ese módulo |
| `Billing.ModuleRequest.AlreadyOn` | Conflict | el módulo ya está prendido por Plataforma, un pedido o una suscripción |
| `Billing.ModuleRequest.NotPending` | Conflict | aprobar, rechazar o cancelar uno ya resuelto |
| `Billing.ModuleRequest.NotFound` | NotFound | no existe o es de otra organización |
| `Billing.Trial.NotAllowed` | Conflict | el módulo no se puede probar, o ya está prendido |
| `Billing.Trial.AlreadyUsed` | Conflict | esa organización ya lo probó |
| `Billing.Subscription.NotAllowed` | Conflict | el módulo no admite suscripción |
| `Billing.Subscription.AlreadyExists` | Conflict | ya hay una suscripción viva de ese módulo |
| `Billing.Subscription.Unavailable` | Conflict | no hay conexión, o el modo no permite cobrar en ese ambiente |
| `Billing.Subscription.PriceChanged` | Conflict | `priceId` ya no es el vigente; lleva el nuevo |
| `Billing.Subscription.CardRejected` | Validation | O07 informa el rechazo en `card` con un motivo de lista cerrada. O06 presenta el resultado conciliado en el estado de la contratación |
| `Billing.Subscription.ProviderUnavailable` | ServiceUnavailable | Mercado Pago no respondió antes de crear nada |
| `Billing.Subscription.NotActive` | Conflict | cambiar la tarjeta o dar de baja una que no está viva o ya tiene la baja pedida |
| `Billing.Subscription.NotFound` | NotFound | no existe o es de otra organización |
| `Billing.Price.Invalid` | Validation | monto, topes o fecha fuera de rango; la fecha, antes de los días de aviso |
| `Billing.Price.Duplicate` | Conflict | ya hay un precio de ese módulo desde ese día |
| `Billing.LimitOverride.UnknownLimit` | NotFound | ningún módulo declara esa clave |
| `Billing.LimitOverride.OutOfRange` | Validation | bajo el mínimo o sobre el máximo de la plataforma |
| `Billing.Connection.KeyRejected` | Validation | Mercado Pago no aceptó el token |
| `Billing.Connection.LiveRequiresInvoicing` | Conflict | el modo «Real» sin facturación de ARCA |
| `Billing.Export.ModuleOn` | Conflict | exportar con el módulo prendido |
| `Billing.Export.DataPurged` | Conflict | los datos ya se borraron |
| `Billing.Export.InProgress` | Conflict | ya hay una exportación de ese módulo en curso |
| `Billing.Export.NotFound` | NotFound | no existe o es de otra organización |
| `Billing.Webhook.InvalidSignature` | Unauthorized | la firma no es válida o el `ts` es viejo |

**Idempotencia y concurrencia:**
- **Llevan `[Idempotent]`:** pedir, probar, suscribirse, dar de baja, exportar, un precio nuevo, aprobar y rechazar.
- **La suscripción:** el front crea la clave al abrir la página. Con 409 en curso o duda de red, conserva la intención, consulta O01 y concilia. Otro cuerpo con igual clave da 422. Solo tras fallo definitivo vuelve a cotizar y pedir aceptación y clave nuevas.
- **Llevan `version` y el 409:** las marcas del catálogo, cancelar un pedido, aprobar, rechazar, cambiar la tarjeta, dar de baja, el tope de una organización, la configuración y la conexión.
- **Los ejemplos** de cada respuesta salen de una corrida real, con sus estados y sus errores.

## Datos ✓

**Clasificación.** Las tablas comerciales son centrales en `platform`. La exportación y el progreso de purga son operativos, privados y con RLS forzado. El [anexo](modulos-y-suscripciones-parte-invariantes.md) completa columnas, índices, condiciones y trabajo durable.
- **El inventario:** cada tabla entra en `DataClassificationTests` con su motivo.
- **Cómo lee la organización:** solo por readers que filtran por el `tenant_id` del claim, nunca por un dato del pedido.
- **Cómo lee Plataforma:** solo la proyección de cada permiso. El acceso operativo autorizado exige evento de seguridad antes de entrar al alcance.
- **La migración** es aditiva: la versión anterior no las lee (0060).
- **Todas** llevan versión (`xmin`) y quién y cuándo.

| Tabla | Columnas | Claves e índices |
| --- | --- | --- |
| `ModuleCatalogEntries` | `FeatureKey` (≤64), `IsOffered`, `AllowsRequest`, `AllowsTrial` y `AllowsSubscription` | única por `FeatureKey`. Sin fila, el módulo no se ofrece |
| `ModulePrices` | `Id`, `FeatureKey`, `Amount` (`numeric(18,2)`), `Currency` (ARS), `Interval` (`Month`), `StartsOn` y `StartsAtUtc`, `Limits` (jsonb `[{key, value}]`), `NoticeDays`, `NoticeDueAtUtc`, `TermsRevision` y `Reason` (≤500) | única por `(FeatureKey, StartsOn)`; índice `(FeatureKey, StartsAtUtc)`. Nunca cambian el monto, la fecha ni los topes |
| `ModuleRequests` | `Id`, `TenantId`, `FeatureKey`, `State` (`Pending`, `Approved`, `Rejected` o `Cancelled`), `RequestedBy`, `DecidedBy?`, `DecidedAtUtc?`, `DecisionReason?` (≤500), `PublicReason?` (≤500) y `ExpiresOn?` | única parcial `(TenantId, FeatureKey)` con `State = 'Pending'`; índice `(State, CreatedAtUtc)` |
| `ModuleTrials` | `Id`, `TenantId`, `FeatureKey`, `StartedAtUtc`, `EndsAtUtc`, `StartedBy` y `EndNoticeSentAtUtc?` | única por `(TenantId, FeatureKey)`, para siempre: es el registro de las pruebas |
| `ModuleSubscriptions` | `Id`, `TenantId`, `FeatureKey`, `PriceId`, `Provider`, `ProviderSubscriptionId?` (≤64), `State`, `TrialEndsAtUtc?`, `CurrentPeriodEndUtc?`, `NextChargeAtUtc?`, `CancelAtPeriodEnd`, `CancelRequestedAtUtc?`, `ProviderCanceledAtUtc?`, `CanceledAtUtc?`, `CancelReason?` (`Organization`, `Provider`, `OrganizationClosed` o `CreationFailed`), `PastDueSinceUtc?`, `CardLast4?`, `ConsentAtUtc`, `SubscribedBy`, `NextReconcileAtUtc`, `LeaseId?` y `LeaseUntilUtc?` | única parcial `(TenantId, FeatureKey)` con `State <> 'Canceled'`; única `(Provider, Mode, AccountRef, ProviderSubscriptionId)`; índice `(NextReconcileAtUtc)` |
| `SubscriptionCharges` | `Id`, `SubscriptionId`, `TenantId`, `Provider`, `ProviderPaymentId` (≤64), `AccountRef`, `Mode`, `Amount`, `Currency`, `Status` (`Pending`, `Approved`, `Rejected`, `Refunded`, `ChargedBack` o `Duplicate`), `PeriodStartUtc`, `PeriodEndUtc`, `ChargedAtUtc?`, `RejectionCode?`, `InvoiceStatus` (`NotApplicable`, `Pending` o `Issued`) e `InvoiceId?` | única `(Provider, Mode, AccountRef, ProviderPaymentId)`; única parcial `(SubscriptionId, PeriodStartUtc)` con `Status = 'Approved'`: el segundo aprobado del período queda `Duplicate`; índice `(TenantId, ChargedAtUtc)` |
| `PaymentWebhookInbox` | `Id`, `Provider`, `EventKey` (≤128), `Topic`, `ResourceId`, `ReceivedAtUtc`, `Status`, `Attempts`, `LeaseId?`, `LeaseUntilUtc?`, `NextAttemptAtUtc?`, `ProcessedAtUtc?` y `LastErrorCode?` | única `(Provider, Mode, AccountRef, EventKey)`; índice `(Status, NextAttemptAtUtc, LeaseUntilUtc)`. No guarda el cuerpo |
| `TenantLimitOverrides` | `Id`, `TenantId`, `LimitKey` (≤80), `Value` (`numeric(18,4)`), `ExpiresOn?`, `ExpiresAtUtc?` y `Reason` | única `(TenantId, LimitKey)`. Vencido, el resolvedor lo ignora |
| `ModuleDataRetentions` | `Id`, `TenantId`, `FeatureKey`, `OffSinceUtc`, `PurgeDueAtUtc`, `NoticeSentAtUtc?`, `PurgedAtUtc?`, `State` (`Kept`, `NoticeBlocked`, `Noticed`, `Purging`, `Purged` o `Reopened`), `LeaseId?` y `LeaseUntilUtc?` | única parcial `(TenantId, FeatureKey)` con `State` en `Kept`, `NoticeBlocked`, `Noticed` o `Purging` |
| `PaymentProviderSettings` | `Provider`, `PublicKey?`, `EncryptedAccessToken?` y `EncryptedWebhookSecret?` (bytea, `[NotAudited]`), `AccessTokenLast4?`, `WebhookSecretLast4?` y `Mode` (`Test` o `Live`) | una fila por proveedor; cada cambio deja su `SecurityEvent` con motivo en la misma transacción, como `PlatformSettings` |

**`tenant.ModuleDataExports`** es privada (`ITenantOwned`, con RLS forzado).
- **Columnas:** `Id`, `TenantId`, `FeatureKey`, `State` (`Pending`, `Building`, `Ready` o `Failed`), `RequestedBy`, `StoredFileId?` (vínculo protegido a `StoredFiles`), `CycleId`, `OperationId` único, `AssignmentVersion`, `SizeBytes?`, `ReadyAtUtc?`, `LeaseId?` y `LeaseUntilUtc?`.
- **Clave:** única parcial `(TenantId, FeatureKey)` con `State` en `Pending` o `Building`.
- **Una por módulo:** publicar la nueva invalida la anterior y libera su vínculo. La fallida conserva la previa. Descargar exige mismo solicitante vigente y ciclo activo.

**`platform.TenantFeatures`:**
- **Las columnas** (las costuras no las suman): `State` (`Active`, `Grace`, `Suspended` o `Ended`), `SourceRefId?` (prueba, pedido o suscripción), `GraceUntilUtc?`, `SuspendedAtUtc?` y `EndedAtUtc?`.
- **Las filas nuevas:** se incorpora `SelfTrial` en lectores antes de escribirlo y se activan `SelfTrial`, `Approved` y `Subscription` (0069 §8).
- **Quién las escribe:** `ModuleUsageWriter` para fuentes comerciales y el escritor de Plataforma para las suyas, bajo la misma exclusión. Mantiene `Enabled` y `ExpiresAtUtc` de acuerdo con el estado: `Suspended` y `Ended` van con `Enabled = false`.

**`platform.PlatformSettings`** suma los cinco plazos como `int`, con su valor de entrada.

**Los permisos:**
- **`modules.manage`** va en `Permissions.cs`, en `OrganizationScoped`, en el área `Area.modules` («Módulos») y en `Permissions.resx` y `.en.resx`. La migración `<fecha>_SystemRoleModulesManage.cs` se lo da a TenantAdmin y avanza la generación de roles.
- **`platform.modules.read` y `platform.modules.manage`** van en `PlatformPermissions.cs`, con sus textos y la migración `<fecha>_PlatformOperatorModulesPermissions.cs` para el operador inicial.

**La caché:** no hay caché nueva. Lo que se escribe en `TenantFeatures` pasa por la unidad de trabajo y avanza la etiqueta de módulos (`t:…:features`). Si el resolvedor de las Costuras cachea, su etiqueta avanza con `TenantLimitOverrides` y con `ModulePrices`.

**Los datos personales** (ADR 0062):
- **Vínculos indirectos:** tratar referencias de pago y bandeja como restringidas. La conservación de evidencia de cobro se separa del borrado del módulo y de los métodos de contacto. La bandeja se purga a los 30 días de procesado cada aviso, con `Billing:Inbox:RetentionDays`, un valor técnico.
- **Con el id de una persona:** `RequestedBy`, `StartedBy` y `SubscribedBy` guardan solo el id, que se conserva como en la auditoría, porque la identidad se anonimiza con la baja.
- **El archivo de una exportación** lleva datos de la organización: lo borran el borrado del módulo y la exportación siguiente.
- **Nunca se guarda:** la tarjeta, el token ni el correo que se manda a Mercado Pago.
