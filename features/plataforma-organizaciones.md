---
title: "Organizaciones"
icon: "building"
description: "Aprobar, suspender, reactivar y cerrar una organización."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/plataforma/organizaciones) · [Recorridos de QA](/manual/pruebas/index)</Tip>

La administración de organizaciones: listado y ficha, estados y rutas, acceso a datos privados, módulos por organización, moderación de la página pública y dominios de correo. El panorama del área está en el [resumen](/features/plataforma).

## Consulta y acciones en pantalla

El nombre abre el resumen y el menú permite entrar a la ficha. En Historial y Dueños se consulta cada registro por su identidad, sin acciones de fila. Módulos distingue el origen y la vigencia de la habilitación. Las contribuciones de cada módulo conservan sus permisos. Abrir una consulta no modifica una habilitación, verifica un dominio ni publica la página. Al volver se conserva el filtro de la lista dentro de Plataforma.

## Organizaciones

- **Solo Business:** el listado, los conteos y la ficha muestran solo organizaciones; un espacio Personal o un id inexistente dan 404.
- **Búsqueda y orden:** la búsqueda (nombre, slug y contacto del Dueño) ignora acentos y mayúsculas. El orden sigue [paginado](/rules/paginado-y-busqueda).
- **Proyección global:** la lectura es `IPlatformReader`, un adaptador autorizado en `IdentityStorageAccessTests`. Lee `platform.Tenants`, `platform.TenantCounters` y el índice `identity.UserTenantAccesses`; nunca Members, Companies ni Invitations, ni saltea su RLS.
- **Contadores:** `TenantCounters` es una fila 1:1 creada por trigger. Los totales de empresas y miembros se mantienen con triggers de delta sobre las escrituras privadas y no tocan el `xmin` de `Tenants`: sumar un miembro no vuelve vieja la versión que usa un cambio de estado.
- **Dueños de la ficha:** asignaciones actuales de `TenantAdmin` con membresía activa, con su identidad, su estado y su último ingreso.
- **Contacto pendiente:** una organización creada por Plataforma sin Dueño activo muestra el correo invitado desde `platform.PendingTenantOwners`. Un trigger sobre `tenant.Invitations` lo borra al aceptar, revocar o eliminar la invitación.
- **`lastStateChange`:** fecha, acción y motivo del último `SecurityEvent` dirigido a la organización con un cambio efectivo de `status`; `null` sin evidencia.
- **Historial** (`GET /{id}/history`): solo `SecurityEvent` con `TargetTenantId`, con cursor y sin totales. No abre el alcance privado.

### Estados y rutas

**Cómo cambia de estado una organización (suspender, reactivar y cerrar no avisan):**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Se registra una organización"] -->|"Si pide aprobación"| B["Espera aprobación"]
  A -->|"Alta abierta, o la crea Plataforma"| C["Activa"]
  G["Falló el alta"] -->|"Reintenta"| C
  B -->|"Aprueba y avisa"| C
  B -->|"Rechaza y avisa, o cierra"| E["Cerrada"]
  C -->|"Suspende"| D["Suspendida"]
  D -->|"Reactiva"| C
  D -->|"Cierra"| E
```

| Acción | Ruta (`/api/platform/tenants`) | Desde → hasta | Aviso |
|---|---|---|---|
| Crear | `POST` | → Activa, con primera empresa y Dueño invitado | invitación al Dueño |
| Aprobar | `POST /{id}/approve` | Espera aprobación → Activa | `OrganizationApproved` |
| Rechazar | `POST /{id}/reject` | Espera aprobación → Cerrada | `OrganizationRejected` |
| Reintentar el alta | `POST /{id}/retry-provisioning` | Falló el alta → Activa | no |
| Suspender | `POST /{id}/suspend` | Activa → Suspendida | no |
| Reactivar | `POST /{id}/reactivate` | Suspendida → Activa | no |
| Cerrar | `POST /{id}/close` | Espera aprobación o Suspendida → Cerrada | no |

- **Contrato común:** todas piden `platform.tenants.manage` e Idempotency-Key, y responden 200 con `VersionResponse` (la creación, 201).
- **Motivo y versión:** aprobar, rechazar, suspender, reactivar y cerrar piden motivo y versión. Reintentar pide solo la versión y registra el motivo fijo «Reintentar el alta».
- **Errores:** una transición inválida da 409 `Tenancy.Tenant.InvalidTransition`, y una versión vieja, 409 `General.ConcurrencyConflict`.
- **Una organización activa no se cierra directamente:** se suspende primero (`Tenant.Close`).
- **Alta de organizaciones** (`PlatformSettings.BusinessSignup`):
  - `Open`: la organización nueva queda Activa.
  - `RequiresApproval`: queda en Espera aprobación hasta que un operador la aprueba o la rechaza.
  - `Closed`: solo la crea Plataforma.
- **Crear** (`PlatformTenantCreator`) recibe nombre, primera empresa, correo del Dueño, cultura y zona. El slug sale del nombre (`PlatformTenantSlugResolver`); ante colisión, reserva o nombre inválido usa `org-{operationId}`. No crea identidad: el miembro queda invitado y, al aceptar, recibe Dueño y Administrador de la primera empresa.
- **Aprobar y reintentar** reutilizan `TenantProvisioner`, que completa roles, configuración y asignaciones faltantes. Reintentar puede recuperar al registrante autoservicio activo. Si no identifica a un responsable, devuelve 409 y la organización sigue en Falló el alta.
- **Efectos de suspender o cerrar:** revocan solo los tokens de esa organización; la caché de estado se invalida después del commit. La identidad y el acceso Personal de sus miembros siguen. Sus [difusiones de WhatsApp](/features/whatsapp-plantillas-y-difusiones#difusiones) dejan de salir, y al reactivarla siguen solas las que están dentro del plazo.
- **Destinatarios de los avisos** (`PlatformTenantNotifier`): solo Dueños con identidad y membresía activas. Se usa su principal verificado si tiene canal y no lo administra otra organización; si no, otro método verificado. Al aprobar entra también el Dueño recién preparado en esa misma transacción.
- **Contenido y canal de los avisos:** nunca llevan el motivo interno y salen por la cola junto con el cambio. Con WhatsApp prendido, también por teléfono ([ADR 0049](/decisions/0049-precisiones-whatsapp-y-asistente)).

### Acceso a datos privados

**Cómo entra Plataforma a los datos privados de una organización:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["El operador pide algo que toca los datos de la organización"] --> B["Se comprueba su permiso y que haya un motivo"]
  B -->|"No cumple"| C["Se rechaza y no entra"]
  B -->|"Cumple"| D["Primero se anota la entrada en la auditoría"]
  D --> E["Se abre el acceso a esa organización"]
  E --> F["Se hace la acción y se cierra el acceso"]
  F -->|"Si la acción falla"| G["La anotación de entrada queda igual"]
```

- **Rutas que entran:** módulos (escritura), dominios y página pública leen o escriben datos de la organización bajo su RLS.
- **Orden:** `PlatformScopeAccessService` valida el acceso, el permiso guardado y el motivo, y confirma primero el `SecurityEvent` de entrada en su propia transacción. Después, `PlatformActionGuard` entra con `ITenantScope.Enter`, sin transacción abierta, y restaura el alcance al terminar ([Aislar organizaciones](/rules/multitenancy)).
- **Una falla posterior** conserva el registro de entrada.

### Módulos por organización

**Cómo se prende o se apaga un módulo en una organización:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Plataforma prende o apaga un módulo, con motivo"] --> B["Se comprueba el módulo y la versión"]
  B -->|"Otro la cambió antes"| C["Responde 409 y no cambia nada"]
  B -->|"Está bien"| D["Se guarda y queda en la auditoría"]
  D --> E["El módulo se entera en el mismo guardado"]
  E -->|"Quedó apagado"| F["Sus rutas responden 404"]
  E -->|"Se prendió"| G["Retoma lo que tenía pendiente"]
```

- **Catálogo:** cada módulo instalado declara su clave, su alcance (Consumer, Business o Both) y si arranca prendido con `IFeatureDefinitionContributor`. `Domain/Features/Features.All` queda vacío.

| Clave | Alcance | De entrada |
|---|---|---|
| `assistant` | Both | apagado |
| `whatsapp` | Both | apagado |
| `forms` | Business | apagado |
| `integrations` | Business | apagado |

- **Filas** ([ADR 0069](/decisions/0069-modulos-y-suscripciones)): `platform.TenantFeatures` guarda una fila por espacio, clave y origen, con vencimiento y versión `xmin`. Plataforma edita Manual y Trial. `Approved` se guarda al aprobar un pedido de la organización. `Subscription` queda para la entrega de cobro. Plan solo se lee de filas viejas.
- **Cuándo está prendido:** si alguna fila está vigente (`TenantFeatureRow.IsModuleEnabled`); sin filas, vale el valor de entrada. En el instante exacto del vencimiento ya está apagado.
- **Lectura** (`GET /{id}/features`, `platform.tenants.read`): solo módulos compatibles con Business. `on` y `endsOn` reúnen las vías vigentes. `rows` muestra el origen, la vigencia y las fechas de cada vía. El inicio es el día del operador cuando se habilitó, si se conoce. El fin es el último día civil en la organización. La consulta no entra en ella. `can` está vacío para quien solo lee. Con la organización suspendida o cerrada solo se permite apagar.
- **Edición** (`PUT /{id}/features/{featureKey}`, `platform.tenants.manage`): pide motivo y versión (0 si no hay fila), sin Idempotency-Key. Para apagar o fijar una fecha si hay una aprobación vigente, exige además `approvedVersion` y termina esa vía en el mismo guardado. Una versión ausente o vieja de la aprobación da 409. Prender sin fecha mantiene la aprobación. Una suscripción nunca se edita desde la ficha. El cambio invalida la versión de cualquier pedido pendiente del mismo módulo para que quien lo vaya a resolver vuelva a leerlo.
- **Decisiones** (`platform.modules.manage` y confirmación reciente). Se autoriza el ingreso a la organización con el motivo antes de abrir la transacción. Aprobar exige una oferta vigente y una organización activa. Se acepta hoy o un día posterior en la zona de la organización y nunca se acorta una habilitación. Rechazar sigue disponible al retirar la oferta o suspender la organización. La auditoría de la organización conserva el resultado, el módulo, la fecha y el motivo público. El motivo interno queda en Plataforma. Cerrar la organización cancela los pendientes dentro del mismo guardado.
- **Fecha de la prueba:** `expiresOn` es una fecha civil. El fin exclusivo de ese día, en la zona de la organización, se convierte a UTC con `ITimeZoneService.GetDayRangeUtc`. Se guardan las dos.
- **Al prender, apagar o mover el vencimiento:** `IModuleActivationObserver` se entera en la misma transacción. Con eso el módulo encola lo que tenía pendiente o vuelve a agendar lo que dependía de esa fecha.
- **Al reactivar una organización o cargar el correo de soporte:** `INoticeRecipientObserver` despierta, en la misma transacción, los avisos de los módulos que esperaban a quién mandárselos.
- **Errores:** `Features.Module.InvalidKey`, `Features.Module.InvalidSource`, `Features.Module.ExpiryRequired`, `Features.Module.InvalidExpiry` (campo `expiresOn`), `Features.Module.InvalidScope` y 404 `Features.Module.NotFound`.
- **Gate:** con el módulo apagado, sus rutas responden 404 antes de mirar permisos. `GET /api/me` trae en `features` solo las claves efectivas del acceso activo ([Módulos por organización](/rules/modulos-habilitados)).

### Página pública: moderación

**Cómo modera Plataforma una página pública:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Plataforma despublica la página, con motivo"] --> B["Sale de línea, se bloquea y se avisa a los Dueños"]
  B --> C["La organización no puede publicarla"]
  C -->|"Plataforma lo permite"| D["Se quita el bloqueo y se avisa a los Dueños"]
  D --> E["La organización publica su borrador cuando quiere"]
```

- **Lectura:** `GET /{id}/public-site` (`platform.tenants.manage`) devuelve solo nombre, slug, versión y `publishedAtUtc`; nunca contenido, logo ni contacto.
- **Escritura:** `POST …/unpublish` y `POST …/allow-publish` piden motivo (`PublicSite.PublicPage.BlockReasonRequired`), versión e Idempotency-Key, y responden 200 con la versión de la página.
- **Despublicar** deja el borrador bloqueado, con operador, fecha y motivo; la organización no puede publicar mientras siga el bloqueo. Avisa a los Dueños activos con `PublicPageModerated`.
- **Permitir publicar** quita el bloqueo y conserva el borrador hasta que la organización lo publique.
- El resto de la página está en [Sitio público](/features/sitio-publico).

### Dominios de correo

- **Listado:** `GET /{id}/domains/paged` (`platform.tenants.manage`) trae los dominios pendientes y verificados, con su desafío TXT. La ruta sin paginar sigue, obsoleta y acotada a la primera página.
- **Verificar:** `POST /{id}/domains/{domain}/verify` (Idempotency-Key) consulta el TXT fuera de la transacción y vincula a la organización los métodos verificados de ese dominio. Errores: 503 `Settings.TenantDomain.DnsUnavailable`, 409 `Settings.TenantDomain.TxtNotFound` y 409 `Settings.TenantDomain.AlreadyVerified`.
- **Quitar:** `DELETE /{id}/domains/{domain}`, con motivo y versión en el cuerpo, detiene las vinculaciones futuras. Los métodos ya vinculados siguen administrados, así un exmiembro no vuelve a entrar con ese correo. La regla de los correos administrados está en [Organizaciones](/features/organizaciones).

---

*Revisado el 20/12/2026.*
