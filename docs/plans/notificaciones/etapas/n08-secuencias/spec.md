# N8 · Catálogo de eventos, empresas y secuencias (spec)

_Consolidación · 2026-12-20 · Clave `n8-secuencias`_

**Estado:** pendiente · [Plan de ejecución](plan.md) · [Programa de notificaciones](../../plan-maestro.md)

## Qué leer

1. [N7 · WhatsApp y conversaciones](../n07-whatsapp/spec.md). Confirmar las capacidades usadas en K0.
2. Leer el [contrato común](../../contratos.md), las [decisiones aprobadas](../../plan-maestro.md#decisiones-y-alcance) y [orígenes e integraciones](../../../../features/notificaciones-integracion.md).
3. Fichas específicas para las tareas de esta etapa. [fechas-y-zonas](../../../../rules/fechas-y-zonas.md), [datos-de-referencia](../../../../rules/datos-de-referencia.md), [permisos](../../../../rules/permisos.md), [multitenancy](../../../../rules/multitenancy.md), [rendimiento](../../../../rules/rendimiento.md). Aplicar además las [reglas por frontera](../../verificacion.md).
4. Referencias verificadas en el árbol del proyecto. `Application/Modules/Forms/Services/FormCatalogService.cs`, `Application/Modules/Forms/Services/FormApprovalService.cs`, `src/modules/forms/pages/CatalogsPage.tsx`. Las rutas de destino del plan se crean o adaptan durante la implementación.

5. [Reglas y avisos](../../reglas-y-avisos.md), [creación asistida](../../creacion-asistida.md) y [entrega programada](../../entrega-programada.md). Aplicar al alcance de N8 y a las funciones ya disponibles.

## Qué se construye

Configurar reglas por alcance, múltiples pasos y condiciones tipadas. Sumar orígenes sin duplicar el lenguaje de reglas de Forms.

El administrador de una empresa edita casos de su empresa sin conocer datos de otra.

**Condición de seguridad.** Una respuesta, lectura, acuse y resolución son señales diferentes. Una lectura desconocida jamás dispara por sí sola una condición negativa. Revalidar el permiso de cada ámbito y el grafo de referencias completo incluidas las publicaciones anteriores.

## Pantallas

**Alcance visual del 20/12 · [AV-08C](#aceptación-de-contrato) · F1–F5, F7.** 39–44. Completar el constructor con grupos de condiciones, cambio de valor, cruce de umbral, duración, ausencia, cobertura, calendario y recuperación. Mantener los controles de hora repetida en 41 y silencio por canal en 44. En 42 comparar D7. En 43 y F7 reutilizar «Avisos puntuales», «Crear aviso» y «Seguimiento del aviso» de N4 con permisos efectivos de empresa. Una empresa distinta invalida selección y muestra. La opción de incidencia se habilita en N12. [Criterio de Diseño](../../diseno/general.md#avisos-puntuales-internos). Ver también [constructor e impacto](../../diseno/general.md#variantes-compartidas).

**[NA-Revision aprobada el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado).** `avisos` con `NA-Revision`, `NA-Crear`, `NA-Seguimiento`. `variantes` con `NA-Condiciones`, `NA-Impacto`. Cada ID incluye su par `M-` en las cuatro marcas del inventario. La variante de empresa reutiliza las tres vistas de N4.

**Presentación de base.** [V3D](../../diseno/n7-n9.md) aprobada el 17/12/2026 para 39–44 en Genérico, Nexobyte, Tower Travel y Del Sud. Pasos 4–9 de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/1ee966e13ddaeb6496f835d62274a78fc01f605d/docs/design/recorridos/v3d-escritorio.json) y [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/1ee966e13ddaeb6496f835d62274a78fc01f605d/docs/design/recorridos/v3d-telefono.json). Usar `V3D-Origenes`, `V3D-Secuencia`, `V3D-Calendario`, `V3D-Simulacion`, `V3D-Empresa`, `V3D-Seguimiento` y sus pares con prefijo `M-` en el [manifiesto](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/1ee966e13ddaeb6496f835d62274a78fc01f605d/docs/design/estudio/V3D-Notificaciones/canvas.json). Las parejas originales conservan la trazabilidad funcional. El caso 110, paso 122 del Estudio, conserva la corrección de 41. En 44 usar el [contrato por canal](#seguimiento-por-canal) de B6 y F6.

[Seguimiento de Diseño](../../diseno/general.md). [Versión aprobada del lienzo](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/6cbe1dc2b8893e86cc227e0f7927fb86b45ea7e3/docs/design/estudio/NT-Bandeja/canvas.json) (front `6cbe1dc2`). Recorridos de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/6cbe1dc2b8893e86cc227e0f7927fb86b45ea7e3/docs/design/recorridos/avisos-n08-escritorio.json) y [teléfono](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/6cbe1dc2b8893e86cc227e0f7927fb86b45ea7e3/docs/design/recorridos/avisos-n08-telefono.json).

**Aprobación de producto del 16/12/2026.** Pantallas 39–44 en Genérico, Nexobyte, Tower Travel y Del Sud. Escritorio de 1440 × 900 y teléfono de 390 × 844. Incluye la vista principal y los casos alternativos del recorrido vinculado en cada tamaño. Quedan fuera las copias, otras marcas y revisiones posteriores. La implementación y las pruebas de aplicación siguen pendientes.

Pares aprobados en orden de recorrido · `NT-Origenes` / `M-NT-Origenes` · `NT-Secuencia` / `M-NT-Secuencia` · `NT-Calendario` / `M-NT-Calendario` · `NT-Simulacion-Temporal` / `M-NT-Simulacion-Temporal` · `NT-Empresa` / `M-NT-Empresa` · `NT-Seguimiento` / `M-NT-Seguimiento`.

**Corrección aprobada de la pantalla 41.** En «Hora repetida» se informa el [primer instante válido](../../../../features/notificaciones-entrega.md#tiempo-y-programación-n2-n3-y-n8) sin pedir una elección. Para la apertura excepcional del domingo 07/11/2027 a las 01:30 en Nueva York, ambas vistas muestran una única ejecución a las 05:30 UTC. La segunda aparición a las 06:30 UTC no genera otro aviso. Verificar que dos réplicas y una reentrega conserven esa misma ocurrencia.

| Escena | Entrada, campos y acción | Estado alternativo y móvil |
|---|---|---|
| `NT-Origenes` | Reglas → Orígenes. Listar hechos disponibles, dueño, tipo de ámbito, campos, operadores y motivo de fin. Vincular al editor original de formulario o catálogo. | En teléfono describir el evento en lenguaje de negocio. Un módulo apagado retira sus orígenes y deja la revisión dependiente pausada. |
| `NT-Secuencia` | Editor vertical de pasos. Agregar espera, condición, canal, referencia de plantilla, escalamiento y salida. Elegir leído, visto, acuse o respuesta solo si el canal lo acredita. Reordenar con teclado. | En móvil un paso por tarjeta numerada. Mostrar ramas sin salida, referencias cruzadas y ciclo directo antes de publicar. Desconocido no equivale a no leído. |
| `NT-Calendario` | Definir zona, semana laboral, excepciones, cierre de mes y ventana flexible. Anticipar próximas fechas y mostrar el efecto en reglas dependientes. | En teléfono agenda cronológica. Ver hora faltante o repetida y día sin disponibilidad. Un cambio genera nueva revisión y no resucita períodos ejecutados. |
| `NT-Simulacion-Temporal` | Elegir origen, ejemplo, fecha, zona y resultado del paso previo. Mostrar cronología propuesta y real, ajustes, motivo y freno por límite. Comparar revisiones. | En teléfono lista vertical antes y después. Nunca enviar ni avanzar el cursor. Un cambio de permisos elimina la muestra. |
| `NT-Empresa` | Desde la empresa activa ver y administrar solo reglas con origen empresarial comprobado. Mostrar empresa en título y revisión. El selector no duplica permisos de toda la organización. | En teléfono confirmar contexto al cambiar de empresa. Una asignación revocada limpia la lista. Sin autoridad empresarial no aparece la delegación. |
| `NT-Seguimiento` | En un recurso registrado elegir seguir, silenciar hasta una fecha o restablecer. Mostrar tema, canal opcional y precedencia frente a preferencias generales. | En teléfono acción en menú del recurso. El silencio no bloquea comunicaciones obligatorias. Al retirar acceso desaparece la referencia y se cancela lo recuperable. |

### Navegación propuesta

| Referencia | Ruta o anfitrión | Componente de la tarea |
|---|---|---|
| `NT-Origenes` | `/automatizaciones/origenes` | `F1` · `AutomationOriginsPage.tsx` |
| `NT-Secuencia` | `/automatizaciones/reglas/{id}/secuencia` | `F2` · `AutomationSequencePage.tsx` |
| `NT-Calendario` | `/automatizaciones/calendarios/{id}` | `F3` · `AutomationCalendarPage.tsx` |
| `NT-Simulacion-Temporal` | Panel en `/automatizaciones/reglas/{id}/secuencia` | `F4` · `TimelinePreviewPage.tsx` |
| `NT-Empresa` | `/empresas/{companyId}/automatizaciones` | `F5` · `CompanyAutomationsPage.tsx` |
| `NT-Seguimiento` | Acción del recurso de origen | `F6` · `ObjectFollowing.tsx` |
| `NA-Revision`, `NA-Crear`, `NA-Seguimiento` | Bajo `/empresas/{companyId}/automatizaciones`, usar `avisos`, `avisos/nuevo` y `avisos/{id}` | `F7` · `CompanyNoticePage.tsx` reutiliza lista, editor y seguimiento de F9 de N4 |

Para crear desde una ficha con ID, el alta se abre desde su listado o editor y recibe la referencia al confirmar. En ningún caso se obtiene el acceso de la URL. Validar enlaces de retorno registrados. Si se pierde el permiso, salir sin conservar la carga en caché de otro perfil.

## Contrato

Cada fila define una operación. Leer acceso, tipos, cuota, 201, 202, concurrencia y control de integración con el [contrato común](../../contratos.md). Los campos seguidos de ? son opcionales. En una lectura, la tercera columna enumera filtros. En una escritura enumera el cuerpo. El permiso efectivo incluye siempre el del origen.

| Método y ruta | Acceso y permiso | Entrada | Respuesta | Borde |
|---|---|---|---|---|
| `GET /api/organization/automations/origins` | B+ · `automations.read` | `scope?, search?, page` | 200 página de descriptores | `GET` |
| `GET /api/organization/automations/origins/{key}/fields` | B+ · `automations.read` | `revision` | 200 campos,operadores,capacidades | `GET` |
| `POST /api/organization/automations/origins/{sourceRef}/rules` | B+ · `automations.manage` | `sourceRevision, name, templateRef, proposalRef?` | 201 borrador de organización | `W originrules.create@1` |
| `GET /api/organization/automations/calendars` | B+ · `automations.read` | `page` | 200 página de calendarios | `GET` |
| `GET /api/organization/automations/calendars/{id}` | B+ · `automations.read` | — | 200 Calendar,version | `GET` |
| `POST /api/organization/automations/calendars` | B+ · `automations.manage` | `name, zone, week, exceptions` | 201 calendario | `H` |
| `PUT /api/organization/automations/calendars/{id}` | B+ · `automations.manage` | `name, zone, week, exceptions, version` | 200 versión | `H` |
| `DELETE /api/organization/automations/calendars/{id}` | B+ · `automations.manage` | `version` | 204 sin uso | `H` |
| `PUT /api/organization/automations/rules/{id}/sequence` | B+ · `automations.manage` | `sourceRef, sourceRevision, scope, steps, calendarId, calendarRevision, ends, version` | 200 versión | `H` |
| `POST /api/organization/automations/rules/timeline` | B+ · `automations.manage` | `draft, exampleRef, range, mode?, baseRevision?` | 200 impactRef y lista temporal acotada | `L` |
| `GET /api/companies/{companyId}/automations/rules` | E+ · `company.automations.read` | `page, source?` | 200 página del ámbito | `GET` |
| `GET /api/companies/{companyId}/automations/rules/{id}` | E+ · `company.automations.read` | — | 200 Rule,version | `GET` |
| `POST /api/companies/{companyId}/automations/rules` | E+ · `company.automations.manage` | `sourceRef, name, templateRef, proposalRef?` | 201 borrador | `W companyrules.create@1` |
| `PUT /api/companies/{companyId}/automations/rules/{id}` | E+ · `company.automations.manage` | `name, templateRef, version` | 200 versión | `W companyrules.edit@1` |
| `DELETE /api/companies/{companyId}/automations/rules/{id}` | E+ · `company.automations.manage` | `version` | 204 borrador | `W companyrules.remove@1` |
| `PUT /api/companies/{companyId}/automations/rules/{id}/sequence` | E+ · `company.automations.manage` | `sourceRef, sourceRevision, steps, calendarId, calendarRevision, ends, version` | 200 versión | `H` |
| `POST /api/companies/{companyId}/automations/rules/{id}/submit` | E+ · `company.automations.manage` | `revision, reason, version` | 200 versión | `H` |
| `POST /api/companies/{companyId}/automations/rules/{id}/pause` | E+ · `company.automations.manage` | `revision, reason, version` | 200 versión | `H` |
| `POST /api/companies/{companyId}/automations/rules/timeline` | E+ · `company.automations.manage` | `draft, exampleRef, range, mode?, baseRevision?` | 200 impactRef y simulación de empresa | `L` |
| `GET /api/me/notifications/follows/{id}` | C · `propio` | `origin, channel?` | 200 channel?,choice,mutedUntilUtc?,version | `GET` |
| `GET /api/organization/me/notifications/follows/{id}` | B · `propio` | `origin, channel?` | 200 channel?,choice,mutedUntilUtc?,version | `GET` |
| `PUT /api/me/notifications/follows/{id}` | C · `propio` | `origin, channel?, choice, mutedUntilUtc?, version` | 200 versión | `A personalfollows.edit@1` |
| `PUT /api/organization/me/notifications/follows/{id}` | B · `propio` | `origin, channel?, choice, mutedUntilUtc?, version` | 200 versión | `H` |
| `POST /api/companies/{companyId}/automations/rules/{id}/activate` | E+ · `company.automations.manage` | `revision, approvalRef, version, mode?, impactRef?` | 200 versión | `H` |
| `POST /api/companies/{companyId}/automations/rules/{id}/resume` | E+ · `company.automations.manage` | `revision, approvalRef, version` | 200 versión | `H` |
| `GET /api/companies/{companyId}/automations/notices` | E+ · `company.automations.read` | `search?, state?, originRef?, after?` | 200 página de avisos | `GET` |
| `GET /api/companies/{companyId}/automations/notices/{id}` | E+ · `company.automations.read` | — | 200 revisión, cobertura y versión | `GET` |
| `POST /api/companies/{companyId}/automations/notices` | E+ · `company.automations.manage` | `originRef?, audience, content, priority, channels, ackRequired` | 201 borrador | `W companynotices.create@1` |
| `PUT /api/companies/{companyId}/automations/notices/{id}` | E+ · `company.automations.manage` | `originRef?, audience, content, priority, channels, ackRequired, version` | 200 borrador | `W companynotices.edit@1` |
| `POST /api/companies/{companyId}/automations/notices/{id}/preview` | E+ · `company.automations.manage` | `revision, sendAtUtc?, zone?` | 200 impactRef, impacto y exclusiones | `L` |
| `POST /api/companies/{companyId}/automations/notices/{id}/schedule` | E+ · `company.automations.manage` | `revision, approvalRef, sendAtUtc?, zone?, version` | 200 versión y referencia de operación inmediata o futura | `H` |
| `POST /api/companies/{companyId}/automations/notices/{id}/cancel` | E+ · `company.automations.manage` | `reason, version` | 200 estado y saldo cancelable | `H` |
| `GET /api/companies/{companyId}/automations/notices/{id}/receipts` | E+ · `company.automations.read` | `state?, after?` | 200 cursor de resultados | `GET` |

### Seguimiento por canal

En las cuatro operaciones de 44, `channel` es la clave estable de un canal opcional registrado para el origen. Omitirla conserva el alcance general del objeto para clientes anteriores. En persistencia usar una clave general reservada, distinta de cualquier canal y no nula. Evitar duplicados por valores nulos. Resolver acceso, titular o período y recurso autorizado en el servidor. Un canal desconocido, obligatorio o ajeno al origen no admite esta edición. Rechazar la combinación inválida con 422 tras autorizar.

GET devuelve la elección local del alcance pedido, con su vencimiento y versión. Sin fila devuelve herencia y versión inicial 0. PUT con 0 solo crea si el alcance sigue ausente. Con versión vigente solo cambia ese alcance. Restablecer guarda herencia sin vencimiento, con nueva versión para evitar que una escritura antigua reviva el silencio. La versión procede de la fila. Dos altas concurrentes del mismo alcance tienen un ganador. Conflicto de versión da 409 y obliga a releer. Cambiar de canal recarga su versión. El cliente anterior nunca reemplaza la colección de canales. Habilitar primero lectores y restricciones compatibles, luego escritura específica.

Revalidar participación y permiso antes de evaluar el objeto. El silencio vigente general o del canal restringe las salidas opcionales correspondientes. Restablecer el canal no levanta el silencio general. Al vencer, recalcular con la política actual sin disparar atrasados. Seguir no concede acceso, consentimiento ni habilitación de WhatsApp. N1 gobierna resumen, N6 retiros, N11 preferencias por emisor, finalidad y período. D4 de Soporte agrupa hechos elegibles por episodio y canal. Una obligación legítima conserva su tratamiento. Nunca transformar una comunicación comercial en obligatoria.

### Condiciones, calendario y aviso de empresa

Usar el [constructor de D3](../../reglas-y-avisos.md#constructor-sin-código). Cada paso identifica operador, campos tipados, ventana, calendario, salida y recuperación admitidos por el origen. Simular con el mismo evaluador y devolver comparación D7, incluida la fecha retenida. El sello de N4 vincula el modo y el impacto de la activación. Un cambio de ámbito exige nueva aprobación. Validar el permiso de empresa al crear, simular, programar, leer y entregar D6. Compartir con N4 el acuse propio y la política de riesgo. En las altas W, una referencia opaca a la propuesta del servidor permite recuperar los pasos validados dentro del alcance confirmado. Rechazar una referencia vencida o sustituida y preservar la revisión inactiva.

### Errores propios

- `Notifications.Sequence.Cycle` · 422 por ciclo directo o indirecto
- `Notifications.Scope.Incompatible` · 422 ante empresa sin autoridad
- `Notifications.Calendar.NoOccurrence` · 422 si no existe fecha dentro del horizonte
- `Notifications.Signal.Unsupported` · 422 cuando el canal no acredita el estado.

**Calendar y Sequence.** La semana contiene tramos locales sin superposición. Las excepciones tienen fecha civil y tramos o cierre. Cada paso tiene identidad estable, tipo, condición, referencias de salida y final explícito. El autor de empresa presenta su revisión. La persona aprobadora debe estar habilitada en la organización y en la empresa de ese caso. La simulación devuelve pasos con hora prevista, efectiva y causa del ajuste.

## Datos

Diccionario del [contrato común](../../contratos.md). Cada fila nueva incorpora los campos comunes de su clase y los campos particulares indicados. Las referencias entre destinos son escalares y carecen de FK física.

| Clase | Tabla | Columnas específicas y tipos | Restricción y acceso principal |
|---|---|---|---|
| T | `AutomationCalendars` | `CalendarId:g, Revision:i, Zone:k, Week:j, Exceptions:j, State:k` | Única calendario y revisión. Validar excepción por fecha |
| T | `AutomationRuleRevisions` (ampliación de N2) | `Kind:k, SourceRef:g?, SourceRevision:i?, TemplateRef:g?, CompanyId:g?` | Misma clave. Tipo simple conserva FormId, RoleId y DelayMinutes. Para origen general esos tres admiten ausencia y se exigen origen, revisión y plantilla |
| T | `AutomationSequences` | `RuleId:g, Revision:i, CompanyId:g?, SourceRef:g, SourceRevision:i, CalendarId:g, CalendarRevision:i, Steps:j, Ends:j, Digest:h` | Única regla y revisión. Índice por empresa y vigencia |
| T | `AutomationEpisodes` | `Origin:k, OriginId:g, EpisodeId:g, CompanyId:g?, OpenedAtUtc:t, ClosedAtUtc:t?, Generation:i` | Única apertura y cierre por hecho del origen |
| T | `AutomationInteractions` | `EffectKey:h, Kind:k, EventRef:h, OccurredAtUtc:t, ReceivedAtUtc:t` | Única señal verificable por canal y emisor. Índice efecto y tipo |
| P | `PersonalNoticeFollows` | `OwnerId:g, Origin:k, ObjectId:g, ChannelScope:k, Choice:k, MutedUntilUtc:t?` | Única por titular, origen, objeto y alcance de canal |
| T | `MemberNoticeFollows` | `MembershipPeriodId:g, Origin:k, ObjectId:g, ChannelScope:k, Choice:k, MutedUntilUtc:t?` | Única por período, origen, objeto y alcance de canal. Depurar tras perder acceso |
| T | `AutomationConditionWindows` | `SequenceId:g, EpisodeId:g, StepKey:k, GroupDigest:h, Position:s, WindowStartUtc:t, DueAtUtc:t?, Baseline:j, State:k` | Única por episodio, secuencia, paso y grupo. Índice de estado y corte. Purgar tras conciliación |

**Despliegue y reversión.** Añadir discriminador compatible y referencias opcionales. Publicar primero el lector con los campos originales anulables y las restricciones por tipo. Mientras exista un escritor anterior, impedir que reciba o reemplace el tipo general. La edición simple rechaza ese tipo. El editor de secuencia guarda sus pasos sobre la versión leída y contrasta el origen con el borrador. Los episodios de Forms conservan EpisodeId y Generation, incluso tras la conversión. Publicar primero lectores de tipos y calendario. Representar la regla sencilla como una secuencia equivalente de un paso conservando episodio y claves anteriores. Validar paridad por simulación. Congelar secuencias incompatibles al revertir.

**Carga y aislamiento.** Limitar nodos, expansión, horizonte, repeticiones y coincidencias en pantalla. Persistir la próxima ocurrencia y resolver por rango, sin materializar años de agenda.

## Pasos

1. Publicar catálogo filtrado por acceso, empresa, versión y módulo. Agregar cambios de opciones publicadas, vencimientos, documentos pendientes y eventos de conversación. El área declara la transición y los campos permitidos. Los cálculos y condiciones sobre preguntas se resuelven en Forms y solo exponen hechos autorizados. Una importación de opciones genera una serie recuperable por lote con identificadores estables.

2. Permitir espera relativa, fecha del origen, calendario semanal o mensual, horario laboral y feriados configurados por zona. Para un día mensual inexistente, usar el último día del mes y mostrarlo en la simulación. Próximo día hábil sin superar vigencia. Admitir ramas tipadas, secuencia de escalamiento, agrupación, límite de repeticiones, final por acuse, respuesta o resolución y alternativa ante rechazo inequívoco. Grafo finito sin ciclos, referencias a sí mismo ni reactivación por su propia entrega.

3. Habilitar delegación por empresa solo en hechos con autoridad empresarial explícita. Roles organizacionales efectivos y asignaciones AnyCompany o SpecificCompany de la empresa concreta. Una lista de empresas del respondente no concede visibilidad. Una regla multialcance conserva proyecciones separadas. Exigir autorización sobre cada alcance al crear, editar y simular.

### Orden de implementación

El [plan de N8](plan.md#back) asigna archivos y pruebas por tarea. Después de K1, el orden del back comienza en `Domain/Automations/AutomationSequence.cs` y termina la parte específica en `Infrastructure/Modules/Automations/Persistence/Readers/SequenceDueReader.cs`. El front trabaja sobre el contrato aprobado y sus datos de prueba, con los estados de la tabla de pantallas. El registro y la verificación de cada escena figuran en [Front](plan.md#front).

## Acciones del asistente

NT-Origenes prepara el borrador de organización mediante `originrules.create@1`. NT-Empresa prepara datos planos del borrador empresarial y NT-Seguimiento una preferencia propia. org_automation_origins y org_automation_timeline resuelven por origen. Dataset automation_steps por empresa autorizada, paso y salida. El chat puede completar un borrador complejo mediante una referencia autorizada a la propuesta validada, sin Items anidados. El editor conserva la edición directa H y la activación humana.

El código de la última columna enlaza cada guardado con su propio contrato. `A` permite propuesta de la aplicación. `W` suma writer sólo para el recurso y el estado autorizados. `H` reserva la acción a una persona, `P` a Plataforma, `L` indica consulta sin efectos y `T` un borde técnico. Los GET no se publican automáticamente como herramientas. Aplicar la [matriz de exposición](../../contratos.md#asistente-reportes-y-mcp).

## Aceptación de contrato

### AV-08A · Alta general y compatibilidad

El catálogo de orígenes devuelve sourceRef y revisión autorizada. El alta desde ese recurso crea un borrador apagado y devuelve Location al detalle de regla de organización. Usar la revisión común para identidad y versiones. Desde N8 los campos específicos de Forms solo son obligatorios para el tipo simple. El borrador general conserva origen y plantilla, aun antes de recibir pasos. En empresa resolver siempre la empresa de la ruta. La publicación fija ambas identidades y versiones de origen y calendario.

**Prueba.** Crear desde dos catálogos con revisión 1, cruzar referencias, cambiar calendario y migrar una regla simple de un paso mientras hay episodios abiertos. Desinstalar uno de los orígenes.

**Resultado exigido.** No se requiere formulario ficticio. El cruce se rechaza. Conservar episodio, generación y efectos en la conversión. La regla sin origen queda inactiva. El cliente anterior no edita una variante desconocida.

### AV-08B · Seguimiento y calendario

La clave de seguimiento incluye el acceso efectivo, titular o período, origen tipado e ID local. Verificar empresa al listar, simular y ejecutar. Resolver fechas civiles con la zona y calendario sellados. Conservar la clave de la ocurrencia elegida aunque se reinicie la réplica.

**Prueba de 44.** Silenciar solo el correo de S-082. Recargar en dos sesiones y mantener campana, S-083 y obligatorios. Restablecer correo, rechazar una versión atrasada y comprobar que un PUT general anterior no borra elecciones específicas. Competir desde dos réplicas por la primera fila. Al reingresar con otro período no heredar. Con Automations retirado conservar la propuesta personal del núcleo sobre un recurso vigente y denegar MCP directo.

**Prueba.** Silenciar un objeto y abrir otro con igual ID en otra fuente. Revocar una empresa entre simulación y ejecución. Simular la excepción de la 41 a la 01:30 del 07/11/2027 en Nueva York y procesar desde dos copias.

**Resultado exigido.** El segundo objeto sigue visible. Sin asignación no hay efecto. La hora repetida genera solo la ocurrencia de las 05:30 UTC. La segunda aparición a las 06:30 UTC y la reentrega no generan otra.

### AV-08C · Secuencia, coincidencias y empresa

D3–D7. Usar el constructor tipado, el calendario y las revisiones autorizadas de empresa. Agrupar por episodio, destinatario y finalidad compatibles. Mantener nombre y detalle de reglas fuera del alcance del destinatario cuando sean privados. Aplicar D6 solo con fuente empresarial demostrable.

**Prueba y resultado exigido.** Cruzar un umbral, perder una página de la serie y recibir tarde el cierre. La ausencia incompleta no dispara. Simular el mismo caso en Norte y Sur con autoridad solo en Norte. Probar reprogramación D7 y cambio de asignación durante el lote.

**Comprobación visual.** Simular Norte, cambiar a Sur y volver. Comprobar que no se reutilizan destinatarios, ejemplos ni sello. Probar un hueco de datos y una hora repetida. Abrir el mismo editor desde una ficha admitida y preservar la acción propia de Forms.

## Qué verificar al arrancar

N7 y módulos de Forms, catálogos y atención. Verificar permisos efectivos y la semántica empresarial real de cada origen. Definir calendario de negocio con datos de referencia.

## Decisiones tomadas

Orígenes registrados, calendario, secuencia finita, seguimiento por objeto y variante de empresa con autoridad declarada.

Trazabilidad de los criterios en la [matriz de correcciones](../../trazabilidad.md). NOT-005, NOT-006, NOT-016, NOT-024, NOT-033, NOT-035, NOT-036, NOT-042, NOT-043, NOT-045, NOT-047.

## Fuera de esta etapa

Ejecución arbitraria de scripts o consultas SQL y atribuir propiedad de un registro a sus filtros.

## Cómo se cierra

Publicar y renombrar una opción sin duplicar. Probar Norte y Sur con una membresía revocada, filtro omitido y recurso transversal. Simular fin de mes, feriado, hora repetida, acuse tardío y un ciclo. Cancelar una secuencia tras corregir el caso.

| Dado | Cuando | Entonces |
|---|---|---|
| Empresa Norte delegada | Omitir filtro de empresa y editar una regla de Sur | Ningún dato de Sur en listado, herramientas ni reporte |
| Opción de catálogo cambia de nombre | Reprocesar la misma importación | La clave estable evita nueva ocurrencia |
| Primer paso carece de evidencia de lectura | Evaluar condición de no leído | Rama desconocida explícita, sin concluir falta de lectura |
| Fin de mes y feriado | Cambiar zona tras una ejecución y corregir el caso | Se conserva período confirmado y se cancelan pasos obsoletos |

## Requisitos previos

K0 confirma el inventario de fuentes, destino y módulos. Diseño coteja las escenas con la versión aprobada. K1 publica el contrato y sus ejemplos. En [verificación](../../verificacion.md) se distingue lo que requiere proveedor o dispositivo real.
