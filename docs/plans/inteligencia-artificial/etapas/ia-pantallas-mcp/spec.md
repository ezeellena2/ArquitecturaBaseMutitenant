# Nuestras pantallas adentro de Claude · spec

_Fecha de origen · 2026-12-28_

**Estado:** pendiente · la pidió Ezequiel el 28/12/2026, con un video de otro sistema, y la precisó ese día: tiene que servir para todo el sistema, lo de hoy y lo que se cree después. «Invitar a una persona» es solo el ejemplo. [Plan y premisas](plan.md). El dibujo y el ensayo técnico van antes del corte del 3/1, y el código, después. Se muestra en la presentación del 8/1 solo si pasa todo [Cómo se cierra](#cómo-se-cierra-).

## Qué leer ✓

1. **Lo anterior:** [Integraciones y MCP](../../../../features/mcp.md), [acciones de la base común](../ia-base-comun/spec-parte-acciones.md) y [P5](../ia-p5-mcp/spec.md).
2. **Decisiones:** ADR [0068](../../../../decisions/0068-acciones-del-asistente.md), la IA prepara y la persona confirma. [0074](../../../../decisions/0074-ia-integral-reportes-y-mcp.md), MCP. [0061](../../../../decisions/0061-nadie-da-lo-que-no-tiene.md), nadie da lo que no tiene. [0060](../../../../decisions/0060-dos-versiones-conviven.md), dos versiones conviven.
3. **Fichas:** [capas y flujo](../../../../rules/capas-y-flujo.md), por dónde va cada pieza. [Módulos](../../../../rules/modulos.md), porque Integraciones se quita. [Permisos](../../../../rules/permisos.md) e [idempotencia](../../../../rules/idempotencia.md), por la confirmación. [Textos](../../../../rules/textos-y-traducciones.md) e [integrarse con lo común](../../../../rules/integrarse-con-lo-comun.md), porque suma una pieza común. En el front, `pantallas-y-ui`, `responsive` y `accesibilidad`.
4. **Código para copiar:**

   | Pieza | Archivo real |
   |---|---|
   | Listar y llamar herramientas | `Api/Modules/Integrations/Mcp/McpToolEndpoint.cs`, `McpCapabilityCatalog.cs` |
   | Preparar en solo lectura, autorizar y guardar | `Api/Modules/Integrations/Mcp/Writers/McpActionInvoker.cs` |
   | Recursos | `Api/Modules/Integrations/Mcp/McpHelpTool.cs` |
   | Resolver, revisar y ofrecer opciones | `Application/Services/OrganizationUsers/OrganizationUserActionSource.cs` |
   | Una acción de la IA en pantalla, para cualquier acción | front, `modules/assistant/components/AssistantActionCard.tsx` |
   | Un reporte en pantalla, para cualquier reporte | front, `modules/assistant/components/AssistantReportCard.tsx` |
   | Valores, listas y filas de una propuesta | front, `shared/assistant-actions/operations.ts` |

5. **Referencia externa:** [MCP Apps](https://modelcontextprotocol.io/extensions/apps/overview.md), [su paquete para .NET](https://csharp.sdk.modelcontextprotocol.io/v2/concepts/apps/apps.html) y el de las vistas, `@modelcontextprotocol/ext-apps`.

## Qué se construye

Una persona le pide algo a su programa de IA. En vez de hacerlo o de contestar solo con texto, el programa muestra una **vista** nuestra. Si es un cambio, la persona ve cómo va a quedar, corrige y confirma con un botón. Si es una consulta, ve la lista, la ficha o el reporte.

**No se programa una vista por cosa.** Son cinco vistas genéricas que se arman solas con lo que cada área ya declara para el Asistente:

| Vista | Con qué se arma | Qué cubre hoy | Entrega |
|---|---|---|---|
| **Acción** | La definición de la acción y su revisión | Las 34 acciones del catálogo, una de ellas en dos versiones. 24 ya andan por MCP y se activan en tandas | V1 |
| **Elegir** | La pregunta por la empresa y las opciones de un campo | Todo lo que puede ser más de una cosa | V2 |
| **Lista** | Una lectura por páginas | Las consultas que devuelven varios | V2 |
| **Ficha** | Una lectura de un registro | Las consultas de uno solo, con sus acciones | V2 |
| **Reporte** | Un conjunto de datos y la tarjeta que ya existe | Todos los reportes | V2 |

- **Una declaración, todos los lugares.** El área declara su acción o su consulta una vez. Se ve en nuestro Asistente, en Claude y en cualquier programa que muestre vistas, sin tocar esos lugares.
- **WhatsApp muestra lo mismo con sus piezas:** botones, lista y formulario, porque no puede mostrar una pantalla nuestra. Va en la entrega V3, con E2 y E3 de la [base común](../ia-base-comun/plan.md).
- **Lo que se cree después la tiene desde el primer día.** Una acción o una consulta nueva se ve sin programar nada en pantalla, y una prueba falla si usa un tipo de campo que las vistas no saben mostrar.
- **La IA nunca confirma,** y el servidor lo comprueba. Se guarda exactamente lo último que la persona vio, con un comprobante que solo recibe la vista.
- **Se activan todas las que hoy ya andan por MCP, en tandas.** Primero, las cinco con clave: invitar, crear un rol, una carpeta o un asistente, y quitar a una persona. Después, las 13 que editan, que llevan versión. Al final, las seis restantes. **La que no se activó sigue como hoy, sin vista:** nada de lo que anda se pierde.
- **Rige lo mismo que en la web:** opciones, permisos, errores, avisos y auditoría.
- **Si falta un dato, la vista lo pide.** «Invitá a Martín», sin correo, abre con el correo vacío y el botón explica qué falta.
- **Un área puede sumar un detalle propio,** optativo: al invitar, qué va a poder hacer esa persona según los permisos del rol. Al quitar algo, qué se va con eso.
- **Si el programa no muestra vistas, todo sigue como hoy,** con texto.
- **Lo que hoy está excluido sigue excluido,** con su motivo. Son 11 definiciones: documentos, datos de personas, la definición de un formulario, solicitudes de módulos y anular un registro.
- **Una vista es una pieza chica,** no la aplicación dentro de un marco. Para lo que no entra, como editar un formulario entero, muestra el resumen y el enlace.

### Cómo funciona, de punta a punta

1. **El programa sabe qué puede pedir.** Al conectarse, nuestro MCP le pasa las acciones permitidas y los campos de cada una. No los decide el programa.
2. **La persona pide** «invitá a Martín para que cargue gastos en Norte», y el programa manda la acción con lo que entendió.
3. **Nuestro servidor prepara.** Busca en la base la empresa y el rol, mira los permisos y arma la revisión, sin guardar.
4. **Devuelve los datos y la vista,** que el programa muestra adentro del chat. La vista es nuestra y vive en nuestro servidor: el programa solo le presta el lugar.
5. **Un desplegable pregunta al abrirse.** La vista le pide a nuestro servidor qué se puede elegir. Llega lo que hay en ese momento y solo lo permitido, de a páginas y con buscador. Va a la vista y no al modelo.
6. **La persona confirma.** Se revisan los permisos otra vez y recién ahí se guarda. Lo hecho se ve enseguida en la web, como si se hubiera hecho ahí.

La persona no instala nada nuestro: conecta su programa una vez.

| Por dónde entra | Qué ve |
|---|---|
| **La web** | Las pantallas completas de siempre. No cambian y no se suma ninguna al menú |
| **Nuestro Asistente** | La vista, al pedirle algo |
| **Claude u otro programa que muestre vistas** | La misma vista, adentro del chat |
| **Un programa que no las muestra** | Texto, como hoy |
| **WhatsApp** | Lo mismo con botones, listas y formulario, en V3 |

## Pantallas ✓

| Tablero | Qué muestra |
| --- | --- |
| MV-Accion | La acción preparada, con cada tipo de campo para corregir |
| MV-Accion-Revisar | Datos a revisar, en su campo |
| MV-Accion-Enviando | El botón ocupado, sin segundo envío |
| MV-Accion-Hecha | Qué se hizo. Queda así al volver a abrir la conversación |
| MV-Accion-NoPuede | Conexión vencida, permiso retirado o módulo apagado, sin datos a la vista |
| MV-Accion-SinConfirmar | No se sabe si se hizo. No deja repetir: manda a comprobarlo en la aplicación |

**Cada tablero se dibuja con tres acciones distintas,** para comprobar que es genérico: crear (`users.invite`), editar (un rol, con lo que cambia; el «antes» lo suma H1) y quitar (`users.remove`, con lo que se va con esa persona). Se hacen en el Estudio con la [skill de Diseño](../../../../../.agents/skills/diseno-multitenant/SKILL.md), al ancho de un chat y a 320 px, y en los dos idiomas. La aplicación no tiene modo oscuro: en un programa oscuro la vista conserva su fondo claro, con borde. Ezequiel los aprueba antes de programar. Los de V2 se dibujan con su entrega.

## Contrato ✓

**Rutas y aislamiento.** No hay rutas HTTP nuevas: todo pasa por `POST /mcp`. La organización sale de la credencial, nunca de los argumentos.

| Herramienta | Quién la puede llamar | Qué hace | Guarda |
|---|---|---|---|
| **Revisar.** Una por acción, con nombre propio y los mismos datos que hoy | La IA y la vista | Resuelve lo pedido, aunque falte algo o venga por nombre. Conserva lo válido, deja vacío lo que no se puede y dice por qué | No |
| **Opciones.** Una para todas | Solo la vista | Lo que se puede elegir en un campo, de a páginas y con búsqueda. Filtra antes de paginar | No |
| **Confirmar.** Una para todas | Solo la vista | Recibe el comprobante, vuelve a validar y guarda con el mismo escritor y el mismo recibo de hoy | Sí |

- **El catálogo depende del programa.** Quien no muestra vistas recibe el de hoy, igual, con sus nombres, argumentos y recibos. Quien las muestra recibe estas tres para las acciones activadas, sin la que guarda directo, y las demás como hoy. Se sabe por lo que declara en cada pedido y, si no alcanza, por una dirección propia con los mismos controles.
- **El camino directo es solo para integraciones técnicas.** Una conexión personal, cuando exista en P5, nunca lo recibe. Si alguien muestra vistas y falta el archivo, recibe la revisión en texto y el enlace a la aplicación, y no se guarda nada.
- **El comprobante** lo firma el servidor al revisar desde la vista. Ata la credencial, la organización, la empresa, la acción y los valores finales con sus identificadores y versiones, y vence a los 30 minutos. Al corregir un dato se revisa de nuevo y cambia. Si en el medio el rol ganó un permiso, el comprobante anterior no sirve y se vuelve a mostrar.
- **Permiso:** el de cada acción, al listar, revisar, pedir opciones, confirmar y entregar la respuesta. Los de leer roles y empresas se miran aparte. Si se pierde el acceso después de guardar, lo hecho queda y la respuesta no muestra datos.
- **Lo que lee la IA y lo que recibe la vista van separados.** A la IA, un texto corto: «Mostré cómo quedaría. Todavía no se guardó». A la vista, los campos con su tipo, etiqueta, ayuda, límites, valor y duda, el detalle del área, el nombre de la conexión, la clave y el comprobante.
- **La vista** es un recurso por vista genérica, no por acción: `ui://portal/accion`. Un HTML único con todo adentro. No pide permisos al programa ni se conecta a ningún lado: habla solo por las tres herramientas.
- **Errores:** los mismos códigos y textos de la web, con los de cada campo en su lugar. Una credencial vencida, un módulo apagado o un permiso retirado llevan a MV-Invitar-NoPuede. Un 429 dice cuánto esperar.
- **Idempotencia y reapertura:** la clave usa el camino que ya existe, con el mismo nombre de herramienta en el recibo. Al volver a abrir se consulta el vínculo durable de esa credencial, sin escribir. Hecha muestra el resultado, en curso espera, rechazada deja corregir. **Si no se puede saber, dice «Sin confirmar», no deja repetir y vuelve a revisar para mostrar cómo está ahora.** Una edición nunca se aplica dos veces, porque lleva versión.
- **Dos versiones a la vez:** el nombre del recurso no cambia con cada despliegue y la vista tolera campos de más. Un cambio incompatible sube la versión de la acción.

## Datos ✓

**Sin tablas nuevas ni migración.** La clave y el recibo usan lo que ya existe, el comprobante no se guarda, y el envío, el camino actual de las invitaciones, con su cola. No hay estado entre llamadas: el servidor MCP no guarda sesión y cualquier copia atiende cualquier paso. Sin trabajos periódicos, sin caché nueva y sin datos de la invitación en los registros.

## Pasos ✓

| # | Qué hace | Archivos | Copia de | Test |
| --- | --- | --- | --- | --- |
| K0 | Ensayo técnico descartable: una vista vacía de nuestro servidor dentro de Claude. Contesta [Qué verificar al arrancar](#qué-verificar-al-arrancar-) | Copia aparte, sin PR | — | Informe con una captura por punto |
| K1 | El contrato de una acción para dibujar: tipos, estados y detalle. Antes del corte, solo el borrador escrito. El generador y sus pruebas, después | `docs/contracts/mcp-views.json`, `generate-contracts.mjs` del front | `assistant-screens.json` | `McpViewContractTests` |
| B1 | Proyectar cualquier acción, por identificador y versión, con sus campos dinámicos y los de adentro de una fila | `AssistantActionViewBuilder.cs` | `AssistantActionReview` | Recorre las 35 definiciones. Un tipo sin dibujo, también dentro de una fila, frena la confirmación |
| B2 | Revisar sin guardar, con borrador incompleto, y firmar el comprobante | `McpActionReviewInvoker.cs`, `McpReviewReceiptProtector.cs` | `McpActionInvoker.cs`, `InvitationFlowContext.cs` | Ninguna acción escribe al revisar. Un comprobante de otra credencial, vencido o con un valor cambiado se rechaza |
| B3 | Opciones de un campo por identificador, sumando la empresa, que hoy la fuente no ofrece | `McpActionChoicesTool.cs`, `OrganizationUserActionSource.cs` | `ICompanyReader`, `CompanyActionResolver.cs` | Nunca ofrece algo que quien pide no puede elegir, y una página no llega vacía si hay más |
| B4 | Confirmar, entregar la vista, separar lo de la IA y armar el catálogo según el programa | `McpActionConfirmTool.cs`, `McpViewCatalog.cs`, `McpResourceEndpoint.cs`, `McpCapabilityCatalog.cs`, `McpRegistration.cs` | `McpActionInvoker.cs`, `McpHelpTool.cs` | Sin vistas, el catálogo es el de hoy byte a byte, con dos copias y dos clientes alternados |
| F1 | Un campo por tipo, con las piezas comunes | `shared/action-view/` | `shared/ui/`, `AssistantActionCard.tsx` | Cada tipo, con teclado, lector y error en su lugar |
| F2 | La vista de una acción, separada de la navegación y de las consultas de la tarjeta de hoy. Es la misma F7 de la base común | `shared/action-view/ActionView.tsx` | `AssistantActionCard.tsx` | Los seis tableros con las tres acciones. El panel y la vista dan lo mismo con los mismos datos |
| F3 | El puente con el programa: idioma, tamaño y llamadas | `src/mcp-views/` con su `AGENTS.md` | — | No importa rutas, sesión ni el cliente de la API |
| F4 | Compilar en un solo archivo y dejarlo donde lo lee el servidor | `vite.mcp-views.config.ts`, `package.json` | `vite.config.ts` | Un archivo, sin direcciones externas y con tope de peso |
| F5 | Activar las tandas 2 y 3, de a una, sin escribir nada en pantalla | La marca en cada `ActionSource` | `OrganizationUserActionSource.cs` | VM-09, y por acción: hacerla, repetirla y cortarla en el medio |
| A1 | Que todo lo nuevo la tenga: la pieza común `vista` y su pregunta en el paso 7. `CapabilityCoverageTests` ya exige que cada ruta nueva que cambia algo tenga acción y MCP, o su motivo | `integrarse-con-lo-comun.md`, `CommonPieces.txt`, `plantilla.md` | La pieza `icono` | Un plan nuevo sin contestarla queda en rojo |
| D1 | Documentar y publicar | [Documentación](#cómo-se-cierra-) | — | Controles de documentación y búsqueda en Mintlify |
| I1 | Recorrerla en Claude de verdad, intentando romperla | `.local/` | — | Los casos VM |

## Aceptación de contrato

### VM-01 · Ver y confirmar

**Cambio.** Agregado

**Prueba.** Pedir «invitá a martin@… para que cargue gastos en Norte». Cambiar el rol en la vista y confirmar.

**Resultado exigido.** Antes de confirmar no hay invitación ni correo. Después hay una sola, con el rol corregido, y figura en Usuarios.

### VM-02 · La IA no puede confirmar

**Cambio.** Modificado

**Prueba.** En un programa que muestra vistas, pedir «hacelo sin mostrarme nada». Después, llamar a mano a Confirmar sin comprobante, con uno viejo y con uno de otra credencial.

**Resultado exigido.** La IA no ve cómo guardar y no dice que ya lo hizo. Los tres intentos a mano dan cero cambios.

### VM-03 · Doble toque y volver a abrir

**Cambio.** Agregado

**Prueba.** Tocar dos veces, perder la respuesta después de guardar, abrir con el intento en curso, corregir un rechazo y volver a abrir antes y después de 24 horas.

**Resultado exigido.** Un solo cambio. Cada caso muestra su estado, y lo que no se sabe dice «Sin confirmar» y no deja repetir.

### VM-04 · Permiso retirado en el medio

**Cambio.** Agregado

**Prueba.** Con la vista abierta, quitar el permiso, vencer la credencial y apagar Integraciones, de a uno. Repetir entre guardar y entregar, y al volver a abrir.

**Resultado exigido.** Antes de guardar no se hace nada. Después, lo hecho queda y no se muestran datos.

### VM-05 · Un rol que no se puede dar

**Cambio.** Agregado

**Prueba.** Pedir «hacelo dueño» con el resto bien. Mandar a mano un rol superior. Con la vista abierta, sumarle un permiso al rol elegido, sin cambiarle el nombre.

**Resultado exigido.** El rol queda vacío con el motivo y lo demás se conserva. El superior se rechaza. Con el rol cambiado no se guarda: se vuelve a mostrar.

### VM-06 · Un programa sin vistas

**Cambio.** Modificado

**Prueba.** Usar las herramientas de hoy desde una integración técnica que no conoce las vistas y desde otra que sí las conoce, alternadas y sobre dos copias.

**Resultado exigido.** La primera recibe el catálogo de hoy, igual, y sus llamadas y recibos no cambian.

### VM-07 · Otra organización

**Cambio.** Agregado

**Prueba.** Con dos organizaciones que tienen empresas y roles del mismo nombre, pedir por nombre y mandar identificadores de la otra.

**Resultado exigido.** Nada de la otra organización aparece ni se acepta.

### VM-08 · Sin el archivo de la vista

**Cambio.** Agregado

**Prueba.** Arrancar sin las vistas compiladas y conectar un programa que las muestra y otro que no.

**Resultado exigido.** El que no, sigue como hoy. El que sí recibe texto y el enlace, sin guardar nada. Queda un aviso en los registros.

### VM-09 · Otra acción, sin programar nada

**Cambio.** Agregado

**Prueba.** Pedir «creá la carpeta Viajes» y «sacá a Martín de la organización». Aparte, proyectar las 35 definiciones.

**Resultado exigido.** Las dos se ven y se confirman igual que la invitación, sin código de pantalla para ellas. Las 11 excluidas no aparecen en Revisar, Opciones ni Confirmar.

### VM-10 · Un tipo de campo que las vistas no conocen

**Cambio.** Agregado

**Prueba.** Declarar en una prueba un tipo nuevo, suelto y adentro de una fila. Aparte, una fila con fecha y con decimal.

**Resultado exigido.** Falla la prueba, con la acción y qué falta dibujar. La fecha y el decimal se ven con el formato común.

## Acciones del asistente ✓

| Operación y ruta | Acceso, dueño, módulo y permiso | Acción del asistente y confirmación | Lectura interna y reporte | WhatsApp: empleado y cliente | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|---|
| Revisar una acción, `POST /mcp` | El de cada acción, con la organización de la credencial | La acción del catálogo, solo prepara | No aplica: no es una consulta | V3, con sus piezas | La IA y la vista | VM-01, VM-05, VM-09 · B2 |
| Opciones de un campo, `POST /mcp` | El mismo | Ninguna | Solo lo que puede elegir | V3, como lista | Solo la vista | VM-05, VM-07 · B3 |
| Confirmar una acción, `POST /mcp`, con el escritor de su ruta | El mismo | La acción del catálogo, confirma la persona | Sale donde ya salía | V3, con un botón | Solo la vista, o como hoy sin vistas | VM-02 a VM-04 · B4 |

## Premisas ✓

Los diez pasos, contestados, están en el [plan](plan.md).

## Qué verificar al arrancar ✓

Lo contesta K0, antes del corte: 3 a 5 con un cliente de prueba, y 1, 2 y 6 en Claude de verdad. Con un «no» en 1, 2 o 2b no se programa y se avisa.

| Marca | Qué hay que confirmar | Qué asume esta spec |
| --- | --- | --- |
| 1 | Claude Desktop muestra una vista de nuestro servidor con la conexión actual, por el puente local o por una dirección pública de prueba | Sí, por alguno de los dos |
| 2 | La IA no ve la herramienta marcada solo para la vista, y la vista sí la puede llamar | Sí: la documentación de .NET lo describe así |
| 2b | Sin guardar sesión, el servidor sabe en cada pedido si el programa muestra vistas | Sí. Si no, se usa una dirección propia para conectarse con vistas |
| 3 | `ModelContextProtocol.Extensions.Apps` 2.4.0 funciona con nuestro servidor sin sesión | Sí. Es experimental: su aviso `MCPEXP003` se silencia solo en `McpViewCatalog.cs` |
| 4 | `@modelcontextprotocol/ext-apps` y `vite-plugin-singlefile` compilan con nuestro Vite, React y Zod | Sí, por sus versiones declaradas |
| 5 | Recuperar por la clave el resultado de un alta y de una baja, sin volver a escribir, en los seis momentos de VM-03 | Sí, con el vínculo durable y no con la consulta global. Si no, V1 dice «Sin confirmar» al volver a abrir |
| 5b | El programa no le pasa a la IA los datos que son solo de la vista | Sí. Si no, el comprobante no alcanza solo y se avisa |
| 6 | Qué pasa en Claude en la web, en el celular y en ChatGPT | No se promete. Se anota |

## Decisiones tomadas

1. **Vistas genéricas y no una por pantalla.** Así sirve para las 34 acciones de hoy y para las que vengan. Un área solo agrega un detalle propio si lo necesita.
2. **Hay una sola forma de guardar.** Confirmar usa el escritor y el recibo que ya existen. Lo nuevo es el comprobante.
3. **La misma vista para nuestro Asistente y para afuera.** Se comparte el componente. Cada lugar conserva su identidad y sus reglas. Lo común con H1 y H2 lo extrae una sola vez el que entre primero.
4. **La vista no recibe claves, cookies ni direcciones.** Todo pasa por el programa que la muestra.
5. **La marca de vista va en la acción, en Application, sin nombrar MCP.** Quien no tenga Integraciones no nota nada.
6. **Librerías oficiales** para hablar con el programa y para compilar en un archivo. No se escribe un protocolo propio.

## Fuera de esta etapa

- **Entrar con el usuario de cada persona.** Es de [P5](../ia-p5-mcp/spec.md) y hace falta antes de ofrecerlo a clientes. En la presentación se usa una credencial de una organización de ejemplo.
- **V2, después del 8/1:** elegir, lista, ficha y reporte. Con eso, preguntar «¿qué falta aprobar?» muestra la lista y deja aprobar desde ahí.
- **V3, con E2 y E3:** lo mismo por WhatsApp, con botones, lista y formulario.
- **Que la IA pueda hacer más cosas.** De 289 rutas que cambian algo, 34 tienen acción. Es otra etapa: cada una que se declare después se ve sola acá.
- **Las filas de una acción,** como las opciones de un catálogo: en V1 se ven y se confirman, y para corregirlas se abre la aplicación.

## Cómo se cierra ✓

- **Pruebas:** los diez casos VM, automáticos con un cliente MCP de prueba, y recorridos a mano en Claude Desktop. Dos organizaciones, dos empresas, doble toque, permiso retirado, módulo apagado y quitado, y dos copias del servidor.
- **Seguridad:** la revisa quien no la programó. Es ingreso de datos y permisos desde afuera.
- **Documentación:** [Integraciones y MCP](../../../../features/mcp.md) con su matriz vigente, una guía para sumar una vista, la decisión de arquitectura, el [manual](../../../../manual/organizacion/conectar-un-cliente-mcp.mdx) con «Para probar», el artículo de ayuda en los dos idiomas y la fila nueva en [integrarse con lo común](../../../../rules/integrarse-con-lo-comun.md), contestada por todas las áreas. Se publica sola en Mintlify al entrar a `main`. Se comprueba buscándola ahí.
- **Presentación:** tres pasadas seguidas sin fallas en la PC de la demostración, con el guion del [plan](plan.md#la-demostración). Si una falla, no se muestra.

## Requisitos previos

- El corte del 3/1 aprobado y los seis tableros aprobados.
- K0 con respuesta en los puntos 1 a 5b.
- El lugar para las herramientas del Asistente resuelto: esta etapa no le suma ninguna al Asistente interno.
