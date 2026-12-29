# Marca de cada organización · Especificación

**Estado:** en curso · diseño aprobado el 26/12/2026. [Alcance actual de colores y letra](../../features/marca.md). [Plan](plan.md) · clave `marca` · KAN-806.

Sigue en [Colores](spec-parte-colores.md) (la regla de contraste y qué pinta cada uno), en [Imágenes](spec-parte-imagenes.md) (logo, ícono y lo que sale hacia afuera) y en [Canales](spec-parte-canales.md) (la matriz y las diez preguntas).

## Qué leer ✓

1. **Decisiones:** [293 y 294](../formularios/hoja-de-ruta.md#5-decisiones-de-producto), y con ellas la 82 (PDF), la 142 (lo elegido), la 210 (avisos), la 262 (elegir), la 273 y la 282 (correos) y la 295 (pase de clientes).
2. **Fichas:** [Organizaciones](../../features/organizaciones.md), [Sitio público](../../features/sitio-publico.md) y, en el front, [Tema](../../../../ArquitecturaBaseMutitenantFront/docs/architecture/tema.md).
3. **Reglas:** [multitenancy](../../rules/multitenancy.md), [archivos](../../rules/archivos.md), [caché](../../rules/cache.md), [concurrencia](../../rules/concurrencia.md), [auditoría](../../rules/auditoria.md), [permisos](../../rules/permisos.md) y [migración](../../guides/migracion.md#convivencia-de-versiones).
4. **IA:** [cómo declara un área lo suyo](../inteligencia-artificial/etapas/ia-base-comun/spec-parte-declaracion.md), de Base de IA.
5. **Referencia:** `docs/design/marca-por-empresa.md` del front de ArquitecturaBase. Allá cada instalación es de **una** empresa: se toma la idea, no el modelo.

## Qué hay hoy

- **Las cuatro marcas** (Genérico, Nexobyte, Tower Travel y Del Sud) son muestras fijas en el código del front. Cualquiera las cambia con los círculos de la barra de arriba, solo en su pestaña.
- **El logo** se sube en Página pública, con «Administrar la página pública». Se guarda como bytes en esa tabla, fuera de la pieza común de archivos. Sale también en los PDF y en los correos de reglas, solo si la página está publicada.
- **La letra** es una sola, Inter.

## Qué decidió Ezequiel y qué propongo

| Decidido | De dónde |
|---|---|
| Logo, ícono, colores y letra son de cada organización, sin código por cliente. La letra, de una lista cerrada | 293 |
| En la app se ve la de la organización con la que entraste. En su página pública, la suya, nunca la de quien mira. En Plataforma y donde no hay organización, la de siempre | 293 |
| El logo de la página pública es el de la marca. Se sube y se guarda en el momento, con versión | 293 |
| Además de los colores básicos, cada parte de la pantalla puede quedar en «Automático» o tener un color propio | 294 |
| Todo anda también por el Asistente, WhatsApp y MCP. Lo simple se confirma con un botón en el chat; lo que les cambia algo a los clientes, en la pantalla | 26/12 |

| Propongo | Para confirmar |
|---|---|
| **Corregir y avisar en vez de rechazar.** Si un color no se lee, la app usa el mismo tono, más oscuro o más claro, y lo dice. Con uno casi negro, subraya los enlaces | aprobado el 26/12 con la lámina 2 |
| **Las cuatro muestras salen de adentro de la aplicación.** Quedan en el ingreso, y sus colores pasan a ser ejemplos del editor, sin nombres de empresas reales | aprobado el 26/12 |
| **La marca entera, también el logo, la cambia quien tiene «Cambiar la configuración»** | falta, antes de la entrega 2. Hoy el logo de la página pública lo cambia quien la edita, que dejaría de hacerlo |
| **El logo va en los PDF y los correos de las reglas aunque la página pública no esté publicada,** salvo que Plataforma la haya bloqueado. Cambia la 82 y la 282 | falta, antes de la entrega 3. Hoy, sin publicarla, el PDF sale solo con el nombre |
| Siete letras: Inter, Public Sans, IBM Plex Sans, Source Sans 3, Hanken Grotesk, Nunito Sans y Poppins. Son las seis de ArquitecturaBase más la que pidió un cliente | aprobado el 26/12 con la lámina 1 |
| **Con Poppins, los números se ven con la letra Inter,** la de siempre. Los suyos no miden todos lo mismo y desalinean los montos de una tabla | aprobado el 27/12/2026, con una imagen de las dos opciones |
| **Por WhatsApp y MCP, cómo queda se cuenta por escrito y con el enlace.** La foto que dibuja la lámina 7 no va | aprobado el 26/12/2026: [qué llega](spec-parte-canales.md#la-vista-previa-por-whatsapp-y-mcp) |
| Viene incluida para todas: no es un módulo ni se cobra | no hace falta |

## Qué se puede cambiar y qué no

| Se puede | Entrega |
|---|---|
| **Color principal:** botones, enlaces, lo marcado, el foco y la franja de cada pantalla | 1 |
| **Menú** y **Acento del menú:** el fondo del menú, y lo que marca dónde estás | 1 |
| **Barra de arriba, Encabezados y Filas alternadas:** en «Automático» hasta que alguien los cambia | 1 |
| **Letra,** de la lista | 1 |
| **Logo** e **Ícono** | 2 |
| **Cada pieza por separado** (294): textos, bordes, chat, gráficos | 4 |

| No se puede | Por qué |
|---|---|
| Los colores de los estados: activo, atención, error | tienen que significar lo mismo en todas las organizaciones, y más para quien trabaja en dos |
| Tamaños, esquinas, íconos, el lugar de las cosas y los textos | es la misma aplicación para todos |
| Modo oscuro, código propio, una letra de afuera o un SVG | rompen pantallas o meten código ajeno |
| El ingreso | la cuenta es una sola y sirve para varias organizaciones |
| La invitación, los correos de la cuenta y quién figura como remitente | los manda la aplicación (282) |
| Los colores y la foto de WhatsApp | son de WhatsApp y de Meta |
| Una marca por empresa dentro de una organización | la 293 la fija por organización |

## Dónde se ve cada cosa

| Lugar | Colores y letra | Logo | Ícono |
|---|---|---|---|
| Aplicación de la organización, en la compu | entrega 1 | arriba del menú, 2 | menú contraído, 2 |
| Aplicación de la organización, en el celular | entrega 1, sin la barra de arriba, que ahí no está | en «Más», 2 | — |
| Pestaña del navegador | — | — | 2, con el nombre de la organización |
| Página pública y directorio | página, 3 | hoy; de la marca, 2 | pestaña del sitio, 3 |
| Correos de las reglas de un formulario | una línea arriba, 3. Sin la letra: los programas de correo no la cargan | hoy; con su proporción, 2 | — |
| PDF de un formulario | se elige en cada diseño (82) y se suma «El de la marca», 3 | igual que en los correos | — |
| Asistente, en la app | los toma solo, 1 | — | — |
| Ingreso, acceso personal y Plataforma | los de siempre | no | no |
| Portada, directorio, términos y privacidad | los de siempre, también con la sesión de una organización abierta | no | no |

**Quien está en dos organizaciones ve cambiar la marca al pasar de una a otra.** No queda ningún color de la anterior: al cambiar se vuelve primero a los de siempre. En el navegador no se guarda nada de la marca.

## Qué se construye

### El editor

En **Administración › Marca**, justo antes de Página pública ([el orden del menú](../plan-de-desarrollo.md#seis-desarrollos-en-tandas)). Tiene cuatro partes: Colores, Letra, Volver atrás y Vista previa. En la segunda entrega se suma Logo e ícono, arriba de todo.

- **Empezar de un ejemplo.** Cinco combinaciones: Petróleo (la de fábrica), Lima, Noche, Cielo y Terracota. Se cargan en la vista previa y se ajustan. Si tapan algo que la persona había elegido, aparece «Volver a lo que tenías».
- **Cada color** se elige con la muestra o se escribe con su código. Uno propio trae ↺ para volverlo a «Automático» o al de fábrica. Un código mal escrito se marca en su campo y dice cómo elegirlo.
- **Vista previa.** Muestra la aplicación en la compu y en el celular, un botón, un enlace, un campo y lo marcado. «Nueva» y «La de ahora» permiten comparar. Arriba dice siempre quién la ve: «Todavía la ves solo vos, hasta que guardes» o «Así la ven todos ahora». En el celular queda fija mientras se elige.
- **Guardar** aplica a todos: «Guardamos la marca. Los demás la ven al recargar o en unos minutos», con «Deshacer». Sin cambios, el botón está apagado.
- **Dos personas a la vez.** Quien guarda segundo ve «Otra persona cambió esto mientras lo editabas», con lo suyo intacto.
- **Solo lectura.** Con «Ver la configuración» se ve la marca, sin botones, y dice qué permiso hace falta para cambiarla.

### Que siempre se lea bien

**Lo que elegís se respeta donde se puede leer, y donde no, se usa el mismo tono más oscuro o más claro.** El detalle, los mínimos y las pruebas están en [Colores](spec-parte-colores.md).

> Amarillo `#FFD400`: los botones quedan amarillos, con letra oscura. Los enlaces van en `#7D6800`, el mismo tono más oscuro, porque amarillo sobre blanco no se lee. El editor lo dice al lado del color y ofrece otra forma de usarlo.

### Volver atrás

Tres caminos:

1. **Antes de guardar,** «Descartar cambios».
2. **Recién guardado,** «Deshacer» en el aviso.
3. **Días después,** la lista «Volver atrás»: las últimas diez versiones, con fecha y quién la guardó, y al final **la de fábrica**. «Usar» la carga en la vista previa. Se aplica al guardar, y ese guardado queda como una versión más: volver atrás también se puede deshacer.

Vuelven los colores y la letra. El logo y el ícono tienen su propio «Volver al anterior». **Guardar lo mismo no suma una versión, y las seguidas de un mismo programa cuentan como una:** así un sistema conectado no borra las de las personas.

### Logo e ícono, y lo que sale hacia afuera

La segunda entrega suma el logo y el ícono en la app. La tercera lleva la marca a la página pública, los correos de las reglas y los PDF. El detalle, en [Imágenes](spec-parte-imagenes.md).

### Colores por pieza (cuarta entrega)

La 294. La lista de «Más colores» crece a unas 45 piezas en grupos, cada una en «Automático» o «Propio». Va última porque la regla de colores resuelve sola la mayoría de las marcas. Acá sí se revisa antes de guardar: si la persona elige el texto **y** el fondo y no se leen, el campo lo marca y ofrece «Usar el más parecido que se lee». Las versiones las incluyen, y la de fábrica las borra.

## Quién puede

| Qué | Permiso |
|---|---|
| Ver la marca puesta | cualquier miembro, sin permiso: es lo que pinta la pantalla |
| Leer la ayuda de Marca | cualquier miembro: explica quién la cambia y a quién pedírselo |
| Entrar a Marca y ver qué hay cargado | «Ver la configuración» (`settings.read`) |
| Cambiar colores, letra, logo e ícono | «Cambiar la configuración» (`settings.manage`) |
| Publicar la página y sus datos | «Administrar la página pública» (`publicpage.manage`), como hoy |

- **Quién pierde algo.** En la segunda entrega, quien tiene «Administrar la página pública» y no «Cambiar la configuración» deja de poder cambiar el logo. Es a propósito: ese logo cambia también el menú de todos, los PDF y los correos. La pantalla lo explica.
- **Quién gana algo.** Quien tiene «Cambiar la configuración» y no «Administrar la página pública» pasa a cambiar el logo de una página ya publicada y, desde la tercera, sus colores. También un programa conectado que ya tenga ese permiso.
- **No se crea un permiso nuevo:** la 293 toma la ME8 de ArquitecturaBase, que ya lo descartó.
- **Plataforma no ve ni toca** la marca de una organización. Ante algo ofensivo bloquea la página, que frena lo que sale hacia afuera, o la suspende.

## Pantallas ✓

**Ezequiel aprobó el 26/12/2026 los de la primera entrega:** MO1 a MO4 y MO7. MO5 y MO6 se aprueban antes de la suya. Siete pares, que se abren desde su [guía](../../../../ArquitecturaBaseMutitenantFront/docs/design/estudio/MO-Marca/README.md).

| Tablero | Qué muestra | Entrega |
| --- | --- | --- |
| `MO-Editor` · `M-MO-Editor` | Colores y letra: de fábrica, eligiendo, más colores, letra, guardada, solo lectura, conflicto, código inválido, cargando, error y sin permiso | 1 |
| `MO-Contraste` · `M-MO-Contraste` | Amarillo, azul medio, acento que se pierde, menú claro y encabezados oscuros | 1 |
| `MO-Volver` · `M-MO-Volver` | Versiones, la de fábrica, una anterior, deshacer, un ejemplo sobre lo mío y salir sin guardar | 1 |
| `MO-DosMarcas` · `M-MO-DosMarcas` | La misma pantalla con Aurora, Andina, la de fábrica y cuatro a la vez | 1 y 2 |
| `MO-Imagenes` · `M-MO-Imagenes` | Sin logo, subiendo, con logo, oscuro, cuadrado, archivo que no sirve, quitar, volver y borrar | 2 |
| `MO-Publico` · `M-MO-Publico` | Página pública, correos, PDF, y el logo en Página pública con y sin permiso | 2 y 3 |
| `MO-Canales` · `M-MO-Canales` | Las mismas preguntas en el Asistente, WhatsApp y un programa conectado, y sin permiso | 1 |

- **Dos excepciones aprobadas con el tablero:** la vista previa va al lado, a media pantalla, y una frase dice quién la ve y qué color se corrigió.
- **Mandan sobre el dibujo:** en `MO-Canales`, por WhatsApp y MCP va el antes y el después por escrito, y no la foto. La tarjeta con botón y el ícono de IA son de Base de IA. Los recuadros con línea de puntos no van. En la vista previa, los nombres del listado van en el color de los textos, como en la app.
- **Por dibujar,** antes de cada entrega: «Más» del celular con el logo (2), el logo subido en Configuración de Plataforma (3) y Colores por pieza (4).

## Contrato ✓

Todo bajo `[Access(Business)]`. La organización sale de la sesión, nunca del pedido. Las rutas de imágenes y las públicas están en [Imágenes](spec-parte-imagenes.md#rutas).

| Método y ruta | Permiso | Entra y sale | Entrega |
|---|---|---|---|
| `GET /api/organization/brand` | `settings.read` | `{ id, version, colors, font, adjustments, savedAtUtc, savedBy, revisions }` | 1 |
| `PUT /api/organization/brand` | `settings.manage` | `{ colors, font, version }` → `{ version, adjustments }` | 1 |
| `GET /api/me` | sesión | suma `organizationBrand`: `{ version, colors, font }`. Es `null` con la de fábrica, en Personal, en Plataforma y si la persona o la organización no están activas | 1 |

- **`colors`** son seis claves: `primary`, `menu`, `menuAccent`, `topBar`, `header` y `alternateRow`. Cada una es `#RRGGBB` o `null`, que quiere decir «Automático». Las seis en `null` con `inter` es la de fábrica.
- **`adjustments`** dice qué se corrigió: `{ piece, reason, chosen, used }`. Con `linksUnderlined` los dos colores son iguales: cambia solo el subrayado. Lo calcula el servidor con la misma regla que la pantalla. Es lo que cuenta el Asistente y lo que recibe un programa por MCP.
- **`revisions`** trae hasta diez, la primera es la que está en uso. Volver a una es un `PUT` con sus valores: no hay otra ruta para escribir.
- **`savedBy`** es una persona, una integración o el sistema: «Lucía Fernández» o «Integración · Diseño». Nunca un correo. `id` es el de la organización.
- **Errores:** `Branding.Brand.ColorInvalid` y `Branding.Brand.FontUnknown` (400, en su campo), y el 409 de siempre.
- **Versión:** la primera vez es 0. Dos primeros guardados a la vez dan 409, como en Página pública. Ningún `PUT` necesita clave de repetición: el segundo con la misma versión no pisa nada. Por WhatsApp y MCP, el escritor deja además su recibo, como pide la [Base común](../inteligencia-artificial/etapas/ia-base-comun/spec-parte-declaracion.md#una-acción-botón-o-pantalla): un segundo toque contesta «Eso ya está hecho» y no un conflicto.
- **Cuotas:** las generales. Ningún perfil nuevo.
- **Un color que no se lee nunca es un error.** Un sistema por MCP lo manda, se guarda y recibe el aviso.

## Datos ✓

| Tabla | Qué guarda | Entrega |
|---|---|---|
| `tenant.OrganizationBrands` | una fila por organización: seis colores que pueden ser nulos, de siete caracteres, la letra y la versión | 1 |
| `tenant.OrganizationBrandRevisions` | hasta diez por organización: número, los mismos valores, cuándo y quién, sea persona o integración | 1 |
| Las de imágenes | en [su parte](spec-parte-imagenes.md#datos) | 2 y 3 |

- **Privadas de la organización:** `ITenantOwned`, RLS y la clave compuesta con `TenantId`. La fila nace al guardar por primera vez. **Sin fila, todo se ve como hoy.**
- **Un color por columna y no un JSON,** para que la auditoría diga «Color principal: #00695E → #1D5FBF» sin código aparte. Las piezas de la cuarta entrega van en su propia tabla.
- **Las versiones no son auditables por sí mismas.** Si lo fueran, cada guardado dejaría tres renglones en Auditoría.
- **La página pública lee sin sesión.** El servidor resuelve primero la dirección (publicada, activa y sin bloquear) y recién entonces entra a esa organización, como `TenantSettingsLoader`. La tabla nunca se abre a lectores anónimos ([ADR 0031](../../decisions/README.md)).
- **Caché:** `t:<organización>:brand`, cinco minutos, con su etiqueta. `/api/me` suma esa sola lectura. El sitio público usa su clave `s:`.
- **Ubicación (H01): central,** como `TenantSettings` y `PublicPages`, porque la usan el sitio público, el directorio y los correos.
- **Datos personales:** quién guardó cada versión. Si esa cuenta se da de baja, se ve «Cuenta borrada».
- **Volumen:** una fila y hasta diez versiones por organización, y como mucho cuatro imágenes chicas. No crece con el uso, y el tope de diez va en el contrato. No hay trabajos por reloj.

### Dos versiones conviviendo

| Qué pasa | Cómo se resuelve |
|---|---|
| Un front viejo recibe `organizationBrand` | lo ignora y se ve como hoy |
| Un front nuevo habla con un back viejo | no llega el campo: marca de fábrica. Marca muestra «No pudimos cargar la marca» |
| Se agrega una letra | el back la acepta un despliegue después de que el front la trae. Una letra desconocida se ve en Inter |
| El logo pasa de la página pública a la marca, y el de Plataforma, de una dirección a un archivo | [cuatro pasos](spec-parte-imagenes.md#el-logo-que-ya-está-cargado), uno por despliegue |
| Hay que volver a la versión anterior | nada se borra en el mismo despliegue que lo reemplaza. Con la 2, el logo está en los dos lugares |

## Pasos ✓

El detalle, con archivos, dependencias y pruebas, está en el [plan](plan.md).

| Entrega | Qué queda andando | Espera |
|---|---|---|
| **1 · Colores y letra** | el editor, la vista previa, volver atrás y las consultas y cambios por chat | La pantalla, nada: Carpetas ya está en `main`. Lo del chat, la Base de IA |
| **2 · Logo e ícono** | subirlos y verlos en el menú, «Más», la pestaña y donde hoy sale el logo | la 1 |
| **3 · Hacia afuera** | página pública, correos, PDF y logo de Plataforma | la 2 |
| **4 · Colores por pieza** | la 294 completa | la 1. Conviene después de usar la 1 con marcas reales |

## Aceptación de contrato

### MO-01 · Nadie queda con una pantalla ilegible

**Cambio.** Agregado

**Prueba.** Guardar `#FFD400` como color principal, y después blanco, negro y gris medio en el principal y el menú.

**Resultado exigido.** Todo texto queda en 4,5:1 o más sobre su fondo, y el borde del botón, el foco y lo marcado, en 3:1. Con un color casi negro, los enlaces van subrayados. El guardado nunca se rechaza por el color y `adjustments` dice qué se corrigió.

### MO-02 · Dos organizaciones no se mezclan

**Cambio.** Agregado

**Prueba.** Con Acme en azul y Beta en rojo, pasar de una a otra con la caché caliente, abrir el sitio de Beta desde una sesión de Acme y pedir una imagen de Beta con una sesión de Acme. Tener las dos abiertas en dos pestañas y recargar.

**Resultado exigido.** Cada una se ve con lo suyo y no queda ningún color de la otra. La imagen ajena responde 404, igual que una inventada.

### MO-03 · Volver atrás

**Cambio.** Agregado

**Prueba.** Guardar tres marcas, usar la primera, guardar y volver a la de fábrica. Después, un programa guarda veinte veces seguidas.

**Resultado exigido.** Cada paso de una persona queda como una versión. La de fábrica se ve exactamente igual que antes de tener marca. Nunca hay más de diez, y las del programa cuentan como una.

### MO-04 · Dos personas a la vez

**Cambio.** Agregado

**Prueba.** Dos sesiones abren Marca y guardan colores distintos. Repetir con el primer guardado de la organización, y con dos subidas de logo a la vez. En otra, subir un logo mientras alguien elige colores.

**Resultado exigido.** El segundo recibe 409 y conserva lo suyo en pantalla. Subir un logo no choca con los colores. Nada se pisa.

### MO-05 · Sin el permiso

**Cambio.** Agregado

**Prueba.** Con Marca abierta y una propuesta sin confirmar en el chat: quitarle a la persona «Cambiar la configuración», sacarla de la organización y suspender la organización. Dar de baja la credencial de un programa conectado.

**Resultado exigido.** Nada se guarda. La pantalla recibe 403 y queda en solo lectura. El Asistente y WhatsApp dicen por qué. Por MCP la herramienta deja de existir. Quien sigue adentro ve la marca puesta.

### MO-06 · El logo viejo no se pierde ni reaparece

**Cambio.** Modificado

**Prueba.** Con un logo cargado antes en Página pública, actualizar y mirar el menú, la página, el directorio y el PDF. Mandar el logo desde una pestaña vieja. Quitarlo y borrarlo, antes y después de que corra el trabajo, y volver a correrlo.

**Resultado exigido.** El de una página publicada sigue en todos lados sin que nadie haga nada. El de un borrador o una bloqueada queda como anterior. La pestaña vieja recibe el mensaje y no guarda. Una vez quitado, no vuelve solo, tampoco al volver a la versión anterior.

### MO-07 · Plataforma frena un logo

**Cambio.** Agregado

**Prueba.** Bloquear la página de una organización, con y sin página creada, y mandar un correo de una regla y armar un PDF.

**Resultado exigido.** La página, el directorio, el correo y el PDF salen sin el logo ni los colores, con el nombre. Adentro de la aplicación se sigue viendo. Al desbloquear, vuelve.

## Acciones del asistente ✓

La [matriz por operación](spec-parte-canales.md#matriz-por-operación), los canales y las diez preguntas están en Canales. En resumen: dos consultas (`org_brand@1` y `org_brand_preview@1`), dos cambios con botón (`brand.edit@1` y `brand.restore@1`), que desde la tercera entrega abren la pantalla, y uno con pantalla en la segunda (`brand.image.remove@1`). Subir una imagen queda solo en la aplicación.

## Qué verificar al arrancar ✓

| Marca | Qué hay que confirmar | Qué asume esta spec |
| --- | --- | --- |
| ⚙ Carpetas | cómo quedaron `Sidebar.tsx`, `PrivateLayoutFrame.tsx`, `Breadcrumbs.tsx` y `MorePage.tsx` | el menú de Administración sigue siendo una lista en `navigation/business.ts`. Así quedó el 26/12 |
| ⚙ Base de IA | si E1a ya entró, y si la tarjeta admite una vista previa del área | [lo que hoy dice su contrato](../inteligencia-artificial/etapas/ia-base-comun/spec-parte-declaracion.md) |
| ⚙ Colores | que nadie sumó otro uso de `--marca` con letra blanca o con transparencia | hoy lo usan 48 archivos |
| ⚙ Letras | nada: se midieron con la primera mitad | [La letra](spec-parte-colores.md#la-letra) |
| ⚙ Archivos (2) | que `StoredFiles` siga como `operativa` en el inventario | la segunda entrega la pasa a `quien confirma` |

## Decisiones tomadas

Técnicas, sin preguntar:

- **La regla vive en los dos repos** y se compara con el mismo archivo de casos. En el front, para que la vista previa sea instantánea. En el back, para avisar por chat y MCP.
- **`--marca` no pasa a ser el color elegido.** Es el tono que se lee. El elegido va en `--marca-boton`, que solo usan los botones principales. Así no hay que rehacer los 48 archivos que hoy usan `--marca`.
- **La marca viaja en `/api/me`,** que ya se pide al entrar y al cambiar de organización. Hasta que llega se ve la pantalla de inicio de siempre, y no hace falta guardar nada en el navegador.

## Fuera de esta etapa

Dominio propio, instalar la app con ícono propio, modo oscuro, marca por empresa, «Vas a volver a Delta» en el ingreso, que el remitente de un correo sea la organización, que Plataforma vuelva una marca a la de fábrica con motivo y elegir los colores desde el logo.

## Cómo se cierra ✓

- **«Código listo»** y **«Verificada»** por cada entrega, con la [forma de siempre](../../guides/conducir-una-etapa.md). La entrega 1 no se da por terminada sin sus canales. Qué se recorre está en el [plan](plan.md#verificación-de-la-etapa).
- **Contraste medido en la app real,** con la misma prueba del diseño: cero textos nuevos por debajo del mínimo.
- **Las diez preguntas** en los canales habilitados, y otra vez sin el permiso.
- **Documentos:** ficha `docs/features/marca.md`, manual en `docs/manual/organizacion/`, [Tema](../../../../ArquitecturaBaseMutitenantFront/docs/architecture/tema.md) y la excepción del logo en [archivos](../../rules/archivos.md).

## Requisitos previos

El aviso del coordinador. K1 y Carpetas ya están en `main`. **No espera la etapa 10, ni Módulos, ni ningún proveedor.**
