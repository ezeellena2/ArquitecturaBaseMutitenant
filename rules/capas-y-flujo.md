---
title: "Capas y flujo de un caso de uso"
sidebarTitle: "Capas y flujo"
icon: "layers"
---

<Info>
**Regla:** Domain ← Application ← Infrastructure. La Api compone en `Program.cs`. El controller llama a `I<X>Service` y el servicio coordina los repositorios, readers y puertos. El límite de ocho dependencias de negocio se aplica a las clases concretas de `Services`, incluidos sus helpers. Cada método de producción admite hasta 25 de complejidad y 60 líneas de código. Los excesos existentes y el umbral de `CodeMetricsConfig.txt` solo bajan. Cada archivo dice arriba para qué existe.
</Info>

**Cómo baja un pedido de la ruta a la base:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["El controller recibe el pedido"] -->|"llama"| B["El servicio decide con las reglas"]
  B -->|"para leer"| C["Pide los datos a un lector"]
  B -->|"para guardar"| D["Abre una transacción y usa repositorios"]
  C --> E["La capa de infraestructura habla con la base"]
  D --> E
```

## Cómo se hace
1. **Cada capa tiene una responsabilidad.** Aplicá la [regla del asistente contextual](/guides/nuevo-desarrollo#matriz-por-operación) en la operación del módulo, con un mismo servicio para voz, texto y MCP autorizado. **Identidad por canal.** Toda operación en nombre de una persona exige su cuenta registrada, autenticada y autorizada. El canal solo puede restringir los permisos vigentes. Revalidá antes de descubrir, ejecutar y entregar, incluso si la operación ya estaba en curso. Antes de entregar texto privado, comprobá todas las lecturas y empresas después de las esperas que verifican el vínculo, la sesión y el acceso al canal. En Empresa, la última lectura de permisos debe confirmar a la vez `assistant.use` y el acceso a todas las empresas consultadas. Aun sin consultas, exigí el permiso de uso. Si se cancela la operación durante una espera, comprobá la cancelación aunque la dependencia termine con éxito. No inicies una admisión ya cancelada ni devuelvas un recibo, estado o respuesta tras la cancelación. Al proponer y recuperar respuestas, cada precio, fecha o cantidad exige un dato vigente, autorizado y del mismo concepto. Si falta, decilo. Domain define entidades y errores sin paquetes. Application define servicios, puertos, modelos y validadores. Infrastructure implementa EF y adaptadores. La Api traduce HTTP. En una escritura, el servicio abre la unidad de trabajo y sus helpers participan en ella. Una consulta como `RoleService.GetAsync` puede usar el reader directamente ([Guardar](/rules/guardado)).
2. **Registro explícito** por capa y área (`DependencyInjection.cs` o `*Registration.cs`): una inscripción por clase y opciones validadas al arrancar. Del tope de ocho no cuentan `ILogger<T>`, `TimeProvider`, `IRequestValidator` ni `IUnitOfWork`; `IOptions` y lo demás, sí. No se parte una clase en delegados vacíos para bajar la cuenta. Un servicio es `internal sealed` y recibe todo en su constructor primario; declara otro solo si tiene que comprobar algo al crearse.
3. **Mensajes y trabajos** ([Trabajos de fondo](/rules/trabajos-de-fondo)): RabbitMQ y Hangfire se integran en Infrastructure. Api compone los servicios. El mensaje lleva solo ids y se declara en un `IQueuedMessageContributor`; lo consume un servicio con `IQueuedMessageConsumer<T>`.
4. **Lo que devuelve un lector** se llama `Row`, `Response` o `Counts`; una excepción va con su motivo en la lista de `ReaderRowNamesTests`.
5. **Una sola pieza para cada librería o proveedor;** el adaptador del módulo solo traduce. Una planilla `.xlsx` o `.csv` se lee y se escribe con `Infrastructure/Spreadsheets/TabularSpreadsheet.cs`, que lee con tope, toma las fórmulas por su valor guardado y protege las celdas que escribe. Un PDF se arma con `Infrastructure/Pdf/PdfRenderer.cs` y se lee con la [inspección](/rules/archivos) aislada. La conexión con un proveedor se registra con `ExternalHttpClientExtensions` ([ADR 0077](/decisions/0077-patrones-transversales-pre-e18)).
6. **El resumen de cada archivo:** el tipo que lo abre y cada clase llevan un `/// <summary>` de una o dos líneas que dice para qué existe y por qué. No repite el nombre ni cuenta lo que ya se lee. Sirve «Convierte instantes UTC y fechas civiles con reglas IANA para que los casos de uso no calculen zonas horarias por su cuenta»; no sirve «Servicio de zonas horarias». Los archivos viejos sin resumen están en `FileSummaryBaseline.txt`: al tocar o mover uno, escribí el suyo y borrá su línea. El de un tipo de la API también se publica en el [contrato](/rules/api-http).

**Sufijos de los helpers** (lista cerrada; la tabla lista solo sufijos en uso). `Scheduler`, `Canceller`, `Processor` y `Activator` son los pasos de baja y activación. Un sufijo nuevo se suma a esta tabla en el mismo commit.
| Sufijo | Qué hace |
|---|---|
| `Policy` | Decide sin escribir: devuelve la decisión o el error. |
| `Guard` | Protege una regla: toma el lock, relee o cuenta, y devuelve el error. |
| `Issuer` | Emite algo que sale: un código, un ticket, una invitación o un aviso. |
| `Verifier` | Verifica algo que entra (un código, un ticket, un dominio o una repetición) y lo consume si corresponde. |
| `Linker` | Vincula un método de ingreso con algo de afuera: Google o el dominio de la organización. |
| `Notifier` | Arma y encola los avisos de un caso. |
| `Resolver` | Lee y arma lo que el caso necesita para decidir, sin escribir. |
| `Builder` | Arma un modelo con varias fuentes: una respuesta de lectura o el contexto de un aviso. |
| `Writer` | Escribe un cambio adentro de la transacción del servicio: asignaciones, estados, aceptaciones o eventos. |
| `Creator` | Crea un agregado nuevo con sus partes. |
| `Editor` | Cambia un agregado que ya existe. |
| `Remover` | Quita un agregado o los accesos que dependen de él. |
| `Recorder` | Registra el consentimiento explícito dentro de la UoW del llamador, sin abrir otra transacción. |
| `Registrar` | Da de alta una cuenta o un dominio. |
| `Provisioner` | Prepara un espacio completo con sus valores iniciales: una organización, un espacio personal o un operador. |
| `Requester` | Controla un pedido (estado o límites) y dispara lo que pide. |
| `Restorer` | Vuelve a armar la sesión después de un cambio de la cuenta. |
| `Finalizer` | Termina el vínculo con Google cuando vuelve el desafío. |
| `Scheduler` | Programa la baja de una cuenta ya autorizada. |
| `Canceller` | Cancela una baja programada. |
| `Processor` | Ejecuta la baja vencida de una cuenta. |
| `Activator` | Activa una organización pendiente: la aprueba y prepara a su Dueña. |
| `PendingItems` | Aporta los pendientes de un área a «Para resolver» (`IPendingItemSource`, ADR 0040). |
| `NotificationSource` | Aporta los avisos de un área a la campana (`INotificationSource`). |
| `ActionSource` | Declara las acciones de un área, y las resuelve y valida sin escribir (`IAssistantActionSource`, [0068](/decisions/0068-acciones-del-asistente)). |
| `ConversationAction` | Valida una acción del menú del canal de WhatsApp y prepara su salida dentro del turno ([0070](/decisions/0070-motor-que-contesta-whatsapp)). |
| `Invoker` | Autoriza y ejecuta una capacidad del catálogo, igual para todos los canales (`CapabilityInvoker`, [0074](/decisions/0074-ia-integral-reportes-y-mcp)). |
### Lo que no es helper
- **Sufijos de las fuentes del catálogo** ([Reportes](/features/reportes)): `ReadSource` (`IReadCapabilitySource`, en `Application/Services/<Área>/`) ejecuta cada lectura con el `I<X>Service` de su controller, y autoriza `CapabilityInvoker`. `DatasetSource` (`IReportDatasetSource`, junto a los readers) arma un `IQueryable` sin seguimiento y se registra con `AddReportDataset<X>()`. `ScreenSource` (`IAssistantScreenSource`, en `Application/Services/<Área>/` o cada módulo) declara las pantallas privadas del ícono del Asistente, sus permisos y cómo se relee su registro.
- **Escritores de acciones.** Cada `McpWriter` de la Api implementa `IMcpActionWriter`. Cuando el guardado se comparte entre canales, el `ActionWriter` de la Api implementa `IAssistantActionWriter`, declara las rutas y llama al mismo servicio que el controller. En Roles y Usuarios, el adaptador MCP delega una sola vez y conserva el error o el valor y su referencia técnica. Cada `ActionWriter` se registra como `IAssistantActionWriter`, los del núcleo en `AssistantActionsRegistration` y los de un módulo en su `<Módulo>ApiModule`. Application los usa solo a través de `IAssistantActionSaveInvoker`. Cada ruta tiene un único adaptador MCP registrado ([ADR 0068](/decisions/0068-acciones-del-asistente)).
- **Actor de un trabajo de fondo:** `IExecutionActorFactory` captura la identidad firmada del pedido y la revalida contra la cuenta y la membresía antes de usarla; `IExecutionActorScope.Enter` la aplica sin HTTP ni transacción. Nunca sale del cuerpo, de un header ni de un argumento de la IA ([Resumen](/features/asistente)).
## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| MediatR o `ICommandHandler`, Scrutor, AutoMapper, un repositorio genérico o Minimal APIs de negocio | el recorrido es explícito y se lee de punta a punta | el [arnés del cambio](/guides/reglas-del-cambio) detecta directivas `using` prohibidas y declaraciones de repositorios genéricos. `ForbiddenPackagesTests`, `ControllerServiceRepositoryTests`, `GenericRepositoryTests`, `MinimalApiRoutesTests` |
| EF, `HttpContext` o un `IQueryable` público en Application, o un repositorio o reader en un controller | cada capa ve solo la de abajo, y el controller, solo su servicio | el arnés reconoce dependencias por `using` e inyección directa de persistencia en controllers. `LayerDependencyTests`, `ApplicationPackagesTests`, `ApplicationPublicApiTests`, `ControllerServiceRepositoryTests` |
| Usar otro `*Service` como biblioteca de lógica compartida, o agregar un helper fuera de la tabla | extraé la lógica compartida a la capa que le corresponde | `ApplicationServicesTests` detecta llamadas a clases concretas, incluso desde helpers. Las fuentes de lectura del catálogo usan interfaces |
| Un `BackgroundService` propio, o usar ClosedXML, `DocumentFormat.OpenXml.Spreadsheet`, MigraDoc, PDFsharp o `AddHttpClient` fuera de su pieza | los eventos van por RabbitMQ, los recurrentes por Hangfire y lo demás por una sola pieza | `BackgroundExecutionArchitectureTests`, `SpreadsheetLibraryBoundaryTests`, `PdfLibraryBoundaryTests`, `ExternalHttpClientRegistrationTests` |
| Una `ActionSource` o una herramienta del asistente que escriba | la IA prepara y se guarda por la ruta de siempre | `AssistantActionContractTests` |
| Más de ocho dependencias de negocio, o un método de más de 25 de complejidad o 60 líneas de código | se parte en helpers con su sufijo | `ServiceDependencyCountTests`, `MethodSizeTests`, `CA1502` y `BuildConfigurationTests` |
## Copiá de
- `Application/Services/Roles/RoleService.cs` y `Api/Controllers/Organization/RolesController.cs`; el resumen, de `Application/Interfaces/Integrations/Time/ITimeZoneService.cs`
## Lo verifica
- El [caso 30](/guides/reglas-del-cambio#datos-de-las-respuestas) contrasta datos de la respuesta al proponer y recuperar. Revisá la fuente de cada afirmación al ampliar canales. El arnés del cambio avisa al declarar fuentes de lectura, acción o reporte en Application. `arquitectura.test.mjs` prueba el alcance del aviso. `CapabilityCoverageTests` y `AssistantActionDeclarationTests` cubren inventarios. Revisar por operación contexto, identidad por canal, revocación, equivalencia entre canales, permisos y retiro sin tocar el agente. `LayerDependencyTests`: cada capa referencia solo las que tiene debajo, y la Api usa Infrastructure solo para componer. `ControllerServiceRepositoryTests`: cada controller inyecta su servicio y nada de persistencia. `McpActionWriterRegistrationTests` exige un adaptador registrado y un escritor común por cada ruta de Roles y Usuarios. `AssistantActionWriterTests` compara las llamadas, respuestas y referencias. Al incorporar un área, revisar que la autorización y la clave de la operación sigan a cargo del invocador y que el adaptador delegue el guardado una sola vez. `LinkedPersonAssistantTests` comprueba en W3 la entrega con ambas empresas, el rechazo si se pierde una al verificar el vínculo o se revoca el uso del Asistente al comprobar las consultas y la cancelación durante cada espera aunque la dependencia termine con éxito.
- `ApplicationServicesTests`: cada helper tiene un sufijo de esta tabla, cada sufijo se usa, se controlan las llamadas a clases concretas de otros servicios y cada servicio es `internal sealed`, con constructor primario. `MethodSizeTests`: ningún método nuevo pasa los topes y ninguno de `MethodSizeBaseline.txt` crece; las líneas no cuentan vacías, comentarios ni atributos. `FileSummaryTests`: cada archivo de `src/` y `tools/` tiene su resumen, de cinco palabras o más, salvo las migraciones, lo generado y los de la lista, que solo baja. En `src/`, el arnés frena antes uno nuevo o movido y avisa al tocar uno viejo. Si el resumen sirve, lo mira la revisión. `InheritanceTests`: la herencia propia tiene como mucho dos niveles y las clases base son la lista de `BaseClasses.txt`, que solo baja. **Excepción de E4 (2027-01-02):** el tope pasó de 56 a 59 por `AssistantProposalBase`, `AssistantReportBase` y `AssistantProposalControllerBase`. Son el mismo reparto entre la tabla de la organización y la de Plataforma que ya usan las conversaciones y los turnos. Sin ellas, las reglas y las rutas quedaban copiadas.
## Detalle
[Backend §3](/architecture/backend-capas#3-capas-y-dependencias) · [ADR 0039](/decisions/0039-tope-de-dependencias-de-negocio)
