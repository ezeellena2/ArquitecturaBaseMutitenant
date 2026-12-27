# Marca · Que siempre se lea bien

**Estado:** pendiente · parte de la [spec](spec.md). La regla, qué pinta cada color y cómo se probó.

## La regla en una frase

**Lo que la persona elige se respeta donde se puede leer. Donde no, la app usa el mismo tono, más oscuro o más claro, lo justo para que se lea, y se lo dice.**

Nunca rechaza un color y nunca deja una pantalla ilegible. Los mínimos son los de accesibilidad (WCAG AA): **4,5:1** para un texto sobre su fondo y **3:1** para lo que se distingue sin texto, como el borde de un botón, el foco o lo marcado.

## Qué hace con cada color

| Si elige… | La app hace | Y avisa |
|---|---|---|
| **Un principal oscuro** (`#A4452C`) | lo usa tal cual, con letra blanca | nada |
| **Un principal casi tan oscuro como los textos** (`#1B3A7A`, el negro) | lo usa tal cual y subraya los enlaces: por el color solo no se notarían | «Tu color se parece al de los textos: los enlaces van subrayados, para que se noten.» |
| **Un principal medio** (`#2F80ED`: con letra blanca da entre 3 y 4,5) | oscurece apenas el botón, hasta que la letra blanca se lee | «Los botones van en `#2B74D8`, apenas más oscuro, para que se lea la letra blanca.» |
| **Un principal claro** (`#FFD400`: con letra blanca no llega a 3) | deja el botón en ese color, con letra oscura y un borde fino. En enlaces, lo marcado y el foco usa el tono más oscuro. La franja de la pantalla sale del menú, si es oscuro, con el dibujo en el color elegido: del amarillo saldría parda | «Los botones quedan `#FFD400`, con letra oscura. Los enlaces y lo marcado van en `#7D6800`, el mismo tono más oscuro: el tuyo no se lee sobre blanco. ¿No te convence? Poné un principal oscuro y este color en el acento del menú.» |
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
| `primary` | `--marca-boton` (nuevo) | `--marca-boton-h`, `--marca-boton-tx`, `--marca-boton-borde` (nuevos; el borde, solo si hace falta) · `--marca`, `--marca-tx`, `--marca-h`, `--marca-t`, `--foco`, `--foco-halo`, `--fila-hover`, `--lado-hover`, `--casilla-incluida`, `--sugerencia-tx` · `--portada`, `--detalle`, `--portada-fin` (nuevo) |
| `menu` | `--lateral` | `--lateral-titulo`, `-texto`, `-tenue`, `-borde`, `-hover`, `-activo`, `-separador`, `-seleccion` |
| `menuAccent` | `--lateral-acento` | — |
| `topBar` | `--cabecera-fondo` | `--cabecera-titulo` (nuevo), `-texto`, `-tenue`, `-borde`, `-hover`, `-acento` |
| `header` | `--cab` | `--borde-cab`, `--cab-acento` (nuevo: la columna que ordena y cualquier texto en el color de la marca que vaya sobre un encabezado) |
| `alternateRow` | `--fila-alterna` | — |

**La decisión que ahorra trabajo:** `--marca` sigue siendo un color que se lee sobre blanco y que aguanta letra blanca. Hoy lo usan 48 archivos, casi 30 veces como fondo. Si pasara a ser el color elegido, habría que revisarlos uno por uno y cada pantalla nueva podría romperse. El color elegido va solo en `--marca-boton`, que usan el botón principal y unos pocos lugares más, como el «+» del celular.

**No cambian nunca:** `--ok`, `--alerta`, `--peligro` y sus variantes, los puntos de estado, `--t1` a `--t3`, el blanco de las superficies y las muestras del PDF. `theme-tokens.test.ts` lo mira solo en las cuatro muestras: `palette.test.ts` lo controla para cualquier marca, con la lista cerrada de lo que la regla puede devolver. En la cuarta entrega, los avisos con color propio (294) conservan su ícono y su palabra, que son los que dicen el tipo (210), y tienen que distinguirse entre sí.

## La barra de arriba de color

Hoy la única barra de color es la de la muestra Del Sud, con quince reglas propias en `src/index.css`. **No se pueden pasar todas:** cuatro son del panel del menú y dejarían textos blancos sobre blanco con otra marca, tres son del ingreso, y otras fuerzan el logo a blanco. Se pasan cinco, con dos cambios, y se suma una para el logo. Son las que se probaron:

```css
[data-cabecera] :is(.app-topbar, .portal-header, .menu-cabecera) {
  background-color: var(--cabecera-fondo);
  border-color: var(--cabecera-borde);
  --t1: var(--cabecera-titulo); /* antes, el blanco */
  --t2: var(--cabecera-texto);
  --t3: var(--cabecera-tenue);
  --marca-tx: var(--cabecera-acento);
  --lado-hover: var(--cabecera-hover);
  --lado-borde: var(--cabecera-borde);
  --foco: var(--cabecera-acento);
}
[data-cabecera] .menu-cabecera { color: var(--t1); margin-right: -1px; border-right: 1px solid var(--cabecera-borde); }
[data-cabecera] .app-topbar button[aria-haspopup="menu"] { --superficie: var(--cabecera-hover); --borde: var(--cabecera-borde); }
[data-cabecera] .app-topbar [data-slot="avatar"] { background-color: var(--cabecera-acento); color: var(--cabecera-fondo); } /* antes, --marca-h */
[data-cabecera] .app-topbar button[aria-haspopup="dialog"] { --marca: var(--cabecera-acento); --superficie: var(--cabecera-fondo); } /* antes, --marca-h */
[data-cabecera] .menu-cabecera .portal-logo { color: var(--cabecera-acento); } /* nueva */
```

Las otras diez quedan en `[data-brand="del-sud"]`. La vista previa del editor no hereda nada de esto: si no, con una barra azul puesta, «la de fábrica» se ve con barra azul.

## La cuenta

Está escrita y probada en `escenas.js` de los tableros, entre `<regla>` y `</regla>`. Son sumas y mezclas con enteros de 0 a 255 y pasos de 1 %, sin librerías, para que C# y TypeScript den exactamente lo mismo. Al redondear, la mitad va hacia arriba: `Math.round` en TypeScript y `AwayFromZero` en C#. Con el redondeo por defecto de C# fallan nueve de los veinte casos.

- **`legible(color, fondos, mínimo)`** mezcla el color hacia negro o blanco de a 1 % hasta que cumple con todos los fondos a la vez. Conserva el tono.
- **`superficie(color, acento)`** arma el menú y la barra. Corrige el acento hacia **la letra de esa superficie,** y no hacia el negro o el blanco: en un tono medio esos no llegan.
- **`derivar(marca)`** devuelve los tokens y los avisos. Siempre colores en `#RRGGBB`.

[brand-palette.json](../../contracts/brand-palette.json) es lo que comparten los dos repos. Trae veinte marcas con cada token y cada aviso, los 22 pares de contraste que la regla promete y la lista cerrada de tokens que puede devolver. Si uno cambia la cuenta y el otro no, falla una prueba.

## Cómo se probó

Antes de escribir esto, sin tocar el código del producto. Las dos pruebas quedaron guardadas [con los tableros](../../../../ArquitecturaBaseMutitenantFront/docs/design/estudio/MO-Marca/README.md#la-regla-de-colores):

| Prueba | Resultado |
|---|---|
| **La app real,** compilada con datos ficticios y pintada con diez marcas difíciles: amarillo, lima, naranja, blanco, negro, gris medio, menú amarillo, menú y barra de color, rojo con encabezados oscuros. Quince pantallas, a 1440 y 390 | 13.500 textos medidos, **ninguno nuevo por debajo del mínimo** |
| **Marcas al azar,** con los 22 pares | 20.000 marcas, **ninguna falla** |
| **La regla de C# contra la de los tableros** (con la primera mitad programada) | 65.832 marcas, **ninguna diferencia** |
| **Los diálogos, los paneles y los menús abiertos** de las galerías, con cinco marcas, sobre los estilos ya programados | 641 abiertos y 325.560 textos: **tres quedaban en 3,2** con un encabezado propio, porque van en `--marca-tx` sobre `--cab`. Ya no: ahí adentro ese color vale `--cab-acento` |

Las dos encontraron errores que después se corrigieron, y por eso quedan como pruebas del producto:

- la app real mostró los botones translúcidos de la franja, que perdían contraste (de ahí `--portada-fin`), y el logo sobre una barra de color;
- el azar mostró que el acento se corregía hacia el lado equivocado en menús de tono medio, en 1 de cada 8 marcas.

**Qué no midió:** lo deshabilitado, que las normas exceptúan, los íconos sin texto, las imágenes y las pantallas que no se abrieron. Leyendo el código aparecieron dos usos de hoy que con otra marca quedan apenas por debajo. La primera entrega los corrige:

- el saludo del Inicio de un miembro, en el celular: blanco al 80 % sobre `--marca` (`PhoneHomeSheet.tsx`). Da entre 4,0 y 4,5 en diez de los veinte casos. Va sin transparencia;
- las cantidades en gris tenue sobre un encabezado (`OptionsDialog.tsx`, `CatalogFieldsDialog.tsx` y la flecha de ordenar de `DataTable.tsx`): dan 3,2 con un encabezado propio. Pasan a `--t2`, y una prueba prohíbe `--t3` sobre `--cab`.

## Accesibilidad del editor

- **La pantalla pasa axe** cargada, con un aviso, con un error y en solo lectura, y se recorre entera con Tab, Enter, Espacio, Escape y flechas.
- **El foco se ve siempre:** usa el tono que se lee, con 3:1 o más sobre el fondo, también en el menú y en una barra de color.
- Cada color se puede escribir con su código, sin usar el selector. Las muestras, los ejemplos y la lista de letras andan con teclado.
- El aviso se anuncia al lector de pantalla al terminar de elegir, no en cada paso del selector.
- La vista previa se lee como una sola imagen con nombre, y no como otra aplicación.
- Ningún estado se dice solo con color: «En uso», «Automático» y los avisos llevan su palabra. Las muestras de la vista previa dicen «Un botón» y «Un enlace», para que nadie las confunda con el botón de guardar.
- En el celular, los campos miden 48 y todo lo que se toca, 44. Se prueba a 390 y a 320.
- **Con un color casi negro, los enlaces que van en ese color se subrayan,** como «Ver» o «Cargar». Pasa cuando el color no llega a 1,8 contra el de los textos: el negro, el gris muy oscuro y los azules y bordós profundos, como Noche. El 1,8 lo fija este plan: la de fábrica da 2,34, y con un 3 se subrayaría también la app de hoy. La navegación, los botones y los nombres de un listado no cambian: no dependen de ese color.
- **Una marca roja se parece al rojo de borrar.** No se corrige: es su color. Lo que destruye lo dice siempre con su palabra, pide confirmar en un diálogo aparte y no se distingue solo por el color.

## La letra

- Se baja **solo la elegida,** desde el mismo servidor: entre 25 y 46 KB, y de 17 a 58 más si aparece una letra poco común, como «ł». Inter ya viene. Mientras baja se ve Inter y después cambia, sin saltos.
- **La letra va en `--font-sans`,** y la app entera la toma de ahí. Por eso se declara en `@theme` y no en `@theme inline`, que deja una copia fija del valor.
- **Cada letra entra ajustada a Inter:** en ancho (`size-adjust`), para no cortar ningún texto, y en alto (`ascent-override`, `descent-override` y `line-gap-override`), para que un renglón mida lo mismo. Medido en el navegador con 2.925 textos de la app: de 400 a 700, ninguna se aparta más de 1 % de Inter. En 700, Source Sans 3 y Hanken Grotesk llevan un ajuste propio, con el mismo archivo, que se baja una sola vez. Sin el ajuste de alto, hasta 59 de 267 vistas cambian de tamaño; con él, hasta 4.
- **Un número tiene que alinearse en una tabla.** Poppins no trae cifras del mismo ancho (el 1 mide la mitad que el 6): sus números se muestran con los de Inter (Ezequiel, 27/12/2026).
- **Todas tienen licencia abierta (OFL),** que pide viajar con cada copia: el texto de cada una se publica con la app.
