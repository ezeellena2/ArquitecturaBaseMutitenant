# Contrato común de notificaciones · N1–N12

**Estado:** insumo · se retira cuando el contrato generado, las fichas y los tests de cada etapa del [programa](2026-12-15-notificaciones.md) cubran estas obligaciones.

## Rutas de las specs

Las letras abrevian rutas propuestas. Cada controller declara un acceso y las restricciones de su familia. El permiso indicado en la spec se combina con el del origen y el alcance efectivo. Las lecturas personales y los datos de sesión requieren identidad humana.

| Prefijo | Base | Autorización y frontera |
|---|---|---|
| H | `/api/notifications` | Nuevas rutas comunes de Consumer y Business para estado propio. La lista y el POST histórico conservan Platform y el 204 aun si el aviso ya desapareció. Una entrada nueva ajena devuelve 404. |
| U | `/api/me/notifications` y `/api/organization/me/notifications` | Dos operaciones distintas. Consumer sobre lo propio. Business con membresía vigente y `notifications.self` de uso propio, excluido de integraciones. Las rutas de resumen y diagnóstico de correo del módulo existen solo en Business habilitado. |
| B | `/api/organization/communications` | Business en núcleo. Responsables y acuses según permiso. Permitir recibir avisos de servicio sin contratar automatizaciones. |
| R | `/api/organization/notifications` | Business con `[FeatureGate("notifications")]` y `[HasPermission]`. El catálogo se resuelve con `IFeatureDefinitionContributor` y los topes con `ModuleLimitResolver`. |
| E | `/api/organization/companies/{companyId}/notifications` | Business con módulo y `[HasCompanyPermission]`. Empresa comprobada antes de leer datos. Variante empresarial solo desde N8 y con delegación aprobada. |
| P | `/api/platform/notifications` | Platform con `[HasPlatformPermission]` individual. Para gestión global de un módulo instalado aplicar `[InstalledModuleRoute]` con la categoría prevista. |
| C | `/api/me/communications` | Consumer sobre su propio lado de una relación. Mantener gestión de bajas del núcleo. El contacto sin cuenta usa exclusivamente la prueba acotada de N6. |

`H/diagnosis` de N3 usa un controller separado, Business con módulo, sesión humana y permiso de uso propio. Un prefijo compartido no habilita otros accesos. `U/devices` se registra por acceso, POST sobre la colección y DELETE con ID. Los servicios de Plataforma operan datos centrales. Para acceder a una organización deben autorizar primero, registrar `SecurityEvent` y usar `ITenantScope.Enter` fuera de transacción en los únicos puntos admitidos. El reparto masivo se resuelve en el contexto de trabajo autorizado de cada organización. Un operador no asume una sesión Business.

## Formas y respuestas

- **CRUD** representa GET paginado, GET por ID, POST de creación, PUT de edición y DELETE de borrador. Las revisiones activadas se pausan o se retiran con trazabilidad. Una ruta abreviada tras una colección conserva su base. Los nombres de las propiedades se escriben en camelCase.
- **Identidad y versión.** Usar el tipo de ID del contrato dueño, opaco en el cliente. Entidades editables `IVersioned` con `uint` y `xmin`. Enviar `version` en edición, transición y borrado. `revision` identifica contenido inmutable y `occurrenceRef` identifica un hecho. Ninguno sustituye la versión de edición.
- **Lectura.** GET 200. Listas configurables por páginas con `PagedRequest` y `filter-counts` sobre los mismos filtros. Historias crecientes por cursor ligado a ámbito, orden, filtro y desempate por ID. Nunca devolver totales de registros descartados por autorización.
- **Escritura.** Crear devuelve 201 con `Location`. PUT con versión devuelve 200 y `VersionResponse`. Recargar detalle y valores efectivos después. PUT sin versión y DELETE devuelven 204. Aceptar trabajo devuelve 202 con referencia consultable. Simulación y estimación devuelven 200 sin efectos. POST creador o de envío con `[Idempotent]` y `Idempotency-Key` al abrir la operación. La actualización de leído histórica conserva su contrato.
- **Validación.** `*HttpRequest` y `*HttpInput` no validan. Proteger `ToString()` de campos sensibles. FluentValidation en Application, invariantes en Domain, `Result` y `<Entidad>Errors`. `ProblemDetails` con `code` y `traceId`. 400 formato, 401 sesión ausente, 403 operación denegada sobre alcance propio, 404 ajeno, oculto o módulo apagado, 409 conflicto de estado o `General.ConcurrencyConflict`, 413 tamaño, 422 combinación inválida, 429 cuota y 503 mantenimiento después de autorizar. Para baja anónima, el estado de la prueba no se distingue en la respuesta.
- **Fechas y formatos.** Instantes UTC con Z y sufijo Utc, fecha civil ISO, hora local y referencia IANA para calendario. `TimeProvider`, `Money` con moneda ISO y decimal, porcentajes como fracción. Resources es/en, claves y parámetros tipados en lugar de HTML. `DisplayFormatter` con cultura y zona. Los parámetros de una novedad no transportan datos revocables del recurso.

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
| `choices` | Finalidad, canal y estado por vínculo propio. Una alta requiere evidencia del titular y del destino. |
| `mapping` | Versión de esquema y pares de campo declarado a referencia, fecha o estado. Solo transformaciones tipadas registradas. |
| `reason` | Motivo de catálogo y explicación acotada cuando corresponda. Nunca registrar el cuerpo textual en logs. |

### Separación de borradores y efectos

| Operación | Puede prepararla una integración | Quién confirma el efecto |
|---|---|---|
| Preferencias propias, dispositivo y baja | No | Titular del acceso o del canal autorizado. |
| Crear regla, plantilla, público, calendario, conexión lógica o campaña | Sí, sobre una revisión borrador con permiso. Ninguna credencial, desafío o destino libre en el cuerpo. | Responsable humano según política. Activar queda separado de editar. |
| Definir mínimos, responsables institucionales o permisos de conexión | Solo propuesta visible en la app cuando la acción esté registrada. | Administrador con el alcance correspondiente. |
| Iniciar una ejecución | Sí, por ID de revisión y hecho comprobable dentro del mandato. | La aprobación ya otorgada rige dentro del límite. Un cambio de destinatarios fuera del mandato vuelve al administrador. |
| Reintentar, conciliar o detener una familia | No | Operador autorizado del ámbito de la entrega, con motivo y control de concurrencia. |

En la interfaz, un botón «Guardar» sobre un borrador no activa la definición. El servidor valida el estado aun si el cliente anterior incluye campos obsoletos. Ante un cambio de revisión en plena ejecución, comprobar la identidad del hecho ya comunicado antes de crear efectos de reemplazo. Una revisión nueva por sí sola no justifica otra entrega.

## Autoridad y persistencia

| Dato | Dónde se confirma y cómo se protege |
|---|---|
| Cuenta, preferencias personales, dispositivos propios | Destino personal central según H01. Dueño explícito, sin inferir una organización de la URL. Baja y exportación personal. |
| Miembro, historial laboral, regla, destinatarios y episodio | Destino operativo por organización. `ITenantOwned`, esquema `tenant`, filtros EF, RLS e identidad del período de membresía. Otro ingreso genera otro período. |
| Publicación o relación compartida | `IPublishedByBusiness` en `public_site` solo para lo publicado. `IConsumerBusinessShared` en `engagement` para relación autorizada, con política por participante. Proyecciones separadas de cada lado. |
| Políticas y comunicados de Plataforma | Autoridad central. Una fila objetivo por organización y revisión. Acuse operativo local con confirmación idempotente hacia el agregado central. |
| Crédito, efecto y mensaje | La reserva en la autoridad de cuota usa la clave de efecto. El emisor conserva la obligación. La autoridad del mensaje confirma aceptación y outbox juntos. Repetir por la misma clave tras un corte. |
| Archivos de pruebas o reportes | `StoredFiles` en núcleo, solo el vínculo en el módulo. Marcar `SubjectUserIds` cuando corresponda y revalidar la descarga de CSV o XLSX. |

No crear FK física entre destinos ni ampliar la lista de omisiones de filtros. Vincular con referencias escalares, versión de asignación y procesos recuperables. Los datos de persona y los de organización tienen bajas y retenciones independientes. Los datos de contacto de envío, pruebas de control y credenciales quedan en su autoridad protegida. La prueba de baja se guarda como huella de uso restringido. No incluir el secreto en una URL de API que termine en logs.

**Identidad de negocio.** Separar ámbito, tipo y versión del origen, ID del hecho, episodio, revisión, ocurrencia, paso, destinatario y canal. Para una campaña incluir el corte. Para un recordatorio, cada reprogramación cambia la ocurrencia aunque vuelva a la fecha inicial. Para un acuse institucional la clave es el incidente y la organización. Hacer efectiva la unicidad aun con columnas opcionales nulas. Nunca deduplicar por fecha visible, traducción o clave de transporte.

**Atomicidad.** Una operación pública de escritura usa una sola `IUnitOfWork.ExecuteInTransactionAsync` con `CommitPolicy`. Validar afuera, tomar locks, leer, aplicar reglas y escribir adentro. Operaciones separadas para reserva, aceptación y confirmación cuando cambie la autoridad. Programar trabajo y `ILiveNoticeOutbox` en la transacción correspondiente. Después del commit, log y caché por generaciones. Sin llamadas remotas dentro de la UoW. Aplicar la [matriz de resultados](../features/notificaciones-entrega.md#qué-hacer-según-el-resultado).

**Capas y retiro.** Las rutas de archivos en los planes son propuestas principales relativas a cada proyecto. Reservar `Services/Notifications` para núcleo. Las piezas pagas van en `Modules/Notifications` de cada capa y en dominio separado del código obligatorio. Una pantalla mixta se compone con extensiones registradas. Separar controllers, puertos pequeños y registros DI por dueño. Ningún módulo referencia a otro. Cuando falta uno, el núcleo no intenta instanciar sus tipos y retiene solo el mínimo exigido para baja o conciliación.

## Asistente, reportes y MCP

La notación `notificationrules.create/edit@1` representa dos acciones con ID `notificationrules.create` y `notificationrules.edit`, cada una con versión numérica 1 separada. Diferenciar ID por operación, acceso, recurso y contrato de guardado. Aplicar el patrón real de `AssistantActionDeclarationTests` y la [receta](../guides/agregar-una-accion-al-asistente.md). Un identificador de herramienta o dataset también se versiona con la convención de su registro.

| Clase | Asistente de la app | MCP propio | Cómo se prueba |
|---|---|---|---|
| Propia humana | Propuesta de preferencia o recordatorio con confirmación en la aplicación. No leer historial privado desde una integración. | Sin descubrimiento ni ejecución. | Actor sin persona o con otra membresía rechazado. |
| Lectura organizacional | `CapabilityInvoker` y consultas autorizadas en `READ ONLY`. | Herramienta de lectura con permiso, versión, cuota y módulo efectivos. | Intento de omitir el filtro, exportar o inferir una cohorte privada. |
| Crear o editar | `IAssistantActionSource`, resolución tipada, propuesta y guardado por la ruta normal. | Writer de borrador con binding durable. Retirar o pausar solo el borrador autorizado. | Comparar payload, permisos y efecto con el formulario. Un borrador nunca activa una salida. |
| Ejecutar | N9 solicita regla aprobada, respetando confirmación de la app y mandato. | Disparo acotado al mandato previo sin nuevos parámetros de audiencia o contenido. | Repetición, revocación, versión obsoleta y campo extra. |
| Exclusiva humana | Mostrar el vínculo al trámite. | Ausente incluso por llamada directa. | Aprobar, cambiar mínimos, reintentar entregas, conceder autorización, verificar destino, operar emergencia o ampliar alcance. |

Antes de N4 una regla de N2 se activa únicamente por decisión humana autorizada. El writer de N2 solo guarda un borrador desactivado. N4 revalida antes de migrar reglas existentes. N9 no posterga la cobertura obligatoria de las etapas anteriores.

**Control de cobertura.** El relevamiento de `McpWriteCoverage.tsv` dio 153 excepciones, 48 HTTP específicas y **105 históricas computables sobre un máximo de 105**. Recontar en K0. Dar writer a toda escritura habilitada para integración. Para las exclusivas humanas declarar y probar una clasificación HTTP específica por verbo y ruta exactos en `CapabilityCoverageTests` y el inventario, con motivo, exclusión de descubrimiento y denegación directa. Revisar ese cambio de regla con la ficha y la prueba de arquitectura antes de K1. No elevar el techo, añadir comodines ni publicar una aprobación para satisfacer el detector.

Reportes por período y ámbito con proyección mínima, dimensiones admisibles, supresión de grupos identificables y control de consultas complementarias. Una descarga exige permiso vigente al generar y al leer. El catálogo de reportes no se usa como pasarela de consultas externas. Para MCP saliente y bases externas aplicar la [spec de N10](formularios/n10-fuentes-externas.md).
