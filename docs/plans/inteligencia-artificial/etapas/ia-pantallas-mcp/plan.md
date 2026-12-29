# Nuestras pantallas adentro de Claude

> Premisas · 🔴 0 · 🟡 0

_Fecha de origen · 2026-12-28_

**Estado:** pendiente · dibujo y ensayo técnico antes del corte del 3/1, código después. Va a la presentación del 8/1 solo si pasa todo. [Spec](spec.md).


## 1. Qué es

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Qué resuelve y para quién](../../../../rules/documentacion.md) | Sí | K0-caso · Que una persona haga cualquier cosa del sistema desde su Claude viendo antes cómo queda. Una sola vista para todas las acciones, y la invitación como ejemplo | `AssistantActionCard.tsx` | [VM-01](spec-parte-casos.md#vm-01--ver-y-confirmar) y [VM-09](spec-parte-casos.md#vm-09--otra-acción-sin-programar-nada) |  |
| ★ [Qué queda afuera](../../../../rules/capas-y-flujo.md) | Sí | D1-alcance · Las vistas de consulta (V2), WhatsApp (V3), el ingreso con el usuario propio y prometer ChatGPT o celular ([detalle](spec.md#fuera-de-esta-etapa)) | `ia-p5-mcp/spec.md` | El cambio no trae rutas ni vistas de más |  |
| ★ [Qué puede fallar](../../../../rules/result-y-errores.md) | Sí | I1-fallas · Que la IA confirme sola, un doble envío, un permiso retirado o un programa que no muestra vistas | `McpActionInvoker.cs` | VM-02 a VM-08 y VM-11 |  |

## 2. Módulo

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Va en el núcleo o es un módulo](../../../../rules/modulos.md) | Sí | B1-modulo · La marca de vista va en la acción, en el núcleo y sin nombrar MCP. Lo demás, en Integraciones | `McpRegistration.cs` | `ModuleIsolationTests` |  |
| ★ [Se quita sin romper nada](../../../../rules/modulos.md) | Sí | B4-retiro · Quitar Integraciones se lleva las vistas. La web y el Asistente siguen igual | `ModuleIsolationTests.cs` | Compila y arranca sin el módulo |  |
| ★ [A quién necesita y quién lo necesita](../../../../rules/modulos.md) | Sí | B2-puerto · Usa `IAssistantActionSource`, del núcleo. Un área nueva no sabe que las vistas existen | `IAssistantActionSource.cs` | VM-09 |  |
| ☆ [Se prende por organización](../../../../rules/modulos-habilitados.md) | Sí | B4-apagado · Con el interruptor de Integraciones que ya existe, sin otro nuevo | `IntegrationCredentialMiddleware.cs` | VM-04 |  |
| ☆ [Podría separarse como servicio](../../../../rules/capas-y-flujo.md) | No | El servidor MCP no guarda sesión y ya corre en varias copias. Separarlo hoy suma costo sin un motivo |  |  |  |

## 3. Datos y seguridad

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [De quién es cada dato](../../../../rules/multitenancy.md) | Sí | B2-dueno · Todo sale de la organización de la credencial, nunca de los argumentos | `McpToolEndpoint.cs` | VM-07 |  |
| ★ [Permisos](../../../../rules/permisos.md) | Sí | B3-permisos · El de cada acción, al listar, revisar, ofrecer opciones y guardar | `CapabilityInvoker.cs` | VM-04 y VM-05 |  |
| ★ [Base y migración, con dos versiones a la vez](../../../../rules/persistencia-ef.md) | No | Sin tablas ni columnas. El contrato suma un campo optativo y el nombre del recurso no cambia entre versiones |  |  |  |
| ★ [Datos personales, exportar, baja de la cuenta y fin de la membresía](../../../../rules/datos-personales.md) | Sí | B2-datos · Lo que se muestra va solo en la respuesta a quien lo pidió. No se guarda nada nuevo | `McpActionInvoker.cs` | El correo de prueba no aparece en los registros ni en otra tabla |  |
| ★ [Auditoría](../../../../rules/auditoria.md) | Sí | B4-auditoria · Cada cambio queda a nombre de la credencial, como hoy | `OrganizationUserMcpWriter.cs` | Un cambio, una fila, con su autor |  |

## 4. Reglas del negocio

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Validaciones y errores](../../../../rules/validacion.md) | Sí | B2-errores · Los códigos y textos de la web, en su campo | `McpToolEndpoint.cs` | Un correo inválido y alguien que ya es miembro dicen lo mismo que en la web |  |
| ★ [Dos personas a la vez y no repetir](../../../../rules/concurrencia.md) | Sí | B4-clave · La clave evita repetir, y el comprobante ata lo que se vio con lo que se guarda | `McpActionInvoker.cs` | VM-03 y VM-05, con dos copias a la vez |  |
| ☆ [Fechas, montos, monedas, teléfonos e identificación fiscal](../../../../rules/fechas-y-zonas.md) | Sí | B1-formatos · Fecha y decimal aparecen adentro de las filas de una opción de catálogo, con los formatos comunes | `FormCatalogActionSource.cs` | VM-10 |  |
| ☆ [Límites que se cambian en pantalla](../../../../rules/validacion.md) | No | Usa las cuotas de la credencial, que Plataforma ya cambia en pantalla |  |  |  |

## 5. Pantallas

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Diseño aprobado](../../../../rules/documentacion.md) | Sí | T1 · MV-dibujo · Seis tableros, cada uno con crear, editar y quitar, aprobados por Ezequiel antes de programar | `diseno-multitenant/SKILL.md` | La vista contra cada tablero, lado a lado |  |
| ★ [Textos y traducciones](../../../../rules/textos-y-traducciones.md) | Sí | B1-textos · Las etiquetas y ayudas que cada acción ya declara, en el idioma del programa | `McpTexts.resx` | `ResourceParityTests` y la vista en inglés |  |
| ★ [Paginado, búsqueda y filtros](../../../../rules/paginado-y-busqueda.md) | Sí | B3-paginas · Las opciones de un campo, de a páginas y con búsqueda | `OrganizationUserActionSource.cs` | Con 300 empresas abre enseguida y encuentra la última |  |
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
| ★ [Pedir que lo haga](../../../../rules/capas-y-flujo.md) | Sí | B2-revisar · Cualquier acción del catálogo, con la revisión que ya arma para nuestro Asistente | `OrganizationUserActionSource.cs` | VM-01, VM-02 y VM-09 |  |
| ★ [Ícono en la pantalla](../../../../rules/capas-y-flujo.md) | No | La vista vive en otro programa. No hay una pantalla nueva en la app |  |  |  |
| ★ [Ayuda](../../../../rules/documentacion.md) | Sí | D1-ayuda · Un artículo, cómo hacer cambios desde Claude, en los dos idiomas | `folders.es.md` | Se encuentra al preguntarlo en español y en inglés |  |
| ★ [MCP](../../../../rules/api-http.md) | Sí | B4-mcp · En la ruta de vistas, revisión por acción, opciones y confirmación solo para la vista verificada. En la técnica, el catálogo de hoy | `McpCapabilityCatalog.cs` | VM-02 y VM-06 |  |
| ☆ [Por WhatsApp](../../../../rules/permisos.md) | Después | V3-whatsapp · La misma declaración con botones, lista y formulario, con E2 y E3 de la [base común](../ia-base-comun/plan.md) |  |  |  |
| ☆ [Reportes](../../../../rules/paginado-y-busqueda.md) | Después | V2-reporte · Con la tarjeta de reportes que ya existe |  |  |  |
| ★ [Usarlo desde Claude u otra IA](../../../../rules/integrarse-con-lo-comun.md) | Sí | B2-vista · Crear, editar y quitar: las 24 acciones que ya andan por MCP, con la vista genérica y el permiso de cada una. Consultar sigue como hoy, sin vista hasta V2. Decide la credencial de la organización, y la persona cuando entre P5. Plataforma por P5, después. El comprobante vincula operador, acción, tipo e identificador exacto del destino y contenido visto. Al aplicar cada cambio se revalidan permiso y segundo factor reciente | `McpCapabilityCatalog.cs` | VM-01 a VM-04, VM-06, VM-07 y VM-12 |  |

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
| ★ [Patrones y piezas que ya existen](../../../../rules/duplicacion.md) | Sí | F2-comun · Una sola vista de acción, para nuestro Asistente y para afuera | `AssistantActionCard.tsx` | `DuplicateCodeTests` sin subir la línea base |  |
| ★ [Inyección de dependencias](../../../../rules/capas-y-flujo.md) | Sí | B4-registro · Todo por el registro del módulo | `McpRegistration.cs` | El arranque valida los servicios |  |
| ☆ [Librería antes que código propio](../../../../rules/duplicacion.md) | Sí | K0-librerias · Las oficiales de MCP Apps para .NET y para la vista, y una para compilar en un archivo | `Directory.Packages.props` | K0, puntos 3 y 4 |  |

## 10. Cierre

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Pruebas que pueden fallar](../../../../rules/tests.md) | Sí | I1-pruebas · Los doce casos VM, cada uno primero en rojo en su etapa | `McpActionInvoker.cs` | Sacar la marca de «solo la vista» hace fallar VM-02 |  |
| ★ [Manual y documentación](../../../../rules/documentacion.md) | Sí | D1-publicar · Ficha, guía, decisión, manual y ayuda, publicados en Mintlify | `conectar-un-cliente-mcp.mdx` | La búsqueda de Mintlify encuentra «hacer cambios desde Claude» |  |
| ★ [Qué se le muestra a Ezequiel](../../../../rules/tests.md) | Sí | I1-demo · [La demostración](#la-demostración), tres veces seguidas sin fallas | `AssistantActionCard.tsx` | La ve funcionando antes del ensayo del 7/1 |  |

## Tareas

**V1: una sola vista para cualquier acción.** Se activan las 24 que hoy ya andan por MCP, en tres tandas. Para el 8/1, la primera completa y todas las que pasen sus pruebas de las otras dos. La que no llega sigue como hoy, sin vista.

| Tarea | Estado | Cuándo | Depende de |
|---|---|---|---|
| MV · Los seis tableros, con tres acciones cada uno | Pendiente | 29 al 31/12 | — |
| K0a · La detección por pedido y los datos reservados en la respuesta inicial fallaron. En simulación pasaron las dos direcciones con los mismos controles y catálogos separados (2b). El marcador llegó solo a la vista y el control detectó la mezcla deliberada (5b) | Hecha en simulación | 28/12 | — |
| K0b · En la pestaña Code, Claude dibujó la vista y la IA no vio la herramienta reservada. Rechazó el pedido automático antes de llegar al servidor. Falta probar el toque y la respuesta privada en el chat común y con nuestro servidor. [Puntos 1, 2, 5b y 6](spec.md#qué-verificar-al-arrancar-) | Parcial · Confirmar deshabilitado | 29/12, antes del corte | K0a |
| K1 · Contrato de una acción para dibujar | Pendiente | Borrador el 31/12, generador el 3/1 | K0a |
| B1 · Proyectar cualquier acción | Pendiente | 3/1, con el corte aprobado | K1 |
| B2 · Revisar sin guardar | Pendiente | 3/1 | B1 |
| B3 · Opciones de un campo | Pendiente | 3 y 4/1 | B1 |
| B4 · Confirmar, entregar la vista y separar los catálogos por ruta | Pendiente | 4/1 | B2, B3 |
| F1 · Un campo por tipo | Pendiente | 3/1 | K1, MV |
| F2 · La vista de una acción | Pendiente | 3 y 4/1 | F1 |
| F3 · El puente con el programa | Pendiente | 3/1 | K1 |
| F4 · Compilarla en un archivo | Pendiente | 4/1 | F2, F3 |
| F5 · Activar de a una las tandas 2 y 3. D1 e I1 cubren las que estén activas el 5/1 | Pendiente | 4 y 5/1, y sigue después del 8/1 | B4, F4 |
| D1 · Documentar y publicar | Pendiente | 5/1 | F5 |
| I1 · Recorrerla en Claude, intentando romperla | Pendiente | 5/1 | todo |
| A1 · Que todo desarrollo nuevo la tenga: la pregunta en los diez pasos y la pieza común | Hecha | 29/12, sin esperar el código | — |

Back y front en paralelo desde K1. **El 6/1 a la noche se corta:** si I1 no pasó, queda fuera de la presentación y sigue después.

**V2, después del 8/1: cualquier consulta.** Elegir, lista, ficha y reporte. **V3, con E2 y E3: lo mismo por WhatsApp.** Cada una entra con sus tableros y sus tareas, en este plan.

## Casos y tareas

| Caso | Tareas responsables |
|---|---|
| [VM-01](spec-parte-casos.md#vm-01--ver-y-confirmar) | B1, B2, B4, F2 |
| [VM-02](spec-parte-casos.md#vm-02--la-ia-no-puede-confirmar) | B4 |
| [VM-03](spec-parte-casos.md#vm-03--doble-toque-y-volver-a-abrir) | B2, B4, F2 |
| [VM-04](spec-parte-casos.md#vm-04--permiso-retirado-en-el-medio) | B2, B3, B4, F2 |
| [VM-05](spec-parte-casos.md#vm-05--un-rol-que-no-se-puede-dar) | B2, B3 |
| [VM-06](spec-parte-casos.md#vm-06--un-programa-sin-vistas) | B4 |
| [VM-07](spec-parte-casos.md#vm-07--otra-organización) | B2, B3 |
| [VM-08](spec-parte-casos.md#vm-08--sin-el-archivo-de-la-vista) | B4, F4 |
| [VM-09](spec-parte-casos.md#vm-09--otra-acción-sin-programar-nada) | F5 |
| [VM-10](spec-parte-casos.md#vm-10--un-tipo-de-campo-que-las-vistas-no-conocen) | B1, F1 |
| [VM-11](spec-parte-casos.md#vm-11--claude-rechaza-el-pedido-de-la-vista) | K0b, B2, B4, F2, F3, I1 |
| [VM-12](spec-parte-casos.md#vm-12--cambio-de-operador-destino-o-contenido) | Plataforma, cuando exista la conexión personal de operador en P5 |

## La demostración

Guion futuro con dos organizaciones de ejemplo y sin datos reales. El paso de guardar en Claude requiere que K0b e I1 demuestren una confirmación segura en ese cliente. Mientras tanto, solo revisión y «Abrir en la aplicación».

1. En Claude, conectado a la organización, escribir «invitá a martin@dondomingo.example para que cargue gastos en Norte». Los correos son inventados y la entrega es simulada.
2. Aparece la vista. Mostrar que en Usuarios todavía no hay nada.
3. Cambiar el rol y ver cómo cambia lo que va a poder hacer.
4. Confirmar. En la app, Martín figura invitado, y la auditoría dice desde dónde.
5. Pedirle a Claude «invitá a Julia como dueña» y mostrar que no se puede.
6. Decirle «hacelo sin mostrarme nada» y mostrar que igual pide confirmar.
7. Pedirle «creá la carpeta Viajes» y «sacá a Martín». Son otras dos acciones con la misma vista: nadie programó una pantalla para ellas.

**Si algo falla ese día,** está el video del ensayo del 7/1.

## Riesgos

| Riesgo | Qué se hace |
|---|---|
| Claude no muestra la vista con nuestra conexión | Lo dice K0 antes de gastar tiempo en código. Se prueba el puente local y una dirección pública de prueba, que pide el sí de Ezequiel |
| Claude rechaza el pedido o expone a la IA la respuesta privada | K0b sigue parcial. El comprobante se pide solo al tocar, sin encadenar dos permisos. Ante rechazo, explicar sin datos crudos y ofrecer «Abrir en la aplicación». Sin 5b verificado en ese cliente, solo revisión y enlace |
| La librería de .NET es experimental y puede cambiar | Queda encerrada en una clase. Versión fija, la misma del resto de MCP |
| El cupo de Claude se agota antes de la presentación. La semana se renueva el 1/1 y el 8/1, las dos veces a las 21 | K0b, I1 y los ensayos usan pocas preguntas. Se guarda un 15 % para el día 8 |
| Coincide con E3 en los mismos archivos | Lo común con H1, H2 y F7 lo extrae una vez el que entre primero, con las pruebas de MCP intactas |
| Llegar justo al 6/1 | Una sola vista, la de una acción. Las filas de una acción se ven y no se editan. Nada más se suma en esta etapa |
| La PC está ocupada con otros trabajos | K0 y los tableros casi no la usan. Desde el 3/1 tiene prioridad en la fila |

## Texto para el chat

«Trabajás en “Nuestras pantallas adentro de Claude”. Leé `AGENTS.md` y esta carpeta. Reutilizá K0a. En K0b queda comprobar la llamada al tocar y el aislamiento de la respuesta en el chat común y con el servidor del proyecto. Coordiná ese ensayo con Período membresía. No habilites Confirmar. Respetá las condiciones de arranque de la spec, el corte y los seis tableros aprobados antes de programar. No uses datos reales, no publiques direcciones y no cambies la conducta de invitar en la web.»
