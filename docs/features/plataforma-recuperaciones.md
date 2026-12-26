# Recuperaciones

**Revisado:** 2026-12-13

La recuperación de una cuenta: el pedido público de la persona, sin sesión, y su revisión por un operador. El panorama del área está en el [resumen](plataforma.md).

## Recuperar mi cuenta: pedido público

Las pantallas y los pasos de la persona están en [Identidad](identidad.md) y en el manual [Recuperar tu cuenta](../manual/identidad/recuperar-tu-cuenta.mdx). Acá va el contrato, porque el pedido (`AccountRecoveryRequest`) es de Plataforma.

**Cómo se recupera una cuenta:**

```mermaid
flowchart TD
  A["La persona escribe su correo o teléfono de antes"] -->|"No hay cuenta"| B["Se le dice y no sigue"]
  A -->|"Hay cuenta"| C["Prueba con un código un método nuevo y libre"]
  C --> D["Queda el pedido pendiente y salen los avisos"]
  D --> E["Un operador lo revisa"]
  E -->|"Aprueba"| F["El método nuevo queda como principal y se avisa"]
  E -->|"Rechaza"| G["La cuenta queda como estaba y se avisa"]
```

| Paso | Ruta | Responde | Errores de campo |
|---|---|---|---|
| Comprobar el método de antes | `POST /api/account-recovery/preview` | 204 | 400 `Platform.AccountRecovery.AccountNotFound` / `PhoneAccountNotFound` |
| Pedir el código al método nuevo | `POST /api/account-recovery/code` | 202 | 400 `Platform.AccountRecovery.MethodInUse` / `PhoneMethodInUse` |
| Verificar el código | `POST /api/account-recovery/verify` | 204 | los del código de ingreso |
| Registrar el pedido | `POST /api/account-recovery` | 202 | los anteriores y `Platform.AccountRecovery.VerificationRequired` |

- **Sin sesión ([ADR 0043](../decisions/0043-las-pantallas-dicen-si-hay-cuenta.md)):** las rutas son anónimas y nunca entregan una sesión.
- **Preview** no escribe ni lleva Idempotency-Key; los otros tres pasos la llevan. Todos usan las cuotas por IP del ingreso.
- **Nonce:** el método nuevo se liga a un nonce del navegador (32 bytes; la base guarda su hash). Otro nonce responde como un código inexistente.
- **Registrar** revalida, bajo locks, que el método de antes siga siendo de la misma cuenta y que el nuevo siga libre. Crea un pedido Pending por código y avisa «Recibimos tu pedido» al destino nuevo.
- **Aviso a la cuenta** «Alguien pidió recuperar tu cuenta»: sale por la cola con el mensaje `NotifyAccountRecovery`, que consume `AccountRecoveryNoticeService`. Si quedó pendiente, lo recupera la red de seguridad (`AccountRecoverySafetyNetParticipant`). La marca técnica va en `platform.AccountRecoveryNotices`, sin cambiar la versión del pedido.
- **Datos en claro:** el método de antes y el nuevo se guardan como en `identity.LoginMethods`, porque la bandeja busca por ellos y aprobar crea el método. Nunca van a logs ni a la auditoría.

## Recuperaciones: revisión

- **Rutas:** `GET /api/platform/recoveries/paged` y `/filter-counts`, y `POST /{id}/approve` y `/reject`, con `platform.recoveries.manage`. Las decisiones piden motivo, versión e Idempotency-Key, y responden 200 con la versión del pedido.
- **Aprobar exige:**
  - una cuenta encontrada (si no, 409 `Platform.AccountRecovery.NoAccount`: solo se rechaza);
  - que no sea de un operador (409 `Platform.AccountRecovery.OperatorAccount`);
  - un destino todavía libre y admitido. Si ya es de la misma cuenta, 409 `Platform.AccountRecovery.MethodAlreadyOnAccount`; si es de otra, 409 `Platform.AccountRecovery.MethodInUse`. El pedido sigue pendiente, sin cambios.
- **Efecto de aprobar:** suma el método nuevo verificado como principal y conserva los demás; Email respeta los dominios verificados. Nunca emite una sesión. Avisa `RecoveryApproved` al destino nuevo y `LoginMethodChanged` a los otros métodos ([ADR 0033](../decisions/0033-metodos-de-ingreso.md)).
- **Efecto de rechazar:** conserva los métodos y avisa `RecoveryRejected` al destino nuevo.
- **Registro:** cada decisión guarda quién, cuándo y el motivo, y deja `AccountRecoveryApproved` o `AccountRecoveryRejected`. El motivo no va en los avisos.
- **Concurrencia:** un pedido resuelto da 409 `Platform.AccountRecovery.AlreadyResolved`, y dos decisiones con la misma versión, 409 `General.ConcurrencyConflict`.
- **Al borrar una cuenta,** sus pedidos se borran con ella.
