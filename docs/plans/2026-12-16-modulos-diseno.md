# Módulos y suscripciones · recorrido visual

**Estado:** insumo · se retira cuando se aprueben y promuevan las variantes de MS y se traslade su verificación al cierre de la etapa.

Los 13 tableros originales v4 siguen aprobados desde el 24/11. D1–D7 fueron aprobadas el 16/12. Las escenas de esta revisión quedan para evaluación visual en Genérico, Nexobyte, Tower Travel y Del Sud. La aprobación comercial no sustituye la revisión por diseño. [Spec](formularios/modulos-y-suscripciones.md) · [Plan](2026-12-16-etapa-ms-modulos-y-suscripciones.md) · [Casos](2026-12-16-modulos-matriz-de-operaciones.md).

## Abrir el Estudio

Desde el front usar `node scripts/estudio-diseno/servidor.mjs 4185` si el visor de esta revisión está apagado. El Estudio local usa ese puerto para conservar otras sesiones. Abrir Biblioteca → Módulos y suscripciones · D1–D7. Elegir una de las tres páginas. En Recorridos buscar «Módulos y suscripciones · Escritorio» o «Módulos y suscripciones · Teléfono». Hay 56 pasos por recorrido. Las flechas cambian el paso. Estados permite revisar también las situaciones de v4. Probar habilita las interacciones de la maqueta. Las confirmaciones son ficticias y se descartan al volver a montar la vista.

| Marca | Organización | Plataforma | Mensajes |
| --- | --- | --- | --- |
| Genérico | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Modulos&marca=generico) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Modulos&marca=generico) | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Suscripciones&marca=generico) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Suscripciones&marca=generico) | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Mensajes&marca=generico) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Mensajes&marca=generico) |
| Nexobyte | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Modulos&marca=nexobyte) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Modulos&marca=nexobyte) | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Suscripciones&marca=nexobyte) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Suscripciones&marca=nexobyte) | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Mensajes&marca=nexobyte) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Mensajes&marca=nexobyte) |
| Tower Travel | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Modulos&marca=tower-travel) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Modulos&marca=tower-travel) | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Suscripciones&marca=tower-travel) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Suscripciones&marca=tower-travel) | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Mensajes&marca=tower-travel) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Mensajes&marca=tower-travel) |
| Del Sud | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Modulos&marca=del-sud) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Modulos&marca=del-sud) | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Suscripciones&marca=del-sud) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Suscripciones&marca=del-sud) | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Mensajes&marca=del-sud) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Mensajes&marca=del-sud) |

## Inventario de la propuesta

Las fuentes editables viven en `docs/design/estudio/MS-Modulos/` del front. Las parejas heredan composición, controles y textos base de su tablero homólogo de Claude, con las reglas de marca y la hoja de detalle de la propuesta. Los mensajes adaptan el lienzo de escritorio a una lectura individual en teléfono. Las trece parejas tienen `data-props`, preview, medidas y posición en el manifiesto. El nuevo id lleva prefijo `MS-` y el teléfono agrega `M-`. El comparador conserva el original.

| Pantalla | Original | Comparar en el Estudio | Casos incorporados |
| --- | --- | --- | --- |
| Módulos | `MOD-Modulos` | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Modulos&marca=generico&comparar=MOD-Modulos) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Modulos&marca=generico&comparar=M-MOD-Modulos) | Oferta retirada · Acceso por dos vías · Consulta del asistente |
| Suscribirme | `MOD-Suscribir` | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Suscribir&marca=generico&comparar=MOD-Suscribir) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Suscribir&marca=generico&comparar=M-MOD-Suscribir) | Primer cobro individual · Pago sin confirmar · Cotización vencida |
| Pedir un módulo | `MOD-Pedir` | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Pedir&marca=generico&comparar=MOD-Pedir) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Pedir&marca=generico&comparar=M-MOD-Pedir) | Propuesta sin autorización · Oferta retirada antes de confirmar |
| Prueba y baja | `MOD-Confirmar` | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Confirmar&marca=generico&comparar=MOD-Confirmar) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Confirmar&marca=generico&comparar=M-MOD-Confirmar) | Cortesía finalizada · Baja durante la prueba · Baja sin período pago |
| Exportar datos | `MOD-Exportar` | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Exportar&marca=generico&comparar=MOD-Exportar) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Exportar&marca=generico&comparar=M-MOD-Exportar) | Archivo de otro administrador · Eliminación en curso · Reactivación antes del borrado |
| Catálogo | `Plat-MOD-Catalogo` | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Catalogo&marca=generico&comparar=Plat-MOD-Catalogo) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Catalogo&marca=generico&comparar=M-Plat-MOD-Catalogo) | Retiro con contratos activos |
| Ficha del módulo | `Plat-MOD-Modulo` | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Ficha&marca=generico&comparar=Plat-MOD-Modulo) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Ficha&marca=generico&comparar=M-Plat-MOD-Modulo) | Cobertura del aumento |
| Nuevo precio | `Plat-MOD-Precio` | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Precio&marca=generico&comparar=Plat-MOD-Precio) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Precio&marca=generico&comparar=M-Plat-MOD-Precio) | Preaviso insuficiente |
| Pedidos | `Plat-MOD-Pedidos` | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Pedidos&marca=generico&comparar=Plat-MOD-Pedidos) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Pedidos&marca=generico&comparar=M-Plat-MOD-Pedidos) | Rechazo con motivo público · Pedido resuelto en otra sesión |
| Suscripciones | `Plat-MOD-Suscripciones` | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Suscripciones&marca=generico&comparar=Plat-MOD-Suscripciones) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Suscripciones&marca=generico&comparar=M-Plat-MOD-Suscripciones) | Contracargo · Devolución registrada · Eliminación bloqueada |
| Módulos y topes | `Plat-Org-Modulos` | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Organizacion&marca=generico&comparar=Plat-Org-Modulos) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Organizacion&marca=generico&comparar=M-Plat-Org-Modulos) | Fuentes independientes · Excepción vencida |
| Configuración de cobros | `Config-Plat-Modulos` | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Configuracion&marca=generico&comparar=Config-Plat-Modulos) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Configuracion&marca=generico&comparar=M-Config-Plat-Modulos) | Rotación con pendientes · Facturación pendiente |
| Avisos de módulos | `Mensajes-Modulos` | [Escritorio](http://127.0.0.1:4185/?tablero=MS-Mensajes&marca=generico&comparar=Mensajes-Modulos) · [Teléfono](http://127.0.0.1:4185/?tablero=M-MS-Mensajes&marca=generico) | Precio diferido · Vigencia por cortesía |

## Cómo revisar

| Escena | Actor y gesto | Resultado que se espera ver |
| --- | --- | --- |
| D1 | Lucía entra en Confirmar tras una cortesía terminada. | Quedan 14 días de prueba gratuita sin tarjeta. Al confirmar aparece el nuevo vencimiento. |
| D2 | Lucía revisa Oferta retirada y el operador revisa Retiro con contratos activos. | No se ofrecen altas. Los contratos existentes se siguen gestionando. |
| D3 | En Suscribirme se revisa la fecha individual y en Confirmar se recorren las dos bajas. | Aceptación vacía, fin de prueba independiente y fin del derecho de pago sin prórroga indefinida. |
| D4 | Martín compara precio, cobertura por contrato y aviso de precio diferido. | La cuota afectada conserva el importe y se vuelve a avisar. |
| D5 | Martín abre Contracargo y Devolución registrada. | Evidencia, período y estado de revisión. Sin devolución desde la pantalla. |
| D6 | Lucía solicita su archivo y revisa reapertura y borrado en curso. Martín revisa el aviso imposible. | El ZIP de otra persona no se descarga, el borrado bloqueado se distingue del iniciado y se evita restaurar datos parciales. |
| D7 | Lucía pregunta por vigencia y revisa una propuesta del Asistente antes y después de perder permiso. | Proyección acotada y decisión humana. La pantalla no expone claves ni referencias de pago. |

## Revisión por marca y dispositivo

Contrastar marco, logo, cabecera, dos paneles, selección, contraste, indicador y foco con los tokens del front. En Del Sud verificar cabecera azul y lateral claro. Revisar listado, dato por columna, menú ⋮, filtros, orden, contenido de (i), permisos, diálogos, espera, visibilidad de errores y texto largo según los ocho Criterio. En teléfono comprobar el orden de lectura, botón de volver, hoja inferior, teclado y blancos táctiles de 44 px. Revisar en 1440 × 900 y 390 × 844, con controles adicionales de redistribución a 768 y 320.

La vista de mensajes permite comparar los ocho correos y seis plantillas en Estados. La aprobación real de Meta, los textos de recursos en ambos idiomas, el SDK del proveedor, el cálculo del calendario y las operaciones contra datos reales se verifican cuando corresponda al desarrollo. El recorrido es una secuencia de muestras independientes y puede mostrar contratos en fechas distintas. Para registrar aprobación anotar id, dispositivo, marca, estado y revisión de la fuente.
