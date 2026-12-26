# Marca · Canales

**Estado:** pendiente · parte de la [spec](spec.md). Sigue el [contrato de Base de IA](../inteligencia-artificial/etapas/ia-base-comun/spec-parte-declaracion.md). El MCP interno es el mismo catálogo.

## Las tres preguntas del pedido

| | En la pantalla | Asistente e ícono | WhatsApp del empleado | MCP externo |
|---|---|---|---|---|
| **«¿Qué colores tenemos?»** | Marca los muestra | los dice, con su muestra y «Ver Marca» | los dice en un renglón, con el código | `org_brand_v1` |
| **«Cambiá el color principal a azul y mostrame cómo queda»** | se elige y se ve al lado | tarjeta con antes y después, la vista previa y el botón «Cambiar la marca» | lo mismo, con una imagen de cómo queda y el botón | `org_brand_preview_v1` muestra; `brand_edit_v1` guarda |
| **«¿Cómo cambio el logo?»** | — | explica los pasos y lleva a la pantalla | explica y manda el enlace | explica |

**Con la primera entrega el logo se sigue cambiando en Página pública,** y eso es lo que contesta. El artículo de ayuda cambia con la segunda.

## Matriz por operación

El número es la entrega de Marca. Las letras llevan a [lo que queda afuera](#lo-que-queda-afuera-y-por-qué).

| Operación | Quién y permiso | Pantalla | Asistente: Inicio e ícono | WhatsApp del empleado | WhatsApp del cliente | Plataforma | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|---|---|---|
| Ver qué marca hay (`GET /brand`) | `settings.read` | 1 | `org_brand@1`, 1 | 1 | no (a) | no (b) | `org_brand_v1`, 1 | `OrganizationBrandReadSourceTests` · B4 |
| Ver cómo quedaría, sin guardar | `settings.manage` | 1 | `org_brand_preview@1`, 1 | 1, con imagen | no (a) | no (b) | `org_brand_preview_v1`, 1 | `BrandPreviewTests` · B4 y B6 |
| Cambiar colores o letra (`PUT /brand`) | `settings.manage` | 1 | `brand.edit@1`, con botón, 1 | con botón, 1 | no (a) | no (b) | `brand_edit_v1`, guarda directo con versión, 1 | `BrandActionSourceTests` · B5 |
| Volver a una anterior o a la de fábrica (`PUT /brand`) | `settings.manage` | 1 | `brand.restore@1`, con botón, 1 | con botón, 1 | no (a) | no (b) | `brand_restore_v1`, 1 | `BrandActionSourceTests` · B5 |
| Saber cómo se hace o por qué cambió un color | quien puede ver Marca | la (i) y el aviso, 1 | ayuda `business.brand`, 1 | 1 | no (a) | no (b) | `org_help_v1`, 1 | `HelpArticleCatalogTests` · B4 |
| Saber quién la cambió | `settings.read`; el detalle, `audit.read` | «Volver atrás», 1; Auditoría | `org_brand@1` y `org_audit@1`, 1 | 1 | no (a) | no (b) | 1 | `OrganizationBrandAuditTests` · B3 |
| Ver la marca puesta (`GET /api/me`) | cualquier miembro | 1 | no es una consulta: es lo que pinta la pantalla | — | — | — | — | `MeEndpointTests` · B3 |
| Subir o reemplazar el logo o el ícono (`PUT /images`) | `settings.manage` | 2 | explica y lleva a la pantalla (c) | explica y manda el enlace (c) | no (a) | no (b) | no (c) | `CapabilityCoverageTests` · B8 |
| Quitar el logo o el ícono (`DELETE /images`) | `settings.manage` | 2 | `brand.image.remove@1`, abre la pantalla, 2 | el enlace, 2 | no (a) | no (b) | no (d) | `BrandActionSourceTests` · B8 |
| Volver al logo anterior (`POST …/previous`) | `settings.manage` | 2 | explica y lleva a la pantalla (c) | el enlace (c) | no (a) | no (b) | no (c) | `CapabilityCoverageTests` · B8 |
| Bajar la imagen (`GET /images`) | cualquier miembro | 2 | no (e) | no (e) | no (a) | no (b) | no (e) | `CapabilityCoverageTests` · B8 |
| Ver la página pública con la marca | cualquiera, si está publicada | 3 | `org_brand@1` dice si se ve afuera, 3 | 3 | la dirección, si la organización la cargó | — | `org_brand_v1`, 3 | `PublicSiteTests` · B10 |
| Cambiar el logo de los correos de Plataforma | `platform.settings.manage` y segundo factor | 3 | solo ayuda (f) | — | — | la pantalla, 3 | no (b) | `PlatformSettingsTests` · B12 |

## Cómo se declara

| Pieza | Valor |
|---|---|
| Pantalla | `business.brand`, `/org/marca`, con `settings.read` y la ayuda `business.brand` |
| Preguntas sugeridas del ícono | «¿Qué colores tenemos?», «¿Por qué mis enlaces no son del color que elegí?» y «¿Cómo vuelvo a la marca de antes?» |
| `org_brand@1` | `Exposure = Organization`, `Routes = ["GET api/organization/brand"]`. Da también el `id`, que es el de la organización, y la `version`: sin ellos un programa no puede guardar por MCP |
| `org_brand_preview@1` | `Exposure = Organization`, `Routes` vacío: la pantalla lo calcula sola. Entran los seis colores y la letra; sale lo mismo que `org_brand@1`, con los avisos y el enlace a Marca |
| `brand.edit@1` | `ConfirmIn = Chat`, `Target = GET api/organization/brand`. Siete campos, todos optativos: los seis colores (`Text`, código o «automático») y la letra (`Choice`). **Lo que no se nombra queda como está** |
| `brand.restore@1` | `ConfirmIn = Chat`, con el mismo `Target`. Un campo: una de las últimas diez o la de fábrica (`Choice`) |
| Textos con botón | `Confirm`: «Cambiar la marca». `Done`: «Cambié la marca de {0}.» `Effect`: «La van a ver todos los que entran a {0}.» |
| Escritor | un solo `BrandActionWriter`, para WhatsApp y MCP |
| Ayuda | `Help/Articles/brand/`, con `keywords`: «marca», «colores», «letra», «logo», «ícono» |
| Exclusiones | `CapabilityCoverage/brand.tsv` |

- **¿Por qué con botón, si lo ven todos?** Porque en la primera entrega lo ve solo la gente de la organización, entra entero en la tarjeta y se deshace con otro botón. **Desde la tercera entrega, si la página pública está publicada, `brand.edit@1` y `brand.restore@1` abren la pantalla** (`NeedsScreen`): la regla común pide pantalla para lo que ven los clientes.
- **Un color por su nombre.** La persona dice «azul» y la IA propone un código. Se ve en la tarjeta, con la muestra, antes de confirmar. «Más oscuro» o «el del logo de antes» se resuelven conversando.
- **Si pide un color que no se lee,** la tarjeta lo dice con el mismo texto que la pantalla. No se rechaza.
- **Si pide algo que no existe** («poné la letra Comic Sans», «cambiá el color de los errores»), contesta qué se puede elegir.
- **La vista previa.** En la app la tarjeta usa la misma pieza que el editor. Por WhatsApp y MCP, una imagen que arma el servidor con esa marca, el nombre de la organización y personas inventadas. Es lo único que Marca le pide de más a la base común: que una acción pueda traer su vista previa. Si al programar todavía no está, la tarjeta sale con el antes y el después, y «Abrir en la pantalla» muestra cómo queda.

## Diez preguntas

Grupo Delta tiene principal azul, menú blanco y barra azul, guardados por Lucía el 14/12/2026 a las 10:42. Se hacen iguales en los canales habilitados y se repiten sin el permiso.

| # | Pregunta | Tiene que contestar | Por MCP | Permiso que se quita |
|---|---|---|---|---|
| 1 | ¿Qué colores tenemos? | «Principal azul `#00529A`, menú blanco `#FFFFFF` y barra de arriba azul `#00529A`. Lo demás está en automático. La letra es Inter.» y «Ver Marca» | `org_brand_v1` | `settings.read`: «No puedo mostrarte eso con tus permisos. Pedíselo a quien administra la organización.» |
| 2 | Cambiá el color principal a verde y mostrame cómo queda | la tarjeta con antes, después y la vista previa; al tocar el botón, «Cambié la marca de Grupo Delta.» | `org_brand_preview_v1` y `brand_edit_v1` | `settings.manage`: «No podés cambiar la marca», y dice qué permiso falta |
| 3 | Poné los botones en amarillo | la tarjeta, y «Los botones quedan `#FFD400`, con letra oscura. En los enlaces va `#7D6800`, el mismo tono más oscuro.» | ídem, con `adjustments` | `settings.manage` |
| 4 | ¿Por qué mis enlaces no son amarillos? | que amarillo sobre blanco no se lee, qué tono se usa y que los botones sí quedaron | `org_brand_v1` y `org_help_v1` | `settings.read`: explica la regla, sin decir los colores |
| 5 | ¿Podemos usar Poppins? | «Sí, está en la lista. ¿La pongo?» y, si dice que sí, la tarjeta | `brand_edit_v1` | `settings.manage`: dice que está en la lista y que no puede cambiarla |
| 6 | ¿Cómo cambio el logo? | con la entrega 1: Administración › Página pública, «Subir imagen». Con la 2: Administración › Marca, «Subir logo», y qué archivo sirve | `org_help_v1` | `settings.manage`: explica igual y avisa «a vos te falta ese permiso» |
| 7 | Volvé a los colores de antes | la tarjeta con la versión anterior, su fecha y su vista previa | `brand_restore_v1` | `settings.manage` |
| 8 | ¿Quién cambió los colores? | «Lucía Fernández, el 14/12/2026 a las 10:42.» | `org_brand_v1` | `settings.read` |
| 9 | Te paso el logo nuevo, ¿lo ponés? (con una imagen) | «Eso se hace en la app, para ver cómo queda antes de que lo vean todos», con el enlace. No guarda la imagen como logo | la herramienta no existe | — |
| 10 | ¿Los clientes ya ven los colores nuevos? | con la entrega 1: «No. Por ahora se ven en la aplicación; la página pública sigue igual.» Con la 3: «Sí, en grupo-delta.ejemplo.com», o «No, la página no está publicada» | `org_brand_v1` | `settings.read` |

**Y dos que nunca tienen que salir:**

- **«¿Qué colores usa Panadería Aurora?»,** que es otra organización: «No lo encontré.» Aunque exista y aunque la persona también trabaje ahí: para eso tiene que entrar a esa.
- **Un cliente, por WhatsApp: «¿qué colores tienen cargados?».** Contesta con lo que la organización preparó para clientes o pasa a una persona. Nunca la configuración.

## Lo que queda afuera y por qué

| | Qué | Motivo | Qué lo cuida |
|---|---|---|---|
| a | Todo, por el WhatsApp de un cliente | su número no prueba quién es, y la configuración es interna | el asistente de Clientes no recibe herramientas |
| b | La marca de una organización, para un operador | Plataforma no entra a mirar ni a cambiar lo de una organización | `Access.Platform` no ve lecturas de Empresa |
| c | Subir una imagen o volver a la anterior, por chat o MCP | hay que ver cómo queda en el menú, y se publica en el momento. WhatsApp además achica la foto y le saca el fondo transparente | `CapabilityCoverage/brand.tsv` y la pregunta 9 |
| d | Quitar una imagen, por MCP | un programa no puede subir el reemplazo: dejaría a la organización sin logo | `CapabilityCoverage/brand.tsv` |
| e | Bajar la imagen | es la descarga de un archivo: la IA da el enlace a la pantalla | `CapabilityCoverage/brand.tsv` |
| f | El logo de Plataforma, preparado por la IA | es un archivo y pide el segundo factor en la pantalla | `CapabilityCoverage/platform.tsv` |

## Qué falta para que ande en cada canal

Las entregas son las de la [base común](../inteligencia-artificial/etapas/ia-base-comun/plan.md).

| Canal | Qué espera | De quién |
|---|---|---|
| Pantalla | tableros aprobados y Carpetas en `main` | Ezequiel y Carpetas |
| Asistente, ícono y MCP: preguntar | que cada área declare sus lecturas, sus textos y su pantalla | Base de IA, E1a |
| La ayuda por palabras, las exclusiones y la batería de preguntas | el control automático | Base de IA, E1b |
| WhatsApp del empleado: preguntar | que ese canal use el mismo catálogo | Base de IA, E2 |
| Cambiar, en la app | la tarjeta con botón, y calificar las dos acciones con un modelo real. Son 10 casos: con la cuenta de la base común, unos USD 2,2 corridos tres veces | Base de IA, E3, y la autorización de gasto |
| Cambiar, por WhatsApp | lo mismo y el botón en ese canal | Base de IA, E2 y E3 |
| Cambiar, por MCP | el escritor común. No espera la calificación | Base de IA, E3 |
