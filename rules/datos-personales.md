---
title: "Términos, privacidad y datos personales"
sidebarTitle: "Datos personales"
icon: "user-check"
---

<Info>
**Regla:** usar la plataforma exige aceptar los términos y la privacidad vigentes, con versión y fecha registradas. `LoginMethods` es la única fuente de los contactos de ingreso, y la baja conserva la auditoría y borra o anonimiza cada dato según su política.
</Info>

**Cómo se da de baja una cuenta:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["La persona, o Plataforma, pide la baja"]
  A -->|"Hay un impedimento"| B["No se acepta, p. ej. si es la única Dueña"]
  A -->|"Se puede"| C["Se programa la baja y se cierran sus sesiones"]
  C -->|"La cancela, si no está suspendida"| D["Vuelve a estar activa"]
  C -->|"Vence el plazo"| E["Se limpian sus datos en cada organización"]
  E --> F["Se anonimiza la cuenta; la auditoría queda"]
```

## Cómo se hace
1. **Legales:** `LegalDocuments` y `LegalDocumentContents` guardan cada versión publicada por idioma, y no se editan.
2. **Aceptación.** El pedido puede traer una confirmación booleana. Al aceptar, `LegalAcceptances` guarda la cuenta, el documento, la versión y la fecha UTC. La IP y el agente del navegador son opcionales. Al completar la baja, `ClearPersonalMetadata` retira ambos y conserva la prueba.
3. **Registro:** el consentimiento explícito vigente se guarda en la misma unidad de trabajo que crea la identidad; Google entra por un formulario `POST` con antiforgery.
4. **Versión nueva:** `LegalAcceptanceMiddleware` responde 403 `Legal.AcceptanceRequired` a quien tiene que aceptarla.
5. **Contactos de ingreso:** se agregan y cambian con `LoginMethodEditor`, probando la posesión. Los recorridos de registro, invitaciones, métodos y baja están en [Identidad](/features/identidad).
6. **Baja:** un módulo con datos personales registra un `IAccountDeletionParticipant`, que trabaja dentro del alcance y la unidad de trabajo de quien lo llama, sin `Enter` ni `SaveChanges` propios. Qué se borra y cuándo lo decide Application; Infrastructure solo ejecuta la limpieza. Cada paso es idempotente: la identidad se anonimiza, los contactos se liberan y la auditoría queda. Cada organización es una transacción que tiene que entrar en los cinco minutos del aviso: lo que una persona junta de a miles, como sus consultas o sus mensajes, se lee una vez por tabla y se cambia junto, nunca con una consulta por fila. Si esa sentencia repite una regla del dominio, una prueba compara el resultado de las dos (`AssistantFinanceTests`).
   - **Dónde entra:** a las organizaciones de sus membresías, también las quitadas, a las que la invitaron y a las que declara cada participante en `ListOrganizationsAsync`. Declará donde la cuenta puede dejar algo sin ser miembro, como un cliente que manda su ubicación. Lo que solo deja un miembro no se declara, y se escribe por qué.
   - Una tabla con RLS se consulta con una función `SECURITY DEFINER` del módulo por cuenta, con su política para `mt_owner` y un índice que empieza por la cuenta (`AccountDeletionDiscovery`).
7. **Toda tabla con datos personales** nombra quién la purga o por qué se conserva (la auditoría, la prueba legal, la identidad anonimizada): el núcleo, en `PersonalDataPurgeTests`; un módulo, en su propia guarda, como `FormsPersonalDataPurgeTests`.

### Retención de los datos del ingreso ([ADR 0062](/decisions/0062-retencion-de-los-datos-del-ingreso))
- Los plazos salen de «Privacidad y retención» de la configuración de Plataforma (`IPlatformSettingsReader.FindRetentionPeriodsAsync`), y sin configuración, de `IdentityRetentionPeriods.Default`.
- Se purgan los códigos, los ingresos (salvo el último exitoso de cada cuenta), las autorizaciones y tokens vencidos o revocados, los comprobantes vencidos para cancelar una baja, las invitaciones cerradas (salvo la última de cada destino de cada persona invitada) y las que vencieron sin aceptarse, una vez registrado su vencimiento en la auditoría, salvo la de quien tiene datos que guarda un módulo. Nunca una vigente.
- Por lotes de 500, en transacciones cortas, por condición y sin auditoría por fila, y sin un rol que saltee RLS: `IdentityRetentionJob` en el alcance global e `InvitationRetentionJob` con `TenantJobRunner`. Una invitación que venció sin aceptarse va de a una, porque borrarla termina una membresía, y esa salida sí queda en la auditoría (`ExpiredInvitationRemover`). El módulo que guarda datos de quien todavía no entró registra dos puertos: `IMembershipRetentionParticipant`, para que nadie los pierda sin decidirlo, y `IMembershipEndParticipant`, para borrarlos cuando alguien lo decide.
- La purga alcanza a todas las organizaciones, también las suspendidas y las cerradas: primero descubre cuáles tienen algo vencido y entra solo a esas. Su log dice cuántas filas borró, nunca cuáles.

### Otros datos
- **Datos compartidos:** la copia de la persona y su retención legal están en [Personal](/features/personal). Nunca se atribuye historia al dueño actual de un contacto.
- **Chats de WhatsApp:** el contenido se guarda cifrado ([ADR 0065](/decisions/0065-contenido-del-chat-cifrado)) los días que elige cada organización, dentro del máximo de Plataforma; el detalle está en [WhatsApp](/features/whatsapp).
- **Exportación personal.** Incluye solo la cuenta, el espacio Personal y la copia de los chats vinculados. Los datos que una persona le entregó a una organización se piden a esa organización. La copia de una conversación del Asistente excluye los adjuntos y los hilos en que no se puede acreditar que la información sea propia.
- **Al sumar datos personales**, clasificalos en el [inventario](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/almacenamiento/10-almacenamiento-hibrido/inventario.md). Implementá `IAccountDataExportSource` en el área dueña siguiendo `AccountDataExportSource`. Registrá la fuente con su módulo incluso si está apagado. Proyectá campos explícitos, escribí por tandas y verificá dos cuentas, otra organización y el retiro del módulo. En `StorageLocationTests` vinculá cada tabla propia con su fuente o indicá el motivo concreto por el que se excluye. `AccountDataExportSourceTests` controla el registro de todas las fuentes instaladas.
- **Rechazos por un destino ocupado o inexistente:** no mandan códigos ficticios ni avisan al dueño; el resultado privado para el operador exige que pruebe su identidad.
- **Comprobantes fiscales (sin programar):** se conservan durante el plazo fiscal; no los borran desconectar el proveedor, quitar el módulo ni un pedido de borrado.

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Guardar solo un sí o un no como prueba, o editar un legal publicado | se pierde la versión aceptada y el momento | `LegalAcceptanceTests` comprueba la versión aceptada. La inmutabilidad del contenido se revisa aparte |
| Borrar la auditoría, la identidad o la prueba legal en la baja | se pierde el historial | el [arnés del cambio](/guides/reglas-del-cambio) frena borrados directos reconocidos. `AccountDeletionProcessingTests` comprueba la anonimización |
| Abrir otro alcance o transacción en el participante de baja | se puede limpiar la organización equivocada o confirmar solo parte de la baja | el arnés detecta llamadas directas. `AccountDeletionParticipantsTests` prueba el alcance y la repetición |
| Limpiar en una organización algo que deja quien no es miembro sin declararla en `ListOrganizationsAsync` | la baja no entra ahí y el dato queda para siempre | el método es obligatorio. `AccountDeletionProcessingTests` prueba el recorrido, y la prueba de baja de cada módulo usa una cuenta que nunca fue miembro. Que no falte una fuente lo mira la revisión |
| Saltear la gracia de la baja o incluir datos privados de la empresa en la exportación personal | la persona puede arrepentirse; lo de la empresa no es suyo | `AccountLifecycleTests` comprueba el límite exacto. `AccountDeletionTests` y `AccountDeletionProcessingTests` cubren solicitud y ejecución. La [exportación personal](/features/identidad) se controla con `DataExportTests`, `DataExportProcessingTests` y las pruebas de cada fuente |
| Usar las copias de `AspNetUsers` como fuente de contactos o consultar identidad desde un módulo | los contactos se resuelven por `LoginMethods` a través de adaptadores autorizados | el arnés avisa en módulos y frena comparaciones directas reconocidas del valor de ingreso en readers y repositorios. `IdentityStorageAccessTests` controla los accesos globales |
| Activar un método sin probar la posesión, o dejar la cuenta sin un método propio activo | se toma una cuenta ajena | `AccountMethodsHttpTests` y `AccountSessionActionsTests` prueban la posesión y el rechazo al quitar el último método |
| Una tabla con datos personales sin purga declarada, o purgar con un rol que saltea RLS | el dato quedaría para siempre o cruzaría organizaciones | `PersonalDataPurgeTests` revisa las tablas del núcleo por nombre de columna. El aislamiento y la cobertura de cada módulo requieren pruebas propias |

## Copiá de
- `Domain/Legal/LegalDocument.cs` y `LegalAcceptance.cs`.
- `Domain/Authentication/LoginMethod.cs` y `Application/Services/Identity/LoginMethodEditor.cs`.

## Lo verifica
- `PersonalDataPurgeTests` exige una política para las tablas del núcleo con columnas personales reconocidas.
- `IdentityRetentionTests` prueba los plazos de códigos, ingresos, sesiones, contadores de cuota y comprobantes para cancelar una baja.
- `AccountDeletionParticipantsTests` y `AccountDeletionProcessingTests` prueban el alcance, a qué organizaciones entra, la reserva, los reintentos y la anonimización de la cuenta.
- `InvitationRetentionTests`: qué invitaciones se borran, cuáles quedan, a quién conserva un módulo y qué pasa si alguien las cierra a la vez. `InvitationRetentionAdversarialTests`: una organización suspendida o cerrada también se purga, después de registrar cada vencimiento. Que un módulo nuevo con datos de una persona invitada registre los dos puertos lo mira la revisión.
- `ApplicationPublicApiTests`: la decisión de borrar vive en Application. Cada módulo con datos personales lo comprueba en su propia prueba de mantenimiento.
- `IdentityStorageAccessTests`: solo los adaptadores declarados leen las tablas globales de identidad.
- `SensitiveToStringLoggingTests`: un pedido con datos personales no los muestra al loguearse.

## Detalle
[Identidad](/features/identidad) · [Personal](/features/personal) · [ADR 0035](/decisions/0035-baja-de-cuenta) · [ADR 0062](/decisions/0062-retencion-de-los-datos-del-ingreso)
