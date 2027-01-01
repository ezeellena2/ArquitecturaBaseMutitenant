# E10-R · Gestión del ciclo de vida de los datos, históricos y escalabilidad

> Premisas · 🔴 0 · 🟡 0

**Estado:** en curso · 2026-12-31 · R01 y R02 en revisión. R03–R12 pendientes.


**Spec:** [Históricos y capacidad](spec.md)

## 1. Qué es

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Qué resuelve y para quién](../../../rules/documentacion.md) | Sí | R02a · Aplicar el ciclo de vida a todo desarrollo desde el plan | preguntas.mjs | Crear incorpora la fila obligatoria | Hecho · docs/plans/plantilla.md · scripts/arneses/alinear-etapas/premisas.test.mjs · HR-01 creó la pregunta obligatoria dentro del paso 3 |
| ★ [Qué queda afuera](../../../rules/capas-y-flujo.md) | No | No se mueven datos ni se cambia el producto | — | — | Revisado · No se mueven datos ni se cambia el producto |
| ★ [Qué puede fallar](../../../rules/result-y-errores.md) | Sí | R02b · Rechazar omisiones sin frenar correcciones históricas | preguntas.mjs | La edición antigua conserva su estado | Hecho · scripts/arneses/reglas/premisas.mjs · scripts/arneses/alinear-etapas/premisas.test.mjs · HR-01 distinguió edición previa y nueva parte de la spec en índice y PR |

## 2. Módulo

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Va en el núcleo o es un módulo](../../../rules/modulos.md) | No | El control pertenece al repositorio y no se despliega | — | — | Revisado · El control pertenece al repositorio y no se despliega |
| ★ [Se quita sin romper nada](../../../rules/modulos.md) | No | Sin módulo de producto ni descubrimiento de acciones | — | — | Revisado · Sin módulo de producto ni descubrimiento de acciones |
| ★ [A quién necesita y quién lo necesita](../../../rules/modulos.md) | Sí | R01 · Clasificar el modelo EF y enlazar H01 | StorageLocationTests.cs | Contrastar modelo y política. Impedir nuevas candidatas en H01 | Hecho · scripts/arneses/reglas/documentacion.mjs · scripts/arneses/reglas/calidad.test.mjs · HR-02 rechazó una candidata nueva en H01. El contraste del snapshot cubrió 212 tablas en 76 familias |
| ☆ [Se prende por organización](../../../rules/modulos-habilitados.md) | No | No hay interruptor por organización para una regla de ingeniería | — | — | Revisado · No hay interruptor por organización para una regla de ingeniería |
| ☆ [Podría separarse como servicio](../../../rules/capas-y-flujo.md) | No | No hay carga de ejecución que separar | — | — | Revisado · No hay carga de ejecución que separar |

## 3. Datos y seguridad

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [De quién es cada dato](../../../rules/multitenancy.md) | Después | R09 · Conservar clases RLS y ámbito central o dedicable | — | — | Derivado · R09 |
| ★ [Permisos](../../../rules/permisos.md) | Después | R07 · Revalidar al leer y entregar con organización y empresa | — | — | Derivado · R07 |
| ★ [Base y migración, con dos versiones a la vez](../../../rules/persistencia-ef.md) | Después | R05 · Ensayar expansión compatible antes de particionar | — | — | Derivado · R05 |
| ★ [Datos personales, exportar, baja de la cuenta y fin de la membresía](../../../rules/datos-personales.md) | Después | R06 · Respetar retenciones y bajas también al restaurar | — | — | Derivado · R06 |
| ★ [Auditoría](../../../rules/auditoria.md) | Después | R07 · Registrar verificación y bloqueos antes de retirar | — | — | Derivado · R07 |
| ★ [Crecimiento e históricos a diez años](../../../rules/ciclo-de-vida.md) | No | No genera ni consulta datos crecientes · R01 y R02 leen definiciones del modelo y archivos de Git sin consultar filas de producto. R03–R12 se evalúan por familia en los anexos y antes de activarlas | — | — | Revisado · Los controles operan sobre metadatos y casos sintéticos. No se activa una ruta de datos |

## 4. Reglas del negocio

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Validaciones y errores](../../../rules/validacion.md) | Sí | R02c · Señalar la pregunta inválida y su línea en el CLI | preguntas.mjs | Falta de evaluación da bloqueo | Hecho · scripts/arneses/alinear-etapas/preguntas.mjs · scripts/arneses/alinear-etapas/premisas.test.mjs · El CLI identificó la fila faltante en E10-R y pasó al completarla |
| ★ [Dos personas a la vez y no repetir](../../../rules/concurrencia.md) | Después | R07 · Excluir réplicas y reanudar por lote sin duplicados | — | — | Derivado · R07 |
| ☆ [Fechas, montos, monedas, teléfonos e identificación fiscal](../../../rules/fechas-y-zonas.md) | Después | R08 · Resumir por día civil de la organización | — | — | Derivado · R08 |
| ☆ [Límites que se cambian en pantalla](../../../rules/validacion.md) | Después | R06 · Mantener políticas aprobadas en Plataforma | — | — | Derivado · R06 |

## 5. Pantallas

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Diseño aprobado](../../../rules/documentacion.md) | No | Sin pantallas nuevas ni cambios gráficos | — | — | Revisado · Sin pantallas nuevas ni cambios gráficos |
| ★ [Textos y traducciones](../../../rules/textos-y-traducciones.md) | No | Solo mensajes internos de herramientas de desarrollo | — | — | Revisado · Solo mensajes internos de herramientas de desarrollo |
| ★ [Paginado, búsqueda y filtros](../../../rules/paginado-y-busqueda.md) | Después | R03 · Preservar filtros y totales de clientes anteriores | — | — | Derivado · R03 |
| ★ [Celular y accesibilidad](../../../rules/tests.md) | No | Sin componentes ni acciones de interfaz | — | — | Revisado · Sin componentes ni acciones de interfaz |
| ☆ [Marca](../../../rules/integrarse-con-lo-comun.md) | No | La marca no cambia con la revisión de planes | — | — | Revisado · La marca no cambia con la revisión de planes |
| ☆ [Inicio](../../../rules/integrarse-con-lo-comun.md) | No | No se agregan accesos al inicio | — | — | Revisado · No se agregan accesos al inicio |
| ☆ [Ver cambios sin recargar](../../../rules/concurrencia.md) | No | Sin cambios visibles que difundir | — | — | Revisado · Sin cambios visibles que difundir |

## 6. Avisos

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Campana y «Para resolver»](../../../rules/integrarse-con-lo-comun.md) | No | Los hallazgos se leen localmente o en CI | — | — | Revisado · Los hallazgos se leen localmente o en CI |
| ☆ [Correo](../../../rules/emails.md) | No | Sin comunicación a cuentas | — | — | Revisado · Sin comunicación a cuentas |
| ☆ [WhatsApp](../../../rules/integrarse-con-lo-comun.md) | No | Sin mensajes a personas ni plantillas | — | — | Revisado · Sin mensajes a personas ni plantillas |
| ☆ [Recordatorios y demoras](../../../rules/trabajos-de-fondo.md) | No | Sin agendamiento de avisos al usuario | — | — | Revisado · Sin agendamiento de avisos al usuario |

## 7. IA

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Preguntar](../../../rules/capas-y-flujo.md) | No | No se registra una consulta de producto para el arnés | — | — | Revisado · No se registra una consulta de producto para el arnés |
| ★ [Pedir que lo haga](../../../rules/capas-y-flujo.md) | No | Ninguna acción de aplicación ejecuta herramientas del repositorio | — | — | Revisado · Ninguna acción de aplicación ejecuta herramientas del repositorio |
| ★ [Ícono en la pantalla](../../../rules/capas-y-flujo.md) | No | Sin pantalla de producto ni punto de entrada | — | — | Revisado · Sin pantalla de producto ni punto de entrada |
| ★ [Usarlo desde Claude u otra IA](../../../rules/integrarse-con-lo-comun.md) | No | Solo herramientas internas sin acceso externo de usuario | — | — | Revisado · Solo herramientas internas sin acceso externo de usuario |
| ★ [Ayuda](../../../rules/documentacion.md) | No | Sin flujo de ayuda nuevo | — | — | Revisado · Sin flujo de ayuda nuevo |
| ★ [MCP](../../../rules/api-http.md) | No | Sin herramienta MCP nueva para desarrollo interno | — | — | Revisado · Sin herramienta MCP nueva para desarrollo interno |
| ☆ [Por WhatsApp](../../../rules/permisos.md) | No | Sin acceso al repositorio por un canal de producto | — | — | Revisado · Sin acceso al repositorio por un canal de producto |
| ☆ [Reportes](../../../rules/paginado-y-busqueda.md) | Después | R08 · Preservar permisos y límites al resumir informes | — | — | Derivado · R08 |

## 8. Por detrás

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ☆ [RabbitMQ](../../../rules/rabbitmq.md) | Después | R08 · Consumir eventos idempotentes por organización | — | — | Derivado · R08 |
| ☆ [Hangfire](../../../rules/trabajos-de-fondo.md) | Después | R07 · Programar mantenimiento sin superposición | — | — | Derivado · R07 |
| ☆ [Caché en Redis](../../../rules/cache.md) | Después | R09 · Invalidar generaciones al cambiar de destino | — | — | Derivado · R09 |
| ☆ [Cuotas](../../../rules/cuotas.md) | Después | R10 · Separar la saturación de una organización del resto | — | — | Derivado · R10 |
| ☆ [Archivos](../../../rules/archivos.md) | Después | R07 · Validar objetos y referencias antes del corte | — | — | Derivado · R07 |
| ☆ [Formularios](../../../rules/integrarse-con-lo-comun.md) | Después | R04 · Medir planes de respuestas vigentes y revisiones | — | — | Derivado · R04 |
| ★ [Paneles de Plataforma, si hay trabajos](../../../rules/trabajos-de-fondo.md) | Después | R10 · Observar avance y errores por trabajo sin exponer datos | — | — | Derivado · R10 |
| ★ [Registros](../../../rules/logs.md) | Después | R10 · Medir sin identificadores ni contenido de registros | — | — | Derivado · R10 |
| ★ [Volumen y varias copias](../../../rules/rendimiento.md) | Después | R11 · Probar sesgo, concurrencia y aislamiento | — | — | Derivado · R11 |

## 9. Código

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Capas](../../../rules/capas-y-flujo.md) | No | No cambia ninguna dependencia entre capas de la aplicación | — | — | Revisado · No cambia ninguna dependencia entre capas de la aplicación |
| ★ [SOLID y responsabilidades](../../../rules/capas-y-flujo.md) | No | No hay servicios nuevos de negocio | — | — | Revisado · No hay servicios nuevos de negocio |
| ★ [Patrones y piezas que ya existen](../../../rules/duplicacion.md) | Sí | R02d · Reutilizar catálogo y detector del cambio | preguntas.mjs | El catálogo cubre la ficha | Hecho · scripts/arneses/alinear-etapas/detectores/premisas.mjs · scripts/arneses/alinear-etapas/premisas.test.mjs · Las fuentes de la plantilla cubren las fichas y el detector avisa al retomar |
| ★ [Inyección de dependencias](../../../rules/capas-y-flujo.md) | No | Sin registros nuevos de servicios en el producto | — | — | Revisado · Sin registros nuevos de servicios en el producto |
| ☆ [Librería antes que código propio](../../../rules/duplicacion.md) | No | Se reutilizan Node y EF sin dependencias nuevas | — | — | Revisado · Se reutilizan Node y EF sin dependencias nuevas |

## 10. Cierre

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Pruebas que pueden fallar](../../../rules/tests.md) | Sí | R02e · Probar respuestas válidas, ausentes y exclusiones | preguntas.mjs | El cierre exige el caso y su resultado | Hecho · scripts/arneses/alinear-etapas/preguntas.mjs · scripts/arneses/alinear-etapas/premisas.test.mjs · HR-01 aceptó la exclusión concreta y rechazó índice o ensayo ausente y cierre sin resultado |
| ★ [Manual y documentación](../../../rules/documentacion.md) | Sí | R02f · Vincular la regla y su verificación sin cambiar el manual de uso | plantilla.md | Las diez tablas remiten a reglas vigentes | Hecho · docs/rules/ciclo-de-vida.md · scripts/arneses/alinear-etapas/premisas.test.mjs · Diez pasos y referencias completas. El sitio se generó con la ficha y la decisión |
| ★ [Qué se le muestra a Ezequiel](../../../rules/tests.md) | Sí | R02g · Entregar el plan y las brechas de validación en el PR | programa.mjs | La etapa se reconoce con su spec | Hecho · scripts/arneses/coordinador/etapas.mjs · scripts/arneses/coordinador/programa.test.mjs · El coordinador reconoció E10-R, su plan y spec sin exigir H02 ni condicionar E10 |

## Forma de trabajo

**K0** contrasta [familias](crecimiento.md), [lectores y clientes](consultas.md) y [limpiezas](../../../architecture/limpiezas-y-retencion.md) con el corte elegido. **K1** mantiene los contratos de la [spec](spec.md) y [ADR 0084](../../../decisions/0084-ciclo-de-vida.md). Si cambia producto, decidir antes del tramo afectado. Hoy se eligen la base compartida y los controles existentes ampliados. El costo y el riesgo de separar datos se justifican por medición.

- **A · Ahora**. R01 y R02 aplican a todo desarrollo. No modifican la aplicación.
- **B · Antes de abrir**. Verificar rutas críticas del lanzamiento, retenciones aplicables, índices, capacidad, carga representativa y restauración en el [ensayo de E10](../../despliegue/10-despliegue/plan.md). Resolver incumplimientos medidos en ese alcance. La deuda previa identificada sigue visible.
- **C · Preparar crecimiento**. Completar clasificación, comparar alternativas y ensayar con datos sintéticos. No frena B.
- **D · Activar por evidencia**. Solo después del ensayo, autorización operativa y [criterios de capacidad](spec.md#observabilidad-y-capacidad). Ni los mil millones de filas ni una mudanza son requisito para lanzar.

## Contrato

| Caso | Tareas responsables |
|---|---|
| [HR-01](spec.md#aceptación-de-contrato) | R02 |
| [HR-02](spec.md#aceptación-de-contrato) | R01–R02 |

Hoy no se agregan rutas, permisos, contratos de usuario, proveedores ni cambios de esquema. Conservá total, filtros, zona y estado visible. Si hace falta un lector nuevo, desplegá primero el contrato aditivo y lectores compatibles, después el escritor y cliente. Retirá lo viejo en otra versión tras medir adopción y ensayar vuelta atrás. Seguí [migración](../../../guides/migracion.md).

## Back

| Entrega | Estado y dependencia | Objetivo, archivos y riesgo | Activación, prueba, aceptación y vuelta atrás |
|---|---|---|---|
| R01 · A | En revisión, H01 | Compartir inventario con H01, cruzar Growth de StorageLocationTests y TableRetentionTests. Riesgo de tablas ocultas o sin política | Toda tabla del modelo tiene familia. Probar familias ausentes, marca, política e índice inválidos. Corregir clasificación sin tocar esquema |
| R02 · A | En revisión, R01 para cobertura | Extender plantilla, preguntas, detectores, reglas y revisión de agentes. Evitar omisiones y bloqueo masivo | Probar plan nuevo, exclusión, cierre y planes anteriores. Verificar en índice y CI con pruebas de premisas, listados y calidad. Ante falso positivo ajustar detector con regresión |
| R03 · B/C | Pendiente, R01 | Clasificar candidatas de H01 y resolver por lector [12 excepciones y tres hallazgos](consultas.md). Riesgo de cambiar el total o perder filas | Medir primero las rutas de lanzamiento. Aplicar pruebas por fila y cliente. Conservar lector anterior hasta paridad. Ampliar marca al confirmar crecimiento |
| R04 · B/C | Pendiente, R01 y filtros de cada R03 | Contrastar cinco excepciones de planes, configuraciones EF y lectores con índices reales. Evitar amplificar escritura | QueryIndexPlanTests y pruebas de [cada ruta](consultas.md). Comparar buffers, WAL y p95 antes y después. Retirar solo el índice nuevo si empeora |
| R05 · C/D | Pendiente, R04, R06, R10 y ensayo R11 | Prototipo de [particionado](spec.md#particionado) en Persistence, migración y trabajos. Riesgo de romper PK, FK y unicidad | Solo si R04 no alcanza. Comparar cantidad, identidad, RLS, versión anterior y costo. Mantener origen hasta conciliar y ensayar retorno |
| R06 · B/C | Parcial, R01 | Conciliar TableRetention.txt, PersonalDataPurgeTests, políticas por familia y organización y [transporte B13](../../trabajos-de-fondo/10-tareas-de-plataforma/retencion-del-transporte.md). Evitar purga indebida o reenvío | Validar límites temporales, baja, suspensión y referencias. Reducir deuda con prueba por tabla. Ante dudas detener el lote y mantener la política vigente |
| R07 · C/D | Pendiente, R06 y R10 | Implementar [archivo verificable](spec.md#archivo-y-recuperación) en Persistence, IFileStore y trabajos comunes. Riesgo de pérdida o doble lectura | Requiere ahorro medido, plazo aprobado y R12 en laboratorio. Inyectar caída en cada transición. Conservar un único origen visible. Revertir por manifiesto y restauración comprobada |
| R08 · C/D | Pendiente, R03, R04, R06 y R10 | [Resúmenes](spec.md#agregados-y-reportes) en readers, datasets y consumidores de la [mensajería](../../trabajos-de-fondo/10-mensajeria/plan.md). Riesgo de totales viejos o filtrado insuficiente | Activar por consulta reiterada fuera de perfil. Exigir conciliación tras duplicados, baja y corrección. Volver a lectura directa acotada |
| R09 · C/D | Pendiente, R01 y R06. Activación con H08 | Incorporar al [traslado](../10-almacenamiento-hibrido/plan.md) historial, políticas, adjuntos, referencias y manifiestos. Evitar destinos divergentes | Solo al retomar E10-H. Ida, vuelta, falla de catálogo y acceso cruzado según ADR 0084. Conciliar antes de reabrir. H02–H10 en pausa |
| R10 · B/C | Parcial, R01 | Completar [métricas](spec.md#observabilidad-y-capacidad) sobre scripts/auditoria y telemetría. Riesgo de cardinalidad y costo | Probar muestreo, alerta y recuperación en destino. Comparar con y sin instrumentación. Desactivar desglose costoso sin perder alertas esenciales |
| R11 · B/C | Parcial, R10 | Ampliar scripts/carga y pruebas de integración con [matriz progresiva](spec.md#ensayo-reproducible). Evitar extrapolación y daño a otras organizaciones | Ejecutar por escalón permitido, detener al primer incumplimiento y restaurar semilla. Ensayar alternativas por separado antes de activarlas |
| R12 · B/D | Pendiente, R06 y R10. Añadir R07–R09 según mecanismo | Restaurar base, archivos y claves con runbook, verificar conciliación y aislamiento. Evitar pérdidas, reenvíos o reaparición de datos borrados | En B probar el sistema actual. En D repetir por nivel antes del corte. Exigir A15.4 y cero fuga. Si falla, aislar copia y conservar destino vigente |

## Front

R03, R04 y R08 incluyen los consumidores de [cada consulta](consultas.md). Comprobar permisos, cursor, resultados vacíos, regreso y descargas con dos versiones. Sin cambios visuales en A. Para cualquier pantalla nueva obtener primero el tablero aprobado.

## IA, reportes y MCP

Aplicar la [matriz](spec.md#acciones-del-asistente). R01–R02 no exponen acciones. Para cada ampliación comprobar retiro de módulo, identidad, revocación en vuelo y límites equivalentes en todos los canales.

## Textos para los chats

- **Contrato y back**. Tomá una fila habilitada y sus subcasos. Revisá dependencias y fichas, escribí la prueba roja y la implementación mínima. Probá aislamiento, repetición y reversión. Cerrá con prueba dirigida y build en tu turno.
- **Front**. Acordá el contrato con back, reproducí los casos del anexo y comprobá la versión anterior. Corré tests dirigidos, tipos y lint. No reemplaces un total visible sin decisión de producto.
- **Revisión**. Contrastá el diff de ambos repos con las tres listas, detector y pruebas. Aplicá revisión adversarial a datos, acceso y efectos externos. Seguí programación, revisión, correcciones, última lectura y cierre del [conductor](../../../guides/conducir-una-etapa.md). Entregá por PR y separá Código listo de Verificada.

## Verificación de la etapa

Verificar A con los casos HR-01 y HR-02, enlaces, premisas y CI. Verificar B en destino autorizado según el corte de E10. Para C y D registrar resultados de la matriz y retorno antes de activar. Marcar desconocido como pendiente. No usar producción para ensayos de carga ni ejecutar proveedores reales desde esta entrega.
