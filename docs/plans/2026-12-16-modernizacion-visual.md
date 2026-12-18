# Modernización progresiva de pantallas

**Estado:** insumo · se retira cuando cada familia tenga su decisión en la ficha y en el lienzo correspondiente, las reglas comunes queden en el front y la verificación pendiente figure en su etapa. V0 y V1A–D aprobadas el 16/12/2026. V1E disponible como referencia de diseño. V2A, V2B, V2C, V2D, V2E, V2F y V2G aprobadas en ambas vistas y cuatro marcas. V2 cerrada en diseño. V3A aprobada el 17/12/2026. V3B aprobada el 17/12/2026. V3C aprobada el 17/12/2026. V3D aprobada el 17/12/2026. V3E aprobada el 17/12/2026. Notificaciones cerrada en diseño. V3F aprobada el 17/12/2026. V3 cerrada en diseño. V3G consolidada en el Estudio. V4A aprobada el 17/12/2026. V4B aprobada el 17/12/2026. V4C aprobada el 17/12/2026. V4D aprobada el 17/12/2026. V4E aprobada el 18/12/2026. V4 cerrada en diseño. V4F aprobada el 18/12/2026 en ambas vistas y las cuatro marcas. Inventario V5 cerrado. V5A aprobada el 18/12/2026. V5B en revisión. V5C–E y V6 pendientes. Este plan no habilita programación, publicación externa ni cambios de permisos.

## Alcance y orden

El objetivo es que una persona pueda reconocer qué está revisando, qué cambia y qué puede hacer en el acceso actual, desde el teléfono y desde escritorio. El modelo inicial es [Suscribirme](2026-12-16-modulos-diseno.md#suscribirme-combinado). La tarjeta responde al precio, los iconos a los beneficios y el calendario a las fechas. Usar cada recurso solo cuando la tarea tenga esa necesidad.

El [inventario del front](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e9420af0bcd01fb9027b9c428813fae1bcd069b/docs/design/estudio/modernizacion.md) conserva el corte de partida. Al cierre de V4 hay 1894 tableros de todas las procedencias y 224 recorridos. La [revisión de las 405 parejas](2026-12-17-modernizacion-revision-transversal.md) distingue las fuentes aprobadas de los antecedentes y los 97 archivos con sufijo de página. El corte incluye los 34 [T22R](formularios/ampliaciones-traspaso-22.md#diseño-aprobado-del-traspaso-22) y los 12 [CM1–CM6](formularios/26-carpetas.md) aprobados el 16/12. Los 32 T22 originales pasan a referencias. SQL sigue sujeto a K0. V5 y V6 requieren revisión y aprobación propias. Los recuentos incluyen material auxiliar. Una pantalla puede tener dos tableros, varias rutas, estados, hojas y diálogos. Para estimar esfuerzo contar tareas por acceso tras el cruce, nunca multiplicar el total por cuatro marcas.

| Tanda | Tableros de partida | Entrega de Diseño y prueba principal |
| --- | ---: | --- |
| V0 · Aprobada | 2 | Alta de Suscribirme con sus ocho vistas. Mantener O07 separado. Verificar en K0 la viabilidad del checkout y en F4 la experiencia real. |
| V1 · Aprobada | 24 | Las otras doce parejas MS. Probar contratación, continuidad, gestión comercial y avisos según las cuatro entregas de abajo. |
| V2A · Aprobada | 16 | Usuarios, roles, cuentas y operadores. Ocho parejas de vistas con dos recorridos de 42 pasos. |
| V2B · Aprobada | 32 | Empresas y Organizaciones. Dieciséis parejas y dos recorridos de 82 pasos. |
| V2C · Aprobada | 32 | Configuración, correo, página pública y auditorías. Dos recorridos de 92 pasos. |
| V2D · Aprobada | 48 | Configuración global, recuperaciones y documentos legales. Dos recorridos de 128 pasos. |
| V2E · Aprobada | 48 | Inicio, navegación, avisos y tareas. Dos recorridos de 128 pasos. |
| V2F · Aprobada | 64 | WhatsApp de Plataforma. Dos recorridos de 178 pasos. |
| V2G · Aprobada | 80 | Asistente y Campana. Dos recorridos de 229 pasos. |
| V3A · Aprobada | 112 | WhatsApp de Organización, Mensajes personales, acciones y reportes del Asistente, decisiones 321 y 323. Dos recorridos de 333 pasos. |
| V3B · Aprobada | 28 | Notificaciones N1–N3. Dos recorridos de 320 pasos. |
| V3C · Aprobada | 42 | Notificaciones N4–N6. Dos recorridos de 475 pasos. |
| V3D · Aprobada | 24 | Notificaciones N7–N9. Dos recorridos de 282 pasos. |
| V3E · Aprobada | 28 | Notificaciones N10–N12. Dos recorridos de 341 pasos. Los cuatro recorridos transversales reutilizan los estados aprobados. |
| V3F · Aprobada | 36 | Soporte S1–S7. Dos recorridos de 279 pasos, dos de 39 y cuatro de 36. Mantener las preferencias por recurso y canal al cruzar D4 con N8. |
| V3G · Consolidada | 0 | Reutiliza las fuentes de MS, V2 y V1E. [Dos recorridos de 15 pasos](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/ca3ef15f04875c4c2e275d35694cd5187995ee8e/docs/design/estudio/V1E-Sistema/pruebas.md#consolidación-v3g). Sin nuevas parejas. |
| V4 · Cerrada en diseño | 272 | [97 tareas de diseño](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e9420af0bcd01fb9027b9c428813fae1bcd069b/docs/design/estudio/inventario-v4.md). Formularios, carpetas de E26 y biblioteca de Plataforma, decisiones 317/320/324. Separar diseño y publicación, carga y aprobación, resultados y archivos. Probar una planilla densa, un catálogo extenso y un documento en teléfono. Mantener la salida PDF y el diseño de documentos independientes. |
| V4F · Aprobada | 0 | [Acciones compactas y estados](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/8bbef3a9d2cafaebf6989360003a9cfdf74fb786/docs/design/estudio/V1E-Sistema/pruebas.md#consolidación-v4f). Se completan el control por revisión y los recorridos de 405 parejas. |
| V5 · Inventariada | 44 | [Distribución por tarea y acceso](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9e67e0b6bf3c85700eb3c4b2b120b696a9496a67/docs/design/estudio/inventario-v5.md). A aprobada. B en revisión. C a E pendientes. Probar invitación, sesión vencida, cambio de acceso, página pública y regreso. Evitar que la identidad de la organización pública reemplace la marca elegida para el panel. |
| V6 · Pendiente | 95 | Segunda parte de la base, bases externas, MCP, proveedores y decisiones 318/322. Comparar conexión, revisión de permisos, vigencia y revocación. Probar conector ausente, permiso retirado y secreto oculto. |
| IA · Propuesta independiente | 184 | 92 parejas y dieciocho recorridos de IA por empresa. Se incluyen en el inventario sin cambiar las aprobaciones previas ni incorporarlas a V3C. |
| Control transversal | 28 | Pareja de V1E, criterios, índices, mapas y textos. Ajustar referencias únicamente después de la aprobación de cada familia. |
| Referencias | 411 | Catorce antecedentes de V2A, ocho de V2B, dieciséis de V2C, seis de V2D, trece de V2E, catorce de V2F, dieciséis de V2G, 74 de V3A, 28 de V3B, 42 de V3C, 24 de V3D, 28 de V3E, 36 de V3F, archivo, fuente histórica de Módulos y T22 original. Preservar para comparación. Excluir de la cola de rediseño. |

El orden sirve para preparar diseños. La [hoja de ruta](2026-09-27-plan-de-desarrollo.md) conserva las dependencias de implementación. Cuando una etapa vaya a programarse antes de su tanda, revisar sus pantallas en ese momento o mantener el diseño vigente. Ninguna tanda visual obliga a desplegar un módulo futuro.

### V1 · Entregas aprobadas

| Grupo | Parejas del Estudio, con su prefijo móvil M- | Qué comparar y qué puede impedir la aprobación |
| --- | --- | --- |
| 1A · Aprobada | 01 `MS-Modulos`, 03 `MS-Pedir`, 04 `MS-Confirmar` | Conectar con 02. Distinguir uso actual, origen y posibilidad de contratar. Mantener acciones de fila en el menú. Revisar solicitud pendiente y retirada de oferta. Mostrar consecuencia y fecha antes de probar o cancelar. Comprobar prueba y cortesía superpuestas. |
| 1B · Aprobada | 05 `MS-Exportar`, 10 `MS-Suscripciones`, 11 `MS-Organizacion` | Separar derecho, deuda y datos. Progreso de exportación y vencimiento sin enlace prematuro. En Plataforma, localizar el contrato y volver a la lista conservando filtros. Mostrar organización suspendida o cerrada. |
| 1C · Aprobada | 06 `MS-Catalogo`, 07 `MS-Ficha`, 08 `MS-Precio`, 09 `MS-Pedidos` | Conservar comparación tabular, estado de publicación, precio actual y futuro y vigencia por cuota. Validar advertencia de 08, conflicto de versión, aprobar o rechazar con motivo. |
| 1D · Aprobada | 12 `MS-Configuracion`, 13 `MS-Mensajes` | Probar ayuda de cada plazo sin cubrir el siguiente, conexión protegida y bloqueo de Real. Revisar contexto y enlaces de ocho correos y seis plantillas en su medio, sin enviar mensajes. |

Por cada grupo, mostrar la fuente y la propuesta con el mismo dato y estado. En la primera entrega, usar a Lucía de Grupo Delta con y sin `modules.manage`. Mostrar el paso de 01 a 02, la salida y el regreso. Repetir con un módulo que requiere pedido y otro que permite prueba. No confundir aprobación de un pedido con autorización de cobro.

## Decisiones de diseño por tarea

| Tarea | Composición a ensayar | Restricción que se conserva |
| --- | --- | --- |
| Revisar y decidir | Un dato dominante con unidad, alcance y vigencia. Condiciones junto a la acción. En teléfono, una columna y orden natural. | Sin casillas premarcadas. Un dato modificado invalida la aceptación. Confirmación destructiva separada y motivo accesible. |
| Comparar una colección | Filtros, tabla, orden y paginación. Destacar el dato que desambigua la fila. En celular, priorizar la identificación y usar la hoja de acciones existente. | Preservar densidad cuando se comparan muchas filas, una celda por dato, acciones y estado de consulta en URL. |
| Leer una ficha | Agrupar por significado. Usar lista con iconos para prestaciones, pasos para una secuencia y comparación para dos versiones. | Mantener `DetailGrid` para atributos homogéneos. Conservar valores vacíos, unidades y datos que la persona necesita copiar. |
| Editar | Agrupar campos por decisión, etiquetas visibles, validación junto al campo, acción principal inequívoca. | Mantener borrador, foco, permisos, salida sin guardar, respuesta 409 y reintento. Nunca perder el trabajo por un cambio de marca. |
| Conversar o delegar | Priorizar contenido, destinatario, alcance y resultado. Mostrar la diferencia entre propuesta, confirmación y operación terminada. | Ocultar datos ajenos también en enlaces y vistas previas. El Asistente y MCP no ganan acciones ni acceso a pagos por rediseñar una pantalla. |
| Seguir una tarea | Mostrar etapa actual, próximo paso y quién debe actuar. Separar demora, error recuperable y resultado incierto. | Recuperar por identidad al volver. Conservar el mecanismo existente de avisos y actualización. Sin reenvío automático, consultas periódicas ni efectos duplicados. |

### Marco y cuatro marcas

Trabajar con los tokens y logos vigentes del front. Compartir estructura y semántica entre Genérico, Nexobyte, Tower Travel y Del Sud. Revisar lateral, encabezado, dos paneles, selección, foco, botones, contraste y estados semánticos. Del Sud conserva cabecera azul y lateral claro. En Genérico comprobar Portal, en Nexobyte la legibilidad del verde y en Tower Travel el contraste entre acento y acción. No comunicar estado solo con color. Evitar copiar colores fijos de la maqueta al producto.

Consultar en el front `docs/rules/pantallas-y-ui.md`, `docs/rules/responsive.md`, `docs/architecture/tema.md`, los ocho Criterio y las trece preguntas de `docs/design/lienzo/README.md`. Mantener `Page`, `Surface`, `FilterBar`, `DataTable`, `Pagination` y controles de selección mientras resuelvan la tarea. La composición especial de Suscribirme está aprobada para esa decisión. Para elevarla a regla común, presentar antes dos tareas distintas, verificar que comparten estructura y conducta y registrar el alcance de la excepción. Evitar un rediseño global por CSS.

## Trabajo de cada tanda

1. **Diseño e inventario.** Cruzar manifiestos, recorridos, rutas y componentes de `src/areas`, `src/modules`, `src/auth`, `src/layouts` y `src/shared`. Registrar una fila por acceso y tarea. Identificar diálogos sin URL, vistas sin tablero, duplicados, móviles con nombre alternativo y módulos retirables. Clasificar cada fila como conservar, ajustar, rediseñar o referencia, con motivo. Descubrir un hueco agrega una fila.
2. **Contrato funcional.** Tomar de la feature o spec quién ve cada dato, permiso, lectura, validación, cambio de estado y regreso. Vincular los casos existentes. Sin cambios de API, permisos, eventos, IA o datos por defecto. Cuando la propuesta afecte una operación, detener esa parte y resolver la decisión con contrato, prueba y responsable antes de promoverla.
3. **Propuesta aislada.** Reutilizar el antecedente más cercano, crear la pareja en el Estudio con ID libre y anotar la fuente. Una composición por tarea, sin bifurcar cuatro copias. Conservar navegación, estados, acciones accesibles y datos ficticios. Mostrar la misma tarea con un caso breve y otro extremo.
4. **Revisión adversarial.** Probar entrada directa, volver, recargar, doble toque, revocación de permiso, cambio de organización y versión vencida. Revisar carga, vacío inicial, búsqueda vacía, 403/404 según contrato, 409, 429, desconexión y recuperación donde correspondan. Comprobar que los datos dejan de verse al perder acceso y que ninguna ayuda cubre la acción o la advertencia.
5. **Decisión.** Presentar el antes y el después por pareja y marca, más los estados corregidos. Registrar aprobado, pendiente o requiere ajuste con ID, marca, tamaño, estado y decisión humana en la spec. Una observación local del Estudio no transfiere una aprobación. Reabrir solo las vistas afectadas por una corrección, incluyendo consumidoras de una pieza común.
6. **Promoción documental.** Versionar fuente, manifiesto y ambos recorridos, conservar la referencia anterior, enlazar la decisión desde la ficha, actualizar el plan y la documentación de Mintlify que corresponda. El manual operativo cambia cuando exista la función. Dejar la implementación para la etapa autorizada.
7. **Implementación posterior.** Tras autorización, resolver primero el contrato y luego adaptar el front por familia, con prueba dirigida, tipos y lint. Cambios aditivos para convivir con vistas anteriores. Migrar una pareja antes de ampliar a otras. Comprobar consumidores, cuatro marcas y módulos ausentes antes de retirar una pieza. Si hay regresión, mantener la composición anterior de esa tarea y preservar su estado y contrato.

## Criterios de salida

- En cada decisión mostrar las ocho combinaciones de 1440 × 900 y 390 × 844. A 768 y 320 redistribuir el contenido, evitando desbordes de página, recortes y pérdida de acciones. Probar teclado virtual, zoom, foco visible, orden de tabulación, retorno de diálogo, lector de pantalla y áreas táctiles de 44 px. Textos largos en español e inglés, fechas y moneda regionales.
- Comparar la misma tarea con el punto de partida. Registrar pasos hasta el objetivo, errores de interpretación y datos ocultos. En contratación la persona debe poder identificar importe de hoy, primer cargo, aumento y cómo salir antes de aceptar. En una tabla debe poder comparar, abrir y volver sin perder filtros. Resolver diferencias de alcance, riesgos de cobro, aislamiento o accesibilidad antes de aprobar.
- En cada lote contar tareas inventariadas, conservadas con motivo, rediseñadas, pendientes y sin par. No cerrar con una ruta o un acceso sin clasificar. La aprobación visual queda separada del estado implementado y de la verificación en aplicación.
- Para la futura verificación técnica medir consultas por interacción, tamaño de listas y tiempos con los mismos datos de referencia. No cargar el total para dibujar tarjetas. Comprobar reposo sin sondeo y recuperación en otra réplica cuando la tarea tiene efectos. La evidencia de maqueta cubre solo la interacción simulada.

### Ficha mínima para cada revisión

| Acceso y tarea | Fuente y variante | Estado a comprobar | Decisión y cobertura | Próximo responsable |
| --- | --- | --- | --- | --- |
| Business · alta | MS-Suscribir y M-MS-Suscribir, 05–08 | Prueba, preaviso, salida, pendiente y vencimiento | Combinación aprobada en las cuatro marcas y ambos tamaños. Checkout simulado | K0/K1 y F4 cuando corresponda |
| Business · elegir módulo | MS-Modulos y M-MS-Modulos, 01–04 | Oferta retirada, múltiples derechos y consulta autorizada | [V1A aprobada](2026-12-16-modulos-diseno.md#v1a-aprobada) en cuatro marcas y ambos tamaños | Implementación futura |
| Business · solicitar y confirmar | MS-Pedir y MS-Confirmar con sus pares móviles | Pedido, prueba, baja y contrato vigente | [V1A aprobada](2026-12-16-modulos-diseno.md#v1a-aprobada) en cuatro marcas y ambos tamaños | Implementación futura |
| Business · exportar | MS-Exportar con su par móvil, 16–19 | Titular, plazo, preparación, reemplazo, borrado y reactivación | [V1B aprobada](2026-12-16-modulos-diseno.md#v1b-aprobada) en cuatro marcas y ambos tamaños | Implementación futura |
| Plataforma · revisar contratos | MS-Suscripciones con su par móvil, 29–32 | Filtros, cobro repetido, contracargo y devolución | [V1B aprobada](2026-12-16-modulos-diseno.md#v1b-aprobada) en cuatro marcas y ambos tamaños | Implementación futura |
| Plataforma · acceso y topes | MS-Organizacion con su par móvil, 33–35 | Orígenes, excepción vencida, suspensión y cierre | [V1B aprobada](2026-12-16-modulos-diseno.md#v1b-aprobada) en cuatro marcas y ambos tamaños | Implementación futura |
| Plataforma · catálogo y ficha | MS-Catalogo y MS-Ficha con sus pares móviles, 20–23 | Retiro, historial y cobertura | [V1C aprobada](2026-12-16-modulos-diseno.md#v1c-aprobada) en cuatro marcas y ambos tamaños | Implementación futura |
| Plataforma · precio y pedidos | MS-Precio y MS-Pedidos con sus pares móviles, 24–28 | Requisitos, advertencia simultánea, motivos y concurrencia | [V1C aprobada](2026-12-16-modulos-diseno.md#v1c-aprobada) en cuatro marcas y ambos tamaños | Implementación futura |
| Plataforma · configuración | MS-Configuracion con su par móvil, 36–38 | Cinco plazos, ayuda en contexto y bloqueo de Real | [V1D aprobada](2026-12-16-modulos-diseno.md#v1d-aprobada) en cuatro marcas y ambos tamaños | Implementación futura |
| Mensajes del sistema | MS-Mensajes con su par móvil, 39–56 | Destinatario, canal, vigencia y enlace seguro | [V1D aprobada](2026-12-16-modulos-diseno.md#v1d-aprobada) en cuatro marcas y ambos tamaños | Implementación futura |

**Ajuste móvil de V1A.** Las acciones de decisión pasan de 49 a 38 px visibles en la maqueta, con 44 px de alto interactivo y separación horizontal. El escritorio conserva 48 px. V1B, V1C y V1D conservan las mismas medidas. Mantener espacio para texto largo y crecimiento de la letra. Este criterio se evalúa por familia antes de aplicarlo al resto del sistema.

**[V1D aprobada](2026-12-16-modulos-diseno.md#v1d-aprobada).** Configuración cubre los pasos 36–38 y Mensajes los pasos 39–56. Los 18 ejemplos respetan ocho familias de correo y seis plantillas de WhatsApp. Baja y archivo disponible son exclusivos de correo. Conservar la ayuda por plazo, Prueba ante el bloqueo de Real y la revisión de permisos antes de entregar o abrir.

## V1E · Biblioteca de diseño

El [Estudio](2026-12-16-modulos-diseno.md#v1e-en-el-estudio) suma una pareja transversal. Los dos recorridos contienen 36 pasos cada uno. La [guía de V1E](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/b87cabd0115eccae61b1b2a61e75869825de1d70/docs/design/estudio/V1E-Sistema/guia.md) explica qué tomar de las 13 parejas MS y qué debe resolver cada área. La [skill de Diseño](../../.agents/skills/diseno-multitenant/SKILL.md) integra la selección de patrones y la [matriz de pruebas](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/b87cabd0115eccae61b1b2a61e75869825de1d70/docs/design/estudio/V1E-Sistema/pruebas.md). En el front rigen las fichas de pantallas, adaptación y tema, junto a Criterio y las trece preguntas.

| Capítulos | Tarea de diseño | Control previo a extender |
| --- | --- | --- |
| 01–02 | Marca, marco, acciones y ayuda | Misma tarea en las cuatro marcas. Selección, foco y retorno distinguibles. El blanco móvil se conserva aunque se compacte la altura visible |
| 03–04 | Listas, filtros, fichas y valores | Comparar columnas en escritorio y reconocer la entidad en una ficha móvil. Volver a la fila correcta. Separar dato, unidad, vigencia y origen |
| 05–06 | Editar y consentir | Error próximo, versión y recuperación de borrador. Explicar efecto e importe antes de decidir. Evitar la repetición ante resultado incierto |
| 07–08 | Seguir una operación y conectar servicios | Titular, estado, vencimiento y salida. Identidad de la cuenta sin secretos. No insinuar que una conexión habilita todas las operaciones |
| 09–10 | Comunicación, acceso y decisión | Separar contenido, destinatario y canal. Validar el alcance de Persona, Organización y Plataforma. Diferenciar una propuesta asistida de la autorización humana |
| 11–12 | Recuperar y entregar | Probar fallos y acceso revocado. Identificar el estado exacto y las limitaciones de la prueba, con las ocho vistas por tarea |

**Alcance de la comprobación.** El catálogo y su prueba dirigida comprueban parejas, estados, enlaces y recorridos. En la biblioteca se observaron los 12 capítulos en escritorio y celular para cada marca, con controles adicionales a 768 y 320 alternando marcas. El cambio de ancho no simula por sí solo teclado virtual, lector de pantalla ni cobertura bilingüe. La galería de la aplicación y las pruebas de integración quedan para la etapa funcional.

## V2A aprobada

El 16/12/2026 el usuario aprobó [las ocho parejas de accesos y sus 34 casos adicionales](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/b87cabd0115eccae61b1b2a61e75869825de1d70/docs/design/estudio/V2A-Accesos/README.md) en Genérico, Nexobyte, Tower Travel y Del Sud para escritorio y celular. Desde el front, `node scripts/estudio-diseno/servidor.mjs 4202`. Abrir [escritorio](http://127.0.0.1:4202/?tablero=V2A-Usuarios&marca=generico) o [celular](http://127.0.0.1:4202/?tablero=M-V2A-Usuarios&marca=generico). Los dos recorridos comienzan por las ocho vistas y continúan con las situaciones independientes de las mismas tareas.

| Pasos | Pareja con prefijo móvil M- | Qué conservar |
| --- | --- | --- |
| 01–02 | V2A-Usuarios y V2A-Usuario | Búsqueda y retorno. Estado, entrega y vencimiento separados. Distinguir roles generales y de empresa y proteger al último dueño. |
| 03–04 | V2A-Roles y V2A-Rol | Alcance, cantidad de usuarios e inclusiones. En celular una banda por área. Rol de sistema de consulta. |
| 05–06 | V2A-Cuentas y V2A-Operadores | Una lista con filtro. Diferenciar operador y cuenta personal. Sin nuevo recurso, ruta ni permiso. |
| 07–08 | V2A-Operador y V2A-Permisos | Asignación individual, motivo, versión, delegación y confirmación de identidad. El operador no se modifica a sí mismo. |
| 09–42 | Estados de las mismas parejas | Probar invitaciones, conflictos, retiro de permisos, últimos administradores, reintentos, borrado y restricción por acceso. |

La cabecera de marca, las acciones compactas y la matriz móvil se aplican a esta familia. Los tamaños de toque y las diferencias respecto de la aplicación se comprueban en la implementación. Mantener las versiones originales para comparar. La aprobación no altera [el contrato de Roles](../features/roles.md), [Usuarios](../features/organizaciones.md), [Cuentas](../features/plataforma-cuentas.md) ni [Operadores](../features/plataforma-operadores.md).

## V2B aprobada

El usuario aprobó el 16/12/2026 las [16 parejas de V2B](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/b87cabd0115eccae61b1b2a61e75869825de1d70/docs/design/estudio/V2B-Empresas/README.md) y sus 66 casos adicionales en Genérico, Nexobyte, Tower Travel y Del Sud. En el Estudio abrí [escritorio](http://127.0.0.1:4202/?tablero=V2B-Empresas&marca=generico) o [celular](http://127.0.0.1:4202/?tablero=M-V2B-Empresas&marca=generico) y elegí el recorrido V2B de 82 pasos. Los identificadores de Organización son `V2B-{Empresas,CrearEmpresa,EditarEmpresa,Miembros,AgregarMiembro,CambiarRoles,Roles,Rol}`. Los de Plataforma son `V2B-{Organizaciones,CrearOrganizacion,Historial,Duenos,Modulos,Dominio,Pagina,Integraciones}`. Anteponer `M-` para celular.

Se agrupan las siguientes dos familias del inventario. Los nombres `Empresas`, `Empresa`, `Organizaciones`, `Organizacion` y sus pares móviles identifican las fuentes vigentes. Las ocho fuentes previas se conservan como antecedentes. Los diálogos, pestañas y estados no agregan rutas.

| Pasos | Tarea | Control para la revisión |
| --- | --- | --- |
| 01–03 | Lista, alta y edición de empresas | Identificación fiscal del país, zona heredada, baja sin pérdida de datos y edición concurrente. |
| 04–06 | Miembros, incorporación y roles | Candidatos activos con correo protegido. Delegación por empresa, invitaciones y último administrador. Separar baja de empresa, de miembro y de la organización. |
| 07–08 | Roles propios y editor | Reutilizar V2A. No atribuir un rol de toda la organización a una empresa ni ofrecer modificación de un rol de sistema. |
| 09–10 | Listado y alta de organizaciones | Solo organizaciones Business. Distinguir alta por autoservicio de creación por Plataforma, primera empresa y dueño invitado. |
| 11–12 | Historial y dueños | Mostrar cuándo se pidió el alta, cambios y responsables. Las transiciones se permiten según estado, motivo y versión. La organización activa primero se suspende. |
| 13–15 | Módulos, dominio y página pública | Respetar vigencias, política de clave del Asistente y límites entre moderar y publicar. La concesión manual no edita contratos. Conservar la decisión de MS para el alcance comercial futuro. |
| 16 | Integraciones a pedido | Pestaña aportada por el módulo. Lectura y gestión separadas, secretos protegidos, revocación y módulo apagado. |

Al contrastar con [Empresas](../features/organizaciones.md) y [Organizaciones de Plataforma](../features/plataforma-organizaciones.md), comprobar la distinción entre la proyección global y el acceso privado auditado. Conservar el motivo interno fuera de los avisos. La maqueta no prueba aislamiento, sesiones, DNS, reintentos, entrega de secretos, lectores de pantalla ni equivalencia entre idiomas. Esos controles siguen en la etapa funcional.

## V2C aprobada

El usuario aprobó el 16/12/2026 las [16 parejas de V2C](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/b87cabd0115eccae61b1b2a61e75869825de1d70/docs/design/estudio/V2C-Configuracion/README.md) y sus 76 situaciones adicionales en Genérico, Nexobyte, Tower Travel y Del Sud. En el Estudio abrí [escritorio](http://127.0.0.1:4202/?tablero=V2C-Configuracion&marca=generico) o [celular](http://127.0.0.1:4202/?tablero=M-V2C-Configuracion&marca=generico). Los recorridos `v2c-escritorio` y `v2c-telefono` incluyen 92 pasos cada uno.

Para los pasos 01–08 usá `V2C-{Configuracion,AgregarDominio,VerificarDominio,QuitarDominio,Pagina,VistaPrevia,Publicada,Despublicar}`. Para 09–16 usá `V2C-{Auditoria,Filtros,Cambio,Accion,Seguridad,FiltrosSeguridad,Evento,Ingreso}`. En celular anteponé `M-`. Las 16 fuentes anteriores quedan de referencia. La aprobación es visual y conserva las rutas y permisos vigentes.

| Pasos | Pareja o antecedente, con M- cuando existe | Permiso, componente y resultado a contrastar |
| --- | --- | --- |
| 01 | Configuracion | `settings.read` o gestión con `settings.manage` en `SettingsPage`. Separar nombre y preferencias regionales de los dominios. Catálogos de referencia, versión, recuperación y lectura sin acciones. |
| 02–04 | Configuracion-Dominio, Configuracion-Verificar, Configuracion-Quitar | `settings.manage`. `AddDomainDialog` y diálogos de la sección. Distinguir duplicado, TXT ausente y DNS inaccesible. Verificar incluye métodos existentes y futuros. Quitar detiene únicamente las asociaciones nuevas. |
| 05–06 | Pagina-Org, Borrador y Vista previa | `publicpage.manage` en `PublicPagePage`. Nombre, logo, dirección, descripción y contacto. El borrador privado y la vista del visitante conservan identidades distintas. |
| 07–08 | Pagina-Org, Pagina-Org-Despublicar y la ficha móvil publicada | El mismo permiso. El interruptor actúa sobre la versión guardada. Mantener lo editado al responder la aplicación. Confirmar el retiro, distinguir el bloqueo por Plataforma y explicar cómo se levanta. |
| 09–12 | Auditoria-Org y M-Auditoria-Org con detalle | `audit.read` en `AuditPage`. Fecha de la organización, período, tema, autor, cursor, retorno y cambios con campos autorizados. Plataforma figura sin responsable interno, motivo ni IP. |
| 13–16 | Auditoria-Plat, M-Auditoria-Plat y M-Auditoria-Plat-Detalle | `platform.audit.read` en `SecurityAuditPage`. Zona del operador, tipo, organización, búsqueda y cursor. Un evento permite motivo e IP parcial. Un ingreso no aporta IP. Las opciones de organización no dan acceso privado. |

Comparar 12 y 15 sobre la misma aprobación. En 05–08 el subdominio de la página y el dominio de correo de 02–04 son independientes. Contrastar con [Organizaciones](../features/organizaciones.md#configuración-y-dominios-de-correo) y [Auditoría de seguridad](../features/plataforma-legales-y-auditoria.md#auditoría-de-seguridad). Aplican V1E 03–08 y 10–12. En celular, filtros en hoja, edición desplazable, acción de guardado compacta y detalle con regreso al contexto. La propuesta usa datos de muestra, no accede al DNS ni persiste cambios. Quedan para implementación las pruebas de autorización efectiva, solicitudes, disponibilidad, traducción, tecnologías de asistencia y concurrencia. V2D trata la administración global por separado.

## V2D aprobada

El 16/12/2026 se aprobaron las [24 parejas y 104 situaciones](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/b87cabd0115eccae61b1b2a61e75869825de1d70/docs/design/estudio/V2D-Plataforma/README.md) de [administración global](2026-12-16-administracion-global-diseno.md) para las cuatro marcas. En el Estudio abrí [escritorio](http://127.0.0.1:4202/?tablero=V2D-Registro&marca=generico) o [celular](http://127.0.0.1:4202/?tablero=M-V2D-Registro&marca=generico). Configuración ocupa 01–12, Recuperaciones 13–20 y Documentos legales 21–24. Los pasos 25–128 son situaciones independientes. Las seis fuentes previas se conservan. El ingreso y la aceptación de la persona siguen en V5.

## V2E aprobada

El 16/12/2026 se aprobaron las [24 parejas y 104 situaciones](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/b87cabd0115eccae61b1b2a61e75869825de1d70/docs/design/estudio/V2E-Inicio/README.md) de [Inicio, navegación y tareas](2026-12-16-inicio-navegacion-tareas-diseno.md). Los pasos 09–11 incluyen pendientes autorizados de organizaciones y recuperaciones en el Inicio móvil de Plataforma. Abrí [escritorio](http://127.0.0.1:4202/?tablero=V2E-Plataforma&marca=generico) o [celular](http://127.0.0.1:4202/?tablero=M-V2E-Plataforma&marca=generico). La implementación y el contrato de tareas de E10 siguen pendientes.

## V2F aprobada

El 16/12/2026 se aprobaron las [32 parejas y 146 situaciones](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/b87cabd0115eccae61b1b2a61e75869825de1d70/docs/design/estudio/V2F-WhatsApp/README.md) de [WhatsApp de Plataforma](2026-12-16-whatsapp-plataforma-diseno.md) en las cuatro marcas. Se confirma el número antes de reemplazarlo en 15, se previsualiza la plantilla de Utilidad con ejemplos en 27 y se consulta el contenido de sistema por idioma en 32. Abrí [escritorio](http://127.0.0.1:4202/?tablero=V2F-Reemplazar&marca=generico) o [celular](http://127.0.0.1:4202/?tablero=M-V2F-Reemplazar&marca=generico). Se conservan los catorce antecedentes. Configuración global pertenece a V2D y atención propia de cada organización a V3.

## V2G aprobada

El 16/12/2026 se aprobaron las [40 parejas y 189 situaciones](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/b87cabd0115eccae61b1b2a61e75869825de1d70/docs/design/estudio/V2G-Asistente/README.md) de [Asistente y Campana](2026-12-16-asistente-campana-diseno.md) en escritorio y celular con Genérico, Nexobyte, Tower Travel y Del Sud. Abrí [escritorio](http://127.0.0.1:4202/?tablero=V2G-Inicio&marca=generico) o [celular](http://127.0.0.1:4202/?tablero=M-V2G-Inicio&marca=generico). Se conservan las dieciséis fuentes. No se habilitan acciones de IA ni se adelanta la bandeja de Notificaciones.

## Cierre visual de V2

Las siete entregas suman 160 parejas de lienzos aprobados, 320 tableros y 14 recorridos. En cada dispositivo hay 879 pasos entre los siete recorridos, con 160 pasos principales y 719 situaciones. Los programas de prueba de cada etapa deben contrastar los componentes reales, traducciones, teclado y lector, privacidad, permisos, errores y concurrencia. Conservar las fuentes anteriores como registro de las diferencias. Este cierre corresponde al diseño y no sustituye la verificación de ninguna etapa de programación.

## V3A aprobada

[WhatsApp, Mensajes y Asistente](2026-12-17-whatsapp-organizacion-mensajes-diseno.md) abre V3 con 56 pasos y 277 situaciones en las cuatro marcas y los dos tamaños. El recorte de trabajo cubre los 55 tableros de WhatsApp, 13 del Asistente y seis de 321 y 323. Incluye Mensajes personales en su acceso, la configuración vigente de conservación y sesiones y el regreso a la tarea de origen. El 17/12/2026 se aprobó la presentación de las [56 parejas y 277 situaciones](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/b87cabd0115eccae61b1b2a61e75869825de1d70/docs/design/estudio/V3A-WhatsApp/README.md). Abrí [escritorio](http://127.0.0.1:4202/?tablero=V3A-Clientes&marca=generico) o [celular](http://127.0.0.1:4202/?tablero=M-V3A-Clientes&marca=generico) con el Estudio activo en ese puerto. Las 74 fuentes anteriores quedan disponibles para comparar. Se conserva el alcance del traspaso 22.

## V3B aprobada

[Notificaciones N1 a N3](2026-12-17-notificaciones-n1-n3-diseno.md) cubre 01–03 para historial y acceso, 04–09 para recordatorios, reglas y agenda y 10–14 para correo, diagnóstico, conciliación y remitentes. Son 14 pasos y 306 situaciones independientes en Genérico, Nexobyte, Tower Travel y Del Sud. Se conserva la corrección de 06 en el paso 118 de los dos recorridos. El 17/12/2026 se incorporaron las [14 parejas aprobadas](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4e24969db7befa02e90204ebdecc91e3a0eb398f/docs/design/estudio/V3B-Notificaciones/README.md) con dos recorridos de 320 pasos. Abrí el [Estudio de escritorio](http://127.0.0.1:4202/?tablero=V3B-Bandeja&marca=generico) o [de celular](http://127.0.0.1:4202/?tablero=M-V3B-Bandeja&marca=generico) si está iniciado en ese puerto. Las fuentes históricas siguen disponibles para el seguimiento original.

## V3C aprobada

[Notificaciones N4 a N6](2026-12-17-notificaciones-n4-n6-diseno.md) cubre políticas, plantillas, aprobaciones y ensayos en 15–22, comunicados institucionales en 23–27 y públicos, campañas, consentimientos y remitentes en 28–35. Son 21 parejas y 454 situaciones adicionales en el visor de revisión. Las fuentes de las [61 parejas aprobadas](2026-12-15-notificaciones-diseno.md) permanecen en el Estudio. El 17/12/2026 se incorporaron las [21 parejas aprobadas](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2fbb7b6065d546d8952217965c9a2be0b0ae2e56/docs/design/estudio/V3C-Notificaciones/README.md) en las cuatro marcas. Abrí el [Estudio de escritorio](http://127.0.0.1:4202/?tablero=V3C-Politicas&marca=generico) o [de celular](http://127.0.0.1:4202/?tablero=M-V3C-Politicas&marca=generico). Cada recorrido tiene 475 pasos. Los pasos 1–21 se corresponden con 15–35 y los restantes con los casos de la guía.

## V3D aprobada

[Notificaciones N7 a N9](2026-12-17-notificaciones-n7-n9-diseno.md) cubre WhatsApp en 36–38, secuencias, horarios, empresa y seguimiento en 39–44 y Asistente, mandato y ejecución en 45–47. Son 12 parejas y 270 situaciones adicionales en cuatro marcas. El 17/12/2026 se incorporaron las [12 parejas aprobadas](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/1ee966e13ddaeb6496f835d62274a78fc01f605d/docs/design/estudio/V3D-Notificaciones/README.md) en las cuatro marcas. Abrí el [Estudio de escritorio](http://127.0.0.1:4202/?tablero=V3D-WhatsApp&marca=generico) o [de celular](http://127.0.0.1:4202/?tablero=M-V3D-WhatsApp&marca=generico). Cada recorrido tiene 282 pasos. El paso 122 conserva la hora repetida de 41. El [contrato de N8](formularios/n8-secuencias.md#seguimiento-por-canal) precisa el canal opcional de 44.

## V3E aprobada

[Notificaciones N10 a N12](2026-12-17-notificaciones-n10-n12-diseno.md) reúne las últimas 14 parejas de Notificaciones. Fuentes externas en 48–51, canales, dispositivos y avisos en 52–57, resultados, operación y recuperación en 58–61. Los 327 casos adicionales permiten contrastar cobertura parcial, entrega incierta, supresión de grupos pequeños, evidencia tardía y reapertura limitada. El [Estudio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9d73224b5e68d1e47ff35614c670f85aae7cb7f2/docs/design/estudio/notificaciones.md) reúne las 61 parejas aprobadas y siete circuitos de [revisión transversal](2026-12-17-notificaciones-revision-transversal.md). Se conservan las correcciones de 06 y 41. Soporte se evalúa por separado.

## V3F aprobada

[Soporte S1 a S7](2026-12-17-soporte-v3f-diseno.md) presenta las 18 parejas en cuatro marcas y dos idiomas. Incluye los 36 pasos de contraste por idioma y dispositivo, 279 situaciones y 39 pasos dedicados a las integraciones. Comparar especialmente 04–06, 12 y 16–18. [V3F](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/92d8f23fe37a5193783a39699a02937bd1f97d7e/docs/design/estudio/V3F-Soporte/README.md) reemplaza en presentación a SO, que se conserva como referencia.

## Cierre de V3 y revisión transversal

V3 agrupa 135 parejas. Con las 13 de MS y las 160 de V2 se llega a 308. [Revisión, riesgos y preparación de V4–V6](2026-12-17-modernizacion-revision-transversal.md) · [Doce circuitos del Estudio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/ca3ef15f04875c4c2e275d35694cd5187995ee8e/docs/design/estudio/revision-transversal.md).

## Consolidación V3G

En [MS 02](2026-12-16-modulos-diseno.md#suscribirme-combinado) ambos tamaños tienen 20 opciones. Los pasos 02 y 03 distinguen el regreso pendiente del alta efectiva. Los pasos 05 a 07 distinguen edición, espera y rechazo del reemplazo de tarjeta. En 09 a 14 se conservan las dimensiones visibles de los seis controles de V2 y se amplía su zona táctil. Ver [matriz de pruebas](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/ca3ef15f04875c4c2e275d35694cd5187995ee8e/docs/design/estudio/V1E-Sistema/pruebas.md#consolidación-v3g). La confirmación del proveedor, la recuperación y la accesibilidad del producto se verifican al implementar.

## V5 por tarea y acceso

El [inventario definitivo](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9e67e0b6bf3c85700eb3c4b2b120b696a9496a67/docs/design/estudio/inventario-v5.md) asigna los 44 originales una vez. Hay 20 parejas por nombre, una portada con dos nombres y dos vistas exclusivas de teléfono. La planificación distingue 35 parejas y dos comparaciones con el menú y la campana de escritorio. Las 19 parejas aprobadas de A se agregan a las 405 de V0–V4 para un total de 424. Las cinco propuestas de B siguen fuera del conteo.

| Tanda | Orígenes | Unidades | Alcance y condición de salida |
| --- | ---: | ---: | --- |
| A · Aprobada | 10 | 19 | [Ingreso, registro y recuperación](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9e67e0b6bf3c85700eb3c4b2b120b696a9496a67/docs/design/estudio/inventario-v5.md#v5a). 172 escenas por tamaño en los cuatro diseños. |
| B · En revisión | 10 | 5 | [Invitación, consentimiento, enlaces y organización no disponible](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9e67e0b6bf3c85700eb3c4b2b120b696a9496a67/docs/design/estudio/inventario-v5.md#v5b). 60 situaciones por tamaño. |
| C | 16 | 9 | Inicio, cuenta, métodos, exportación, borrado, Asistente, Más y Campana personales. Aislar conversación y avisos entre accesos. |
| D | 8 | 4 | Portada, directorio, página pública y legales. Separar marcas, dominio principal y subdominio publicado. |
| E | 0 | 0 | Revisión cruzada sobre A–D. No sumar pantallas ni inferir autorización por un enlace. |

A01–A05 distinguen persona, empresa, código, retorno de Google y acceso restringido. A06–A08 son exclusivos del operador tras la identificación. A09 cubre las transiciones. A10–A11 crean cuenta personal y A12–A15 separan registro, verificación, organización y decisión de alta. En A16–A19 se recupera la [cuenta sin contraseña](../features/identidad.md). El contacto anterior identifica el caso. Se verifica el nuevo antes de presentar el pedido. El acuse deja pendiente la revisión de Plataforma. El respaldo del segundo factor tiene otra finalidad.

El 18/12/2026 se aprobaron las [19 parejas V5A-A01 a V5A-A19](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9e67e0b6bf3c85700eb3c4b2b120b696a9496a67/docs/design/estudio/V5A-Ingreso/README.md) de Genérico, Nexobyte, Tower Travel y Del Sud, con sus recorridos de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9e67e0b6bf3c85700eb3c4b2b120b696a9496a67/docs/design/recorridos/v5a-escritorio.json) y [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9e67e0b6bf3c85700eb3c4b2b120b696a9496a67/docs/design/recorridos/v5a-telefono.json). El prefijo M- identifica el celular. El alcance incluye los estados de ingreso, sesión, registro y recuperación que figuran en cada fuente.

V5B se presenta por separado. B01 distingue las invitaciones por enlace y por ingreso con [código del contacto invitado](../decisions/0047-el-ingreso-acepta-la-invitacion.md). B02 exige versiones pendientes vigentes. B03 y B04 confirman el perfil antes de volver a un destino interno permitido. B05 conserva Salir aunque no quede otro perfil habilitado. Comparar el destinatario equivocado, el cambio simultáneo de versión, la elección de una segunda organización tras un error, la membresía revocada y la ausencia de espacio personal. La foto sin lema en el panel legal es una propuesta visual. No se habilitan proveedores ni se modifican políticas de acceso. Las maquetas ilustran límites, errores y esperas. La etapa de producto tendrá que probar expiración, doble envío, revocación, inicio de sesión, dispositivos y accesibilidad con las integraciones reales autorizadas.

## Consolidación V4F

El 18/12/2026 se actualizaron los controles móviles de [77 tareas](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/8bbef3a9d2cafaebf6989360003a9cfdf74fb786/docs/design/estudio/revision-transversal.md#control-transversal-de-presentación) en los lienzos, conservando el tamaño visible compacto. En Registro de Plataforma, cuando se forman dos filas, hay 8 px de separación. Para probar el mismo acceso en Genérico, Nexobyte, Tower Travel y Del Sud usar las guías de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/8bbef3a9d2cafaebf6989360003a9cfdf74fb786/docs/design/recorridos/v4f-tacto-escritorio.json) y [teléfono](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/8bbef3a9d2cafaebf6989360003a9cfdf74fb786/docs/design/recorridos/v4f-tacto-telefono.json). La [biblioteca](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/8bbef3a9d2cafaebf6989360003a9cfdf74fb786/docs/design/estudio/V1E-Sistema/pruebas.md#consolidación-v4f) conserva doce capítulos. Los manifiestos identifican las dos revisiones de las 405 tareas. Las aprobaciones de producto se conservan por familia y los comentarios siguen siendo locales.

En implementación revisar el área de 44 × 44 px con sus vecinos, las filas al cambiar de ancho y los botones del pie y de los diálogos. Mantener las condiciones de acceso de cada tarea. La aplicación aún requiere implementación y pruebas con usuarios autorizados, teclado y dispositivos físicos.

## V4 por tarea y acceso

**Aprobación del 17/12/2026.** [V4A](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/da83aa32a50bf22b327a7ab51447b72aa57e960f/docs/design/estudio/V4A-Formularios/README.md) consolida 74 antecedentes en 23 parejas de Organización. Total acumulado de 331 parejas modernizadas con V0–V3. Genérico, Nexobyte, Tower Travel y Del Sud. Los recorridos de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/da83aa32a50bf22b327a7ab51447b72aa57e960f/docs/design/recorridos/v4a-escritorio.json) y [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/da83aa32a50bf22b327a7ab51447b72aa57e960f/docs/design/recorridos/v4a-telefono.json) agrupan 180 casos por dispositivo. El [manifiesto](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/da83aa32a50bf22b327a7ab51447b72aa57e960f/docs/design/estudio/V4A-Formularios/canvas.json) fija revisiones y controles. Mantener los originales como comparación. A13 integra la importación en Opciones y A19 la carpeta de destino en la copia. Sin habilitación de código.

**Aprobación del 17/12/2026.** [V4B](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/43dcafcd5f74151b3bb38a9feb4c5ef48e696426/docs/design/estudio/V4B-Editor/README.md) consolida 58 antecedentes en 21 parejas. Son 44 de 97 tareas aprobadas en V4 y 352 parejas desde V0. El [manifiesto](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/43dcafcd5f74151b3bb38a9feb4c5ef48e696426/docs/design/estudio/V4B-Editor/canvas.json) fija los controles. [Escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/43dcafcd5f74151b3bb38a9feb4c5ef48e696426/docs/design/recorridos/v4b-escritorio.json) y [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/43dcafcd5f74151b3bb38a9feb4c5ef48e696426/docs/design/recorridos/v4b-telefono.json) reúnen 218 casos por dispositivo para las cuatro marcas. B03, B09, B19 y B21 integran las acciones en la ficha móvil. B12 contrapone el pedido externo y el borrador autorizado.

**Aprobación del 17/12/2026.** [V4C](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f65db7a9b1bdab752dec1bfaa4ec012a49741143/docs/design/estudio/V4C-Carga/README.md) consolida 54 antecedentes en 24 parejas. Son 68 de 97 tareas aprobadas en V4 y 376 parejas desde V0. El [manifiesto](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f65db7a9b1bdab752dec1bfaa4ec012a49741143/docs/design/estudio/V4C-Carga/canvas.json) fija las revisiones. [Escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f65db7a9b1bdab752dec1bfaa4ec012a49741143/docs/design/recorridos/v4c-escritorio.json) y [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f65db7a9b1bdab752dec1bfaa4ec012a49741143/docs/design/recorridos/v4c-telefono.json) recorren 257 casos cada uno en las cuatro marcas. C12 representa WhatsApp en teléfono y el contexto autorizado de Internos en escritorio. C14 y C15 se integran al hilo móvil y C17–C19 a la ficha del asistente. Se conservan 317, la prioridad humana y los alcances de cada bandeja.

**Aprobación del 17/12/2026.** [V4D](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/41b07d4a30f01ba2836f15e219e00abb8b694bbd/docs/design/estudio/V4D-Resultados/README.md) consolida 73 antecedentes en 19 parejas. Con esta tanda se llegó a 87 de 97 tareas de V4 y 395 parejas desde V0. El [manifiesto](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/41b07d4a30f01ba2836f15e219e00abb8b694bbd/docs/design/estudio/V4D-Resultados/canvas.json) fija los controles. [Escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/41b07d4a30f01ba2836f15e219e00abb8b694bbd/docs/design/recorridos/v4d-escritorio.json) y [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/41b07d4a30f01ba2836f15e219e00abb8b694bbd/docs/design/recorridos/v4d-telefono.json) recorren 233 casos cada uno en las cuatro marcas. D02, D04, D05, D10 y D12 incorporan la variante móvil. Respetar fecha y procedencia en D15 según 324 y las comprobaciones de acceso al volver desde D18.

**V4E aprobada el 18/12/2026.** [Plataforma](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e9420af0bcd01fb9027b9c428813fae1bcd069b/docs/design/estudio/V4E-Plataforma/README.md) consolida 13 originales en diez parejas. El [manifiesto](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e9420af0bcd01fb9027b9c428813fae1bcd069b/docs/design/estudio/V4E-Plataforma/canvas.json) y los 156 pasos de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e9420af0bcd01fb9027b9c428813fae1bcd069b/docs/design/recorridos/v4e-escritorio.json) y [teléfono](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e9420af0bcd01fb9027b9c428813fae1bcd069b/docs/design/recorridos/v4e-telefono.json) fijan la referencia para Genérico, Nexobyte, Tower Travel y Del Sud. Se cierra V4 con 97 tareas y 1044 pasos específicos por dispositivo. E03–E09 y E01 incorporan la variante móvil. Conservar los permisos independientes de configuración, biblioteca y Asistente. Verificar máximos efectivos con V2D y V2G, uso desde A19, reglas sugeridas de B15 y documento de D12. Una versión oficial no actualiza las copias existentes. Los identificadores E01–E10 de esta tanda son tareas visuales.

**Decisión de alcance móvil del 17/12/2026.** Gestión completa de la biblioteca oficial en ambos dispositivos, con motivo y confirmación de identidad en cada escritura. La decisión comprende las escrituras de E03–E09. La [ficha de biblioteca](../features/formularios-diseno.md#biblioteca-de-plantillas) detalla la diferencia con el alta y el guardado actuales. Al implementar, actualizar las pruebas que hoy reservan la edición para escritorio y comprobar cancelación, pérdida de permiso, motivo vacío, versión vencida y reintento sin duplicación. Los permisos de máximos de Formularios y configuración del Asistente son independientes de la biblioteca.

El [inventario de V4](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e9420af0bcd01fb9027b9c428813fae1bcd069b/docs/design/estudio/inventario-v4.md) distribuye las 272 fuentes. Se cuenta una tarea al comparar un objetivo y sus variantes de acceso, anfitrión y estado. Se conservan los antecedentes por etapa. Las 97 tareas son independientes del recuento de archivos del front. No determinan cuántas vistas nuevas hacen falta.

| Orden | Tareas | Fuentes de escritorio y celular | Adaptaciones sin fuente móvil específica | Decisión que se debe preservar |
| --- | ---: | --- | --- | --- |
| [V4A](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e9420af0bcd01fb9027b9c428813fae1bcd069b/docs/design/estudio/inventario-v4.md#v4a) | 23 | 40 y 34 | A13 y A19 | Listas según alcance, [carpetas E26](formularios/26-carpetas.md), eliminación de catálogo 320 y copia de biblioteca con destino explícito. |
| [V4B](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e9420af0bcd01fb9027b9c428813fae1bcd069b/docs/design/estudio/inventario-v4.md#v4b) | 21 | 36 y 22 | B03, B09, B19 y B21 | Borrador separado de publicación. Todas las variantes de reglas y modalidad 317. B12 es una entrada desde WhatsApp. |
| [V4C](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e9420af0bcd01fb9027b9c428813fae1bcd069b/docs/design/estudio/inventario-v4.md#v4c) | 24 | 30 y 24 | C14, C15, C17, C18 y C19 | Carga, cliente, miembro interno, asistente y atención humana según acceso. C12 es una vista del proveedor. |
| [V4D](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e9420af0bcd01fb9027b9c428813fae1bcd069b/docs/design/estudio/inventario-v4.md#v4d) | 19 | 40 y 33 | D02, D04, D05, D10 y D12 | Respuesta, planilla, aprobación, documentos y fecha entre fotos según 324. Conservar permisos al volver del aviso. |
| [V4E](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e9420af0bcd01fb9027b9c428813fae1bcd069b/docs/design/estudio/inventario-v4.md#v4e) | 10 | 11 y 2 | E01 y E03 a E09 | Operador de Plataforma, máximos, categorías y plantillas oficiales. La copia de Organización tiene una vida independiente. |

Trabajar en cada grupo con [las ampliaciones 317, 320 y 324](formularios/ampliaciones-traspaso-22.md), la [ficha de Formularios](../features/formularios.md) y sus referencias. Los grupos con antecedentes en ambos tamaños son 71. Se resolvieron 24 adaptaciones móviles y dos contextos de canal. [Cruces de V4](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e9420af0bcd01fb9027b9c428813fae1bcd069b/docs/design/estudio/revision-transversal.md#cruces-de-v4-con-el-resto-del-producto) reúne los casos de aceptación, las diferencias pendientes y el alcance de la verificación.
