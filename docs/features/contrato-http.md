# Contrato HTTP y errores técnicos

**Revisado:** 2026-12-13

Los errores generales del contrato HTTP, que no son de ningún área. Lo usan quienes programan controllers, exportadores y fuentes de acciones; las reglas están en [API HTTP](../rules/api-http.md) y [Result y errores](../rules/result-y-errores.md).

## Errores generales

| Código | Cuándo |
|---|---|
| `General.Contract.NotImplemented` | 501 de una ruta publicada en el contrato antes de programarse (`ContractErrors`) |
| `General.Unexpected` | 500: una falla técnica no prevista |
| `General.ConcurrencyConflict` | 409: una escritura sobre una versión vieja ([concurrencia](../rules/concurrencia.md)) |
| `General.QueryTimeout` | 503: una sentencia del pedido pasó su tiempo máximo (KAN-725, [rendimiento](../rules/rendimiento.md)) |

- Hoy el 501 lo declaran los contribuidores del contrato de los módulos (Asistente, Formularios y WhatsApp) solo para las rutas que todavía no responden. Al programar una ruta se retira su 501 y su descripción temporal del exportado.
- Las fuentes de acciones del asistente devuelven `ContractErrors.NotImplemented` como `Result` cuando una acción no arma sus campos desde su destino; no llega a HTTP.
- Su traducción y el mapper a ProblemDetails son del núcleo. Toda respuesta de error lleva `code` y `traceId` y nunca incluye códigos de ingreso, tokens ni secretos.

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
