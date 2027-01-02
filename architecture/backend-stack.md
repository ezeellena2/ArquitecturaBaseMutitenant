---
title: "Stack y proyectos"
sidebarTitle: "Proyectos y herramientas"
icon: "package"
description: "Las herramientas que usa el backend y cómo se reparte la solución en proyectos."
---

## 1. Stack

| Tema | Elección |
|---|---|
| Runtime | .NET 10 (`global.json` SDK 10.0.400, `rollForward: latestPatch`, runner Microsoft.Testing.Platform) |
| Web | ASP.NET Core MVC (controllers). Sin Minimal APIs de negocio |
| Datos | PostgreSQL 18 + EF Core 10 (Npgsql). Una base, esquemas `platform`, `identity`, `tenant`, `public_site` y `engagement` |
| Identidad | ASP.NET Core Identity (solo usuarios, sin roles de Identity) + OpenIddict 7 (servidor y validación en la misma Api) |
| Validación | FluentValidation 12 |
| Caché | Redis como única caché compartida entre instancias, detrás de `HybridCache` sin copia local y con generaciones durables ([ADR 0052](/decisions/0052-cache-compartida-redis)) |
| Mensajes | RabbitMQ, con el mensaje guardado en la misma transacción ([ADR 0083](/decisions/0083-transporte-rabbitmq)) |
| Trabajos con horario | Hangfire sobre PostgreSQL, una vez entre copias ([Hangfire](/architecture/hangfire)) |
| Orquestación local | Aspire 13.6 (AppHost + ServiceDefaults) |
| Observabilidad | `Microsoft.Extensions.Logging` + OpenTelemetry (sin Serilog) |
| Tests | xUnit v3, Testcontainers (`postgres:18.x`), NetArchTest + Mono.Cecil, `FakeTimeProvider`, dobles a mano (sin Moq ni FluentAssertions) |
| Build | `TreatWarningsAsErrors`, `AnalysisLevel=10.0-recommended`, `EnforceCodeStyleInBuild`, BannedApiAnalyzers, Central Package Management; el CI verifica el formato con `dotnet format --verify-no-changes` (§22) |

Las versiones son las mismas de `Directory.Packages.props`. `NodaTime` no se usa: alcanza con `TimeZoneInfo` e IDs IANA.

## 2. Solución y proyectos

```
ArquitecturaBaseMultitenant.slnx
├─ src/
│  ├─ ArquitecturaBaseMultitenant.Domain            (sin paquetes, solo BCL)
│  ├─ ArquitecturaBaseMultitenant.Application       → Domain
│  ├─ ArquitecturaBaseMultitenant.Infrastructure    → Application
│  ├─ ArquitecturaBaseMultitenant.Api               → Application, Infrastructure (solo Program.cs), ServiceDefaults
│  ├─ ArquitecturaBaseMultitenant.ServiceDefaults   (IsAspireSharedProject)
│  └─ ArquitecturaBaseMultitenant.AppHost           → Api (recurso Aspire)
├─ tests/
│  ├─ ArquitecturaBaseMultitenant.Domain.UnitTests
│  ├─ ArquitecturaBaseMultitenant.Application.UnitTests
│  ├─ ArquitecturaBaseMultitenant.Api.IntegrationTests   (Api + persistencia + RLS, con Testcontainers)
│  └─ ArquitecturaBaseMultitenant.ArchitectureTests
└─ tools/
   └─ ArquitecturaBaseMultitenant.RealE2ESetup          (prepara la base aislada del E2E real)
```

**`tools/` solo tiene el soporte del E2E real**, nunca algo para operar ([ADR 0017](/decisions/tema-como-trabajamos)):
- El primer operador de plataforma sale del seed (`Seed:PlatformOwner`), como el `InitialAdmin` de la base.
- El rol de base de datos en runtime lo crea el bootstrap de desarrollo, o el DBA en producción.
- Las migraciones fuera de Development las va a aplicar un comando de la misma imagen, que [todavía no existe](/despliegue/base-de-datos#el-migrador-planeado-b11).

Si más adelante hace falta una CLI, la decisión va con su ADR.
