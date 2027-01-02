---
title: "Correo"
icon: "mail"
description: "Cómo sale cada correo y qué credenciales pide."
---

Todo lo que sale por correo (códigos de ingreso y registro, invitaciones, avisos de la cuenta) pasa por un solo transporte SMTP, con TLS obligatorio. Los correos no se mandan dentro del pedido: quedan en la cola de salida de la base y se envían después del commit, con reintentos. Hoy la instalación usa el SMTP de Gmail, también en desarrollo, donde los correos salen de verdad.

## Qué tenés que hacer

**En local**, `appsettings.json` ya trae el servidor (`smtp.gmail.com`, puerto 587, `StartTls`) y `appsettings.Development.json` elige `Email:Delivery=Smtp`. Faltan tres datos, que van en los user-secrets de la Api:

```powershell
dotnet user-secrets set "Email:Smtp:UserName" "<tu-valor>" --project src/ArquitecturaBaseMultitenant.Api
dotnet user-secrets set "Email:Smtp:FromAddress" "<tu-valor>" --project src/ArquitecturaBaseMultitenant.Api
dotnet user-secrets set "Email:Smtp:Password" "<tu-valor>" --project src/ArquitecturaBaseMultitenant.Api
```

Con Gmail, la contraseña es una **contraseña de aplicación** de la cuenta, no la de la cuenta. También podés cargarlos desde la plantilla de secretos ([Secretos](/despliegue/secretos)).

**Si no querés mandar correos reales en local**, cambiá a `Email:Delivery=PickupDirectory`: cada correo se escribe como un archivo `.eml` en la carpeta `Email:PickupDirectory` (`.emails` por defecto), relativa a la carpeta de la Api. En ese modo no hacen falta las credenciales SMTP. El ambiente Testing lo usa solo si nadie fija `Email:Delivery`.

**En producción** cargás como variables de entorno `Email__Smtp__UserName`, `Email__Smtp__FromAddress` y `Email__Smtp__Password` (este último en el gestor de secretos). Si usás otro servidor, también `Email__Smtp__Host`, `Email__Smtp__Port` y `Email__Smtp__Security` (`StartTls` o `SslOnConnect`). La decisión vigente es seguir con el Gmail hasta lanzar un producto; un producto real pasa a un servicio transaccional con su dominio verificado (SPF, DKIM y DMARC), cambiando solo esta configuración. Eso es **plan**, no está aplicado.

**El nombre de la aplicación, el del remitente y el logo** de los correos se editan en pantalla, en Plataforma › Configuración ([Lo que se configura en pantalla](/despliegue/en-pantalla)). `Email:AppName`, `Email:Smtp:FromName` y `Email:LogoUrl` son solo el respaldo hasta que alguien los guarde. `Email:AppName` también es el emisor que ven los operadores en su app de códigos.

### Los topes diarios

La cuenta de Gmail tiene un cupo de unos 500 correos por día, compartido con ArquitecturaBase. Por eso la Api cuenta lo que sale con un código o una invitación en las últimas 24 horas, en la base, para todas las copias: 80 en total, de los que 20 quedan reservados para invitaciones, más topes por dirección, por cuenta, por quien invita y por organización. Al llegar, la ruta responde 429 `Messaging.Email.DailyLimit` sin mandar nada. Si cambiás de servidor, revisá estos topes (`Email:Quotas:*`) en la [Referencia de configuración](/despliegue/referencia).

### La cola de salida

Cada envío espera hasta 15 segundos y se anota en hasta 10 (`Messaging:Outbox:*`). La suma tiene que caber en el apagado del host, de 30 segundos (`HostOptions:ShutdownTimeout`): si no, la Api no arranca. Cada canal puede tener su propio tope, por ejemplo `Messaging__Outbox__Channels__email__MaxAttempts`.

## Qué pasa si falta

- **Con `Email:Delivery=Smtp` y sin `UserName`, `Password` o `FromAddress`, la Api no arranca.** El mensaje nombra la clave, por ejemplo `Email:Smtp:Password: …`. Pasa en todos los ambientes, también en desarrollo.
- **Con `Email:Smtp:Security` distinto de `StartTls` o `SslOnConnect`, la Api no arranca** (`TLS is required.`).
- **Con `PickupDirectory` fuera de Development y Testing, la Api no arranca** (`Email:Delivery: PickupDirectory is allowed only in Development or Testing.`).
- **Si el servidor rechaza las credenciales** (un 535, por ejemplo porque se revocó la contraseña de aplicación), el chequeo `email` de `/health` queda en `Degraded`, que responde 200, hasta el próximo envío que sale. Los correos esperan en la cola y se reintentan. Cargá la contraseña nueva y reiniciá la Api.
- Un código por correo que vence mientras espera en la cola se descarta: no le llega a nadie un código viejo.

## Dónde está en el código

- El modo de entrega y su regla: [`EmailOptions.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Messaging/Email/EmailOptions.cs) y [`EmailOptionsValidator.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Messaging/Email/EmailOptionsValidator.cs).
- El SMTP y su validación: [`SmtpOptions.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Messaging/Email/SmtpOptions.cs), [`SmtpOptionsValidator.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Messaging/Email/SmtpOptionsValidator.cs) y [`SmtpEmailTransport.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Messaging/Email/SmtpEmailTransport.cs).
- El registro y el chequeo `email`: [`EmailRegistration.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Messaging/Email/EmailRegistration.cs) y [`EmailHealthCheck.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Messaging/Email/EmailHealthCheck.cs).
- Los topes: [`EmailQuotaOptions.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Configuration/Messaging/EmailQuotaOptions.cs) y la [ADR 0063](/decisions/0063-topes-de-correo-de-la-plataforma).
