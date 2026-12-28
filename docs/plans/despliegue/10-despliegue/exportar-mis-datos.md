# Exportar mis datos · KAN-65

**Estado:** en curso · La verificación de la infraestructura de destino queda en I1.

**Quién:** lo programa Codex. Lo revisa quien escribió el plan, contra este documento y la [condición de cierre](../../../guides/condicion-de-cierre.md), con la revisión adversarial en B3 y B5, y después el coordinador. Arranca con el [trabajo 12](../../trabajos-de-fondo/10-tareas-de-plataforma/plan.md#jobs) en `main` y el aviso del coordinador: hasta entonces `messaging.route_message` es de ese trabajo.

**26/12/2026.** Ezequiel decidió tenerlo **antes de abrir el servicio**. Reemplaza lo del 29/11, que lo dejaba para después del lanzamiento. No espera el despliegue: se programa y se prueba en local. El [procedimiento manual](../../../operations/runbook.md) queda para quien no puede entrar a su cuenta.

## Qué se construye

En **Mi cuenta › Privacidad**, la persona toca **Exportar**. Los datos se preparan aparte y le llega un correo con un enlace. Al abrirlo, entra con su cuenta y se descarga `mis-datos.json`. El enlace sirve 48 horas y se puede usar más de una vez.

- **Quién.** Cada persona, solo lo suyo, entrando como persona o como empresa: el archivo es el mismo. Un operador de Plataforma no, porque su cuenta es exclusiva de Plataforma y no tiene espacio personal. Nadie lo pide por otro.
- **Sin correo verificado** no se puede pedir, y la pantalla dice cómo agregarlo.
- **Un pedido a la vez.** Si ya hay uno preparándose, tocar de nuevo devuelve ese, sin otro archivo ni otro correo.
- **Al pedir la baja de la cuenta,** el enlace deja de servir y el archivo se borra.

**Por ejemplo:** Ana lo pide a las 10:00. A las 10:01 le llega el correo. Lo abre a la noche, entra y lo descarga. A los tres días el mismo enlace dice «Este enlace venció. Volvé a pedir tus datos.».

## Qué no entra en el archivo

**Decidido por Ezequiel el 26/12/2026:** lo que la persona le respondió a una empresa, en un formulario o un chat, queda afuera. El archivo nombra las organizaciones con las que tuvo trato y dice que eso se le pide a cada una. Es lo mismo que dicen la [regla](../../../rules/datos-personales.md) y el procedimiento manual.

**Por ejemplo:** Ana le respondió a una clínica un formulario con sus síntomas. Su archivo nombra a la clínica, sin las respuestas.

Su copia de los chats que vinculó en «Mensajes» sí entra, porque es suya. Antes de abrir conviene confirmarlo con quien asesore en datos personales. Si cambia, se suma una fuente más, sin rehacer el resto.

## Pantallas

Rige [V5C-C02](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/design/estudio/V5C-Personal/README.md), pasos 34 a 45, con su par `M-V5C-C02`: son las situaciones 25 a 36 de E26. Los textos y el recorrido «Pedir mis datos» salen de los tableros `Cuenta` y `M-Cuenta`, aprobados el 20/10. No hay que dibujar nada nuevo. El destino del aviso sale de `dataExportEmail` en la lista de métodos de ingreso. Se elige el principal verificado disponible y luego el primero por identificador, incluido el contacto verificado de Google.

| Situación | Qué se ve |
|---|---|
| Pidiendo | El botón dice «Pidiendo…» y queda apagado |
| Pedido | «Recibimos tu pedido. Te mandamos tus datos por correo cuando estén listos.» |
| Sin conexión | «No pudimos conectarnos. Revisá tu conexión.», con **Reintentar** |
| Muchos pedidos | El aviso de siempre, con cuánto esperar |
| Sin correo verificado | El botón apagado y una ⓘ. Los dos abren «No podemos mandarte tus datos», con qué hacer |
| Desde el correo | «Descargando tus datos…» y después «Descargamos tus datos.» |
| Venció | «Este enlace venció. Volvé a pedir tus datos.» |
| De otra cuenta | «No encontramos esos datos en tu cuenta. Si los pediste con otra, entrá con esa.» No dice si el pedido existe |
| Falló la descarga | «No pudimos descargar tus datos. Probá de nuevo.», con **Reintentar** |

## Contrato

Base `/api/me/data-export`, con `[Access(Consumer, Business)]`. La cuenta sale de la sesión: ningún dato del pedido la elige. No pide segundo factor ni permiso de empresa.

| Ruta | Entrada | Éxito | Errores propios |
|---|---|---|---|
| `POST` | `{ confirmedEmail }` · `[Idempotent]` | 202 `{ id, state, requestedAtUtc }` | 400 `Identity.DataExport.EmailRequired` · 409 `Identity.DataExport.AccountUnavailable` o `Identity.DataExport.EmailChanged` |
| `GET /{id}/download` | — | 200 JSON, adjunto `mis-datos.json`, `no-store` y `nosniff` | 404 `NotFound` y `Expired` · 409 `NotReady` y `Failed` · 503 `StorageUnavailable` |

- Los códigos de la segunda fila llevan el mismo prefijo. Un pedido ajeno, inexistente o retirado da siempre `NotFound`. `Expired`, `NotReady` y `Failed` solo los ve su dueño.
- La persona confirma el correo que mostró Mi cuenta. El servidor compara `confirmedEmail` con el correo habilitado que le corresponde al titular. Si la pantalla quedó vieja, responde 409 y pide volver a confirmar. Si falta el dato o el formato es inválido, responde 400.
- Dos pedidos al mismo destino mientras se prepara la copia devuelven el mismo `id`. Cambiar el principal no redirige el aviso en curso. Si el destino anterior perdió validez, solo una confirmación nueva puede reemplazarlo mientras sigue pendiente. No se encola un segundo trabajo.
- El límite es el general por persona. No suma un perfil a la [lista cerrada](../../../rules/cuotas.md).
- El correo lleva `/cuenta?dataExport={id}`, sin token ni datos. Sale por correo y nunca por WhatsApp.

## El archivo

JSON con `schemaVersion: 1`, `requestedAtUtc`, `generatedAtUtc` y estas secciones. Fechas UTC con `Z`, `null` sin dato. Se escribe por partes: nunca se junta entero en memoria.

| Sección | Qué lleva | De dónde sale |
|---|---|---|
| `account` | Nombre, idioma, zona, contactos de ingreso, ingresos que siguen guardados y aceptaciones legales | `AspNetUsers`, `LoginMethods`, `LoginAudits`, `LegalAcceptances` |
| `personal` | Preferencias del espacio Personal; `null` si no tiene | `TenantSettings` de su espacio |
| `organizations` | Las organizaciones de sus membresías y de sus «Mensajes», con el nombre y la aclaración de que lo demás se le pide a cada una | membresías y `WhatsAppConversationLinks` |
| `messages` | Su copia de los chats que vinculó | `WhatsAppLinkedMessages`, módulo WhatsApp |
| `assistant` | Sus conversaciones del acceso Personal, con el nombre de los adjuntos y no su contenido | módulo Asistente |

Nunca salen: datos de la empresa o de otra persona, conversaciones del acceso Empresa, auditoría, huellas, claves, códigos ni enlaces de acceso. **Un módulo apagado también entrega lo que guarda.** Uno retirado se va con su parte.

La clasificación completa está en el [inventario](../../almacenamiento/10-almacenamiento-hibrido/inventario.md#datos-personales).

## Datos y proceso

**`platform.DataExports`:** cuenta, estado (`Queued`, `Processing`, `Ready`, `Failed`, `Revoked`), pedido, listo, vence, `FileId` y la referencia opaca `RecipientKey` solo durante la preparación. Un índice único parcial por cuenta para `Queued` y `Processing`. Es central y no lleva datos exportados. El JSON va en `PlatformStoredFiles`.

1. El `POST` guarda el pedido y su mensaje en la misma transacción.
2. El consumidor marca el pedido en preparación bajo el bloqueo de la cuenta y suelta la transacción. Una reentrega puede retomar el mismo pedido. Lee cada fuente dentro del alcance Personal de la cuenta, por tandas, y arma el archivo privado.
3. En otra transacción, revalida la cuenta y el correo confirmado, agrega el archivo, marca `Ready`, fija el vencimiento a 48 horas, encola el correo y programa el vencimiento con un mensaje demorado. Antes de enviar, se comprueba que el correo sigue verificado y habilitado para la misma persona. Si dejó de ser válido, el aviso no sale a otro destino. La persona puede volver a pedir la copia.
4. Al vencer se libera el archivo. **La ruta compara la fecha:** el enlace deja de servir a las 48 horas aunque el borrado tarde.
5. La cola común controla los tres intentos con dos esperas de 30 segundos y un minuto. Ante interrupciones aplica `RetryThenClose`. Agotados los intentos, `GiveUpAsync` marca `Failed` únicamente si el pedido sigue pendiente. La persona puede pedir otra copia. La primera publicación gana bajo el mismo bloqueo de cuenta. Las entregas que llegan tarde descartan su archivo temporal sin repetir el correo ni modificar una copia lista o revocada. Si el propio cierre se interrumpe antes de confirmar, la recuperación común de arranque vuelve a emitir la señal para el pedido pendiente.

## Lo que cambió desde el plan de octubre

| Antes | Hoy |
|---|---|
| Alcanzaba con declarar el mensaje | También va en `messaging.route_message`, con su migración desde la última de `main`, y en `recuperar-colas.sql` ([RabbitMQ](../../../rules/rabbitmq.md)). `MessagingSchemaDriftTests` lo exige |
| El archivo se agregaba desde el espacio Personal | `StoredFileWriter` lo rechaza ahí: se agrega en el alcance global |
| Limpieza propia | La del núcleo. El uso se declara con `IFileUseContributor` |
| El JSON pasaba el control de contenido | `FileContentInspector` no lo reconoce. Se admite solo para este uso, que escribe el servidor |
| Un aviso nuevo era solo una plantilla de correo | `AccountNotice` también lo recorren WhatsApp y la vigencia de envíos: ahí se excluye y se fija que vence con el enlace |
| Tableros `Cuenta` | Manda la versión compacta, V5C-C02 |

## Matriz por operación

| Operación y ruta | Acceso y dueño | Asistente | Lectura interna y reporte | WhatsApp | MCP | Prueba |
|---|---|---|---|---|---|---|
| Pedir · `POST` | Persona o Empresa, su propia cuenta | Explica qué es y abre Mi cuenta. No lo pide: junta todos los datos de una persona, así que se confirma en la pantalla | — | Empleado: el enlace a Mi cuenta. Cliente: excluido, su número no prueba quién es | Excluido: la credencial es de una organización | B1, B6 |
| Descargar · `GET` | La misma cuenta | Excluido: el contenido nunca pasa por la IA | Sin reporte: es de una sola persona | Excluido en los dos: el archivo no sale por un chat | Excluido, mismo motivo | B5, F2 |
| Preparar y vencer · mensajes | Proceso global, por cuenta | — | — | — | — | B2, B4, B5 |

## Tareas del back

| # | Qué hace | Archivos | Copia de | Prueba |
|---|---|---|---|---|
| B1 | Contrato, tabla y pedido, con sus errores y textos | `Domain/Legal/DataExport.cs`, `Application/Services/Legal/`, `Controllers/Account/DataExportsController.cs`, migración | `AccountDeletionController` | `DataExportTests`: dos cuentas, los dos accesos, Plataforma rechazada, sin correo, doble pedido con claves distintas y a la vez |
| B2 | Mensajes `identity.prepare-data-export` e `identity.expire-data-export`, con su ruta | `LegalQueuedMessageContributor`, migración, `recuperar-colas.sql`, tabla de trabajos de fondo | `NotifyAccountRecovery` | `MessagingSchemaDriftTests`, prueba de la migración |
| B3 | Fuentes: `IAccountDataExportSource` para el núcleo, WhatsApp y Asistente | `Application/Interfaces/Integrations/Legal/`, una por módulo | `IAccountDeletionParticipant` | Una por fuente: solo lo de esa cuenta, módulo apagado, teléfono que cambió de dueño, más de una tanda |
| B4 | Preparar, guardar, avisar y retomar | `DataExportProcessingService`, `IFileUseContributor`, `AccountNotice` y plantilla de correo, participante de arranque | `AccountRecoverySafetyNetParticipant` | `DataExportProcessingTests`: dos copias, agotamiento y nuevo pedido, corte antes y después de guardar, un solo correo, correo quitado mientras se prepara |
| B5 | Descargar, vencer y retirar con la baja | ruta de descarga, participante de baja | `StoredFileResults` | 48 horas exactas, otra cuenta, baja mientras se prepara y mientras se descarga, almacenamiento caído |
| B6 | Asistente, ficha, manual, regla y guías de retiro | `identidad.md`, `datos-personales.md`, manual de Mi cuenta | — | `PersonalDataPurgeTests`, `ModuleRemovalGuideTests`, denegación por MCP y WhatsApp |

B1 va primero y publica el contrato. B2 y B3 pueden ir juntas; B4 espera a las dos, y B5, a B4. **La revisión adversarial es obligatoria en B3 y B5.**

## Tareas del front

| # | Qué hace | Archivos | Copia de | Prueba |
|---|---|---|---|---|
| F1 | Exportar en Privacidad, con sus estados | `AccountPage.tsx`, `components/DataExportItem.tsx`, `api/dataExport.ts`, textos es/en | `AccountDeletionDialog`, `ImportantNotice` | doble clic, sin red, 429, sin correo, teclado y teléfono |
| F2 | Descarga desde el enlace del correo | la misma pantalla, `saveBlobAs` | `privateDownload.ts`, sin importar el módulo | sin sesión, otra cuenta, vencido, cambiar de cuenta en el medio, quitar el parámetro de la dirección |

## Cómo se verifica

Con dos cuentas y datos parecidos: pedir, abrir el correo, descargar y **leer el archivo entero** buscando algo de la otra cuenta o de una empresa. Repetir con el enlace vencido, con otra sesión abierta, con la baja pedida y con WhatsApp y Asistente apagados. En producción necesita [Azure Blob](plan.md#archivos-y-privacidad) (B3 de E10): se prueba en I1.

## Fuera de esta entrega

Elegir qué exportar, otros formatos, los adjuntos dentro del archivo, un historial de pedidos y exportar los datos de una organización, que es de [Módulos](../../modulos-y-suscripciones/plan.md).
