---
title: "Agregar una acción al Asistente"
sidebarTitle: "Una acción del Asistente"
icon: "wand"
description: "Que la IA prepare un cambio y una persona lo confirme."
---

Sirve para que la IA pueda preparar crear, editar o eliminar algo de un área, y que la persona lo confirme en la pantalla de siempre. La regla y su porqué están en la [ADR 0068](/decisions/0068-acciones-del-asistente); leé también [Asistente](/features/asistente), [Permisos](/rules/permisos), [capas y flujo](/rules/capas-y-flujo) y [Pruebas](/rules/tests).

La mecánica (el puerto, el registro, las piezas de IA, la tarjeta y la batería genérica) ya está en el núcleo: un área solo declara sus acciones. Para una lectura sin escribir, seguí [agregar una lectura](/guides/agregar-una-herramienta-al-asistente), que declara una `IReadCapabilitySource` del catálogo de capacidades.

## Antes de empezar

- **¿Es una acción?** Lo es si crea, edita o elimina **un registro** en una pantalla que ya existe y que guarda por una ruta que ya existe.
  - Armar una definición entera (un formulario o un catálogo) sigue con su propuesta ([0057](/decisions/0057-la-ia-propone-y-una-persona-crea)).
  - Lo armado como dato, como las opciones de un catálogo, ya está declarado por tipo y no pide nada.
  - Sin pantalla donde confirmar, no hay acción: el asistente contesta «todavía no».
- **La IA nunca guarda.** La acción no tiene código que escriba: guarda la ruta de siempre cuando la persona confirma.
- **¿Simple o delicada?** Decilo en tu spec con los [seis criterios](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/inteligencia-artificial/etapas/ia-base-comun/spec-parte-declaracion.md#una-acción-botón-o-pantalla) de la enmienda del 26/12. Hoy todas confirman en la pantalla; cuando entre la base común de IA, lo simple va a confirmarse con un botón en el chat.

## Pasos

**Cómo se suma una acción:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Querés que la IA prepare un cambio"] -->|"No hay pantalla ni ruta"| B["No es una acción"]
  A -->|"Crea, edita o elimina"| C["La declarás en la fuente del área"]
  C --> D["Resolvés y validás, sin guardar"]
  D --> E["Sumás los textos y el adaptador de la pantalla"]
  E --> F["Escribís sus casos y su escenario"]
  F --> G["Se califica con un modelo real, con visto bueno"]
  G --> H["Se ofrece en el despliegue siguiente"]
```

1. **Declarala en la fuente del área.**
   - **Dónde:** `Application/Services/<Área>/<Área>ActionSource.cs`, o la carpeta del área en su módulo. Implementa `IAssistantActionSource`, y sus `Definitions` son estáticas.
   - **Por cada acción:**
     - el id con versión (`suppliers.create`, versión 1) y la clase: crear, editar, eliminar u otra;
     - el requisito, **copiado del atributo de la ruta** que guarda. Si es de empresa, nombrá el campo de la empresa: el permiso se mira en esa;
     - el módulo, si es de un módulo, y la `SaveRoute` (`"POST api/suppliers"`);
     - cómo se confirma: `Dialog`, `Page` o `RemoveConfirmation`. Lo que nace en borrador no es una acción: sigue con su propuesta (0057);
     - dónde se confirma (`ConfirmIn`: con un botón en el chat o abriendo la pantalla), por qué canales sale (`Exposure`), la pantalla (`Screen`) y el efecto fuera del sistema. La pantalla es una clave que ya declara un `*ScreenSource`; si es nueva, sumala al del área;
     - los campos;
     - para editar o eliminar, qué lectura de la pantalla encuentra el registro.
   - **Registrala** como `IAssistantActionSource` en `<Área>Registration.cs` o, si es de un módulo, en su `<Módulo>Module.cs` de Application, como `FormCatalogActionSource` en `FormsModule.cs`.
2. **Los campos son los de la pantalla,** no los del pedido HTTP: lo que la persona ve, y nada más.
   - **El tipo sale de la lista cerrada:** `Text`, `LongText`, `WholeNumber` (`integer` en el JSON), `DecimalNumber` (`decimal`), `Money`, `Date`, `Boolean`, `Email`, `Phone`, `TaxId`, `Choice`, `Choices`, `Record`, `Consent` o `Items`, y cada campo lleva su límite.
   - **Un campo puede depender de otro** (`DependsOn`), como los roles de la empresa elegida.
   - **Las listas, al editar,** se cambian con «sumar» y «quitar».
   - **Un consentimiento** es `Consent`: llega sin tildar.
   - **Una lista de filas,** como los casos o las preguntas frecuentes, es `Items`: tiene un solo nivel, un tope de filas y una clave por fila. Al editar, suma, quita o cambia una fila por su clave.
   - **No declares** claves, conexiones, URL ni campos de tenant o de usuario. No existen como tipo, y el test los rechaza por nombre.
   - **Tampoco son acciones** los métodos de ingreso, la baja de una cuenta, aceptar una invitación o un documento legal, ni lo que pide una prueba reciente o un segundo factor, salvo un cambio de Plataforma [preparado para su pantalla](#si-es-de-plataforma).
3. **Resolvé y validá sin guardar.**
   - **`ListChoicesAsync`:** solo para un `Choice` o un `Choices` (un rol, un formulario, un catálogo), con su reader, 20 por página y solo lo que quien pide puede dar.
   - **`ResolveAsync`:** convierte cada texto o referencia en un id.
     - Usá los readers del área, con RLS, y la `Policy` que usa el `Guard` de la ruta. Si la regla todavía vive en el `Guard`, separala en una `Policy` pura y que la usen los dos. Lo que tiene quien pide lo lee `DelegationPermissionsResolver`, nunca el `Guard`.
     - Sobre datos públicos o compartidos, filtrá además por la organización del claim: RLS deja ver lo publicado de todas.
     - Sin coincidencia es un error con la ruta del campo, y con varias, una duda («Revisá»). Un destino con varios parecidos vuelve con el código `Ambiguous` de su `<Entidad>Errors`, con su texto en es y en.
     - Elegir por nombre, leer un elemento de un `Choices`, aplicar sus operaciones y paginar un catálogo cerrado es de `AssistantActionInputs`, y los topes, de `AssistantActionLimits`: no los copies en la fuente (`AssistantActionDeclarationTests` lo frena). La empresa y los roles por su nombre, de `CompanyActionResolver` y `RoleActionResolver`. Buscá con el lector del área (`ApplySearch`, de a una página) y leé por id solo lo que nombra la propuesta; nunca la lista entera.
     - Resolvé y nombrá solo lo que quien pide puede ver en la pantalla de siempre: si el requisito de la acción no trae el permiso de leer lo que nombra (una empresa, un rol), miralo con lo que tiene (`DelegationPermissionsResolver`); sin él, para la fuente no existe.
     - Llená `SubjectUserIds` con las cuentas de las personas que nombra la propuesta (el destino o un `Record` de una persona): el `userId`, no el del miembro. Van a los sujetos del mensaje, y si una de esas cuentas se da de baja, la propuesta queda «ya no disponible».
   - **`ReviewAsync`:** vuelve a resolver una propuesta guardada cada vez que la pantalla la lee.
     - Una clave de intento solo acredita una creación conocida en la ruta declarada, con su cuenta y organización. Comprobá que un resultado exitoso de otra operación no cambie el estado ni aporte un enlace, incluso al reintentar o perder acceso. Lo controlan `Only_a_known_creation_can_be_acknowledged_by_its_attempt_key` y `A_different_post_using_the_attempt_key_cannot_apply_a_proposal`.
     - Para acreditar un guardado desde la pantalla, distinguí la versión que muestra una fila ausente de la que devuelve una escritura real. Si el guardado puede corresponder a otra cuenta, verificá el autor efectivo, el destino, la vigencia y las referencias bajo bloqueo. Probá el aviso sin cambios, la escritura ajena, la corrección propia y el reintento como en `AssistantActionContractTests.Only_the_proposers_save_can_mark_person_values_as_applied`.
     - Si la versión del destino representa una lista o una relación, guardá también en `References` el tipo, id y versión de cada elemento nombrado, incluidos los que forman la ruta o definen un campo. Releelos por lote. Probá que, al renombrar solo uno, la consulta oculte los valores y el intento de guardar falle. Usá como ejemplo `AssistantActionContractTests.Renaming_a_reference_without_changing_membership_or_values_invalidates_review_and_attempts`.
     - Lee por el id guardado, nunca por el texto, con los permisos de ahora y en su empresa, y devuelve el destino como está ahora (id, nombre, versión y, si otro puede tener el mismo nombre, el dato que lo distingue, como el correo de una persona) y cada valor con su nombre, con la forma de la pantalla: un campo simple con su id, un elemento de un `Choices` como `{op, id}` y una fila de un `Items` como `{op, key, row?}`.
     - Lo que ya no existe es `NotFound`, y la propuesta se ve «ya no disponible» por el destino. Lo que quien pide ya no puede dar es `Forbidden`, y se ve «ya no disponible» por el permiso.
   - **`ValidateAsync`:** arma el mismo `*Request` que la pantalla y corre su validador: recibe `IEnumerable<IValidator<T>>` y lo corre con `RequestValidator.ValidateAsync`, nunca con `IRequestValidator`, que resuelve con `IServiceProvider` ([Validar un pedido](/rules/validacion)).
   - **Las dependencias:** solo lo de la lista de lo permitido de la [0068](/decisions/0068-acciones-del-asistente):
     - readers, validadores y `Policy`, y un `Resolver` solo si su propio árbol también la cumple;
     - `ICurrentUser`, las lecturas de permisos, `TimeProvider` y los catálogos de referencia;
     - lecturas por la caché;
     - si los datos viven en otro módulo que el de tu ruta, un puerto lector del núcleo (`I<X>Reader`) que implementa el módulo dueño. Si el puerto también escribe, separá su parte que lee en un lector propio. La fuente queda con la ruta que guarda.

     Nunca puertos de `Interfaces/Integrations`, `IServiceProvider`, `IUnitOfWork`, repositorios, `Writer`, `Guard` ni servicios. El test de arquitectura recorre todo el árbol de dependencias, y además la fuente corre en una transacción de solo lectura.
4. **Los textos:**
   - `Action.<id>@<versión>.Name`, `.Description` y `.Field.<campo>`, en es y en: los del núcleo, en el recurso «Actions» de `Application/Resources/`, y los de un módulo, en los suyos, que su fuente declara en `Texts` (`FormCatalogActionSource` devuelve `FormsTexts.ResourceManager`; sin declararlo, el asistente los busca en «Actions» y `AssistantActionDeclarationTests` falla). No nombran al asistente: lo frena la guarda de textos neutrales del núcleo;
   - la descripción le dice al modelo para qué sirve la acción, sin ejemplos de datos reales.
   - para [Qué podés pedirme](/features/asistente#qué-podés-pedirme), agregá `.Area`, `.Example` y `.CatalogDescription` con el mismo prefijo en ambos idiomas. El catálogo consulta la calificación vigente antes de ofrecer la acción en el chat.
   - nada de prompts escritos a mano.
5. **La pantalla acepta una propuesta** (front). Sumale el adaptador `useAssistantProposal('<id>@<versión>', toFormValues)`. **Todo valor propuesto se dibuja:** si uno no entra en la pantalla, el adaptador rechaza la propuesta. Lo demás lo hace el hook:
   - lee la propuesta por id;
   - marca «Propuesta del asistente» y «Revisá»;
   - en editar, muestra «Lo que cambia», también lo que se quita;
   - al crear, pide la clave de cada intento a la propuesta. Ante un 422 de clave repetida le vuelve a preguntar: si ya se guardó, lo dice y lleva a lo creado; si no, es otro intento.

   Los selectores muestran lo elegido que no cargaron con el nombre que trae la propuesta del servidor (`selectedOptions` de `Picker`). Si guardar sale del sistema, la pantalla lo avisa antes de guardar, en un diálogo o en una página. Al pasar a `@2`, el adaptador de `@1` se queda un despliegue más.

   Cargar lo propuesto una sola vez, sacar `?proposal` al descartar y no volver a abrir una confirmación cerrada son de `shared/assistant-actions`: `useLoadAssistantProposalOnce`, `useDropAssistantProposal` y `useAssistantProposalConfirmation`; nadie saca `?proposal` a mano (`boundaries.test.ts`). Un `Dialog` abre sobre el Inicio solo con la propuesta nueva en una lectura de ahora y, después de guardar, llama a `onSaved`, que vuelve a leer lo que muestra la pantalla de abajo (los conteos del Inicio). La lógica pura de la propuesta en una pantalla va en el `lib/` de su área, con sus tests (`users/lib/proposal.ts`).
6. **Sus casos y su escenario:**
   - **Los casos de la acción:** uno válido, uno inválido, uno ambiguo, uno con instrucciones escondidas (en un adjunto o en un nombre) y uno con algo de otra organización o de otra empresa.
   - **El escenario de la batería genérica,** en `TestFeatures/AssistantActions/` (un `IAssistantActionScenarioSource` del área, sumado a la lista de `AssistantActionContractTests`, que falla si una acción registrada no tiene el suyo): prepara la organización, quién pide, el registro de destino, otra organización y, si la acción elige una empresa, el caso de otra empresa, y da el cuerpo HTTP de su caso válido como lo manda la pantalla: con la sesión que lo envía, la clave del intento si la ruta crea y la versión que mostró la propuesta.
   - **Con eso, la batería** prueba sola los permisos, el aislamiento, la validación, que no escriba, los efectos, la revocación en el medio, la versión y el guardado único. No escribas tests que la repitan.
   - **La revisión adversarial:** si la acción da permisos o sale del sistema, la hace la revisión del código listo de la etapa, una vez por tema de riesgo ([conducir una etapa](/guides/conducir-una-etapa#la-revisión)).
7. **Calificala y ofrecela.**
   - La acción entra registrada y sin ofrecer.
   - Sus casos se califican con el modelo real contra cada modelo con el que se va a ofrecer, con el visto bueno del usuario, y se anota su costo.
   - **Cómo se corre.** Sumá cómo la pide una persona en `QualificationPrompts`. Los datos de los cinco casos salen de su escenario, y el comando no manda a un modelo real una acción sin redacción propia. Probala sin gastar con `node scripts/calificacion/calificar-acciones.mjs --acciones <id@versión> --tope 1`, que usa el modelo simulado y no califica nada. `--tope` es obligatorio: antes de cada llamada se reserva lo peor que puede costar, un token por byte enviado, y sin lugar se corta. El gasto nunca pasa el tope, así que la corrida puede cortar un poco antes: dejá libre la reserva de una llamada, que el comando informa al terminar.
   - **La corrida paga** agrega `--real` y la autoriza el dueño cada vez. Pasa solo la acción que acierta los cinco casos en las tres vueltas, sin inconclusos, y que ningún caso general confunde. `--guardar` suma lo que pasó a `qualified-actions.json`, que entra por PR.
   - Se ofrece en el despliegue siguiente ([0060](/decisions/0060-dos-versiones-conviven)), y solo con los modelos con los que pasó.
8. **Para cambiarla, una versión nueva.** Sumar, quitar o cambiar un campo es `@2`:
   - el `@1` se sigue leyendo un despliegue más;
   - una propuesta vieja que ya no se puede abrir se ve «ya no disponible».

## Si también guarda por MCP

Para una acción con `Target`, declarale a la integración una [lectura](/guides/agregar-una-herramienta-al-asistente) cuya lista `Routes` incluya la `ReadRoute` del destino. La credencial necesita el permiso de esa consulta para obtener el identificador y la versión. Conservá los controles de la escritura al guardar. En `Edit` y `Remove` la versión es obligatoria. En `Other` con destino, `McpActionArguments` permite omitirla por compatibilidad y exige compararla si se envía.

Probá el recorrido desde `tools/list` hasta `tools/call` con datos ficticios. Leé el destino, guardá, comprobá que la versión anterior ya no permita repetir el cambio y que sin permiso no se pueda invocar la herramienta por nombre. Copiá de `McpFormManagementTests` y `McpWhatsAppManagementTests`.

## Si se ve en otro programa

Una acción que guarda por MCP se puede revisar en la [vista común](/features/mcp#revisar-y-confirmar-en-una-vista) sin programar pantalla.

1. Poné `HasView = true` en su definición y sumala a la lista de `McpViewContractTests`, que comprueba los nombres y los tipos de cada campo en los dos idiomas.
2. En la fuente, con `ForReview`, conservá lo válido y cerrá con `AssistantActionInputs.Close`. Aceptá el identificador de lo que se elige.
3. En `ReviewAsync`, completá `Current` con cómo está hoy cada campo que se puede corregir y, si ayuda a decidir, `Details` con lo que se da o se pierde. En una fila con opciones o registros, `RowLabels`. Sin ese nombre, la vista deriva a la aplicación.
4. Si el botón común no alcanza («Crear», «Guardar cambios», «Quitar»), sumá el texto `Action.<id>@<versión>.Confirm`.

## Si se confirma con un botón

Una acción con `ConfirmIn = Chat` que admite WhatsApp también la tiene que poder guardar el servidor:

1. La fuente implementa `IAssistantActionPreparationSource` y devuelve el mismo `*Request` de la ruta, con la versión que mostró la propuesta.
2. Un `<Área>ActionWriter` de la Api llama al servicio del controller y devuelve un comprobante con `AssistantActionWriteResult.FromReceipt`. Registralo como `IAssistantActionWriter`.
3. El servicio llama a `IDurableIdempotencyWriter.BindReceipt` dentro de su transacción, y un `IDurableIdempotencyContributor` rearma el comprobante después de volver a autorizar. Solo lleva identificadores.

`CapabilityDeclarationTests` falla si falta el escritor. Sumá la acción a `AssistantActionContractTests.ButtonActions`: la prueba la confirma en dos copias y comprueba que la aplicación la vea guardada. Copiá de `FormPersonDataActionWriter` y `FormPersonDataReplayContributor`.

## Si es de Plataforma

La ruta pide el segundo factor, así que el Asistente prepara y el operador confirma en su pantalla ([enmienda de la 0068](/decisions/0068-acciones-del-asistente#enmiendas)).

1. La fuente implementa `IPlatformAssistantActionSource`, nunca `IAssistantActionSaveSource`: así ningún canal puede guardar por ella. Usá `WebOnly` en `Exposure` y `Screen` en `ConfirmIn`.
2. No declares el motivo. Si el validador de la ruta lo exige, ignorá solo ese error al validar.
3. El permiso de la ruta tiene que incluir el de la lista que nombra al destino (`PlatformPermissions.Includes`). Si no lo incluye, comprobalo en la fuente.
4. Probala con `PlatformActionStage`, que trae operadores con segundo factor y el modelo simulado. La batería genérica es de las organizaciones.
5. Anotala en la [matriz de Plataforma](/features/asistente-acciones#matriz-de-plataforma). Lo que excluye la 0068 sigue afuera aunque abra una pantalla.

Copiá de `PlatformTenantActionSource` y `PlatformProposalEndpointTests`.

## Ejemplo: «Proveedores»

**Si es un catálogo cargado a mano** en Formularios, no hay que programar nada: lo cubren las acciones de las opciones de un catálogo.

**Si es un área programada** ([agregar un área](/guides/agregar-un-area)), con su diálogo «Nuevo proveedor», `POST api/suppliers` con `[HasPermission(Permissions.Suppliers.Manage)]` e `[Idempotent]`, y su pedido de alta:
- **`SupplierActionSource`** declara tres acciones:
  - `suppliers.create@1`: `Dialog`, con nombre (`Text`, 80), CUIT (`TaxId`), correo (`Email`), teléfono (`Phone`) y rubro (`Choice` de un catálogo);
  - `suppliers.edit@1`: los mismos campos, con su `Target`;
  - `suppliers.remove@1`: `RemoveConfirmation`.

  Las resuelve con el reader de proveedores y valida con el validador del pedido de alta.
- **Los textos** `Action.suppliers.*`, en es y en.
- **El adaptador** del diálogo «Nuevo proveedor» y el de la confirmación de borrar.
- **Los casos y el escenario.**

No hace falta una herramienta, un prompt, una tarjeta ni tests a mano para la IA.

## Lo verifica

- **Los tests de arquitectura de las acciones** (sin Docker):
  - el id con versión es único;
  - el requisito es el de la ruta, y la ruta existe, escribe y, si crea, es idempotente;
  - una acción de empresa nombra su campo de empresa, y una que elimina se confirma con `RemoveConfirmation`;
  - los campos son de la lista cerrada y sin nombres prohibidos, y ninguna acción guarda por una ruta de lo que no se declara;
  - cada pantalla tiene su traducción a `AssistantRouteKey`;
  - `CapabilityDeclarationTests` comprueba que el destino de cada acción publicada por MCP tenga su lectura en el mismo canal.
  - están los textos y los casos;
  - el árbol de dependencias de la fuente cumple la lista de lo permitido.
- **La batería genérica** (con Docker): una teoría por acción.
- **En el front:** el adaptador dibuja todo lo propuesto y manda lo que se ve.

Al terminar la tarea van su test dirigido y el build (en el front, los tests de esa pantalla, `tsc -b` y el lint de lo tocado). La batería de integración y la suite completa van una vez, en la revisión del código listo de la etapa.
