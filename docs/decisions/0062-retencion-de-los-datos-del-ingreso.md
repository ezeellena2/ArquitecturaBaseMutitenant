# ADR 0062 · Retención de los datos del ingreso

**Estado:** aceptada por el usuario el 2026-11-18 (pregunta 17 del traspaso 15), con los plazos de ArquitecturaBase. Toma la N16 y la N31 de allá (traspaso 14, `02-nucleo.md` §5), sin su rol que saltea el aislamiento. Programada en la base de la 12, segunda parte (B2): `IdentityRetentionWorker` e `InvitationRetentionWorker`, con `PersonalDataPurgeTests`; los plazos pasan a la configuración con la B18. Nada de ArquitecturaBase pasó todavía su prueba integral.

**Enmienda del 2026-11-23** (decisión 272 de la [hoja de ruta de formularios](../plans/2026-10-12-formularios-dinamicos-hoja-de-ruta.md)): los plazos de los ingresos, los códigos y las invitaciones pasan a la configuración de Plataforma, en «Privacidad y retención», con estos valores por defecto y su mínimo y su máximo (ingresos de 1 a 120 meses, códigos de 1 a 3650 días, invitaciones de 7 a 3650 días), y se leen en cada pasada. Los de OpenIddict quedan en el código.

**Enmienda del 2026-11-30** (`KAN-63`): `platform.OutboxMessages` se purga físicamente a los 30 días de `COALESCE("SentAtUtc", "CreatedAtUtc")` sobre filas terminadas (`Sent`, `Cancelled`, `Uncertain`, o `Failed` sin reintento ni lease), excluyendo siempre invitaciones pendientes (`identity.LoginInvitations` y las activas de operador en `identity.AspNetUsers`) y consolidando antes el estado final en chats y difusiones de Plataforma y de cada organización (`ITenantScope`). `identity.WhatsAppMessages` pasa de borrar solo el texto a borrarse físicamente a los 90 días con consolidación previa equivalente; solo las filas terminadas (sin próximo intento ni lease), y las que la cola todavía tiene que procesar pierden el texto. `mt_app` no tiene `DELETE` sobre `platform.OutboxMessages`: borra solo con `platform.purge_outbox_messages` (`SECURITY DEFINER`), que vuelve a exigir que cada fila sea terminada, vencida y sin una invitación pendiente.

## Contexto

Hoy nada borra:
- los códigos de ingreso (`identity.LoginCodes`);
- los ingresos (`identity.LoginAudits`);
- las autorizaciones y los tokens de OpenIddict;
- las invitaciones cerradas de cada organización.

Cada código que pide cualquier persona, y cada token vencido, queda para siempre. El multitenant ya purga otras tablas: `identity.WhatsAppMessages` a los 90 días, los avisos leídos a los 90, la idempotencia, los contadores de cuotas, el outbox a los 30 días y el Asistente.

En ArquitecturaBase el worker de retención corre sin una organización y con un rol que saltea RLS. Acá eso choca con la [0010](README.md) y con la prueba del E10 de que `mt_app` no tiene bypass.

## Decisión

1. **Plazos:**
   - los códigos de ingreso se borran a los 30 días;
   - los ingresos (`LoginAudits`), a los 12 meses, salvo el último de cada cuenta. Acá no guardan IP ni navegador ([identidad](../features/identidad.md));
   - las autorizaciones y los tokens de OpenIddict, a los 14 días de vencidos o revocados;
   - las invitaciones, a los 30 días de cerradas (aceptadas, revocadas o vencidas), salvo la última de cada destino en cada organización. Una pendiente nunca se borra.
2. **Sin saltear el aislamiento.** Lo global de `identity` (códigos, ingresos y OpenIddict) se purga en un scope global, como los demás workers de identidad. Las invitaciones, que son privadas de cada organización, se purgan con `TenantJobRunner`, una organización por vez, como `InvitationExpiryWorker`. No hay un rol que saltee RLS.
3. **Por lotes,** en transacciones cortas, con los índices que la purga necesite para no recorrer la tabla entera (los parciales de la N31). Sigue la regla de los workers periódicos entre copias de [backend.md](../architecture/backend.md). El log de una purga dice cuántas filas borró y, si falla, solo el tipo de la excepción ([logs](../rules/logs.md)).
4. **Cada tabla con datos personales nombra quién la purga,** o por qué se conserva. Un test lo exige, como `DataClassificationTests`.
5. **Lo que no se purga:**
   - la auditoría y los `SecurityEvent`, que son append-only ([0015](README.md));
   - las aceptaciones legales, que son la prueba (al eliminar la cuenta pierden solo la IP y el navegador);
   - la identidad anonimizada de una cuenta eliminada ([0035](0035-baja-de-cuenta.md)).
6. **La auditoría de Plataforma,** que muestra los ingresos, dice que se conservan doce meses.

## Consecuencias

- Un worker nuevo, o dos (uno global y otro por organización), heredado de `PeriodicWorker`.
- Antes de borrar invitaciones, quien programa revisa que la auditoría de la organización siga nombrando bien a quien no tiene nombre: hoy lo nombra por el correo de su invitación ([organizaciones](../features/organizaciones.md#presentación-de-auditoría-de-organización)). La proyección `identity.LoginInvitations` sigue a su invitación. **Cómo quedó (B2):** se conserva también la última de cada persona invitada (se borra la que tiene otra más nueva de la misma persona al mismo destino), y la revocación o el vencimiento de una invitación ya purgada toman a la persona del alta de esa invitación en la auditoría (`IX_AuditEntries_InvitationCreated`). Una revocada que ya estaba vencida espera a que su vencimiento quede registrado. La purga recorre todas las organizaciones, también las suspendidas y las cerradas (`TenantJobRunner.RunBusinessesAsync`): la retención no depende de que estén activas.
- La auditoría de Plataforma muestra como mucho un año de ingresos.

## Alternativas descartadas

- **Un rol de base de datos que saltee RLS,** como en ArquitecturaBase: rompe la 0010.
- **Guardar los ingresos más de un año:** el usuario eligió los plazos de ArquitecturaBase.
- **Dejarlo para antes de producción:** las tablas crecen desde el primer día, con datos de todas las organizaciones.
