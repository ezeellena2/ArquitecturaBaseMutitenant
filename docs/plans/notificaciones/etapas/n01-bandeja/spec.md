# N1 · Bandeja e historial del núcleo (spec)

_Consolidación · 2026-12-20 · Clave `n1-bandeja`_

**Estado:** pendiente · [Plan de ejecución](plan.md) · [Programa de notificaciones](../../plan-maestro.md)

## Qué leer

1. [N0 · Preparación, identidad y contratos de extensión](../n00-cimientos/spec.md). Confirmar las capacidades usadas en K0.
2. Leer el [contrato común](../../contratos.md), las [decisiones aprobadas](../../plan-maestro.md#decisiones-y-alcance) y [orígenes e integraciones](../../../../features/notificaciones-integracion.md).
3. Fichas específicas para las tareas de esta etapa. [multitenancy](../../../../rules/multitenancy.md), [datos-personales](../../../../rules/datos-personales.md), [paginado-y-busqueda](../../../../rules/paginado-y-busqueda.md), [permisos](../../../../rules/permisos.md), [cache](../../../../rules/cache.md). Aplicar además las [reglas por frontera](../../verificacion.md).
4. Referencias verificadas en el árbol del proyecto. `Application/Services/Notifications/NotificationService.cs`, `Application/Services/Invitations/InvitationIssuer.cs`, `src/layouts/notifications/NotificationsPage.tsx`. Las rutas de destino del plan se crean o adaptan durante la implementación.

5. [Reglas y avisos](../../reglas-y-avisos.md), [creación asistida](../../creacion-asistida.md) y [entrega programada](../../entrega-programada.md). Aplicar al alcance de N1 y a las funciones ya disponibles.

## Qué se construye

Separar atención, historia y lectura. Conservar la experiencia de Plataforma y permitir guardar una decisión más antigua que el resumen.

Una persona que vuelve a la misma organización conserva su cuenta y comienza otro período de avisos.

**Condición de seguridad.** La fila Member y JoinedAtUtc permanecen al volver. Capturar MembershipPeriodId desde la autoridad de membresía, nunca del cliente. Cerrar el período previo antes de abrir otro. Suspender oculta, la baja termina. Revalidar al abrir y al entregar.

## Pantallas

**Alcance visual del 20/12 · [AV-01C](#aceptación-de-contrato) · F1–F3.** 01–03. Desde V2G y D65–68, separar lectura, guardado y retorno al origen. Conservar grupo y filtros al volver. Para Formularios usar G086 y los pares V4D-Campana y LC3-V4D-Campana. El dato retirado o ajeno desaparece sin revelar asunto ni convertir la lectura en decisión. [Criterio de Diseño](../../diseno/general.md#variantes-compartidas).

**[NA-Revision aprobada el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado).** `variantes` con `NA-Campana`, `NA-Forms`, `NA-Baja`, `NA-Cuenta`. Cada ID incluye su par `M-` en las cuatro marcas del inventario. E10 conserva la política de baja y la fecha de la cuenta.

**Presentación de base.** [V3B](../../diseno/n1-n3.md) aprobada el 17/12/2026. Pasos 01–03 de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4e24969db7befa02e90204ebdecc91e3a0eb398f/docs/design/recorridos/v3b-escritorio.json) y [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4e24969db7befa02e90204ebdecc91e3a0eb398f/docs/design/recorridos/v3b-telefono.json) en las cuatro marcas. Usar `V3B-Bandeja`, `V3B-Preferencias`, `V3B-Abrir` y sus pares con prefijo `M-` en el [manifiesto](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4e24969db7befa02e90204ebdecc91e3a0eb398f/docs/design/estudio/V3B-Notificaciones/canvas.json). Los identificadores NT de abajo mantienen la trazabilidad con la decisión de origen.

[Seguimiento de Diseño](../../diseno/general.md). [Versión aprobada del lienzo](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f94dcf70d804b29254cb0837c0d89e5c6d950047/docs/design/estudio/NT-Bandeja/canvas.json) (front `f94dcf70`). Recorridos de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f94dcf70d804b29254cb0837c0d89e5c6d950047/docs/design/recorridos/avisos-n01-escritorio.json) y [teléfono](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f94dcf70d804b29254cb0837c0d89e5c6d950047/docs/design/recorridos/avisos-n01-telefono.json).

**Aprobación de producto del 16/12/2026.** Pantallas 01–03 en Genérico, Nexobyte, Tower Travel y Del Sud. Escritorio de 1440 × 900 y teléfono de 390 × 844. Incluye la vista principal y los casos alternativos del recorrido vinculado en cada tamaño. Quedan fuera las copias, otras marcas y revisiones posteriores. La implementación y las pruebas de aplicación siguen pendientes.

Pares aprobados en orden de recorrido · `NT-Bandeja` / `M-NT-Bandeja` · `NT-Preferencias` / `M-NT-Preferencias` · `NT-Abrir` / `M-NT-Abrir`.

| Escena | Entrada, campos y acción | Estado alternativo y móvil |
|---|---|---|
| `NT-Bandeja` | Campana → Avisos. Mostrar el acceso y dos secciones del área, Atención con grupos por origen y Novedades por cursor. Buscador, área, estado, tipo y Guardados en Más filtros. Fecha, origen, asunto, lectura y acción en celdas distintas. Abrir y volver conserva posición. | S-082 sale del resumen, sigue localizable y se puede guardar. En teléfono mostrar asunto, fecha y menú de fila. Ante 404 retirar la fila. Una fuente caída muestra cobertura parcial y reintento sin borrar el resto. |
| `NT-Preferencias` | Desde Avisos, indicar si se incluyen novedades opcionales en la campana y mostrar ejemplo del resultado. Guardar con versión, descartar o volver. Distinguir el perfil activo. | Alternar en Personal no modifica Delta. En móvil la explicación precede al control. Conflicto ofrece «Ver lo nuevo» y mantiene el valor aún no aplicado. |
| `NT-Abrir` | Desde un vínculo interno pasar por la resolución de acceso existente. Mantener la referencia opaca, pedir ingreso o cambio explícito antes de resolver detalle. | Probar desde Bosque un vínculo de Delta en teléfono. Cancelar devuelve a la sesión anterior. Vencido, inexistente y ajeno muestran la misma salida segura. Nunca mostrar el asunto antes de autorizar. |

### Navegación propuesta

| Referencia | Ruta o anfitrión | Componente de la tarea |
|---|---|---|
| `NT-Bandeja` | `/avisos` | `F1` · `NotificationHistory.tsx` |
| `NT-Preferencias` | `/avisos/preferencias` | `F2` · `NoticePreferences.tsx` |
| `NT-Abrir` | `/avisos/abrir/{ref}` | `F3` · `NoticeReturn.tsx` |

Para crear desde una ficha con ID, el alta se abre desde su listado o editor y recibe la referencia al confirmar. En ningún caso se obtiene el acceso de la URL. Validar enlaces de retorno registrados. Si se pierde el permiso, salir sin conservar la carga en caché de otro perfil.

## Contrato

Cada fila define una operación. Leer acceso, tipos, cuota, 201, 202, concurrencia y control de integración con el [contrato común](../../contratos.md). Los campos seguidos de ? son opcionales. En una lectura, la tercera columna enumera filtros. En una escritura enumera el cuerpo. El permiso efectivo incluye siempre el del origen.

| Método y ruta | Acceso y permiso | Entrada | Respuesta | Borde |
|---|---|---|---|---|
| `GET /api/notifications` | C/B/P · `propio+Platform` | — | 200 lista actual + partial opcional | `GET` |
| `POST /api/notifications/{id}/read` | C/B/P · `propio+Platform` | — | 204 incluso si ya no está | `H` |
| `GET /api/notifications/entries` | C/B · `propio` | `after?, search?, area?, state?, kind?, saved?` | 200 cursor de Entry | `GET` |
| `GET /api/notifications/entries/{id}` | C/B · `propio` | — | 200 Entry con destino autorizado | `GET` |
| `GET /api/notifications/links/{ref}` | C/B · `propio` | — | 200 entryId y acción registrada | `GET` |
| `PUT /api/notifications/entries/{id}/read` | C/B · `propio` | — | 204 | `H` |
| `PUT /api/notifications/entries/{id}/saved` | C/B · `propio` | — | 204 | `H` |
| `DELETE /api/notifications/entries/{id}/saved` | C/B · `propio` | — | 204 | `H` |
| `GET /api/me/notifications/preferences` | C · `propio` | — | 200 showOptionalInBell,version | `GET` |
| `GET /api/organization/me/notifications/preferences` | B · `propio` | — | 200 showOptionalInBell,version | `GET` |
| `PUT /api/me/notifications/preferences` | C · `propio` | `showOptionalInBell, version` | 200 versión | `A personalnoticepreferences.edit@1` |
| `PUT /api/organization/me/notifications/preferences` | B · `propio` | `showOptionalInBell, version` | 200 versión | `H` |

### Errores propios

- `Notifications.Entry.NotFound` · 404 por acceso, período o recurso ausente
- `Notifications.Entry.InvalidCursor` · 400 si el orden o contexto cambió
- `Notifications.Preference.Stale` · 409 para política incompatible.

**Entry.** id, kind, params tipados, occurredAtUtc, read, saved, linkRef y expiresAtUtc. `search` solo abarca valores autorizados e indexables. La respuesta incluye nextCursor y partial. Resolver linkRef con la autoridad del origen después de seleccionar el acceso. Una alerta local de actualización nunca se persiste como una entrada laboral.

## Datos

Diccionario del [contrato común](../../contratos.md). Cada fila nueva incorpora los campos comunes de su clase y los campos particulares indicados. Las referencias entre destinos son escalares y carecen de FK física.

| Clase | Tabla | Columnas específicas y tipos | Restricción y acceso principal |
|---|---|---|---|
| C | `MembershipPeriods` | `MemberId:g, PeriodId:g, StartedAtUtc:t, EndedAtUtc:t?, Generation:i` | Única abierta por miembro, conservar cierre hasta purgar trabajo referenciado |
| P | `PersonalNoticeEntries` | `OwnerId:g, Kind:k, OriginId:g, OccurrenceId:g, OccurredAtUtc:t, ReadAtUtc:t?, SavedAtUtc:t?, ExpiresAtUtc:t` | Única propietario, tipo y ocurrencia. Cursor propietario, fecha e Id |
| T | `MemberNoticeEntries` | `MemberId:g, MembershipPeriodId:g, Kind:k, OriginId:g, OccurrenceId:g, OccurredAtUtc:t, ReadAtUtc:t?, SavedAtUtc:t?, ExpiresAtUtc:t` | Única período, tipo y ocurrencia. Historial por período, fecha e Id. Índice parcial guardados |
| P | `PersonalNoticePreferences` | `OwnerId:g, ShowOptionalInBell:b` | Única por titular, borrar con el espacio |
| T | `MemberNoticePreferences` | `MembershipPeriodId:g, ShowOptionalInBell:b` | Única por período. No heredar en el reingreso |

**Despliegue y reversión.** Partir de una copia anterior con un miembro activo. Abrir el período inicial una única vez, sin reconstruir decisiones privadas del pasado. Poner los lectores antes del primer evento nuevo. La reversión detiene la proyección y deja operativa la campana original.

**Carga y aislamiento.** Filtrar por propietario antes del cursor y reautorizar por lotes. Acotar el trabajo aunque haya páginas enteras invisibles y devolver continuación sin revelar cuántas se descartaron.

## Pasos

1. Forms produce una novedad para el autor humano autorizado al confirmar aprobación o rechazo, una por decisión. Sin motivo privado. Una transacción revertida no deja entrada. El detalle lo vuelve a habilitar Forms. La referencia caduca si el caso se invalida. Una cuenta sin origen compatible ve la explicación de la vista vacía.

2. La campana conserva un máximo de 50. Reservar primero los pendientes vivos visibles y completar con novedades recientes, deduplicar por clase e identidad y ordenar el resultado por fecha e ID. El indicador cuenta únicamente lo visible sin leer. Conservar el aviso local de actualización del front. Separar la marca global de aviso vivo del estado personal de una entrada. El cliente anterior que abre una entrada visible mediante la ruta antigua debe actualizar la misma marca.

3. El historial usa cursor de fecha e ID. Guardar no extiende la vigencia ni concede visibilidad. La preferencia inicial permite incluir u ocultar novedades opcionales en el resumen, sin borrar el historial. Personal y Business independientes. Desde una señal SSE se invalidan las consultas del ámbito afectado. Una falla de una fuente deja indicador parcial sin nombrar orígenes ajenos.

### Orden de implementación

El [plan de N1](plan.md#back) asigna archivos y pruebas por tarea. Después de K1, el orden del back comienza en `Domain/Tenancy/Member.cs` y termina la parte específica en `Infrastructure/Persistence/Readers/NoticeHistoryReader.cs`. El front trabaja sobre el contrato aprobado y sus datos de prueba, con los estados de la tabla de pantallas. El registro y la verificación de cada escena figuran en [Front](plan.md#front).

## Acciones del asistente

Propuesta de preferencia en NT-Preferencias por acceso, sin exponer datos de bandeja ni operaciones de sesión a credenciales. Leer y guardar son marcas del titular. Sin dataset de entradas personales.

El código de la última columna enlaza cada guardado con su propio contrato. `A` permite propuesta de la aplicación. `W` suma writer sólo para el recurso y el estado autorizados. `H` reserva la acción a una persona, `P` a Plataforma, `L` indica consulta sin efectos y `T` un borde técnico. Los GET no se publican automáticamente como herramientas. Aplicar la [matriz de exposición](../../contratos.md#asistente-reportes-y-mcp).

## Aceptación de contrato

### AV-01A · Campana y novedad 51

Conservar la lectura rápida y su POST sin requisito nuevo de clave. El detalle paginado se consulta por cursor estable sujeto al acceso, filtros y período. Guardado, leído y resolución del objeto son estados independientes. SSE solo indica que corresponde releer.

**Prueba.** Crear 51 novedades, empatar las dos últimas por fecha, desconectar una pestaña y marcar una entrada desde el cliente anterior. Repetir el leído cuando ya salió de la lista.

**Resultado exigido.** El POST devuelve 204. El cursor recupera la novedad desplazada una sola vez. Tras reconectar coinciden pestañas, sin duplicados, falsa resolución del pendiente ni inclusión de elementos revocados.

### AV-01B · Retorno autorizado

El vínculo opaco no contiene asunto, URL arbitraria ni autorización. Antes de resolver, pasar por ingreso y selección explícita de acceso ya existentes. En el contexto elegido, el resolvedor valida titular, período activo, vigencia, origen y permiso. Obtiene el ID de entrada y una acción interna registrada. El detalle reautoriza. Evitar registrar la referencia. Limpiar las consultas del acceso saliente.

**Prueba.** Abrir desde Bosque el vínculo de Delta. Cancelar, repetir, completar el cambio y después dar de baja y reinvitar al mismo miembro. Repetir desde una pestaña anterior y desde Personal.

**Resultado exigido.** Al cancelar se vuelve sin detalle. Solo el período original autorizado resuelve la referencia. Vencida, ajena o anterior devuelven 404 con la misma salida segura. Sin sesión se requiere ingreso. Ningún período hereda caché, contadores o enlaces.

### AV-01C · Historial y bajas protegidas

Proyectar solo hechos autorizados por E10. Separar lectura de una entrada, confirmación de recepción y cierre. El aviso de seguridad conserva sus destinos aun si se revocaron sesiones.

**Prueba y resultado exigido.** Cruzar una solicitud iniciada por Plataforma, cancelación y nueva solicitud con igual fecha. La referencia anterior queda inválida. Revocar el período laboral oculta la proyección y sus contadores sin generar envíos.

**Comprobación visual.** Abrir S-082 desde la campana, retirar el acceso y volver con foco seguro. Probar el historial protegido de baja sin sesión válida y sin exponer contactos. Los acuses de avisos puntuales se agregan en N4.

## Qué verificar al arrancar

N0 resuelve las parejas. Inventariar accesos, altas y reingresos, destino híbrido de cada tabla, cierre y baja, tarea de Forms y autorización actual de campana. Conservar la lista de 50 y la ruta antigua de leído.

## Decisiones tomadas

Lectura propia en dos accesos, ciclo de membresía y actualización desde otra copia.

Trazabilidad de los criterios en la [matriz de correcciones](../../trazabilidad.md). NOT-003, NOT-004, NOT-006, NOT-007, NOT-013, NOT-014, NOT-015, NOT-017, NOT-018, NOT-019, NOT-027, NOT-028, NOT-029, NOT-038, NOT-039.

## Fuera de esta etapa

Motores de reglas, entrega externa nueva e historia persistida de operadores.

## Cómo se cierra

Aprobar S-082 en otra copia, abrir el aviso 51, guardarlo y retirar el permiso. Probar rollback, lecturas simultáneas, ID de otra cuenta, fuente caída, reconexión SSE y reingreso con nueva membresía. Verificar que el cliente anterior no pierda avisos vivos.

| Dado | Cuando | Entonces |
|---|---|---|
| Aprobación en una copia y rechazo en otra | Intentar decidir la misma tarea | Solo la transición válida produce entrada y el otro intento devuelve conflicto |
| Resumen lleno de tareas vigentes | Recibir la novedad 51 y guardarla desde el historial | La campana conserva 50 y el cursor recupera la entrada sin doble marca |
| Lucía se retira y vuelve a Delta | Abrir el ID de su período anterior en otro navegador | 404, sin conteo, enlace ni notificación en vivo del período anterior |
| Solicitud visible al cargar | Quitar permiso antes del clic y volver atrás | El listado se invalida y no conserva el asunto |

## Requisitos previos

K0 confirma el inventario de fuentes, destino y módulos. Diseño coteja las escenas con la versión aprobada. K1 publica el contrato y sus ejemplos. En [verificación](../../verificacion.md) se distingue lo que requiere proveedor o dispositivo real.
