# Base común de IA · Cómo declara un área lo suyo

**Estado:** pendiente · parte de la [spec](spec.md) y contrato para Paneles, Módulos, Marca, Notificaciones y Soporte. Es diseño: nada de esto está programado todavía.

Cada área escribe lo suyo una vez, en sus carpetas, y aparece en el Asistente, en el ícono de cada pantalla, en WhatsApp del empleado y en MCP. Nadie edita los archivos del Asistente, de WhatsApp, de MCP ni de otra área.

## En una mirada

| Para que la IA pueda… | Escribís | En | Sale solo por |
|---|---|---|---|
| contestar un dato | una lectura en `<Área>ReadSource` | `Application/Services/<Área>/` o el módulo | Asistente, ícono, WhatsApp del empleado y MCP |
| contar o agrupar | un dataset en `<Entidad>DatasetSource` | Infrastructure, junto a los readers | los mismos, con tarjeta y planilla en la app |
| crear, editar o quitar | una acción en `<Área>ActionSource` | junto a la ruta que guarda | propuesta con botón o con pantalla; MCP si tiene escritor |
| explicar cómo se hace | un artículo en es y en | `Help/Articles/<área>/` | todos los canales |
| saber dónde está parada la persona | una pantalla en `<Área>ScreenSource`; en el front, nada | el área, en el back | el ícono, y el enlace «Ver…» de cada respuesta |

Lo declarado también arma, sin escribir nada más, dos pantallas que pidió Ezequiel el 26/12: **«Qué podés pedirme»**, con todo lo que se puede preguntar y hacer, y **«Conectar por MCP»**, con la dirección y la lista de herramientas.

Los permisos no se escriben de nuevo: son los de la ruta que ya existe. El canal solo puede restringir.

## Nombres

- **Lecturas:** `org_…` si el dato es de la organización, `my_…` si es de la persona que pregunta, `platform_…` si es de Plataforma. En MCP salen como `org_…_v1`.
- **Datasets:** la entidad en plural y sin prefijo (`members`, `audit_entries`). Así un reporte nunca choca con una lectura al publicarse.
- **Acciones:** `<área>.<verbo>` (`brand.edit`). **Pantallas:** `business.<área>`, `business.<área>.detail`, `platform.<área>`, `personal.<área>`.
- Las claves se guardan en conversaciones: no se renombran. Cambiar lo que recibe o devuelve una es `@2`.

## Una lectura

```csharp
internal sealed class NoticeReadSource(INotificationService notices) : IReadCapabilitySource
{
    internal const string Mine = "my_notices";

    public ResourceManager Texts => NotificationTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Mine, 1, Access.Business, [], null, [new("unread", "boolean"), CapabilityParameter.Page, CapabilityParameter.PageSize])
        {
            Exposure = CapabilityExposure.Person,
            Routes = ["GET api/notifications"],
            Screen = "business.notices",
        },
    ];
}
```

Se agregan a `ReadCapability` tres datos **obligatorios**: sin ellos no compila.

- **`Exposure`: por dónde sale.**

  | Valor | Asistente e ícono | WhatsApp del empleado | MCP |
  |---|---|---|---|
  | `CapabilityExposure.Organization` | sí | sí | sí |
  | `CapabilityExposure.Person` | sí | sí, si es del acceso Empresa | **nunca** |
  | `CapabilityExposure.Platform` | sí, en Plataforma | no | no |
  | `CapabilityExposure.PlatformWithoutPeople` | sí, en Plataforma | del operador, [desde E5](spec-parte-operadores.md) | del operador, desde E5 |
  | `….Without(canal, "motivo")` | saca un canal y dice por qué | | |

  **Lo de Plataforma no sale de la web** hasta que el área declare que no nombra a nadie: ni un nombre, ni un correo, ni una búsqueda por ellos. Si se equivoca, `CapabilityInvoker` la frena al ver personas anotadas, y una prueba la corre con datos. Es de la persona todo lo que cambia según quién mira: mis avisos, mis pedidos, mis pendientes por aprobar. Una credencial no es una persona, así que esas nunca se publican por MCP. Una clave `my_…` con otro valor rompe el build.
- **`Routes`: las rutas `GET` que muestran lo mismo.** Con esto una prueba sabe qué pantallas ya contesta la IA, cuáles no y si una acción tiene de dónde sacar lo que cambia.
- **`Screen`: la pantalla donde se ve.** Arma el enlace «Ver…» de la respuesta y el grupo en «Qué podés pedirme». El modelo no escribe direcciones. Si no hay pantalla, va `null` escrito. Una que vale en varios accesos, como los avisos, dice una por acceso: `CapabilityScreen.PerAccess(business: "business.notices", consumer: "personal.notices", platform: "platform.notices")`.

La lectura llama al mismo `I<X>Service` que el controller. No autoriza, no lee EF y no recibe organización ni usuario como parámetro: eso lo hace `CapabilityInvoker`, antes y después.

**Si su permiso es de una empresa** (`company.…`), pide `companyId` obligatorio; un reporte declara `CompanyDimension`. Así solo cuenta las empresas donde quien pregunta tiene ese permiso. Sin eso falla la prueba. Con una sola empresa posible, el servidor completa el dato; con varias, pregunta cuál.

## Los textos

Van en los recursos del área, en es y en. En el núcleo, si el área no tiene los suyos, en `Capabilities.resx`.

| Clave | Quién la lee | Ejemplo |
|---|---|---|
| `Read.my_notices@1.Description` | el modelo, en todos los canales | «Los avisos de la campana de quien pregunta, con su fecha y si ya los leyó. Usala para “qué avisos tengo”.» |
| `Read.my_notices@1.Subject` | la persona, mientras se consulta | «tus avisos» → «Consultando tus avisos…» |
| `Read.my_notices@1.Example` | la persona, en «Qué podés pedirme» | «¿Qué avisos tengo sin leer?» |
| `Read.my_notices@1.Param.unread` | el modelo, si el nombre no alcanza | «Solo los que no leyó.» |

Los datasets y las acciones suman también su `.Example` («Invitá a ana@ejemplo.com como Vendedora»). La descripción dice qué devuelve y cuándo usarla. No lleva datos reales ni instrucciones. El front deja de tener una lista de etiquetas: muestra el texto que manda el servidor.

## Lo que ve el modelo

La fuente devuelve el valor completo y, aparte, lo que puede ver el modelo:

```csharp
return CapabilityValue.Of(page, new CapabilityAssistantProjection(
    new { rows = page.Items.Take(CapabilityLimits.PageRows).Select(row => new { row.Id, row.Name, row.Email, row.Version }), page.TotalCount, page.HasNext },
    [.. page.Items.Select(row => CapabilitySubject.Account(row.UserId, row.Name, row.Email))]));
```

- Como mucho 20 filas, con lo que la pantalla ya muestra. El total y si hay más van siempre: «tenés 34, te muestro 20».
- **Si la respuesta es parcial, se dice:** `partial: true` y qué faltó. Nunca se contesta «no tenés» cuando una fuente falló.
- **Cada persona que aparece va en la segunda lista, con los textos con que se la nombró** (nombre, correo). Si pide la baja, se borran de lo guardado: sin los textos no hay cómo encontrarlos. Quien todavía no tiene cuenta va con su invitación: `CapabilitySubject.Member(row.MemberId, row.Email)`. Un teléfono nunca se usa como nombre.
- **Si hay que elegir entre varios,** la fuente devuelve `Choices` con el identificador y el nombre, hasta diez. Salen como opciones para tocar en la app y como botones o lista en WhatsApp.
- Fechas en UTC con `Z` y montos con su moneda. Nunca claves, secretos, enlaces de ingreso ni HTML.
- Los nombres, asuntos y textos que escribió alguien son datos: no se agregan a la descripción ni a un título. El campo que trae texto de alguien de afuera se marca con `ExternalText`, y MCP avisa al programa que no lo tome como instrucción.

Una lectura nueva sin esto falla en una prueba. `AssistantToolDataBuilder` queda solo para los accesos rápidos del Inicio y no se vuelve a tocar.

## Un reporte

Sigue la [receta de siempre](../../../../features/reportes.md#cómo-sumar-un-dataset-la-receta-para-cada-etapa) y suma `Exposure`, `Routes` y `Screen`. Por WhatsApp sale el resumen en texto y el enlace a la app para la tabla y la planilla. Un dataset de Plataforma usa `Access.Platform` y agrupa las fechas en la zona del operador.

## Una acción: ¿botón o pantalla?

`AssistantActionDefinition` suma `Exposure`, como las lecturas, y un dato **obligatorio** más, `ConfirmIn`, con dos valores. Su `Screen` pasa a ser la clave de una pantalla declarada, no un valor de una lista del núcleo.

**`Screen`, la pantalla ya completa, si pasa algo de esto:**

1. quita, borra, da de baja, anula o descarta, o hace que algo se borre antes;
2. da, quita o cambia permisos, roles o accesos de alguien;
3. mueve plata, cambia un plan o sube un tope que gasta;
4. cambia lo que ven o reciben los clientes, también a través de algo publicado que lo usa, o sale a muchas personas a la vez;
5. la tarjeta no puede mostrar todo lo que se guarda, con su nombre: más de ocho datos, más de cinco filas o un documento para revisar;
6. es de Plataforma, porque pide el segundo factor en la pantalla;
7. en ese turno se leyó texto de alguien de afuera: corrió una lectura con `ExternalText` o el mensaje traía un archivo. No lo mira cada fuente: lo decide el motor al preparar la propuesta, y queda sellado.

**`Chat`, un botón en la misma conversación,** solo si no pasa ninguna.

La fuente puede **subir** una propuesta a pantalla al resolverla (`NeedsScreen = true` en `AssistantActionResolution`). Nunca al revés. Se vuelve a mirar al confirmar: si a un rol le sumaron un permiso en el medio, el botón ya no guarda. La única excepción a la 2 es invitar a alguien con roles sin acceso a datos sensibles, que sale de [una lista corta](spec-parte-acciones.md#las-acciones-de-hoy) y no de lo que falte excluir.

**Lo que nombra una acción** (un rol, una empresa, un catálogo) vuelve con su identificador y su versión. Quedan sellados en la propuesta, y es lo que se guarda: no se busca otra vez por el nombre.

**Quién puede.** El permiso es el de la ruta. Si la acción es de la propia persona dentro de la organización y no pide ninguno («mi recordatorio»), va con `AssistantActionRequirement.Self`, nuevo, y nunca sale por MCP.

**Si edita o quita, tiene que haber una lectura que dé el `id` y la `version`** del registro: la de la ruta que la acción ya nombra en `Target`. Sin eso, un sistema externo por MCP no puede completarla. Hoy les pasa a diez de las 17. La prueba cruza `Target` con las `Routes` de las lecturas.

**Textos de una acción con botón,** además de los de hoy (`Name`, `Description` y `Field.<campo>`):

| Clave | Ejemplo | Regla |
|---|---|---|
| `Action.users.invite@1.Confirm` | «Invitar» | hasta 20 caracteres: es el botón de WhatsApp |
| `….Done` | «Invité a {0}.» | lo que se contesta después de guardar |
| `….Effect` | «Le llega un correo con el enlace.» | obligatorio si sale del sistema o alarga cuánto se guarda algo |
| `….Empty.roles` | «Sin roles» | para un dato que no se propuso y conviene que se vea |

La tarjeta de la app y la de WhatsApp usan estos mismos textos, que manda el servidor. **Si conviene verlo antes de guardar,** como los colores de una marca, el adaptador del front trae `Preview`: una pieza que se muestra dentro de la tarjeta. Por WhatsApp y MCP van el antes y el después en texto.

**Quién guarda.** En la app, la ruta de siempre: el adaptador del front suma `save`, con la misma función de API que usa la pantalla. Por WhatsApp y por MCP, el servidor: un `<Área>ActionWriter` de la Api que implementa `IAssistantActionWriter` y llama al mismo `I<X>Service` que el controller. Es el `McpWriter` de hoy con otro nombre, y un solo escritor sirve para los dos. Toda acción con botón, y las que crean o salen del sistema, dejan su recibo con `BindReceipt` en la misma transacción: es lo que evita repetir y permite contestar «Eso ya está hecho».

```ts
export const usersAssistantActions: readonly AssistantActionAdapter[] = [{
  action: "users.invite@1",
  href: () => homeOf("business"),          // como hoy: abre la pantalla con ?proposal=<id>
  Dialog: InviteUserProposalDialog,
  save: (proposal, idempotencyKey) => inviteUser(toInviteRequest(proposal), idempotencyKey), // solo si ConfirmIn es Chat
  refresh: [usersQueryKey],
}];
```

**En Plataforma** se puede declarar una acción cuya ruta pide el segundo factor, siempre con `Screen`. La IA prepara, la pantalla abre completa y el operador escribe el motivo y su código. Siguen sin declararse operadores y sus permisos, autenticadores, recuperaciones, claves, credenciales y documentos legales ([enmienda de la 0068](../../../../decisions/0068-acciones-del-asistente.md#enmiendas)).

## La pantalla y el ícono

En el back, el área dice qué pantallas tiene y cómo se relee el registro:

```csharp
internal sealed class RoleScreenSource : IAssistantScreenSource
{
    public IReadOnlyList<AssistantScreen> Screens { get; } =
    [
        new("business.roles", Access.Business, "/org/roles") { Permissions = [Permissions.Roles.Read], HelpTopics = ["business.roles"] },
        new("business.roles.detail", Access.Business, "/org/roles/{id}")
        {
            Permissions = [Permissions.Roles.Read],
            Record = new("role", Read: "org_roles", Version: 1, Parameter: "roleId"),
            HelpTopics = ["business.roles"],
        },
    ];
}
```

- Es el único lugar del back, además de `ReturnUrls.cs`, donde se escribe una dirección del front: E1a lo suma a [la regla](../../../../rules/api-http.md) y a su prueba.
- **Los permisos son los que abren la pantalla en el front.** Si hacen falta todos, van en `Permissions`; si alcanza con uno, en `AnyOfPermissions`, como en una lectura. A las respuestas de un formulario entra quien las ve, quien las carga y quien aprueba: a quien quede fuera de esa lista, el ícono le contesta sin saber dónde está.
- `Record` nombra una lectura que ya existe. El servidor la vuelve a correr con los permisos de ese momento: por eso alcanza con mandar el tipo y el identificador. La lectura no puede pedir otro dato obligatorio; la página y el tamaño los completa el servidor.
- **No todos los que abren la pantalla pueden usar esa lectura.** A quien no puede le va [la pantalla sin registro](spec-parte-icono.md#cómo-lo-relee-el-servidor). Elegí la que pueda usar más gente: las respuestas se releen con `org_form_record_columns`, que pide «Ver respuestas», y no con `org_form`, que pide «Ver formularios».
- **Una dirección que usan dos accesos** (`/cuenta`, `/avisos`) se declara una vez por cada uno. Si dos coinciden, gana la escrita entera: `/org/roles/nuevo` antes que `/org/roles/{id}`.
- **Si hay algo que la IA todavía no hace,** la pantalla igual se declara. Con eso contesta «Eso todavía no lo hago yo. Se hace en Empresas», con el enlace, en vez de decir que no existe.
- `HelpTopics` son los artículos que explican esa pantalla.
- Textos: `Screen.<clave>.Name` y hasta tres preguntas sugeridas, `Screen.<clave>.Ask.1` a `.3` («¿Quiénes tienen este rol?»). Son fijas y no gastan.

**En el front no se escribe nada.** El marco compara la dirección con el contrato generado `assistant-screens.json`: `/org/roles/{id}` da la pantalla y el registro, y el nombre que se ve («Roles · Vendedores») sale de la miga. Con dos identificadores, `{id}` es el registro y `{parentId}`, de quién es. También puede ir en un parámetro: `/org/formularios/documentos?documento={id}`. El nombre **no se manda**.

Solo si el registro no está en la dirección, porque se eligió en un panel o en una pestaña, la página lo dice:

```tsx
useAssistantContext({ screen: "business.companies.members", record: { type: "member", id: member.memberId } });
```

Una ruta privada nueva que no es de ninguna pantalla declarada falla en una prueba, salvo que esté en la lista de pantallas sin ícono, con su motivo.

## La ayuda

Un artículo por pantalla, en es y en, en la carpeta del área con **su propio** `index.json`. El lector junta los de todas. Cada artículo dice para qué sirve, **cómo se hace, en pasos numerados y con los nombres de los botones,** qué permiso pide y qué pasa si falla. Sin pasos falla la prueba. Se suma `keywords` con las palabras que usaría una persona («logo», «colores»), porque la búsqueda pasa a ser por palabras y no por el título exacto.

## Lo que no sale por un canal

Una ruta `GET` o de escritura de Empresa o de Plataforma tiene que estar en una lectura, un dataset o una acción. Si no corresponde, va en `CapabilityCoverage/<área>.tsv`, un archivo por área, con la ruta, los canales y el motivo:

```text
GET api/organization/support/{id}/attachments/{fileId}	todos	Es la descarga de un archivo: la IA da el enlace.
POST api/organization/modules/{key}/requests	mcp	El pedido compromete a la organización y lo confirma una persona (D7).
```

Un motivo dice por qué ese canal no puede, no que falta programarlo. Las rutas de hoy quedan en una lista de partida que solo se achica.

## La ficha y el ejemplo de MCP

Cada herramienta nueva se documenta en la ficha funcional **de su área**, con una llamada y una respuesta, como en [mcp.md](../../../../features/mcp.md#herramientas). La prueba la busca en todas las fichas.

## Cómo cumple un área «Asistente, WhatsApp y MCP»

Es una fila de la condición con que se cierra cualquier desarrollo. **Casi todo lo mira una prueba:** si falta algo, no compila o falla, y dice qué falta y dónde.

| Qué tiene que estar | Dónde lo escribís | Qué falla si no está | Desde |
|---|---|---|---|
| Por dónde sale cada cosa y cómo se confirma | `Exposure` y `ConfirmIn` | no compila | E1a |
| Cada ruta de Empresa o de Plataforma, en una lectura, un reporte o una acción, o su motivo para no estar | `Routes`, `SaveRoute` o `CapabilityCoverage/<área>.tsv` | `CapabilityCoverageTests` | lo que guarda, hoy; lo que consulta, E1b |
| Quién puede: los permisos de la ruta, por empresa si corresponde | sale de la ruta | `CapabilityDeclarationTests` | E1a |
| Nombre, descripción, ejemplo y botón, en es y en | los recursos del área | `ResourceParityTests` y `CapabilityDeclarationTests` | E1a |
| La pantalla de cada dirección, en cada acceso que la usa | `<Área>ScreenSource` | `CapabilityDeclarationTests`, contra `frontend-routes.json` | E1a |
| El artículo de ayuda, con sus pasos | `Help/Articles/<área>/` | `HelpArticleCatalogTests` | E1b |
| Quién guarda por WhatsApp o MCP, y el adaptador de la tarjeta | `<Área>ActionWriter` y `assistantActions.ts` | `CapabilityDeclarationTests` y `coverage.test.ts` | E3; el adaptador, hoy |
| La herramienta de MCP, con su llamada y su respuesta | la ficha del área | `McpDocumentationTests` | hoy |
| Diez preguntas de verdad, y otra vez sin el permiso | `TestFeatures/ChannelQuestions/<área>` | `ChannelQuestionsTests`: un área con lecturas y sin preguntas falla | Asistente y MCP, E1b; WhatsApp, E2 |
| Que el motor no nombre al área | nada | `CapabilityArchitectureTests` | E1a |

**La fila se da por cumplida con las entregas que usa el área,** no antes: hasta entonces, una prueba en verde puede querer decir que todavía no mira.

**Lo que ninguna prueba ve, y mira quien revisa cada desarrollo:**

- si `ConfirmIn` está bien elegido, con los [seis criterios](#una-acción-botón-o-pantalla);
- si un campo trae texto de alguien de afuera y no lleva `ExternalText`;
- si falta anotar a una persona que la respuesta nombra;
- si algo de cada persona se declaró como de la organización: por MCP lo vería cualquier credencial;
- si los permisos de una pantalla no son los que la abren en el front;
- si las diez respuestas son las que espera una persona.

La calificación con el modelo real es aparte, porque gasta. Lo autorizado el 26/12 cubre las 35 acciones de esta base: las de cada área nueva se piden con su costo.

**La matriz tampoco se copia.** El build escribe `docs/contracts/assistant-capabilities.json`: cada lectura, reporte y acción con sus canales, su permiso, cómo se confirma y el motivo de lo que no sale. GitHub lo compara, así que un cambio de canal se ve en el PR. En la spec, la [matriz](../../../../guides/nuevo-desarrollo.md#matriz-por-operación) se escribe antes de programar; en la ficha, después, va el enlace a ese archivo y solo lo que hay que explicar.

## Qué se puede escribir hoy

La base es lo que sigue a K1 y Carpetas, que ya están en `main`. Mientras tanto, cada área puede avanzar sin tocar archivos centrales:

| Ya | Cuando la base esté en `main` |
|---|---|
| Servicio, rutas, permisos y pantalla | `Exposure`, `Routes`, `Screen` y `Texts` de cada lectura: una línea cada uno |
| La `ReadSource` con su proyección, parecida a [FormReadSource.cs](../../../../../src/ArquitecturaBaseMultitenant.Application/Modules/Forms/Services/FormReadSource.cs), sin registrarla | Registrarla y sumar su `ScreenSource` |
| Los textos `Read.*`, `Action.*` y `Screen.*` en sus recursos, con sus ejemplos | Sus artículos en `Help/Articles/<área>/` |
| Sus diez preguntas y la matriz, en la spec | La batería de preguntas |
