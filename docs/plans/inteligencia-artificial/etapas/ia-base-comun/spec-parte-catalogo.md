# Base común de IA · Ver el catálogo y el MCP

**Estado:** pendiente · parte de la [spec](spec.md). Las dos pantallas que pidió Ezequiel el 26/12 y lo que le falta a MCP para guardar solo. Es de la entrega E1.

## «Qué podés pedirme»

La pantalla del catálogo. Agrupada por área, con un renglón por cosa: un ejemplo escrito como lo diría una persona, qué hace, si **explica, consulta, reporta o hace** (con un botón o en la pantalla), y por dónde anda: app, WhatsApp y MCP. Tiene buscador. Tocar un ejemplo lo deja escrito en la caja, sin mandarlo.

| Quién mira | Qué ve |
|---|---|
| Cada persona | lo que puede usar ahora, con sus permisos y los módulos prendidos |
| Quien configura el Asistente (`assistant.configure`) | además, todo lo de su organización, con el permiso que pide y lo que está apagado |
| El operador (`platform.assistant.read`) | todo, de los tres accesos, con **lo apagado y por qué** |

**Los motivos que se muestran** salen de lo mismo que decide si anda: «falta probarla con la IA real» (no está en la calificación del modelo en uso; a la organización se le dice «todavía no»), «el módulo no está prendido» y el motivo escrito de cada canal excluido («MCP: es de cada persona»). Un canal que todavía no salió no figura. El operador no entra a ninguna organización: ve lo que existe y lo que se decidió en el código, no quién lo tiene.

**La misma lista es una consulta,** `assistant_catalog@1`. Con ella el Asistente contesta «¿qué podés hacer?», dice qué permiso falta y distingue lo que todavía no hace («Se hace en Empresas») de lo que no existe. Trae únicamente lo del acceso de quien pregunta.

La lista se arma en el momento con lo que cada área declaró. Los ejemplos también son de cada área. Para arrancar se usan los que ya escribió la coordinación y vio Ezequiel (`.local/coordinacion/planes-2612/catalogo.mjs`). No llama a la IA.

Se llega desde el panel, desde el Asistente del Inicio y desde Asistente › Catálogo en Plataforma.

## «Conectar por MCP»

En Configuración › Integraciones, con `integrations.manage`. Hoy la dirección se ve solo al crear o rotar una credencial, y no hay lista de herramientas.

- **La dirección,** con «Copiar». La da el servidor (`IPublicOrigin`), terminada en `/mcp`.
- **La configuración lista para pegar,** con la dirección ya puesta, para Claude Code, Claude Desktop, Codex y otros. Sale de las mismas recetas del [manual](../../../../manual/organizacion/conectar-un-cliente-mcp.mdx). Donde va el secreto dice `TU-SECRETO`: el secreto no se guarda ni se vuelve a mostrar.
- **Qué hace:** cada herramienta con su nombre, si consulta o guarda, el permiso que pide y un ejemplo. Al elegir una credencial de la organización marca cuáles ve hoy, con sus roles y sus empresas: la misma cuenta que hace `tools/list`, pero para la credencial elegida y no para quien mira.
- **Un aviso si conviene separarla:** cuando la misma credencial lee lo que escriben los clientes y también guarda, un texto de ellos podría confundir al programa que la usa. Sugiere una para leer y otra para guardar.
- **La prueba de conexión,** en los dos momentos en que se puede:
  - **al crear o rotar,** con el secreto a la vista, «Probar la conexión» llama a `/mcp` desde esa pantalla y dice «Anda. Ve 12 herramientas: 9 consultan y 3 guardan», o que no pudo comprobarlo. No se guarda ni se registra nada nuevo;
  - **después,** muestra el último pedido que llegó con esa credencial, con «Volver a mirar». El dato ya existe (`LastUsedAtUtc`), pero hoy se anota como mucho una vez por hora: pasa a una por minuto, así sirve para saber si anda.

**Cada herramienta dice qué clase es,** con las marcas de MCP: `readOnlyHint` si consulta y `destructiveHint` si quita o borra. Un programa puede pedirle permiso a su dueño antes de usar una de esas. Los campos con texto que escribió alguien de afuera van marcados.

**Los tableros aprobados** (`V6C-MCP`, 14 parejas) cubren crear, rotar, dar de baja, el detalle con sus comentarios, los avisos y los permisos; la dirección, solo en la entrega del secreto (C04). C08 a C10 prueban conexiones **salientes,** que son otra cosa. **Faltaba dibujar,** y está en `IA-CtxConectar`: la dirección con la credencial ya creada, la configuración para pegar, la lista por credencial y la prueba.

## Lo que le falta a MCP para guardar

De las 17 herramientas que guardan, **siete andan solas y diez no**: piden el identificador y casi todas la versión de lo que van a cambiar, y ninguna consulta de MCP los da. Hoy hay que copiarlos de la pantalla. Se suman nueve lecturas, con el permiso de su pantalla y para todos los canales. Las dos últimas no son para guardar por MCP: completan lo que una organización pregunta de lo suyo.


| Lectura | Le sirve a |
|---|---|
| `org_form_settings@1` | `forms.settings.edit` 1 y 2. El identificador es el de la organización: lo da ella |
| `org_form_catalog@1`, con sus opciones | `catalogoptions.edit` y `formcatalogs.discard` |
| `org_form_missing_topics@1` | `missingforms.dismiss` |
| `org_whatsapp_assistants@1` | `assistant.agent.edit` y `assistants.remove` |
| `org_whatsapp_teams@1` | `whatsappteams.assistant.edit` |
| `org_whatsapp_attention@1` | `whatsappattention.edit` |
| `org_whatsapp_unanswered_topics@1` | `unansweredtopics.dismiss` |
| `org_form_documents@1` | las tres acciones de documentos en el chat, y «¿ya leyeron mi documento?» |
| `org_whatsapp_settings@1` | «¿cuándo se borran mis chats?», con `settings.read` |

De paso, el Asistente encuentra «el catálogo Repuestos» sin adivinar y contesta «¿qué preguntas quedaron sin respuesta?».

**Tres acciones no comparan la versión por MCP:** `assistants.remove`, `missingforms.dismiss` y `unansweredtopics.dismiss` son de clase `Other` y rechazan el dato. Decisión: tienen que poder compararla, porque descartan algo que pudo cambiar desde que se leyó (un tema con preguntas nuevas, un asistente que ahora usa otro equipo). Se acepta `version` **optativa** en toda acción con destino: si viene, se compara; si no, guarda como hoy. Así ningún cliente que ya está conectado se rompe y no hace falta otra versión de la herramienta. En la app y por WhatsApp se compara siempre con la que se mostró.
