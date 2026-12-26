# Capas y patrón de código

Parte de la [arquitectura del backend](backend.md). Cómo se separan las capas, dónde va cada archivo y el recorrido de controller a repositorio.

## 3. Capas y dependencias

Lo verifica `ArchitectureTests`.

| Proyecto | Puede referenciar | Contiene |
|---|---|---|
| Domain | nada | entidades, value objects, `<Entidad>Errors`, `Result`, catálogos de permisos, enums; `CurrencyCode` valida sintaxis y `Money.Round(minorUnits)` recibe un dato |
| Application | Domain, FluentValidation, algunos `Microsoft.Extensions.*` (lista blanca en `ApplicationPackagesTests`) | interfaces y servicios de casos de uso, modelos `*Request/*Response/*Row`, validadores, puertos de persistencia e integración, resources |
| Infrastructure | Application, Domain | EF Core, `ApplicationDbContext`, interceptores, repositorios, readers, Identity, OpenIddict, correo, outbox, colas y trabajos programados, caché, RLS, y la parte técnica de cada módulo |
| Api | Application, Infrastructure (solo desde `Program.cs`), ServiceDefaults | controllers, contratos HTTP, autorización, adaptadores de la petición, manejo de errores, hosting del SPA |

**El recorrido de un request de negocio es fijo:**

```
Api/Controllers
  → Application/Interfaces/Services        (I<X>Service)
    → Application/Services/<Área>          (<X>Service + helpers)
      → Application/Interfaces/Persistence (I<X>Repository, I<X>Reader, IUnitOfWork)
      → Application/Interfaces/Integrations/<Tema>
        → Infrastructure
```

Prohibido:
- `ICommand`, `IQuery`, handlers, MediatR, `Application/Features`, repositorio genérico, Scrutor, AutoMapper, Minimal APIs de negocio;
- que `IQueryable` o `Expression<>` salgan de Infrastructure;
- que Application use `HttpContext`, EF o `ApplicationDbContext`.

Los límites y sufijos de helpers están en [capas y flujo](../rules/capas-y-flujo.md). Cada capa registra sus implementaciones; Api compone.

## 4. Carpetas y archivos que marcan el patrón

El mapa único está en [arbol.md](arbol.md). Roles es el [área de referencia](../features/roles.md).

### 4.1 Domain

[Capas y flujo](../rules/capas-y-flujo.md) y [persistencia](../rules/persistencia-ef.md).

### 4.2 Application

[Capas y flujo](../rules/capas-y-flujo.md), [guardado](../rules/guardado.md) y [validación](../rules/validacion.md).

### 4.3 Infrastructure

[Persistencia](../rules/persistencia-ef.md), [módulos](../rules/modulos.md) y [configuración](../despliegue/README.md).

### 4.4 Api

[API HTTP](../rules/api-http.md) y [permisos](../rules/permisos.md).

### 4.5 AppHost y ServiceDefaults

AppHost orquesta el entorno; ServiceDefaults reúne observabilidad y health.

### 4.6 Tests

[Tests](../rules/tests.md) y [arnés](arnes.md).

## 5. Patrón MVC: controller → servicio → repositorio

### Controller

[API HTTP](../rules/api-http.md): contrato → modelo → servicio → respuesta.

### Servicio

[Capas y flujo](../rules/capas-y-flujo.md) y [guardado](../rules/guardado.md).

### Repositorio, reader y UnitOfWork

[Persistencia](../rules/persistencia-ef.md), [guardado](../rules/guardado.md) y [concurrencia](../rules/concurrencia.md).

## 6. Result pattern y manejo de errores

[Result y errores](../rules/result-y-errores.md) define códigos, tipos y ProblemDetails; [validación](../rules/validacion.md) define errores por campo. Los mappers traducen el resultado al contrato HTTP común.

## 7. Inyección de dependencias

| Capa | Punto de entrada | Qué registra |
|---|---|---|
| Application | `AddApplication()` | Un `<Área>Registration.cs` por área en `Services/<Área>/`, con sus options (`BindConfiguration + ValidateDataAnnotations + ValidateOnStart`) y cada servicio y helper con `AddScoped`, uno por uno y una sola vez; validadores (`AddValidatorsFromAssembly(includeInternalTypes: true)`), `IRequestValidator` y `ReferenceDataService` (los puertos viven aquí, los implementa Infrastructure) |
| Infrastructure | `AddInfrastructure(cfg, env)` | `TryAddSingleton(TimeProvider.System)`; `TenantContext` (scoped, un registro para `ITenantContext` y otro para `ITenantScope`); los interceptores, en orden: TenantConnection → BrokenConnectionPool → TenantStamp → SoftDelete → Auditable → AuditTrail → CacheTagCollector → CacheGenerationInterceptor (avanza las generaciones en la transacción) → NoticeRecipientCollector → `AfterCommitInterceptor` (corre lo que un helper dejó para después del commit, como los avisos en vivo); `AddDbContext`, `IUnitOfWork`, repositorios, readers y los subregistros `AddIdentityServices`, `AddOpenIddictServer`, `AddMessaging`, `AddQueues`, `AddScheduling`, `AddCaching` (Redis desde `ConnectionStrings:cache`). Los cinco puertos de referencia los implementa `ReferenceDataReader`, que lee la base con caché; `JsonReferenceDataCatalog` solo alimenta a `ReferenceDataSeeder` y, en el exportador OpenAPI, que arma el host sin base, atiende los puertos. Los módulos se registran aparte, con su `AddWhatsAppModule()`, `AddAssistantModule()`, `AddFormsModule()` en cada capa y `AddIntegrations().AddIntegrationsModule().AddIntegrationsApiModule()` (Integraciones y su servidor MCP), llamados desde `Program.cs` |
| Api | `AddPresentation()` | ProblemDetails, `GlobalExceptionHandler`, autorización (policy provider y handlers), localización, rate limiting, OpenAPI, `AddControllers` con un solo `ConfigureJson` |

- Sin Scrutor y sin registrar por reflexión.
- Lifetimes:
  - **scoped**: servicios, repositorios, readers, `TenantContext` y `CurrentUser`;
  - **singleton**: `TimeProvider`, clientes HTTP tipados, `CacheKeys` y parsers sin estado.
- Un trabajo de fondo corre en su propio scope y fija la organización con `ITenantScope`: lo hacen `QueuedMessageRunner` para los mensajes y `TenantJobRunner` para los trabajos por reloj (§21).
