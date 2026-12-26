---
title: "Segundo factor"
icon: "smartphone"
description: "La verificación en dos pasos y los códigos de recuperación."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/plataforma/entrar) · [Recorridos de QA](/manual/pruebas/index)</Tip>

El ingreso del operador con dos factores (desafío, alta, TOTP, códigos de recuperación y sesión aparte) y la prueba reciente que piden las escrituras de gestión. El panorama del área está en el [resumen](/features/plataforma).

## Segundo factor del operador

El operador entra con dos factores: el código o Google, y después una app de autenticación (TOTP). La sesión de Plataforma es aparte de la pública ([ADR 0044](/decisions/0044-sesion-de-plataforma-aparte)); la puerta común está en [Identidad](/features/identidad).

**Cómo entra un operador:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["El operador prueba su código o Google"] --> B["Todavía no hay sesión: falta el segundo factor"]
  B -->|"La primera vez"| C["Suma la app de autenticación y prueba un código"]
  B -->|"Las siguientes"| D["Usa la app o un código de recuperación"]
  C --> E["Guarda los ocho códigos de recuperación"]
  E --> F["Entra a Plataforma"]
  D --> F
```

- **Desafío:** probar el código o Google con `access=platform` no crea sesión ni tokens. Nace un `PlatformFactorChallenge` de 10 minutos sin renovación (`PlatformFactorChallenge.Lifetime`), ligado al navegador por la cookie `__Host-MtPlatformFactor` (HttpOnly, Secure, SameSite=Strict, solo el host principal), al sello de la cuenta y al authorize validado. `login-code/verify` responde `next=platformFactor`; Google vuelve a `/login?factor=pending`.
- **Pasos** (`PlatformFactorStep`): `Verify` si ya tiene autenticador; `Setup` y `RecoveryCodes` en el alta. `GET /api/auth/platform-factor` dice el paso sin escribir; `POST …/verify` prueba el código; `POST …/complete` cierra el alta después de mostrar los códigos.
- **Alta:** QR o clave manual, el primer código de la app y los ocho códigos de recuperación (`PlatformFactorChallengeResponse.RecoveryCodeCount`), que se muestran una vez.
- **TOTP:** RFC 6238, HMAC-SHA1, 30 segundos y seis dígitos, con un intervalo de tolerancia por lado. Un intervalo ya aceptado no vuelve a servir (`PlatformAuthenticator.Accept`).
- **Código de recuperación:** de un solo uso.
- **Secretos** (`PlatformFactorSecrets`): la clave TOTP va protegida con Data Protection. Los códigos de recuperación se guardan solo como HMAC-SHA256 con `Authentication:PlatformRecovery:HashKey`, rotable con `PreviousKeys`.
- **Al completarlo**, en la misma transacción: nace la `PlatformSession`, sale la cookie `Identity.Platform`, se acepta la invitación pendiente, se borran los fallos y el ingreso queda en `LoginAudits` con método `Authenticator` o `RecoveryCode`.
- **Fallos:** suman al bloqueo de la cuenta (`LoginCodeOptions`), que en estas rutas informa `retryAfter`. Verificar y reautenticar cuentan además en la cuota `loginVerify` de cada IP. Probar el primer factor no borra los fallos del segundo. Google no saltea el segundo factor, que sí mira el bloqueo.
- **Idempotencia durable:** verificar, completar y reautenticar se guardan en `PlatformFactorOperations`; un replay devuelve la misma sesión.
- **Sesión:** el authorize y el refresh de Plataforma exigen una `PlatformSession` vigente con el mismo sello, en el claim `platform_session`. Salir la revoca.
- **Errores:** `Auth.TwoFactor.Invalid`, `Auth.TwoFactor.RecoveryInvalid`, `Auth.TwoFactor.ChallengeExpired` (401: volver a ingresar) y `Auth.TwoFactor.InvalidState` (409: volver al paso actual).

### Prueba reciente

**Cuándo se vuelve a pedir el segundo factor:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["El operador hace un cambio de gestión"] -->|"Probó hace menos de 10 min"| B["Se hace el cambio"]
  A -->|"Pasó más tiempo"| C["La API responde 403"]
  C --> D["Confirma con la app o un código de recuperación"]
  D --> A
```

- **Cuándo se pide:** toda escritura de Plataforma que exige un permiso de `PlatformPermissions.RequiringRecentProof` (los de gestión) pide una prueba de los últimos 10 minutos (`PlatformReauthenticationModels.Window`) en esa sesión. Atender chats, usar el Asistente y consultar no la piden.
- **Filtro:** `RecentPlatformProofFilter` la lee sin caché, después del acceso y los permisos y antes de la idempotencia. Así, un 403 `Auth.Platform.ReauthenticationRequired` no consume la clave. La `UnitOfWork` la vuelve a exigir con la sesión bloqueada.
- **Renovarla:** el ingreso completo cuenta como prueba. `POST /api/platform/reauthentication` la renueva con la app o con un código de recuperación, sin otro permiso; un replay conserva el vencimiento original.
- **Alcance:** las pestañas de la misma sesión la comparten; otra sesión no. Cerrar sesiones, quitar al operador o restablecer su autenticador la invalidan.
- **Restablecer el autenticador de otro operador:** `POST /api/platform/accounts/{id}/authenticator/reset`, con `operatorVersion` y motivo, bajo el lock de operadores. Revoca sus sesiones, desafíos, clave y códigos, conserva sus permisos y renueva la versión; su próximo ingreso pide el alta. Queda en Auditoría como evento de «Cuentas» con el motivo.

---

*Revisado el 13/12/2026.*
