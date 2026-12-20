# Centro de avisos · revisión en Multitenant · Diseño

_Fecha de origen · 2026-12-15_

**Estado:** insumo · se retira cuando se haya cotejado la aplicación con las versiones aprobadas y se conserven los recorridos definitivos.

**Alcance vigente.** A la base V3B–E se suman las [siete vistas y variantes aprobadas el 20/12](#inventario-visual-aprobado). La aprobación del 17/12 corresponde a las versiones enlazadas.

## Revisión de presentación

[V3B · N1 a N3](n1-n3.md) aprobada el 17/12/2026. Las 14 parejas modernizadas son la referencia visual de 01–14 en las cuatro marcas. El panel NT conserva las 61 parejas de origen. El paso 118 del recorrido V3B mantiene la pausa corregida de 06. [V3C · N4 a N6](n4-n6.md) aprobada el 17/12/2026 para 15–35. El Estudio conserva los antecedentes y suma los recorridos de 475 pasos. [V3D · N7 a N9](n7-n9.md) aprobada el 17/12/2026 para 36–47 con la corrección de 41 en el paso 122 de ambos recorridos. [V3E · N10 a N12](n10-n12.md) aprobada el 17/12/2026 para 48–61. **61 parejas modernizadas aprobadas.** El [índice](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9d73224b5e68d1e47ff35614c670f85aae7cb7f2/docs/design/estudio/notificaciones.md) reúne los recorridos de 61 vistas y los de 71 pasos de [integraciones](../revision-transversal.md). Se conservan las 61 decisiones funcionales originales.

## Texto para Diseño

El [manifiesto aprobado](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/6cbe1dc2b8893e86cc227e0f7927fb86b45ea7e3/docs/design/estudio/NT-Bandeja/canvas.json) declara 12 páginas, 61 parejas y un control por pantalla. Abrí el [panel local](http://127.0.0.1:4202/?tablero=NT-Bandeja&marca=generico&panel=seguimiento) con el [Estudio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/scripts/estudio-diseno/README.md) iniciado. **Abrir** lleva al tablero editable. **Recorrer** presenta el caso en su tamaño y su estado alternativo. Los 24 recorridos de diseño viven en `docs/design/recorridos/avisos-nNN-{escritorio,telefono}.json`. Los recorridos de aplicación indicados en los planes son entregables posteriores.

La referencia local es la [guía del lienzo](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/design/lienzo/README.md). La edición del lienzo corresponde a Diseño. Cada nombre incluye su par `M-`. Reservá los nombres actuales de Avisos para sus pantallas vigentes.

| Pantallas | Decisión de producto | Alcance |
|---|---|---|
| 01–14 · N1–N3 | Base aprobada el 16/12 y V3B el 17/12/2026 | [N1](../etapas/n01-bandeja/spec.md#pantallas), [N2 con la pausa corregida en la 06](../etapas/n02-escalamientos/spec.md#pantallas) y [N3](../etapas/n03-correo/spec.md#pantallas). Cada spec identifica la versión, las marcas, los tamaños y los recorridos. |
| 15–35 · N4–N6 | Base aprobada el 16/12 y V3C el 17/12/2026 | [N4 · Políticas y aprobaciones](../etapas/n04-politicas/spec.md#pantallas), [N5 · Comunicados institucionales](../etapas/n05-plataforma/spec.md#pantallas) y [N6 · Campañas y preferencias](../etapas/n06-clientes/spec.md#pantallas). Cada spec identifica la versión, las marcas, los tamaños y los recorridos. |
| 36–47 · N7–N9 | Base aprobada el 16/12 y V3D el 17/12/2026 | [N7 · WhatsApp](../etapas/n07-whatsapp/spec.md#pantallas), [N8 con la hora repetida corregida en la 41](../etapas/n08-secuencias/spec.md#pantallas) y [N9 · Asistente y MCP](../etapas/n09-asistente-mcp/spec.md#pantallas). Cada spec identifica la versión, las marcas, los tamaños y los recorridos. |
| 48–61 · N10–N12 | Base aprobada el 16/12 y V3E el 17/12/2026 | [N10 · Fuentes externas](../etapas/n10-fuentes-externas/spec.md#pantallas), [N11 · Canales](../etapas/n11-canales/spec.md#pantallas) y [N12 · Operación](../etapas/n12-operacion/spec.md#pantallas). 14 parejas en Genérico, Nexobyte, Tower Travel y Del Sud. |

La decisión de producto se consulta en las specs. El contador del Estudio refleja las anotaciones del navegador. El estado de programación se consulta por separado en el [programa](../plan-maestro.md).

**Fase 2 cerrada el 16/12/2026.** Las cuatro tandas reúnen 61 de 61 pantallas aprobadas. Se incluyen la pausa de la 06 y la ejecución única de la 41. El conjunto al cierre (`6cbe1dc2`) comprende 122 tableros, 488 variantes de marca y tamaño y 24 recorridos con 244 pasos de diseño. Rigen las versiones de cada spec. Un cambio posterior de conducta o pantalla requiere revisar lo afectado. N0 no tiene pantallas. La [revisión integral](../revision-integral.md) separa esta aprobación de la habilitación técnica.

**Casos de la cuarta tanda para conservar en la verificación.** En la 50 distinguir una página faltante de una lectura vacía válida. En la 54 impedir el cambio de proveedor o canal ante un resultado incierto. Desde la 60 abrir la entrega de la 11, cotejar el recibo tardío y volver. En la 61 impedir reabrir sin evidencia y limitar la habilitación al tramo previsto.

## Personas y datos de muestra

- Lucía tiene espacio Personal, pertenece a Delta y también a Bosque. En Delta cargó la solicitud ficticia S-082. Martín puede aprobarla. Eva supervisa y puede leer el trámite, pero no decidir. Una corrección cambia la tarea.
- Noelia administra Delta. Daniel puede aprobar envíos, pero no administra conexiones. Alicia opera Plataforma. Ninguno hereda permisos del otro.
- Inés tiene cuenta y autorizó novedades comerciales de Delta por correo. Bruno solo autorizó WhatsApp como contacto externo. En Bosque no autorizaron comunicaciones comerciales. Mostrá qué cambia al revocar el permiso desde otro dispositivo.
- Fechas y horas completas en la zona de quien mira. Para acciones programadas indicá también la zona que rige el disparo. Sin números de teléfono, correos o comprobantes reales.

## Mapa de navegación

| Acceso | Entrada | Destino |
|---|---|---|
| Persona | Campana, «Ver avisos» y Mi cuenta | Atención, novedades con filtro de guardados, recordatorios y permisos por remitente |
| Organización, miembro | Campana, Mi cuenta y acciones de un registro | Datos propios del acceso activo |
| Organización, administración | Automatizaciones y campañas | Reglas, agenda, contenido, públicos, campañas, entregas, conexiones y resultados según permiso |
| Plataforma | Configuración → Comunicaciones y menú de operaciones | Políticas, disponibilidad, comunicados B2B, aprobaciones, capacidad y diagnóstico agregado |
| Contacto externo | Enlace de gestión del aviso | Baja o gestión mínima del canal y finalidad de ese emisor, sin entrar en una cuenta |
| Asistente | Tarjeta de propuesta | Editor real, diferencia, alcance y confirmación según política. En WhatsApp interno habilitado, confirmar el alta del borrador. Para prueba reforzada o canal sin certificar, «Revisar en la app». Ver [creación asistida](#creación-asistida) |
| Organización y empresa delegada | Centro → Avisos puntuales o «Avisar» desde la ficha | Lista del emisor, editor y seguimiento según permiso. El destinatario abre su copia desde la bandeja. |
| Plataforma, guardia | Operación 59 → Reglas de guardia | Lista y editor con simulación. Aprobación separada en 21. |
| Responsable habilitado | Resultados 58 en B2B u Operación 59 en Plataforma → Incidencias | Lista y detalle del acceso actual. Desde el aviso, abrir solo el caso autorizado. |

## Entrega requerida

El inventario aprobado de partida contiene **61 vistas y componentes**. Cada referencia incluye su estado de escritorio y su par `M-`. Una banda, una tarjeta y un diálogo se muestran dentro de su anfitrión. Registrar el identificador de cada escena y la ruta al artefacto real en la guía. No dar por hecho que dos variantes equivalen a dos archivos físicos. Seguir el antecedente `LIENZOS_APARTE` y comprobar la carga del JSON alternativo en recorrido y galería. N0 tiene prueba del catálogo pero carece de pantalla de producto.

Las especificaciones enlazadas detallan para cada referencia entrada, campos, acciones, estados límite y respuesta en teléfono. Partir de los modelos ya aprobados de la última columna. Las rutas de archivos son destinos propuestos. Evitar que una pieza compartida importe módulos. Cada acceso monta su propio contenedor y adapta la navegación.

| Tanda | Referencias de escritorio y móvil | Modelos del sistema |
|---|---|---|
| [N1 · Bandeja e historial del núcleo](../etapas/n01-bandeja/spec.md#pantallas) | `NT-Bandeja`, `NT-Preferencias`, `NT-Abrir` | `Campana`, `Campana-21`, `Campana-Plat`, `M-Campana-Personal`, `Cuenta`, `Otro-Acceso` |
| [N2 · Recordatorios y escalamientos](../etapas/n02-escalamientos/spec.md#pantallas) | `NT-Recordatorios`, `NT-Recordatorio`, `NT-Reglas`, `NT-Regla`, `NT-Simulacion`, `NT-Agenda` | Recorrido `aprobar-o-rechazar.json`, `armar-las-reglas.json` y `crear-un-rol-y-asignarlo.json` |
| [N3 · Correo, resúmenes y diagnóstico](../etapas/n03-correo/spec.md#pantallas) | `NT-Resumen`, `NT-Entregas`, `NT-Diagnostico`, `NT-Revision`, `Plat-NT-Remitentes` | `WA-Difusion-Resultados`, `Config-Plat-Base2` |
| [N4 · Políticas, plantillas y aprobaciones](../etapas/n04-politicas/spec.md#pantallas) | `Plat-NT-Politicas`, `NT-Politicas`, `NT-Plantillas`, `NT-Plantilla`, `Plat-NT-Plantillas`, `NT-Aprobaciones`, `Plat-NT-Aprobaciones`, `NT-Ensayo` | `Config-Plat`, `Config-Plat-Modulos`, `WA-Plantilla-Nueva` |
| [N5 · Plataforma comunica a organizaciones](../etapas/n05-plataforma/spec.md#pantallas) | `Plat-NT-Comunicados`, `Plat-NT-Editor`, `Plat-NT-Resultado`, `NT-Responsables`, `NT-Comunicado-Lectura` | `Campana-Plat`, `Config-Plat`, `WA-Difusion-Nueva` |
| [N6 · Clientes, consentimientos y campañas](../etapas/n06-clientes/spec.md#pantallas) | `NT-Publicos`, `NT-Campana`, `NT-Campana-Revision`, `NT-Consentimientos`, `NT-Importacion`, `NT-Suscripciones-Organizaciones`, `NT-Baja`, `NT-Dominio` | `WA-Difusiones`, `WA-Difusion-Resultados`, `M-Otro-Acceso-Persona` |
| [N7 · WhatsApp y conversaciones](../etapas/n07-whatsapp/spec.md#pantallas) | `NT-WhatsApp`, `NT-Canal-Estado`, `NT-Conversacion` | `WA-Plantillas`, `WA-Chats-Avisos`, `M-WA-Conversacion-Avisos` |
| [N8 · Catálogo de eventos, empresas y secuencias](../etapas/n08-secuencias/spec.md#pantallas) | `NT-Origenes`, `NT-Secuencia`, `NT-Calendario`, `NT-Simulacion-Temporal`, `NT-Empresa`, `NT-Seguimiento` | `FRM-Catalogo-Filtros`, `FRM-Catalogo-Opciones`, recorrido `armar-un-catalogo.json` |
| [N9 · Asistente y servidor MCP](../etapas/n09-asistente-mcp/spec.md#pantallas) | `NT-Asistente`, `NT-Integraciones`, `NT-Ejecucion` | `MCP-Integraciones-Org`, `Rol-MCP` |
| [N10 · MCP saliente y bases externas](../etapas/n10-fuentes-externas/spec.md#pantallas) | `NT-Fuente-Externa`, `NT-Mapeo`, `NT-Sincronizacion`, `NT-Entrada` | `MCP-Cliente`, `MCP-Cliente-Probar`, `Config-Plat-BX` |
| [N11 · Push, SMS, avisos internos, webhooks y chat](../etapas/n11-canales/spec.md#pantallas) | `Plat-NT-Canales`, `NT-Canales`, `NT-Canal`, `NT-Dispositivos`, `NT-Preferencia-Canal`, `NT-Aviso-Interno` | `Config-Plat`, `Cuenta` |
| [N12 · Resultados, operación y cierre integral](../etapas/n12-operacion/spec.md#pantallas) | `NT-Resultados`, `Plat-NT-Operacion`, `NT-Detalle-Ejecucion`, `Plat-NT-Recuperacion` | `Config-Plat`, `WA-Difusion-Resultados` |

## Criterio de revisión adversarial

Cada par se contrasta con la tabla «Pantallas» de su spec. El panel muestra el resultado y el caso límite. Filtrá por marca, página o dispositivo antes de exportar la selección. **Lista para presentar** identifica la versión revisada. **Aprobada** requiere la decisión de una persona sobre la vista concreta. Una copia, una marca distinta o un cambio de fuente no reciben esa aprobación.

| Frontera | Intento que hay que repetir | Resultado esperado |
|---|---|---|
| Identidad | Revocar acceso con el recurso abierto y regresar desde teléfono | Desaparecen datos del recurso, acciones y referencias de fondo, incluso en un diálogo. |
| Autorización | Intentar aprobar como autor, usar la cuenta de otro emisor o consultar una cohorte pequeña | Bloqueo también desde el menú móvil, sin descarga, totales derivados o detalles alternativos. |
| Tiempo y entrega | Repetir la solicitud, recibir evidencia tardía o cambiar de canal antes del recibo | Se conserva la operación anterior, la incertidumbre queda en la cronología y no se simula un segundo envío. |
| Origen | Cambiar el esquema, la empresa o la fuente entre estimación y revisión | Se descarta el alcance previo o se exige nueva revisión según el caso. |
| Diseño reutilizable | Alterar texto, marca o estado después de revisar, importar o duplicar | Cada decisión queda circunscrita a su variante. Los cambios requieren revisión propia. |

La comprobación del Estudio cubre montaje, acceso a controles, composición y casos simulados. La prueba negativa de N0 y las pruebas reales de cada etapa siguen pendientes. Antes de promover una pareja, registrar la decisión humana en la spec junto con sus dos identificadores, la marca, el estado, el recorrido y la versión del lienzo.

## Orden de navegación y entregas

1. **N1–N3.** Resolver en Avisos el caso S-082 desde dos accesos. Agregar el recordatorio desde el origen. Repetir con escalamiento y correo incierto. La organización sin módulo conserva el historial y los recordatorios.
2. **N4–N6.** Configurar los mínimos antes de preparar el contenido. Recorrer el modo propio y el independiente. Cambiar a Plataforma para el comunicado y volver a la organización para el acuse. Recorrer por separado importación empresarial, suscripciones personales y baja sin cuenta.
3. **N7–N9.** Desde Difusiones llegar a la campaña, desde el calendario simular el vencimiento y desde el Asistente abrir el editor. Comparar acceso empresarial, credencial externa y autorización humana. La credencial no tiene una sesión de usuario simulada.
4. **N10–N12.** Probar una conexión observada, pausar por pérdida de frescura y revisar cobertura incompleta. Ver proveedor alternativo, cambio de canal y sus dos bloqueos ante incertidumbre. Terminar con diagnóstico y recuperación por fases.

## Composición de las pantallas principales

### Bandeja y atención

Encabezado con el perfil activo, acceso a preferencias y «Nuevo recordatorio» desde N2. Usar secciones de área para Atención y Novedades, nunca pestañas para filtrar la lista. Atención conserva las agrupaciones del módulo y enlaza «Ver todos». Novedades usa búsqueda, área, estado y tipo. Guardados es una opción de «Filtros». Mostrar fecha, origen, asunto, estado y acciones en columnas propias. Al volver del detalle se recuperan filtros y posición mientras siga vigente el acceso. En teléfono, flecha de volver, nombre del perfil y acciones de fila en hoja.

### Editor y aprobación de campañas

1. **Qué comunicar.** Remitente, categoría, finalidad, plantilla e idioma. Mostrar qué ajustes vienen fijados por Plataforma.
2. **A quién.** Fuente, alcance y exclusiones. No presentar resultados de segmentos que la persona no puede consultar. Mostrar por qué un número total puede reducirse antes del envío.
3. **Cuándo y por dónde.** Programación, zona, vigencia, presupuesto y canal disponible. Vista previa en el formato del canal.
4. **Revisión.** Diferencia contra la última revisión aprobada, límites, destinatarios estimados autorizados y responsable. «Confirmar esta revisión» o «Solicitar aprobación». Desde otra cuenta, «Aprobar» o «Devolver con motivo». En una campaña activa, «Detener los envíos pendientes» explica lo que ya salió.

### Editor de automatizaciones

La primera versión permite completar una frase. Al agregar secuencias, la misma pantalla muestra una lista ordenada de pasos, cada uno con condición, destino, demora, salida y estado. Sin lienzo libre obligatorio para editar. Teclado para ordenar, corregir y eliminar. «Probar sin enviar» presenta cronología, horario efectivo y motivo general por paso. Una modificación que cambia lo autorizado vuelve a revisión.

### Políticas y límites

Mostrar columnas separadas para ámbito, valor de Plataforma, valor solicitado y efectivo. Un panel de detalle explica quién puede modificarlo, motivo del último cambio y consecuencias sobre trabajos en curso. Se distingue deshabilitar automatizaciones, detener una campaña y revocar un consentimiento. Ninguna acción sugiere que puede retirar un mensaje ya aceptado por un proveedor.

## Lista de aceptación visual

- Copiar `FilterBar`, `DataTable`, `CursorTable`, campos y diálogos vigentes. Búsqueda y hasta tres filtros visibles. Un dato por columna. El texto puede ocupar varios renglones. Fecha completa con `DateText` y estado con texto además del color.
- Cubrir carga, vacío inicial, sin coincidencias, error recuperable, datos parciales, conexión interrumpida, 409, cuota, mantenimiento, módulo inactivo, permiso perdido y recurso ajeno. Conservar el borrador tras error recuperable. Descartar información de otra identidad al cambiar de acceso.
- Al recibir una señal, refrescar sin interrumpir la edición, robar foco ni abrir una notificación emergente. Indicar «Hay cambios» ante versión ajena. En lectores de pantalla anunciar cambios de estado sin leer toda la lista.
- Navegación por teclado, foco inicial y de retorno, etiquetas, contraste, zoom, textos largos en español e inglés. A 390 y 320 el filtro se abre a pantalla completa. No hay diálogos superpuestos.
- Recorridos en `docs/design/recorridos/` con contexto inicial, pasos, identificador de tablero y resultado. Verificar qué parte se cubre en galería, cuál exige interacción y cuál corresponde al E2E. Capturas ficticias para el manual solo al existir la pantalla.

## Ampliaciones del 20 de diciembre

**Aprobación visual del 20/12/2026.** Ezequiel aprobó las siete pantallas nuevas y los ajustes mostrados en `NA-Revision`. Rige esta versión para las diferencias aquí descritas y la base V3B–E del 17/12 para lo demás. Se conservan sus 61 parejas, los 1.418 pasos por dispositivo, los siete cruces y las correcciones de 06, 41 y 44. No se renumeran las referencias originales.

### Inventario visual aprobado

Las siete tareas suman nueve parejas porque lista y detalle de incidencias tienen presentaciones separadas para B2B y Plataforma. Con las dieciséis parejas de ajustes, el conjunto aprobado comprende 25 parejas y 50 tableros. Cada identificador de escritorio tiene su par con prefijo `M-`. La aprobación comprende lo presentado en Genérico, Nexobyte, Tower Travel y Del Sud, en 1440 × 900 y 390 × 844.

Fuentes del front en `docs/design/estudio/NA-Revision/`. El manifiesto `canvas.json` identifica los tableros y `README.md` relaciona acceso, referencia y estados. En `docs/design/recorridos/` usar `na-revision-{grupo}-{dispositivo}.json` con los grupos de esta tabla y los sufijos `escritorio` y `telefono`. En el Estudio, elegir **Recorridos → NA**. Los cuatro grupos tienen 150 pasos por dispositivo en total.

| Grupo | Pasos | Identificadores y orden en cada dispositivo |
|---|---:|---|
| `avisos` | 21 | `NA-Revision` 1 y 4–10, `NA-Crear` 2 y 11–18, `NA-Seguimiento` 3 y 19–21. |
| `guardia` | 15 | `NA-Guardia` 1 y 3–7, `NA-Alerta` 2 y 8–15. |
| `incidencias` | 27 | B2B con `NA-Incidencias` 1 y 5–9, `NA-Detalle` 2 y 10–15. Plataforma con `NA-Operacion` 3 y 16–20, `NA-Operativa` 4 y 21–27. |
| `variantes` | 87 | `NA-Campana` 1–7, `NA-Forms` 8–11, `NA-Condiciones` 12–20, `NA-Impacto` 21–27, `NA-Aprobacion` 28–33, `NA-WhatsApp` 34–37, `NA-Entrega` 38–43, `NA-Asistente` 44–54, `NA-Baja` 55–59, `NA-Protegida` 60–63, `NA-Cuenta` 64–65, `NA-Comunicado` 66–68, `NA-CampanaP` 69–72, `NA-AprobacionP` 73–76, `NA-ImpactoP` 77–83 y `NA-Sesion` 84–87. |

Los [casos de aceptación](../verificacion.md#control-de-las-vistas-y-variantes) conservan sus responsables y siguen pendientes en la aplicación. La aprobación visual no autoriza iniciar desarrollo, habilitar canales ni enviar avisos.

### Avisos puntuales internos

[D6](../reglas-y-avisos.md#d6--avisar-una-sola-vez) · [N4 F9](../etapas/n04-politicas/plan.md#front) · [N8 F7](../etapas/n08-secuencias/plan.md#front). Una misma composición para organización y empresa delegada. Consultar y gestionar requieren respectivamente `automations.read` y `automations.manage` o sus equivalentes `company.automations.read` y `company.automations.manage`, además de acceso al origen. La aprobación conserva la política del ámbito. Sin direcciones libres ni audiencia comercial.

| Vista nueva | Entrada, información y decisión | Referencia y adaptación |
|---|---|---|
| **Avisos puntuales** | Desde el Centro, filtrar borradores, programados e historial por estado y origen. Abrir la revisión vigente o crear con permiso. Conservar filtros y posición al volver. | V1E 03–04, LC3 de 06 y 11. En celular, estado y próxima fecha en la fila, filtros a pantalla completa. |
| **Crear aviso** | Desde lista, ficha autorizada o propuesta de IA. Resolver recurso, personas, roles o responsables, prioridad, contenido localizado o plantilla, canales, ahora o fecha con zona y acuse. Revisar alcance, exclusiones, costo, topes y versión antes de confirmar. Guardar deja un borrador. | V1E 05–06 y 09–10, 18 y 20. En celular, avanzar por secciones y volver sin perder el texto. La revisión es un paso del editor. Aprobar y enviar son actos separados. |
| **Seguimiento del aviso** | Mostrar revisión, alcance autorizado, estado por destino y canal, aceptados, inciertos, lectura acreditada, acuse y saldo cancelable. Confirmar cancelación parcial. Convertir a plantilla o borrador de regla sin heredar audiencia, sello, acuses ni envío. | V1E 07 y 11, 11/12 o 60 según etapa y acceso. En celular, resumen y apertura del intento autorizado. Reutilizar el diagnóstico existente sin copiar la bitácora. |

**Recorrido.** Desde S-082 en Norte preparar un aviso con acuse, aprobar, programar, volver a la lista y cancelar solo lo reversible. Si el rol incorpora a otra persona después de aprobar, no ampliar la audiencia. Cambio de empresa invalida la muestra. Si se pierde acceso al recurso, retirar el vínculo y el contenido. El destinatario en 01 y, desde N11, 57 ve solo su copia. Incorporar WhatsApp propio en N7, empresa en N8 y alta conversacional en N9.

### Reglas de guardia de Plataforma

[D1](../reglas-y-avisos.md#operación-y-tareas-programadas) · [N12 F5](../etapas/n12-operacion/plan.md#front). En 59 separar los permisos individuales `platform.notifications.read`, `platform.notifications.manage`, `platform.notifications.approve` y `platform.notifications.operate`. Estar de guardia u operar una entrega no habilita editar ni aprobar. Mantener el monitor independiente de E10.

| Vista nueva | Entrada, información y decisión | Referencia y adaptación |
|---|---|---|
| **Reglas de guardia** | Desde Operación, buscar por estado, identificar señal, guardia, revisión activa y borrador. Separar pausa y reanudación solo para hechos nuevos. Mostrar guardia ausente o señal retirada y acceso de solo lectura. | V1E 03–04 y 10, 06 y 59. En celular, acciones autorizadas por fila, revisión y estado siempre identificables. |
| **Editor de alertas de Plataforma** | Elegir señal certificada, condiciones, duración, calendario, recuperación, guardia y reemplazo, campana de operador, correo institucional y escalamiento. Simular pico breve, persistencia, falta de muestras y recuperación. Comparar revisiones y pasar a aprobación en 21. | V1E 05–07 y 09–11, 07 y 39–42. En celular, secuencia vertical y comparación de impacto antes de publicar. Sin datos de clientes. |

**Recorrido.** Ante caída total, conciliar a la vuelta un solo episodio con E10. Recuperarse detiene la escalada. Si amerita comunicación externa, abrir únicamente un borrador N5 en 23–25 con aprobación propia. El aviso informativo puede terminar sin incidencia.

### Centro de incidencias

[D2](../reglas-y-avisos.md#centro-de-incidencias) · [N12 F6](../etapas/n12-operacion/plan.md#front). Compartir la presentación entre 58 y 59 con dos proyecciones separadas, sin selector de acceso. En B2B exigir módulo, empresa autorizada y permiso actual del recurso. Para gestionar, `automations.incidents.manage` en B2B o `platform.notifications.operate` en Plataforma.

| Vista nueva | Entrada, información y decisión | Referencia y adaptación |
|---|---|---|
| **Centro de incidencias** | Desde Resultados u Operación, filtrar por período, prioridad, origen, empresa cuando corresponda, estado, responsable, acuse y canal. Distinguir «Sin acuse», «Sin responsable» y «Sin resolver». Los totales respetan el mismo alcance. | V1E 03–04 y 10, 58/59. En celular, filtros con retorno al caso y estado explícito además del color. |
| **Detalle de incidencia** | Cronología del episodio, causas y revisiones, entrega, acuse, responsable, escalamiento y recurso. Reconocer, tomar, asignar o reasignar con versión vigente. Confirmar resolución en origen. Solo una incidencia puramente operativa admite cierre manual con motivo y evidencia. | V1E 07 y 10–11. Enlazar a 60 para evidencia autorizada. El acuse institucional de 27 sigue separado. En celular, línea temporal y una decisión por vez. |

**Recorrido.** Dos personas intentan tomar el caso. La segunda ve el resultado vigente. Si pierde permiso el responsable, liberar la asignación. Si lo pierde quien consulta, retirar los datos y devolver el foco a un destino seguro. La reaparición abre otro episodio enlazado. Leer no acusa ni asigna. La IA puede proponer consultas. Acuse, toma, asignación y cierre son humanos.

### Variantes compartidas

- **Campana y origen.** Conservar V2G, LC3 y D65–68 de V7A. Al entrar desde Formularios cotejar G086 con `V4D-Campana` y `LC3-V4D-Campana`. Mantener la decisión inmediata en Forms. En 01–03, 11–13 y 60 separar agrupación, acceso, lectura y prueba de entrega. En 56–57 descartar la banda conserva el formulario y el aviso.
- **Constructor y propiedad.** En 06–09 y 39–44 distinguir institución titular, autor y mandato vigente. En 39–42 combinar solo datos permitidos, cambios, umbral, ausencia, duración, zona y recuperación. En 50 un hueco de cobertura da desconocido. Mantener los silencios por recurso y canal de 44. Distinguir el aviso informativo de la salida a incidencia cuando N12 esté disponible.
- **Impacto de publicación.** Un panel en 08–09, 20–21, 42 y el editor de guardia. Aplicar los [seis casos D7](../reglas-y-avisos.md#d7--qué-cambia-para-los-casos-abiertos), con comparación local y UTC. «Solo nuevos» inicial. Separar los que migran, «Conservan el horario anterior» y excluidos. Mostrar la confirmación independiente del grupo afectado y el recálculo si cambió el corte. Reanudar nunca migra pendientes. Excluir las bajas ya acordadas.
- **Bajas.** D21 de V7A y `V2D-Retencion` alojan la política y el simulador ficticio de [E10](../entrega-programada.md#bajas-de-cuenta-de-e10). Enlazar al único simulador con autorización. Mi cuenta y Cuentas de Plataforma mantienen fecha y plazo confirmados. En 19 revisar variantes protegidas es/en, en 11–12 solo estados y omisiones autorizados y en guardia el error opcional de eliminación. Sin reenvío de seguridad ni segundo programador.

### Creación asistida

En 45, Inicio y la tarjeta del Asistente, aplicar [AV-09C](../etapas/n09-asistente-mcp/spec.md#aceptación-de-contrato). Por texto o voz, mostrar interpretación, sugerencia, ajuste, simulación, confirmación explícita de alta, referencia de «Borrador creado · inactivo» y relectura. Conservar «Revisar en la app» para verificación reforzada o canal sin certificar. Probar por separado WhatsApp interno vinculado y MCP personal desde Codex y Claude con comprobante y retorno al mismo objeto. No replicar interfaces externas ni confundir el alta con el mandato técnico de 46–47 o una autorización de envío.

### Entrega de Diseño

Usar `NotificationBell`, `NotificationList`, `NotificationsPage` y `AssistantActionCard` como anfitriones. Comparar con `DataTable`, `ListRow`, `FilterBar`, `DetailGrid`, `Picker`, `DateTimeField` y `ConfirmDialog` de `src/shared/ui`. Al implementar, cotejar ambas medidas y las cuatro marcas con el inventario aprobado. Verificar 320, el cambio de navegación de 767 a 768, teclado, foco, blancos táctiles y es/en. Continúan pendientes el lector de pantalla y el teléfono reales, el zoom nativo, la traducción integral y las pruebas funcionales. Un cambio visual futuro requiere su propia aprobación. Capturar solo las diferencias con datos ficticios.
