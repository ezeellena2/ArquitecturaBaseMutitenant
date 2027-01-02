---
title: "Números"
icon: "smartphone"
description: "Cómo se conecta el número de una organización y se mantiene sano."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/whatsapp/conectar-un-numero) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Cubre los números conectados y su salud, el número de Plataforma, los países que reciben códigos de ingreso y la cuota de códigos. Lo común del módulo (rutas, permisos y puertos) está en el [resumen](/features/whatsapp).

## Números y su salud

**Cómo se conecta y se desconecta un número de una organización:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Se toca «Conectar número» y «Seguir en Meta»"] --> B["Se canjea el permiso que devuelve Meta"]
  B -->|"La cuenta trae varios"| C["Se elige el número antes de 10 minutos"]
  B -->|"Trae uno"| D{"¿El número o la cuenta son de otra dueña?"}
  C --> D
  D -->|"Sí"| E["409: no se conecta"]
  D -->|"No"| F["Queda «Conectado» o «Falta medio de pago»"]
  F -->|"«Desconectar»"| G["«Desconectado»: los chats quedan para leer"]
```

**Qué pasa cuando un número deja de estar sano:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Meta avisa un problema o rechaza un pedido"] --> B{"¿Qué pasó?"}
  B -->|"Rechazó el permiso"| C["«Para reconectar»: no responde ni manda"]
  B -->|"Restringió la cuenta"| E["«Restringido por Meta»: responde, sin plantillas"]
  B -->|"Falta el pago"| F["«Falta medio de pago»: responde hasta el cupo gratis"]
  C -->|"«Reconectar»"| G["«Conectado»"]
  E -->|"Vence o Meta la levanta"| G
  F -->|"«Comprobar» halla el pago"| G
```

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
- Manda códigos, invitaciones y avisos de la cuenta con las plantillas del sistema ([plantillas del sistema](/operations/whatsapp-plantillas)). Sin número conectado no se ofrece WhatsApp para ingresar; sin medio de pago, códigos, invitaciones y avisos van por correo.
- Con «Atiende consultas» prendido, la entrada queda en `platform.PlatformWhatsAppChats` con sus equipos, plantillas «Para consultas» (solo Utility) y bandeja; apagado, responde solo el bot de ingreso.
- El webhook depende solo de sus dos secretos, no del número de Plataforma.

## Países habilitados

- Los países que reciben códigos de ingreso por WhatsApp los fija Plataforma en Configuración › WhatsApp (`PUT /api/platform/whatsapp/settings`, `WhatsAppPlatformSettings.AllowedCountries`, de 1 a 250 códigos ISO alfa-2). Mientras Plataforma no guardó su configuración vale `WhatsApp:AllowedCountries` (por defecto `AR`), que solo sirve de semilla ([ADR 0060](/decisions/0060-dos-versiones-conviven)). El valor de cada pedido lo da `WhatsAppSettingsResolver.AllowedCountriesAsync`.
- Guardar exige que al menos un país tenga tarifa vigente de Meta en Marketing, Utility y Authentication: si no, 400 `WhatsApp.Settings.CountriesWithoutRates` en `allowedCountries`.
- La lista decide, por el país real del E.164 (`IWhatsAppChannelSettings.ValidateNewDestination`):
  - el alta o la verificación de un teléfono nuevo para ingresar (400 `WhatsApp.Phone.CountryNotAllowed` en `phone`); un teléfono ya verificado sigue entrando aunque se retire su país;
  - los países que publica `GET /api/auth/methods` para el canal WhatsApp (`ILoginCodeChannel.CountriesAsync`);
  - si el bot de Plataforma le ofrece a un desconocido «Crear mi cuenta» (registro abierto y país habilitado) o la variante cerrada;
  - qué filas de «Cargar teléfonos» se invitan: un número de otro país queda «No se carga»;
  - la tarifa de respaldo del estimador de costos (`WhatsAppCostResolver`): el primer país habilitado con tarifa vigente, y si ninguno la tiene, la primera tarifa vigente de la tabla (marcada como respaldo).
- No limita los números que una organización conecta ni los contactos que la atienden: la importación de contactos interpreta el teléfono con el país de la organización.
- Las tarifas viven en `platform.WhatsAppRates` (país, categoría, monto, moneda y vigencia), cargadas del JSON versionado `Infrastructure/Modules/WhatsApp/ReferenceData/meta-rates-<fecha>.json` (`WhatsAppRateSeed`) y leídas por `IWhatsAppRateReader`; hoy traen Argentina.

## Cuota de códigos

Es del número de Plataforma, porque un código no es de una organización. Los valores están en `WhatsAppOptions` y en [WhatsApp y Meta](/despliegue/whatsapp-y-meta); el flujo del código, en [Identidad](/features/identidad).

- `WhatsApp:DailyAuthCodeLimit` es el único total por día UTC (`identity.WhatsAppCodeQuotas`). `ProtectedAuthCodeFraction` reserva una parte para los ingresos a un teléfono verificado y utilizable del dueño real: los envíos nuevos gastan solo el resto, y hasta `DailyNewAuthCodeIpLimit` por IP y día. La protección es un mínimo, no un techo: sin nuevos, los ingresos usan todo. Pasado el total, 429 `WhatsApp.LoginCode.DailyLimit` con `retryAfter`.
- Desde Mi cuenta, cada cuenta pide además hasta `DailyAccountCodeLimit` códigos en 24 horas móviles (`identity.MessageQuotaBuckets`, cuenta en HMAC): 429 `WhatsApp.LoginCode.AccountDailyLimit`.
- `identity.WhatsAppCodeQuotaIps` guarda solo el contador y un HMAC de la IP canónica (IPv4 y su forma mapped juntas, IPv6 por su /64, sin IP un bucket fijo), con la clave OTP en un dominio propio. El mantenimiento borra los días terminados.
- `LoginCodeIssuer` prepara sin escribir y cada caller admite recién al decidir encolar, dentro de su única transacción: un rechazo no deja código, outbox ni gasto; un rollback no gasta y un replay gasta uno. Borrar una cuenta, un OTP o una fila de IP no devuelve capacidad.

---

*Revisado el 13/12/2026.*
