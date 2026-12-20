# N2 · Recordatorios y escalamientos (spec)

_Consolidación · 2026-12-20 · Clave `n2-escalamientos`_

**Estado:** pendiente · [Plan de ejecución](plan.md) · [Programa de notificaciones](../../plan-maestro.md)

## Qué leer

1. [N1 · Bandeja e historial del núcleo](../n01-bandeja/spec.md). Confirmar las capacidades usadas en K0.
2. Leer el [contrato común](../../contratos.md), las [decisiones aprobadas](../../plan-maestro.md#decisiones-y-alcance) y [orígenes e integraciones](../../../../features/notificaciones-integracion.md).
3. Fichas específicas para las tareas de esta etapa. [trabajos-de-fondo](../../../../rules/trabajos-de-fondo.md), [concurrencia](../../../../rules/concurrencia.md), [modulos](../../../../rules/modulos.md), [modulos-habilitados](../../../../rules/modulos-habilitados.md), [fechas-y-zonas](../../../../rules/fechas-y-zonas.md). Aplicar además las [reglas por frontera](../../verificacion.md).
4. Referencias verificadas en el árbol del proyecto. `Application/Modules/Forms/Services/FormApprovalService.cs`, `Application/Modules/Forms/Services/FormApprovalsNotificationSource.cs`, `src/modules/forms/pages/FormRulesPage.tsx`. Las rutas de destino del plan se crean o adaptan durante la implementación.

5. [Reglas y avisos](../../reglas-y-avisos.md), [creación asistida](../../creacion-asistida.md) y [entrega programada](../../entrega-programada.md). Aplicar al alcance de N2 y a las funciones ya disponibles.

## Qué se construye

Entregar recordatorios gratuitos y un primer escalamiento de aprobaciones por campana. Instalar y retirar la automatización sin afectar al núcleo.

Cada escalamiento consulta al dueño del caso al abrir, al vencer y antes de mostrar.

**Condición de seguridad.** Usar TenantId del espacio Personal con el turno registrado y guardar propietario en la fila. Reservar Lane a definiciones que lo declaren. La espera por hora no ocupa hilo ni conexión. Para una fecha conocida, el outbox registra la entrega diferida al guardar. El calendario calcula recurrencias. El rescate técnico depende de la familia de transporte.

## Pantallas

**Alcance visual del 20/12 · [AV-02C](#aceptación-de-contrato) · F3–F6.** 06–09. Diferenciar titular, autor y autoridad de la regla. Al retirarse el autor, mostrar continuidad o pausa por falta de autoridad. Simular y comparar alcance, fecha local y UTC antes de publicar. Mantener la pausa corregida de 06 y la reanudación solo para hechos nuevos. [Criterio de Diseño](../../diseno/general.md#variantes-compartidas).

**[NA-Revision aprobada el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado).** `variantes` con `NA-Condiciones`, `NA-Impacto`. Cada ID incluye su par `M-` en las cuatro marcas del inventario. Conservar la pausa de 06 y la opción inicial «Solo nuevos».

**Presentación de base.** [V3B](../../diseno/n1-n3.md) aprobada el 17/12/2026. Pasos 04–09 de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4e24969db7befa02e90204ebdecc91e3a0eb398f/docs/design/recorridos/v3b-escritorio.json) y [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4e24969db7befa02e90204ebdecc91e3a0eb398f/docs/design/recorridos/v3b-telefono.json) en las cuatro marcas. Usar `V3B-Recordatorios`, `V3B-Recordatorio`, `V3B-Reglas`, `V3B-Regla`, `V3B-Simulacion`, `V3B-Agenda` y sus pares con prefijo `M-` en el [manifiesto](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4e24969db7befa02e90204ebdecc91e3a0eb398f/docs/design/estudio/V3B-Notificaciones/canvas.json). El paso 118 conserva la pausa corregida de la pantalla 06. Los identificadores NT de abajo mantienen la trazabilidad con la decisión de origen.

[Seguimiento de Diseño](../../diseno/general.md). [Versión aprobada del lienzo](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f94dcf70d804b29254cb0837c0d89e5c6d950047/docs/design/estudio/NT-Bandeja/canvas.json) (front `f94dcf70`). Recorridos de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f94dcf70d804b29254cb0837c0d89e5c6d950047/docs/design/recorridos/avisos-n02-escritorio.json) y [teléfono](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f94dcf70d804b29254cb0837c0d89e5c6d950047/docs/design/recorridos/avisos-n02-telefono.json).

**Aprobación de producto del 16/12/2026.** Pantallas 04–09 en Genérico, Nexobyte, Tower Travel y Del Sud. Escritorio de 1440 × 900 y teléfono de 390 × 844. Incluye la vista principal y los casos alternativos del recorrido vinculado en cada tamaño. Quedan fuera las copias, otras marcas y revisiones posteriores. La implementación y las pruebas de aplicación siguen pendientes.

Pares aprobados en orden de recorrido con el texto corregido de la pantalla 06 · `NT-Recordatorios` / `M-NT-Recordatorios` · `NT-Recordatorio` / `M-NT-Recordatorio` · `NT-Reglas` / `M-NT-Reglas` · `NT-Regla` / `M-NT-Regla` · `NT-Simulacion` / `M-NT-Simulacion` · `NT-Agenda` / `M-NT-Agenda`.

En «Pausar regla» y en «Pausa de la regla» se aprobó el mismo mensaje. «Al pausar, se cancelan los avisos pendientes que todavía pueden detenerse. Al reanudar, solo se consideran solicitudes nuevas.»

| Escena | Entrada, campos y acción | Estado alternativo y móvil |
|---|---|---|
| `NT-Recordatorios` | Avisos → Mis recordatorios. Buscar por recurso permitido y filtrar próximos, cumplidos y cancelados. Mostrar fecha local, zona, origen y estado. Acción de editar o cancelar sobre pendientes. | En teléfono agrupar por fecha civil con más resultados al final. Al vencer durante una edición cerrar el editor con el estado actual sin crear otra ocurrencia. |
| `NT-Recordatorio` | Desde un recurso registrado o desde Personal, elegir día, hora y zona. Mostrar el próximo instante efectivo y el vínculo al recurso. Confirmar, reprogramar o cancelar con versión. | En teléfono usar controles de fecha del sistema. Fecha pasada, hora inexistente, recurso revocado y doble toque tienen explicación y salida. Mostrar la corrección por cambio horario antes de guardar. |
| `NT-Reglas` | Organización → Automatizaciones y campañas → Reglas. Filtrar por origen, estado y vigencia. Mostrar revisión activa y borrador, próxima evaluación y menú de acciones. Referenciar reglas inmediatas de Forms en su editor. | Sin módulo se retira la navegación. En teléfono distinguir el estado activo del borrador. Pausar exige leer el efecto sobre el trabajo recuperable. |
| `NT-Regla` | Elegir formulario con aprobación, demora y rol de organización. Leer la frase resultante, ver vigencia y exclusiones. Guardar borrador, probar y activar desde revisión humana. | En móvil una decisión por sección. Duplicado abre la definición accesible. Si falta el rol, impedir activación y permitir corregir. No revelar miembros. |
| `NT-Simulacion` | Desde el borrador seleccionar caso autorizado, instante y zona. Presentar cronología con decisiones de ejecutar, omitir o esperar, sin listar personas ni destinos. | En móvil lista vertical. Revocar el caso durante la vista y eliminar los datos. Volver al editor sin producir entradas, cuota de envío ni auditoría de entrega. |
| `NT-Agenda` | Desde una regla o el área listar próxima fecha efectiva, origen, revisión y estado. Filtrar por rango, regla y estado. Abrir detalle autorizado de la causa. | En móvil fecha y estado primero. Mostrar atraso, cancelación por corrección y cambio de revisión. La agenda vacía explica si nunca hubo un caso elegible. |

### Navegación propuesta

| Referencia | Ruta o anfitrión | Componente de la tarea |
|---|---|---|
| `NT-Recordatorios` | `/avisos/recordatorios` | `F1` · `ReminderList.tsx` |
| `NT-Recordatorio` | Diálogo de recordatorio en `/avisos/recordatorios` | `F2` · `ReminderEditor.tsx` |
| `NT-Reglas` | `/automatizaciones/reglas` | `F3` · `AutomationRulesPage.tsx` |
| `NT-Regla` | `/automatizaciones/reglas/{id}` | `F4` · `AutomationRuleEditorPage.tsx` |
| `NT-Simulacion` | Panel de prueba en `/automatizaciones/reglas/{id}` | `F5` · `AutomationPreviewPage.tsx` |
| `NT-Agenda` | `/automatizaciones/agenda` | `F6` · `AutomationSchedulePage.tsx` |

Para crear desde una ficha con ID, el alta se abre desde su listado o editor y recibe la referencia al confirmar. En ningún caso se obtiene el acceso de la URL. Validar enlaces de retorno registrados. Si se pierde el permiso, salir sin conservar la carga en caché de otro perfil.

## Contrato

Cada fila define una operación. Leer acceso, tipos, cuota, 201, 202, concurrencia y control de integración con el [contrato común](../../contratos.md). Los campos seguidos de ? son opcionales. En una lectura, la tercera columna enumera filtros. En una escritura enumera el cuerpo. El permiso efectivo incluye siempre el del origen.

| Método y ruta | Acceso y permiso | Entrada | Respuesta | Borde |
|---|---|---|---|---|
| `GET /api/me/notifications/reminders` | C · `propio` | `state?, from?, to?, page` | 200 página de Reminder | `GET` |
| `GET /api/organization/me/notifications/reminders` | B · `propio` | `state?, from?, to?, page` | 200 página de Reminder | `GET` |
| `GET /api/me/notifications/reminders/{id}` | C · `propio` | — | 200 Reminder,version | `GET` |
| `GET /api/organization/me/notifications/reminders/{id}` | B · `propio` | — | 200 Reminder,version | `GET` |
| `POST /api/me/notifications/reminders` | C · `propio` | `origin?, localDate, time, zone` | 201 Reminder | `A personalreminders.create@1` |
| `POST /api/organization/me/notifications/reminders` | B · `propio` | `origin, localDate, time, zone` | 201 Reminder | `H` |
| `PUT /api/me/notifications/reminders/{id}` | C · `propio` | `localDate, time, zone, version` | 200 versión | `A personalreminders.edit@1` |
| `PUT /api/organization/me/notifications/reminders/{id}` | B · `propio` | `localDate, time, zone, version` | 200 versión | `H` |
| `DELETE /api/me/notifications/reminders/{id}` | C · `propio` | `version` | 204 | `A personalreminders.remove@1` |
| `DELETE /api/organization/me/notifications/reminders/{id}` | B · `propio` | `version` | 204 | `H` |
| `GET /api/organization/automations/rules` | B+ · `automations.read` | `search?, state?, source?, page` | 200 página de Rule | `GET` |
| `GET /api/organization/automations/rules/{id}` | B+ · `automations.read` | — | 200 Rule,activeRevision?,draftRevision?,version | `GET` |
| `POST /api/organization/automations/rules` | B+ · `automations.manage` | `name, formId, delayMinutes, roleId` | 201 borrador | `W rules.create@1` |
| `PUT /api/organization/automations/rules/{id}` | B+ · `automations.manage` | `name, formId, delayMinutes, roleId, version` | 200 versión | `W rules.edit@1` |
| `DELETE /api/organization/automations/rules/{id}` | B+ · `automations.manage` | `version` | 204 solo borrador | `W rules.remove@1` |
| `POST /api/organization/automations/rules/{id}/activate` | B+ · `automations.manage` | `revision, version, reason, mode?, impactRef?, approvalRef?` | 200 versión | `H` |
| `POST /api/organization/automations/rules/{id}/pause` | B+ · `automations.manage` | `revision, version, reason` | 200 versión | `H` |
| `POST /api/organization/automations/rules/{id}/resume` | B+ · `automations.manage` | `revision, version, reason` | 200 versión | `H` |
| `POST /api/organization/automations/rules/preview` | B+ · `automations.manage` | `draft, sampleId?, atUtc, mode?, baseRevision?` | 200 eligible,steps,reason,impactRef | `L` |
| `GET /api/organization/automations/schedule` | B+ · `automations.read` | `from, to, state?, ruleId?, page` | 200 página de próximas ocurrencias | `GET` |

### Propiedad y publicación

Aplicar [D4 y D7](../../reglas-y-avisos.md#d7--qué-cambia-para-los-casos-abiertos). La organización conserva el mandato y la traza del autor. El recordatorio propio termina al perder su autoridad. La simulación devuelve una referencia al impacto reproducible, ligada a revisión, ámbito, corte y casos elegibles. El modo omitido equivale a solo nuevos. Para migrar exigir impacto vigente, confirmación del grupo y, desde N4, aprobación por riesgo. Rechazar con 409 si cambió el corte. Guardar fecha y revisión anteriores para los que quedarían vencidos. Al confirmar una excepción sobre ese grupo volver a comparar, autorizar y versionar por separado. Reanudar solo afecta hechos futuros.

### Errores propios

- `Notifications.Reminder.OriginRequired` · 400 ante falta de origen en Organización
- `Notifications.Rule.Duplicate` · 409 ante la misma firma activa
- `Notifications.Rule.InvalidOrigin` · 422 por rol u origen incompatible
- `Notifications.Reminder.Past` · 422 si ya venció
- `Notifications.Rule.Resolved` · 409 al actuar sobre un episodio cerrado.

**Reminder y Rule.** Un recordatorio conserva id, origin opcional en Personal, localDate, time, zone, dueAtUtc, state y version. La regla devuelve id, name, formId, delayMinutes, roleId, estado, revisión activa y revisión editable. El servidor deriva la firma. La simulación responde pasos con fecha prevista, estado y motivo seguro. No devuelve integrantes del rol.

## Datos

Diccionario del [contrato común](../../contratos.md). Cada fila nueva incorpora los campos comunes de su clase y los campos particulares indicados. Las referencias entre destinos son escalares y carecen de FK física.

| Clase | Tabla | Columnas específicas y tipos | Restricción y acceso principal |
|---|---|---|---|
| P | `PersonalReminders` | `OwnerId:g, OriginId:g?, OccurrenceId:g, DueAtUtc:t, Zone:k, State:k` | Única propietario y ocurrencia. Índice activo DueAtUtc,Id |
| T | `MemberReminders` | `MembershipPeriodId:g, OriginId:g, OccurrenceId:g, DueAtUtc:t, Zone:k, State:k` | Índice por período y fecha. Cancelar al cerrar |
| T | `AutomationRules` | `Name:s, ActiveRevision:i?, DraftRevision:i?, State:k` | Índice estado y nombre. Única firma funcional activa en la revisión |
| T | `AutomationRuleRevisions` | `RuleId:g, Revision:i, FormId:g, RoleId:g, DelayMinutes:i, Signature:h, EffectiveAtUtc:t?` | Única regla y revisión. Evitar dos activas con firma idéntica |
| T | `AutomationScheduledSteps` | `RuleId:g, Revision:i, EpisodeId:g, EpisodeGeneration:i, OccurrenceId:g, StepKey:k, DueAtUtc:t, State:k, Attempts:i, NextAttemptAtUtc:t?` | Única por regla, revisión, episodio, generación, ocurrencia y paso. Índice parcial vencimientos y reintentos |
| T | `AutomationRuleTransitions` | `RuleId:g, Revision:i, BaseRevision:i, Mode:k, CutoffUtc:t, ImpactDigest:h, Cursor:s?, State:k` | Única regla y revisión. Conservar corte y reanudar solo lo pendiente |
| T | `AutomationNoticeMatches` | `EpisodeId:g, StepId:g, EffectKey:h, RuleRevisionId:g, Reason:k` | Única contribución por paso y efecto. Conservar todas las causas sin duplicar admisión |

**Despliegue y reversión.** Probar la instalación sin reglas y con una aprobación abierta anterior al alta. Sembrar solo el catálogo y los límites en pantalla. Activar para episodios posteriores. Al retirar Automations invalidar su agenda, mantener los recordatorios y ejecutar la guía de retiro con base vacía.

**Carga y aislamiento.** Separar turnos del núcleo y del módulo. Reclamar lotes por destino, guardar cursor de expansión y resolver roles por página. Sin recorrido ciego de organizaciones.

## Pasos

1. El recordatorio pertenece al propietario del acceso actual. Admite una fecha futura y un recurso que declare el origen. Personal puede crear uno sin recurso con asunto fijo «Revisar mis pendientes». En Organización se vincula también al período de membresía. Al vencer, producir una sola entrada o suprimir si ya no corresponde. Es independiente del módulo pago.

2. La organización elige formulario, espera y un rol de organización. El disparador es una tarea de aprobación efectivamente abierta desde la activación. La política del origen separa seguimiento y facultad de decidir. Si el rol queda vacío, mostrar «Sin destinatarios habilitados». No redirigir. Detectar duplicados exactos por formulario, rol, demora, propósito y canal.

3. La simulación valida el caso sin grabar, reservar envíos ni mostrar preferencias, cantidades privadas o miembros. En el vencimiento, serializar con Forms siguiendo su orden de locks. Corrección y anulación reemplazan o cancelan el episodio. La pausa cancela pendientes recuperables. La reanudación cubre hechos nuevos.

### Orden de implementación

El [plan de N2](plan.md#back) asigna archivos y pruebas por tarea. Después de K1, el orden del back comienza en `Domain/Notifications/PersonalReminder.cs` y termina la parte específica en `Infrastructure/Modules/Automations/AutomationsInfrastructureModule.cs`. El front trabaja sobre el contrato aprobado y sus datos de prueba, con los estados de la tabla de pantallas. El registro y la verificación de cada escena figuran en [Front](plan.md#front).

## Acciones del asistente

NT-Recordatorio prepara operaciones propias. NT-Regla permite writer sobre el borrador apagado. NT-Simulacion usa org_automation_preview y el origen autoriza la muestra. org_automation_rules y org_automation_schedule consultan estado. Dataset automation_schedule por estado, tipo y día con cantidad de ocurrencias. Activar, pausar y reanudar conservan intervención humana.

El código de la última columna enlaza cada guardado con su propio contrato. `A` permite propuesta de la aplicación. `W` suma writer sólo para el recurso y el estado autorizados. `H` reserva la acción a una persona, `P` a Plataforma, `L` indica consulta sin efectos y `T` un borde técnico. Los GET no se publican automáticamente como herramientas. Aplicar la [matriz de exposición](../../contratos.md#asistente-reportes-y-mcp).

## Aceptación de contrato

### AV-02A · Recurso del recordatorio

Personal permite omitir el recurso con el asunto fijo aprobado. Organización requiere referencia resoluble y período activo, incluso al confirmar una propuesta. Al vencer se revalida el origen en el contexto de creación. No asociar por coincidencia de identificadores.

**Prueba.** Omitir el origen en ambos accesos, usar un recurso ajeno y perder permiso después de crear uno válido.

**Resultado exigido.** Personal crea «Revisar mis pendientes». En Organización el faltante se rechaza como entrada inválida, el ajeno devuelve 404 y una pérdida posterior suprime el aviso. Ningún rechazo registra una fecha de ejecución.

### AV-02B · Identidad del episodio

Forms entrega una referencia estable de la transición que abre la aprobación y su generación. Repetir el mismo hecho conserva ambas. Una corrección que reabre crea una identidad nueva y cierra la anterior. El paso se identifica por ámbito, regla y revisión, episodio, generación, paso y ocurrencia. Serializar vencimiento y resolución con el orden de locks del origen. No depende del registro general de secuencias.

**Prueba.** Disputar en dos copias un vencimiento, el cierre y la pausa de la pantalla 06. Corregir y reabrir, reanudar la regla y repetir el primer hecho.

**Resultado exigido.** El cierre o pausa que gana impide admisión nueva. La admisión previa se revalida antes de salir. No se repone lo cancelado. Solo una apertura posterior habilitada produce otro paso. Rol vacío no redirige.

### AV-02C · Propiedad y vencimientos

D4 y D7. El propietario de la regla es la organización. La revisión de cada episodio se fija al admitirlo. Vincular cada paso con una identidad y fecha, independientemente de la última revisión publicada. D5 conserva la contribución de cada regla equivalente al mismo aviso.

**Prueba y resultado exigido.** Retirar al autor con autoridad institucional válida y después revocar la autoridad indispensable. Continuar en el primer caso y pausar en el segundo. Ejecutar la prueba D7 de 48 a 24 horas, incluida resolución antes del plazo conservado y redelivery concurrente.

**Comprobación visual.** En 08/09 probar «Solo nuevos» e inclusión compatible. Al bajar de 48 a 24 h, el caso de 30 h conserva su revisión y vence en 18 h. El de 10 h se mueve a 14 h. Sin envío al publicar. Mostrar el grupo protegido y exigir su confirmación aparte.

## Qué verificar al arrancar

N1 verificada en el contrato. Confirmar el turno vigente, la exclusión de autor y la disponibilidad del catálogo comercial.

## Decisiones tomadas

El núcleo recuerda sin suscripción. Automations escalona una sola vez la tarea de aprobación todavía abierta.

Trazabilidad de los criterios en la [matriz de correcciones](../../trazabilidad.md). NOT-001, NOT-004, NOT-005, NOT-006, NOT-010, NOT-014, NOT-018, NOT-022, NOT-024, NOT-035, NOT-046, NOT-048, NOT-054.

## Fuera de esta etapa

Condiciones sobre respuestas, correo y programación por empresa.

## Cómo se cierra

Crear recordatorio A → B → A. Decidir antes, durante y después del plazo. Corregir el formulario, quitar el rol y retirar el módulo. Encolar 600 ítems frente a uno de otra organización con Redis caído. Confirmar que recordar sigue funcionando sin el módulo.

| Dado | Cuando | Entonces |
|---|---|---|
| A las 9 fijar el lunes, pasar al martes y volver al lunes | Llegan los tres vencimientos | Solo la identidad final genera la novedad |
| Rol sin miembros vigentes | Vencer la espera | Supresión explícita y ninguna derivación al autor |
| Tarea en aprobación | Corregir o resolver en el mismo instante | Coordinar por episodio, descartar trabajo recuperable y aceptar un solo resultado |
| Suscripción cancelada | Crear un recordatorio y consultar reglas | Recordatorio funciona y el módulo responde 404 |

## Requisitos previos

K0 confirma el inventario de fuentes, destino y módulos. Diseño coteja las escenas con la versión aprobada. K1 publica el contrato y sus ejemplos. En [verificación](../../verificacion.md) se distingue lo que requiere proveedor o dispositivo real.
