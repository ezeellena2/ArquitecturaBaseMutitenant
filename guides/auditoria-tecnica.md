---
title: "Cómo auditar el back y el front"
sidebarTitle: "Hacer una auditoría"
icon: "list-checks"
description: "Los casos de cada área y cómo se completan."
---

Esta guía permite producir un informe por área con el [método de cálculo](/features/auditoria-tecnica) y decidir qué conviene corregir. Empezá por el [tablero local](/operations/auditoria-tecnica) y completá los casos que necesitan revisión manual. El [plan](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/auditoria/plan.md) detalla la automatización pendiente.

## 1. Fijá el alcance

Anotá ambos commits, fecha UTC, versión del catálogo, módulos, perfiles, escenarios, horizonte, topología, datos sintéticos y presupuestos. Enumerá las rutas, pantallas, trabajos, tablas, archivos, colas e integraciones de cada módulo presente. Incluí núcleo, Plataforma, Formularios, WhatsApp, Asistente, reportes, MCP, integraciones y avisos según lo implementado en el corte. Separá lo que todavía está en planes. Para una revisión formal, seguí la [ficha del desarrollo](/guides/revisar-arquitectura#la-ficha-del-desarrollo).

Tomá las metas del contrato, CI, reglas y [escenarios de carga](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/carga/README.md). Si falta una meta, conservá la medición y dejá el control sin verificar hasta acordarla. Registrar un valor de referencia no lo convierte en un límite aprobado.

## 2. Reuní evidencia una sola vez

Consultá [fuentes y gráficos](/operations/auditoria-tecnica) para identificar los informes disponibles y los conectores que faltan.

Buscá primero el CI, los informes de mutantes, contratos, pruebas de integración y recorridos del mismo corte. Revisá qué casos cubren. Si un informe corresponde a otra versión, usalo solo como antecedente. Trabajá sobre copias limpias en `.local/`, con una sola corrida pesada por vez, bases desechables, proveedores simulados y secretos de prueba. Un proveedor real requiere autorización. Nunca uses producción para carga, simulación de fallas ni restauración.

Para **Hoy**, distinguí el resultado de una copia del ensayo con al menos dos copias, base y Redis compartidos. El runner actual de carga levanta una copia y eleva las cuotas. Por sí solo deja pendientes la concurrencia distribuida y las cuotas normales. Para **Gran escala**, fijá por separado volumen, concurrencia, duración, hardware y costo. No extrapoles desde el primer ensayo.

## 3. Evaluá los 64 controles

Catálogo v1. Cada columna tiene una clave estable dentro del área. Por ejemplo, `A07.3` evalúa la versión anterior con el esquema nuevo. Para cada celda, identificá los casos obligatorios y su evidencia antes de emitir el veredicto. Una alerta pendiente de confirmar deja el caso sin verificar. Un fallo probado alcanza para declarar incumplimiento aunque falten otros casos, que se listan aparte.

| Área | 1 | 2 | 3 | 4 |
|---|---|---|---|---|
| A01 · Calidad del back | La solución compila sin advertencias | Se respetan dependencias entre capas y módulos | Duplicación y complejidad respetan los límites del repo | Se revisaron las alertas de fiabilidad y no queda un defecto confirmado |
| A02 · Calidad del front | TypeScript y lint pasan | Se respetan los límites entre módulos | No quedan referencias rotas ni elementos huérfanos confirmados | La compilación de producción y los contratos generados coinciden con el corte |
| A03 · Pruebas | Pasan las suites dirigidas y completas requeridas | Los casos críticos tienen prueba de éxito y rechazo | Se revisaron huecos de cobertura en las rutas cambiadas y se probaron las ramas de riesgo | No queda un mutante relevante confirmado sin detectar en el alcance declarado |
| A04 · Seguridad y dependencias | No quedan secretos confirmados en el alcance | Sin defectos de seguridad confirmados pendientes en el análisis estático | Dependencias directas, transitivas e imágenes inventariadas y sin avisos aplicables pendientes de tratamiento | Licencias identificadas y excepciones revisadas por el responsable |
| A05 · Identidad y permisos | Ingreso, renovación y cierre respetan el contrato | Los permisos efectivos se actualizan al cambiar el acceso | Los rechazos distinguen sesión ausente, acceso incompatible y recurso ajeno | Plataforma exige sus propios permisos y registra el acceso a una organización |
| A06 · Aislamiento | La matriz de rutas confirma la separación de organizaciones | Políticas de PostgreSQL y claves coinciden con cada clase de dato | Lo compartido y lo público muestran solo las proyecciones permitidas | Al cambiar de organización se descartan datos y respuestas pendientes del contexto anterior |
| A07 · Datos y migraciones | Modelo, snapshot y esquema migrado coinciden | Restricciones e índices sostienen las consultas y relaciones del alcance | La versión anterior sigue operando con el esquema nuevo | La nueva lee datos anteriores y la reversión de la aplicación conserva las escrituras compatibles |
| A08 · Contrato y recorridos | OpenAPI coincide con los consumidores y las respuestas observadas | Errores y validaciones respetan el formato de cada ruta | Las operaciones repetibles conservan el efecto único documentado | Los recorridos de los perfiles y módulos incluidos llegan al resultado esperado |
| A09 · Concurrencia y mensajería | Dos ediciones simultáneas respetan la versión | Dos réplicas no duplican el efecto de un trabajo | Una interrupción permite retomar sin perder ni duplicar efectos | Orden, reintentos y entregas inciertas conservan el estado previsto |
| A10 · Caché y cuotas | La invalidación se propaga entre réplicas | Las claves respetan cuenta, organización y alcance | Las cuotas compartidas se aplican con su configuración normal | La indisponibilidad de Redis sigue la política documentada |
| A11 · Rendimiento del back | Pasan las metas p95 de cada operación en el perfil acordado | Errores y comprobaciones satisfacen las metas de carga | El escenario de vecino ruidoso respeta las metas por organización | Planes SQL, esperas y uso de pools se mantienen dentro del presupuesto acordado |
| A12 · Experiencia del front | Se cumplen los presupuestos de tamaño y carga | Los recorridos de teclado, foco y etiquetas pasan junto al análisis automático | Los flujos se completan en los dos anchos y con ambos idiomas | Las navegaciones repetidas respetan el presupuesto de memoria y latencia |
| A13 · Privacidad y archivos | Se cumple la minimización en registros y exportaciones | Descarga, vínculo y eliminación respetan los permisos del archivo | La retención y la supresión cubren las copias previstas | Los documentos e informes omiten secretos y datos personales ajenos al caso |
| A14 · Integraciones, IA y MCP | Cada acción respeta permisos, alcance y confirmación | Los reportes y las lecturas mantienen su alcance y no escriben | Los fallos simulados de Meta, correo e IA respetan plazos y reintentos | Consumo, cuotas y costos se pueden atribuir al alcance correcto |
| A15 · Resiliencia y recuperación | Se mantiene la conducta prevista al perder una réplica | La reconexión a la base y la cola no pierde operaciones confirmadas | Una restauración aislada recupera datos, archivos y referencias consistentes | Tiempo de recuperación y pérdida observada cumplen las metas aprobadas |
| A16 · Operación y costos | Salud y disponibilidad reflejan las dependencias necesarias | Se puede seguir un caso entre API, trabajo y proveedor sin datos sensibles | Las alertas de error, cola y saturación conducen al procedimiento de atención | Costo por volumen y capacidad disponible respetan el presupuesto documentado |

Para `A05.3`, comprobá el contrato de cada ruta. En una ruta protegida, la sesión ausente da 401, el acceso incompatible o la falta de permiso propio dan 403 y un recurso ajeno da 404 igual que uno inexistente. Revisá [Permisos](/rules/permisos) y [Aislar organizaciones](/rules/multitenancy). Para `A07.3` y `A07.4` aplicá la [convivencia de versiones](/decisions/0060-dos-versiones-conviven) con datos representativos.

## 4. Contrastá con la arquitectura

Completá aparte la [matriz de 36 criterios](/guides/revisar-arquitectura) por desarrollo y horizonte. Asociá cada veredicto a controles y evidencia, incluidos los casos que requieren leer código o revisar una decisión. Un análisis automático aislado no alcanza para dar por cumplido un criterio. Los porcentajes de la matriz se calculan sobre sus propios criterios aplicables. Un mismo defecto conserva un solo identificador aunque afecte a varias vistas.

## 5. Entregá el resultado de cada fase

Actualizá las áreas afectadas con el avance, el cumplimiento demostrado, los controles pendientes y el cambio frente al corte anterior. Adjuntá los valores originales con unidades, muestras, alcance y enlaces locales. Dejá visibles las herramientas que fallaron. Probá la lectura con el [simulador](/manual/pruebas/auditoria-tecnica).

| Dato de cada hallazgo | Qué registrar |
|---|---|
| Identidad | Clave estable, área y control, módulo, horizonte, estado y responsable |
| Evidencia | Corte, ruta y línea o caso, resultado esperado y observado, contexto mínimo y prueba reproducible sin datos personales |
| Decisión | Gravedad, alcance, costo estimado, arreglo más chico que resuelve la causa y prueba de cierre |
| Seguimiento | Nuevo, confirmado, en corrección, corregido por verificar, cerrado, reabierto o descartado con motivo. Riesgo aceptado conserva responsable y fecha de revisión |

Primero atendé los críticos confirmados, como acceso indebido, pérdida de datos o efectos irreversibles duplicados. Después, los fallos que impiden un flujo habitual o incumplen una meta de Hoy. Ordená el resto por personas afectadas, frecuencia y esfuerzo. Separá mejoras para Gran escala de las necesarias para operar hoy.

## 6. Comprobá una mejora

Ejemplo ficticio. Dos réplicas enviaron dos avisos ante un único evento de prueba. Vinculá el caso con `A09.2`, anotá cuántos eventos y efectos hubo y abrí una propuesta de corrección. Tras el cambio, repetí el caso con las mismas condiciones y comprobá un único efecto. Si el caso pasa, cerrá ese hallazgo. Para publicar una comparación del área completa necesitás evidencia válida del resto de los controles para el nuevo corte.

Guardá los resultados detallados localmente. La revisión formal sigue la [ADR 0059](/decisions/0059-revision-de-arquitectura). La documentación pública contiene el método y ejemplos ficticios.
