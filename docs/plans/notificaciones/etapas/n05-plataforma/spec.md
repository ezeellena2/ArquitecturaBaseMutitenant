# N5 · Plataforma comunica a organizaciones (spec)

_Consolidación · 2026-12-20 · Clave `n5-plataforma`_

**Estado:** pendiente · [Plan de ejecución](plan.md) · [Programa de notificaciones](../../plan-maestro.md)

## Qué leer

1. [N4 · Políticas, plantillas y aprobaciones](../n04-politicas/spec.md). Confirmar las capacidades usadas en K0.
2. Leer el [contrato común](../../contratos.md), las [decisiones aprobadas](../../plan-maestro.md#decisiones-y-alcance) y [orígenes e integraciones](../../../../features/notificaciones-integracion.md).
3. Fichas específicas para las tareas de esta etapa. [permisos](../../../../rules/permisos.md), [multitenancy](../../../../rules/multitenancy.md), [auditoria](../../../../rules/auditoria.md), [emails](../../../../rules/emails.md), [trabajos-de-fondo](../../../../rules/trabajos-de-fondo.md). Aplicar además las [reglas por frontera](../../verificacion.md).
4. Referencias verificadas en el árbol del proyecto. `Application/Services/Platform/PlatformActionGuard.cs`, `Application/Services/Notifications/OrganizationPendingNotificationSource.cs`, `src/areas/business/settings/pages/SettingsPage.tsx`. Las rutas de destino del plan se crean o adaptan durante la implementación.

5. [Reglas y avisos](../../reglas-y-avisos.md), [creación asistida](../../creacion-asistida.md) y [entrega programada](../../entrega-programada.md). Aplicar al alcance de N5 y a las funciones ya disponibles.

## Qué se construye

Comunicar a organizaciones seleccionadas, gestionar incidentes y obtener acuses institucionales sin acceder a sus bandejas privadas.

Un incidente institucional mantiene su identidad al cambiar el texto y se resuelve una sola vez.

**Condición de seguridad.** Durante suspensión admitir únicamente seguridad de cuenta, privacidad, avisos legales o facturación esenciales según política. Resolver solo responsables autorizados o canal institucional verificado. Un operador no puede imponer otro destino. Cierre definitivo excluye. Aceptar acuse solo dentro de un acceso permitido.

## Pantallas

**Alcance visual del 20/12 · [AV-05C](#aceptación-de-contrato) · F1–F5.** 23–27. Conservar el circuito institucional. Una propuesta por incidencia, cuando N12 la habilite, solo abre un borrador separado en 24. Audiencia externa y aprobación se resuelven en N5. En 27 distinguir acuse institucional de lectura propia y del acuse operativo. [Criterio de Diseño](../../diseno/general.md#reglas-de-guardia-de-plataforma).

**[NA-Revision aprobada el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado).** `variantes` con `NA-Comunicado`. Cada ID incluye su par `M-` en las cuatro marcas del inventario. El paso a comunicado sigue siendo un borrador independiente.

**Presentación de base.** [V3C](../../diseno/n4-n6.md) aprobada el 17/12/2026 para 23–27 en Genérico, Nexobyte, Tower Travel y Del Sud. Pasos 9–13 de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2fbb7b6065d546d8952217965c9a2be0b0ae2e56/docs/design/recorridos/v3c-escritorio.json) y [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2fbb7b6065d546d8952217965c9a2be0b0ae2e56/docs/design/recorridos/v3c-telefono.json). Usar `V3C-Comunicados`, `V3C-Editor`, `V3C-Cobertura`, `V3C-Responsables`, `V3C-Acuse` y sus pares con prefijo `M-` en el [manifiesto](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2fbb7b6065d546d8952217965c9a2be0b0ae2e56/docs/design/estudio/V3C-Notificaciones/canvas.json). Los identificadores originales de abajo conservan la trazabilidad funcional.

[Seguimiento de Diseño](../../diseno/general.md). [Versión aprobada del lienzo](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f94dcf70d804b29254cb0837c0d89e5c6d950047/docs/design/estudio/NT-Bandeja/canvas.json) (front `f94dcf70`). Recorridos de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f94dcf70d804b29254cb0837c0d89e5c6d950047/docs/design/recorridos/avisos-n05-escritorio.json) y [teléfono](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f94dcf70d804b29254cb0837c0d89e5c6d950047/docs/design/recorridos/avisos-n05-telefono.json).

**Aprobación de producto del 16/12/2026.** Pantallas 23–27 en Genérico, Nexobyte, Tower Travel y Del Sud. Escritorio de 1440 × 900 y teléfono de 390 × 844. Incluye la vista principal y los casos alternativos del recorrido vinculado en cada tamaño. Quedan fuera las copias, otras marcas y revisiones posteriores. La implementación y las pruebas de aplicación siguen pendientes.

Pares aprobados en orden de recorrido · `Plat-NT-Comunicados` / `M-Plat-NT-Comunicados` · `Plat-NT-Editor` / `M-Plat-NT-Editor` · `Plat-NT-Resultado` / `M-Plat-NT-Resultado` · `NT-Responsables` / `M-NT-Responsables` · `NT-Comunicado-Lectura` / `M-NT-Comunicado-Lectura`.

| Escena | Entrada, campos y acción | Estado alternativo y móvil |
|---|---|---|
| `Plat-NT-Comunicados` | Plataforma → Comunicaciones. Buscar tema, severidad y estado. Ver inicio, cobertura, pendientes de acuse y último cambio. Crear, actualizar incidente o resolver. | En móvil mostrar estado y cobertura. Señalar destinatarios todavía en preparación. Un operador de lectura no recibe acciones de cambio. |
| `Plat-NT-Editor` | Elegir tema, prioridad, segmento de organizaciones, período, idiomas, canales, acuse y plazo. Preparar corte, revisar exclusiones por suspensión o cierre y enviar a aprobación. | En teléfono dividir selección y revisión. Un cambio de corte, contenido o severidad invalida confirmación. Sin destino válido ofrecer corregir y nunca elegir otros miembros. |
| `Plat-NT-Resultado` | Desde el comunicado, ver organizaciones objetivo, omitidas por política, sin canal, pendientes, alcanzadas y con acuse. Filtrar por motivo seguro. Abrir la línea temporal institucional. | En teléfono ofrecer detalle de organización sin personas, contenido privado ni direcciones. Mostrar cobertura parcial mientras haya bases en mantenimiento. |
| `NT-Responsables` | Organización → Comunicados de servicio. Elegir tema, responsables, roles y canal institucional. Verificar por desafío, reemplazar o revocar. Explicar qué mensajes pueden llegar durante suspensión. | En teléfono desafío en pantalla propia con reenvío limitado. Cambiar dirección invalida la anterior. Sin suscripción comercial se mantiene la gestión. |
| `NT-Comunicado-Lectura` | Desde campana o Comunicados abrir texto, fecha de vigencia, actualizaciones, estado del incidente y acción permitida. Acusar recepción para la organización con confirmación explícita. | En móvil ver la última actualización primero. Distinguir lectura personal de acuse institucional. Un segundo responsable ve el acuse ya registrado y la hora. |

### Navegación propuesta

| Referencia | Ruta o anfitrión | Componente de la tarea |
|---|---|---|
| `Plat-NT-Comunicados` | `/plataforma/comunicaciones` | `F1` · `BulletinsPage.tsx` |
| `Plat-NT-Editor` | `/plataforma/comunicaciones/{id}` | `F2` · `BulletinEditorPage.tsx` |
| `Plat-NT-Resultado` | `/plataforma/comunicaciones/{id}/cobertura` | `F3` · `BulletinCoveragePage.tsx` |
| `NT-Responsables` | `/comunicados/responsables` | `F4` · `BulletinTopicsPage.tsx` |
| `NT-Comunicado-Lectura` | `/comunicados/{id}` | `F5` · `BulletinReceiptPage.tsx` |

Para crear desde una ficha con ID, el alta se abre desde su listado o editor y recibe la referencia al confirmar. En ningún caso se obtiene el acceso de la URL. Validar enlaces de retorno registrados. Si se pierde el permiso, salir sin conservar la carga en caché de otro perfil.

## Contrato

Cada fila define una operación. Leer acceso, tipos, cuota, 201, 202, concurrencia y control de integración con el [contrato común](../../contratos.md). Los campos seguidos de ? son opcionales. En una lectura, la tercera columna enumera filtros. En una escritura enumera el cuerpo. El permiso efectivo incluye siempre el del origen.

| Método y ruta | Acceso y permiso | Entrada | Respuesta | Borde |
|---|---|---|---|---|
| `GET /api/platform/notifications/bulletins` | P · `platform.notifications.read` | `state?, topic?, page` | 200 página de Bulletin | `GET` |
| `GET /api/platform/notifications/bulletins/{id}` | P · `platform.notifications.read` | — | 200 Bulletin,revision,version y estado del corte | `GET` |
| `POST /api/platform/notifications/bulletins` | P · `platform.notifications.manage` | `topic, severity, selection, templateRevision, startsAtUtc, endsAtUtc, ackRequired` | 201 borrador | `P` |
| `PUT /api/platform/notifications/bulletins/{id}` | P · `platform.notifications.manage` | `selection, templateRevision, startsAtUtc, endsAtUtc, ackRequired, version` | 200 versión | `P` |
| `DELETE /api/platform/notifications/bulletins/{id}` | P · `platform.notifications.manage` | `version` | 204 borrador | `P` |
| `POST /api/platform/notifications/bulletins/{id}/preview` | P · `platform.notifications.read` | `revision` | 200 proyección de cobertura | `P` |
| `POST /api/platform/notifications/bulletins/{id}/prepare` | P · `platform.notifications.manage` | `revision` | 202 bulletinId, revision y estado del corte | `P` |
| `POST /api/platform/notifications/bulletins/{id}/schedule` | P · `platform.notifications.manage` | `revision, approvalRef, reason, version` | 200 versión | `P` |
| `POST /api/platform/notifications/bulletins/{id}/update` | P · `platform.notifications.manage` | `revision, approvalRef, reason, version` | 200 versión | `P` |
| `POST /api/platform/notifications/bulletins/{id}/stop` | P · `platform.notifications.manage` | `revision, approvalRef, reason, version` | 200 versión | `P` |
| `POST /api/platform/notifications/bulletins/{id}/resolve` | P · `platform.notifications.manage` | `revision, approvalRef, reason, version` | 200 versión | `P` |
| `GET /api/platform/notifications/bulletins/{id}/coverage` | P · `platform.notifications.read` | `after?, state?` | 200 cursor de organización y motivo | `GET` |
| `GET /api/organization/communications/topics/{key}` | B · `notifications.responsibles.manage` | — | 200 roleIds,memberRefs,verifiedEndpointId?,version | `GET` |
| `PUT /api/organization/communications/topics/{key}` | B · `notifications.responsibles.manage` | `roleIds, memberRefs, verifiedEndpointId?, version` | 200 versión | `H` |
| `POST /api/organization/communications/endpoints/verify` | B · `notifications.responsibles.manage` | `topic, channel, destination` | 202 challengeId | `H` |
| `GET /api/organization/communications/endpoint-challenges/{id}` | B · `notifications.responsibles.manage` | — | 200 estado, expiresAtUtc, destino enmascarado | `GET` |
| `POST /api/organization/communications/endpoints/confirm` | B · `notifications.responsibles.manage` | `challengeId, proof` | 200 endpointRef | `H` |
| `DELETE /api/organization/communications/endpoints/{id}` | B · `notifications.responsibles.manage` | `version` | 204 | `H` |
| `GET /api/organization/communications/bulletins` | B · `notifications.receive` | `after?, topic?` | 200 cursor de Bulletin | `GET` |
| `GET /api/organization/communications/bulletins/{id}` | B · `notifications.receive` | — | 200 texto habilitado,estado de acuse | `GET` |
| `POST /api/organization/communications/bulletins/{id}/ack` | B · `notifications.ack` | `incidentRevision` | 200 primer acuse y revisión reconocida | `H` |
| `GET /api/organization/communications/endpoints/{id}` | B · `notifications.responsibles.manage` | — | 200 canal enmascarado,estado,version | `GET` |

### Errores propios

- `Notifications.Bulletin.StaleRevision` · 409 si se intenta acusar una revisión desplazada sin acuse previo
- `Notifications.Topic.Unverified` · 409 antes de usar un destino
- `Notifications.Bulletin.Closed` · 409 al acusar fuera de plazo
- `Notifications.Bulletin.InvalidScope` · 422 ante segmento imposible
- `Notifications.Topic.InvalidChallenge` · 422 para prueba inválida o vencida.

**Bulletin.** id, incidentId, revision, topic, severity, startsAtUtc, endsAtUtc, ackRequired, state y version. El lector institucional agrega texto de la revisión y estado de acuse. El lector de Plataforma expone totales por razón. El de una organización nunca recibe las demás organizaciones del segmento. Una actualización de contenido se guarda en nueva revisión antes de aplicar update.

## Datos

Diccionario del [contrato común](../../contratos.md). Cada fila nueva incorpora los campos comunes de su clase y los campos particulares indicados. Las referencias entre destinos son escalares y carecen de FK física.

| Clase | Tabla | Columnas específicas y tipos | Restricción y acceso principal |
|---|---|---|---|
| G | `PlatformBulletins` | `IncidentId:g, Revision:i, Topic:k, Severity:k, Selection:j, TemplateRevision:i, StartsAtUtc:t, EndsAtUtc:t, AckRequired:b, State:k` | Única incidente y revisión. Índice estado y vigencia |
| G | `PlatformBulletinTargets` | `BulletinId:g, Revision:i, OrganizationRef:g, State:k, Reason:k?, AcknowledgedAtUtc:t?, AcknowledgedRevision:i?` | Única por comunicado, revisión y organización sin personas |
| T | `OrganizationNoticeResponsibles` | `Topic:k, RoleId:g?, MembershipPeriodId:g?, EndpointRef:g?` | Una referencia tipada por fila. Índice por tema |
| T | `VerifiedInstitutionalEndpoints` | `Channel:k, DestinationRef:g, ChallengeId:g?, ChallengeHash:h?, ExpiresAtUtc:t?, VerifiedAtUtc:t?, RevokedAtUtc:t?` | Reemplazo revoca versión anterior. Purgar desafío al consumirse |
| T | `BulletinReceipts` | `IncidentId:g, Revision:i, MembershipPeriodId:g, AcknowledgedAtUtc:t` | Primer acuse por incidente y organización. Confirmar al agregado por referencia |

**Despliegue y reversión.** Dar de alta temas sin completar direcciones por inferencia. Comenzar por una organización de control y cobertura sin envío. Al volver, detener nuevas selecciones y mantener acuses y soluciones del incidente ya abiertos.

**Carga y aislamiento.** Paginar por organización y resolver destinatarios en su propio destino. Una dedicada caída no retiene las demás. Conciliar por objetivo sin transacción distribuida.

## Pasos

1. Plataforma elige tema, severidad, organizaciones explícitas o segmento autorizado por plan, módulo y estado, período, traducciones, canales, acción permitida y acuse. Materializar el conjunto antes de aprobar y sellarlo al aprobar. No incluir futuras altas en campañas cerradas. Distinguir comunicaciones de continuidad, facturación, activación y promoción optativa. No degradar los mensajes fijos de identidad.

2. Cada organización designa responsables por tema con permiso vigente y un canal institucional verificado. El alta de una dirección exige desafío de control, cuota y caducidad. Al editarla se invalida la anterior. Los responsables se resuelven localmente. Un canal institucional no puede recibir contenido privado de miembros. Si no hay destino habilitado, Plataforma solo recibe la falta de cobertura. Sin envío general por defecto.

3. Incidente abierto → actualización → resolución. Los mensajes se vinculan por incidente y revisión. El acuse institucional lo realiza una persona autorizada en su acceso de Organización. Registrar el primero válido y devolver el mismo resultado en repeticiones. Cerrar el incidente suprime recordatorios. Un responsable saliente no conserva acceso.

### Orden de implementación

El [plan de N5](plan.md#back) asigna archivos y pruebas por tarea. Después de K1, el orden del back comienza en `Domain/Notifications/PlatformBulletin.cs` y termina la parte específica en `Infrastructure/Notifications/BulletinTargetReader.cs`. El front trabaja sobre el contrato aprobado y sus datos de prueba, con los estados de la tabla de pantallas. El registro y la verificación de cada escena figuran en [Front](plan.md#front).

## Acciones del asistente

org_service_bulletins y dataset service_bulletin_coverage limitados al tema propio con resultados por estado. Los cambios de responsables y de canal institucional afectan autorización, por eso se confirma en la pantalla humana. Sin writers sobre identidad, acuse ni Plataforma.

El código de la última columna enlaza cada guardado con su propio contrato. `A` permite propuesta de la aplicación. `W` suma writer sólo para el recurso y el estado autorizados. `H` reserva la acción a una persona, `P` a Plataforma, `L` indica consulta sin efectos y `T` un borde técnico. Los GET no se publican automáticamente como herramientas. Aplicar la [matriz de exposición](../../contratos.md#asistente-reportes-y-mcp).

## Aceptación de contrato

### AV-05A · Primer acuse institucional

El primer acuse válido es único por incidente y organización. Conservar revisión efectivamente leída, período y fecha. Primero comprobar permiso vigente. Si ya hay acuse devolver ese mismo comprobante. En ausencia de acuse exigir incidente abierto y revisión vigente. La actualización mantiene el acuse institucional sin afirmar lectura de la revisión nueva. Resolver cierra recordatorios.

**Prueba.** Con revisión 2 vigente enviar el primer acuse desde la 1. Dos responsables confirman la 2 al mismo tiempo. Actualizar a la 3, repetir y retirar el permiso a uno.

**Resultado exigido.** El primer intento obsoleto da 409. Las dos confirmaciones autorizadas obtienen el mismo recibo de la 2. Hay una sola confirmación central. La 3 no figura como leída por inferencia. Al saliente se le deniega el detalle.

### AV-05B · Destinatario y verificación

El desafío pertenece al ámbito, tema, canal y candidato exactos. Su consulta muestra solo vigencia y estado. Reemplazar destino invalida el desafío y verificación anteriores. Resolver responsables por tema y permiso en cada salida. El operador recibe cobertura y motivo general. Nunca se delega en todos los miembros.

**Prueba.** Cruzar dos desafíos entre organizaciones, sustituir el destino y dejar el tema sin responsable. Repetir un aviso esencial y una promoción con suscripción suspendida.

**Resultado exigido.** El desafío ajeno es invisible y el reemplazado no verifica el canal. Informar cobertura faltante sin padrón. Solo el esencial con destinatario y canal válidos puede salir durante suspensión.

### AV-05C · Comunicación institucional separada

Toda comunicación de Plataforma a organizaciones usa el circuito de boletines. Mantener destinatarios institucionales y revisión N5 separados de avisos internos, diagnóstico de guardia y campañas.

**Prueba y resultado exigido.** Intentar informar a clientes mediante un aviso interno o una señal de salud. No hay despacho externo. Preparar y aprobar el boletín por separado. Un cambio de responsable no revela la nómina a Plataforma.

**Comprobación visual.** Probar la entrada por borrador con datos ficticios y sin acceso implícito a una guardia. Sin telemetría ni destinatarios internos. N12 verifica el enlace real desde Operación.

## Qué verificar al arrancar

N4, canal institucional verificable, contactos temáticos y reglas de mantenimiento de E10. Separar la capacidad de recibir avisos de servicio del módulo pago.

## Decisiones tomadas

Comunicación institucional, acuse por organización y control de cobertura independientes de la compra del módulo.

Trazabilidad de los criterios en la [matriz de correcciones](../../trazabilidad.md). NOT-006, NOT-009, NOT-012, NOT-016, NOT-028, NOT-036, NOT-040, NOT-052, NOT-053.

## Fuera de esta etapa

Mensajes de una organización a clientes y uso de números WABA de clientes por Plataforma.

## Cómo se cierra

Comunicar mantenimiento a Delta y Bosque. Probar Delta sin suscripción, Bosque sin responsable, alta tardía, destino institucional reemplazado y dos acuses simultáneos. Verificar que Alicia vea cobertura pero no miembros o contenido privado.

| Dado | Cuando | Entonces |
|---|---|---|
| 5.000 organizaciones con estados mixtos | Congelar por segmento y sumar un alta tardía | No aumenta el corte y se distinguen omisiones sin personas |
| Cuenta suspendida | Probar novedad y aviso esencial al destino verificado | Solo se admite el tema esencial sin habilitar sesión suspendida |
| Dos responsables | Acusar a la vez desde copias distintas | Mismo acuse y una sola confirmación central |
| Incidente con recordatorio pendiente | Resolver antes del plazo | Los mensajes siguientes se suprimen y la historia sigue vinculada |

## Requisitos previos

K0 confirma el inventario de fuentes, destino y módulos. Diseño coteja las escenas con la versión aprobada. K1 publica el contrato y sus ejemplos. En [verificación](../../verificacion.md) se distingue lo que requiere proveedor o dispositivo real.
