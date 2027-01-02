---
title: "Guardado: una sola forma"
sidebarTitle: "Guardar"
icon: "save"
---

<Info>
**Regla:** se guarda **solo** con `IUnitOfWork.ExecuteInTransactionAsync(trabajo, CommitPolicy, ct)`, **una vez** por cada método público de un servicio que escribe.
</Info>

**Qué pasa cuando algo se guarda:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Llega un pedido que guarda algo"] --> B["Se revisan los datos, sin abrir nada todavía"]
  B -->|"Hay errores"| C["Se responde el error sin tocar la base"]
  B -->|"Está bien"| D["Se abre una sola transacción"]
  D --> E["Adentro: bloqueos, lecturas, reglas y escrituras"]
  E -->|"Una regla dice que no"| F["Se deshace, salvo que se pida guardar igual"]
  E -->|"Se rompe algo"| I["Se deshace siempre"]
  E -->|"Sale bien"| G["Se confirma todo junto"]
  G -->|"Recién después"| H["Se limpia la caché y se anota en el log"]
```

## Cómo se hace
1. **Validar afuera, antes de abrir nada:** `await validator.ValidateAsync(request, ct)`. Si falla, se devuelve el `ValidationError` sin tocar la base.
2. **Abrir un solo límite:** `unitOfWork.ExecuteInTransactionAsync(ct => UpdateCoreAsync(request, ct), CommitPolicy.OnSuccess, ct)`.
3. **Adentro, siempre en este orden:** locks → lecturas → reglas (que devuelven `Error`) → escrituras.
4. **Todo va envuelto en `OperationLog.RunAsync`** ([Registros](/rules/logs)). **Después del commit, nada a mano:** el mismo commit avanza las generaciones del caché ([Caché](/rules/cache)); los avisos al log que dependen de lo guardado van con `IAfterCommit.Add(() => Log…)`, y un rollback los descarta.

```csharp
public Task<Result<VersionResponse>> UpdateAsync(UpdateRoleRequest request, CancellationToken cancellationToken)
{
    ArgumentNullException.ThrowIfNull(request);
    return OperationLog.RunAsync<VersionResponse>(logger, timeProvider, "UpdateRole", async () =>
    {
        if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
        Result<Role> result;
        try
        {
            result = await unitOfWork.ExecuteInTransactionAsync(
                ct => UpdateCoreAsync(request, ct), CommitPolicy.OnSuccess, cancellationToken);
        }
        catch (UniqueConstraintViolationException exception) when (exception.ConstraintName == UniqueKeys.RoleName)
        {
            return RoleErrors.AlreadyExists;
        }

        return VersionResponse.Of(result);
    });
}
```
### Cuándo cambia algo
- **`CommitPolicy.OnAnyResult`:** solo si también hay que guardar cuando la regla falla (intentos, códigos consumidos, auditoría de seguridad).
- **Locks:** `AdvisoryLockKeys.For(tenantId, recurso, id)` o `FOR NO KEY UPDATE`, siempre dentro de la transacción. Si hace falta leer para saber qué bloquear, se lee una proyección sin tracking y se relee la entidad después del lock.
- **Comprobantes temporales.** Si leés el comprobante antes de tomar el bloqueo, volvé a consultar el reloj con el bloqueo tomado. Protegé el plazo original si puede variar entre réplicas. Usá el vencimiento más temprano entre el de emisión, el de la política vigente y el del proveedor. Al alcanzarlo, rechazá la operación sin guardar ni registrar un cambio.
- **Helpers:** trabajan dentro de la transacción que abrió el método público y nunca reciben `IUnitOfWork`. El tope de 8 dependencias cuenta solo las de negocio ([ADR 0039](/decisions/0039-tope-de-dependencias-de-negocio)).
- **Mensajes de fondo:** se encolan con `IMessageQueue` dentro del límite y salen con el commit ([Trabajos de fondo](/rules/trabajos-de-fondo)). El correo y WhatsApp salen por el outbox, y cada envío dice hasta cuándo sirve (`DiscardAfterUtc`): lo vencido no sale ([ADR 0066](/decisions/0066-lo-que-no-se-sabe-si-salio)).
- **Robustez proporcional al efecto:** leases, reconciliación y estado incierto son solo para lo que sale del sistema (Meta, correo, almacenamiento, un LLM). Guardar algo interno usa esta forma, con versión y 409 ([Dos personas a la vez](/rules/concurrencia)).
## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| `SaveChanges` o `SaveChangesAsync` por cuenta propia | solo `UnitOfWork` guarda. Los overrides de `ApplicationDbContext` fijan el contexto de los conversores y delegan en EF | [arnés de reglas](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/arneses/README.md#reglas-del-cambio) y `TransactionBoundaryTests` |
| Dos `ExecuteInTransactionAsync` en el recorrido de un método público, o anidarlos | un caso de uso, una transacción | `TransactionBoundaryTests` (lee el IL) |
| Un helper que recibe `IUnitOfWork` | el límite lo abre el método público | `TransactionBoundaryTests` |
| `ExecuteUpdate` o `ExecuteDelete` sin excepción declarada, incluso sobre entidades técnicas | omiten el seguimiento de EF y pueden perder auditoría o borrado lógico | el arnés avisa y `TransactionBoundaryTests` comprueba la lista de operaciones permitidas |
| Llamar a un proveedor externo dentro del límite | deja la transacción abierta mientras espera | `NoExternalCallInsideTransactionTests` |
| Abrir una unidad de trabajo de escritura para una consulta ordinaria | las lecturas comunes no la requieren. `CapabilityReadOnlyScope` usa una transacción técnica de solo lectura con tiempo limitado y rollback | la revisión del caso de uso y `TransactionBoundaryTests` para los dueños de transacciones |
| Publicar directamente en RabbitMQ desde el caso de uso | puede salir un aviso de un cambio revertido o quedar un cambio sin aviso. `IMessageQueue` guarda el evento junto con el cambio | `OutboxDrainSignalTests` y revisión del caso de uso |
**Excepción del filtro síncrono de Hangfire.** Si otra copia ya tiene el bloqueo, `SkipWhenRunningAttribute` no llega al servicio. Solo para esa omisión, `ScheduledJobLocks` hace un único `INSERT` parametrizado en `platform."ScheduledJobRuns"` por la conexión del bloqueo antes de cerrarla. Tiene tres segundos de tope y si falla se registra el error y se omite igual. Lo prueba `ScheduledJobClusterTests`.
## Copiá de
- `Application/Services/Roles/RoleService.cs`, métodos `UpdateAsync` y `UpdateCoreAsync`.
## Lo verifica
- En `OrganizationOpenRouterConnectionServiceTests`, `Saving_checks_the_earliest_deadline_after_acquiring_the_lock` comprueba los tres vencimientos y el instante anterior. `Changing_the_issued_lifetime_invalidates_the_protected_candidate_even_before_expiry` rechaza un plazo alterado. Al conectar cada almacén, revisá que conserve el plazo emitido al pasar de una réplica a otra.
- `TransactionBoundaryTests`: un solo límite por método público, sin `SaveChanges` sueltos y con las excepciones declaradas.
- `NoExternalCallInsideTransactionTests`: nada espera a un proveedor dentro del límite. `OutboxValidityArchitectureTests`: ningún envío se encola sin su vencimiento.
- `AfterCommitInterceptorTests`: lo que corre después del commit no deshace lo guardado.
- `NetworkFaultTests`: la base cortada adentro del límite no deja nada a medias, responde 503 `Http.ServiceUnavailable` con `traceId` y, como la conexión rota vacía el pool (`BrokenConnectionPoolInterceptor`), el reintento con la misma clave lo guarda una vez.
- `EmailQuotaAdversarialTests`: un aviso que depende de lo guardado no sale si la transacción se deshace.
## Detalle
[backend.md §5, «Repositorio, reader y UnitOfWork»](/architecture/backend-capas#repositorio-reader-y-unitofwork) · el outbox: [ADR 0066](/decisions/0066-lo-que-no-se-sabe-si-salio)
