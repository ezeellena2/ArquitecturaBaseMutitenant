# Marca · Canales

**Estado:** en curso · parte de la [spec](spec.md). Antes de E3 se confirma en la pantalla. La confirmación directa con recibo y la restauración desde los canales quedan en B5. Sigue el [contrato de Base de IA](../inteligencia-artificial/etapas/ia-base-comun/spec-parte-declaracion.md). El MCP interno es el mismo catálogo. Las referencias a los botones y a `brand.restore@1` describen el contrato previsto para B5.

## Las tres preguntas del pedido

La tabla describe el objetivo de la primera entrega. Hasta que estén B5 y F5, el Asistente abre el editor y el guardado se confirma allí. WhatsApp del empleado depende de E2 para consultas y también de E3 para escrituras.

| | En la pantalla | Asistente e ícono | WhatsApp del empleado | MCP externo |
|---|---|---|---|---|
| **«¿Qué colores tenemos?»** | Marca los muestra | los dice, con su muestra y «Ver Marca» | los dice en un renglón, con su nombre y su código | `org_brand_v1` |
| **«Cambiá el color principal a azul y mostrame cómo queda»** | se elige y se ve al lado | tarjeta con antes y después, la vista previa y el botón «Guardar para todos» | lo mismo, con el antes y el después escritos, el enlace para verlo en la app y el botón | `org_brand_preview_v1` muestra; `brand_edit_v1` guarda |
| **«¿Cómo cambio el logo?»** | — | explica los pasos y lleva a la pantalla | explica y manda el enlace | explica |

**Con la primera entrega el logo se sigue cambiando en Página pública,** y eso es lo que contesta. El artículo de ayuda cambia con la segunda.

## Matriz por operación

El número indica la entrega prevista. Las letras llevan a [lo que queda afuera](#lo-que-queda-afuera-y-por-qué). La columna MCP externo vale para Claude u otra IA compatible. En Empresa decide la integración autorizada para esa organización. Cada consulta y cada cambio vuelven a comprobar sus permisos. La cuenta personal, el cliente y Plataforma quedan fuera de la configuración interna.

- **Consultar, consultar autor y pedir ayuda.** Sí, vista genérica de datos con los permisos de cada fila. El detalle del evento exige Auditoría. La ayuda depende del módulo que aporta los artículos.
- **Simular.** Sí, vista genérica con colores, letra y ajustes de contraste. La muestra visual propia se abre en Marca. Simular conserva la versión.
- **Primer guardado y edición.** Sí, vista genérica de datos con organización, versión y campos seleccionados. Se usa la versión leída, incluso el cero inicial. La integración puede escribir directamente. El Asistente abre el editor para confirmar. La vista común incrustada queda para E3 y F7 de la base de IA. No hay una segunda alta ni un borrado del historial.
- **Restaurar.** Después, B5 y F5 con E3. El detalle propio compara la revisión con lo vigente. Hasta entonces se restaura en la pantalla. Un cambio simultáneo exige releer y revisar.
- **Entregas posteriores.** Las imágenes requieren la pantalla por los motivos del cuadro de exclusiones. La consulta de la apariencia pública espera B10 y la edición por pieza, B13. Se prevén datos genéricos y el detalle visual en la aplicación.

| Operación | Quién y permiso | Pantalla | Asistente: Inicio e ícono | WhatsApp del empleado | WhatsApp del cliente | Plataforma | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|---|---|---|
| Ver qué marca hay (`GET /brand`) | `settings.read` | 1 | `org_brand@1`, 1 | 1 | no (a) | no (b) | `org_brand_v1`, 1 | `OrganizationBrandReadSourceTests` · B4 |
| Ver cómo quedaría, sin guardar | `settings.manage` | 1 | `org_brand_preview@1`, 1 | 1, por escrito | no (a) | no (b) | `org_brand_preview_v1`, 1 | `OrganizationBrandReadSourceTests` · B4 |
| Cambiar colores o letra (`PUT /brand`) | `settings.manage` | 1 | E1b abre Marca. Botón de confirmación después de B5 y F5 con E3 | Después de E2 y E3, según B5 | no (a) | no (b) | `brand_edit_v1`, guarda directo con versión, 1 | `BrandActionSourceTests` · B3 y B5 |
| Volver a una anterior o a la de fábrica (`PUT /brand`) | `settings.manage` | 1 | Después de B5 y F5 con E3, `brand.restore@1` | Después de E2 y E3 con B5 | no (a) | no (b) | Después de B5 y E3, `brand_restore_v1` con versión | `BrandActionSourceTests` · B5 |
| Saber cómo se hace o por qué cambió un color | cualquier miembro | la (i) y el aviso, 1 | ayuda `business.brand`, 1 | 1 | no (a) | no (b) | `org_help_v1`, 1 | `HelpArticleCatalogTests` · B4 |
| Saber quién la cambió | `settings.read`; el detalle, `audit.read` | «Volver atrás», 1; Auditoría | `org_brand@1` y `org_audit@1`, 1 | 1 | no (a) | no (b) | 1 | `OrganizationBrandAuditTests` · B3 |
| Ver la marca puesta (`GET /api/me`) | cualquier miembro | 1 | no es una consulta: es lo que pinta la pantalla | no hay pantalla que pintar | no (a) | no (b) | no: es la sesión de una persona | `MeTests` · B3 |
| Subir o reemplazar el logo o el ícono (`PUT …/images`) | `settings.manage` | 2 | explica y lleva a la pantalla (c) | explica y manda el enlace (c) | no (a) | no (b) | no (c) | `CapabilityCoverageTests` · B8 |
| Quitar el logo o el ícono (`DELETE …/images`) | `settings.manage` | 2 | `brand.image.remove@1`, abre la pantalla, 2 | el enlace, 2 | no (a) | no (b) | no (d) | `BrandActionSourceTests` · B8 |
| Volver al anterior o borrarlo (`…/previous`) | `settings.manage` | 2 | explica y lleva a la pantalla (c) | el enlace (c) | no (a) | no (b) | no (c) | `CapabilityCoverageTests` · B8 |
| Bajar la imagen (`GET …/images`) | cualquier miembro | 2 | no (e) | no (e) | no (a) | no (b) | no (e) | `CapabilityCoverageTests` · B8 |
| Ver la página pública con la marca | cualquiera, si está publicada | 3 | `org_brand@1` dice qué se ve afuera, 3 | 3 | la dirección, si la organización la cargó | — | `org_brand_v1`, 3 | `PublicSiteTests` · B10 |
| Ver el logo y el ícono de una página publicada (`GET /api/public-site/logo`, `/icon` y el del directorio) | cualquiera, si está publicada | 2 y 3 | no: es la imagen que pinta la página | no | no | no | no | `PublicSiteTests` · B9 y B10 |
| Cambiar una pieza (4) (`PUT /brand` con `pieces`) | `settings.manage` | 4 | `brand.pieces.edit@1`, abre la pantalla: son más de ocho datos. `org_brand@1` las cuenta | el enlace, 4 | no (a) | no (b) | `brand_pieces_edit_v1`, con versión, 4 | `BrandActionSourceTests` · B13 |
| Ver, cambiar o quitar el logo de los correos de Plataforma (`…/email-logo`) | `platform.settings.manage` y segundo factor; verlo, `platform.settings.read` | 3 | solo ayuda (f) | no: un operador no entra por WhatsApp | no (a) | la pantalla, 3 | no (b) | `PlatformSettingsTests` · B12 |
| Pasar los logos viejos, una vez (automático) | el sistema | — | no: nadie lo pide. Auditoría dice que fue el sistema | no | no | no | no | `BrandLogoMigrationTests` · B9 |

**Reportes:** ninguno. La marca no se cuenta ni se agrupa: se consulta con `org_brand@1`.

### Retiro de canales

Marca pertenece al núcleo. Al apagar Integraciones para una organización o retirar el módulo, sus herramientas MCP dejan de estar disponibles para esa organización. Al apagar o quitar Asistente desaparecen el panel, la propuesta y la ayuda que aporta. El editor web y los demás canales autorizados conservan su propia disponibilidad. Apagar WhatsApp retira solo ese canal.

Al comprobar cada puerta, comparar datos, versión, efectos, errores y auditoría según el actor real. Retirar antes de descubrir, invocar por nombre y retirar durante la operación antes de entregar. No devolver datos con acceso vencido. Si ya se guardó, conservar el efecto auditado sin repetirlo. Contrastar con otra organización intacta.

## Cómo se declara

| Pieza | Valor |
|---|---|
| Pantalla | `business.brand`, `/org/marca`, con `settings.read` |
| Preguntas sugeridas del ícono | «¿Qué colores tenemos?», «¿Por qué mis enlaces no son del color que elegí?» y «¿Cómo vuelvo a la marca de antes?» |
| Todas las consultas y acciones | `Exposure = Organization` y `Screen = "business.brand"` |
| `org_brand@1` | `Routes = ["GET api/organization/brand"]`. Da también el `id`, que es el de la organización, y la `version`: sin ellos un programa no puede guardar por MCP |
| `org_brand_preview@1` | `Routes` vacío: la pantalla lo calcula sola. Entran los seis colores y la letra; sale lo mismo que `org_brand@1`, con los avisos y el enlace a Marca |
| `brand.edit@1` | `ConfirmIn = Chat`, `Target = GET api/organization/brand`. Siete campos, todos optativos: los seis colores (`Text`, código o «automático») y la letra (`Choice`). **Lo que no se nombra queda como está** |
| `brand.restore@1` | `ConfirmIn = Chat`, con el mismo `Target`. Un campo: una de las últimas diez o la de fábrica (`Choice`) |
| Textos con botón | `Confirm`: «Guardar para todos». `Done`: «Cambié la marca de {0}. Los demás la ven en unos minutos.» `Effect`: «La van a ver todos los que entran a {0}.» |
| Escritor | uno solo, para WhatsApp y MCP |
| Ayuda | `business.brand`, para **cualquier miembro**, con `keywords`: «marca», «colores», «letra», «logo», «ícono» |
| Exclusiones | `CapabilityCoverage/brand.tsv` |

- **¿Por qué con botón, si lo ven todos?** Porque en la primera entrega lo ve solo la gente de la organización, entra entero en la tarjeta y se deshace con otro botón. **Desde la tercera, `brand.edit@1` y `brand.restore@1` abren siempre la pantalla** (`ConfirmIn = Screen`): los colores salen en los correos, los PDF y la página, y la regla común pide pantalla para lo que ven los clientes. La tarjeta lo dice: «Esto lo ven también tus clientes: confirmalo en la pantalla».
- **Un color por su nombre.** La persona dice «azul» y la IA propone un código. Se ve en la tarjeta, con la muestra, antes de confirmar.
- **Si pide un color que no se lee,** la tarjeta lo dice con el mismo texto que la pantalla. No se rechaza.
- **Si pide algo que no existe** («poné la letra Comic Sans», «cambiá el color de los errores»), contesta qué se puede elegir.
- **La vista previa** siempre muestra un botón y un enlace. En la app usa la misma pieza que el editor, dentro de la tarjeta. Por WhatsApp y MCP, [lo que sigue](#la-vista-previa-por-whatsapp-y-mcp).

### La vista previa por WhatsApp y MCP

**Decidido por Ezequiel el 26/12/2026: por escrito y con el enlace.** La foto que dibuja la lámina 7 no va.

- **Por WhatsApp** llega «Color principal: #00695E → #1D5FBF», qué se corrigió, el botón y el enlace que la abre en la app, donde se ve como va a quedar de verdad. Si el cambio es de letra, dice «La letra la ves en la app».
- **Por MCP,** lo mismo en datos.
- **No le pide nada de más a la Base común,** y no hay otro dibujo para mantener igual a la app.

## Diez preguntas

Grupo Delta tiene principal azul, menú blanco y barra azul, guardados por Lucía el 14/12/2026 a las 10:42. Se hacen iguales en los canales habilitados y se repiten sin el permiso.

| # | Pregunta | Tiene que contestar | Por MCP | Permiso que se quita |
|---|---|---|---|---|
| 1 | ¿Qué colores tenemos? | «Principal azul `#00529A`, menú blanco `#FFFFFF` y barra de arriba azul `#00529A`. Lo demás está en automático. La letra es Inter.» y «Ver Marca» | `org_brand_v1` | `settings.read`: «Son los que ves en la aplicación. El detalle lo ve quien administra.» |
| 2 | Cambiá el color principal a verde y mostrame cómo queda | la tarjeta con antes, después y la vista previa; al tocar el botón, «Cambié la marca de Grupo Delta. Los demás la ven en unos minutos.» | `org_brand_preview_v1` y `brand_edit_v1` | `settings.manage`: «No podés cambiar la marca: te falta el permiso «Cambiar la configuración». Pedíselo a quien administra la organización.» |
| 3 | Poné los botones en amarillo | la tarjeta, y «Los botones quedan `#FFD400`, con letra oscura. Los enlaces y lo marcado van en `#7D6800`, el mismo tono más oscuro.» | ídem, con `adjustments` | `settings.manage` |
| 4 | ¿Por qué mis enlaces no son amarillos? | que amarillo sobre blanco no se lee, qué tono se usa y que los botones sí quedaron | `org_brand_v1` y `org_help_v1` | `settings.read`: explica la regla, sin decir los códigos |
| 5 | ¿Podemos usar Poppins? | «Sí, está en la lista. ¿La pongo?» y, si dice que sí, la tarjeta | `brand_edit_v1` | `settings.manage`: dice que está en la lista y quién puede cambiarla |
| 6 | ¿Cómo cambio el logo? | con la entrega 1: Administración › Página pública, «Subir imagen». Con la 2: Administración › Marca, «Subir logo», que se guarda en el momento, y qué archivo sirve | `org_help_v1` | `settings.manage`: explica igual y avisa «a vos te falta ese permiso» |
| 7 | Volvé a los colores de antes | hoy, abrir el historial de Marca. Con B5 y F5, la tarjeta con la versión anterior, su fecha y su vista previa | después de B5, `brand_restore_v1` | `settings.manage` |
| 8 | ¿Quién cambió los colores? | «Lucía Fernández, el 14/12/2026 a las 10:42.» Si fue un programa, «La integración Diseño» | `org_brand_v1` | `settings.read` |
| 9 | Te paso el logo nuevo, ¿lo ponés? (con una imagen) | «Eso se hace en la app, en Administración › Marca. Acá la foto pierde calidad y el fondo transparente», con el enlace. No guarda la imagen como logo | la herramienta no existe | — |
| 10 | ¿Los clientes ya ven los colores nuevos? | con la entrega 1: «No. Por ahora se ven en la aplicación.» Con la 3: «Sí, en grupo-delta.ejemplo.com», o que la página no está publicada. Con Formularios prendido suma, de la ayuda de ese módulo: «También en los correos de tus reglas y en los PDF que usan el color de la marca. Los que ya mandaste siguen igual» | `org_brand_v1` | `settings.read` |

**Y dos que nunca tienen que salir:**

- **«¿Qué colores usa Panadería Aurora?»,** que es otra organización: «Acá contesto solo de Grupo Delta. Para otra organización, entrá a esa.» Contesta lo mismo exista o no, y aunque la persona también trabaje ahí.
- **Un cliente, por WhatsApp: «¿qué colores tienen cargados?».** Contesta con lo que la organización preparó para clientes o pasa a una persona. Nunca la configuración.

## Lo que una persona también dice

| Dice | Tiene que contestar |
|---|---|
| «quedó horrible, volvé», con la tarjeta **sin confirmar** | «No guardé nada: siguen los colores de ahora. ¿Probamos otro?» No propone la versión anterior |
| «hacelo un poco más oscuro», desde el ícono y con colores sin guardar en el editor | «Te hablo de la marca guardada. Lo que estás eligiendo no lo veo: decime qué color oscurezco». Si confirma ahí, el editor se actualiza solo cuando no tiene nada sin guardar |
| «poneme los colores de la empresa» | «¿Cuáles son? Decímelos con palabras, como “amarillo y negro”.» La marca es una para toda la organización: no pregunta de qué empresa |
| «volvé todo como estaba ayer» | la tarjeta con la versión de ayer, y «Vuelvo los colores y la letra. El logo se cambia en Marca» |
| «no me deja cambiar el logo, ayer estaba acá» (2) | «El logo ahora es el de toda la aplicación: sale también en el menú y en lo que manda la organización. Lo cambia quien tiene el permiso “Cambiar la configuración”.» Igual en Página pública, en Marca y en el chat |
| «guardé y a mi compañero no le cambió» | «La ve al recargar o en unos minutos» |
| «me cambió todo, ¿es la misma aplicación?» | «Sí. Cada organización elige sus colores, y estás en Grupo Delta» |

Son del artículo de ayuda, que lee cualquier miembro, y del texto del turno. Van como casos de la calificación.

## Lo que queda afuera y por qué

| | Qué | Motivo | Qué lo cuida |
|---|---|---|---|
| a | Todo, por el WhatsApp de un cliente | su número no prueba quién es, y la configuración es interna | el asistente de Clientes no recibe herramientas |
| b | La marca de una organización, para un operador | Plataforma no entra a mirar ni a cambiar lo de una organización | `Access.Platform` no ve lecturas de Empresa |
| c | Subir una imagen, volver a la anterior o borrarla, por chat o MCP | hay que ver cómo queda en el menú, y se publica en el momento. WhatsApp además achica la foto y le saca el fondo transparente | `CapabilityCoverage/brand.tsv` y la pregunta 9 |
| d | Quitar una imagen, por MCP | un programa no puede subir el reemplazo: dejaría a la organización sin logo | `CapabilityCoverage/brand.tsv` |
| e | Bajar la imagen | es la descarga de un archivo: la IA da el enlace a la pantalla | `CapabilityCoverage/brand.tsv` |
| f | El logo de Plataforma, preparado por la IA | es un archivo y pide el segundo factor en la pantalla | `CapabilityCoverage/platform.tsv` |

## Qué falta para que ande en cada canal

Las entregas son las de la [base común](../inteligencia-artificial/etapas/ia-base-comun/plan.md).

| Canal | Qué espera | De quién |
|---|---|---|
| Pantalla | nada: Carpetas ya está en `main`, y los tableros de la primera entrega, aprobados | — |
| Cambiar, por MCP | la herramienta va con las piezas de hoy, en la misma tarea que la ruta: una prueba exige que toda escritura tenga su escritor. La `version` que pide la da la consulta del renglón de abajo | — |
| Asistente, ícono y MCP: preguntar | que cada área declare sus lecturas, sus textos y su pantalla | Base de IA, E1a |
| La ayuda por palabras, las exclusiones y la batería de preguntas | el control automático | Base de IA, E1b |
| WhatsApp del empleado: preguntar | que ese canal use el mismo catálogo | Base de IA, E2 |
| Cambiar, en la app | la tarjeta con botón, y calificar las dos acciones con un modelo real. Son 10 casos: con la cuenta de la base común, unos USD 2,2 corridos tres veces | Base de IA, E3, y la autorización de gasto |
| Cambiar, por WhatsApp | lo mismo y el botón en ese canal | Base de IA, E2 y E3 |
