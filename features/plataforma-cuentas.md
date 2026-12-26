---
title: "Cuentas"
icon: "users"
description: "Qué ve y qué puede hacer un operador con la cuenta de una persona."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/plataforma/cuentas) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Las cuentas vistas desde Plataforma: listado, ficha, estados y las acciones de suspender, reactivar, cerrar sesiones y dar de baja. El panorama del área está en el [resumen](/features/plataforma).

## Consulta y acciones en pantalla

Cuentas y el filtro de operadores comparten la misma lista. El nombre abre un detalle breve con una lectura individual. Desde el detalle se abre la ficha completa. Las acciones de la fila dependen de los permisos, el tipo de cuenta y su estado. La consulta conserva el enmascaramiento del servidor. Volver a Cuentas recupera la búsqueda y los filtros del mismo acceso.

## Cuentas

- **Lectura:** `GET /api/platform/accounts/paged`, `/filter-counts` y `/{id}` piden `platform.accounts.read`. Leen la identidad global, sus métodos, el índice de accesos y los ingresos (`PlatformAccountReader`), sin consultar Members ni Invitations.
- **Estado** (`state`): Active, Suspended, NeedsRecovery, PendingDeletion, Deleted, Invited o InvitationExpired.
  - NeedsRecovery: una cuenta activa sin ningún método verificado que sirva para ingresar (`LoginMethodAvailabilityPolicy`).
  - Prioridad: los otros estados le ganan; una suspendida sin métodos queda Suspended.
- **Tipo** (`kind`): Person u Operator.
- **Búsqueda:** por nombre y por los métodos de ingreso; nunca se registra el texto buscado.
- **Listado:** la fila trae el correo principal completo, el teléfono principal tapado (`maskedPrimaryPhone`), los perfiles, el último ingreso y la invitación de operador. No expone la versión de la cuenta.
- **Ficha:**
  - métodos tapados con `PersonalDataMask`, con su organización administradora y si sirven para ingresar (`canSignIn`);
  - organizaciones del índice global, con rol, estado y fin de la membresía;
  - baja programada;
  - `soleOwnerOrganizations` y `lastStateChange`;
  - para un operador, sus permisos y `operatorVersion`.
- **Ficha de una cuenta inexistente:** 404 `Users.User.NotFound`.
- **Historial de seguridad** de la ficha: la Auditoría filtrada por `accountId`, solo con `platform.audit.read`.

### Suspender, reactivar, cerrar sesiones y dar de baja

**Cómo cambia de estado una cuenta:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Activa"] -->|"Plataforma suspende"| B["Suspendida"]
  B -->|"Plataforma reactiva"| A
  A -->|"La persona o Plataforma"| C["Por borrar"]
  C -->|"La persona cancela"| A
  B -->|"Plataforma da de baja"| D["Suspendida, con fecha de borrado"]
  D -->|"Plataforma reactiva"| C
  C -->|"Pasa el plazo"| E["Borrada"]
  D -->|"Pasa el plazo"| E
```

| Acción | Ruta (`/api/platform/accounts/{id}`) | Regla de estado | Evento |
|---|---|---|---|
| Suspender | `POST /suspend` | solo una cuenta activa | `AccountSuspended` |
| Reactivar | `POST /reactivate` | solo una suspendida; vuelve a activa o, con baja programada, a por borrar | `AccountReactivated` |
| Cerrar sesiones | `POST /revoke-sessions` | no cambia el estado | `AccountSessionsRevoked` |
| Dar de baja | `POST /deletion` | activa o suspendida, sin baja programada | `AccountDeletionRequested` |

- **Contrato:** las cuatro piden `platform.accounts.manage`, motivo e Idempotency-Key.
- **Sin versión:** la fila de la cuenta cambia con cada ingreso, y comparar su `xmin` daría un 409 falso. Las protege el estado: toman el lock de la cuenta, releen y aplican la regla.
- **Choques:** dos pedidos a la vez dejan uno solo con efecto; el otro recibe 409 `Users.User.InvalidTransition` o `Legal.AccountDeletion.AlreadyPending`. Cerrar sesiones dos veces no choca.
- **Las que sí llevan versión:** permisos de operador y recuperaciones.
- **Suspender y cerrar sesiones** renuevan el sello de seguridad y revocan todos los tokens, como persona y en sus organizaciones; no avisan a la persona.
- **Observadores de la suspensión:** `IPlatformOperatorAccessObserver` en la transacción, si es operador, e `IAccountSuspensionObserver` después del commit, por cada organización.
- **La baja por Plataforma** usa el mismo `AccountDeletionScheduler` que la de la persona ([ADR 0035](/decisions/0035-baja-de-cuenta), [Identidad](/features/identidad)). No acorta la gracia y Plataforma no puede cancelarla.
- **Baja de una cuenta activa:** pasa a por borrar y la persona la cancela ingresando.
- **Baja de una cuenta suspendida:** sigue suspendida con la fecha y no puede cancelarla.
- **Aviso de la baja:** sale por todos los métodos con canal, sin el motivo interno: `DeletionRequestedByPlatform`, o `DeletionRequestedSuspended` para una cuenta suspendida.
- **Bloqueos de la baja:** el último operador con `platform.operators.manage` y el único Dueño activo de una organización no cerrada (409 `Legal.AccountDeletion.LastAdmin`, `LastTenantAdminGuard`).

---

*Revisado el 20/12/2026.*
