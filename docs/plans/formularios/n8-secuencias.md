# N8 · Catálogo de eventos, empresas y secuencias (spec)

**Estado:** pendiente · [Plan de ejecución](../2026-12-15-etapa-n8-secuencias.md) · [Programa de notificaciones](../2026-12-15-notificaciones.md)

## Qué leer

[Comunicaciones](../../features/notificaciones-comunicaciones.md), [orígenes](../../features/notificaciones-integracion.md), [entrega](../../features/notificaciones-entrega.md) y [contrato común](../2026-12-15-notificaciones-contratos.md). Contrastar con `Application/Modules/Forms/Services/FormCatalogService.cs` y `src/modules/forms/pages/CatalogsPage.tsx` del front.

## Qué se construye

Configurar reglas por alcance, múltiples pasos y condiciones tipadas. Sumar orígenes sin duplicar el lenguaje de reglas de Forms.

## Pantallas

`NT-Origenes`, `NT-Secuencia`, `NT-Calendario`, `NT-Simulacion-Temporal` y sus pares móviles. El [encargo de Diseño](../2026-12-15-notificaciones-diseno.md) define las escenas, las referencias existentes y los estados de error de N8. Los nombres están pendientes de aprobación.

## Contrato

- GET R/origins y /origins/{key}/fields → esquema permitido.
- CRUD R/calendars {zone,week,exceptions}.
- PUT R/rules/{id}/sequence {sourceRevision,scope,steps,calendarId,ends,version}.
- POST R/rules/timeline {draft,example,range} → vista acotada. Variante E/rules con company.notifications.read/manage y permiso del origen.
- Notifications.Sequence.Cycle (422), Notifications.Scope.Incompatible (422), Notifications.Calendar.NoOccurrence (422).

Aplicar los prefijos, tipos, permisos, restricciones de escritura y respuestas del contrato común. K1 publica una operación por verbo y recurso con ejemplos de éxito, denegación y conflicto.

## Datos

NotificationCalendars y excepciones por fecha civil. Secuencia inmutable por revisión con StepKey estable y referencia de origen tipada. NotificationEpisodes identifica apertura y cierre. Índices por empresa, origen, episodio y próxima fecha. Al cambiar un calendario generar otra ocurrencia sin revivir las anteriores.

**Carga y aislamiento.** Limitar nodos, expansión, horizonte, repeticiones y coincidencias en pantalla. Persistir la próxima ocurrencia y resolver por rango, sin materializar años de agenda.

## Pasos

1. Publicar catálogo filtrado por acceso, empresa, versión y módulo. Agregar cambios de opciones publicadas, vencimientos, documentos pendientes y eventos de conversación. El área declara la transición y los campos permitidos. Los cálculos y condiciones sobre preguntas se resuelven en Forms y solo exponen hechos autorizados. Una importación de opciones genera una serie recuperable por lote con identificadores estables.

2. Permitir espera relativa, fecha del origen, calendario semanal o mensual, horario laboral y feriados configurados por zona. Para un día mensual inexistente, usar el último día del mes y mostrarlo en la simulación. Próximo día hábil sin superar vigencia. Admitir ramas tipadas, secuencia de escalamiento, agrupación, límite de repeticiones, final por acuse, respuesta o resolución y alternativa ante rechazo inequívoco. Grafo finito sin ciclos, referencias a sí mismo ni reactivación por su propia entrega.

3. Habilitar delegación por empresa solo en hechos con autoridad empresarial explícita. Roles organizacionales efectivos y asignaciones AnyCompany o SpecificCompany de la empresa concreta. Una lista de empresas del respondente no concede visibilidad. Una regla multialcance conserva proyecciones separadas. Exigir autorización sobre cada alcance al crear, editar y simular.

## Acciones del asistente

notificationcalendars.create/edit/remove@1 y notificationsequences.edit@1. Acciones diferenciadas por empresa con requisito Company. org_notification_origins@1 y org_notification_timeline@1. Dataset por empresa solo tras filtro base. MCP consulta y guarda borradores dentro del alcance. No entregar el grafo al modelo como código.

La [matriz de exposición](../2026-12-15-notificaciones-contratos.md#asistente-reportes-y-mcp) define qué se puede guardar, listar e invocar. Los identificadores son de diseño hasta contrastar el catálogo en K1.

## Qué verificar al arrancar

N7 y módulos de Forms, catálogos y atención. Verificar permisos efectivos y la semántica empresarial real de cada origen. Definir calendario de negocio con datos de referencia.

## Decisiones tomadas

Catálogo cerrado de tipos registrados y combinaciones configurables. La delegación por empresa se propone para orígenes con autoridad explícita. Ver [decisiones de producto y propuestas técnicas](../2026-12-15-notificaciones.md#decisiones-y-alcance) para distinguir su estado.

## Fuera de esta etapa

Ejecución arbitraria de scripts o consultas SQL y atribuir propiedad de un registro a sus filtros.

## Cómo se cierra

Publicar y renombrar una opción sin duplicar. Probar Norte y Sur con una membresía revocada, filtro omitido y recurso transversal. Simular fin de mes, feriado, hora repetida, acuse tardío y un ciclo. Cancelar una secuencia tras corregir el caso.

Aplicar la [matriz de verificación](../2026-12-15-notificaciones-verificacion.md). Registrar por separado Código listo y Verificada.

## Requisitos previos

Validar los puntos del arranque en K0, el tablero de N8 con sus estados y el contrato de K1 antes de implementar en paralelo.
