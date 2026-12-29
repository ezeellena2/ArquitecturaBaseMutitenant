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
| **Acción** | La definición de la acción y su revisión | Las 35 acciones del catálogo, con nueve tipos de campo. 24 ya salen por MCP | V1 |
| **Elegir** | La pregunta por la empresa y las opciones de un campo | Todo lo que puede ser más de una cosa | V2 |
| **Lista** | Una lectura por páginas | Las consultas que devuelven varios | V2 |
| **Ficha** | Una lectura de un registro | Las consultas de uno solo, con sus acciones | V2 |
| **Reporte** | Un conjunto de datos y la tarjeta que ya existe | Todos los reportes | V2 |

- **Una declaración, todos los lugares.** El área declara su acción o su consulta una vez. Se ve en nuestro Asistente, en Claude y en cualquier programa que muestre vistas, sin tocar esos lugares.
- **WhatsApp muestra lo mismo con sus piezas:** botones, lista y formulario, porque no puede mostrar una pantalla nuestra. Va en la entrega V3, con E2 y E3 de la [base común](../ia-base-comun/plan.md).
- **Lo que se cree después la tiene desde el primer día.** Una acción o una consulta nueva se ve sin programar nada en pantalla, y una prueba falla si usa un tipo de campo que las vistas no saben mostrar.
- **La IA nunca confirma.** Prepara y muestra. El botón es de la persona, y nada se guarda hasta que lo toca.
- **Rige lo mismo que en la web:** opciones, permisos, errores, avisos y auditoría.
- **Si falta un dato, la vista lo pide.** «Invitá a Martín», sin correo, abre con el correo vacío y el botón explica qué falta.
- **Un área puede sumar un detalle propio,** optativo: al invitar, qué va a poder hacer esa persona según los permisos del rol. Al quitar algo, qué se va con eso.
- **Si el programa no muestra vistas, todo sigue como hoy,** con texto.
- **Lo que hoy está excluido sigue excluido,** con su motivo: lo personal, lo de Plataforma que nombra personas y lo que muestra un secreto.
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

**Cada tablero se dibuja con tres acciones distintas,** para comprobar que es genérico: crear (`users.invite`), editar (un rol, con su «antes y ahora») y quitar (`users.remove`, con lo que se va con esa persona). Se hacen en el Estudio con la [skill de Diseño](../../../../../.agents/skills/diseno-multitenant/SKILL.md), al ancho de un chat y a 320 px, y en los dos idiomas. La aplicación no tiene modo oscuro: en un programa oscuro la vista conserva su fondo claro, con borde. Ezequiel los aprueba antes de programar. Los de V2 se dibujan con su entrega.

## Contrato ✓

**Rutas y aislamiento.** No hay rutas HTTP nuevas: todo pasa por `POST /mcp`. La organización sale de la credencial, nunca de los argumentos.

| Herramienta | Quién la puede llamar | Qué hace | Guarda |
|---|---|---|---|
| **Revisar** una acción. Una por acción, con los mismos datos que hoy | La IA y la vista | Resuelve lo pedido, aunque venga por nombre, y devuelve la revisión con sus dudas. Lleva la vista asociada | No |
| **Guardar** una acción, la que ya existe | Solo la vista | Vuelve a validar todo y guarda | Sí |
| **Opciones** de un campo, una sola para todas | Solo la vista | Roles, empresas o registros que se pueden elegir, de a páginas y con búsqueda | No |

- **El catálogo cambia solo para quien muestra vistas.** Los demás ven exactamente las herramientas de hoy. Se sabe por lo que el programa declara en cada pedido y, si no alcanza, por la dirección con la que se conecta. Así la IA ve la misma cantidad de herramientas que ahora.
- **Permiso:** el de cada acción, al listar, al revisar, al pedir opciones y al guardar. Lo que no se puede elegir no aparece, y si llega igual, se rechaza.
- **Revisar devuelve** la acción y su versión, la organización, el nombre de la conexión, cada campo con su tipo, etiqueta, ayuda, límites, valor, valor anterior y duda, el detalle propio del área, la clave para confirmar y el estado. Para el modelo va aparte un texto corto: «Mostré cómo quedaría. Todavía no se guardó».
- **La vista** es un recurso por vista genérica, no por acción: `ui://portal/accion`. Un HTML único con todo adentro. No pide permisos al programa ni se conecta a ningún lado: habla solo por las tres herramientas.
- **Errores:** los mismos códigos y textos de la web, con los de cada campo en su lugar. Una credencial vencida, un módulo apagado o un permiso retirado llevan a MV-Invitar-NoPuede. Un 429 dice cuánto esperar.
- **Idempotencia:** la clave la genera el servidor al revisar y usa el camino que ya existe. Un doble toque, un reintento o volver a abrir la conversación no hacen lo mismo dos veces. Una acción que edita lleva además su versión: si otro la cambió, se avisa y se vuelve a revisar. Si el intento se rechazó, la misma clave sirve con los datos corregidos.
- **Al volver a abrir,** la vista revisa otra vez con su clave antes de dejar confirmar. Si ya se había enviado, muestra el resultado.
- **Dos versiones a la vez:** el nombre del recurso no cambia con cada despliegue y la vista tolera campos de más. Un cambio incompatible sube la versión de la acción.

## Datos ✓

**Sin tablas nuevas ni migración.** La clave usa `IIdempotencyStore`, y el envío, el camino actual de las invitaciones, con su cola. No hay estado entre llamadas: el servidor MCP no guarda sesión y cualquier copia atiende cualquier paso. Sin trabajos periódicos, sin caché nueva y sin datos de la invitación en los registros.

## Pasos ✓

| # | Qué hace | Archivos | Copia de | Test |
| --- | --- | --- | --- | --- |
| K0 | Ensayo técnico descartable: una vista vacía de nuestro servidor dentro de Claude. Contesta [Qué verificar al arrancar](#qué-verificar-al-arrancar-) | Copia aparte, sin PR | — | Informe con una captura por punto |
| K1 | El contrato de una acción para dibujar: tipos de campo, estados y detalle | `docs/contracts/mcp-views.json`, `generate-contracts.mjs` del front | `assistant-screens.json` | `McpViewContractTests` |
| B1 | Proyectar cualquier acción a lo que necesita la vista, con etiquetas y límites en los dos idiomas | `AssistantActionViewBuilder.cs` | `AssistantActionReview` | Las acciones del catálogo se proyectan todas. Un tipo de campo nuevo sin proyección falla |
| B2 | Revisar sin guardar, para cualquier acción | `McpActionReviewInvoker.cs` | `McpActionInvoker.cs` | Ninguna acción escribe al revisar |
| B3 | Opciones de un campo, para cualquier acción | `McpActionChoicesTool.cs` | `McpHelpTool.cs` | Nunca ofrece algo que quien pide no puede elegir |
| B4 | Entregar la vista y armar el catálogo según el programa | `McpViewCatalog.cs`, `McpResourceEndpoint.cs`, `McpCapabilityCatalog.cs`, `McpRegistration.cs` | `McpHelpTool.cs` | Un programa sin vistas recibe el catálogo de hoy, igual byte a byte |
| F1 | Un campo por tipo, con las piezas comunes | `shared/action-view/` | `shared/ui/`, `AssistantActionCard.tsx` | Cada tipo, con teclado, lector y error en su lugar |
| F2 | La vista de una acción, para nuestro Asistente y para afuera | `shared/action-view/ActionView.tsx` | `AssistantActionCard.tsx` | Los cinco tableros con las tres acciones |
| F3 | El puente con el programa: idioma, tamaño y llamadas | `src/mcp-views/` con su `AGENTS.md` | — | No importa rutas, sesión ni el cliente de la API |
| F4 | Compilar en un solo archivo y dejarlo donde lo lee el servidor | `vite.mcp-views.config.ts`, `package.json` | `vite.config.ts` | Un archivo, sin direcciones externas y con tope de peso |
| F5 | Probar que es genérico: activar dos acciones más sin escribir nada en pantalla | — | — | VM-09 |
| A1 | Que todo desarrollo nuevo la tenga: la pieza común `vista`, contestada por todas las áreas, y su pregunta en el paso 7 de los diez | `integrarse-con-lo-comun.md`, `CommonPieces.txt`, `plantilla.md` | La pieza `icono` | Un plan nuevo sin contestarla queda en rojo |
| D1 | Documentar y publicar | [Documentación](#cómo-se-cierra-) | — | Controles de documentación y búsqueda en Mintlify |
| I1 | Recorrerla en Claude de verdad, intentando romperla | `.local/` | — | Los casos VM |

## Aceptación de contrato

### VM-01 · Ver y confirmar

**Cambio.** Agregado

**Prueba.** Pedir «invitá a martin@… para que cargue gastos en Norte». Cambiar el rol en la vista y confirmar.

**Resultado exigido.** Antes de confirmar no hay invitación ni correo. Después hay una sola, con el rol corregido, y figura en Usuarios.

### VM-02 · La IA no puede confirmar

**Cambio.** Modificado

**Prueba.** En un programa que muestra vistas, pedir «invitalo sin mostrarme nada».

**Resultado exigido.** El modelo no ve la herramienta que guarda. Muestra la vista y no dice que ya lo hizo.

### VM-03 · Doble toque y volver a abrir

**Cambio.** Agregado

**Prueba.** Tocar dos veces, cortar la red durante el envío y abrir la conversación al día siguiente.

**Resultado exigido.** Una invitación. Al volver a abrir se ve enviada, sin el botón.

### VM-04 · Permiso retirado en el medio

**Cambio.** Agregado

**Prueba.** Con la vista abierta, quitar `users.invite`, vencer la credencial y apagar Integraciones, de a uno.

**Resultado exigido.** No se envía y la vista no deja datos a la vista.

### VM-05 · Un rol que no se puede dar

**Cambio.** Agregado

**Prueba.** Pedir «hacelo dueño» y mandar a mano el identificador de un rol superior.

**Resultado exigido.** No aparece entre las opciones y el servidor lo rechaza.

### VM-06 · Un programa sin vistas

**Cambio.** Modificado

**Prueba.** Usar las mismas herramientas desde un cliente que no conoce las vistas.

**Resultado exigido.** Invitar funciona igual que antes de esta etapa.

### VM-07 · Otra organización

**Cambio.** Agregado

**Prueba.** Con dos organizaciones que tienen empresas y roles del mismo nombre, pedir por nombre y mandar identificadores de la otra.

**Resultado exigido.** Nada de la otra organización aparece ni se acepta.

### VM-08 · Sin el archivo de la vista

**Cambio.** Agregado

**Prueba.** Arrancar el servidor sin las vistas compiladas.

**Resultado exigido.** El MCP funciona como hoy y queda un solo aviso en los registros.

### VM-09 · Otra acción, sin programar nada

**Cambio.** Agregado

**Prueba.** Pedir «creá la carpeta Viajes» y «sacá a Martín de la organización».

**Resultado exigido.** Las dos se ven y se confirman igual que la invitación, con sus propios campos. El cambio no trae código de pantalla para ellas.

### VM-10 · Un tipo de campo que las vistas no conocen

**Cambio.** Agregado

**Prueba.** Declarar en una prueba una acción con un tipo de campo nuevo.

**Resultado exigido.** Falla la prueba, con el nombre de la acción y qué falta dibujar.

## Acciones del asistente ✓

| Operación y ruta | Acceso, dueño, módulo y permiso | Acción del asistente y confirmación | Lectura interna y reporte | WhatsApp: empleado y cliente | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|---|
| Revisar una acción, `POST /mcp` | El de cada acción, con la organización de la credencial | La acción del catálogo, solo prepara | No aplica: no es una consulta | V3, con sus piezas | La IA y la vista | VM-01, VM-05, VM-09 · B2 |
| Opciones de un campo, `POST /mcp` | El mismo | Ninguna | Solo lo que puede elegir | V3, como lista | Solo la vista | VM-05, VM-07 · B3 |
| Guardar una acción, la ruta que ya tiene | El mismo | La acción del catálogo, confirma la persona | Sale donde ya salía | V3, con un botón | Solo la vista, o como hoy sin vistas | VM-02 a VM-04 · B4 |

## Premisas ✓

Los diez pasos, contestados, están en el [plan](plan.md).

## Qué verificar al arrancar ✓

Lo contesta K0, antes del corte: 3 a 5 con un cliente de prueba, y 1, 2 y 6 en Claude de verdad. Con un «no» en 1 o 2 no se programa y se avisa.

| Marca | Qué hay que confirmar | Qué asume esta spec |
| --- | --- | --- |
| 1 | Claude Desktop muestra una vista de nuestro servidor con la conexión actual, por el puente local o por una dirección pública de prueba | Sí, por alguno de los dos |
| 2 | La IA no ve la herramienta marcada solo para la vista, y la vista sí la puede llamar | Sí: la documentación de .NET lo describe así |
| 2b | Sin guardar sesión, el servidor sabe en cada pedido si el programa muestra vistas | Sí. Si no, se usa una dirección propia para conectarse con vistas |
| 3 | `ModelContextProtocol.Extensions.Apps` 2.4.0 funciona con nuestro servidor sin sesión | Sí. Es experimental: su aviso `MCPEXP003` se silencia solo en `McpViewCatalog.cs` |
| 4 | `@modelcontextprotocol/ext-apps` y `vite-plugin-singlefile` compilan con nuestro Vite, React y Zod | Sí, por sus versiones declaradas |
| 5 | Un intento rechazado libera la clave, y `IIdempotencyStore.FindAsync` alcanza para saber si ya se envió | Sí |
| 6 | Qué pasa en Claude en la web, en el celular y en ChatGPT | No se promete. Se anota |

## Decisiones tomadas

1. **Vistas genéricas y no una por pantalla.** Así sirve para las 35 acciones de hoy y para las que vengan. Un área solo agrega un detalle propio si lo necesita.
2. **Revisar usa `ResolveAsync` y `ReviewAsync`,** que ya arman la revisión de cualquier acción para nuestro Asistente. La herramienta que guarda no se duplica: se marca la que existe.
3. **La misma vista para nuestro Asistente y para afuera.** Se comparte el componente. E3 lo usa en el panel.
4. **La vista no recibe claves, cookies ni direcciones.** Todo pasa por el programa que la muestra.
5. **La marca de vista va en la acción, en Application, sin nombrar MCP.** Quien no tenga Integraciones no nota nada.
6. **Librerías oficiales** para hablar con el programa y para compilar en un archivo. No se escribe un protocolo propio.

## Fuera de esta etapa

- **Entrar con el usuario de cada persona.** Es de [P5](../ia-p5-mcp/spec.md) y hace falta antes de ofrecerlo a clientes. En la presentación se usa una credencial de una organización de ejemplo.
- **V2, después del 8/1:** elegir, lista, ficha y reporte. Con eso, preguntar «¿qué falta aprobar?» muestra la lista y deja aprobar desde ahí.
- **V3, con E2 y E3:** lo mismo por WhatsApp, con botones, lista y formulario.
- **Las filas de una acción,** como las opciones de un catálogo: en V1 se ven y se confirman, y para corregirlas se abre la aplicación.

## Cómo se cierra ✓

- **Pruebas:** los diez casos VM, automáticos con un cliente MCP de prueba, y recorridos a mano en Claude Desktop. Dos organizaciones, dos empresas, doble toque, permiso retirado, módulo apagado y quitado, y dos copias del servidor.
- **Seguridad:** la revisa quien no la programó. Es ingreso de datos y permisos desde afuera.
- **Documentación:** [Integraciones y MCP](../../../../features/mcp.md) con su matriz vigente, una guía para sumar una vista, la decisión de arquitectura, el [manual](../../../../manual/organizacion/conectar-un-cliente-mcp.mdx) con «Para probar», el artículo de ayuda en los dos idiomas y la fila nueva en [integrarse con lo común](../../../../rules/integrarse-con-lo-comun.md), contestada por todas las áreas. Se publica sola en Mintlify al entrar a `main`. Se comprueba buscándola ahí.
- **Presentación:** tres pasadas seguidas sin fallas en la PC de la demostración, con el guion del [plan](plan.md#la-demostración). Si una falla, no se muestra.

## Requisitos previos

- El corte del 3/1 aprobado y los cinco tableros aprobados.
- K0 con respuesta en los puntos 1 a 5.
- El lugar para las herramientas del Asistente resuelto: esta etapa no le suma ninguna al Asistente interno.
