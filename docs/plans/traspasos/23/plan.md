# Traspaso 23 · alcance y dependencias de implementación

_Fecha de origen · 2026-12-28_

**Estado:** en curso · KAN-875 a 878 integrados. Ocho comprobaciones terminadas. Se corrigieron KAN-885 y KAN-879. De los 24 tableros del [Estudio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/tree/ee5b97a18f6bd7075c3460978744e42a15f454a1/docs/design/estudio/T23-Respuestas) se aprobó la pareja T23-Aclaracion el 29/12/2026. El 31/12/2026 se aprobó el indicador de KAN-880 en T23-Atencion (347). Mantener las pantallas vigentes y el reparto de las etapas.

## Qué leer

[Puntos 337–347](../../formularios/hoja-de-ruta.md#traspaso-23) y [ruta general](../../plan-de-desarrollo.md). [Origen](https://github.com/ezeellena2/ArquitecturaBase/blob/9ec96b24e/docs/plans/2026-12-28-traspaso-multitenant.md). Evaluación estática de [back](https://github.com/ezeellena2/ArquitecturaBase/compare/5407226e8...c3ca5d66c) y [front](https://github.com/ezeellena2/ArquitecturaBaseFront/compare/8e59b0d7...afc439c5) contra fc6931873 y 09a981ea4. Se conservan 317–324 y los dueños actuales.

## Diseños por confirmar

Cada ID incluye su par de teléfono con prefijo `M-`. El Estudio identifica los accesos, estados y componentes de cada recorrido. Además del menú se aprobó el estado «Escribiendo…» en escritorio y teléfono. Las dos parejas de filtros quedaron aprobadas el 31/12/2026. Cada elección se registra por separado.

| Trabajo existente | Parejas del Estudio |
|---|---|
| KAN-876, 877 y 880 · atención | T23-Atencion · 880 aprobado, sin extender la aprobación al resto |
| KAN-878 · ingreso | T23-Codigo |
| KAN-881 · filtros | T23-Respuestas y T23-Documentos · ambas parejas aprobadas el 31/12/2026 |
| KAN-883 y 884 · errores y borradores | T23-Servicio, T23-Asistente y T23-Borrador |
| KAN-887 · roles | T23-Roles |
| KAN-882 · emoji | T23-Formulario, T23-Catalogo y T23-Canal · opción A de las tres parejas aprobada el 01/01/2027 |
| Motor y [P3](../../inteligencia-artificial/etapas/ia-p3-atencion/spec.md) · orientación y pase | T23-Aclaracion · seis momentos aprobados, incluidos falla y tope |

## Alcance y dependencias

Mantener una rama por error y revisar cada entrega al terminar. Para la [meta del 2/1 y el corte del 3/1](../../plan-de-desarrollo.md#traspaso-23--alcance-del-28122026), Resolver y Menú avanzan en la [base común de IA](../../inteligencia-artificial/etapas/ia-base-comun/plan.md#motor). El saludo solo ofrece el menú. Se conserva la oferta única de KAN-877 y sigue apagado el envío de KAN-876. El chat PR integra lo ya autorizado por Ezequiel al cumplir los controles del proyecto. Las excepciones y lo que quede fuera del plan aprobado requieren su visto bueno.

1. **KAN-875**. Excluir a quienes corrigieron del circuito de decisión. Probar cadena histórica, cola y falta de decisores antes de 820.
2. **KAN-876**. Foto o PDF sin formulario posible. Ofrecer la lista actual una vez, sin pase automático. Coordinar con IA, lectura genérica de planillas y reenvíos de 872 y 776.
3. **KAN-877**. Saludo accesorio con una única oferta válida. Ambos [arreglos del canal](spec.md) ya entraron. Traspaso conserva la entrada durante Resolver y Menú. E2 espera Motor y aprobación.
4. **KAN-878**. Integrado en el front (#115) y en el manual (#285), independiente de 877. `src/shared/ui/OtpInput.test.tsx` comprueba que al borrar o reemplazar una cifra en `OtpInput.tsx` las demás conservan su posición, incluso al pegar. Se verificaron ingreso y registro en navegador a 1440 y 390 px. En ambas capturas de ingreso se distingue el logo sobre fondo blanco. Queda comprobar el teclado y la legibilidad del logo en un teléfono físico.

**Ocho comprobaciones terminadas el 29/12.** Con datos ficticios se reprodujeron siete problemas. KAN-885 y KAN-879 se integraron y verificaron. Los otros cinco problemas siguen pendientes.

- **885, privacidad al cambiar de cuenta u organización.** Al volver atrás aparecía el pedido de otra cuenta, sin envío automático. Ahora «Armar con la IA» prepara el pedido una sola vez para la cuenta, el acceso y la organización de origen. El historial solo guarda una referencia. Atrás y Adelante no recuperan ni envían el texto. Se integraron el [arreglo del front](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/pull/119) y el [manual](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/pull/293).
- **879.** Se verificó la conservación de ambos filtros ante dos cambios rápidos con navegación pendiente.
- **886 y 888 a 890.** Se contó un permiso retirado con datos antiguos simulados, se activó un control táctil vecino y se perdió el foco al enviar y al paginar.
- **892.** Se adelantaron consultas al abrir los diálogos con la caché fría.
- **891.** En la muestra de validación no se recuperaron todas las opciones de los catálogos. Hubo espera durante una edición concurrente. La medición aislada no permite atribuir la demora al volumen ni evaluar el recorrido completo.

**Seis mejoras a elección individual.** Ninguna se inicia por el cierre de otro ticket. Los dos planes de Formularios organizan alternativas sin crear etapas.

- **880 aprobado el 31/12, en curso.** Indicador transitorio en el turno admitido y con lectura autorizada del mensaje exacto. Simular una sola señal, cese local, efecto residual de hasta 25 segundos, error, revocación y toma humana. Sin historial, visto manual ni inferencia adicional. [Alcance y pruebas](spec.md#indicador-de-escritura).
- **881 aprobado el 31/12, en curso.** [Filtros múltiples](../../formularios/filtros-multiples/plan.md) solo en Respuestas y Documentos recibidos (337). KAN-879 verificado. Conservar las restricciones de IA y MCP. Coordinar las facetas con 751 y 778.
- 882, [emoji](../../formularios/emoji/plan.md). Aprobado el 01/01/2027. Elegir, cambiar y quitar con permisos actuales. Primero aplicación y luego WhatsApp simulado tras medir límites. Mantener el nombre y omitir el emoji si excede el largo. Requiere turno de migración.
- 883, explicación segura de errores. Ante envío incierto verificar antes de repetir.
- 884, borradores. Incluir nota de WhatsApp y adjunto sin texto en el Asistente. Esc y seguir conservan, descartar cambia sin arrastrar datos y perder acceso purga el contenido.
- 887, enlaces reales por rol en otra pestaña. Comprobar lectura sin edición y permiso retirado antes de abrir.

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

- IA es dueña de E1b. H5 añade examen y medición. P0 y KAN-477/784 prueban partición, túneles y tempdb. P2 separa proveedor, gasto y cuota. El [motor](../../inteligencia-artificial/etapas/ia-base-comun/plan.md#motor) aplica la decisión 340 tras E1b y antes de E2. P3 conserva el criterio y prueba continuidad y toma humana sin reimplementar el menú. P5 mantiene delegación separada de KAN-341. P6 revalida datos, definiciones verificadas y acceso del operador. [KAN-476](../22/plan.md#kan-476--mcp-saliente) cubre cliente externo. No habilitar SQL libre, red abierta ni búsqueda de tablas por el modelo.
- En 9, 13 y 22 usar KAN-853/854, una sola medición en E10 autorizada. Comparar 10 y 35 minutos de silencio tras estabilizar, con una y dos réplicas, versiones distintas, sin sesión y con una pantalla abierta. Separar viajes, CPU, latidos y temporizadores sin SQL por proceso de descubrimiento periódico, que sigue en cero para las familias migradas. Verificar primera entrega tras silencio. Informar USD evitables al mes y porcentaje del total atribuible según tarifa y región. Decide el titular antes de cambiar algo. 835 mide un turno en curso y 856 espera bases adicionales.
- 810 para vigencia por número. 792 para reentrada en catálogo. 65 para conservación y baja. 811 y 812 para borrador y páginas parciales de Jira. 795 para constancia, IVA y PDF. 808 solo datos, permisos, módulos y corte reversible. Los arreglos chicos ya repartidos mantienen dueño.
- Conservar controles de campos ocultos, bajas, invitación con vista previa, URL de Chats, cierre del menú, motivo a pedido, RabbitMQ, distribución del CI, YamlDotNet y complejidad. Solo revisar compatibilidad de planillas sin destinatario en 872. Sin reporte concreto no diseñar motor de pantalla. Conservar administración, avisos y correo N3/282. Circuitos esperan 827. Sin código privado ni cálculo sectorial. La reorganización de origen ya publicada, las pruebas de estadísticas, JIT y retiro de módulos son referencias técnicas, no cambios de plataforma.

## Atención · comprobaciones de la spec

| Tarea | Alcance |
|---|---|
| B1 | Recibo vacío y lista vigente sin pase automático en KAN-876 |
| B2 | Validación de cortesía en KAN-877 |
| F1 | Contrastar respuesta y motivo en los dos casos |

| Caso | Tareas responsables |
|---|---|
| [WA-01](spec.md#aceptación-de-contrato) | B1, B2, F1 |
| [WA-02](spec.md#aceptación-de-contrato) | B1, B2, F1 |

## Cierre

Para cada tarea, primero prueba dirigida que falle o comprobación que descarte la hipótesis. Dos organizaciones y empresas, revocación en curso, doble toque, módulo ausente y dos versiones. Hacer pruebas con dobles y documentar lo observable en las fichas y páginas del ticket al implementar. La verificación en dispositivos y con proveedores reales queda separada y autorizada. No duplicar el backlog ni dar un diseño por aprobado por haberlo montado.
