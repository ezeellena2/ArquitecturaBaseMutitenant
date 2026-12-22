# N1 · Bandeja e historial del núcleo

_Fecha de origen · 2026-12-15_

**Estado:** pendiente · [V3B aprobada · 01–03](../../diseno/n1-n3.md) · [Programa](../../plan-maestro.md) · [Criterios de corrección](../../trazabilidad.md)

**Spec:** [Spec de n1 bandeja](spec.md)

**Resultado exigido.** Lectura propia en dos accesos, ciclo de membresía y actualización desde otra copia.

**Escenario de entrega.** Una persona que vuelve a la misma organización conserva su cuenta y comienza otro período de avisos. Solo la transición válida produce entrada y el otro intento devuelve conflicto.

## Forma de trabajo

[Conductor](../../../../guides/conducir-una-etapa.md) en modo rápido. Programar primero el contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos individuales, última revisión y cierre dejan **Código listo**. La verificación sobre el corte da el segundo hito. Cada fila indica qué commit espera. El orden interno es conservador para evitar que dos tareas compartan archivos o migración. Back y front pueden avanzar en paralelo después de K1. (R) exige revisión adversarial en el cierre.

### Referencias que se contrastan al arrancar

- `Domain/Tenancy/Member.cs`
- `Application/Services/Invitations/InvitationIssuer.cs`
- `Application/Services/Notifications/NotificationService.cs`
- `Application/Modules/Forms/Services/FormApprovalService.cs`
- `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Identity/NotificationReadsMigrationTests.cs`

Rutas de producción del back relativas a `src/ArquitecturaBaseMultitenant.<capa>`. Las del front son relativas a su repositorio. Cada ruta de destino es una previsión. Mantener el archivo existente cuando corresponda y colocar tests de dominio, aplicación, integración o arquitectura en su proyecto. El test específico indicado en la tabla se crea o amplía con el comportamiento de la última columna.

## Contrato

### K0 · Lo que dejaron las etapas anteriores (R) · pendiente

N0 resuelve las parejas. Inventariar accesos, altas y reingresos, destino híbrido de cada tabla, cierre y baja, tarea de Forms y autorización actual de campana. Conservar la lista de 50 y la ruta antigua de leído.

- Contrastar el caso «Una persona que vuelve a la misma organización conserva su cuenta y comienza otro período de avisos.» con las fuentes, los [datos y la conducta](spec.md#datos). Resolver antes de dividir el trabajo los tipos, dueños y permisos de cada referencia.
- Cotejar con el [pedido de Diseño](../../diseno/general.md) los 3 elementos de esta tanda y sus pares en teléfono. Comprobar el tablero aprobado, estado alternativo y regreso desde cada enlace. Solo se programa la pantalla aprobada.
- **Riesgo a resolver.** La fila Member y JoinedAtUtc permanecen al volver. Capturar MembershipPeriodId desde la autoridad de membresía, nunca del cliente. Cerrar el período previo antes de abrir otro. Suspender oculta, la baja termina. Revalidar al abrir y al entregar.

### K1 · Espera K0 (R) · pendiente

Publicar las **12 operaciones** del [contrato de la spec](spec.md#contrato). La [base común](../../contratos.md) fija tipos, cuotas, privacidad, headers y errores. La siguiente tabla separa las familias de controllers. Dividir cada familia por recurso cuando cambie el permiso o la capacidad.

| Familia y archivo propuesto | Operaciones y permisos | Prueba obligatoria |
|---|---|---|
| `Api/Controllers/Account/SharedNoticeHistoryController.cs` | 8 · `propio+Platform`, `propio` | Preservar cliente anterior y no dar a Platform el historial nuevo. |
| `Api/Controllers/Account/PersonalNoticeHistoryController.cs` | 2 · `propio` | Un usuario con dos accesos conserva el estado personal. |
| `Api/Controllers/Account/BusinessSelfNoticeHistoryController.cs` | 2 · `propio` | Miembro activo sin rol de administración y credencial sin persona. |

Los contratos van en la carpeta hermana `Contracts` del dueño, por recurso y verbo. Formar `NoticeHistoryContractTests.cs` con éxito, entrada inválida, ámbito ajeno y conflicto. Comparar con `Api/Controllers/Account/NotificationsController.cs` y `Api/Modules/Forms/Controllers/BusinessFormCatalogsController.cs`. Generar OpenAPI y ejecutar `npm run contracts` en el front. La primera prueba de aceptación debe distinguir este resultado concreto. **Solo la transición válida produce entrada y el otro intento devuelve conflicto.**

#### Contrato y casos dirigidos

Encargar a B5 el resolvedor de referencias y a B8 la consulta por período con cursor y desempate. F3 conserva la referencia solo durante la selección de acceso. F1 compara dos pestañas y el cliente anterior con 51 entradas.

| Caso y resultado en la spec | Tareas responsables |
|---|---|
| [AV-01A · Campana y novedad 51](spec.md#aceptación-de-contrato) | B4–B6, B8, F1 |
| [AV-01B · Retorno autorizado](spec.md#aceptación-de-contrato) | B1–B3, B5, B10, F3 |
| [AV-01C · Historial y bajas protegidas](spec.md#aceptación-de-contrato) | B3–B6, B10, F1–F3 |

> Contrato N1. Incluí AV-01A, AV-01B, AV-01C en los ejemplos de K1 y en los tests dirigidos de las tareas indicadas. Tomá docs/plans/notificaciones/etapas/n01-bandeja/plan.md. Completá K0 y K1. Comprobá en particular «Aprobación en una copia y rechazo en otra». Anotá toda diferencia en Cambios al contrato y dejá los ejemplos del caso válido, del rechazo y del cambio concurrente disponibles para los dos carriles.

### Límites físicos de esta entrega

La campana sigue en Account. Los nuevos contenedores de página se montan desde cada área, sin agrandar el paquete inicial. Forms implementa su publicación y autorización en su módulo. Las dos proyecciones de N1 se configuran por separado.

**Alcance del 20/12 · AV-01C.** B3–B6, B10, F1–F3 cubren el caso de la spec en contrato, implementación y prueba dirigida. Proyectar solo hechos autorizados por E10. Separar lectura de una entrada, confirmación de recepción y cierre. El aviso de seguridad conserva sus destinos aun si se revocaron sesiones. Aplicar la [matriz por canal](../../creacion-asistida.md#matriz-de-operación-y-canal) y verificar el [transporte](../../entrega-programada.md) con el productor de esta fase.

## Back

| Estado y tarea | Espera | Destino y cambio | Referencia y prueba dirigida |
|---|---|---|---|
| Pendiente · B1 (R) | K1 | `Domain/Tenancy/Member.cs` · Incorporar rotación de período en alta y reingreso, separada de JoinedAtUtc. Cubrir invitación, baja, suspensión y cierre | `Domain/Authorization/Role.cs` · `NoticeHistoryMemberTests.cs` → Reinvitar la misma fila asigna otro período sin reescribir la fecha histórica |
| Pendiente · B2 (R) | B1 | `Domain/Notifications/MemberNoticeEntry.cs` · Separar PersonalNoticeEntry y marcas personales de una tarea viva. Fijar en K1 una sola autoridad de leído por clase para ruta antigua, campana e historial. Registrar en `TableRetention.txt` la purga y coordinarla con el trabajo 6 sin borrar el estado de entradas vigentes | `Domain/Authorization/Role.cs` · `NoticeHistoryMemberNoticeEntryTests.cs` → Guardar no amplía plazo y dos leídos son equivalentes. Con reloj a 91 días y la entrada aún vigente, no reaparece como no leída |
| Pendiente · B3 (R) | B2 | `Application/Services/Notifications/NoticePeriodService.cs` · Resolver período por sesión y generación y cerrar acceso previo en el flujo de invitaciones. Rechazar caché obsoleta | `Application/Services/Notifications/NotificationService.cs` · `NoticeHistoryNoticePeriodServiceTests.cs` → El trabajo de un período cerrado no se entrega tras reingreso |
| Pendiente · B4 (R) | B3 | `Application/Modules/Forms/Services/FormApprovalService.cs` · Publicar hecho mínimo de decisión junto a la transición mediante puerto. Incluir origen y actor humano permitido sin motivo privado | `Application/Services/Notifications/NotificationService.cs` · `NoticeHistoryFormApprovalServiceTests.cs` → Rollback no deja entrada, repetición de decisión no duplica |
| Pendiente · B5 (R) | B4 | `Application/Services/Notifications/NoticeHistoryService.cs` · Separar consulta por cursor de detalle. Agrupar reautorización por origen y limitar páginas de relleno | `Application/Services/Notifications/NotificationService.cs` · `NoticeHistoryServiceTests.cs` → Página de invisibles conserva continuación sin total oculto |
| Pendiente · B6 (R) | B5 | `Application/Services/Notifications/NotificationService.cs` · Mantener semántica de campana y POST anterior. Resolver por clase, priorizar pendientes, completar novedades e invalidar tema | `Application/Services/Notifications/NotificationService.cs` · `NoticeHistoryNotificationServiceTests.cs` → Cliente viejo ignora tipo nuevo y puede marcar una entrada visible |
| Pendiente · B7 (R) | B6 | `Application/Services/Notifications/NoticePreferenceService.cs` · Separar preferencia y marcado en NoticeMarkService. Guardar en ámbito actual y refrescar por generación | `Application/Services/Notifications/NotificationService.cs` · `NoticeHistoryNoticePreferenceServiceTests.cs` → Desactivar el resumen no oculta historial ni cambia otro perfil |
| Pendiente · B8 (R) | B7 | `Infrastructure/Persistence/Readers/NoticeHistoryReader.cs` · Proyectar por titular y período antes de ordenar. Usar índice de fecha e Id y purga acotada por destino | `Infrastructure/Persistence/Readers/RoleReader.cs` · `NoticeHistoryReaderTests.cs` → Mismo instante y dos páginas sin pérdidas, consulta acotada al duplicar historial |
| Pendiente · B9 (R) | B8 | `Infrastructure/Persistence/Configurations/NoticeHistoryConfiguration.cs` · Distribuir por dueño los mapeos de la spec, índices, protecciones y filtros por destino. Separar la configuración del núcleo y la del módulo. Una migración por destino bajo un único responsable, con snapshot y datos de versión anterior | `RoleConfiguration.cs` · `NoticeHistoryMigrationTests.cs` → Solo la transición válida produce entrada y el otro intento devuelve conflicto |
| Pendiente · B10 (R) | B9 | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/NoticeHistoryIsolationTests.cs` · Ejecutar la misma operación visible, ajena y revocada en dos copias. Cubrir cierre, purga y exclusión de datos del perfil anterior | `LiveNoticesMultiCopyTests.cs` · `NoticeHistoryIsolationTests.cs` → El listado se invalida y no conserva el asunto |
| Pendiente · B11 (R) | B10 | `Application/Services/Notifications/NoticeHistoryActionSource.cs` · Aplicar la matriz de acciones de esta etapa. Separar fuentes, adaptadores y pruebas de exclusión humana. Actualizar el inventario MCP solo para capacidades efectivamente registradas | `RoleActionSource.cs` · `NoticeHistoryCapabilityTests.cs` → La ruta y el permiso coinciden con la operación y se rechaza el acceso revocado |

**Datos bajo control de la migración.** `MembershipPeriods`, `PersonalNoticeEntries`, `MemberNoticeEntries`, `PersonalNoticePreferences`, `MemberNoticePreferences`. La primera tarea que use una tabla introduce su mapeo y lector mínimo en la misma unidad compilable. La tarea de persistencia integra las configuraciones, revisa el inventario de tablas, ejecuta la migración y compara el snapshot. Registrar sujetos en la exportación y el cierre y comprobar la purga también en organizaciones suspendidas.

**Trabajo con carga.** Filtrar por propietario antes del cursor y reautorizar por lotes. Acotar el trabajo aunque haya páginas enteras invisibles y devolver continuación sin revelar cuántas se descartaron.

**Paso entre versiones.** Partir de una copia anterior con un miembro activo. Abrir el período inicial una única vez, sin reconstruir decisiones privadas del pasado. Poner los lectores antes del primer evento nuevo. La reversión detiene la proyección y deja operativa la campana original.

> Back N1. Seguí docs/plans/notificaciones/etapas/n01-bandeja/plan.md con el contrato cerrado. Ejecutá B1 a B11 en orden. Hacé fallar el caso «Recibir la novedad 51 y guardarla desde el historial», implementá y comprobá «La campana conserva 50 y el cursor recupera la entrada sin doble marca». Un test dirigido y el build por tarea. Conservá los límites de dependencias y la autoridad de cada capa.

## Front

**AV-01C · F1–F3.** Aplicar los [cambios de Diseño](../../diseno/general.md#variantes-compartidas) y la [prueba de la spec](spec.md#aceptación-de-contrato) en las tareas indicadas. Aplicar [NA-Revision aprobada el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado) en los pares indicados en [Pantallas](spec.md#pantallas) y conservar la base en lo demás.

Referencia real para estructura y estados en `src/layouts/notifications/NotificationsPage.tsx`. El detalle funcional de cada fila está en [Pantallas](spec.md#pantallas). Usar la estructura del propietario, clientes en `api/`, códigos en `errors.ts`, textos es/en y carga diferida de páginas. Compartir en `shared/` únicamente presentación y contratos neutrales.

| Tarea | Espera | Tablero y destino | Prueba de interacción |
|---|---|---|---|
| Pendiente · F1 (R) | K1 | `NT-Bandeja` · `V3B-Bandeja` → `src/shared/notifications/components/NotificationHistory.tsx` | `NotificationHistory.test.tsx` · S-082 sale del resumen, sigue localizable y se puede guardar. En teléfono mostrar asunto, fecha y menú de fila. Ante 404 retirar la fila. Una fuente caída muestra cobertura parcial y reintento sin borrar el resto. |
| Pendiente · F2 (R) | F1 | `NT-Preferencias` · `V3B-Preferencias` → `src/shared/notifications/components/NoticePreferences.tsx` | `NoticePreferences.test.tsx` · Alternar en Personal no modifica Delta. En móvil la explicación precede al control. Conflicto ofrece «Ver lo nuevo» y mantiene el valor aún no aplicado. |
| Pendiente · F3 (R) | F2 | `NT-Abrir` · `V3B-Abrir` → `src/shared/notifications/components/NoticeReturn.tsx` | `NoticeReturn.test.tsx` · Probar desde Bosque un vínculo de Delta en teléfono. Cancelar devuelve a la sesión anterior. Vencido, inexistente y ajeno muestran la misma salida segura. Nunca mostrar el asunto antes de autorizar. |

Al completar el primer componente de cada acceso, enlazar la ruta del dueño, consulta, permisos, retorno y caché. Las escenas compartidas se montan en los contenedores de `src/areas/personal/notifications/pages/` y `src/areas/business/notifications/pages/` según su acceso, con pruebas por separado. No cargar páginas de módulos desde layouts. El adaptador de acción se incorpora con su formulario, siguiendo `src/areas/business/roles/assistantActions.ts`.

> Front N1. Tomá docs/plans/notificaciones/etapas/n01-bandeja/plan.md. Con K1 cerrado, resolvé F1 a F3 con los estados descritos en la spec. Mostrá cómo se verifica «Partir de 50 tareas actuales y una novedad adicional. Abrir desde el historial en teléfono, marcar desde cliente anterior, cambiar de acceso y revertir una decisión. Un enlace de vuelta conserva solo filtros autorizados.» con los datos de prueba. Corré prueba dirigida, tsc -b y lint de lo tocado. Registrá la entrada al recorrido sin repetir la verificación de la etapa.

## IA, reportes y MCP de la etapa

Propuesta de preferencia en NT-Preferencias por acceso, sin exponer datos de bandeja ni operaciones de sesión a credenciales. Leer y guardar son marcas del titular. Sin dataset de entradas personales.

Guardados que se prueban con una propuesta tipada por acceso y recurso, cada uno con su versión separada.

- `personalnoticepreferences.edit@1` → `PUT /api/me/notifications/preferences`

Usar `Application/Services/Notifications/NoticeHistoryActionSource.cs` como destino de propuestas siguiendo `Application/Services/Roles/RoleActionSource.cs`. Las propuestas personales no tienen writer de credencial.

Mantener la clasificación de escrituras compartidas con Business y el rechazo de credenciales sin identidad humana.

## Revisión y cierre

**No ampliar el alcance de la campana.** La fila Member y JoinedAtUtc permanecen al volver. Capturar MembershipPeriodId desde la autoridad de membresía, nunca del cliente. Cerrar el período previo antes de abrir otro. Suspender oculta, la baja termina. Revalidar al abrir y al entregar. Cruzar con el [backlog](../../../../backlog.md) y las [reglas de verificación](../../verificacion.md). Al cerrar, actualizar `docs/features/notificaciones.md`, bandeja y fuentes de Forms, el manual de las tareas verificables y los AGENTS de carpetas nuevas. La revisión de E10 conserva los ensayos que requieran topología de despliegue. Trasladar la sección siguiente al backlog y conservar el vínculo a la spec hasta completar el cierre.

## Verificación de la etapa n1-bandeja

Cruzar AV-01A, AV-01B, AV-01C con los resultados de los dos carriles y el [criterio común de aceptación](../../verificacion.md#aceptación-por-etapa). En la copia del corte, reproducir el recorrido de usuario y la pérdida de autoridad o el fallo indicado en la spec. Verificar efectos persistidos y efectos ausentes.

Partir de 50 tareas actuales y una novedad adicional. Abrir desde el historial en teléfono, marcar desde cliente anterior, cambiar de acceso y revertir una decisión. Un enlace de vuelta conserva solo filtros autorizados.

Aprobar S-082 en otra copia, abrir el aviso 51, guardarlo y retirar el permiso. Probar rollback, lecturas simultáneas, ID de otra cuenta, fuente caída, reconexión SSE y reingreso con nueva membresía. Verificar que el cliente anterior no pierda avisos vivos.

En el front, `scripts/test-e2e-real-n1.mjs` recorre los casos de [Cómo se cierra](spec.md#cómo-se-cierra). `scripts/recorrido-usuario-n1.mjs` y `docs/design/recorridos/n1-bandeja.json` conservan identidad inicial, regreso y resultado. `scripts/galeria-etapa-n1.mjs` contrasta `NT-Bandeja`, `NT-Preferencias`, `NT-Abrir` y variantes móviles como antecedentes. La referencia visual definitiva es `V3B-Bandeja`, `V3B-Preferencias`, `V3B-Abrir` con sus pares `M-` en las cuatro marcas. Cubrir 1440, 390 y 320, con control del quiebre a 768. Verificar contrato y E2E una vez en la copia del corte. Proveedores reales solo con autorización explícita.

## Relación con otras etapas

- **Usa de las anteriores.** [N0](../n00-cimientos/plan.md) · Inventario N0–N12, claves alfanuméricas, lector de versiones y lienzo separado comprobables. Deja contratos de extensión, sin emisión.
- **Deja para las siguientes.** Lectura propia en dos accesos, ciclo de membresía y actualización desde otra copia. Consumidores directos [N2](../n02-escalamientos/plan.md).

## Cambios al contrato

## Para decidir

Producto cerrado según [NOT-048–054 y D1–D7](../../plan-maestro.md#decisiones-y-alcance). Las [ampliaciones visuales](../../diseno/general.md#ampliaciones-del-20-de-diciembre) conservan su propia validación. La validación visual pertenece al lienzo de esta tanda.
