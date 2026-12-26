# Marca · Que siempre se lea bien

**Estado:** pendiente · parte de la [spec](spec.md). La regla, qué pinta cada color y cómo se probó.

## La regla en una frase

**Lo que la persona elige se respeta donde se puede leer. Donde no, la app usa el mismo tono, más oscuro o más claro, lo justo para que se lea, y se lo dice.**

Nunca rechaza un color y nunca deja una pantalla ilegible. Los mínimos son los de accesibilidad (WCAG AA): **4,5:1** para un texto sobre su fondo y **3:1** para lo que se distingue sin texto, como el borde de un botón, el foco o lo elegido.

## Qué hace con cada color

| Si elige… | La app hace | Y avisa |
|---|---|---|
| **Un principal oscuro** (`#A4452C`) | lo usa tal cual, con letra blanca | nada |
| **Un principal medio** (`#2F80ED`: con letra blanca da entre 3 y 4,5) | oscurece apenas el botón, hasta que la letra blanca se lee | «Los botones van en `#2B74D8`, apenas más oscuro, para que se lea la letra blanca.» |
| **Un principal claro** (`#FFD400`: con letra blanca no llega a 3) | deja el botón en ese color, con letra oscura y un borde fino. En enlaces, lo elegido y el foco usa el tono más oscuro. La banda de la pantalla sale del menú, si es oscuro, con el dibujo en el color elegido: del amarillo saldría parda | «Los botones quedan `#FFD400` como lo elegiste, con letra oscura. En los enlaces y en lo elegido va `#7D6800`, el mismo tono más oscuro: el tuyo no se lee sobre blanco.» |
| **Cualquier menú** | elige letra clara u oscura, y de ahí saca el texto suave, las líneas y los realces. Un gris medio, donde no se lee ninguna, se corre lo justo | solo si se corrió |
| **Un acento que se pierde en el menú** | lo aclara o lo oscurece hacia la letra del menú | «El acento va en `#909BC5`, el mismo tono más claro, para que se vea sobre el menú.» |
| **Una barra de arriba de color** | lo mismo que el menú. Cubre también las cabeceras del menú y del panel | solo si se corrió |
| **Encabezados o filas oscuros** | los aclara: llevan los textos de siempre, y las filas también los estados | «Los encabezados llevan letra oscura: van en `#DBC3C6`, el mismo tono más claro.» |

Un corrimiento que no se nota (hasta 10 de 255 en cada canal) no se avisa.

**En «Automático»** el acento sale del principal y del menú. La barra de arriba, los encabezados y las filas quedan como hoy: es lo que ya se aprobó en las cuatro marcas del rediseño.

**Sin ningún color propio no se calcula nada:** la app usa su hoja de estilos como hoy, sin un solo valor distinto.

## Qué pinta cada color

Los nombres son los de [Tema](../../../../ArquitecturaBaseMutitenantFront/docs/architecture/tema.md). Los que dicen «nuevo» los suma la primera entrega, con el valor de hoy por defecto.

| Clave | Token principal | Tokens que salen de ahí |
|---|---|---|
| `primary` | `--marca-boton` (nuevo) | `--marca-boton-h`, `--marca-boton-tx`, `--marca-boton-borde` (nuevos) · `--marca`, `--marca-tx`, `--marca-h`, `--marca-t`, `--foco`, `--fila-hover`, `--lado-hover`, `--casilla-incluida`, `--sugerencia-tx` · `--portada`, `--detalle`, `--portada-fin` (nuevo) |
| `menu` | `--lateral` | `--lateral-titulo`, `-texto`, `-tenue`, `-borde`, `-hover`, `-activo`, `-separador`, `-seleccion` |
| `menuAccent` | `--lateral-acento` | — |
| `topBar` | `--cabecera-fondo` | `--cabecera-titulo` (nuevo), `-texto`, `-tenue`, `-borde`, `-hover`, `-acento` |
| `header` | `--cab` | `--borde-cab`, `--cab-acento` (nuevo: la columna que ordena) |
| `alternateRow` | `--fila-alterna` | — |

**La decisión que ahorra trabajo:** `--marca` sigue siendo un color que se lee sobre blanco y que aguanta letra blanca. Hoy lo usan 48 archivos, 28 veces con letra blanca encima. Si pasara a ser el color elegido, habría que revisarlos uno por uno y cada pantalla nueva podría romperse. El color elegido va solo en `--marca-boton`, que usan el botón principal y unos pocos lugares más, como el «+» del celular.

**No cambian nunca:** `--ok`, `--alerta`, `--peligro` y sus variantes, los puntos de estado, `--t1` a `--t3`, el blanco de las superficies y las muestras del PDF. `theme-tokens.test.ts` ya frena que una marca los toque. En la cuarta entrega, los avisos con color propio (294) conservan su ícono y su palabra, que son los que dicen el tipo (210), y tienen que distinguirse entre sí.

## La cuenta

Está escrita y probada en `escenas.js` de los tableros, entre `<regla>` y `</regla>`. Son sumas y mezclas con enteros de 0 a 255 y pasos de 1 %, sin librerías, para que C# y TypeScript den exactamente lo mismo.

- **`legible(color, fondos, mínimo)`** mezcla el color hacia negro o blanco de a 1 % hasta que cumple con todos los fondos a la vez. Conserva el tono.
- **`superficie(color, acento)`** arma el menú y la barra. Corrige el acento hacia **la letra de esa superficie,** y no hacia el negro o el blanco: en un tono medio esos no llegan.
- **`derivar(marca)`** devuelve los tokens y los avisos.

[casos-de-color.json](casos-de-color.json) tiene veinte marcas con cada token y cada aviso. Los dos repos corren el mismo archivo: si uno cambia la cuenta y el otro no, falla una prueba. Al programar pasa a `docs/contracts/brand-palette.json`.

## Cómo se probó

Antes de escribir esto, sin tocar el código del producto:

| Prueba | Resultado |
|---|---|
| **La app real,** compilada con datos ficticios y pintada con diez marcas difíciles: amarillo, lima, naranja, blanco, negro, gris medio, menú amarillo, menú y barra de color, rojo con encabezados oscuros. Quince pantallas, a 1440 y 390 | 13.500 textos medidos, **ninguno nuevo por debajo del mínimo** |
| **Marcas al azar,** con los 21 pares que la regla promete | 20.000 marcas, **ninguna falla** |

Las dos encontraron errores que después se corrigieron, y por eso quedan como pruebas del producto:

- la app real mostró los botones translúcidos de la banda, que perdían contraste (de ahí `--portada-fin`), y el logo sobre una barra de color;
- el azar mostró que el acento se corregía hacia el lado equivocado en menús de tono medio, en 1 de cada 8 marcas.

**Qué no midió:** lo deshabilitado, que las normas exceptúan, los íconos sin texto, las imágenes y las pantallas que no se abrieron. La pasada visual de cierre recorre todas.

## Accesibilidad del editor

- Cada color se puede escribir con su código, sin usar el selector. Las muestras, los ejemplos y la lista de letras andan con teclado.
- El aviso se anuncia al lector de pantalla al terminar de elegir, no en cada paso del selector.
- La vista previa se lee como una sola imagen con nombre, y no como otra aplicación.
- Ningún estado se dice solo con color: «En uso», «Automático» y los avisos llevan su palabra.
- En el celular, los campos miden 48 y todo lo que se toca, 44.

## La letra

- Se baja **solo la elegida,** desde el mismo servidor. Inter ya viene. Mientras baja se ve Inter y después cambia, sin saltos.
- **Cada letra entra con su ajuste de tamaño** (`size-adjust`) para que ocupe lo mismo que Inter. Así cambiarla no corta ningún texto. Medido: Public Sans ocupa 2,4 % menos. Las otras cinco se miden al sumarlas, y Poppins es la más ancha.
- Un número tiene que alinearse en una tabla: la que no traiga cifras del mismo ancho no entra.
- Todas tienen licencia abierta (OFL) y se guardan con ella.
