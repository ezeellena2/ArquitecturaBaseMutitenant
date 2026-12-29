# Nuestras pantallas adentro de Claude · spec

_Fecha de origen · 2026-12-28_

**Estado:** pendiente · la pidió Ezequiel el 28/12/2026, con un video de otro sistema. [Plan y premisas](plan.md). El dibujo y el ensayo técnico van antes del corte del 3/1, y el código, después. Se muestra en la presentación del 8/1 solo si pasa todo [Cómo se cierra](#cómo-se-cierra-).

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
   | Los campos y sus reglas en pantalla | front, `areas/business/users/components/InviteUserDialog.tsx` |
   | Una propuesta de la IA en pantalla | front, `shared/assistant-actions/AssistantProposalDialog.tsx` |

5. **Referencia externa:** [MCP Apps](https://modelcontextprotocol.io/extensions/apps/overview.md), [su paquete para .NET](https://csharp.sdk.modelcontextprotocol.io/v2/concepts/apps/apps.html) y el de las vistas, `@modelcontextprotocol/ext-apps`.

## Qué se construye

Una persona le pide a su programa de IA algo que nuestro sistema sabe hacer. En vez de hacerlo, el programa muestra una **vista** nuestra con cómo va a quedar. La persona corrige, confirma con un botón y ve el resultado en el mismo lugar.

- **La primera vista es «Invitar a una persona».** Muestra la organización, el correo, los roles, la empresa y los roles en ella, qué va a poder hacer esa persona y con qué conexión se envía.
- **«Qué va a poder hacer» sale de los permisos del rol,** con los nombres que ya usa Roles. Dice solo lo que sí puede y cambia al elegir otro rol.
- **Si falta un dato, la vista lo pide.** «Invitá a Martín», sin correo, abre con el correo vacío y el botón explica qué falta.
- **La IA nunca confirma.** Prepara y muestra. El botón es de la persona.
- **Nada se guarda hasta confirmar.** Cancelar o cerrar el chat no deja nada.
- **Rige lo mismo que en la web:** opciones, permisos, errores, avisos y auditoría. Nadie da un rol que no tiene.
- **Si el programa no muestra vistas, todo sigue como hoy:** la herramienta recibe los datos y contesta con texto.
- **Una vista es una pieza chica,** no la aplicación dentro de un marco. Sin menú, ingreso ni navegación.
- **Cada área declara su vista al lado de su acción.** Sumar otra no toca el servidor MCP.

## Pantallas ✓

| Tablero | Qué muestra |
| --- | --- |
| MV-Invitar | La invitación preparada con lo que pidió la persona y los campos para corregir |
| MV-Invitar-Revisar | Un dato a revisar: correo mal escrito, alguien que ya es miembro, una invitación pendiente o un rol que no se puede dar |
| MV-Invitar-Enviando | El botón ocupado, sin segundo envío |
| MV-Invitar-Enviada | A quién, con qué roles y en qué empresa. Queda así al volver a abrir la conversación |
| MV-Invitar-NoPuede | Conexión vencida, permiso retirado o módulo apagado, sin datos a la vista |

Los cinco se dibujan en el Estudio con la [skill de Diseño](../../../../../.agents/skills/diseno-multitenant/SKILL.md), al ancho de un chat y a 320 px, y en los dos idiomas. La aplicación no tiene modo oscuro: en un programa oscuro la vista conserva su fondo claro, con borde, y se comprueba que se lea. Ezequiel los aprueba antes de programar. Los colores son los de la organización cuando esté Marca; hasta entonces, los genéricos.

## Contrato ✓

**Rutas y aislamiento.** No hay rutas HTTP nuevas: todo pasa por `POST /mcp`. La organización sale de la credencial, nunca de los argumentos.

| Herramienta | Quién la puede llamar | Qué hace | Guarda |
|---|---|---|---|
| **Revisar** `users.invite@1`, nueva | La IA y la vista | Resuelve lo pedido, aunque venga por nombre, y devuelve la revisión con sus dudas. Lleva la vista asociada | No |
| **Opciones** de una acción, nueva | Solo la vista | Roles y empresas que se pueden dar, de a páginas y con búsqueda | No |
| **Guardar** `users.invite@1`, la que ya existe | Solo la vista, en los programas que muestran vistas. En los demás, como hoy | Vuelve a validar todo y envía | Sí |

- **Permiso:** `users.invite` en las tres. Se mira al listar, al revisar, al pedir opciones y al guardar. Lo que no se puede dar no aparece entre las opciones, y si llega igual, se rechaza.
- **Revisar devuelve** la acción y su versión, la organización, el nombre de la conexión, los campos con su valor y su duda, la clave para confirmar y el estado, lista o enviada. Para el modelo va aparte un texto corto: «Mostré la invitación para revisar. Todavía no se envió».
- **La vista** es el recurso `ui://portal/users.invite`, un HTML único con todo adentro. No pide permisos al programa ni se conecta a ningún lado: habla solo por las tres herramientas.
- **Errores:** los mismos códigos y textos de la web, con los de cada campo en su lugar. Una credencial vencida, un módulo apagado o un permiso retirado llevan a MV-Invitar-NoPuede. Un 429 dice cuánto esperar.
- **Idempotencia:** la clave la genera el servidor al revisar y es la que ya exige `users.invite@1`. Un doble toque, un reintento o volver a abrir la conversación no mandan dos invitaciones. Si el intento se rechazó, la misma clave sirve con los datos corregidos.
- **Al volver a abrir,** la vista revisa otra vez con su clave antes de dejar confirmar. Si ya se había enviado, muestra el resultado.
- **Dos versiones a la vez:** el nombre del recurso no cambia con cada despliegue y la vista tolera campos de más. Un cambio incompatible sube la versión de la acción.

## Datos ✓

**Sin tablas nuevas ni migración.** La clave usa `IIdempotencyStore`, y el envío, el camino actual de las invitaciones, con su cola. No hay estado entre llamadas: el servidor MCP no guarda sesión y cualquier copia atiende cualquier paso. Sin trabajos periódicos, sin caché nueva y sin datos de la invitación en los registros.

## Pasos ✓

| # | Qué hace | Archivos | Copia de | Test |
| --- | --- | --- | --- | --- |
| K0 | Ensayo técnico descartable: una vista vacía de nuestro servidor dentro de Claude. Contesta [Qué verificar al arrancar](#qué-verificar-al-arrancar-) | Copia aparte, sin PR | — | Informe con una captura por punto |
| K1 | El contrato de las vistas: acción, versión, campos y estados | `docs/contracts/mcp-views.json`, `generate-contracts.mjs` del front | `assistant-screens.json` | `McpViewContractTests` |
| B1 | La acción dice si tiene vista | `AssistantActionDefinition.cs`, `OrganizationUserActionSource.cs` | `AssistantActionDefinition.cs` | Una acción con vista sin archivo o sin textos falla |
| B2 | Revisar sin guardar | `McpActionReviewInvoker.cs` | `McpActionInvoker.cs` | Revisar no escribe, y resuelve un rol por nombre con su duda |
| B3 | Opciones para la vista | `McpActionChoicesTool.cs` | `McpHelpTool.cs` | Nunca ofrece un rol que quien pide no puede dar |
| B4 | Entregar la vista y declarar quién llama a cada herramienta | `McpViewCatalog.cs`, `McpResourceEndpoint.cs`, `McpCapabilityCatalog.cs`, `McpRegistration.cs` | `McpHelpTool.cs` | Sin el archivo, el catálogo queda igual que hoy |
| F1 | Separar los campos y las reglas de invitar para usarlos en la web, en las propuestas y en la vista | `areas/business/users/components/InviteUserFields.tsx` | `InviteUserDialog.tsx` | Las pruebas del diálogo pasan sin tocarlas |
| F2 | La base de las vistas: conexión con el programa, idioma, fondo propio y estados | `src/mcp-views/` con su `AGENTS.md` | `shared/assistant-actions/` | Una vista no importa rutas, sesión ni el cliente de la API |
| F3 | La vista de invitar | `areas/business/users/mcp/InviteUserView.tsx` | `InviteUserDialog.tsx` | Los cinco tableros, con teclado y lector |
| F4 | Compilarla en un solo archivo y dejarla donde la lee el servidor | `vite.mcp-views.config.ts`, `package.json` | `vite.config.ts` | Un archivo, sin direcciones externas y con tope de peso |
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

## Acciones del asistente ✓

| Operación y ruta | Acceso, dueño, módulo y permiso | Acción del asistente y confirmación | Lectura interna y reporte | WhatsApp: empleado y cliente | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|---|
| Revisar una invitación, `POST /mcp` | Empresa, organización de la credencial, Integraciones, `users.invite` | `users.invite@1`, solo prepara | No aplica: no es una consulta de datos | Fuera: WhatsApp no muestra vistas | Expuesta a la IA y a la vista | VM-01, VM-05 · B2 |
| Opciones, `POST /mcp` | El mismo | Ninguna | Roles y empresas permitidos | Fuera | Solo la vista | VM-05, VM-07 · B3 |
| Enviar la invitación, `POST api/users/invitations` | El mismo | `users.invite@1`, confirma la persona | Ya sale en Usuarios y en auditoría | Fuera | Solo la vista, o como hoy sin vistas | VM-02 a VM-04 · B4 |

## Premisas ✓

Los diez pasos, contestados, están en el [plan](plan.md).

## Qué verificar al arrancar ✓

Lo contesta K0, antes del corte: 3 a 5 con un cliente de prueba, y 1, 2 y 6 en Claude de verdad. Con un «no» en 1 o 2 no se programa y se avisa.

| Marca | Qué hay que confirmar | Qué asume esta spec |
| --- | --- | --- |
| 1 | Claude Desktop muestra una vista de nuestro servidor con la conexión actual, por el puente local o por una dirección pública de prueba | Sí, por alguno de los dos |
| 2 | La IA no ve la herramienta marcada solo para la vista, y la vista sí la puede llamar | Sí: la documentación de .NET lo describe así |
| 3 | `ModelContextProtocol.Extensions.Apps` 2.4.0 funciona con nuestro servidor sin sesión | Sí. Es experimental: su aviso `MCPEXP003` se silencia solo en `McpViewCatalog.cs` |
| 4 | `@modelcontextprotocol/ext-apps` y `vite-plugin-singlefile` compilan con nuestro Vite, React y Zod | Sí, por sus versiones declaradas |
| 5 | Un intento rechazado libera la clave, y `IIdempotencyStore.FindAsync` alcanza para saber si ya se envió | Sí |
| 6 | Qué pasa en Claude en la web, en el celular y en ChatGPT | No se promete. Se anota |

## Decisiones tomadas

1. **La herramienta que guarda no se duplica.** Se marca la que existe como solo para la vista. Un programa que no conoce la marca la sigue viendo, y así nada se rompe.
2. **Revisar usa `ResolveAsync` y `ReviewAsync`,** que ya arman la revisión para nuestro Asistente. No hay otra forma de preparar una invitación.
3. **La misma pieza de pantalla para la web, las propuestas de la IA y la vista.** Lo que se comparte es el componente, no un HTML.
4. **La vista no recibe claves, cookies ni direcciones.** Todo pasa por el programa que la muestra.
5. **La marca de vista va en la acción, en Application, sin nombrar MCP.** Quien no tenga Integraciones no nota nada.
6. **Librerías oficiales** para hablar con el programa y para compilar en un archivo. No se escribe un protocolo propio.

## Fuera de esta etapa

- **Entrar con el usuario de cada persona.** Es de [P5](../ia-p5-mcp/spec.md) y hace falta antes de ofrecerlo a clientes. En la presentación se usa una credencial de una organización de ejemplo.
- **Las vistas que siguen:** aprobar una respuesta, ver lo que espera decisión, completar un formulario y un reporte con gráfico. Cada una entra con su tablero.
- **Pedirle a nuestro propio Asistente que haga cosas con un botón,** que es E3 de la [base común](../ia-base-comun/plan.md) y usa la pieza de F1.

## Cómo se cierra ✓

- **Pruebas:** los ocho casos VM, automáticos con un cliente MCP de prueba, y recorridos a mano en Claude Desktop. Dos organizaciones, dos empresas, doble toque, permiso retirado, módulo apagado y quitado, y dos copias del servidor.
- **Seguridad:** la revisa quien no la programó. Es ingreso de datos y permisos desde afuera.
- **Documentación:** [Integraciones y MCP](../../../../features/mcp.md) con su matriz vigente, una guía para sumar una vista, la decisión de arquitectura, el [manual](../../../../manual/organizacion/conectar-un-cliente-mcp.mdx) con «Para probar», el artículo de ayuda en los dos idiomas y la fila nueva en [integrarse con lo común](../../../../rules/integrarse-con-lo-comun.md), contestada por todas las áreas. Se publica sola en Mintlify al entrar a `main`. Se comprueba buscándola ahí.
- **Presentación:** tres pasadas seguidas sin fallas en la PC de la demostración, con el guion del [plan](plan.md#la-demostración). Si una falla, no se muestra.

## Requisitos previos

- El corte del 3/1 aprobado y los cinco tableros aprobados.
- K0 con respuesta en los puntos 1 a 5.
- El lugar para las herramientas del Asistente resuelto: esta etapa suma dos y ninguna va al Asistente interno.
