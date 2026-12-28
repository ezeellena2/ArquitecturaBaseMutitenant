# Traspaso 23 · decisiones y orden de implementación

_Fecha de origen · 2026-12-28_

**Estado:** pendiente · Orden y diseño aprobados el 28/12/2026. Los 24 tableros del [Estudio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/tree/196e7d8dcda00ae9df7ae16d0232471478aaf7e5/docs/design/estudio/T23-Respuestas) son la referencia visual para las cuatro marcas en escritorio y teléfono según la decisión 347. La programación espera autorización y reparto.

## Qué leer

[Decisiones 337–347](../../formularios/hoja-de-ruta.md#traspaso-23) y [ruta general](../../plan-de-desarrollo.md). [Origen](https://github.com/ezeellena2/ArquitecturaBase/blob/9ec96b24e/docs/plans/2026-12-28-traspaso-multitenant.md). Evaluación estática de [back](https://github.com/ezeellena2/ArquitecturaBase/compare/5407226e8...c3ca5d66c) y [front](https://github.com/ezeellena2/ArquitecturaBaseFront/compare/8e59b0d7...afc439c5) contra fc6931873 y 09a981ea4. Se conservan 317–324 y los dueños actuales.

## Diseños aprobados

Cada ID incluye su par de teléfono con prefijo `M-`. El Estudio identifica los accesos, estados y componentes de cada recorrido.

| Trabajo existente | Parejas aprobadas |
|---|---|
| KAN-876, 877 y 880 · atención | T23-Atencion |
| KAN-878 · ingreso | T23-Codigo |
| KAN-881 · filtros | T23-Respuestas y T23-Documentos |
| KAN-883 y 884 · errores y borradores | T23-Servicio, T23-Asistente y T23-Borrador |
| KAN-887 · roles | T23-Roles |
| KAN-882 · emoji | T23-Formulario, T23-Catalogo y T23-Canal |
| [P3](../../inteligencia-artificial/etapas/ia-p3-atencion/spec.md) · orientación y pase | T23-Aclaracion |

## Orden aprobado

Se intercala en los huecos de las tandas actuales. No se corre ningún punto de la guía de 23 ni se espera al despliegue para los ajustes locales. Los dos planes de Formularios organizan tickets, sin alta de etapas en el conductor.

1. **875** en el primer turno libre de Formularios. Resolver también autoría histórica, ausencia de decisores y cola antes de encadenar niveles en 820.
2. **876 y 877** con el equipo de IA de los puntos 8 y 10, según la [spec de atención](spec.md). Compatibilizar lectura genérica y reenvíos con 872 y 776.
3. **878 y 879** en el siguiente turno de interfaz. La prueba de dos filtros rápidos precede a 881.
4. **880** en el mismo canal, una vez resuelto quién atiende. Indicador simulado, sin cambiar visto de un chat manual.
5. **881** [Filtros múltiples](../../formularios/filtros-multiples/plan.md). Coordinar facetas con 751 y 778 y catálogo de capacidades del punto 11 con IA.
6. **883–892** en las piezas comunes libres. Ante reproducción de exposición entre cuentas en 885, aislar y avisar a coordinación de inmediato. Los controles de foco, área y permisos no son fallas demostradas en producción.
7. **882** [Emoji](../../formularios/emoji/plan.md). Primero aplicación y luego WhatsApp, una sola entrega funcional por fases. El coordinador asigna la migración, máximo dos desarrollos con migraciones abiertas a la vez.

| Ticket | Tipo y prioridad | Alcance |
|---|---|---|
| [KAN-875](https://ezequielellena0003.atlassian.net/browse/KAN-875) | Error · High | Quien corrigió antes puede aprobar la respuesta después de otra corrección |
| [KAN-876](https://ezequielellena0003.atlassian.net/browse/KAN-876) | Error · High | Una foto o un PDF puede quedar sin respuesta en un chat atendido por el Asistente |
| [KAN-877](https://ezequielellena0003.atlassian.net/browse/KAN-877) | Error · Medium | Un saludo junto a la oferta de un formulario puede terminar en una derivación |
| [KAN-878](https://ezequielellena0003.atlassian.net/browse/KAN-878) | Error · Medium | No se puede corregir un dígito del código de ingreso sin alterar el resto |
| [KAN-879](https://ezequielellena0003.atlassian.net/browse/KAN-879) | Tarea · Medium | Comprobar si dos cambios rápidos de filtro hacen perder la primera elección |
| [KAN-880](https://ezequielellena0003.atlassian.net/browse/KAN-880) | Tarea · Low | Mostrar que el Asistente está escribiendo mientras prepara una respuesta de WhatsApp |
| [KAN-881](https://ezequielellena0003.atlassian.net/browse/KAN-881) | Tarea · Medium | Elegir varias opciones en los filtros de Respuestas y Documentos recibidos |
| [KAN-882](https://ezequielellena0003.atlassian.net/browse/KAN-882) | Tarea · Low | Elegir un emoji para cada formulario y catálogo y verlo también en WhatsApp |
| [KAN-883](https://ezequielellena0003.atlassian.net/browse/KAN-883) | Tarea · Medium | Explicar las fallas conocidas de un servicio sin mostrar datos internos |
| [KAN-884](https://ezequielellena0003.atlassian.net/browse/KAN-884) | Tarea · Medium | Avisar antes de descartar un borrador al cambiar de conversación |
| [KAN-885](https://ezequielellena0003.atlassian.net/browse/KAN-885) | Tarea · High | Comprobar si Atrás recupera el pedido de otra cuenta al Asistente |
| [KAN-886](https://ezequielellena0003.atlassian.net/browse/KAN-886) | Tarea · Medium | Comprobar que el total de un rol ignore permisos retirados |
| [KAN-887](https://ezequielellena0003.atlassian.net/browse/KAN-887) | Tarea · Low | Abrir los permisos y la edición de un rol en otra pestaña |
| [KAN-888](https://ezequielellena0003.atlassian.net/browse/KAN-888) | Tarea · Low | Comprobar el espacio táctil de los íconos sin ensanchar las tablas |
| [KAN-889](https://ezequielellena0003.atlassian.net/browse/KAN-889) | Tarea · Low | Comprobar el foco al enviar una pregunta al Asistente |
| [KAN-890](https://ezequielellena0003.atlassian.net/browse/KAN-890) | Tarea · Low | Comprobar el foco al llegar a la última página de una lista |
| [KAN-891](https://ezequielellena0003.atlassian.net/browse/KAN-891) | Tarea · Medium | Medir cuánto cuesta validar una respuesta que usa varios catálogos |
| [KAN-892](https://ezequielellena0003.atlassian.net/browse/KAN-892) | Tarea · Low | Comprobar qué desplegables consultan opciones sin que se abran |

## Control por operación antes de tomar cada ticket

[Condición de cierre](../../../guides/condicion-de-cierre.md) completa, [reglas](../../../rules/README.md), [guía](../../../guides/nuevo-desarrollo.md) y [piezas comunes](../../../rules/integrarse-con-lo-comun.md) para cada fila. Contrastar con AGENTS local, decisión, ejemplo, prueba del riesgo y permisos reales. Limitar cada cambio a su responsabilidad, sin helpers duplicados ni dependencias de módulos desde núcleo. Domain y servicio deciden, Infrastructure persiste o integra y la interfaz presenta. Copiar Roles, usar puertos, Result y unidad de trabajo existentes. Revisar SOLID, código limpio, complejidad y composición. Una regla transversal genuinamente nueva exige ficha y control automático en el mismo cambio. No crear otra convención para una decisión local.

| Ticket | Asistente, voz, contexto y motor | WhatsApp, reportes y MCP | Patrón y prueba que precede al cambio |
|---|---|---|---|
| 875 | Todo lector y propuesta de aprobación aplica exclusión histórica. No delegar la identidad al modelo | Recalcular pendientes y avisos. Sin decisión por MCP o canal sin permiso expreso | FormActionRoleGuard, lectores y Excludes con el mismo conjunto. A/B, rol vacío y carrera |
| 876, 877, 880 | IA valida el turno con capacidades vigentes. 880 es transporte sin inferencia | WhatsApp sí. Ningún nuevo dato de reporte ni publicación MCP | Puertos del canal, deduplicar y probar corte tras envío |
| 878 | OTP excluido de IA y contexto por ser secreto | Igual en códigos de WhatsApp. Sin herramienta ni reporte | OtpInput, teclado y pegado |
| 879, 881 | 879 solo navegación. En 881 filtros tipados del mismo lector | Sin acción nueva en chat. Solo conjuntos permitidos y paridad MCP | Hook común y POST privado. Dos escrituras, permiso retirado |
| 882 | Acción y lectura por entidad con vista previa y confirmación | Etiqueta decorativa en WhatsApp. Sin dimensión de reporte ni escritura externa | FormIcon, EmojiField y 409 en dos copias |
| 883, 884 | Aviso de interfaz y borrador local excluidos del motor y de contexto persistido | 883 explica fallas y 884 protege al operador. Sin reenvío, reporte ni MCP | errorMessage y confirmación existente. Envío incierto, Esc y revocación |
| 885 | Propuesta efímera solo en el ámbito de creación | No reenviar a WhatsApp, dataset o MCP | Sesión y router. Atrás con otra cuenta |
| 886, 887 | Reusar lector y editor de roles, impedir delegación indirecta | Sin nueva operación. Cualquier lectura habilitada respeta alcance y catálogo | Proyección y RowActions. Código legado y URL directa |
| 888–890 | Accesibilidad del control, sin cambiar el motor ni contexto | No opera por canal, reporte ni MCP | FilterChip, InfoButton, AttachmentComposer, Pagination. Foco y área real |
| 891, 892 | Misma validación de opciones en propuestas y captura | Probar volumen también en el canal si usa esa captura. Sin herramienta nueva | Repositorio y useResourceOptions. Lecturas, locks y pedidos por apertura |

## Referencias para cada tarea

Usar esta tabla junto a la matriz de cada spec. El riesgo determina la prueba. No se agrega una regla transversal en este traspaso.

| Ficha | Uso y control |
|---|---|
| [Capas](../../../rules/capas-y-flujo.md) y [duplicación](../../../rules/duplicacion.md) | Cada tarea empieza buscando una pieza existente. Revisar dependencias, responsabilidad única, nombres y complejidad con LayerDependencyTests, MethodSizeTests y DuplicateCodeTests |
| [Multitenancy](../../../rules/multitenancy.md), [permisos](../../../rules/permisos.md) y [módulos](../../../rules/modulos.md) | Aplicar alcance en consulta y escritura, incluidas sugerencias. Nunca inferir acceso por teléfono o estado del front. Dos organizaciones y retiro de módulo |
| [Guardado](../../../rules/guardado.md), [concurrencia](../../../rules/concurrencia.md) e [idempotencia](../../../rules/idempotencia.md) | Probar 875, 876, 877 y 882 con dos copias, carrera y recuperación sin duplicar ni perder un efecto. Estado incierto en 883 |
| [Archivos](../../../rules/archivos.md), [datos personales](../../../rules/datos-personales.md) y [logs](../../../rules/logs.md) | 876 y 884–885 no clonan originales, no conservan borradores privados ni dejan contenido en trazas. 878 excluye códigos por completo |
| [Paginado](../../../rules/paginado-y-busqueda.md) y [rendimiento](../../../rules/rendimiento.md) | 879, 881, 886 y 890–892, orden estable, latencia, opciones tardías y crecimiento de consultas |
| [Migración](../../../guides/migracion.md), [caché](../../../rules/cache.md) y [auditoría](../../../rules/auditoria.md) | 882, compatibilidad, revisión y actualización en otra réplica. 881 no ensancha la búsqueda durante la transición |
| [Asistente](../../../guides/agregar-una-accion-al-asistente.md) y [matriz](../../../guides/nuevo-desarrollo.md#matriz-por-operación) | 875–892 declaran cobertura o exclusión, incluyendo operación contextual, WhatsApp, MCP y reportes. Probar autorización al entregar y paridad con interfaz |
| [Textos](../../../rules/textos-y-traducciones.md) y [pruebas](../../../rules/tests.md) | Todas las tareas. Mensajes seguros, traducciones, foco y permisos en cada diseño. No afirmar cambios de conducta basándose en una maqueta |

## Lo que ya tiene destino

- IA es dueña de E1b. H5 añade examen y medición. P0 y KAN-477/784 prueban partición, túneles y tempdb. P2 separa proveedor, gasto y cuota. P3 aplica la decisión 340. P5 mantiene delegación separada de KAN-341. P6 revalida datos, definiciones verificadas y acceso del operador. [KAN-476](../22/plan.md#kan-476--mcp-saliente) cubre cliente externo. No habilitar SQL libre, red abierta ni búsqueda de tablas por el modelo.
- En 9, 13 y 22 usar KAN-853/854, una sola medición en E10 autorizada. Comparar 10 y 35 minutos de silencio tras estabilizar, con una y dos réplicas, versiones distintas, sin sesión y con una pantalla abierta. Separar viajes, CPU, latidos y temporizadores sin SQL por proceso de descubrimiento periódico, que sigue en cero para las familias migradas. Verificar primera entrega tras silencio. Informar USD evitables al mes y porcentaje del total atribuible según tarifa y región. Decide el titular antes de cambiar algo. 835 mide un turno en curso y 856 espera bases adicionales.
- 810 para vigencia por número. 792 para reentrada en catálogo. 65 para conservación y baja. 811 y 812 para borrador y páginas parciales de Jira. 795 para constancia, IVA y PDF. 808 solo datos, permisos, módulos y corte reversible. Los arreglos chicos ya repartidos mantienen dueño.
- Conservar controles de campos ocultos, bajas, invitación con vista previa, URL de Chats, cierre del menú, motivo a pedido, RabbitMQ, distribución del CI, YamlDotNet y complejidad. Solo revisar compatibilidad de planillas sin destinatario en 872. Sin reporte concreto no diseñar motor de pantalla. Conservar administración, avisos y correo N3/282. Circuitos esperan 827. Sin código privado ni cálculo sectorial. La reorganización de origen ya publicada, las pruebas de estadísticas, JIT y retiro de módulos son referencias técnicas, no cambios de plataforma.

## Atención · comprobaciones de la spec

| Tarea | Alcance |
|---|---|
| B1 | Recibo vacío y atención en KAN-876 |
| B2 | Validación de cortesía en KAN-877 |
| F1 | Contrastar respuesta y motivo en los dos casos |

| Caso | Tareas responsables |
|---|---|
| [WA-01](spec.md#aceptación-de-contrato) | B1, B2, F1 |
| [WA-02](spec.md#aceptación-de-contrato) | B1, B2, F1 |

## Cierre

Para cada tarea, primero prueba dirigida que falle o comprobación que descarte la hipótesis. Dos organizaciones y empresas, revocación en curso, doble toque, módulo ausente y dos versiones. Hacer pruebas con dobles y documentar lo observable en las fichas y páginas del ticket al implementar. La verificación en dispositivos y con proveedores reales queda separada y autorizada. No duplicar el backlog ni dar un diseño por aprobado por haberlo montado.
