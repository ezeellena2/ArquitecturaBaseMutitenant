# Marca de cada organización · Especificación

**Estado:** pendiente · diseño del 26/12/2026, sin programar. [Plan](plan.md) · clave `marca` · KAN-806.

Sigue en [Colores](spec-parte-colores.md) (la regla de contraste y qué pinta cada uno) y en [Canales](spec-parte-canales.md) (la matriz y las diez preguntas).

## Qué leer ✓

1. **Decisiones:** [293 y 294](../formularios/hoja-de-ruta.md#5-decisiones-de-producto), y con ellas la 82 (PDF), la 142 (lo elegido), la 210 (avisos), la 262 (elegir), la 273 (correos de Plataforma) y la 295 (pase de clientes).
2. **Fichas:** [Organizaciones](../../features/organizaciones.md), [Sitio público](../../features/sitio-publico.md) y, en el front, [Tema](../../../../ArquitecturaBaseMutitenantFront/docs/architecture/tema.md).
3. **Reglas:** [multitenancy](../../rules/multitenancy.md), [archivos](../../rules/archivos.md), [caché](../../rules/cache.md), [concurrencia](../../rules/concurrencia.md), [auditoría](../../rules/auditoria.md), [permisos](../../rules/permisos.md) y [migración](../../guides/migracion.md#convivencia-de-versiones).
4. **IA:** [cómo declara un área lo suyo](../inteligencia-artificial/etapas/ia-base-comun/spec-parte-declaracion.md), de Base de IA.
5. **Código para copiar:** `OrganizationSettingsService` (leer, guardar con versión), `TenantSettingsReader` (caché por organización), `PublicPageService` (primer guardado con versión 0), `FormsFileUseContributor` (un uso de archivos) y, en el front, `SettingsPage.tsx`.
6. **Referencia de producto:** la marca por empresa de ArquitecturaBase (`docs/design/marca-por-empresa.md` de su front). Allá cada instalación es de **una** empresa: se toma la idea y no el modelo.

## Qué hay hoy

- **Las cuatro marcas** (Genérico, Nexobyte, Tower Travel y Del Sud) son muestras fijas en el código del front. Cualquiera las cambia con los círculos de la barra de arriba, solo para él y en esa pestaña. No son de ninguna organización.
- **El logo** se sube en Página pública, con «Administrar la página pública». Se guarda como bytes en esa tabla, fuera de la pieza común de archivos. Sale también en los PDF y en los correos de reglas, pero solo si la página está publicada.
- **La letra** es una sola, Inter.
- **Los correos** muestran el logo en 24 × 24: uno apaisado saldría aplastado.

## Qué decidió Ezequiel y qué propongo

| Decidido | De dónde |
|---|---|
| Logo, ícono, colores y letra son de cada organización, sin código por cliente. La letra, de una lista cerrada | 293 |
| En la app se ve la de la organización con la que entraste. En su página pública, la suya, nunca la de quien mira. En Plataforma y donde no hay organización, la de siempre | 293 |
| El logo de la página pública es el de la marca. Se suben y se guardan en el momento, con versión | 293 |
| Además de los colores básicos, cada parte de la pantalla puede quedar en «Automático» o tener un color propio | 294 |
| Todo anda también por el Asistente, WhatsApp y MCP. Lo simple se confirma con un botón en el chat | 26/12 |

| Propongo | Para confirmar |
|---|---|
| **Corregir y avisar en vez de rechazar.** Si un color no se lee, la app usa el mismo tono más oscuro o más claro donde hace falta y lo dice | con la lámina 2 |
| **Las cuatro muestras salen de adentro de la aplicación.** Quedan en el ingreso, para demostraciones, y sus colores pasan a ser ejemplos del editor, sin nombres de empresas reales | sí |
| **La marca entera la cambia quien administra la configuración,** también el logo | sí |
| **El logo va en los PDF y los correos aunque la página pública no esté publicada** | sí |
| Siete letras: Inter, Public Sans, IBM Plex Sans, Source Sans 3, Hanken Grotesk, Nunito Sans y Poppins. Son las seis de ArquitecturaBase, que ya usan clientes que van a pasar, más la que pidió uno | con la lámina 1 |
| Viene incluida para todas las organizaciones. No es un módulo ni se cobra | no hace falta |

## Qué se puede cambiar y qué no

| Se puede | Entrega |
|---|---|
| **Color principal:** botones, enlaces, lo elegido, el foco y la banda de cada pantalla | 1 |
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
| Los correos de la cuenta: códigos, baja, recuperación | los manda Plataforma y hablan de la cuenta, no de la organización |
| Los colores y la foto de WhatsApp | son de WhatsApp y de Meta |
| Una marca por empresa dentro de una organización | la 293 la fija por organización |

## Dónde se ve cada cosa

| Lugar | Colores y letra | Logo | Ícono |
|---|---|---|---|
| Aplicación de la organización, en la compu | entrega 1 | arriba del menú, 2 | menú contraído, 2 |
| Aplicación de la organización, en el celular | entrega 1 | en «Más», 2 | — |
| Pestaña del navegador | — | — | 2, con el nombre de la organización |
| Página pública y directorio | entrega 3 | hoy, desde Página pública; de la marca, 2 | pestaña del sitio, 3 |
| Correos de la organización: invitación, reglas de formularios, avisos | el botón y la línea de arriba, 3. Sin la letra: los programas de correo no la cargan | hoy, solo reglas y con la página publicada; siempre, 3 | — |
| PDF de un formulario | el color se elige en cada diseño (82) y se suma «El de la marca», 3 | igual que en los correos, 3 | — |
| Asistente, en la app | toma los colores solo, 1 | — | — |
| Ingreso, acceso personal y Plataforma | los de siempre | no | no |

**Quien está en dos organizaciones ve cambiar la marca al pasar de una a otra.** No queda ningún color de la anterior: al cambiar de organización se vuelve primero a los de siempre.

## Qué se construye

### El editor

En **Administración › Marca**, entre Configuración y Página pública. Tiene cuatro partes: Colores, Letra, Volver atrás y Vista previa. En la segunda entrega se suma Logo e ícono, arriba de todo.

- **Empezar de un ejemplo.** Cinco combinaciones listas: Petróleo (la de fábrica), Lima, Noche, Cielo y Terracota. Cargan los colores en la vista previa y se pueden seguir ajustando. Sirven a quien no tiene un manual de marca.
- **Cada color** se elige con la muestra o se escribe con su código. Uno propio trae ↺ para volverlo a «Automático» o al de fábrica. Un código mal escrito se marca en su campo.
- **Vista previa.** Muestra la aplicación en la compu y en el celular, los botones, un campo y lo elegido, con lo que se está eligiendo. «Nueva» y «La de ahora» permiten comparar. En el celular queda fija arriba mientras se elige. **Nadie más la ve hasta guardar.**
- **Guardar** aplica a todos. Quien está adentro la ve al recargar o a los pocos minutos, sin perder lo que estaba haciendo.
- **Dos personas a la vez.** Quien guarda segundo ve «Otra persona cambió esto mientras lo editabas», con lo suyo intacto.
- **Solo lectura.** Con «Ver la configuración» se ve la marca, sin botones para cambiarla.

### Que siempre se lea bien

La app nunca queda ilegible y nunca deja a la persona sin salida. En una frase: **lo que elegís se respeta donde se puede leer, y donde no, se usa el mismo tono más oscuro o más claro.** El detalle, los mínimos y las pruebas están en [Colores](spec-parte-colores.md).

> Amarillo `#FFD400`: los botones quedan amarillos, con letra oscura. Los enlaces van en `#7D6800`, el mismo tono más oscuro, porque amarillo sobre blanco no se lee. El editor lo dice al lado del color.

### Volver atrás

Tres caminos, todos sin riesgo:

1. **Antes de guardar,** «Descartar cambios».
2. **Recién guardado,** «Deshacer» en el aviso.
3. **Días después,** la lista «Volver atrás»: las últimas diez versiones, con fecha y quién la guardó, y al final **la de fábrica**. «Usar» la carga en la vista previa. Se aplica al guardar, y ese guardado queda como una versión más: volver atrás también se puede deshacer.

### Logo e ícono (segunda entrega)

- **Logo:** PNG, JPEG o WebP de hasta 1 MB y 4.000 píxeles de lado. **Ícono:** PNG cuadrado, de 64 a 1.024 píxeles.
- **El servidor vuelve a dibujar cada imagen** antes de guardarla. La achica a lo que se usa (el logo, a 800 × 400 como mucho; el ícono, a 256), le saca los datos escondidos, como dónde se sacó la foto, y descarta lo que no sea imagen. Un WebP queda como PNG, porque varios programas de correo no lo muestran.
- **Se ve en cada pantalla, así que pesa poco y el navegador la guarda.** Su dirección cambia con cada imagen: nunca queda una vieja.
- Se guardan al subirlos. Lo que esté sin guardar en los colores queda como estaba.
- **Un logo que se pierde en el menú** (oscuro sobre oscuro, o blanco sobre blanco) va sobre un fondo que lo despega, y el editor lo dice. El servidor mide la luz del logo al subirlo.
- **Un logo casi cuadrado** lleva el nombre de la organización al lado. Uno apaisado va solo. La medida es menos de dos veces más ancho que alto.
- **Quitar** pide confirmación. **Volver al anterior** recupera el último que se reemplazó o se quitó, y **Borrarlo** lo elimina del todo.
- **En Página pública** el logo se ve sin botones para cambiarlo, con «Cambiar en Marca». A quien no puede entrar a Marca le dice quién lo cambia.

### Página pública, correos y PDF (tercera entrega)

- La página pública usa los colores, la letra, el logo y el ícono de **su** dirección. Nunca los de quien la mira.
- Los correos de la organización llevan el logo entero, con su proporción, una línea arriba y el botón en el color principal, con su letra clara u oscura según la misma regla.
- Los PDF toman el logo de la marca. En el diseño de cada formulario se suma el color «El de la marca», que es el inicial de los diseños nuevos. Los que ya existen quedan como están.
- El logo de los correos de Plataforma (273) deja de ser una dirección escrita a mano y pasa a subirse igual.

### Colores por pieza (cuarta entrega)

La 294. La lista de «Más colores» crece a unas 45 piezas en grupos, cada una en «Automático» o «Propio». Va última porque la regla de colores resuelve sola la mayoría de las marcas: de las dos marcas reales de ArquitecturaBase, una necesitó 6 piezas propias para arreglar textos y líneas que acá ya salen bien. La otra usó unas 15, por gusto. Acá sí se revisa antes de guardar, como dice la 294: si la persona elige el texto **y** el fondo y no se leen, el campo lo marca y ofrece «Usar el más parecido que se lee».

## Quién puede

| Qué | Permiso |
|---|---|
| Ver la marca puesta | cualquier miembro de la organización, sin permiso: es lo que pinta la pantalla |
| Entrar a Marca y ver qué hay cargado | `settings.read` |
| Cambiar colores, letra, logo e ícono | `settings.manage` |
| Publicar la página y sus datos | `publicpage.manage`, como hoy |

**Quién pierde algo.** En la segunda entrega, quien tiene «Administrar la página pública» y no «Administrar la configuración» deja de poder cambiar el logo. Es a propósito: desde ahí el logo cambia también el menú de todos, los PDF y los correos. No se crea un permiso nuevo: la 293 toma la ME8 de ArquitecturaBase, que ya lo descartó.

## Pantallas ✓

**Sin aprobar.** Son siete pares del Estudio, con una lámina por tema en `docs/design/estudio/MO-Marca/capturas/` del front. [Guía de los tableros](../../../../ArquitecturaBaseMutitenantFront/docs/design/estudio/MO-Marca/README.md).

| Tablero | Qué muestra | Entrega |
| --- | --- | --- |
| `MO-Editor` · `M-MO-Editor` | Colores y letra: de fábrica, eligiendo, más colores, letra abierta, guardada, solo lectura, conflicto, código inválido, cargando, error y sin permiso | 1 |
| `MO-Contraste` · `M-MO-Contraste` | Amarillo, azul medio, acento que se pierde, menú claro y encabezados oscuros | 1 |
| `MO-Volver` · `M-MO-Volver` | Versiones, la de fábrica sin guardar, una anterior, deshacer y salir sin guardar | 1 |
| `MO-DosMarcas` · `M-MO-DosMarcas` | La misma pantalla con Aurora, Andina, la de fábrica y cuatro a la vez | 1 y 2 |
| `MO-Imagenes` · `M-MO-Imagenes` | Sin logo, subiendo, con logo, logo oscuro, logo cuadrado, archivo que no sirve, quitar y volver al anterior | 2 |
| `MO-Publico` · `M-MO-Publico` | Página pública, correo, PDF y el logo en Página pública | 3 |
| `MO-Canales` · `M-MO-Canales` | Las mismas preguntas en el Asistente, WhatsApp y un programa conectado, y sin permiso | 1 |

- **Mandan sobre el dibujo:** la tarjeta con botón y el ícono de IA son de Base de IA. Los recuadros con línea de puntos son para aprobar y no van.
- **Por dibujar,** antes de cada entrega: «Más» del celular con el logo (2), el logo subido en Configuración de Plataforma (3) y Colores por pieza (4).

## Contrato ✓

Todo bajo `[Access(Business)]` y la organización de la sesión. Ningún pedido lleva el identificador de la organización.

| Método y ruta | Permiso | Entra y sale | Entrega |
|---|---|---|---|
| `GET /api/organization/brand` | `settings.read` | `{ version, colors, font, adjustments, savedAtUtc, savedBy, revisions }` | 1 |
| `PUT /api/organization/brand` | `settings.manage` | `{ colors, font, version }` → `{ version, adjustments }` | 1 |
| `GET /api/me` | sesión | suma `organizationBrand`: `{ version, colors, font }`, o `null` con la de fábrica, en Personal y en Plataforma | 1 |
| `PUT /api/organization/brand/images/{kind}` | `settings.manage` | formulario con `file` y `version`. `kind` es `logo` o `icon` → `{ version, image }` | 2 |
| `DELETE /api/organization/brand/images/{kind}?version=` | `settings.manage` | quita la que está puesta y la deja como anterior. Si no hay ninguna puesta, borra la anterior → `{ version }` | 2 |
| `POST /api/organization/brand/images/{kind}/previous` | `settings.manage` | `{ version }` → `{ version, image }`. Cambia la actual por la anterior | 2 |
| `GET /api/organization/brand/images/{kind}/{key}` | cualquier miembro | la imagen, que el navegador puede guardar (`private`). `key` es la de la actual o la anterior | 2 |
| `GET /api/public-site/logo` y `GET /api/directory/{slug}/logo` | anónimo, solo publicada | las de hoy, sin cambios para quien las llama. El logo pasa a salir de la marca | 2 |
| `GET /api/public-site` | anónimo, solo publicada | suma `brand`: `{ colors, font, iconUrl }` | 3 |
| `GET /api/brand-logos/{publicKey}` | anónimo | el logo actual de una organización activa, para los correos | 3 |

- **`colors`** son seis claves: `primary`, `menu`, `menuAccent`, `topBar`, `header` y `alternateRow`. Cada una es `#RRGGBB` o `null`, que quiere decir «Automático». Las seis en `null` con `inter` es la de fábrica.
- **`adjustments`** dice qué se corrigió: `{ piece, reason, chosen, used }`. Lo calcula el servidor con la misma regla que la pantalla. Es lo que cuenta el Asistente y lo que recibe un programa por MCP.
- **`revisions`** trae hasta diez, la primera es la que está en uso. Volver a una es un `PUT` con sus valores: no hay otra ruta para escribir.
- **Errores:** `Branding.Brand.ColorInvalid` y `Branding.Brand.FontUnknown` (400, en su campo), `Branding.Image.Invalid` y `Branding.Image.PreviousMissing` (400), y el 409 de siempre. En la segunda entrega, `PublicSite.PublicPage.LogoMoved` (400) para una pestaña vieja que mande el logo desde Página pública: «El logo ahora se cambia en Marca. Recargá la página».
- **Versión:** la primera vez es 0. Dos primeros guardados a la vez dan 409, como en Página pública. Ningún `PUT` necesita clave de repetición: el segundo con la misma versión no pisa nada.
- **Cuotas:** las generales. Las imágenes pasan por la cola de subidas que ya existe. El logo anónimo cuenta por IP.
- **Un color que no se lee nunca es un error.** Un sistema por MCP lo manda, se guarda y recibe el aviso.

## Datos ✓

| Tabla o columna | Qué guarda | Entrega |
|---|---|---|
| `tenant.OrganizationBrands` | una fila por organización: seis colores que pueden ser nulos, de siete caracteres, la letra y la versión | 1 |
| `tenant.OrganizationBrandRevisions` | hasta diez por organización: número, los mismos valores y quién la guardó (`CreatedBy`) | 1 |
| `OrganizationBrands`: `LogoFileId`, `PreviousLogoFileId`, `IconFileId`, `PreviousIconFileId`, medidas y luz del logo | vínculos a `StoredFiles`, con el uso `brand:image` | 2 |
| `platform.Tenants.PublicBrandKey` | un identificador al azar para pedir el logo desde un correo, sin mostrar el de la organización | 3 |

- **Privadas de la organización:** `ITenantOwned`, RLS y la clave compuesta con `TenantId`. La fila nace al guardar por primera vez. **Sin fila, todo se ve como hoy.**
- **Un color por columna y no un JSON,** para que la auditoría diga «Color principal: #00695E → #1D5FBF» sin código aparte. Las piezas de la cuarta entrega van en su propia tabla.
- **La página pública lee sin sesión.** El servidor resuelve primero la dirección (publicada, activa y sin bloquear) y recién entonces entra a esa organización, como `TenantSettingsLoader`. La tabla nunca se abre a lectores anónimos ([ADR 0031](../../decisions/README.md)).
- **Caché:** `t:<organización>:brand`, cinco minutos, con su etiqueta. `/api/me` suma esa sola lectura.
- **Ubicación (H01): central,** como `TenantSettings` y `PublicPages`, porque la usan el sitio público, el directorio y los correos. Cada tabla nueva suma su fila al [inventario](../almacenamiento/10-almacenamiento-hibrido/inventario.md).
- **Los archivos de la marca quedan en su misma base.** Hoy el inventario pone todos los archivos en la base de cada organización, así que el vínculo sería un cruce nuevo y `StorageLocationTests` lo rechaza. En la segunda entrega `StoredFiles` y `StoredFileLinks` pasan de `operativa` a `quien confirma`: existen en las dos y cada fila queda donde se guarda su dueño. De qué lado es lo dice el uso.
- **Datos personales:** ninguno nuevo. Quién guardó va en `CreatedBy`, como en toda tabla auditada. Si esa cuenta se da de baja, se ve «Cuenta borrada». Un logo puede llevar la cara o el nombre de una persona: por eso se puede borrar del todo.
- **Volumen:** una fila y hasta diez versiones por organización, y como mucho cuatro imágenes de 1 MB. No crece con el uso. Sin trabajos periódicos nuevos.

### Dos versiones conviviendo

| Qué pasa | Cómo se resuelve |
|---|---|
| Un front viejo recibe `organizationBrand` | lo ignora y se ve como hoy |
| Un front nuevo habla con un back viejo | no llega el campo: marca de fábrica. Marca muestra «No pudimos cargar la marca» |
| El logo pasa de la página pública a la marca (2) | se lee primero el de la marca y, si falta, el de siempre. Un trabajo que corre una sola vez copia los que ya están. La columna vieja se borra un despliegue después |
| Se agrega una letra | el back la acepta un despliegue después de que el front la trae. Una letra desconocida se ve en Inter |
| `EmailLogoUrl` (3) | se lee hasta que se suba un logo. Se borra un despliegue después |

**KAN-453:** la segunda entrega resuelve la parte del logo. Los adjuntos del Asistente quedan en ese ticket.

## Pasos ✓

El detalle, con archivos, dependencias y pruebas, está en el [plan](plan.md).

| Entrega | Qué queda andando | Espera |
|---|---|---|
| **1 · Colores y letra** | el editor, la vista previa, volver atrás y las consultas y cambios por chat | tableros aprobados y Carpetas en `main`. Lo del chat, la Base de IA |
| **2 · Logo e ícono** | subirlos y verlos en el menú, «Más» y la pestaña | la 1 |
| **3 · Hacia afuera** | página pública, correos, PDF y logo de Plataforma | la 2 |
| **4 · Colores por pieza** | la 294 completa | la 1. Conviene después de usar la 1 con marcas reales |

## Aceptación de contrato

### MO-01 · Nadie queda con una pantalla ilegible

**Cambio.** Agregado

**Prueba.** Guardar `#FFD400` como color principal, y después blanco, negro y gris medio en el principal y el menú.

**Resultado exigido.** Todo texto queda en 4,5:1 o más sobre su fondo, y los bordes y lo elegido, en 3:1. El guardado nunca se rechaza por el color y `adjustments` dice qué se corrigió.

### MO-02 · Dos organizaciones no se mezclan

**Cambio.** Agregado

**Prueba.** Con Acme en azul y Beta en rojo, pasar de una a otra con la caché caliente, abrir el sitio de Beta desde una sesión de Acme y pedir una imagen de Beta con una sesión de Acme.

**Resultado exigido.** Cada una se ve con lo suyo y no queda ningún color de la otra. La imagen ajena responde 404, igual que una inventada.

### MO-03 · Volver atrás

**Cambio.** Agregado

**Prueba.** Guardar tres marcas, usar la primera, guardar y volver a la de fábrica.

**Resultado exigido.** Cada paso queda como una versión. La de fábrica se ve exactamente igual que antes de tener marca. Nunca hay más de diez.

### MO-04 · Dos personas a la vez

**Cambio.** Agregado

**Prueba.** Dos sesiones abren Marca y guardan colores distintos. Repetir con el primer guardado de la organización y con una subida de logo en el medio.

**Resultado exigido.** El segundo recibe 409 y conserva lo suyo en pantalla. Nada se pisa.

### MO-05 · Sin el permiso

**Cambio.** Agregado

**Prueba.** Con Marca abierta, quitarle a la persona «Administrar la configuración» y guardar. Repetir por el Asistente, por WhatsApp y por MCP.

**Resultado exigido.** 403 en la pantalla, que queda en solo lectura. En los demás canales no se guarda y se dice por qué. La persona sigue viendo la marca puesta.

### MO-06 · El logo viejo no se pierde

**Cambio.** Modificado

**Prueba.** Con un logo cargado antes en Página pública, actualizar, mirar el menú, la página y el PDF, y mandar el logo desde una pestaña vieja.

**Resultado exigido.** El logo sigue en todos lados sin que nadie haga nada. La pestaña vieja recibe el mensaje y no guarda nada.

## Acciones del asistente ✓

La matriz por operación, los canales y las diez preguntas están en [Canales](spec-parte-canales.md). En resumen: dos consultas (`org_brand@1` y `org_brand_preview@1`), dos cambios con botón (`brand.edit@1` y `brand.restore@1`) y, en la segunda entrega, uno con pantalla (`brand.image.remove@1`). Subir una imagen queda solo en la aplicación.

## Qué verificar al arrancar ✓

| Marca | Qué hay que confirmar | Qué asume esta spec |
| --- | --- | --- |
| ⚙ Carpetas | cómo quedaron `Sidebar.tsx`, `PrivateLayoutFrame.tsx`, `Breadcrumbs.tsx` y `MorePage.tsx` | el menú de Administración sigue siendo una lista en `navigation/business.ts` |
| ⚙ Base de IA | los nombres finales de `Exposure`, `ConfirmIn` y `NeedsScreen`, y si la tarjeta admite una vista previa del área | [lo que hoy dice su contrato](../inteligencia-artificial/etapas/ia-base-comun/spec-parte-declaracion.md) |
| ⚙ Colores | que nadie sumó un uso de `--marca` como fondo con letra blanca | hoy son 28, en 48 archivos, y siguen andando porque `--marca` conserva su contraste con el blanco |
| ⚙ Letras | el peso real de cada paquete y su ancho contra Inter | Public Sans mide 2,4 % menos. Las otras cinco no se midieron: no están en el proyecto |
| ⚙ Auditoría | que `Field.*` de los seis colores salga en la pantalla de Auditoría | el diff por propiedad de `AuditTrailInterceptor` |

## Decisiones tomadas

Técnicas, sin preguntar:

- **La regla vive en los dos repos** y se compara con el mismo archivo de casos. En el front, para que la vista previa sea instantánea. En el back, para avisar por chat y MCP, y para los correos.
- **`--marca` no pasa a ser el color elegido.** Es el tono que se lee. El elegido va en `--marca-boton`, que solo usan los botones principales. Así no hay que tocar los 48 archivos que hoy usan `--marca`.
- **La marca viaja en `/api/me`,** que ya se pide al entrar y al cambiar de organización. Una ruta aparte sumaría un pedido y un parpadeo.
- **Las imágenes se piden con sesión.** La única dirección sin sesión es la del logo para los correos, con una clave al azar que se puede cambiar.
- **Plataforma no ve ni toca** la marca de una organización en estas entregas. Ante un logo ofensivo ya puede despublicar la página o suspenderla.

## Fuera de esta etapa

Dominio propio, instalar la app con ícono propio, modo oscuro, marca por empresa, «Vas a volver a Delta» en el ingreso, que Plataforma vuelva una marca a la de fábrica con motivo y elegir los colores desde el logo.

## Cómo se cierra ✓

- **«Código listo»** y **«Verificada»** por cada entrega, con la [forma de siempre](../../guides/conducir-una-etapa.md). La entrega 1 no se da por terminada sin sus canales.
- **Galería:** los tableros de la entrega contra la app, a 1440 y 390, y la pasada visual de cierre con ocho marcas en lugar de cuatro.
- **Contraste medido en la app real,** con la misma prueba del diseño: quince pantallas, dos anchos y diez marcas difíciles, cero textos nuevos por debajo del mínimo.
- **Recorrido:** elegir, guardar, cambiar de organización, volver atrás, quitar el permiso y repetir desde otra pestaña y el celular. Intentar romperla: doble toque, un código inválido, un logo de 5 MB, un SVG con otro nombre.
- **Las diez preguntas** en los canales habilitados, y otra vez sin el permiso.
- **Documentos:** ficha `docs/features/marca.md`, manual en `docs/manual/organizacion/`, [Tema](../../../../ArquitecturaBaseMutitenantFront/docs/architecture/tema.md) y la excepción del logo en [archivos](../../rules/archivos.md).

## Requisitos previos

Tableros aprobados por Ezequiel, K1 y Carpetas en `main`, y el aviso del coordinador. El back de la primera entrega puede empezar sin los tableros. **No espera la etapa 10, ni Módulos, ni ningún proveedor.**
