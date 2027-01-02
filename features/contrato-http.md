---
title: "Contrato HTTP y errores técnicos"
sidebarTitle: "Errores técnicos"
icon: "triangle-alert"
description: "Qué responde la Api cuando algo falla antes de llegar al negocio."
---

Los errores generales del contrato HTTP, que no son de ningún área. Lo usan quienes programan controllers, exportadores y fuentes de acciones; las reglas están en [API HTTP](/rules/api-http) y [Result y errores](/rules/result-y-errores).

## Errores generales

| Código | Cuándo |
|---|---|
| `General.Contract.NotImplemented` | 501 de una ruta publicada en el contrato antes de programarse (`ContractErrors`) |
| `General.Unexpected` | 500: una falla técnica no prevista |
| `General.ConcurrencyConflict` | 409: una escritura sobre una versión vieja ([Dos personas a la vez](/rules/concurrencia)) |
| `General.QueryTimeout` | 503: una sentencia del pedido pasó su tiempo máximo (KAN-725, [Rendimiento](/rules/rendimiento)) |

- Las rutas de K1 sin servicio declaran 501. En la cobertura de IA, una exclusión temporal lleva el canal `todos` y el prefijo `K1 (501):` con su motivo. Solo vale si el control de contrato comprueba que ese método y ruta todavía devuelven 501. No consume el cupo de excepciones permanentes. Al conectar la ruta se retiran el 501, su descripción temporal y esa exclusión. La operación vuelve a exigir cobertura o un motivo específico.
- Las fuentes de acciones del asistente devuelven `ContractErrors.NotImplemented` como `Result` cuando una acción no arma sus campos desde su destino; no llega a HTTP.
- Su traducción y el mapper a ProblemDetails son del núcleo. Toda respuesta de error lleva `code` y `traceId` y nunca incluye códigos de ingreso, tokens ni secretos.

## La organización no está disponible

Mientras se mudan los datos de una organización a otra base (E10-H), o si esa base no responde, todo su acceso de empresa contesta uno de estos errores, siempre 503. Hoy hay una sola base: nadie los recibe fuera de las pruebas.

| Código | Cuándo | Qué se garantiza |
|---|---|---|
| `Tenancy.Tenant.Maintenance` | sus datos se están moviendo | el pedido no hizo nada ni gastó su clave de idempotencia |
| `Tenancy.Tenant.ReloadRequired` | ya terminó, pero la sesión entró antes | lo mismo. Hay que volver a entrar |
| `Tenancy.Tenant.DataUnavailable` | su base no responde | nada: puede cortarse a la mitad y el resultado queda sin confirmar. Hay que comprobarlo antes de repetir, aun con la misma clave, porque un 5xx [la libera](/rules/idempotencia) |

- Además de `code` y `traceId` llevan `organizationName` y `tenantId`, como una organización suspendida. No llevan `Retry-After`, porque no se sabe cuánto falta.
- Primero se autoriza: 401, 403 y 404 responden como siempre. Recién después sale el 503, igual para un id propio, uno ajeno y uno inventado.
- Los declara toda operación que admite el acceso de empresa, menos `GET /api/me`, que hace falta para cambiar de perfil. El front lee sus ejemplos en `docs/contracts/examples/organization-availability.json`.
- Qué sigue funcionando está en [Multitenancy](/architecture/multitenancy#7-estados). Dónde se decide, en su [ficha de reglas](/rules/multitenancy) y en [sesiones](/features/identidad#sesiones).

## Carpetas

| Carpeta | Responsabilidad |
|---|---|
| `src/ArquitecturaBaseMultitenant.Domain/Results` | `ContractErrors` y los errores generales |
| `src/ArquitecturaBaseMultitenant.Api/ErrorHandling` | la traducción a ProblemDetails |
| `src/ArquitecturaBaseMultitenant.Api/OpenApi` | el exportado del contrato |
| `src/ArquitecturaBaseMultitenant.Api/Contracts` | entradas y salidas HTTP |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Contracts` | el exportado y las formas del contrato |
| `tests/ArquitecturaBaseMultitenant.ArchitectureTests` | rutas programadas sin 501 |

## Lo verifica

- `OpenApiContractTests`: el exportado es igual al contrato versionado.
- `Etapa8ContractTests`: formas de contacto, enlaces de persona, errores bilingües y sin metadata temporal.
- `ClosedStageNo501ContractTests`: ninguna ruta programada ni etapa cerrada declara 501.
- `TenantAvailabilityContractTests`: las rutas que rechazan de verdad en mantenimiento son las que lo declaran, y graba los ejemplos.

---

*Revisado el 26/12/2026.*
