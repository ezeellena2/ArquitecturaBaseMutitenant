---
title: "Multitenancy: accesos B2C y B2B, y las tres clases de datos"
sidebarTitle: "Aislar organizaciones"
icon: "building-2"
---

<Info>
**Regla:** una persona tiene **una** cuenta con **dos accesos que no se mezclan**: como persona (`access=consumer`) y como empresa (`access=business`). La organización sale **solo** del claim `tenant_id` del acceso activo, y todo dato es **privado**, **público** o **compartido**, cada clase con su esquema, su filtro y su política RLS (la seguridad por fila de PostgreSQL).
</Info>

**Cómo se clasifica un dato antes de crear su tabla:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Dato nuevo de una persona o una organización"] --> B["¿Lo usan la persona y la organización?"]
  B -->|"Sí"| C["Compartido: lo ven esas dos partes"]
  B -->|"No"| D["¿La organización lo publica en su sitio?"]
  D -->|"Sí"| E["Público: el sitio muestra solo lo publicado"]
  D -->|"No"| F["Privado: queda dentro de su dueño"]
```

## Cómo se hace
1. **Declarar el acceso de la ruta:** `[Access(Consumer)]` para lo de las personas, `[Access(Business)]` más un permiso para administrar una organización y `[Access(Platform)]` para el backoffice ([Permisos](/rules/permisos)). A todo lo de empresa lo frena además `TenantAvailabilityFilter` si la organización está en mantenimiento, sin su base o con una sesión de antes (E10-H).
2. **Lo público:** `[PublicSite][AllowAnonymous]`, solo si responde en el subdominio de una organización publicada (`PublicSiteController`). Lo anónimo del dominio principal lleva solo `[AllowAnonymous]`, y su controller va en la lista de `AccessDeclarationTests`.
3. **Clasificar el dato:**
   - privado: `: Entity, ITenantOwned`, esquema `tenant` y `migrationBuilder.EnableTenantRls(Schemas.Tenant, "<Tabla>")`;
   - público: `IPublishedByBusiness` (`BusinessTenantId`, `IsPublished`), esquema `public_site` y `EnablePublicRls`; se lee con `IPublicSiteContext`, que trae solo lo publicado;
   - compartido: `IConsumerBusinessShared` (`ConsumerTenantId` es el espacio personal y `BusinessTenantId`, la organización), esquema `engagement` y `EnablePartiesRls`. Guarda una **copia** de lo que la otra parte necesita ver.
4. **Entrar a una organización sin pedido** (Plataforma, consumidores y altas): `using (tenantScope.Enter(tenantId)) { … }`, después de autorizar y antes de abrir la conexión o el límite transaccional, porque `TenantContext` rechaza las dos cosas. En Plataforma, además, con motivo y con el `SecurityEvent` registrado antes (`PlatformActionGuard`). Un trabajo de fondo entra con `TenantJobRunner` ([Trabajos de fondo](/rules/trabajos-de-fondo)).
5. **Caché y locks:** `CacheKeys.Tenant(…)`, `PublicSite(…)`, `User(…)` y `Platform(…)` dan las claves `t:`, `s:`, `u:` y `p:`. `AdvisoryLockKeys.For(tenantId, recurso, id)` se toma dentro del límite; en un recurso compartido, lock de fila.
### Período de membresía
- Al entrar, `Member.Activate` genera un `PeriodId`. Una suspensión de la persona o de la organización conserva el período. Al quitar a la persona o dar de baja su cuenta, `Member.Remove` lo vacía. Si vuelve, conserva el miembro y la primera fecha de ingreso, pero recibe otro período. Quien nunca aceptó sigue sin período.
- Guardá los datos privados de cada nueva función de una persona en una organización con el período vigente (`PeriodId` o `MembershipPeriodId`). El período queda en el servidor, fuera de la auditoría y la exportación personal. No otorga permisos. Antes de mostrar, ejecutar o entregar, revalidá los accesos y comprobá que el período siga activo en esa organización. Si falta o cambió, descartá el trabajo. Si está suspendido, no envíes avisos.
- Para una cuenta usá `IMemberReader.FindByUserIdAsync`. Para varias, `ListByPeriodIdsAsync` recibe hasta 500 períodos por consulta y devuelve los activos y los suspendidos con su estado. La base operativa guarda el valor sin clave foránea a la central.
- Antes de quitar al miembro, guardá el período para pasarlo en `MembershipEndContext` dentro de la misma transacción. Cada tabla que lo copia declara en `MembershipPeriodContractTests` su `IMembershipEndParticipant` registrado. Probá que limpie solo lo que corresponde a la salida. Las tablas del núcleo con período declaran su retención en `PersonalDataPurgeTests` y las de los módulos en `TableRetention.txt`. [Cómo sumar otra área](/guides/agregar-un-area#cuando-el-área-guarda-datos-privados-de-una-membresía).
- **Despliegue inicial.** Una versión anterior puede activar sin período o dejarlo al quitar a alguien. Antes de la primera función que dependa de él, retirala y repetí el reparto de `MembershipPeriodBackfill` en todas las organizaciones. Recién entonces exigí que solo activos y suspendidos tengan período y que todos ellos lo tengan, en dos pasos (`NOT VALID` y `VALIDATE`, [migración](/guides/migracion)).
### Datos compartidos
- Cada cambio de estado pasa por `PartyPolicy`. Desde `Domain`, el método de la entidad llama a `PartyPolicy.Require(entity, activeTenantKind, activeTenantId, Party.Consumer|Party.Business)` con lo que le pasa el servicio (`Deal.Transition`); desde Application, a `ActivePartyPolicy.Require`, que lo toma de `ITenantContext`.
- La parte activa sale de la clase del acceso: nunca la declara quien llama. Una parte equivocada recibe 403 `Tenancy.Party.NotAllowed`, y un tercero, 404 antes de cambiar nada.
- Una creación desde el sitio lleva `[PublicSite][Access(Consumer)][Idempotent]`: la contraparte sale del contexto público, nunca del cuerpo, y el interceptor conserva el espacio personal del token. La copia personal lleva `[NotAudited]` y `ReplaceConsumerCopy()`; su retención legal está en [Personal](/features/personal).
### Cuándo cambia algo
- `Enter(tenantId)` deja `TenantKind` en `null`. Para datos públicos o compartidos sin pedido, un alcance nuevo compara la clase con la de la base y usa `ITenantAccessInitializer.SetFromAccess(tenantId, TenantKind.Business)` o `ITenantScope.Enter(tenantId, kind)`. Solo pueden hacerlo las clases de `TenantScopeUsageTests`. El actor de ejecución (`IExecutionActorScope.Enter`) también fija la organización y sigue el paso 4.
- **La conexión del contexto no se abre a mano:** `TenantConnectionInterceptor` fija `app.tenant_id` al abrirla, y una conexión abierta adentro de un alcance que sigue abierta afuera conservaría la organización de adentro. EF la abre en cada consulta y la transacción la retiene; `IdempotencyStore` usa una conexión propia.
- **Trigger de columnas:** `prevent_tenant_change` recibe los nombres como literales sin comillas dobles (`'TenantId'`). Al corregir un helper de RLS, una migración nueva recrea los triggers ya instalados.
- **Seed de Development:** los mismos datos globales que Production, sin membresías, espacios ni organizaciones; el E2E arma los suyos en otra base. Una persona nunca crea una organización: el alta es «Registrá tu empresa» (`BusinessSignupService`).

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Leer la organización de un header, del cuerpo o de la query, o autorizar datos privados por el subdominio | lo elige el cliente | la revisión; `RouteIsolationMatrixTests` ve el efecto |
| Asignar o cambiar `TenantId`, `BusinessTenantId` o `ConsumerTenantId` a mano | los sella el interceptor | `TenantColumnsImmutabilityTests` (trigger de la base) |
| `IgnoreQueryFilters` sin una lista literal no vacía de los filtros permitidos abajo | puede desactivar el aislamiento | el [arnés de reglas](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/arneses/README.md#reglas-del-cambio) revisa las llamadas modificadas. `QueryFilterBypassTests` comprueba las llamadas compiladas |
| Una entidad sin clase, esquema o filtro | queda fuera de RLS | `DataClassificationTests` |
| `Enter`, `SetFromAccess` o abrir la conexión del contexto fuera de las clases declaradas | la organización quedaría mal fijada | `TenantScopeUsageTests` |
| Una ruta sin `[Access]` ni `[PublicSite]`, o `[PublicSite]` con Business o Platform | el acceso queda ambiguo | `AccessDeclarationTests` |
| `[IgnoresTenantAvailability]` fuera de `GET /api/me` | tocaría datos que se están moviendo | `AccessDeclarationTests` |
| `[PublicSite]` en el dominio principal (el directorio es `[AllowAnonymous]`) | lo público responde solo en un subdominio publicado | `RouteIsolationMatrixTests` |
| Que una empresa lea la cuenta o el espacio personal de una persona, o 403 por un recurso ajeno | solo ve la copia compartida; el 403 revela que existe | `RouteIsolationMatrixTests` |
| Elegir el tenant activo con un segmento o parámetro de ruta | el alcance privado sale del claim. Plataforma puede identificar la organización que administra | el arnés informa una sola vez bajo [Rutas y contratos](/rules/api-http). Las pruebas de aislamiento comprueban el alcance efectivo |

| Excepción | Dónde | Motivo |
|---|---|---|
| `IgnoreQueryFilters(["Tenant"])` | `LoginInvitationRepository` | al ingresar con un código, quien probó su correo toma sus invitaciones pendientes de varias organizaciones; RLS sigue limitando a las de ese destino |
| `IgnoreQueryFilters(["SoftDelete"])` | fuera de `LoginInvitationRepository` | ver lo borrado sin quitar el aislamiento ([Entidades y tablas](/rules/persistencia-ef)) |

## Copiá de
- Dato privado: `Domain/Authorization/Role.cs`, `Domain/Invitations/Invitation.cs` y `Infrastructure/Persistence/Configurations/Tenant/InvitationConfiguration.cs`.
- Datos públicos y compartidos en `TestFeatures/Isolation/Poster.cs` y `Deal.cs`. Para el sitio público, `Api/Tenancy/PublicSiteResolutionMiddleware.cs` e `Infrastructure/Persistence/Readers/PublicSiteReader.cs`.

## Lo verifica
- `MembershipPeriodContractTests` controla la exclusión de la API y la auditoría del miembro, la limpieza en origen y el participante registrado por cada tabla con copia. `PersonalDataPurgeTests` y `TableRetentionTests` controlan la declaración única de retención. `MembershipPeriodTests` y `MembershipPeriodMigrationTests` prueban las transiciones, el aislamiento y el reparto. Cada área prueba el alcance real de su limpieza y la revalidación al usar el período.
- `DataClassificationTests` controla clase, esquema y filtro de cada entidad. `QueryFilterBypassTests` limita las excepciones al aislamiento.
- `TenantScopeUsageTests` limita quién entra a un alcance, fija su clase o abre la conexión del contexto. `AccessDeclarationTests` controla el acceso declarado y la lista cerrada de acciones anónimas.
- `TenantContextTests` y `TenantConnectionTests`: entrar con la conexión o la transacción abiertas se rechaza, y la conexión siguiente lleva la organización del alcance.
- Antes de cambiar la imagen de PostgreSQL, verificá el [parche de aislamiento](/despliegue/base-de-datos). `imagenes.test.mjs` exige la misma versión en desarrollo, pruebas y guía. `RouteIsolationMatrixTests`: en toda ruta, lo ajeno da 404 igual que un identificador inventado, sin devolver ni cambiar nada. `TenantAvailabilityTests` y `TenantRevisionTests`: el mantenimiento no se nota desde afuera, no gasta claves y una sesión de antes no guarda.

## Detalle
[architecture/multitenancy.md](/architecture/multitenancy) · [Permisos](/rules/permisos) · [Rutas y contratos](/rules/api-http)
