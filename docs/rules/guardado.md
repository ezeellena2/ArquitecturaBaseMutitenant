# Guardado: una sola forma

**Regla:** se guarda **solo** con `IUnitOfWork.ExecuteInTransactionAsync(trabajo, CommitPolicy, ct)`, **una vez** por cada método público de un servicio que escribe.

## Cómo se hace
1. **Afuera y antes:** `await validator.ValidateAsync(request, ct)`. Si falla, se devuelve el `ValidationError` sin abrir el límite.
2. **Un límite:** `unitOfWork.ExecuteInTransactionAsync(ct => UpdateCoreAsync(request, ct), CommitPolicy.OnSuccess, ct)`.
3. **Adentro**, en este orden: locks → lecturas → reglas (que devuelven `Error`) → escrituras.
4. **El caché no se toca:** el mismo commit avanza las generaciones de lo que cambió y después las invalida en Redis ([cache](cache.md)). Todo el método va dentro de `OperationLog.RunAsync`.
- `CommitPolicy.OnAnyResult` solo cuando también hay que guardar si falla: intentos, códigos consumidos, auditoría de seguridad.
- Los locks usan `AdvisoryLockKeys.For(tenantId, recurso, id)` o `FOR NO KEY UPDATE`, y exigen la transacción del caso de uso.
- Si hace falta una lectura para localizar el lock, se obtiene una proyección o un hint sin tracking y se relee la entidad después de adquirirlo. Repetir una consulta tracked no refresca la instancia que EF ya conserva: las reglas y escrituras no pueden usar ese estado previo al lock.
- El método público del servicio de entrada abre la transacción; los helpers trabajan dentro de ella y no reciben `IUnitOfWork`. El tope de 8 cuenta solo dependencias de negocio: excluye `ILogger<T>`, `TimeProvider`, `IRequestValidator` e `IUnitOfWork`, y cuenta todo lo demás, incluido `IOptions<T>` ([ADR 0039](../decisions/0039-tope-de-dependencias-de-negocio.md)). No resolver el tope con clases que solo reenvían ni ampliar la lista blanca de helpers de `TransactionBoundaryTests`. Los desvíos existentes se consolidan antes de E7; el trabajo nuevo de E5 ya cumple esta regla.
- Hay dos excepciones nominales fuera de los servicios de Application: `ReferenceDataSeeder` y `DatabaseSeeder`. El primero toma `AdvisoryLockKeys.ReferenceDataSeed` para el bootstrap de catálogos. El segundo toma `AdvisoryLockKeys.Seed` y coordina en una UoW el mismo seed global para Development y Production, llamando a `ReferenceDataSeeder.StageAsync` sin anidar una UoW. Son seeds técnicos, no servicios de negocio. Ninguno crea personas ni organizaciones de muestra. Solo `UnitOfWork` llama `SaveChanges`.
- Fuera de la UoW abre también una transacción, que nunca guarda, el alcance de solo lectura de las capacidades (`CapabilityReadOnlyScope`, [ADR 0068](../decisions/0068-acciones-del-asistente.md) §5 y [0074](../decisions/0074-ia-integral-reportes-y-mcp.md)): un scope de DI propio, `READ ONLY`, con `statement_timeout` local y siempre deshecho, donde corren las lecturas, los reportes y las fuentes de cualquier canal. Una escritura adentro la rechaza la base, y su `IUnitOfWork` no abre otra; `TransactionBoundaryTests` la declara.

```csharp
public Task<Result> UpdateAsync(UpdateRoleRequest request, CancellationToken ct) =>
    OperationLog.RunAsync(logger, timeProvider, "UpdateRole", async () =>
    {
        if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
        return await unitOfWork.ExecuteInTransactionAsync(c => UpdateCoreAsync(request, c), CommitPolicy.OnSuccess, ct);
    });
```

El outbox reclama un lease durable con `SKIP LOCKED` y lo confirma antes de descifrar y enviar, fuera de transacción. `OutboxDispatchService` abre una UoW para Claim y otra para Complete, con scopes separados; Sent, Cancelled y falla terminal purgan el payload; cada reserva consume un intento, y una que vence sin respuesta deja el mensaje «Sin confirmar» y no se vuelve a reclamar ([ADR 0066](../decisions/0066-lo-que-no-se-sabe-si-salio.md)). La excepción es lo que el canal posterga sin llamar al transporte (`OutboxDeliveryReceipt.Deferred`, como una difusión de una organización con WhatsApp apagado): vuelve a pendiente con su espera y no gasta el intento. La reserva va por prioridad y, dentro de cada una, rota entre organizaciones por `TenantId`, que solo ordena: nunca filtra ni autoriza, porque la cola es global. Cada turno es una lectura de `IX_OutboxMessages_Rotation` en su orden, que para en la primera fila que puede salir y nunca ordena la cola entera, y lo que no tiene organización comparte un turno ([ADR 0066 §6](../decisions/0066-lo-que-no-se-sabe-si-salio.md), KAN-113). Quien encoló puede sacar de la cola, dentro de su transacción, lo que todavía no salió ni está reservado (`IOutbox.WithdrawAsync`, con `FOR UPDATE SKIP LOCKED`), para retomarlo después (KAN-14). Una copia reserva solo los canales que tiene registrados, y lo que su versión no puede leer vuelve a la cola con espera y tope, sin borrarse ([ADR 0060](../decisions/0060-dos-versiones-conviven.md)). Con varias copias, cada trabajo de fondo que borra o avisa corre una vez entre ellas ([concurrencia](concurrencia.md)).
- UnitOfWork usa READ COMMITTED, un solo SaveChanges y, ante excepción, rollback y ChangeTracker.Clear().
- **Mensajes durables de fondo ([trabajos-de-fondo](trabajos-de-fondo.md)):** un mensaje se encola con `IMessageQueue` dentro de `ExecuteInTransactionAsync`, se guarda con el commit y sale después con un token propio en `IAfterCommit`; el outbox de correo y WhatsApp (`OutboxMessage`) no cambia ([ADR 0066](../decisions/0066-lo-que-no-se-sabe-si-salio.md) y [0076](../decisions/0076-mensajeria-y-trabajos-programados.md)).
- **Un aviso en el log que depende de lo que se guardó,** desde un helper que corre adentro, va con `IAfterCommit.Add(() => Log…)`: corre recién con el commit y un rollback lo descarta (`AfterCommitInterceptor`). Así un caso que reserva y falla después no avisa lo que no pasó, como el tope de correo de `EmailQuotaGuard` ([ADR 0063](../decisions/0063-topes-de-correo-de-la-plataforma.md)). Solo para lo que no escribe. La única excepción, acotada, es **una relectura de un estado en memoria que no escribe** (`IAfterCommit.Add(ct => …)`), como la del número de Plataforma después de que el rechazo 131042 lo marca sin medio de pago (`WhatsAppDeliveryObserver`): `IWhatsAppChannelCache.RefreshAsync` solo relee y nunca crea. Lo confirmado no se deshace: si una acción falla, `AfterCommitInterceptor` la deja en el log (Warning y `ExceptionLog`), saltea sin error la cancelación del pedido y sigue con las demás, porque una excepción ahí saldría del commit y la unidad de trabajo intentaría deshacer una transacción ya confirmada.
- **La robustez es proporcional al efecto** (la 0018 de ArquitecturaBase). Comprobantes recuperables, estado incierto, leases, reconciliación y pruebas con varios hosts son solo para lo que tiene un efecto fuera del sistema o cuesta repetir: Meta, el correo, el almacenamiento, un LLM, un mensaje a una persona o lo que dispara una regla. Guardar algo interno usa la forma de esta ficha, con su versión y 409 si otro guardó antes ([concurrencia](concurrencia.md)). Más robustez para algo interno se justifica en el cambio con el riesgo concreto (qué se pierde o se duplica, y para quién); sin eso, la revisión la objeta.
- **Un solo `ExecuteInTransactionAsync` por método público,** contando todo su recorrido: los métodos propios que llama, sus lambdas y sus máquinas async (con la única excepción declarada de la purga técnica por lotes `RateLimitService.CleanupExpiredAsync`). `TransactionBoundaryTests` lo cuenta leyendo el IL, con casos de control. No sigue las llamadas a otro servicio por su interfaz: `PlatformActionGuard` llama a `IPlatformScopeAccessService.AuthorizeAsync`, que confirma el evento en su propia transacción antes de `Enter`, y esa no se suma a la del caso de uso. Sus límites conocidos están en `MethodCallReachability`.

## Prohibido
- `SaveChanges` en un repositorio, un helper o un controller.
- Anidar límites: lanza, porque es un bug.
- Que un helper reciba `IUnitOfWork`.
- `ExecuteUpdate` o `ExecuteDelete` sobre entidades `IAuditable` o `ISoftDeletable`, porque se saltean la auditoría y el soft delete. El arnés comprueba las excepciones por operación.
  - `LoginMethodRepository.ClearPrimaryAsync` retira el método principal antes de activar el siguiente, por el índice parcial inmediato. Corre en la UoW de identidad sobre un dato técnico global sin auditoría ni borrado lógico. La prueba real verifica el cambio y su reversión.
  - `FormsAccountDeletionCleanupRepository.ClearRowMemberLabelsAsync` vacía en la UoW de baja de cuenta la etiqueta sellada del miembro en los ítems de formularios de la organización. Conserva los ítems y la identidad de la opción (decisión 23). Aplica RLS y actualiza solo ese dato de filas sin auditoría ni borrado lógico, sin traer todas las respuestas a memoria. Lo verifica `FormsAccountDeletionTests`.
  - `FormsAccountDeletionCleanupRepository.RemoveUserLocationsAsync` borra las coordenadas en la UoW de baja, bajo el RLS de la organización, por identidad del respondiente o por la atribución del mensaje de ubicación. Conserva la respuesta y sus demás valores. Lo verifica `FormsAccountDeletionTests`.
  - `FormRecordRepository.SupersedeAsync` cambia solo el estado y la fecha de la respuesta bloqueada por organización, id y versión. El índice parcial libera su número antes de insertar el reemplazo en la misma UoW. La fila conserva sus valores y archivos, y no tiene auditoría ni borrado lógico. Lo verifica `FormRecordIsolationTests`.
  - `WhatsAppChatRepository.ClearReceivedLocationsAsync` vacía en la UoW de baja el contenido geográfico recibido del miembro, con RLS de su organización y un filtro por su chat interno. Conserva el mensaje y su actividad. Lo verifica `WhatsAppFlowSessionRetentionTests`.
  - `WhatsAppConversationLinkRepository.RemoveByAccountAndPhoneAsync` borra por SQL los vínculos de la persona y de sus organizaciones en la UoW de identidad. Entra a cada parte con `app.tenant_id` de la transacción y deja la misma `AuditEntry` que escribiría el interceptor. Lo verifica `WhatsAppPhoneLinkObserverTests`.
  - `WhatsAppConversationLinkRepository.RemoveCopiesAsync` borra las copias sin auditoría propia ni borrado lógico al bloquear y desvincular el chat. El filtro exige el id del vínculo y el espacio personal activo. La UoW guarda también el estado del vínculo y el aviso. Lo verifica `WhatsAppConversationLinkTests`.
- Abrir un límite para una consulta.
- `[Transactional]`, `AutoApplyTransactions`, `SaveChangesAndFlushMessagesAsync` y encolar un `IQueuedMessage` fuera de la unidad de trabajo.

## Copiá de
- `Application/Services/Roles/RoleService.cs`, métodos `UpdateAsync` y `UpdateCoreAsync` (E4).

## Lo verifica
- `TransactionBoundaryTests` (E0)
- `EmailQuotaAdversarialTests` (E12): el aviso del tope de correo va después del commit, con la base real, y una reserva que se deshace no avisa
- `AfterCommitInterceptorTests` (E13, Tanda 10A): una acción que falla después del commit no deshace lo guardado, no corta las siguientes y queda en el log
- `OutboxClaimVolumeTests` (E13, KAN-113): con miles de avisos listos y el historial de cientos de organizaciones, el plan real de cada reserva lee `IX_OutboxMessages_Rotation` sin ordenar ni recorrer la cola ni el historial, y sigue rotando entre organizaciones; un chat trabado detrás de su reintento cuesta sus filas listas, no la cola ([ADR 0066 §6](../decisions/0066-lo-que-no-se-sabe-si-salio.md))

## Detalle
[backend.md §5, "Repositorio, reader y UnitOfWork"](../architecture/backend.md#repositorio-reader-y-unitofwork) · ADR 0001
