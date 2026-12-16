# Términos, privacidad y datos personales

**Regla:** usar la plataforma exige aceptar los términos y la privacidad vigentes, con versión y fecha registradas. `LoginMethods` es la única fuente de los contactos de ingreso, y la baja conserva la auditoría y borra o anonimiza cada dato según su política.

## Cómo se hace
1. **Legales:** `LegalDocuments` y `LegalDocumentContents` guardan cada versión publicada por idioma, y no se editan.
2. **Aceptación.** El pedido puede traer una confirmación booleana. Al aceptar, `LegalAcceptances` guarda la cuenta, el documento, la versión y la fecha UTC. La IP y el agente del navegador son opcionales. Al completar la baja, `ClearPersonalMetadata` retira ambos y conserva la prueba.
3. **Registro:** el consentimiento explícito vigente se guarda en la misma unidad de trabajo que crea la identidad; Google entra por un formulario `POST` con antiforgery.
4. **Versión nueva:** `LegalAcceptanceMiddleware` responde 403 `Legal.AcceptanceRequired` a quien tiene que aceptarla.
5. **Contactos de ingreso:** se agregan y cambian con `LoginMethodEditor`, probando la posesión. Los recorridos de registro, invitaciones, métodos y baja están en [Identidad](../features/identidad.md).
6. **Baja:** un módulo con datos personales registra un `IAccountDeletionParticipant`, que trabaja dentro del alcance y la unidad de trabajo de quien lo llama, sin `Enter` ni `SaveChanges` propios. Cada paso es idempotente: la identidad se anonimiza, los contactos se liberan y la auditoría queda.
7. **Toda tabla con datos personales** nombra quién la purga o por qué se conserva (la auditoría, la prueba legal, la identidad anonimizada): el núcleo, en `PersonalDataPurgeTests`; un módulo, en su propia guarda, como `FormsPersonalDataPurgeTests`.

### Retención de los datos del ingreso ([ADR 0062](../decisions/0062-retencion-de-los-datos-del-ingreso.md))
- Los plazos salen de «Privacidad y retención» de la configuración de Plataforma (`IPlatformSettingsReader.FindRetentionPeriodsAsync`), y sin configuración, de `IdentityRetentionPeriods.Default`.
- Se purgan los códigos, los ingresos (salvo el último exitoso de cada cuenta), las autorizaciones y tokens vencidos o revocados, y las invitaciones cerradas (salvo la última de cada destino de cada persona invitada; nunca una pendiente).
- Por lotes de 500, en transacciones cortas, por condición y sin auditoría por fila, y sin un rol que saltee RLS: `IdentityRetentionJob` en el alcance global e `InvitationRetentionJob` con `TenantJobRunner`.
- La purga recorre todas las organizaciones, también las suspendidas y las cerradas (`RunBusinessesAsync`). Su log dice cuántas filas borró, nunca cuáles.

### Otros datos
- **Datos compartidos:** la copia de la persona y su retención legal están en [Personal](../features/personal.md). Nunca se atribuye historia al dueño actual de un contacto.
- **Chats de WhatsApp:** el contenido se guarda cifrado ([ADR 0065](../decisions/0065-contenido-del-chat-cifrado.md)) los días que elige cada organización, dentro del máximo de Plataforma; el detalle está en [WhatsApp](../features/whatsapp.md).
- **Exportación personal (prevista):** solo los datos de la cuenta, de su espacio y de su lado de lo compartido.
- **Rechazos por un destino ocupado o inexistente:** no mandan códigos ficticios ni avisan al dueño; el resultado privado para el operador exige que pruebe su identidad.
- **Comprobantes fiscales (sin programar):** se conservan durante el plazo fiscal; no los borran desconectar el proveedor, quitar el módulo ni un pedido de borrado.

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Guardar solo un sí o un no como prueba, o editar un legal publicado | se pierde la versión aceptada y el momento | `LegalAcceptanceTests` comprueba la versión aceptada. La inmutabilidad del contenido se revisa aparte |
| Borrar la auditoría, la identidad o la prueba legal en la baja | se pierde el historial | el [arnés del cambio](../guides/reglas-del-cambio.md) frena borrados directos reconocidos. `AccountDeletionProcessingTests` comprueba la anonimización |
| Abrir otro alcance o transacción en el participante de baja | se puede limpiar la organización equivocada o confirmar solo parte de la baja | el arnés detecta llamadas directas. `AccountDeletionParticipantsTests` prueba el alcance y la repetición |
| Saltear la gracia de la baja o incluir datos privados de la empresa en la futura exportación personal | la persona puede arrepentirse; lo de la empresa no es suyo | `AccountLifecycleTests` comprueba el límite exacto. `AccountDeletionTests` y `AccountDeletionProcessingTests` cubren solicitud y ejecución. La [exportación personal](../features/identidad.md) sigue prevista, sin ruta ni prueba |
| Usar las copias de `AspNetUsers` como fuente de contactos o consultar identidad desde un módulo | los contactos se resuelven por `LoginMethods` a través de adaptadores autorizados | el arnés avisa en módulos y frena comparaciones directas reconocidas del valor de ingreso en readers y repositorios. `IdentityStorageAccessTests` controla los accesos globales |
| Activar un método sin probar la posesión, o dejar la cuenta sin un método propio activo | se toma una cuenta ajena | `AccountMethodsHttpTests` y `AccountSessionActionsTests` prueban la posesión y el rechazo al quitar el último método |
| Una tabla con datos personales sin purga declarada, o purgar con un rol que saltea RLS | el dato quedaría para siempre o cruzaría organizaciones | `PersonalDataPurgeTests` revisa las tablas del núcleo por nombre de columna. El aislamiento y la cobertura de cada módulo requieren pruebas propias |

## Copiá de
- `Domain/Legal/LegalDocument.cs` y `LegalAcceptance.cs`.
- `Domain/Authentication/LoginMethod.cs` y `Application/Services/Identity/LoginMethodEditor.cs`.

## Lo verifica
- `PersonalDataPurgeTests` (E12) exige una política para las tablas del núcleo con columnas personales reconocidas.
- `IdentityRetentionTests` (E12) prueba los plazos de códigos, ingresos, sesiones y contadores de cuota.
- `AccountDeletionParticipantsTests` (E12) y `AccountDeletionProcessingTests` (E12) prueban el alcance, los reintentos y la anonimización de la cuenta.
- `InvitationRetentionAdversarialTests` (E12): una organización suspendida o cerrada también se purga.
- `IdentityStorageAccessTests` (E2): solo los adaptadores declarados leen las tablas globales de identidad.
- `SensitiveToStringLoggingTests` (E0): un pedido con datos personales no los muestra al loguearse.

## Detalle
[Identidad](../features/identidad.md) · [Personal](../features/personal.md) · [ADR 0035](../decisions/0035-baja-de-cuenta.md) · [ADR 0062](../decisions/0062-retencion-de-los-datos-del-ingreso.md)
