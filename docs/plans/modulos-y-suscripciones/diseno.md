# Módulos y suscripciones · recorrido visual

_Fecha de origen · 2026-12-16_

**Estado:** insumo · se retira cuando se promuevan las variantes de MS y se traslade su verificación al cierre de la etapa.

Los 13 originales v4 del 24/11 son antecedentes. D1–D7 fueron aprobadas el 16/12. El 16/12/2026 el usuario aprobó las 13 pantallas MS en Genérico, Nexobyte, Tower Travel y Del Sud para escritorio y celular con las tres correcciones de abajo. La [primera revisión del front](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/commit/c61ccd33ee85d884d656647b7ad4cf8bba70b664) es la base de los 26 tableros. Para 02 y los pasos 05–08 manda el [diseño combinado aprobado](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/commit/ce08917d2c930cd6e73b1ce7f448def82922c0aa). La aprobación comprende 104 combinaciones y los 56 pasos por marca y dispositivo. Los 448 ejemplos son maquetas. La implementación y su galería siguen pendientes.

[Spec](spec.md) · [Plan](plan.md) · [Canales y preguntas](spec-parte-canales.md).

## Entrega 1 · qué se ve

La primera entrega usa siete de las trece pantallas y no muestra nada que todavía no exista. Un botón apagado con un «próximamente» no va: lo que no está, no aparece.

| Pantalla | Estados que se programan | Qué se saca |
| --- | --- | --- |
| **Módulos** · `MS-E1-Modulos`, sobre `LC2-MS-Modulos` | Prendido sin fecha, prendido hasta una fecha, cortesía que no se puede seguir, dos vías, apagado que se puede pedir, pedido enviado, para seguir y con la oferta retirada, rechazado con su motivo, cancelado, terminó, lo apagó Plataforma, no disponible por ahora. Solo ver, carga, vacío, error y sin permiso | Precio, prueba, suscripción, tarjeta, baja y exportar |
| **Pedir** · `MS-Pedir` | Pedir, enviado, cancelar, motivo del rechazo, ya lo pidió otra persona, se dejó de ofrecer y propuesta del Asistente | — |
| **Catálogo** · `MS-E1-Catalogo`, sobre `LC2-MS-Catalogo` | Se ofrece, no se ofrece, cuántas lo usan, pedidos esperando y «Cambiar oferta» con motivo | Precio, pedir aparte, probar, suscribirse y suscripciones activas |
| **Pedidos** · `LC2-MS-Pedidos` y `MS-Pedidos` | Lista con filtros, aprobar con fecha opcional, rechazar, resuelto por otra persona, organización suspendida y cerrada | — |
| **Ficha de la organización** · `LC2-MS-Organizacion` y `MS-Organizacion` | Orígenes, con sus fechas, «Apagar» y «Cambiar la fecha» | La vista Topes |
| **Avisos** · `MS-Mensajes` | Pedido aprobado y pedido rechazado, por correo | Los otros seis hechos y WhatsApp |

**Dos tableros son nuevos:** `MS-E1-Modulos` y `MS-E1-Catalogo`, con su `M-`. **Aprobados por Ezequiel el 26/12/2026** en Genérico, para computadora y celular. Las otras tres marcas usan el mismo tablero y se controlan en la galería. Son las listas compactas aprobadas, con otra segunda columna: donde iba el precio va hasta cuándo está prendido, y en el catálogo, cuántas organizaciones lo usan. La oferta tiene un solo casillero, porque en esta entrega ofrecer es dejar pedir. Cuando entren los precios, cada lista vuelve a la aprobada.

Están en `docs/design/estudio/MS-Entrega1/` del front, con 26 y 10 situaciones. En **Recorridos**, «Módulos · Entrega 1» las cruza en 15 pasos con Pedir, Pedidos y la ficha de la organización.

**Los dos correos nuevos** (P4: se termina en una semana, y se terminó) se dibujan con la entrega 2, sobre el molde de `MS-Mensajes`.

## Qué se acepta en cada pantalla

| Pantalla | Escena y qué se tiene que ver | Entrega |
| --- | --- | --- |
| Módulos | Prender por dos vías y dejar vencer una. El menú ⋮ y el detalle dicen lo mismo. Con la oferta retirada se sigue viendo lo propio | 1 |
| Pedir | Un pedido a mano y uno propuesto. Confirmar una vez, cancelar y leer un rechazo. Al cerrar, el foco vuelve a su botón | 1 |
| Catálogo | Al dejar de ofrecer se lee cuántas lo usan y cuántos pedidos esperan. Con un error, lo escrito queda a la vista | 1 |
| Pedidos | Filtros y totales, una decisión tomada en otra pantalla y una organización cerrada, con el motivo de los botones apagados | 1 |
| Organización | Los orígenes se leen, y se prende o apaga a mano. En la 2, qué tope rige después de vencer una excepción | 1 y 2 |
| Confirmar | La prueba única con su último día. La baja, con su fecha y sin reembolso | 2 y 4 |
| Ficha y Precio | Importe en pesos, fecha mínima, topes, organizaciones avisadas y que no se deshace. Texto largo e importe grande | 2 |
| Suscribirme | Casilla vacía, regreso sin alta, respuesta perdida y cotización vencida. Con otra persona o la oferta retirada en el medio, no se sale a pagar. Un rechazo de tarjeta conserva la anterior | 4 |
| Suscripciones | Distinguir rechazo, repetido y factura pendiente. Al volver, los mismos filtros | 4 |
| Configuración | Los plazos de esa entrega, claves enmascaradas y Real apagado con su motivo | 2, 4 y 5 |
| Exportar | Preparando, lista, falló, reemplazada y datos borrados. Si cambia el acceso, no se baja | 5 |
| Avisos | Idioma, zona, importes y enlaces, sin datos de otros | todas |

**En todas:** carga, vacío, error con reintento, permiso quitado y organización suspendida. Las cuatro marcas y los dos idiomas, teclado, foco, contraste, textos largos, botones de 44 px y 320 px sin desborde.

### Frases que cambian

**Aprobadas por Ezequiel el 26/12.** Confundían al leerlas como una persona. En todo lo demás siguen mandando los tableros aprobados.

| Dónde | Hoy dice | Pasa a decir |
| --- | --- | --- |
| Pedir algo que ya tiene | «Solicitás acceso para Grupo Delta, sin cargo» | «Hoy lo tenés hasta el 31/03/2027. Este pedido es para seguir después, sin cargo» |
| Pedir | «Recibís la respuesta por correo» | «La respuesta queda en Módulos», y «te llega por correo» solo a quien tiene uno verificado |
| Pedido enviado, cancelado y rechazado | «solicitud» | «pedido» |
| Aprobar un pedido | «Vencimiento opcional» | «Último día (opcional). Si lo dejás vacío, no vence» |
| Aprobar con la oferta retirada | falta | «Dejaron de ofrecer Formularios. Para aprobarlo, volvé a ofrecerlo» |
| Rechazar un pedido | «Las notas internas quedan en Plataforma» | se saca: no hay dónde escribirlas |
| Correo aprobado | «Ya podés usarlo sin iniciar una suscripción» | «Está prendido hasta el 31/12/2026. Para usarlo, cada persona necesita su permiso, que se da en Roles». Al renovar, «sigue prendido hasta» |
| Correo rechazado | «No aprobamos tu pedido» | «No se aprobó el pedido de Formularios»: les llega también a quienes no lo pidieron |
| En todas | «Vence», «Acceso hasta», «Sin vencimiento», «No vence» | «Hasta el» y «Sin fecha de fin» |
| En todas | «Disponible» para lo aprobado o lo ofrecido | solo para un corte del servicio |
| Ficha de Plataforma | «Prueba», para lo que presta Plataforma | «Cortesía»: la prueba gratis va a ser otra cosa |

**Tres detalles ya corregidos que no se pueden perder.** En Suscribirme, el resumen y la casilla dicen lo mismo, y sin aumento anunciado no aparece ninguna fecha futura. En Nuevo precio, al tocar «Guardar precio» apagado se lee entero el motivo y que no se puede deshacer. En Configuración, la ayuda de un plazo no tapa el siguiente.

## Abrir el Estudio

Desde el front usar `node scripts/estudio-diseno/servidor.mjs 4201` si el visor de esta revisión está apagado. El Estudio local usa ese puerto para conservar otras sesiones. Abrir Biblioteca → Módulos y suscripciones · D1–D7. Elegir una de las tres páginas. En Recorridos buscar «Módulos y suscripciones · Escritorio» o «Módulos y suscripciones · Teléfono». Hay 56 pasos por recorrido. Las flechas cambian el paso. Estados permite revisar también las situaciones de v4. Probar habilita las interacciones de la maqueta. Las confirmaciones son ficticias y se descartan al volver a montar la vista.

| Marca | Organización | Plataforma | Mensajes |
| --- | --- | --- | --- |
| Genérico | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Modulos&marca=generico) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Modulos&marca=generico) | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Suscripciones&marca=generico) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Suscripciones&marca=generico) | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Mensajes&marca=generico) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Mensajes&marca=generico) |
| Nexobyte | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Modulos&marca=nexobyte) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Modulos&marca=nexobyte) | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Suscripciones&marca=nexobyte) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Suscripciones&marca=nexobyte) | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Mensajes&marca=nexobyte) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Mensajes&marca=nexobyte) |
| Tower Travel | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Modulos&marca=tower-travel) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Modulos&marca=tower-travel) | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Suscripciones&marca=tower-travel) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Suscripciones&marca=tower-travel) | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Mensajes&marca=tower-travel) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Mensajes&marca=tower-travel) |
| Del Sud | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Modulos&marca=del-sud) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Modulos&marca=del-sud) | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Suscripciones&marca=del-sud) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Suscripciones&marca=del-sud) | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Mensajes&marca=del-sud) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Mensajes&marca=del-sud) |

## V1A aprobada

El 16/12/2026 el usuario aprobó [las tres parejas V1A](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/commit/0d85578ca0c85055867667eafebeca242a7ddc0e) en Genérico, Nexobyte, Tower Travel y Del Sud. Esta revisión reemplaza la presentación de 01, 03 y 04. Los identificadores, los accesos, la numeración y los 56 pasos de cada recorrido se mantienen. En celular, botones de confirmación y cancelación con 38 px visibles y área táctil de 44 px. En escritorio conservan 48 px. Las medidas son nominales. No recortar texto al ampliar ni reducir el blanco táctil.

| Pantalla | Alcance y contraste |
| --- | --- |
| 01 · MS-Modulos y M-MS-Modulos · 01–04 | Lista comparable en escritorio y fichas en celular. Identificar módulos activos, precio mensual, precio anunciado y menú de Formularios. Comparar oferta retirada, dos orígenes y consulta autorizada. |
| 03 · MS-Pedir y M-MS-Pedir · 09–11 | Pedido directo o propuesta del asistente. Solicitar requiere confirmación humana. Probar pedido pendiente, cancelación, doble intento y rechazo. Sin permiso o sin oferta se bloquea el envío. |
| 04 · MS-Confirmar y M-MS-Confirmar · 12–15 | Calendario de prueba, cortesía independiente y baja con tiempo pagado, en prueba o sin cobertura. Antes de confirmar mostrar el fin de uso, reembolso y retención. |

## V1B aprobada

El 16/12/2026 el usuario aprobó [las seis fuentes de V1B](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/commit/278330d17f4b5286a79b06a77d974eac24770e02) en Genérico, Nexobyte, Tower Travel y Del Sud para escritorio y celular. Se conservan las 13 parejas, los 56 pasos por dispositivo y el prefijo M- del teléfono. Las acciones de decisión del celular mantienen 38 px visibles y 44 px táctiles.

| Acceso y pareja | Recorrido aprobado | Control al implementar |
| --- | --- | --- |
| Lucía · Grupo Delta · 05 MS-Exportar | 16–19. Ver solicitud, preparación, tamaño, vencimiento y descarga. Comparar archivo ajeno, borrado en curso y reactivación previa. | O y D6. Volver a validar solicitante y permiso vigente. El reemplazo invalida el archivo anterior al finalizar. No entregar un enlace anticipado ni permitir restauración después del primer lote. |
| Martín · Plataforma · 10 MS-Suscripciones | 29–32. Filtrar Activa, abrir Grupo Delta y Formularios, comparar dos cobros, volver con filtros. Contracargo, devolución y aviso sin destino son casos separados. | No duplicar devoluciones, desactivar otros orígenes ni borrar datos con aviso pendiente. Ocultar datos al perder la lectura. |
| Martín · Plataforma · 11 MS-Organizacion | 33–35. Pasar de Orígenes a Topes. Comparar máximo, plan y excepción. Revisar presupuesto, cancelar y consultar gracia con cortesía y excepción vencida. | Respetar lectura y gestión por separado. Conservar el motivo de la excepción. Recalcular al vencer. Bloquear cambios ante suspensión o cierre. |

## V1C aprobada

El 16/12/2026 el usuario aprobó [las ocho fuentes de V1C](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/commit/8f24d5325c06d0ec927617cdb360839f111ce2ee) en Genérico, Nexobyte, Tower Travel y Del Sud, escritorio y celular. Se conservan el operador de Plataforma, P01–P08, los botones compactos y la corrección de 08. Cada par incluye su versión M-.

| Pareja | Recorrido aprobado | Control al implementar |
| --- | --- | --- |
| 06 MS-Catalogo · 20–21 | Comparar ofertas y entrar en Formularios. Revisar qué pasa al dejar de ofrecerlo. | Poder leer disponibilidad, modalidades, contratos y ambos precios sin perder la gestión de contratos existentes. |
| 07 MS-Ficha · 22–23 | Comparar oferta, autoría, historial y cobertura del aumento. | Distinguir la fecha del catálogo de la primera cuota alcanzada por D4. |
| 08 MS-Precio · 24–25 | Revisar valores, fecha, topes, motivo, ayuda y preaviso insuficiente. | Mantener a la vista la advertencia sobre las cinco organizaciones y la inmutabilidad del precio. No reemplazar precios anteriores. |
| 09 MS-Pedidos · 26–28 | Filtrar pendientes y abrir un pedido. Revisar aprobación, rechazo y resolución simultánea. | Motivo obligatorio, vencimiento opcional al aprobar, rechazo visible sin notas internas. La aprobación habilita sin cobrar. |

Antes de implementar, comprobar los estados de carga, vacíos, revocación, concurrencia, límites, reintentos y textos largos en ambos idiomas. Las credenciales, el envío de avisos, el cobro y la persistencia quedan fuera de la demostración.

## V1D aprobada

El 16/12/2026 el usuario aprobó [las cuatro fuentes de V1D](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/commit/26df354c900c53686a0eb8f3a683cf52deb1798e) para Genérico, Nexobyte, Tower Travel y Del Sud. Rigen `MS-Configuracion` y `MS-Mensajes` y sus pares `M-`. Mantener las ayudas corregidas de 12, el pie compacto donde hay una decisión, los estados de edición, la protección de las credenciales y el canal de cada hecho. La [tabla de fuentes](#abrir-el-estudio) conserva los antecedentes. La aprobación de presentación no modifica permisos ni activa integraciones.

| Paso | Qué revisar | Condición de aceptación |
| --- | --- | --- |
| 36 · Martín, Plataforma | Plazos de prueba, gracia, guarda, aviso de eliminación y precio. Alternar las ayudas, revisar mínimos y máximos, probar borrador, motivo y versión vencida. | Ayuda de Guardar bajo la cabecera. Expandir cada plazo sin cubrir el siguiente. Los compromisos existentes se respetan. Descartar, confirmar y volver sin perder contexto. |
| 37 · Conexión | Sufijos de las tres credenciales de ejemplo, modo y URL del webhook. Diferenciar reemplazo y retiro. | Nunca revelar ni precargar claves. Con cobros pendientes no quitar la conexión. Revalidar permiso, motivo y versión. |
| 38 · Real | Revisar el bloqueo por facturación pendiente. | Prueba sigue seleccionada. El operador no puede habilitar cobros reales mientras Plataforma no pueda facturar a las organizaciones. |
| 39–41 · Lucía, Grupo Delta | Comparar la vigencia publicada con la cuota, el diferimiento y una cortesía que mantiene el acceso. | No prometer el precio nuevo antes de cumplir D4 ni anunciar borrado si sigue otro derecho. |
| 42–45 · Pedido | Aprobación y rechazo en correo y WhatsApp. | Una familia y una plantilla de resolución. Motivo comunicable solo al rechazar. Ninguna nota interna en los textos. |
| 46–54 · Continuidad | Fin de prueba, rechazo de cobro, suspensión, aviso de borrado y precio nuevo en WhatsApp. El correo de precio abre el paso 39. | Importes, plazos, acción y organización coherentes por pareja. Solo ofrecer la plantilla configurada si el destino y la política lo permiten. |
| 55–56 · Salida | Baja y archivo disponible, exclusivos de correo. | Separar fin del período y retención. La exportación solo avisa al solicitante con permiso vigente. El enlace abre Módulos, sin acceso directo al archivo. |

Mensajes es una revisión de contenido, sin editor de campañas ni envío. Los 18 ejemplos representan ocho familias de correo y seis plantillas de WhatsApp, con dos resoluciones de pedido y dos variantes de vigencia. Los escenarios son independientes. Las marcas corresponden a la comparación de diseño. Los datos de ejemplo, las transiciones y los destinos simulados no autorizan cargas de claves, registros en Meta ni contacto con proveedores.

## V1E en el Estudio

La [guía de V1E](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/26df354c900c53686a0eb8f3a683cf52deb1798e/docs/design/estudio/V1E-Sistema/guia.md) agrupa los patrones de las 13 tareas. En **Recorridos**, elegir V1E para escritorio o celular lleva del criterio al estado de cada ejemplo. Para revisar el flujo de negocio completo usar MS, pasos 01–56. La [matriz de pruebas](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/26df354c900c53686a0eb8f3a683cf52deb1798e/docs/design/estudio/V1E-Sistema/pruebas.md) identifica qué preparar y cuándo detener la promoción. Son controles transversales sin rutas de negocio adicionales.

| Marca | Biblioteca de escritorio | Biblioteca de celular |
| --- | --- | --- |
| Genérico | [V1E-Sistema](http://127.0.0.1:4201/?tablero=V1E-Sistema&marca=generico) | [M-V1E-Sistema](http://127.0.0.1:4201/?tablero=M-V1E-Sistema&marca=generico) |
| Nexobyte | [V1E-Sistema](http://127.0.0.1:4201/?tablero=V1E-Sistema&marca=nexobyte) | [M-V1E-Sistema](http://127.0.0.1:4201/?tablero=M-V1E-Sistema&marca=nexobyte) |
| Tower Travel | [V1E-Sistema](http://127.0.0.1:4201/?tablero=V1E-Sistema&marca=tower-travel) | [M-V1E-Sistema](http://127.0.0.1:4201/?tablero=M-V1E-Sistema&marca=tower-travel) |
| Del Sud | [V1E-Sistema](http://127.0.0.1:4201/?tablero=V1E-Sistema&marca=del-sud) | [M-V1E-Sistema](http://127.0.0.1:4201/?tablero=M-V1E-Sistema&marca=del-sud) |

## Suscribirme combinado

**Aprobado el 16/12/2026.** En Organización, Lucía Fernández de Grupo Delta tiene `modules.manage`. La acción del menú abre `MS-Suscribir` o `M-MS-Suscribir`. Se conserva el acceso Business y la navegación a Módulos. La aprobación reemplaza solo la presentación del alta de la pantalla 02. La sustitución de tarjeta con contrato vigente es O07.

**V3G · 17/12/2026.** [Escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/ca3ef15f04875c4c2e275d35694cd5187995ee8e/docs/design/recorridos/v3g-escritorio.json) y [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/ca3ef15f04875c4c2e275d35694cd5187995ee8e/docs/design/recorridos/v3g-telefono.json) recorren 15 pasos por dispositivo. El selector de MS-Suscribir y M-MS-Suscribir ofrece 20 estados. En 02 y 03 comparar el regreso sin constancia del alta y Suscripto. En 05 a 07 revisar tarjeta vigente, Cambiando la tarjeta y rechazo. En espera se mantiene el contrato y queda inhabilitado otro envío. Los pasos 05–08 del recorrido original MS conservan su numeración. Los ejemplos de Diseño no procesan pagos.

| Marca | Escritorio | Celular |
| --- | --- | --- |
| Genérico | [1440 × 900](http://127.0.0.1:4201/?tablero=MS-Suscribir&marca=generico) | [390 × 844](http://127.0.0.1:4201/?tablero=M-MS-Suscribir&marca=generico) |
| Nexobyte | [1440 × 900](http://127.0.0.1:4201/?tablero=MS-Suscribir&marca=nexobyte) | [390 × 844](http://127.0.0.1:4201/?tablero=M-MS-Suscribir&marca=nexobyte) |
| Tower Travel | [1440 × 900](http://127.0.0.1:4201/?tablero=MS-Suscribir&marca=tower-travel) | [390 × 844](http://127.0.0.1:4201/?tablero=M-MS-Suscribir&marca=tower-travel) |
| Del Sud | [1440 × 900](http://127.0.0.1:4201/?tablero=MS-Suscribir&marca=del-sud) | [390 × 844](http://127.0.0.1:4201/?tablero=M-MS-Suscribir&marca=del-sud) |

| Paso | Acción y resultado |
| --- | --- |
| 05 · Revisar | A la izquierda, precio mensual y prueba en una tarjeta de marca, luego beneficios con iconos y unidades. A la derecha, calendario y autorización. En celular leer en ese mismo orden, en una columna. Conservar marco, perfil y organización. |
| 06 · Aceptar | Hoy sin cuota de suscripción. Primer cobro el 26/12 y cambio anunciado sujeto a D4. Al tildar se habilita «Continuar con Mercado Pago». Al destildar se bloquea. En Probar, abrir la simulación, volver sin confirmar, abrir otra vez y simular el regreso. |
| 07 · Regresar | Mostrar «Estamos confirmando tu suscripción» y vigencia real del derecho. La maqueta vuelve a la propuesta para repetir la demostración. En producto, un intento pendiente se recupera en Módulos y bloquea la repetición. |
| 08 · Vencimiento antes de salir | Caso independiente. Mostrar los dos importes y descartar la aceptación. Pedir cotización y consentimiento nuevos. Si ya salió al proveedor, conciliar antes de iniciar otra operación. |

Sin prueba, mostrar el primer cargo hoy una sola vez. Omitir el cambio si no existe y distinguir un plan sin topes de una carga fallida. Las fechas, montos y condiciones son ejemplos. El checkout ilustrado no define el diseño del proveedor ni una ventana incrustada. No se cargan credenciales ni se procesa dinero en el Estudio. Antes hay que [comprobar el circuito con Mercado Pago](spec-parte-pasos-y-verificar.md#qué-comprobar-con-mercado-pago). El [plan de modernización](../modernizacion-visual/plan-maestro.md) reserva las demás decisiones para cada familia.

## Correcciones aprobadas

| Pantalla | Pasos | Qué conserva la implementación |
| --- | --- | --- |
| 02 · Suscripción y checkout | 05–08 | La casilla y el resumen separan el primer cobro de la vigencia publicada. En la muestra se cobran $ 25.000,00 el 26/12/2026. El precio de $ 28.000,00 publicado para el 01/01/2027 requiere 30 días de preaviso para la cuota individual. Si falta aviso o la actualización llega tarde, se mantiene el importe anterior según D4. Importes, plazo y fechas provienen de la cotización. |
| 08 · Nuevo precio | 24 | Al consultar el motivo de Guardar precio queda visible la advertencia. En escritorio comparten el pie la ayuda y las acciones. En celular la ayuda tiene espacio propio encima del botón. |
| 12 · Configuración de cobros | 36 | El motivo de Guardar cambios se lee bajo la cabecera. La ayuda de la prueba gratuita ocupa espacio dentro del primer plazo, sin cubrir el siguiente. |

## Inventario aprobado

Las fuentes editables viven en `docs/design/estudio/MS-Modulos/` del front. Las parejas heredan composición, controles y textos base de su tablero homólogo de Claude, con las reglas de marca y la hoja de detalle de la propuesta. Los mensajes adaptan el lienzo de escritorio a una lectura individual en teléfono. Las trece parejas tienen `data-props`, preview, medidas y posición en el manifiesto. El nuevo id lleva prefijo `MS-` y el teléfono agrega `M-`. El comparador conserva el original.

Para las listas, la decisión 327 aplica las parejas compactas `LC2-MS-Modulos`, `LC2-MS-Catalogo`, `LC2-MS-Pedidos`, `LC2-MS-Suscripciones` y `LC2-MS-Organizacion` con su par `M-`. En el front cotejar `docs/design/estudio/Actividad-Compacta/README.md` (58–77) y `docs/design/recorridos/v4f-ms-escritorio.json` y `v4f-ms-telefono.json` (164 pasos por dispositivo). Mantener el flujo y las acciones de cada ficha. Probar es/en en las cuatro marcas, de 320 a 1440 px, con nombres largos, teclado y regreso desde el detalle.

| Pantalla y pasos | Original | Comparar en el Estudio | Casos incorporados |
| --- | --- | --- | --- |
| 01 · Módulos (01–04) | `MOD-Modulos` | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Modulos&marca=generico&comparar=MOD-Modulos) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Modulos&marca=generico&comparar=M-MOD-Modulos) | Oferta retirada · Acceso por dos vías · Consulta del asistente |
| 02 · Suscribirme (05–08) | `MOD-Suscribir` | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Suscribir&marca=generico&comparar=MOD-Suscribir) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Suscribir&marca=generico&comparar=M-MOD-Suscribir) | Primer cobro individual · Pago sin confirmar · Cotización vencida |
| 03 · Pedir un módulo (09–11) | `MOD-Pedir` | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Pedir&marca=generico&comparar=MOD-Pedir) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Pedir&marca=generico&comparar=M-MOD-Pedir) | Propuesta sin autorización · Oferta retirada antes de confirmar |
| 04 · Prueba y baja (12–15) | `MOD-Confirmar` | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Confirmar&marca=generico&comparar=MOD-Confirmar) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Confirmar&marca=generico&comparar=M-MOD-Confirmar) | Cortesía finalizada · Baja durante la prueba · Baja sin período pago |
| 05 · Exportar datos (16–19) | `MOD-Exportar` | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Exportar&marca=generico&comparar=MOD-Exportar) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Exportar&marca=generico&comparar=M-MOD-Exportar) | Archivo de otro administrador · Eliminación en curso · Reactivación antes del borrado |
| 06 · Catálogo (20–21) | `Plat-MOD-Catalogo` | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Catalogo&marca=generico&comparar=Plat-MOD-Catalogo) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Catalogo&marca=generico&comparar=M-Plat-MOD-Catalogo) | Retiro con contratos activos |
| 07 · Ficha del módulo (22–23) | `Plat-MOD-Modulo` | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Ficha&marca=generico&comparar=Plat-MOD-Modulo) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Ficha&marca=generico&comparar=M-Plat-MOD-Modulo) | Cobertura del aumento |
| 08 · Nuevo precio (24–25) | `Plat-MOD-Precio` | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Precio&marca=generico&comparar=Plat-MOD-Precio) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Precio&marca=generico&comparar=M-Plat-MOD-Precio) | Preaviso insuficiente |
| 09 · Pedidos (26–28) | `Plat-MOD-Pedidos` | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Pedidos&marca=generico&comparar=Plat-MOD-Pedidos) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Pedidos&marca=generico&comparar=M-Plat-MOD-Pedidos) | Rechazo con motivo público · Pedido resuelto en otra sesión |
| 10 · Suscripciones (29–32) | `Plat-MOD-Suscripciones` | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Suscripciones&marca=generico&comparar=Plat-MOD-Suscripciones) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Suscripciones&marca=generico&comparar=M-Plat-MOD-Suscripciones) | Contracargo · Devolución registrada · Eliminación bloqueada |
| 11 · Módulos y topes (33–35) | `Plat-Org-Modulos` | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Organizacion&marca=generico&comparar=Plat-Org-Modulos) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Organizacion&marca=generico&comparar=M-Plat-Org-Modulos) | Fuentes independientes · Excepción vencida |
| 12 · Configuración de cobros (36–38) | `Config-Plat-Modulos` | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Configuracion&marca=generico&comparar=Config-Plat-Modulos) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Configuracion&marca=generico&comparar=M-Config-Plat-Modulos) | Rotación con pendientes · Facturación pendiente |
| 13 · Avisos de módulos (39–56) | `Mensajes-Modulos` | [Escritorio](http://127.0.0.1:4201/?tablero=MS-Mensajes&marca=generico&comparar=Mensajes-Modulos) · [Teléfono](http://127.0.0.1:4201/?tablero=M-MS-Mensajes&marca=generico) | Precio diferido · Vigencia por cortesía |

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

La vista de mensajes permite comparar los ocho correos y seis plantillas en Estados. La aprobación real de Meta, los textos de recursos en ambos idiomas, el SDK del proveedor, el cálculo del calendario y las operaciones contra datos reales se verifican cuando corresponda al desarrollo. El recorrido es una secuencia de muestras independientes y puede mostrar contratos en fechas distintas. Las marcas locales de un navegador pertenecen a esa sesión de revisión. La referencia de producto es el corte aprobado de arriba.
