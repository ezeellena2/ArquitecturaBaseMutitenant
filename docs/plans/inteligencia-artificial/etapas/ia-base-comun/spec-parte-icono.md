# Base común de IA · El ícono en cada pantalla

**Estado:** pendiente · parte de la [spec](spec.md). Es la entrega E1a, la primera.

## Dónde está

En la compu, en la barra de arriba, antes de la campana, con su nombre. En el teléfono, en la barra de la pantalla, a la derecha. Abre un panel: al costado desde 1280 px, encima del contenido por debajo de ese ancho y a pantalla completa en el teléfono. Al costado, el segundo menú se pliega y, por debajo de 1440, también el primero: las pantallas se acomodan por el ancho de la ventana y no por el que les queda, así que nunca reciben menos de 800 px. Al cerrar, los menús vuelven como estaban. La pantalla de atrás queda como estaba, con lo escrito y el desplazamiento. `Esc` y «Volver» lo cierran y el foco vuelve al ícono.

## Qué muestra al abrir

«Estás en Roles · Vendedores», con una ✕ para quitar la referencia; hasta tres preguntas sugeridas de esa pantalla; «Qué podés pedirme»; y la caja de escribir, con audio donde ya hay. Abrirlo no gasta. Es la misma conversación del Inicio: se puede seguir allá.

## Qué viaja

Con cada mensaje va `context`: la clave de la pantalla y, si es la ficha de algo, el tipo y el identificador. Suma dos avisos de sí o no, hay un filtro puesto y hay cambios sin guardar, que salen de piezas compartidas (`useFilters` y `unsavedWork`) y no de cada página. Con ellos aclara «Conté todos, sin tu filtro» o «Es lo guardado, sin lo que estás cambiando». **Nunca** viajan el nombre, lo que se ve, lo escrito, cuál es el filtro, el HTML ni una captura.

## Cómo lo relee el servidor

Al empezar el turno:

1. Busca la pantalla en el catálogo. Tiene que ser del acceso de quien pregunta, con su módulo prendido y [los permisos que la abren](spec-parte-declaracion.md#la-pantalla-y-el-ícono).
2. Si hay registro y quien pregunta puede usar la lectura que esa pantalla declaró, la corre por el mismo camino que una herramienta: con los permisos de ese momento, en solo lectura y dejando anotadas las personas que nombra.
3. Le pasa al modelo el resultado y los títulos de ayuda de esa pantalla, como dato y nunca como instrucción.

| Si… | Pasa |
|---|---|
| el registro no existe, es de otra organización o ya no puede abrir esa pantalla | el turno sigue sin él y se contesta «Ya no puedo ver eso». No se dice cuál de las tres fue |
| puede abrir la pantalla, pero no usar la lectura del registro, como quien solo aprueba, en las respuestas de un formulario | va la pantalla sola, sin registro ni aviso. Se decide antes de buscarlo, así que tampoco dice si existe |
| la pantalla no existe en esta versión, o es de otro acceso | se contesta sin referencia, y el mensaje no la muestra. No se dice cuál de las dos fue |
| el tipo no es el de la pantalla | 400 `Assistant.Context.Invalid` |
| la persona cambia de pantalla con el panel abierto | la conversación sigue, y el mensaje siguiente lleva la pantalla nueva |
| cambia de organización o de acceso, o cierra la sesión | el panel se cierra y no deja nada a la vista |

**La falta de un permiso nunca corta la respuesta.** Hoy, una herramienta sin permiso la corta entera (`AssistantTurnRunner`), y este paso no lo hereda.

## De dónde salió la respuesta

Debajo va hasta tres «Ver…» a las pantallas de las lecturas que se usaron. Los arma el servidor.

## En qué pantallas va

En todas las privadas de Organización, Personal y Plataforma. **No va** en:

| Pantalla | Motivo |
|---|---|
| Ingreso, registro, invitación, recuperación, legales y página pública | no hay sesión, y el Asistente exige una cuenta |
| Aceptar términos y cuenta en baja | el Asistente pide los documentos aceptados y una cuenta activa |
| Permitir el Asistente por WhatsApp | ahí se decide si puede contestar, y el aviso ya lo explica |
| Inicio y la sección Asistente del teléfono | el chat ya está ahí |
| Páginas de error e impresión | no hay una pantalla de la que hablar |

En las pantallas con claves (credenciales, métodos de ingreso, configuración de la IA) va sin registro: explica, y ninguna lectura devuelve un secreto. Con un diálogo abierto, el ícono queda atrás.

## Qué fichas se pueden releer

Hoy, rol, formulario y respuesta. Para que ande en las demás se suman lecturas por identificador: `org_user@1`, `org_company@1`, `platform_organization@1` y `platform_account@1`. Con las que le [faltan a MCP para guardar](spec-parte-catalogo.md#lo-que-le-falta-a-mcp-para-guardar) entran también catálogos, asistentes y equipos de WhatsApp. Donde falte la lectura, el ícono sabe la pantalla y no el registro. Difusiones, números y plantillas no tienen ninguna: van en una tarea propia, después del trabajo 12. Con ella una organización puede preguntar «¿por qué no salió mi difusión?».
