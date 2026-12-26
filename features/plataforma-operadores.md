---
title: "Operadores"
icon: "user-cog"
description: "Cómo se da de alta a un operador y qué permisos tiene."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/plataforma/operadores) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Los operadores exclusivos de Plataforma: el catálogo de permisos, su asignación, la delegación, el último administrador, quitar un operador y su invitación. El panorama del área está en el [resumen](/features/plataforma).

## Consulta y acciones en pantalla

En Cuentas, el filtro Operadores permite revisar la identidad y abrir la ficha de permisos individuales. Para cambiar permisos, quitar un operador o restablecer el autenticador se conserva la versión consultada al iniciar la acción. Una actualización en otra sesión exige resolver la concurrencia. Siguen vigentes la protección de la cuenta propia, la del último administrador y el límite de permisos delegables.

## Operadores y permisos

**Cómo se cambian los permisos de un operador o se lo quita:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Un operador cambia permisos o quita a otro"] --> B["Se comprueba quién pide y qué quedaría"]
  B -->|"Algo no se cumple"| C["Se rechaza (403 o 409) y nada cambia"]
  B -->|"Cambia permisos"| D["Rigen los permisos nuevos"]
  B -->|"Lo quita"| E["Deja de ser operador"]
  E --> F["Se borra su autenticador y se cierran sus sesiones"]
```

- **Catálogo único:** `PlatformPermissions.All`, también con las claves del Asistente, WhatsApp, Integraciones y Formularios; ningún módulo agrega permisos de Plataforma por su cuenta. `PlatformPermissions.Includes` dice qué incluye cada uno (`manage` incluye su `read`). Los textos van en `Permissions.resx` ([Permisos](/rules/permisos)).
- **Asignación:** `PlatformPermissionAssignment` (`platform.PlatformPermissionAssignments`), una por cuenta, con versión `xmin`. Rechaza la lista vacía (`Platform.Operator.PermissionsRequired`), una clave fuera del catálogo (`Platform.Operator.PermissionNotFound`) y una repetida (`Platform.Operator.PermissionRepeated`).
- **Lectura sin caché:** `PlatformPermissionService` lee la asignación guardada. Exige cuenta activa, indicador de operador e invitación aceptada; un indicador sin asignación no concede nada. `GET /api/me` devuelve los permisos en `effectivePermissions.platform` solo con `access=platform`.
- **Exclusividad:** probar el código o Google de un operador en una puerta pública responde `Tenancy.Access.PlatformOnly`, sin cookie pública ni espacio Personal. Registrar una empresa o una cuenta con su correo responde lo mismo, y aceptar una invitación de organización, `Invitations.Invitation.PlatformOperator`.
- **Nadie da lo que no tiene** ([ADR 0061](/decisions/0061-nadie-da-lo-que-no-tiene)): para invitar o cambiar permisos hay que tener cada permiso que se da o se quita (403 `Platform.Operator.PermissionsNotHeld`). Suspender, reactivar, dar de baja o quitar a un operador pide tener todos los suyos (403 `Platform.Operator.HasMorePermissions`). Lo decide `PlatformDelegationGuard`, que relee los permisos de quien pide dentro de la transacción. `PlatformDelegationPolicy` calcula además `grantable` en `GET /api/platform/permissions`.
- **Sobre sí mismo:** un operador no se cambia, no se quita ni actúa sobre su propia cuenta (403 `Users.User.CannotModifySelf`).
- **Último administrador:** siempre queda un operador activo con `platform.operators.manage` (409 `Platform.Operator.LastManager`). `PlatformOperatorGuard` toma el lock global de operadores antes de contar; lo usan suspender, la baja, cambiar permisos y quitar.
- **Cambiar permisos** pide `operatorVersion` (la versión de la asignación) y motivo.
- **Quitar el operador**, en una transacción: borra la asignación, el autenticador, los códigos de recuperación y los desafíos abiertos, revoca sus sesiones y desmarca la cuenta. Sus métodos de un dominio verificado pasan a ser administrados por esa organización (`LoginMethodDomainLinker`).
- **Avisos a los módulos:** quitar permisos o quitar al operador avisa a `IPlatformOperatorAccessObserver` en la misma transacción; WhatsApp suelta así los chats tomados ([WhatsApp](/features/whatsapp)).
- **Asistente y MCP:** leen Plataforma como capacidades del catálogo ([ADR 0074](/decisions/0074-ia-integral-reportes-y-mcp)). `PlatformOrganizationReadSource`, `PlatformAccountReadSource`, `PlatformRecoveryReadSource` y `PlatformSecurityReadSource` declaran cada lectura con el permiso de su pantalla; las autoriza `CapabilityInvoker`.
- **Seed:** el operador inicial recibe el catálogo completo y deja `PlatformOperatorGranted` con actor `System`. Repetir el seed conserva una asignación existente. Un indicador viejo sin asignación se repara con `PlatformPermissions.LegacyBootstrap`.

### Invitación de un operador

**Cómo se suma un operador:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Un operador invita, con los permisos que da"] -->|"Si el correo no tiene cuenta"| B["Invitación pendiente"]
  B -->|"Pasa el plazo"| C["Invitación vencida"]
  C -->|"Se reenvía"| B
  B -->|"Entra con dos factores"| D["Operador activo"]
  B -->|"Se revoca"| E["Se borra la cuenta invitada"]
  C -->|"Se revoca"| E
```

| Estado en Cuentas | Qué es | Qué puede pasar |
|---|---|---|
| `Invited` (Invitación pendiente) | identidad exclusiva con correo verificado, permisos y sin Personal | reenviar, revocar o aceptarla al entrar |
| `InvitationExpired` (Invitación vencida) | pasó `OperatorInvitationExpiresAtUtc` | reenviar o revocar; el pedido de código responde 202 y no manda nada |
| aceptada | operador activo | todas las acciones de cuenta y de operador |
| revocada | identidad borrada y anónima, correo libre | no figura en Cuentas; la ficha da 404 |

- **Vence** a los `Authentication:Invitations:LifetimeDays` días (7 de entrada), como la de una organización.
- **Se acepta** cuando el operador completa por primera vez los dos factores en Plataforma (`PlatformSignInWriter`), no con el código.
- **Mientras está pendiente:** no tiene sesiones ni permisos, y no cuenta como administrador de operadores. Suspender, cerrar sesiones, dar de baja y cambiar o quitar permisos responden 409 `Platform.Operator.InvitationPending`. Un código pedido antes del vencimiento falla como `Auth.LoginCode.Invalid`.
- **El aviso** «Invitación como operador» sale solo por correo (`PlatformOperatorInvitationNotifier`), con los permisos por nombre, el vencimiento y el botón «Ingresar». Cuentas muestra su entrega (`invitationDelivery`), derivada de la cola de salida.
- **Eventos:** `PlatformOperatorInvited`, `PlatformOperatorInvitationResent` y `PlatformOperatorInvitationRevoked`, con el diff de claves y sin el correo.

---

*Revisado el 20/12/2026.*
