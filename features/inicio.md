---
title: "Inicio de la organización"
icon: "house"
description: "De dónde salen las tarjetas y «Para resolver»."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/identidad/inicio) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Lo primero que ve un miembro al entrar a `/org`: arriba, una tarjeta por área con un dato real; abajo, «Para resolver», lo que pide una acción y quien mira puede resolver. La decisión está en la [ADR 0040](/decisions/0040-para-resolver). Cómo se usa: [Tu inicio](/manual/identidad/inicio).

## Conducta

**Cómo se arma «Para resolver»:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["La persona entra al Inicio"]
  A -->|"Con roles de organización"| B["Ve las tarjetas de sus áreas"]
  A -->|"Sin esos roles"| C["Ve «Tus empresas»"]
  B --> D["Cada área aporta lo que está pendiente"]
  C --> D
  D --> E["Se releen los permisos y sale lo que ya no puede"]
  E --> F["Se ordena: primero lo urgente, después lo más viejo"]
```

- `GET /api/home` (`HomeController`, `[Access(Business)]`, sin permiso propio) lo arma `HomeService` en un solo pedido de lectura. No hay tabla: nada se guarda ni se descarta, y una fila se va sola cuando cambia su estado.
- **Dos vistas,** elegidas con los permisos de los roles de la organización asignados (`BusinessPermissions.Assigned`, en la misma lectura de `GetBusinessPermissionsAsync`):
  - con alguno, las tarjetas de la organización: una por área solo si tiene su permiso (`users.read`, `roles.read`, `companies.read`, `publicpage.manage`, `settings.read`, `audit.read`; `OrganizationHomeAreasBuilder`);
  - sin ninguno, «Tus empresas»: las empresas donde tiene algún permiso, con sus roles y los miembros activos si tiene `company.members.read` (`MemberHomeCompaniesBuilder`).
  Un permiso proyectado desde una empresa no cambia la vista; las tarjetas y los pendientes usan los permisos efectivos.
- **El dato de cada tarjeta** sale del reader de su área, así coincide con lo que muestra el área: el total de usuarios, roles y empresas; el estado de la página (publicada, borrador o despublicada por la plataforma); el dominio verificado o el que espera verificación; la fecha del último cambio de la auditoría.
- **Tarjetas de los módulos:** con la vista de la organización, `HomeResponse.ModuleCards` suma hasta `HomeResponse.ModuleCardLimit` tarjetas, una por cada `IModuleHomeCardSource` que la devuelve (su módulo prendido y sus permisos), ordenadas por clave. Traen `key` y `total`; el front pone rótulo, ícono y destino. WhatsApp aporta la suya (`WhatsAppModuleHomeCardSource`).
- **«Para resolver»** junta lo que aporta cada `IPendingGroupSource`, con el tenant del claim y los permisos de quien mira:

| Fuente | Pendiente | Permiso |
|---|---|---|
| `OrganizationUserPendingItems` | invitación vencida; baja pedida | `users.invite`; `users.manage` |
| `OrganizationUserPendingItems` (sin permisos de la organización) | invitación vencida que es solo de una empresa donde tiene `company.members.manage` (`CompanyInvitationPolicy`), una fila por empresa | `company.members.manage` en esa empresa |
| `OrganizationDomainPendingItems` | dominio sin verificar | `settings.manage` |
| `PublicPagePendingItems` | página en borrador, o despublicada por la plataforma (urgente) | `publicpage.manage` |

- **Módulos:** cada uno registra sus fuentes sin que el núcleo lo conozca; hoy Formularios (aprobaciones) y WhatsApp (números sin medio de pago y difusiones).
- **Grupos:** `pendingGroups` trae un grupo por tipo y empresa, con `area`, `kind`, `totalCount` y hasta `PendingGroup.PreviewLimit` filas. Los readers cuentan y limitan en SQL antes de traer filas. `pending` viaja vacío: usá `pendingGroups`.
- **Orden:** primero lo urgente, después por fecha, de la más vieja a la más nueva; lo que no tiene fecha va al final (`PendingItemOrder`).
- **Revocación durante la lectura:** al terminar, se releen los permisos en lote y cada `IPendingGroupSource` revalida sus grupos; lo revocado no se entrega. No hay autorización por fila.
- **Integraciones:** una credencial de [Integraciones MCP](/features/mcp) recibe por `GetAsync` hasta 50 pendientes que puede resolver, con sus permisos releídos antes de devolverlos.
- `Area` y `Kind` son claves estables: el front arma el texto, el estado, el ícono y el enlace.

## Front

- `areas/business/home` pinta lo que devuelve la API, sin deducir permisos. Un `Kind` que el front no conoce no se muestra.
- Cada grupo muestra título y total real; si el total supera las filas mostradas agrega «Ver todos», al listado con su filtro (invitaciones vencidas a Usuarios o a los miembros de la empresa con `state=Expired`, bajas con `state=PendingDeletion`, dominios a Configuración).
- En el Inicio de Organización, «Ver menú» abre Administración en la compu cuando hay destinos disponibles y Más en el teléfono. La portada muestra el saludo una sola vez, la organización y la fecha del perfil.
- En «Para resolver», el nombre del pendiente abre una consulta breve. La interfaz vuelve a pedir el Inicio y comprueba la identidad de la fila antes de mostrar su detalle. Abrirlo no resuelve la tarea.
- «Reenviar» lleva a Usuarios filtrado por vencidas o a la empresa correspondiente. «Ver» abre la ficha de la baja o la Página pública. «Verificar» y «Ver todos» de dominios abren Configuración con `domainStatus=Pending`.
- En el teléfono, los atajos muestran el número de pendientes por área. Sin permisos de la organización se conserva «Tus empresas» y, para quien administra su empresa, su «Para resolver».
- Si un módulo aporta un inicio propio (por ejemplo el Asistente), lo muestra en la compu en lugar de este, con las tarjetas y «Para resolver» adentro.
- La página en borrador no tiene «Desde»: la página no guarda cuándo dejó de estar publicada.
- La campana y los avisos en vivo: [Notificaciones](/features/notificaciones).

## Carpetas

| Carpeta | Responsabilidad |
|---|---|
| `src/ArquitecturaBaseMultitenant.Application/Models/Home` | respuesta del inicio, grupos de «Para resolver» y su contexto |
| `src/ArquitecturaBaseMultitenant.Application/Services/Home` | servicio, tarjetas de la organización, «Tus empresas» y orden |
| `src/ArquitecturaBaseMultitenant.Api/Controllers/Organization` | `HomeController` |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Services/Home` | orden y armado del inicio |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Organization` | datos reales y permisos |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy` | aislamiento entre organizaciones |

## Lo verifica

- Application: `PendingItemOrderTests` (el orden) y `HomeSummaryServiceTests` (permisos releídos en lote, sin autorización por fila).
- API (Docker/Testcontainers): `HomeTests` (tarjetas iguales a cada área; sin permiso, ni la tarjeta ni la fila; el Administrador de empresa ve la fila de su empresa y abre su ficha), `CompanyAdminTests` (desde la ficha reenvía y revoca las invitaciones de su empresa), `HomeIsolationTests` (lo de otra organización nunca aparece), `HomeSummaryTests` (la cantidad de consultas no crece con los pendientes) y `PendingPreviewReaderTests` (límite en SQL, orden estable y política de invitaciones antes del conteo).
- Front: `BusinessHomePage.test.tsx` (las dos vistas, vacío, teléfono, grupos y «Ver todos», con axe).

---

*Revisado el 26/12/2026.*
