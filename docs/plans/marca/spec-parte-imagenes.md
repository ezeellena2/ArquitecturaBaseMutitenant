# Marca · Logo, ícono y lo que sale hacia afuera

**Estado:** en curso · falta el pase del logo viejo y el de Plataforma · parte de la [spec](spec.md). Entregas 2 y 3.

## Qué se sube y cómo queda

| | Logo | Ícono |
|---|---|---|
| Qué sirve | PNG, JPEG o WebP | PNG cuadrado, desde 64 píxeles |
| Tope | 1 MB y 4.000 píxeles de lado | el mismo |
| Cómo se guarda | hasta 800 × 400 y 512 KB, en PNG o en JPEG si entró así | 256 × 256, en PNG |

- **Se guardan apenas se suben, y la pantalla lo dice ahí mismo:** «Se guardan apenas los subís y los ven todos». Después, «Guardamos el logo», con «Deshacer». Los colores sin guardar quedan como estaban.
- **El servidor vuelve a dibujar cada imagen.** La achica a lo que se usa, le saca los datos escondidos, como dónde se sacó la foto, y descarta lo que no sea imagen. Mira las medidas en el encabezado, antes de abrirla. Un WebP queda como PNG, porque varios programas de correo no lo muestran. El nombre original no se guarda.
- **Quitar** pide confirmación y se puede recuperar: la que se saca queda como anterior. **Volver al anterior** las cambia de lugar. **Borrar el anterior** es para siempre, y lo dice antes.
- **Se sabe quién y cuándo,** en Marca y en Auditoría: «Subió el logo», «Quitó el ícono».

## Dónde y cómo se ve

| Lugar | Cómo | Entrega |
|---|---|---|
| Arriba del menú y, en el celular, en «Más» | hasta 27 píxeles de alto y 150 de ancho | 2 |
| Menú contraído y pestaña del navegador | el ícono, y en la pestaña el nombre de la organización | 2 |
| Página pública y directorio | en el lugar de hoy | 2 |
| Correos de las reglas y PDF | con su proporción. En el correo, hasta 40 de alto y 200 de ancho: hoy va en 24 × 24 y uno apaisado sale aplastado | 2 si la página está publicada, como hoy; 3 siempre |
| Pestaña de la página pública | el ícono | 3 |

- **Un logo que se pierde** (oscuro sobre oscuro, o blanco sobre blanco) va sobre un fondo que lo despega, **en todos esos lugares**: blanco en un menú oscuro, y el color del menú o la tinta oscura donde el fondo es claro. El servidor mide la luz del logo al subirlo, y el editor lo cuenta.
- **Uno casi cuadrado** lleva el nombre de la organización al lado. Uno apaisado va solo. La medida es menos de dos veces más ancho que alto.
- **Si la imagen no carga, se ve el nombre.** También en el correo.

## Qué sale hacia afuera

- **La página pública** usa los colores, la letra, el logo y el ícono de **su** dirección. Nunca los de quien la mira.
- **El correo que manda la regla de un formulario** lleva el logo y una línea arriba en el color principal. El logo va **adentro del correo**, como el PDF adjunto. Así no hace falta una dirección abierta a cualquiera. Se busca al mandar y reemplaza al nombre, que es lo que viaja en la cola: una versión que no lo conoce manda el nombre, y uno que se quitó o se bloqueó mientras esperaba no sale. El remitente sigue siendo el de la aplicación (282).
- **La invitación, los avisos y los correos de la cuenta no cambian:** llevan el encabezado de la aplicación (282). Con el alta de empresas abierta, una invitación con la cara de un banco sería un engaño creíble, y saldría del mismo remitente que manda los códigos de ingreso de todos.
- **Los PDF** toman el logo de la marca. En el diseño de cada formulario se suma el color «El de la marca». Los diseños nuevos siguen arrancando con el del sistema (82), y un PDF ya armado no cambia.
- **El logo de los correos de Plataforma** (273) deja de ser una dirección escrita a mano: se sube, y va adentro del correo.

**El bloqueo de Plataforma lo frena todo.** Hoy, bloquear la página corta también los correos y los PDF, porque dependen de que esté publicada. Al dejar de depender, eso se conserva: con la página bloqueada o la organización suspendida, queda solo el nombre. Y se puede bloquear aunque la organización todavía no haya creado su página.

## El logo que ya está cargado

Hoy vive como bytes en `PublicPages`. Pasa a la marca en cuatro despliegues, uno por paso ([convivencia](../../guides/migracion.md#convivencia-de-versiones)):

1. **Marca escribe en los dos lugares.** Lo que se sube, se quita o se recupera en Marca queda también donde vive el viejo, en el mismo guardado. Así la versión anterior y una vuelta atrás muestran lo mismo, y quitar o borrar nunca hace reaparecer nada. Mientras la organización no toque el logo, se usa el viejo, también en el menú y en Marca; la primera vez que alguien lo toca, el viejo entra antes como anterior. Página pública deja de ofrecerlo.
2. **La versión siguiente pasa los que quedan,** cuando ya ninguna copia acepta un logo por Página pública. Al arrancar deja una señal y sale un mensaje por organización que tenga uno sin pasar: sin reloj, y si se repite no hace nada. Entran por la misma puerta que una subida, y el viejo no se toca. El de una página publicada queda puesto. El de un borrador o una bloqueada queda como anterior, para que lo decida quien puede cambiar la marca. El que no sirve se anota y no frena a los demás. Si durante el despliegue una copia vieja aceptó otro logo, no coincide con el de Marca: queda como anterior, y no se pierde.
3. **El código deja de leer y de escribir la columna,** con cero pendientes, y se retira el pase.
4. **Se borra la columna.**

`EmailLogoUrl` sigue lo mismo, sin el trabajo: vale hasta que se sube un logo, después se deja de leer y después se borra.

## Rutas

| Método y ruta | Quién | Entra y sale | Entrega |
|---|---|---|---|
| `PUT /api/organization/brand/images/{kind}` | `settings.manage` | formulario con `file` y `version` → `{ version, current, previous }`. `kind` es `logo` o `icon` | 2 |
| `POST …/images/{kind}/previous` | `settings.manage` | `{ version }` → lo mismo. Vuelve a la anterior | 2 |
| `DELETE …/images/{kind}?version=` | `settings.manage` | 204. Quita la puesta, que queda como anterior | 2 |
| `DELETE …/images/{kind}/previous?version=` | `settings.manage` | 204. Borra la anterior para siempre | 2 |
| `GET …/images/{kind}/{key}` | cualquier miembro. La anterior, con `settings.read` | la imagen | 2 |
| `GET /api/public-site/logo` y `GET /api/directory/{slug}/logo` | sin sesión, solo publicada | las de hoy. El logo pasa a salir de la marca | 2 |
| `GET /api/public-site` y `GET /api/public-site/icon` | sin sesión, solo publicada | la primera suma `brand`: `{ colors, font, iconUrl, logoTone }` | 3 |
| `PUT`, `DELETE` y `GET /api/platform/settings/email-logo` | `platform.settings.manage` y segundo factor. Verlo, `platform.settings.read` | el logo de los correos de Plataforma | 3 |

`GET /brand` y `/api/me` suman `logo` e `icon`: `{ key, width, height, tone }`. En `/brand`, además, la versión de cada una y la anterior. Un logo viejo va sin medidas.

- **Cada imagen tiene su versión,** aparte de la de los colores: subir un logo no choca con quien está eligiendo colores. Dos subidas a la vez dan 409. Con la versión alcanza para un doble toque: ninguna de estas rutas crea ni manda algo dos veces, y no pide clave de repetición.
- **El navegador vuelve a preguntar en cada carga y recibe 304 si no cambió** (`private, no-cache` y ETag). Es una excepción escrita al `no-store` de [archivos](../../rules/archivos.md): se ve en cada pantalla.
- **La app la pide con la sesión y la pinta como `data:`.** Un `<img>` directo da 401, y la política de seguridad de producción no deja pintar `blob:`. En desarrollo no se nota.
- **Afuera,** `?v=` y el ETag salen del identificador de la imagen. Hoy salen de la versión de la página: con un logo nuevo, el navegador seguiría mostrando el viejo.
- **Cuotas:** las generales, por persona y organización, y por IP sin sesión. Subir tiene además su lugar en la cola de su copia, porque abrir una imagen ocupa memoria.
- **El mismo 404** para una imagen inventada, de otra organización, quitada, suspendida o bloqueada.
- **Errores:** `Branding.Image.Invalid` y `Branding.Image.PreviousMissing` (400), que dicen la causa; dos 429 con la cola llena; y `PublicSite.PublicPage.LogoMoved` (400) para una pestaña vieja: «El logo ahora se cambia en Marca. Recargá la página».

## Datos

| Tabla o columna | Qué guarda | Entrega |
|---|---|---|
| `tenant.OrganizationBrandImages` | hasta dos filas por organización, el logo y el ícono, cada una con la puesta y la anterior. El vínculo a `StoredFiles` (uso `brand:image`), las medidas, y la luz. Quién y cuándo lo dice Auditoría | 2 |
| `public_site.PublicPages`: `LogoImageId` | el identificador del logo vigente, que es un dato público. Lo escribe el mismo guardado de la marca. De ahí salen el directorio, `logoUrl` y `?v=`, sin abrir la marca a lectores sin sesión. Si la página se crea después, los copia al nacer | 2 y 3 |
| `PlatformSettings.EmailLogoFileId` | el vínculo a `PlatformStoredFiles` | 3 |

- **Una tabla nueva y no columnas en la marca:** entra en una sola migración, cada imagen tiene su versión y Auditoría puede decir cuál cambió.
- **Los archivos quedan en la misma base que la marca** (H01). Hoy el inventario pone todos los archivos en la base de cada organización, y el vínculo sería un cruce que `StorageLocationTests` rechaza. `StoredFiles` y `StoredFileLinks` pasan de `operativa` a `quien confirma`: existen en las dos y cada fila queda donde se guarda su dueño. De qué lado es lo dice el uso. No se unen en una misma consulta con la marca.
- **Quién baja un archivo lo decide el uso.** Con sesión, cualquier miembro, y la anterior quien puede ver Marca. Sin sesión, solo la vigente de una página publicada, activa y sin bloquear.
- **Datos personales:** un logo puede llevar la cara o el nombre de alguien. Por eso se puede borrar del todo, y el viejo no reaparece.
