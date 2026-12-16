# N5 · Plataforma comunica a organizaciones (spec)

**Estado:** pendiente · [Plan de ejecución](../2026-12-15-etapa-n5-plataforma.md) · [Programa de notificaciones](../2026-12-15-notificaciones.md)

## Qué leer

[Comunicaciones](../../features/notificaciones-comunicaciones.md), [orígenes](../../features/notificaciones-integracion.md), [entrega](../../features/notificaciones-entrega.md) y [contrato común](../2026-12-15-notificaciones-contratos.md). Contrastar con `Application/Services/Platform/PlatformActionGuard.cs` y `src/areas/business/settings/pages/SettingsPage.tsx` del front.

## Qué se construye

Comunicar a organizaciones seleccionadas, gestionar incidentes y obtener acuses institucionales sin acceder a sus bandejas privadas.

## Pantallas

`Plat-NT-Comunicados`, `Plat-NT-Editor`, `Plat-NT-Resultado`, `NT-Responsables` y sus pares móviles. El [encargo de Diseño](../2026-12-15-notificaciones-diseno.md) define las escenas, las referencias existentes y los estados de error de N5. Los nombres están pendientes de aprobación.

## Contrato

- CRUD P/bulletins {topic,severity,selection,templateRevision,startsAtUtc,endsAtUtc,ackRequired}.
- POST P/bulletins/{id}/preview, /schedule, /update, /stop y /resolve con revisión.
- GET P/bulletins/{id}/coverage por cursor. platform.notifications.read/manage/approve. GET/PUT B/topics/{key} {roleIds,verifiedEndpointId?,version} con notifications.responsibles.manage.
- POST B/endpoints/verify {topic,channel,destination} → 202 con referencia opaca. POST B/endpoints/confirm {challengeId,proof} → referencia verificada. Limitar solicitudes, intentos y duración. Invalidar el desafío si se modifica la dirección.
- GET B/bulletins y GET B/bulletins/{id} → comunicados accesibles al responsable vigente del tema. Incluir versión y estado de acuse sin la lista de otros destinatarios.
- POST B/bulletins/{id}/ack con notifications.ack → acuse.
- Notifications.Topic.Unverified (409), Notifications.Bulletin.Closed (409).

Aplicar los prefijos, tipos, permisos, restricciones de escritura y respuestas del contrato común. K1 publica una operación por verbo y recurso con ejemplos de éxito, denegación y conflicto.

## Datos

PlatformBulletins y PlatformBulletinTargets centrales con unicidad por comunicado, revisión y organización. OrganizationNoticeResponsibles, VerifiedInstitutionalEndpoints y BulletinReceipts del núcleo con alcance de organización. Unicidad por episodio y organización para acuse. Referencias escalares entre autoridades. Sin copias de direcciones en la proyección de Plataforma.

**Carga y aislamiento.** Paginar por organización y resolver destinatarios en su propio destino. Una dedicada caída no retiene las demás. Conciliar por objetivo sin transacción distribuida.

## Pasos

1. Plataforma elige tema, severidad, organizaciones explícitas o segmento autorizado por plan, módulo y estado, período, traducciones, canales, acción permitida y acuse. Congelar la selección al aprobar. No incluir futuras altas en campañas cerradas. Distinguir comunicaciones de continuidad, facturación, activación y promoción optativa. No degradar los mensajes fijos de identidad.

2. Cada organización designa responsables por tema con permiso vigente y un canal institucional verificado. El alta de una dirección exige desafío de control, cuota y caducidad. Al editarla se invalida la anterior. Los responsables se resuelven localmente. Un canal institucional no puede recibir contenido privado de miembros. Si no hay destino habilitado, Plataforma solo recibe la falta de cobertura. Sin envío general por defecto.

3. Incidente abierto → actualización → resolución. Los mensajes se vinculan por incidente y revisión. El acuse institucional lo realiza una persona autorizada en su acceso de Organización. Registrar el primero válido y devolver el mismo resultado en repeticiones. Cerrar el incidente suprime recordatorios. Un responsable saliente no conserva acceso.

## Acciones del asistente

notificationtopics.edit@1 → PUT B/topics/{key} en NT-Responsables prepara la selección. Confirmar destino y acusar recibo exigen persona. org_service_bulletins@1 y service_bulletin_coverage@1 solo para el ámbito autorizado de la organización. Sin herramientas MCP de operadores ni acceso a la lista global.

La [matriz de exposición](../2026-12-15-notificaciones-contratos.md#asistente-reportes-y-mcp) define qué se puede guardar, listar e invocar. Los identificadores son de diseño hasta contrastar el catálogo en K1.

## Qué verificar al arrancar

N4, canal institucional verificable, contactos temáticos y reglas de mantenimiento de E10. Separar la capacidad de recibir avisos de servicio del módulo pago.

## Decisiones tomadas

Distribución temática por responsables y canal institucional verificado. Ver [decisiones de producto y propuestas técnicas](../2026-12-15-notificaciones.md#decisiones-y-alcance) para distinguir su estado.

## Fuera de esta etapa

Mensajes de una organización a clientes y uso de números WABA de clientes por Plataforma.

## Cómo se cierra

Comunicar mantenimiento a Delta y Bosque. Probar Delta sin suscripción, Bosque sin responsable, alta tardía, destino institucional reemplazado y dos acuses simultáneos. Verificar que Alicia vea cobertura pero no miembros o contenido privado.

Aplicar la [matriz de verificación](../2026-12-15-notificaciones-verificacion.md). Registrar por separado Código listo y Verificada.

## Requisitos previos

Validar los puntos del arranque en K0, el tablero de N5 con sus estados y el contrato de K1 antes de implementar en paralelo.
