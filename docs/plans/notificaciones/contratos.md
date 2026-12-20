# Contrato común de notificaciones · N0–N12

_Fecha de origen · 2026-12-15_

**Estado:** insumo · se retira cuando el contrato generado, las fichas y los tests de cada etapa del [programa](plan-maestro.md) cubran estas obligaciones.

## Cómo leer las tablas de las specs

La fase 4 incorpora los hallazgos de la [revisión de partida](revision-integral.md). En K0 comparar el corte vigente con la spec. En K1 comprobar los [casos de aceptación](verificacion.md#aceptación-por-etapa) y sus rechazos. Cada operación pertenece a una sola etapa de alta. Las ampliaciones de una ruta anterior se prueban también con el cliente anterior.

Cada fila contiene un verbo y una ruta completa. Las etiquetas de la columna de acceso explican quién puede llegar al servicio. La columna de borde declara cómo entra la solicitud. Una capacidad habilitada para lectura no obtiene automáticamente permisos de escritura. El inventario abarca las operaciones previstas y los puntos actuales que se reutilizan, sin cambiar el contrato de producción en la fase documental.

| Acceso | Dónde vive | Requisito |
|---|---|---|
| C | Personal, núcleo | `Access.Consumer`, titular y espacio personal activo. Verificar la política de participante para una relación con una organización. |
| B | Organización, núcleo | `Access.Business`, membresía vigente. `propio` significa identidad humana y autorización del recurso propio, sin permiso administrativo. `notifications.receive` y `notifications.ack` son responsabilidades institucionales. |
| C/B | Campana y marcas de sesión | Declarar los dos accesos solo en operaciones de estado propio compartidas. Las rutas de lectura rápida históricas también aceptan Plataforma. Separar el guardado del Asistente por acceso. |
| B+ | Organización, módulo | `Access.Business`, `FeatureGate("automations")` y el permiso indicado. Las preferencias propias del módulo conservan al dueño de la sesión aunque solo tenga asignaciones de empresa. |
| E+ | Empresa con capacidad delegada | `HasCompanyPermission` sobre la empresa de la ruta. Requiere el módulo, autoridad del hecho y asignación efectiva. Un permiso general solo alcanza donde lo declara la política. |
| P | Plataforma | `Access.Platform` y `HasPlatformPermission` individual. Operaciones sensibles con prueba vigente, motivo y `SecurityEvent`. El operador permanece en su acceso. |
| Z | Baja anónima del dominio principal | `AllowAnonymous` y controller incluido explícitamente en `AccessDeclarationTests`. Prueba opaca acotada. No depende de la contratación. |
| W | Receptor de proveedor o emisor externo | Contrato de entrada autenticado por su perfil registrado, independiente de la sesión web. Ruta técnica anónima declarada. Una ruta global de módulo usa `InstalledModuleRoute` con categoría permitida. |
| M | MCP propio | Borde de Integraciones existente, credencial, permisos efectivos, cuota `integrationCall`, auditoría, catálogo autorizado y vínculo durable. |

Los accesos se obtienen de la autenticación y de la autoridad registrada del job o receptor. En la sesión empresarial manda exclusivamente `tenant_id`. El subdominio solo resuelve lo público. Una referencia del proveedor se resuelve mediante su registro protegido. Una petición externa no elige el ámbito mediante el cuerpo. Si Plataforma necesita actuar dentro de una organización, verificar autorización, registrar el evento y recién entonces abrir `ITenantScope.Enter` fuera de transacción en un punto autorizado. El reparto masivo usa trabajo por destino, sin hacer pasar al operador por miembro.

### Lectores, propuestas y efectos

| Borde | Condición de implementación |
|---|---|
| GET | Consulta autenticada. Para exponerla como herramienta se declara una proyección y permiso por separado. |
| H | Exclusiva de sesión humana. Confirmaciones, cambios de autorización, preferencias propias sin requisito de acción compatible, estructuras complejas y vínculos con dispositivos. Se enlaza al editor. |
| A | Acción de propuesta en la aplicación. Se guarda en el diálogo normal, con la identidad humana y una ruta compatible. |
| W | Acción declarada y writer MCP con permiso de negocio. Las altas, cambios y eliminaciones se limitan a borradores. La única ejecución de regla es la operación explícita de N9 con mandato. |
| L | Lectura con cuerpo para simulación o cálculo. Sin persistir, enviar ni reservar. La herramienta usa la misma evaluación autorizada. |
| P | Ruta reservada a operador. Sin credencial Business, writer o sesión empresarial. |
| T | Protocolo técnico. Verificación, protección de replay y cuota específica del contrato. No se expone como acción del Asistente. |

En rutas Business de uso propio sin permiso administrativo, `AssistantActionDeclarationTests.RequirementOf` no admite una definición de guardado organizacional sin permiso. Atravesar el diálogo humano y ofrecer enlace desde el Asistente hasta que exista una declaración compatible. La variante Personal sí declara la acción donde la tabla indica A. No inventar `notifications.self`, no otorgar un permiso administrativo por tener cuenta y no registrar un writer que suplante al propietario.

### Inventario para K1

Actualizado el 20/12/2026. Aplicar también los contratos compartidos de [producto](reglas-y-avisos.md), [canal](creacion-asistida.md) y [entrega](entrega-programada.md). La clase de una ruta se distingue del permiso y del canal autorizado. Confirmar el alta de un borrador no habilita una orden H o P. En las rutas W de avisos usar selecciones acotadas por referencia y comprobarlas en el servidor. En Plataforma la asistencia opera dentro del acceso de operador. Nunca publicar P mediante un writer Business.

| Etapa | Rutas | Guardados app A | Writers W | Humanas H | Lecturas con cuerpo L | Plataforma P | Técnicas T | GET |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| [N0](etapas/n00-cimientos/spec.md#contrato) | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| [N1](etapas/n01-bandeja/spec.md#contrato) | 12 | 1 | 0 | 5 | 0 | 0 | 0 | 6 |
| [N2](etapas/n02-escalamientos/spec.md#contrato) | 20 | 3 | 3 | 6 | 1 | 0 | 0 | 7 |
| [N3](etapas/n03-correo/spec.md#contrato) | 16 | 0 | 0 | 4 | 0 | 2 | 0 | 10 |
| [N4](etapas/n04-politicas/spec.md#contrato) | 46 | 0 | 5 | 12 | 2 | 12 | 0 | 15 |
| [N5](etapas/n05-plataforma/spec.md#contrato) | 22 | 0 | 0 | 5 | 0 | 9 | 0 | 8 |
| [N6](etapas/n06-clientes/spec.md#contrato) | 37 | 0 | 6 | 15 | 1 | 0 | 3 | 12 |
| [N7](etapas/n07-whatsapp/spec.md#contrato) | 6 | 0 | 2 | 0 | 0 | 0 | 0 | 4 |
| [N8](etapas/n08-secuencias/spec.md#contrato) | 33 | 1 | 6 | 12 | 3 | 0 | 0 | 11 |
| [N9](etapas/n09-asistente-mcp/spec.md#contrato) | 8 | 0 | 1 | 2 | 0 | 0 | 1 | 4 |
| [N10](etapas/n10-fuentes-externas/spec.md#contrato) | 19 | 0 | 3 | 9 | 2 | 0 | 1 | 4 |
| [N11](etapas/n11-canales/spec.md#contrato) | 28 | 0 | 3 | 13 | 0 | 1 | 1 | 10 |
| [N12](etapas/n12-operacion/spec.md#contrato) | 33 | 0 | 0 | 4 | 0 | 14 | 0 | 15 |
| **Total** | 280 | 5 | 29 | 87 | 9 | 38 | 6 | 106 |

De las 280 operaciones, 120 son candidatas a `BusinessWrites` según los accesos de las specs. Se distribuyen en 29 W, 82 H y 9 L. El leído compartido ya tiene motivo en el inventario. Clasificar las 119 restantes por separado. El techo de 105 excepciones históricas se calcula de forma independiente. Las cinco A son personales.

Solo las escrituras con Business entran en `BusinessWrites`. El conteo por borde incluye otros accesos y nunca se suma al techo histórico. Para registrar una ruta H o L incluida en Business se exige nombre exacto, motivo, prueba de ausencia en herramientas, prueba de denegación y categoría acotada revisada por arquitectura en N0. Las comprobaciones se ejecutan por etapa, aunque el servidor completo se verifique en N9.

Las cinco A permanecen en el núcleo de Notifications, incluso al retirar Automations. Las tres operaciones de recordatorios, la preferencia de N1 y el [seguimiento por canal de N8](etapas/n08-secuencias/spec.md#seguimiento-por-canal) requieren la sesión personal. Mantener la separación de las filas H empresariales y de los writers W. [Cruces y pruebas](revision-transversal.md).

## Formas y respuestas

- **Operaciones.** GET de detalle y edición trabajan sobre el mismo ID opaco. Las revisiones activas se pausan o retiran. DELETE de definición solo admite borrador sin uso. Los nombres de propiedades HTTP se escriben en camelCase.
- **Identidad y versión.** Usar el tipo de ID del contrato dueño, opaco en el cliente. Entidades editables `IVersioned` con `uint` y `xmin`. Enviar `version` en edición, transición y borrado. `revision` identifica contenido inmutable y `occurrenceRef` identifica un hecho. Ninguno sustituye la versión de edición.
- **Lectura.** GET 200. Listas configurables por páginas con `PagedRequest` y `filter-counts` sobre los mismos filtros. Historias crecientes por cursor ligado a ámbito, orden, filtro y desempate por ID. Nunca devolver totales de registros descartados por autorización.
- **Escritura.** Alta 201 con `Location` al recurso autorizado. POST o PUT de guardado con `version` devuelve 200 con `VersionResponse`, o DTO declarado con `ResponseVersion` que expone la nueva versión `uint` del mismo UPDATE. Un borrado responde 204. Un comando asíncrono independiente sin edición por versión devuelve 202 y referencia consultable. La simulación pura devuelve 200. Un ensayo persistido N4 es una operación distinta. Conservar leído histórico. Declarar `Idempotent` para POST de alta y envío autenticados y usar una sola `Idempotency-Key` desde la apertura del formulario. Las entradas técnicas usan su identidad de evento o comprobante propio.
- **Validación.** `*HttpRequest` y `*HttpInput` no validan. Proteger `ToString()` de campos sensibles. FluentValidation en Application, invariantes en Domain, `Result` y `<Entidad>Errors`. `ProblemDetails` con `code` y `traceId`. 400 formato, 401 sesión ausente, 403 operación denegada sobre alcance propio, 404 ajeno, oculto o módulo apagado, 409 conflicto de estado o `General.ConcurrencyConflict`, 413 tamaño, 422 combinación inválida, 429 cuota y 503 mantenimiento después de autorizar. Para baja anónima, el estado de la prueba no se distingue en la respuesta.
- **Fechas y formatos.** Instantes UTC con Z y sufijo Utc, fecha civil ISO, hora local y referencia IANA para calendario. `TimeProvider`, `Money` con moneda ISO y decimal, porcentajes como fracción. Resources es/en, claves y parámetros tipados en lugar de HTML. `DisplayFormatter` con cultura y zona. Los parámetros de una novedad no transportan datos revocables del recurso.

### Identidad y respuestas de la fase 4

- Una referencia opaca resuelve una identidad dentro del acceso elegido. Nunca selecciona organización, eleva permisos ni sustituye la lectura del recurso. Las claves de historial, cursores y respuestas guardadas se invalidan al cambiar de acceso o período.
- En una política, verificar ámbito, finalidad, canal, riesgo, revisión y transición. El sello se calcula en el servidor a partir de referencias resueltas, orden estable y revisiones efectivas. Un cambio de política o público obliga a revisar. Los mandatos solo admiten consulta o consulta con disparo. El actor efectivo procede de la autenticación.
- Para un 201 seguir Location con el titular y un acceso ajeno. El alta general de N8 apunta al detalle de regla de N2. El mandato de N9 y las instalaciones de N11 tienen detalle singular. Un 202 autenticado identifica un estado consultable. En N5 se consulta la preparación por boletín y revisión y la prueba de destino por desafío. Un webhook devuelve acuse técnico sin habilitar una consulta pública.
- En N3 y N12 el POST de exportación devuelve 202. El GET de estado comunica preparación, disponibilidad, fallo o expiración. GET del archivo verifica otra vez alcance, origen y vigencia. Un archivo en preparación devuelve 409. Una baja de permiso prevalece sobre cualquier repetición. No exponer claves de almacenamiento.
- El ensayo de entrada de N10 recibe solo una muestra y revisión. No comparte identidad con el hecho real. La recuperación de N12 exige generación, tramo y evidencia del mismo ámbito. Ningún cliente aporta por sí solo la prueba de autorización.

### Ejemplo de revisión y ejecución

Un envío de Delta espera la decisión de Forms. La revisión identifica el conjunto aprobado y el servicio deriva el actor y la organización. El cliente no puede agregar un teléfono, una empresa ni una lista de destinatarios al ejecutar.

```json
{
  "ruleId": "47a3e9e3-a29b-4d5b-9175-fef7d7aad555",
  "revision": 4,
  "originRef": "forms.approval",
  "occurrenceRef": "a53c131b-37d3-40bd-ac22-26cd69ad8107"
}
```

Validar que la ocurrencia exista, pertenezca al origen, siga abierta y esté autorizada para ese mandato. Rechazar campos de ejecución inesperados. Una repetición legítima recupera el mismo resultado autorizado. Si se revocó acceso no se entrega un cuerpo privado cacheado. El recibo consultable solo contiene referencia y estado. En K1 comprobar ese comportamiento en el filtro HTTP y en el replay durable de MCP.

| Objeto anidado | Campos mínimos y regla |
|---|---|
| `selection` | Clase de segmento, revisión y referencias autorizadas. Exclusiones y corte calculados en servidor. |
| `criteria` | Identificador de campo publicado, operador permitido, valor tipado, agrupación acotada. Una negación opera dentro del universo autorizado. |
| `schedule` | Zona, fecha, hora, calendario, recurrencia y fin. Las excepciones se resuelven antes de crear la ocurrencia. |
| `steps` | Clave de paso, espera, condición de salida, referencias de canal y plantilla, transición acotada. Validar grafo completo. |
| `limits` y `budget` | Unidad, período, alcance, tope y moneda cuando corresponda. Mostrar máximo heredado, solicitud y resultado. |
| `choices` | Finalidad, canal y estado por vínculo propio. Un alta requiere evidencia del titular y del destino. |
| `mapping` | Versión de esquema y pares de campo declarado a referencia, fecha o estado. Solo transformaciones tipadas registradas. |
| `reason` | Motivo de catálogo y explicación acotada cuando corresponda. Nunca registrar el cuerpo textual en logs. |

### Separación de borradores y efectos

| Operación | Puede prepararla una integración | Quién confirma el efecto |
|---|---|---|
| Preferencias propias, dispositivo y baja | No | Titular del acceso o del canal autorizado. |
| Crear regla B2B, aviso interno, plantilla, público, observación o campaña | Sí, sobre una revisión borrador con permiso. Ninguna credencial, desafío o destino libre en el cuerpo. | Responsable humano según política. Activar queda separado de editar. |
| Definir mínimos, responsables institucionales o permisos de conexión | Solo propuesta visible en la app cuando la acción esté registrada. | Administrador con el alcance correspondiente. |
| Iniciar una ejecución | Sí, por ID de revisión y hecho comprobable dentro del mandato. | La aprobación ya otorgada rige dentro del límite. Un cambio de destinatarios fuera del mandato vuelve al administrador. |
| Reintentar, conciliar o detener una familia | No | Operador autorizado del ámbito de la entrega, con motivo y control de concurrencia. |

En la interfaz, un botón «Guardar» sobre un borrador no activa la definición. El servidor valida el estado aun si el cliente anterior incluye campos obsoletos. Ante un cambio de revisión en plena ejecución, comprobar la identidad del hecho ya comunicado antes de crear efectos de reemplazo. Una revisión nueva por sí sola no justifica otra entrega.

## Autoridad y persistencia

Las tablas usan tipos abreviados para dejar juntos el modelo y su restricción. `g` es Guid, `t` instante DateTime UTC, `date` DateOnly civil, `time` hora local, `i` entero con rango validado, `b` booleano, `k` valor de catálogo cerrado, `s` texto limitado, `h` huella opaca protegida, `j` documento tipado validado contra una versión y `m` Money con monto decimal y moneda ISO. `?` admite ausencia. `Id` Guid, campos de auditoría según la ficha de cada entidad y `xmin` para todo editable. Nunca usar el número de versión de transporte como versión de edición. Incorporar el identificador de ámbito al comienzo de claves únicas y de índices de búsqueda de datos privados.

| Clase | Ubicación, propiedad y aislamiento |
|---|---|
| C | Privada central de organización, `ITenantOwned`, esquema `tenant`, filtro y RLS. La autoridad de miembros emite la identidad del período. |
| P | Privada central del espacio personal, `TenantKind.Personal`, `ITenantOwned` y defensa de propietario. Probar con el rol de ejecución y dos espacios separados. |
| T | Privada de la organización en su destino operativo vigente, `ITenantOwned`, esquema `tenant`, filtro y RLS. Referencias escalares a la central incluso cuando coincidan físicamente. |
| D | Comprobante de la autoridad receptora H07 en el mismo destino que su outbox. Hereda clasificación y aislamiento del receptor. Para un receptor privado conserva ámbito y RLS. Una autoridad central solo se admite con justificación explícita de H01. La clase D no crea un esquema. |
| G | Central con dueño técnico o de Plataforma en `platform`. Justificar inclusión exacta en el inventario de globales. Ningún acceso general de negocio mediante una tabla global. Una autoridad central de supresión guarda una clave opaca y estado mínimo, no la ficha de contacto. |

Cada tabla declara explícitamente en K1 si es nueva, proyección o extensión de autoridad existente. En los índices de revisiones la identidad de negocio es estable y el ID de fila es distinto por versión. Las FK dentro de un destino validan pertenencia. No mezclar dos clasificadores de aislamiento. En una operación de período, verificar propietario, estado activo y generación antes de leer historia, emitir señal, construir reporte o mostrar vínculo.

### Contrato de ciclo de vida por familia

| Familia | Alta y actualización | Al suspender, cerrar o purgar |
|---|---|---|
| Avisos propios, marcas, dispositivos y preferencias | La sesión resuelve período actual. Mantener `OccurredAtUtc` y vencimiento original. | Suspensión oculta y bloquea. Baja corta el período y revoca dispositivos. Limpiar por vencimiento y participantes de cierre. Guardar no prorroga. |
| Reglas, aprobaciones, audiencias, secuencias y mandatos | Publicación inmutable. La huella incluye cada revisión de referencia y política. | Parar lo recuperable, invalidar mandatos y conservar lo autorizado dentro de retención. Nueva alta del módulo permanece pausada. |
| Consentimiento, supresión y relaciones | Solo por titular, evidencia verificable o retiro. Separar la autoridad del vínculo de la del canal. | Prevalece la retirada. Conservar el mínimo autorizado para impedir reimportación indeseada. Exportar por sujeto sin datos del otro participante. |
| Efectos, cobro, recibos y posiciones | Mantener clave única, reserva y estado recuperable hasta resolver. | No purgar incertidumbres abiertas. Tras cierre, conservar la huella mínima durante la ventana de repetición. Posiciones antiguas no se reutilizan en otro linaje. |
| Adjuntos de importación, exportaciones y ensayos | Solo vínculos a StoredFiles, acceso actual y tiempo configurable. | Retirar vínculos al vencer o revocarse. Limpiar datos temporales del ensayo aun con módulo suspendido. |

En cada migración registrar las filas correspondientes en `TableRetention.txt`, participantes de baja y cierre, proyección de exportación personal y test de purga. La política del panel fija duración, unidad y responsable de revisión. Si falta una regla de retención aplicable, bloquear la activación y pedir configuración, sin inventar una duración ilimitada.


| Dato | Dónde se confirma y cómo se protege |
|---|---|
| Cuenta, preferencias personales, dispositivos propios | Destino personal central según H01. Dueño explícito, sin inferir una organización de la URL. Baja y exportación personal. |
| Período laboral de referencia, historial laboral, regla, destinatarios y episodio | Destino operativo por organización. `ITenantOwned`, esquema `tenant`, filtros EF, RLS e identidad del período de membresía. Otro ingreso genera otro período. |
| Publicación o relación compartida | `IPublishedByBusiness` en `public_site` solo para lo publicado. `IConsumerBusinessShared` en `engagement` para relación autorizada, con política por participante. Proyecciones separadas de cada lado. |
| Políticas y comunicados de Plataforma | Autoridad central. Una fila objetivo por organización y revisión. Acuse operativo local con confirmación idempotente hacia el agregado central. |
| Crédito, efecto y mensaje | La reserva en la autoridad de cuota usa la clave de efecto. El emisor conserva la obligación. La autoridad del mensaje confirma aceptación y outbox juntos. Repetir por la misma clave tras un corte. |
| Archivos de pruebas o reportes | `StoredFiles` en núcleo, solo el vínculo en el módulo. Marcar `SubjectUserIds` cuando corresponda y revalidar la descarga de CSV o XLSX. |

No crear FK física entre destinos ni ampliar la lista de omisiones de filtros. Vincular con referencias escalares, versión de asignación y procesos recuperables. Los datos de persona y los de organización tienen bajas y retenciones independientes. Los datos de contacto de envío, pruebas de control y credenciales quedan en su autoridad protegida. La prueba de baja se guarda como huella de uso restringido. No incluir el secreto en una URL de API que termine en logs.

**Identidad de negocio.** Separar ámbito, tipo y versión del origen, ID del hecho, episodio, revisión, ocurrencia, paso, destinatario y canal. Para una campaña incluir el corte. Para un recordatorio, cada reprogramación cambia la ocurrencia aunque vuelva a la fecha inicial. Para un acuse institucional la clave es el incidente y la organización. Hacer efectiva la unicidad aun con columnas opcionales nulas. Nunca deduplicar por fecha visible, traducción o clave de transporte.

**Atomicidad.** Una operación pública de escritura usa una sola `IUnitOfWork.ExecuteInTransactionAsync` con `CommitPolicy`. Validar afuera, tomar locks, leer, aplicar reglas y escribir adentro. Operaciones separadas para reserva, aceptación y confirmación cuando cambie la autoridad. Programar trabajo y `ILiveNoticeOutbox` en la transacción correspondiente. Después del commit, log y caché por generaciones. Sin llamadas remotas dentro de la UoW. Aplicar la [matriz de resultados](../../features/notificaciones-entrega.md#qué-hacer-según-el-resultado).

**Capas y retiro.** Las rutas de archivos en los planes son propuestas principales relativas a cada proyecto. Reservar `Services/Notifications` para núcleo. Las piezas pagas van en `Modules/Automations` de cada capa y en dominio separado del código obligatorio. Una pantalla mixta se compone con extensiones registradas. Separar controllers, puertos pequeños y registros DI por dueño. Ningún módulo referencia a otro. Cuando falta uno, el núcleo no intenta instanciar sus tipos y retiene solo el mínimo exigido para baja o conciliación.

## Asistente, reportes y MCP

Para WhatsApp interno y MCP personal aplicar la [matriz por canal](creacion-asistida.md#matriz-de-operación-y-canal). La columna MCP de esta tabla describe la credencial técnica. La identidad personal se acredita y restringe por separado.

Por ejemplo, `rules.create@1` declara ID `rules.create` y versión numérica 1 en campos separados. Diferenciar ID por operación, acceso, recurso y contrato de guardado. Aplicar el patrón real de `AssistantActionDeclarationTests` y la [receta](../../guides/agregar-una-accion-al-asistente.md). Un identificador de herramienta o dataset también se versiona con la convención de su registro.

| Clase | Asistente de la app | MCP propio | Cómo se prueba |
|---|---|---|---|
| Propia humana | Propuesta de preferencia o recordatorio con confirmación en la aplicación. No leer historial privado desde una integración. | Sin descubrimiento ni ejecución. | Actor sin persona o con otra membresía rechazado. |
| Lectura organizacional | `CapabilityInvoker` y consultas autorizadas en `READ ONLY`. | Herramienta de lectura con permiso, versión, cuota y módulo efectivos. | Intento de omitir el filtro, exportar o inferir una cohorte privada. |
| Crear o editar | `IAssistantActionSource`, resolución tipada, propuesta y guardado por la ruta normal. | Writer de borrador con binding durable. Modificar o retirar solo el borrador autorizado. | Comparar payload, permisos y efecto con el formulario. Un borrador nunca activa una salida. |
| Ejecutar | N9 solicita regla aprobada, respetando confirmación de la app y mandato. | Disparo acotado al mandato previo sin nuevos parámetros de audiencia o contenido. | Repetición, revocación, versión obsoleta y campo extra. |
| Exclusiva humana | Mostrar el vínculo al trámite. | Ausente incluso por llamada directa. | Aprobar, cambiar mínimos, reintentar entregas, conceder autorización, verificar destino, operar emergencia o ampliar alcance. |

Antes de N4 una regla de N2 se activa únicamente por decisión humana autorizada. El writer de N2 solo guarda un borrador desactivado. N4 revalida antes de migrar reglas existentes. N9 no posterga la cobertura obligatoria de las etapas anteriores.

**Control de cobertura.** El relevamiento de `McpWriteCoverage.tsv` al 16/12/2026 dio 154 excepciones, 49 HTTP específicas (incluida la reprogramación de difusiones de WhatsApp) y **105 históricas computables sobre un máximo de 105**. Recontar en K0. Dar writer a toda escritura habilitada para integración. Para las exclusivas humanas declarar y probar una clasificación HTTP específica por verbo y ruta exactos en `CapabilityCoverageTests` y el inventario, con motivo, exclusión de descubrimiento y denegación directa. Revisar ese cambio de regla con la ficha y la prueba de arquitectura antes de K1. No elevar el techo, añadir comodines ni publicar una aprobación para satisfacer el detector.

Reportes por período y ámbito con proyección mínima, dimensiones admisibles, supresión de grupos identificables y control de consultas complementarias. Una descarga exige permiso vigente al generar y al leer. El catálogo de reportes no se usa como pasarela de consultas externas. Para MCP saliente y bases externas aplicar la [spec de N10](etapas/n10-fuentes-externas/spec.md).
