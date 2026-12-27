# N0 · Período de membresía

**Estado:** en curso · código en revisión · [spec](spec.md) · [plan del área](../../plan.md)

**Quién:** lo programa Codex, esta entrega y las que siguen. Lo revisa quien escribió el plan, contra la especificación y la [condición de cierre](../../../../guides/condicion-de-cierre.md).

**Spec:** [Período de membresía](spec.md)

**Al terminar:** quien vuelve a una organización empieza de cero, también en el chat del Asistente, y cualquier área puede preguntarlo. El back lleva tres migraciones y el aviso de `users.remove@1`. El front advierte del borrado en las tres variantes de la confirmación de quita de Usuarios.

## Contrato

### K0 · Mirar antes de tocar

Buscar en `main` quién llama a `Activate`, `Deactivate`, `Remove` y `PrepareForInvitation`. Si apareció otro lugar, sumarlo a la prueba B3. Mirar cuántas migraciones hay abiertas.

### K1 · No hay contrato que publicar

Sin rutas, el contrato es el de la [spec](spec.md#contrato). Se pasa directo a B1.

| Caso | Tareas |
|---|---|
| [AV-00F · Volver es otra etapa](spec.md#aceptación-de-contrato) | B1, B3 |
| [AV-00G · Suspender no corta](spec.md#aceptación-de-contrato) | B1, B3 |
| [AV-00H · Todas las entradas y salidas](spec.md#aceptación-de-contrato) | B2–B3 |
| [AV-00I · Convivencia y aislamiento](spec.md#aceptación-de-contrato) | B2, B4 |
| [AV-00J · El chat también empieza de cero](spec.md#aceptación-de-contrato) | B5 |

## Back

| Tarea | Espera | Archivos | Copia de | Prueba |
|---|---|---|---|---|
| B1 · La regla | — | `Domain/Tenancy/Member.cs` | `InvitedContact`, en la misma clase | `Domain.UnitTests/Tenancy/MemberTests.cs`: nace, sigue al suspender, se vacía al quitar y es otro al volver |
| B2 · La columna y quién la lee | B1 | `MemberConfiguration.cs`; migraciones `MembershipPeriod` (la columna, sola), `MembershipPeriodBackfill` (el reparto, organización por organización) y `MembershipPeriodIndex` (el índice, solo); `MemberRow.cs`, `MemberPeriodRow.cs`, `IMemberReader.cs` y `MemberReader.cs`, también para varios a la vez; `MembershipEndContext.cs` y los tres que quitan a alguien, que leen el período **antes** de `Remove()` y lo pasan a `NotifyEndedAsync` junto con la cuenta si la hay: `OrganizationUserRemover.cs`, `OrganizationUserAccessRemover.cs` y `MembershipDeletionParticipant.cs` | `FormCatalogReferencesBackfill`, que reparte sin levantar la RLS, y `OutboxRotationIndex`. Las [reglas](../../../../guides/migracion.md#migraciones-sin-bloqueos) | `Api.IntegrationTests/Tenancy/MembershipPeriodMigrationTests.cs`: el reparto llega a dos organizaciones, se repite sin cambiar nada, limpia a quien se fue, y vuelta atrás |
| B3 · De punta a punta | B2 | solo pruebas | `Api.IntegrationTests/Modules/Forms/FormsMembershipEndTests.cs` | `Api.IntegrationTests/Tenancy/MembershipPeriodTests.cs`: los casos F, G y H por HTTP, con dos copias al aceptar |
| B4 · Aislamiento, inventario y la guarda | B2 | fila en el inventario de almacenamiento; `docs/rules/multitenancy.md` (la regla para las áreas que siguen); y `PersonalDataPurgeTests`, que hoy busca columnas de persona en el núcleo y suma las de período. Una tabla del núcleo con período se declara ahí y no en `TableRetention.txt`: no puede estar en los dos | — | `Api.IntegrationTests/Tenancy/MembershipPeriodTests.cs`: otra organización no lo encuentra, y los cuatro de AV-00I pedidos juntos. `ArchitectureTests/MembershipPeriodContractTests.cs`: no sale por la API, y toda tabla que copia el período, también las de un módulo, nombra al `IMembershipEndParticipant` que la limpia |
| B5 · El chat se va con la persona | — | `Application/Modules/Assistant/Services/AssistantMembershipEndParticipant.cs`; en `AssistantAccountDeletionCleanupRepository.cs`, un método con la parte de las conversaciones, por conjunto, que usan los dos; `StorageCrossings.txt` | `FormsMembershipEndParticipant.cs`, `AssistantConversationRemover.cs` para adjuntos, copias, grabaciones y turno, y `AssistantAccountDeletionParticipant.cs` para el orden de los bloqueos | `Api.IntegrationTests/Modules/Assistant/AssistantMembershipEndTests.cs`: AV-00J, el inicio concurrente, los archivos liberados, el gasto de la grabación, la cantidad de consultas, y que otra persona y otra organización queden intactas. Regresión de baja, gasto y copias en `AssistantDurableDeletionTests`, `AssistantFinanceTests`, `AssistantSnapshotSubjectDeletionTests` y `CleanupCapacityTests` |

## Front

En `src/locales/{es,en}/users.json`, las tres descripciones de la confirmación de quita advierten que se borra lo privado. Probá los tres casos y una baja sin borrado en `UserDetailPage.test.tsx`.

## Verificación

El build, las cinco pruebas nuevas y las de invitaciones, usuarios, baja de cuenta y fin de membresía de Formularios. Verificá la confirmación con teclado en escritorio y celular. El manual de [Usuarios](../../../../manual/organizacion/usuarios.mdx) y el de [conversaciones](../../../../manual/asistente/conversaciones.mdx) dicen qué pierde quien se va, y también la [ficha](../../../../features/asistente-conversaciones.md) del chat. La regla queda en [multitenancy](../../../../rules/multitenancy.md). Al aceptar el cierre se retira esta carpeta junto con la actualización del coordinador, que exige las trece parejas de plan y especificación y mantiene a N1 a la espera de N0.

## Relación con otras etapas

- **Usa:** nada pendiente. No espera la etapa 10, Módulos ni la base común de IA.
- **Deja:** el período a [N1](../n01-bandeja/plan.md) y a Soporte S1.

## Cambios al contrato

Al confirmar la quita, `UserDetailPage.test.tsx` comprueba el aviso de pérdida irreversible y lo distingue de una baja temporal. `AssistantActionDeclarationTests` comprueba la descripción en ambos idiomas.

El aviso interno incluye la cuenta desvinculada y el motivo de salida. El Asistente deja la baja de cuenta a su participante específico para no cerrar dos veces la misma reserva. No cambia el contrato HTTP.
