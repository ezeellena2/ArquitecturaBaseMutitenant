# Nuestras pantallas adentro de Claude

> Premisas · 🔴 0 · 🟡 0

_Fecha de origen · 2026-12-28_

**Estado:** pendiente · dibujo y ensayo técnico antes del corte del 3/1, código después. Va a la presentación del 8/1 solo si pasa todo. [Spec](spec.md).


## 1. Qué es

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Qué resuelve y para quién](../../../../rules/documentacion.md) | Sí | K0-caso · Que una persona cree algo desde su Claude viendo antes cómo queda. El primer caso, invitar | `OrganizationUserActionSource.cs` | [VM-01](spec.md#vm-01--ver-y-confirmar) |  |
| ★ [Qué queda afuera](../../../../rules/capas-y-flujo.md) | Sí | D1-alcance · El ingreso con el usuario propio, las otras vistas y prometer ChatGPT o celular ([detalle](spec.md#fuera-de-esta-etapa)) | `ia-p5-mcp/spec.md` | El cambio no trae rutas ni vistas de más |  |
| ★ [Qué puede fallar](../../../../rules/result-y-errores.md) | Sí | I1-fallas · Que la IA confirme sola, un doble envío, un permiso retirado o un programa que no muestra vistas | `McpActionInvoker.cs` | VM-02 a VM-08 |  |

## 2. Módulo

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Va en el núcleo o es un módulo](../../../../rules/modulos.md) | Sí | B1-modulo · La marca de vista va en la acción, en el núcleo y sin nombrar MCP. Lo demás, en Integraciones | `McpRegistration.cs` | `ModuleIsolationTests` |  |
| ★ [Se quita sin romper nada](../../../../rules/modulos.md) | Sí | B4-retiro · Quitar Integraciones se lleva las vistas. La web y el Asistente siguen igual | `ModuleIsolationTests.cs` | Compila y arranca sin el módulo |  |
| ★ [A quién necesita y quién lo necesita](../../../../rules/modulos.md) | Sí | B2-puerto · Usa `IAssistantActionSource`, del núcleo. Nadie depende de las vistas | `IAssistantActionSource.cs` | El núcleo no referencia Integraciones |  |
| ☆ [Se prende por organización](../../../../rules/modulos-habilitados.md) | Sí | B4-apagado · Con el interruptor de Integraciones que ya existe, sin otro nuevo | `IntegrationCredentialMiddleware.cs` | VM-04 |  |
| ☆ [Podría separarse como servicio](../../../../rules/capas-y-flujo.md) | No | El servidor MCP no guarda sesión y ya corre en varias copias. Separarlo hoy suma costo sin un motivo |  |  |  |

## 3. Datos y seguridad

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [De quién es cada dato](../../../../rules/multitenancy.md) | Sí | B2-dueno · Todo sale de la organización de la credencial, nunca de los argumentos | `McpToolEndpoint.cs` | VM-07 |  |
| ★ [Permisos](../../../../rules/permisos.md) | Sí | B3-permisos · `users.invite` al listar, revisar, ofrecer opciones y guardar | `CapabilityInvoker.cs` | VM-04 y VM-05 |  |
| ★ [Base y migración, con dos versiones a la vez](../../../../rules/persistencia-ef.md) | No | Sin tablas ni columnas. El contrato suma un campo optativo y el nombre del recurso no cambia entre versiones |  |  |  |
| ★ [Datos personales, exportar, baja de la cuenta y fin de la membresía](../../../../rules/datos-personales.md) | Sí | B2-datos · El correo va solo en la respuesta a quien lo pidió. Lo que se guarda es la invitación de siempre | `OrganizationUserMcpWriter.cs` | El correo de prueba no aparece en los registros ni en otra tabla |  |
| ★ [Auditoría](../../../../rules/auditoria.md) | Sí | B4-auditoria · La invitación queda a nombre de la credencial, como hoy | `OrganizationUserMcpWriter.cs` | Un alta, una fila, con su autor |  |

## 4. Reglas del negocio

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Validaciones y errores](../../../../rules/validacion.md) | Sí | B2-errores · Los códigos y textos de la web, en su campo | `McpToolEndpoint.cs` | Un correo inválido y alguien que ya es miembro dicen lo mismo que en la web |  |
| ★ [Dos personas a la vez y no repetir](../../../../rules/concurrencia.md) | Sí | B4-clave · La clave de la revisión evita el segundo envío | `McpActionInvoker.cs` | VM-03, con dos copias a la vez |  |
| ☆ [Fechas, montos, monedas, teléfonos e identificación fiscal](../../../../rules/fechas-y-zonas.md) | No | Invitar no lleva ninguno. Otra vista que los tenga usa los formatos comunes del front |  |  |  |
| ☆ [Límites que se cambian en pantalla](../../../../rules/validacion.md) | No | Usa las cuotas de la credencial, que Plataforma ya cambia en pantalla |  |  |  |

## 5. Pantallas

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Diseño aprobado](../../../../rules/documentacion.md) | Sí | T1 · MV-dibujo · Cinco tableros, aprobados por Ezequiel antes de programar | `diseno-multitenant/SKILL.md` | La vista contra cada tablero, lado a lado |  |
| ★ [Textos y traducciones](../../../../rules/textos-y-traducciones.md) | Sí | F2-textos · Los textos de Usuarios que ya existen, en el idioma del programa | `McpTexts.resx` | `ResourceParityTests` y la vista en inglés |  |
| ★ [Paginado, búsqueda y filtros](../../../../rules/paginado-y-busqueda.md) | Sí | B3-paginas · Roles y empresas de a páginas y con búsqueda | `OrganizationUserActionSource.cs` | Con 300 empresas abre enseguida y encuentra la última |  |
| ★ [Celular y accesibilidad](../../../../rules/tests.md) | Sí | F3-acceso · 320 px, teclado, lector y contraste en claro y oscuro | `InviteUserDialog.tsx` | axe sin fallas y un recorrido solo con teclado |  |
| ☆ [Marca](../../../../rules/integrarse-con-lo-comun.md) | Después | F2-marca · Los colores de la organización, cuando entre [Marca](../../../marca/plan.md) |  |  |  |
| ☆ [Inicio](../../../../rules/integrarse-con-lo-comun.md) | No | No suma nada para ver al entrar |  |  |  |
| ☆ [Ver cambios sin recargar](../../../../rules/concurrencia.md) | No | Guarda por el mismo servicio que la web, con los mismos avisos a las listas abiertas |  |  |  |

## 6. Avisos

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Campana y «Para resolver»](../../../../rules/integrarse-con-lo-comun.md) | No | La invitación sigue el camino de hoy. No hay una decisión nueva que avisar |  |  |  |
| ☆ [Correo](../../../../rules/emails.md) | No | Sale el correo de invitación que ya existe |  |  |  |
| ☆ [WhatsApp](../../../../rules/integrarse-con-lo-comun.md) | No | No cambia por dónde se entrega una invitación |  |  |  |
| ☆ [Recordatorios y demoras](../../../../rules/trabajos-de-fondo.md) | No | El vencimiento de una invitación ya existe y no cambia |  |  |  |

## 7. IA

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Preguntar](../../../../rules/capas-y-flujo.md) | No | Es una acción. Las consultas por MCP siguen como están |  |  |  |
| ★ [Pedir que lo haga](../../../../rules/capas-y-flujo.md) | Sí | B2-revisar · Reutiliza `users.invite@1` y la revisión que ya arma para nuestro Asistente | `OrganizationUserActionSource.cs` | VM-01 y VM-02 |  |
| ★ [Ícono en la pantalla](../../../../rules/capas-y-flujo.md) | No | La vista vive en otro programa. No hay una pantalla nueva en la app |  |  |  |
| ★ [Ayuda](../../../../rules/documentacion.md) | Sí | D1-ayuda · Un artículo, cómo invitar desde Claude, en los dos idiomas | `folders.es.md` | Se encuentra al preguntarlo en español y en inglés |  |
| ★ [MCP](../../../../rules/api-http.md) | Sí | B4-mcp · Una herramienta para revisar, una de opciones y la de guardar, solo para la vista | `McpCapabilityCatalog.cs` | VM-02 y VM-06 |  |
| ☆ [Por WhatsApp](../../../../rules/permisos.md) | No | WhatsApp no muestra vistas |  |  |  |
| ☆ [Reportes](../../../../rules/paginado-y-busqueda.md) | No | No hay datos nuevos para contar |  |  |  |

## 8. Por detrás

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ☆ [RabbitMQ](../../../../rules/rabbitmq.md) | No | El envío usa la cola actual de invitaciones |  |  |  |
| ☆ [Hangfire](../../../../rules/trabajos-de-fondo.md) | No | Nada corre por horario |  |  |  |
| ☆ [Caché en Redis](../../../../rules/cache.md) | No | El archivo de la vista se lee al arrancar y no cambia. No hay datos compartidos entre copias |  |  |  |
| ☆ [Cuotas](../../../../rules/cuotas.md) | Sí | B4-cuotas · Cada llamada de la vista cuenta en las cuotas de la credencial | `IntegrationCredentialMiddleware.cs` | Con la cuota agotada, la vista dice cuánto esperar |  |
| ☆ [Archivos](../../../../rules/archivos.md) | No | La vista no sube ni baja archivos |  |  |  |
| ☆ [Formularios](../../../../rules/integrarse-con-lo-comun.md) | No | Invitar no usa un formulario de la organización |  |  |  |
| ★ [Paneles de Plataforma, si hay trabajos](../../../../rules/trabajos-de-fondo.md) | No | Sin trabajos nuevos |  |  |  |
| ★ [Registros](../../../../rules/logs.md) | Sí | B4-registros · Un aviso si falta el archivo de la vista. Nunca el correo ni los argumentos | `McpRegistration.cs` | Buscar el correo de prueba en los registros da cero |  |
| ★ [Volumen y varias copias](../../../../rules/rendimiento.md) | Sí | I1-copias · Sin estado entre llamadas | `McpRegistration.cs` | Revisar en una copia y guardar en otra |  |

## 9. Código

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Capas](../../../../rules/capas-y-flujo.md) | Sí | B1-capas · La marca en Application y el protocolo en Api | `McpToolEndpoint.cs` | `LayerDependencyTests` |  |
| ★ [SOLID y responsabilidades](../../../../rules/capas-y-flujo.md) | Sí | B4-piezas · Una clase para revisar, una para las opciones y una para los archivos. El punto de entrada no crece | `McpHelpTool.cs` | `MethodSizeTests` y `ServiceDependencyCountTests` |  |
| ★ [Patrones y piezas que ya existen](../../../../rules/duplicacion.md) | Sí | F1-comun · Los campos de invitar en una sola pieza, para la web, las propuestas y la vista | `InviteUserDialog.tsx` | `DuplicateCodeTests` sin subir la línea base |  |
| ★ [Inyección de dependencias](../../../../rules/capas-y-flujo.md) | Sí | B4-registro · Todo por el registro del módulo | `McpRegistration.cs` | El arranque valida los servicios |  |
| ☆ [Librería antes que código propio](../../../../rules/duplicacion.md) | Sí | K0-librerias · Las oficiales de MCP Apps para .NET y para la vista, y una para compilar en un archivo | `Directory.Packages.props` | K0, puntos 3 y 4 |  |

## 10. Cierre

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Pruebas que pueden fallar](../../../../rules/tests.md) | Sí | I1-pruebas · Los ocho casos VM, cada uno visto en rojo | `McpActionInvoker.cs` | Sacar la marca de «solo la vista» hace fallar VM-02 |  |
| ★ [Manual y documentación](../../../../rules/documentacion.md) | Sí | D1-publicar · Ficha, guía, decisión, manual y ayuda, publicados en Mintlify | `conectar-un-cliente-mcp.mdx` | La búsqueda de Mintlify encuentra «invitar desde Claude» |  |
| ★ [Qué se le muestra a Ezequiel](../../../../rules/tests.md) | Sí | I1-demo · [La demostración](#la-demostración), tres veces seguidas sin fallas | `InviteUserDialog.tsx` | La ve funcionando antes del ensayo del 7/1 |  |

## Tareas

| Tarea | Estado | Cuándo | Depende de |
|---|---|---|---|
| MV · Los cinco tableros | Pendiente | 29/12 | — |
| K0a · Ensayo técnico con un cliente de prueba de MCP Apps, descartable. Puntos 3 a 5 | Pendiente | 29 al 31/12 | — |
| K0b · El mismo ensayo en Claude de verdad. Puntos 1, 2 y 6 | Pendiente | 1 y 2/1 | K0a |
| K1 · Contrato de las vistas | Pendiente | 31/12, sin integrar | K0a |
| B1 · La acción dice si tiene vista | Pendiente | 3/1, con el corte aprobado | K1 |
| B2 · Revisar sin guardar | Pendiente | 3 y 4/1 | B1 |
| B3 · Opciones para la vista | Pendiente | 3 y 4/1 | B1 |
| B4 · Entregar la vista y quién llama a cada herramienta | Pendiente | 4/1 | B2, B3 |
| F1 · Los campos de invitar en una sola pieza | Pendiente | 3/1 | K1 |
| F2 · La base de las vistas | Pendiente | 3/1 | K1 |
| F3 · La vista de invitar | Pendiente | 4/1 | F1, F2, MV |
| F4 · Compilarla en un archivo | Pendiente | 4/1 | F2 |
| D1 · Documentar y publicar | Pendiente | 5/1 | B4, F3 |
| I1 · Recorrerla en Claude, intentando romperla | Pendiente | 5/1 | todo |

Back y front en paralelo desde K1. **El 6/1 a la noche se corta:** si I1 no pasó, queda fuera de la presentación y sigue después.

## Casos y tareas

| Caso | Tareas responsables |
|---|---|
| [VM-01](spec.md#vm-01--ver-y-confirmar) | B2, B4, F3 |
| [VM-02](spec.md#vm-02--la-ia-no-puede-confirmar) | B4 |
| [VM-03](spec.md#vm-03--doble-toque-y-volver-a-abrir) | B2, B4, F3 |
| [VM-04](spec.md#vm-04--permiso-retirado-en-el-medio) | B2, B3, B4, F3 |
| [VM-05](spec.md#vm-05--un-rol-que-no-se-puede-dar) | B2, B3 |
| [VM-06](spec.md#vm-06--un-programa-sin-vistas) | B4 |
| [VM-07](spec.md#vm-07--otra-organización) | B2, B3 |
| [VM-08](spec.md#vm-08--sin-el-archivo-de-la-vista) | B4, F4 |

## La demostración

En la PC, con dos organizaciones de ejemplo y sin datos reales. Unos dos minutos:

1. En Claude, conectado a la organización, escribir «invitá a Martín para que cargue gastos en Norte».
2. Aparece la vista. Mostrar que en Usuarios todavía no hay nada.
3. Cambiar el rol y ver cómo cambia lo que va a poder hacer.
4. Confirmar. En la app, Martín figura invitado, y la auditoría dice desde dónde.
5. Pedirle a Claude «invitá a Julia como dueña» y mostrar que no se puede.
6. Decirle «hacelo sin mostrarme nada» y mostrar que igual pide confirmar.

**Si algo falla ese día,** está el video del ensayo del 7/1.

## Riesgos

| Riesgo | Qué se hace |
|---|---|
| Claude no muestra la vista con nuestra conexión | Lo dice K0 antes de gastar tiempo en código. Se prueba el puente local y una dirección pública de prueba, que pide el sí de Ezequiel |
| La librería de .NET es experimental y puede cambiar | Queda encerrada en una clase. Versión fija, la misma del resto de MCP |
| El cupo de Claude se agota antes de la presentación. La semana se renueva el 1/1 y el 8/1, las dos veces a las 21 | K0b, I1 y los ensayos usan pocas preguntas. Se guarda un 15 % para el día 8 |
| Llegar justo al 6/1 | Una sola vista. Nada más se suma en esta etapa |
| La PC está ocupada con otros trabajos | K0 y los tableros casi no la usan. Desde el 3/1 tiene prioridad en la fila |

## Texto para el chat

«Trabajás en «Nuestras pantallas adentro de Claude». Leé `AGENTS.md`, esta carpeta y nada más hasta entender el recorrido. Hacé MV y K0a ahora, en tu copia. No programes B ni F hasta el corte aprobado y los tableros aprobados. En K0a contestá los puntos 3 a 5 con una prueba de cada uno. K0b lo hace Claude desde el 1/1. Si algo da que no, pará y avisá. No uses datos reales, no publiques direcciones y no cambies la conducta de invitar en la web.»
