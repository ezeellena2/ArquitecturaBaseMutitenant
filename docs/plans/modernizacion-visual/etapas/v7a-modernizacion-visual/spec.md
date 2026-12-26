# V7A · Especificación de la modernización progresiva

**Estado:** insumo · se retira cuando la última superficie tenga un dueño y las reglas, variantes y pruebas adoptadas queden en las fichas y el arnés correspondientes. V7B a V7H ya se adoptaron: donde esta spec dice que su adopción está pendiente, vale el [resultado del cierre](../../README.md#resultado-del-cierre). [Plan de adopción](plan.md) · [Mapa del front](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4204720e7b19c74f17dc90fc5e144533432eceab/docs/design/estudio/V7A/README.md).

## Qué leer

1. [Corte de diseño](../../plan-maestro.md), [revisión transversal](../../revision-transversal.md), [contraste con el front](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4204720e7b19c74f17dc90fc5e144533432eceab/docs/design/estudio/revision-integral.md) y [variantes](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4204720e7b19c74f17dc90fc5e144533432eceab/docs/design/estudio/V7A/variantes.md). La UI aprobada resuelve la composición. La ficha y la autorización de cada operación determinan qué se puede hacer.
2. [Organizaciones](../../../../features/organizaciones.md), [Roles](../../../../features/roles.md), [Identidad](../../../../features/identidad.md), [permisos](../../../../rules/permisos.md), [multitenancy](../../../../rules/multitenancy.md), [concurrencia](../../../../rules/concurrencia.md), [idempotencia](../../../../rules/idempotencia.md) y [paginado](../../../../rules/paginado-y-busqueda.md). Conservar la separación de accesos y empresas.
3. [ADR 0061](../../../../decisions/0061-nadie-da-lo-que-no-tiene.md) para delegación, [0066](../../../../decisions/0066-lo-que-no-se-sabe-si-salio.md) para entregas inciertas, [0068](../../../../decisions/0068-acciones-del-asistente.md) y [0074](../../../../decisions/0074-ia-integral-reportes-y-mcp.md) para acciones y lecturas.
4. [Controlador](../../../../../src/ArquitecturaBaseMultitenant.Api/Controllers/Organization/OrganizationUsersController.cs), [permisos declarados](../../../../../src/ArquitecturaBaseMultitenant.Domain/Authorization/Permissions.cs), [piloto y fuentes del front](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4204720e7b19c74f17dc90fc5e144533432eceab/docs/design/estudio/V7A/piloto.md) y [matriz de pruebas](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4204720e7b19c74f17dc90fc5e144533432eceab/docs/design/estudio/V7A/pruebas.md). El caso de referencia es Usuarios de Organización.

## Qué se construye

V7A fija la correspondencia entre las 491 parejas aprobadas y las piezas actuales. El artefacto es documental. Se distinguen 344 parejas con anfitrión, 36 parciales, 108 de desarrollo diferenciado, dos de intercambio externo y un comparador. Esas cifras orientan la planificación. No miden porcentaje implementado. Los enlaces de [tareas](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4204720e7b19c74f17dc90fc5e144533432eceab/docs/design/estudio/V7A/tareas.md) recuperan la fuente aprobada y los de [componentes](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4204720e7b19c74f17dc90fc5e144533432eceab/docs/design/estudio/V7A/componentes.md) muestran dónde verificar el comportamiento.

El objetivo del piloto posterior es mantener la tarea al cambiar de ancho o marca, distinguir entrega de membresía y facilitar lectura y acciones sin ampliar facultades. La corrección identificada de revocación alinea el front con el permiso vigente del servidor. Se separa del cambio de disposición para poder probarla y revertir la presentación de forma independiente.

## Pantallas

| Acceso y referencia | Estados y recorridos | Contrato al adaptar |
| --- | --- | --- |
| Organización · V2A-Usuarios y M-V2A-Usuarios | U01–U07. Usuarios, invitación, entrega incierta, carga, vacío, búsqueda y cuota | Mantener filtros, resumen global, orden y entrada por identificador |
| Organización · V2A-Usuario y M-V2A-Usuario | U08–U15. Acceso, empresa, rol, último dueño, acceso perdido, consulta y quitas | Mantener el alcance de cada rol y las operaciones distintas de empresa y organización |
| Organización · V6A-A02 y M-V6A-A02 | U16–U21. Pasos 13–18 de V6A | Completar la lista vigente con entrega, explicación y reenvío |
| Organización · V6A-A03 y M-V6A-A03 | U22–U29. Pasos 19–26 de V6A | Completar la ficha con canales, entrega, delegación y reenvío |
| Plataforma · V2F-Consultas y M-V2F-Consultas | Control transversal T01 en las cuatro marcas | Comprobar el acceso a Más a 320 px en el marco existente. El flujo de consultas conserva su dueño |
| Sistema · V6A-A21 y M-V6A-A21 | Trece ejemplos de listas | Comparar patrones por recurso y acceso. Sin URL de producto propia |

Los [estados exactos](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4204720e7b19c74f17dc90fc5e144533432eceab/docs/design/estudio/V7A/piloto.md) se leen por selector desde uno. La matriz de [marcas y anchos](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4204720e7b19c74f17dc90fc5e144533432eceab/docs/design/estudio/V7A/marcas.md) preserva cuatro diseños. El control adicional U30 cruza permisos en ambas vistas y no agrega lienzos.

### Cierre visual de V7C

Decisión 330 del 19/12/2026. Aprobadas en Genérico para escritorio y celular las 25 parejas y 188 situaciones por dispositivo de `docs/design/estudio/V7A/README.md` del front. Aplicar la navegación de la decisión 328. En las doce listas compactas abrir el detalle por nombre y reunir las acciones autorizadas en el menú independiente. En Historial y Dueños conservar solo la consulta por fila. Las fuentes V2A, V2B y V6A conservan los demás estados. El inventario sigue en 491 parejas.

| Recorrido | Referencias de escritorio y móvil con prefijo M- | Comprobar al implementar |
| --- | --- | --- |
| C01–C06 | V2A Roles, Editar rol, Cuentas, Operadores, Ficha y Permisos | Distinguir roles homónimos por ámbito, permisos individuales y protección de la propia cuenta |
| C07–C14 | V2B Empresas, Miembros y Roles de empresa con altas y edición | Conservar empresa activa y pestaña. Separar quita local de baja en la organización |
| C15–C21 | V2B Organizaciones, alta, Historial, Dueños, Módulos, Dominio y Página pública | Mantener el acceso de Plataforma. Coordinar Integraciones con V7F |
| C22–C25 | V6A A01, A04, A05 y A06 | Separar entrega, aceptación y permisos efectivos. Una entrega incierta exige comprobar antes de repetir |

La aprobación de V7C se limita a esas 25 parejas. La verificación física sigue [diferida](../../../../backlog.md#rediseño-v7b-a-v7h).

### Cierre visual de V7D

Decisión 331 del 19/12/2026. Se aprueban 72 parejas en Genérico, escritorio y celular. Consultar en el front `docs/design/estudio/V7A/README.md`, sección «Cierre visual de V7D», para los identificadores de las fuentes y sus pares M-. Las 451 situaciones incluyen los antecedentes funcionales. El inventario general conserva 491 parejas.

| Recorrido | Fuentes | Comprobar al implementar |
| --- | --- | --- |
| D01–D16 | V2C | Separar dominio, publicación y auditorías. D12 oculta los datos internos que ve Plataforma en D15 |
| D17–D40 | V2D | Conservar alcance, motivo y confirmación de identidad. Bloquear aprobación sin cuenta. Distinguir publicación de aceptación |
| D41–D56 | V2E 01–16 | Un saludo en Inicio y un regreso en Más. Mantener los permisos y la recuperación independiente de altas y solicitudes |
| D57–D64 | V2E 17–24 | Tareas de la decisión 319. Corresponden a JP5/F8 tras el contrato de JP2. Consultar la ejecución incierta antes de repetir |
| D65–D68 | V2G 37–40 | Avisos existentes por acceso y destino. N0–N12 continúa por separado |
| D69–D72 | V6A A07, A11, A17 y A19 | Conservar privacidad, límites del servicio, zona de Organización y versión legal programada |

La aprobación no cambia permisos ni autoriza desarrollo. Quedan pendientes adopción, pruebas de producto y contraste de las demás marcas.

### Cierre visual de V7E

Decisión 332 del 19/12/2026. Se aprueban 38 parejas y 479 situaciones por dispositivo en Genérico. El índice del front en `docs/design/estudio/V7A/README.md`, sección «Cierre visual de V7E», identifica el origen de escritorio y el par M-. Las condiciones de acceso de cada operación siguen en [Identidad](../../../../features/identidad.md).

| Recorrido | Fuentes | Verificación de producto pendiente |
| --- | --- | --- |
| E01–E19 | V5A | Mantener el canal y el acceso elegidos. Diferenciar el pedido de recuperación del cambio efectivo |
| E20–E24 | V5B | Respetar invitación, consentimiento, origen y destino del enlace y disponibilidad del perfil |
| E25–E33 | V5C | Separar métodos de ingreso y chats. Excluir exportación de la adopción hasta su contrato. Comprobar cambio de perfil y aviso de respaldo |
| E34–E37 | V5D | Reservar el marco público al portal y al sitio publicado. Preservar búsqueda y retorno desde documentos |
| E38 | V6A A16 | Aplicar idioma y zona personales solo al titular |

La aprobación cubre diseño. Las ampliaciones, las otras marcas y las verificaciones funcionales se mantienen independientes.

### Cierre visual de V7F

Decisión 333 del 19/12/2026. Aprobadas 146 parejas en Genérico para escritorio y celular. En el front, la sección «Cierre visual de V7F» de `docs/design/estudio/V7A/README.md` enlaza cada pareja, sus variantes compactas y el recorrido de 1.157 situaciones por dispositivo. La decisión cubre la composición con menú y submenú según acceso.

| Tareas | Origen | Condiciones para implementar y verificar |
| --- | --- | --- |
| F001–F033 | V2B y V2F | Separar asistencia, atención y administración. Mantener las plantillas de sistema en consulta |
| F034–F069 | V2G | Consultar el cupo en la conversación y la política de clave propia en la organización |
| F070–F089 | V3A | Distinguir bandejas, responsable, ventana y consentimiento al enviar un Flow en F081 |
| F090–F124 | V3A | Mantener F112–F113 en Personal y F114–F116 en Organización. La resolución humana de pendientes depende de la decisión 323. Reactivación sigue en Módulos y suscripciones |
| F125–F146 | V6A, V6C y V6D | Respetar la vigencia de la asistencia en F141, los permisos en F143–F144 y la consulta de proveedores y modelos en F145–F146. P2, P5 y MCP saliente conservan sus dependencias |

Las otras marcas y las verificaciones de producto siguen pendientes.


### Cierre visual de V7G

Decisión 334 del 19/12/2026. Aprobadas en Genérico las 97 parejas de Formularios y sus 1.702 situaciones por dispositivo. El [índice de tareas](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/design/estudio/V7A/README.md#cierre-visual-de-v7g) identifica fuentes, acceso y variantes de escritorio y celular. Rigen las operaciones de [Formularios](../../../../features/formularios.md).

| Tramo | Tareas | Condiciones de implementación |
| --- | --- | --- |
| V4A | G001–G023 | Mantener carga, navegación y destino autorizado. Las carpetas, G002–G007, se programaron con la E26. G016 se contrasta con T22R |
| V4B | G024–G044 | Diferenciar propuesta, borrador y publicación. G035 conserva WhatsApp externo. G041 espera T22R |
| V4C | G045–G068 | G046 selecciona por nombre y consulta desde el menú. G051–G053 esperan T22R. G056 separa participante y operador |
| V4D | G069–G087 | G069 conserva las columnas de escritorio y dos líneas en teléfono. Menú y consulta del mismo pedido. Selección compartida con exportación y tablero. G083 espera T22R |
| V4E | G088–G097 | La gestión móvil G090–G096 y su entrada G089 requieren permiso individual, identidad y motivo según operación |

De las 97 parejas, 76 tienen anfitrión, 19 son parciales y dos contrastan el canal externo. La adopción y las verificaciones de producto quedan pendientes.


### Cierre visual de V7H

**Decisión 335 · 19/12/2026.** Se aprueban en Genérico [los trece ejemplos de A21](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2b61f441081fb29e0d160a46b835b04415f6e692/docs/design/estudio/V7A/README.md#cierre-visual-de-v7h), escritorio y celular. Doce listas y un ordenamiento, con 26 vistas por tamaño. V6A conserva sus pasos 135–147. H compara pantallas de C, D y F. Cada una conserva sus operaciones y ámbito. El comparador no tiene ruta, autorización o mutación independiente.

| Casos | Condición de aceptación al incorporar el anfitrión |
| --- | --- |
| H01–H04 | Distinguir roles homónimos, ámbito, número de usuarios, empresa de baja y organización en revisión. Cancelar orden conserva el anterior. Consultar una organización no cambia el acceso |
| H05–H07 | Métodos protegidos, ámbito de auditoría y motivos reservados. Abrir no resuelve ni divulga datos de otro acceso |
| H08–H11 y H13 | Conservar baja de promociones, ausencia de dato frente a cero, bandeja, plazo, idioma de plantilla y número. Consultar no inicia mensajes |
| H12 | Versión vigente, programada y fecha de aplicación inequívocas. Sin publicación al consultar |

El [inventario](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2b61f441081fb29e0d160a46b835b04415f6e692/docs/design/estudio/V7A/tareas.md) conserva 491 parejas y 6.004 estados de origen por dispositivo. En Soporte 07 el estado inicial es Grabando en escritorio y Cámara o galería en celular. Mantener esa diferencia intencional. Las cuatro marcas conservan las aprobaciones previas. El cierre de composición B–H en Genérico no acredita la aplicación.

Para cada lista aplicar [las pruebas de V1E](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2b61f441081fb29e0d160a46b835b04415f6e692/docs/design/estudio/V1E-Sistema/pruebas.md#comparador-a21). Cerrar devuelve la búsqueda y el foco si se conserva el permiso. Si cambia el acceso se retiran datos y acciones antes de mostrar otra respuesta. Las excepciones de selección, comparación y decisión mantienen su semántica original. Conservar las nueve operaciones del piloto y el [orden de adopción](plan.md#adopción).

## Contrato

Sin rutas, cuerpos, códigos ni permisos nuevos. Para el piloto, conservar las nueve operaciones de `/api/users` con acceso Business y organización del contexto autenticado. El usuario de una empresa no obtiene administración de toda la organización por pertenecer a ella. Ninguna ruta recibe el identificador de organización como selector de acceso. El origen de datos sigue siendo la API vigente a través de los clientes tipados del front.

| ID | Operación bajo /api/users | Permiso | Entrada y respuesta vigente | Riesgo y control |
| --- | --- | --- | --- | --- |
| O1 | GET /paged | users.read | Página, búsqueda, orden, estado y empresa o sin empresa. Página de OrganizationUserHttpResponse | Mantener consulta al volver y descartar respuestas anteriores. Sin lecturas por fila |
| O2 | GET /filter-counts | users.read | Admite filtros de la consulta. El resumen de la lista se solicita sin filtros y devuelve conteos | Distinguir alcance global. No anunciarlo como resultado de la búsqueda |
| O3 | GET /{memberId} | users.read | GUID del miembro. Ficha con roles, empresas, estado y versión | Revalidar al abrir y al volver. No mezclar la clave del miembro con la de la invitación |
| O4 | POST /invitations | users.invite | InviteOrganizationUserRequest y clave idempotente. Respuesta de invitación emitida | Una intención por clave. Cambio de destinatario exige revisar el nuevo intento |
| O5 | POST /invitations/{invitationId}/resend | users.invite | GUID de invitación y clave idempotente. Resultado del cliente actual | Mostrar incertidumbre, confirmar y evitar una nueva emisión por refresco |
| O6 | DELETE /invitations/{invitationId} | users.invite | GUID de invitación. 204 sin cuerpo | Confirmar contacto y alcance. Si cambió su vigencia, reconciliar. Corregir la visibilidad en U30 |
| O7 | PUT /{memberId} | users.manage | UpdateOrganizationUserRequest con versión. Devuelve nueva versión | Guardar las asignaciones y el estado juntos, conservando empresas inactivas y límites de delegación |
| O8 | PUT /{memberId}/status | users.manage | ChangeOrganizationUserStatusRequest con versión. Devuelve nueva versión | No desactivar al propio usuario ni dejar sin último dueño activo |
| O9 | DELETE /{memberId} | users.manage | GUID y versión en query. Sin cuerpo en éxito | Quitar membresía no elimina la cuenta global. Mantener la diferencia frente a O6 y a quitar solo una empresa |

**Otros datos.** El filtro de empresa actual consulta opciones al abrirse con companies.read. La edición conserva las guardas actuales para opciones y roles. No cambiar los contratos de datos de referencia, pestañas, propuestas de módulos ni las invitaciones desde empresa. No introducir un permiso genérico de administración para simplificar la tabla.

**Errores y reintentos.** Manejar ProblemDetails por código y por la respuesta declarada en cada operación. No inferir éxito del texto ni del color. Validación local sin escritura y error de servidor asociado al campo cuando corresponda. Ante autenticación perdida, volver por el mecanismo vigente. Ante 403 retirar la acción que dejó de estar autorizada. Recurso de otra organización o inexistente queda inaccesible sin confirmar datos. Ante 409 por versión preservar los cambios y volver a leer antes de decidir. Los rechazos de negocio requieren su tratamiento propio.

| Caso del servidor | Comportamiento exigible |
| --- | --- |
| 403 Tenancy.Member.CannotDisableSelf | Explicar la restricción sin cambiar el estado de la fila |
| 403 Tenancy.Member.RolesNotHeld o Tenancy.Member.HasMorePermissions | Rechazar el cambio no delegable, mantener lo vigente y revisar el alcance |
| 409 Tenancy.Member.LastTenantAdmin | Conservar un dueño activo. Volver a la ficha sin simular la baja |
| 409 Invitations.Invitation.AlreadyPending | Identificar la invitación pendiente antes de ofrecer otra operación autorizada |
| 429 Messaging.Email.DailyLimit | Respetar retryAfter, sin guardar ni repetir automáticamente. Separar de una cuota HTTP genérica |
| Resultado incierto tras enviar | Consultar la proyección y la operación vigente. Conservar identidad del intento donde corresponda. No emitir otro mensaje al recuperar la vista |

**Hallazgo de permisos.** La operación O6 usa Permissions.Users.Invite en el controlador. En el front, el menú de UsersPage controla Revocar con canManage y el de UserDetailPage agrupa ese ítem bajo canManage. Ambos permisos incluyen lectura por separado. Probar las cuatro combinaciones sin añadir permisos al rol. Volver a cargar si la invitación ya no está vigente. La comprobación estática no acredita el resultado de un E2E.

## Datos

Sin tablas nuevas, migración, índices, almacenamiento remoto, cookies adicionales ni cambios en RLS. El estado de membresía, la vigencia y la entrega son independientes. Pending, Sent, Uncertain y Failed proceden de la proyección actual de la cola. Un valor nulo no es una falla. El estado local de consulta no decide si la cuenta pertenece a la organización.

La versión confirmada y la autorización del servidor prevalecen sobre la UI y la caché. Ante cambio de organización o acceso limpiar las consultas privadas, invalidar la pantalla de detalle y rechazar respuestas tardías. Mantener datos de presentación por pestaña según Tema. No guardar contenido privado en almacenamiento persistente para implementar el regreso.

Sin nuevos workers, familias RabbitMQ, tareas periódicas, reservas de cupo, caché distribuida ni claves Redis. La UI no incorpora coordinación entre réplicas. Las operaciones actuales conservan sus garantías de servidor. Probar dos sesiones con la misma versión y la misma intención idempotente donde aplique. Cero consultas periódicas de pendientes nuevas y cero solicitudes por cambio exclusivo de marca. Con mil resultados, el cliente consulta la página y las opciones necesarias, sin recorrer el conjunto del servidor. Si una variante necesitara nuevos datos se detiene esa operación y se planifica el contrato con sus controles de aislamiento y escala.

## Pasos

| Paso | Responsable y referencia | Resultado |
| --- | --- | --- |
| A1 | Diseño · inventario y revisión integral | Matriz por tarea, superficie vigente y etapas independientes |
| A2 | Front · shared/ui, áreas y registros de módulos | 118 referencias, 18 familias y decisión de coexistencia |
| A3 | Contrato · controlador y permisos vigentes | Matriz O1–O9 y U30, sin ajustar el servidor ni mover autoridad |
| A4 | Calidad · pruebas actuales y galería | Casos T01–T72, U01–U29 y alcance de U30. Separar evidencia de hoy y expectativas futuras |
| A5 | Planificación · plan asociado | Dependencias, tramos, reversión y verificación antes de extender |

## Acciones del asistente

| Operación | Actor y autoridad | Asistente y confirmación | Lectura, reporte y MCP | Prueba |
| --- | --- | --- | --- | --- |
| Elegir presentación, tema, ancho y foco | Usuario local y tarea autorizada | Excluido. Son decisiones locales de presentación | Sin registro operativo nuevo, reporte, lectura semántica ni herramienta | T01–T04 |
| O1–O3 | Organización y users.read | Consultas actuales en el alcance vigente | Conservar OrganizationUserReadSource, org_users, org_find_person y org_invitations. Respetar la política de org_pending y de cada herramienta. Sin exponer nuevas rutas por inferencia | T21–T24 y T47 |
| O4 | Organización y users.invite | users.invite@1 abre la propuesta vigente y la persona confirma | Sin canal adicional de escritura o reporte derivado del rediseño | U02, U19 y T52 |
| O5 y O6 | Organización y users.invite | Mantener acciones humanas de la interfaz. Sin crear propuestas de reenvío o revocación | Sin ampliar MCP, reportes ni acceso desde un enlace | U18, U25 y U30 |
| O7 | Organización y users.manage | users.edit@1 y confirmación en la ficha, sujetas a delegación | Conservar política de datos y herramientas existentes | U09–U11 y T50 |
| O8 | Organización y users.manage | No crear una acción autónoma de estado. Mantener los límites de la edición actual | Sin herramienta de cambio de estado por el diseño | T49 y U30 |
| O9 | Organización y users.manage | users.remove@1 con destino, revisión y confirmación humana | Sin habilitar exposición remota nueva | U14 y T52 |

## Qué verificar al arrancar

Confirmar el corte del front y los módulos instalados, cotejar las referencias con ambos repositorios y comprobar que la revocación conserve el control por users.invite, estado e identificador. Revalidar I01 e I08 sobre los cambios ya incorporados. Comprobar los recorridos de las cuatro parejas, datos ficticios y vigencia de los textos de ambos idiomas. Revisar el registro de etapa antes de pedir ejecución al conductor.

## Decisiones tomadas

Conservar rutas y semántica. Adoptar por pantalla y variante compartida. Los cuatro diseños cambian la presentación en el mismo árbol. La propuesta comercial, proveedores, asistencias delegadas y edición móvil de biblioteca se mantienen en sus entregas específicas.

## Fuera de esta etapa

Implementación del front o back, cambios en reglas ejecutables, habilitación de módulos, pagos, llamadas reales, publicación del manual, modificación de aprobaciones o ejecución de otra etapa. El alcance de este documento es de preparación.

## Cómo se cierra

Verificar identificación y paridad de las 491 parejas, relación de cada tarea con pruebas y variante, existencia de fuentes, matriz de nueve operaciones, separación del permiso de revocación y la condición de salida por tanda. En desarrollo posterior, contrastar [la ficha](../../../../features/organizaciones.md) y el [manual de Usuarios](../../../../manual/organizacion/usuarios.mdx) al actualizar la UI. Renovar imágenes con datos ficticios y verificar Mintlify en la entrega funcional. La revisión de esta documentación no otorga los hitos Código listo ni Verificada.

## Requisitos previos

Diseño V1–V6 incorporado, permisos actuales consultados y mapa de componentes disponible. Para implementar, usar el plan, acreditar cobertura del arnés correspondiente y contar con la autorización de desarrollo.
