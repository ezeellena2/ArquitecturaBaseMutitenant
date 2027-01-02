---
title: "Plataforma"
sidebarTitle: "Resumen"
icon: "compass"
description: "Qué puede hacer un operador y cómo se protege su acceso."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/plataforma/index) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Administración global del servicio con `access=platform`: organizaciones, módulos, cuentas, recuperaciones, documentos legales, auditoría de seguridad, moderación y configuración. La usan solo los [operadores exclusivos](/decisions/0042-operadores-de-plataforma), con permisos individuales y sin roles; un operador nunca entra como persona ni a una organización.
Manual para quien opera: [Operar Plataforma](/manual/plataforma/index).

## El recorrido de una acción

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["El operador entra con dos factores"] --> B["Ve las secciones para las que tiene permiso"]
  B --> C["Elige una acción y escribe el motivo"]
  C --> D["El cambio se guarda y queda en la auditoría"]
  D --> E["Si corresponde, sale un aviso sin ese motivo"]
```

**Por ejemplo:** un operador rechaza el alta de una organización y escribe por qué. El Dueño recibe un aviso sin ese motivo, que queda en la auditoría. Suspender una, en cambio, no le avisa a nadie: su gente deja de entrar a ella, y cada persona conserva su cuenta y su espacio personal.

## Pantallas

El front declara las secciones del núcleo en `src/layouts/navigation/platform.ts`; el mismo manifiesto arma el menú y las guardas de cada ruta. Los módulos suman las suyas.

| Pantalla | Ruta del front | Permiso de entrada |
|---|---|---|
| Inicio («Para resolver») | `/plataforma`, solo si un módulo aporta inicio | el del módulo; cada grupo, el de su sección |
| Organizaciones y su ficha | `/plataforma` (sin inicio) o `/plataforma/organizaciones`; `/plataforma/organizaciones/:id` | `platform.tenants.read` |
| Cuentas y su ficha | `/plataforma/cuentas`, `/plataforma/cuentas/:id` | `platform.accounts.read` |
| Recuperaciones | `/plataforma/recuperaciones` | `platform.recoveries.manage` |
| Documentos legales | `/plataforma/legales`, `/plataforma/legales/nueva` | `platform.legal.manage` |
| Auditoría | `/plataforma/auditoria` | `platform.audit.read` |
| [Trabajos](/features/plataforma-trabajos) | `/plataforma/trabajos` | `platform.jobs.read` |
| Configuración | `/plataforma/configuracion` | `platform.settings.read` (editar: `platform.settings.manage`) |
| Más (teléfono) | `/plataforma/mas` | sesión de Plataforma |
| Asistente: chat, configuración y uso | `/plataforma/asistente`, `…/configuracion`, `…/uso` | [Asistente](/features/asistente) |
| WhatsApp: consultas, número, bot, equipos y plantillas | `/plataforma/whatsapp/*` | [WhatsApp](/features/whatsapp) |
| Biblioteca de formularios | `/plataforma/formularios/*` | [Formularios](/features/formularios) |
| Avisos | `/plataforma/avisos` | sesión de Plataforma |

- En la compu, **Gestión** reúne Organizaciones, Cuentas y Recuperaciones, y **Administración**, Auditoría, Trabajos, Documentos legales y Configuración. Un enlace sin permiso se oculta; un panel sin enlaces, también.
- **Inicio:** si un módulo aporta un inicio para Plataforma (hoy, el Asistente con `platform.assistant.use`), `/plataforma` muestra `PlatformHomePage` con «Para resolver»: trabajos que requieren atención, organizaciones en espera de aprobación y recuperaciones pendientes, cada grupo con su permiso. El listado pasa a `/plataforma/organizaciones`. Sin ese módulo, `/plataforma` es el listado de Organizaciones. Ver [Inicio](/features/inicio).
- **Teléfono:** la barra de abajo lleva Organizaciones, Cuentas y Recuperaciones, y después Más. Con inicio de un módulo pasa a Inicio, Organizaciones y Cuentas, y Recuperaciones va a Más. Más muestra la identidad del operador, Administración según sus permisos, Mi cuenta y Salir, sin perfiles.

## Partes

Esta página reúne lo común del área. Cada parte tiene la suya:

| Parte | Página | Qué cubre |
|---|---|---|
| Operadores | [Operadores](/features/plataforma-operadores) | los operadores exclusivos de Plataforma: el catálogo de permisos, su asignación, la delegación, el último administrador, quitar un operador y su invitación. |
| Segundo factor | [Segundo factor](/features/plataforma-segundo-factor) | el ingreso del operador con dos factores (desafío, alta, TOTP, códigos de recuperación y sesión aparte) y la prueba reciente que piden las escrituras de gestión. |
| Organizaciones | [Organizaciones](/features/plataforma-organizaciones) | la administración de organizaciones: listado y ficha, estados y rutas, acceso a datos privados, módulos por organización, moderación de la página pública y dominios de correo. |
| Cuentas | [Cuentas](/features/plataforma-cuentas) | las cuentas vistas desde Plataforma: listado, ficha, estados y las acciones de suspender, reactivar, cerrar sesiones y dar de baja. |
| Recuperaciones | [Recuperaciones](/features/plataforma-recuperaciones) | la recuperación de una cuenta: el pedido público de la persona, sin sesión, y su revisión por un operador. |
| Legales y auditoría | [Legales y auditoría](/features/plataforma-legales-y-auditoria) | la publicación de documentos legales y la auditoría de seguridad que une eventos e ingresos. |
| Configuración | [Configuración](/features/plataforma-configuracion) | la configuración global del servicio: registro y altas, contacto, nombre y correos, retención, vigencia de la cola de salida y límites de uso. |

## Vigencia máxima de la cola de salida

Los plazos de entrada y los rangos de cada categoría están en [Configuración](/features/plataforma-configuracion#vigencia-máxima-de-la-cola-de-salida).

## Carpetas

| Carpeta | Responsabilidad |
|---|---|
| `src/ArquitecturaBaseMultitenant.Domain/Platform` | asignación de permisos, pedidos de recuperación y sus errores |
| `src/ArquitecturaBaseMultitenant.Domain/Settings` | configuración global, modos de alta, cuotas y vigencias |
| `src/ArquitecturaBaseMultitenant.Domain/Authentication` | autenticador, desafío, sesión y prueba reciente del operador |
| `src/ArquitecturaBaseMultitenant.Application/Services/Platform` | casos de uso de Plataforma, guardas de operadores y delegación |
| `src/ArquitecturaBaseMultitenant.Application/Validation/Platform` | validación de pedidos |
| `src/ArquitecturaBaseMultitenant.Api/Controllers/Platform` | rutas HTTP |
| `src/ArquitecturaBaseMultitenant.Api/Contracts/Platform` | entradas HTTP |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Configurations/Platform` | esquema global `platform` |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Security` | secretos del segundo factor |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Platform` | reglas puras |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Services/Platform` | casos de uso |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform` | HTTP, permisos y flujo real |

## Lo verifica

- En [recuperaciones](/features/plataforma-recuperaciones), `AccountRecoverySafetyNetParticipant` comprueba si quedan avisos pendientes antes de procesar lotes. `CleanupDrainTests` verifica el presupuesto de ejecución del procesamiento por lotes.

- Domain: `PlatformPermissionAssignmentTests` (catálogo, orden y repetidos), `PlatformTenantTests` (estados de la organización), `AccountRecoveryRequestTests` y `PlatformSettingsTests` (rangos sin mutar).
- Application: `PlatformScopeTests` (sin permiso ni motivo no entra; el evento va antes), `PlatformDelegationPolicyTests` (nadie da lo que no tiene), `PlatformSettingsServiceTests` y `PlatformTenantSlugTests`.
- API, operadores: `PlatformOperatorTests` (invitación, vencimiento, último administrador y permisos con versión), `PlatformTwoFactorTests` y `PlatformRecentAuthenticationTests` (dos factores, prueba reciente y restablecer) y `PlatformSessionTests` (sesión aparte).
- API, organizaciones: `PlatformTenantProvisioningHttpTests` y `PlatformTenantAdministrationTests` (estados, idempotencia y contadores sin tablas privadas), `PlatformFeatureAdministrationTests` y `FeatureGateTests` (módulos), `PublicPageModerationTests` y `PlatformOrganizationNoticeTests` (avisos sin el motivo interno).
- API, cuentas y el resto: `PlatformAccountStateTests` y `PlatformAccountDeletionTests` (acciones sin versión), `PlatformRecoveryTests` y `PlatformRecoveryDestinationConflictTests`, `PlatformLegalPublicationTests`, `PlatformSecurityAuditTests` y `PlatformSettingsTests`.
- Arquitectura: `AccessDeclarationTests` (cada ruta declara `[Access(Platform)]` y su permiso) e `IdentityStorageAccessTests` (solo `IPlatformReader` lee la proyección global).

---

*Revisado el 27/12/2026.*
