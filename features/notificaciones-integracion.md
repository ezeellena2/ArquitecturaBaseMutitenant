---
title: "Orígenes e integraciones"
sidebarTitle: "Sumar avisos a un área"
icon: "plug"
description: "Quién puede afirmar cada hecho y cómo lo declara un área."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/identidad/avisos) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Una aprobación pendiente, una respuesta aprobada y un aviso por demora tienen dueños distintos. El primer paso para sumar comunicaciones a un área es decidir quién puede afirmar cada hecho. Esta página separa las extensiones disponibles hoy del diseño de [N1 a N12](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/notificaciones/README.md). Lo mínimo para sumar un área está en la [especificación](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/notificaciones/spec.md#cómo-suma-lo-suyo-un-área-nueva), que manda si algo no coincide.

Para contrastar el diseño aprobado con cada autoridad, consultá los [siete recorridos entre áreas](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/design/estudio/notificaciones.md#siete-recorridos-entre-áreas) del Estudio. Las propuestas de IA por empresa y las pantallas de Notificaciones tienen aprobaciones independientes.

## Qué reutilizar hoy

| Necesidad | Punto de extensión y límite |
|---|---|
| Resolver una configuración | [Inicio](/features/inicio) reúne `IPendingItemSource` y `IPendingGroupSource`. El área valida quién puede resolverla. |
| Ver tareas actuales | `INotificationSource.ListAsync` devuelve elementos acotados. El origen filtra acceso, permisos, módulo y recurso. [Campana](/features/notificaciones) ordena, deduplica y conserva 50. |
| Refrescar la pantalla | `ILiveNoticeOutbox.Add` dentro de la operación y `ILiveNoticeTopicGuard` al entregar. [ADR 0078](/decisions/0078-avisos-en-vivo-por-sse). |
| Ejecutar reglas sobre respuestas | [Forms](/features/formularios-reglas) sella la revisión, interpreta condiciones y procesa cada acción. |
| Comunicar a un contacto de WhatsApp | [Atención](/features/whatsapp-atencion), [plantillas y difusiones](/features/whatsapp-plantillas-y-difusiones) y [entrega](/features/whatsapp-entrega) controlan conversación, número, aceptación y estado. |
| Exponer una lectura o acción | [Asistente](/features/asistente-acciones), [Reportes](/features/reportes) e [Integraciones](/features/mcp) comparten capacidades de Application. |

Un área que solo necesita esa conducta puede integrarse sin esperar las automatizaciones. La firma actual de `INotificationSource` no ofrece cursor ni historial. Una señal de Redis no sustituye un evento durable.

## Ficha para un origen nuevo (N1, N2 y N8)

Copiá esta tabla en la spec del área. El ejemplo **Soporte** ilustra una incorporación futura y usa nombres propuestos. Para cada fila tiene que existir un responsable y un caso que demuestre la restricción.

| Decisión | Ejemplo de ticket de soporte |
|---|---|
| Autoridad | Soporte registra una respuesta publicada en su transacción. Una nota interna no produce el hecho. |
| Identidad | `support.reply.published@1`, ID estable de respuesta, ticket y revisión. La traducción del título nunca integra la clave. |
| Episodio y salida | Una reapertura genera otro episodio. Una respuesta retirada invalida el acceso al detalle y los pasos todavía cancelables. |
| Ámbito | Organización del caso y, cuando el área lo declare, empresa. La copia compartida con Persona tiene otra proyección. |
| Destinatarios | Solicitante y participantes vigentes según la política de Soporte. Estar en un rol técnico no da acceso a todos los tickets. |
| Campos | Estado, tipo y referencia opaca. Texto y adjuntos se leen al abrir el recurso bajo sus permisos. |
| Plantillas | Claves en español e inglés, parámetros con tipos y límites. En correo, «Hay una respuesta nueva» y destino registrado. |
| Acciones | Abrir caso y confirmar recepción. Responder exige la autorización y versión de la ruta de Soporte. |
| Condiciones | Estado en espera y demora, calculados por Soporte. La regla transversal solo consume la decisión autorizada. |
| Datos y salida | Obligación en el destino del caso. Clave por efecto. La tarea de correo apunta a la misma entrega aunque se repita el transporte. |
| Consultas | Lectura de estado y reporte agregado limitados desde la consulta base. MCP recibe solo los campos declarados para integraciones. |
| Retiro | Al apagar Soporte, ocultar el origen y detener sus pasos. Conservar las obligaciones inciertas bajo el responsable de conciliación. |

Para validar la integración, publicar una respuesta dos veces con la misma identidad, revocar al solicitante entre programación y envío, cambiar de organización en el navegador y retirar el módulo. Se esperan una sola obligación, ningún contenido después de perder acceso y ausencia de dependencias del núcleo hacia Soporte.

## Cómo se amplía sin modificar el evaluador (diseño N0–N12)

1. **El área registra un descriptor versionado** por DI explícita. Declara hechos, alcance permitido, campos proyectables, tipos, operadores, finalidades, destinos de navegación, claves de texto y pruebas de visibilidad por lote. Las claves duplicadas o desconocidas impiden habilitar esa definición.
2. **La operación confirma el hecho local.** El dato durable lleva la identidad de negocio y la referencia necesarias. En una cola de turnos viaja solo el turno. Los identificadores de acceso, empresa y organización se validan contra el contexto autorizado.
3. **El núcleo crea la novedad básica** cuando corresponde. La participación opcional del motor comercial es independiente. Con el módulo retirado, la campana, los recordatorios y las reglas propias del origen siguen funcionando.
4. **El motor interpreta un conjunto cerrado de pasos** sobre una revisión inmutable. Pide al origen vigencia, candidatos y contenido autorizado. Agrupa lectores por origen y lote. No consulta un servicio por cada fila.
5. **El canal declara sus capacidades.** Dirección admitida, verificación, consentimiento, idiomas, formato, costo, vencimiento, recibos, cancelación y conciliación. Un canal sin confirmación de lectura nunca ofrece una condición «leído». Cada adaptador traduce el resultado del proveedor al contrato común.
6. **El front registra la presentación** en el módulo dueño. Las tarjetas, permisos, origen y enlaces deben sobrevivir a una versión anterior que desconozca el tipo. Una definición sin adaptador compatible queda indisponible, sin contenido genérico sensible.
7. **El cierre incorpora** contrato, permisos, textos, tests, guía de retiro, ficha del área y ejemplo verificable en el manual. El índice de reportes y las herramientas MCP reflejan la disponibilidad real.

La configuración permite combinar capacidades instaladas. Sumar un proveedor, una clase nueva de dato o una autoridad de negocio requiere un adaptador revisado. El editor nunca permite cargar código, SQL, rutas arbitrarias ni expresiones de evaluación libre.

## Fronteras de Clean Architecture

| Capa | Responsabilidad prevista | Qué se comprueba |
|---|---|---|
| Domain | Transiciones de regla, consentimiento, período, entrega y revisión. Entidades de módulos en su carpeta. | Repetir, cancelar y cambiar de revisión conserva las invariantes sin depender de EF, HTTP ni reloj global. |
| Application | Servicios por caso de uso y contratos mínimos de lectura, escritura, autorización, calendario y canal. | El evaluador puro y la simulación comparten decisiones. La simulación no recibe puertos de envío ni repositorios de escritura. |
| Infrastructure | EF, RLS, lectores por lote, transporte, proveedores y reconciliación. | La misma batería de contrato para cada canal comprueba rechazo, aceptación, demora, incertidumbre y revocación. |
| Api | Controller fino, contratos, autenticación, permisos, cuotas, idempotencia y composición. | La misma política se aplica en HTTP, Asistente y MCP. Ningún controller interpreta reglas. |
| Front | Registro por módulo, editor tipado, consulta y visualización. | La ausencia del módulo elimina sus opciones sin romper áreas independientes. |

Aplicar [capas y flujo](/rules/capas-y-flujo), [módulos](/rules/modulos) y [duplicación](/rules/duplicacion). Una implementación por responsabilidad, interfaces separadas para capacidades opcionales y pruebas comunes que permitan sustituir adaptadores. Evitar un servicio central que conozca todos los tipos concretos. Una proyección de campaña no se reutiliza como autorización para consultar un recurso.

### Clean Code y SOLID aplicados a una extensión

| Principio | Revisión concreta de un cambio |
|---|---|
| Una responsabilidad | La regla decide cuándo avisar, el origen decide quién puede saberlo y el adaptador informa qué ocurrió al entregar. Formatear un correo no modifica el episodio. |
| Abierto a extensiones | Agregar un origen de prueba mediante registro y contrato. El evaluador y los demás orígenes conservan sus pruebas sin cambios. |
| Sustitución | Los adaptadores pasan los mismos casos de aceptación, rechazo, incertidumbre, vencimiento y duplicación. Una capacidad ausente se declara antes de ofrecer el paso. |
| Interfaces pequeñas | Un origen que solo aporta una novedad no implementa envío, consulta externa ni acuse. Separar resolución de destinatarios, transporte y consulta de recibos. |
| Dependencias hacia adentro | Domain no conoce EF. Application define los puertos y el servicio público. Infrastructure adapta cada proveedor. Api compone e inyecta implementaciones explícitas. |

Usar los objetos de valor y validadores compartidos del proyecto. Un servicio de campaña no invoca helpers estáticos de un servicio de WhatsApp. Las reglas de decisión se prueban con un reloj controlado, sin llamadas remotas. Una prueba contractual por adaptador demuestra que dos implementaciones pueden intercambiarse sin cambiar el significado del resultado.

## Forms, catálogos y mensajería (N1–N8)

- **Formularios.** La aprobación abierta se identifica por tarea. La decisión, corrección y anulación invalidan la programación afectada. Forms conserva `FormRuleSet`, `ExecuteFormAction`, PDF, cálculos y reintentos. La exclusión de autor incluye las condiciones selladas de carga, corrección y derivación. Una escalada a Supervisión permite seguimiento únicamente dentro del acceso que ya tiene.
- **Catálogos.** [Catálogos de Forms](/features/formularios-catalogos) decide cuándo una opción se publicó, cambió, venció o se retiró. El editor utiliza identificadores y versiones estables. La etiqueta traducida es presentación. Un catálogo de contactos no acredita consentimiento. Para una importación masiva se agrupan cambios por lote y se compara la versión efectiva antes de avisar.
- **Conversaciones.** Mensaje entrante, derivación, toma, espera y cierre son episodios del módulo de atención. Una referencia a conversación puede abrir el chat autorizado. La historia privada del chat no viaja al motor. El envío de WhatsApp permanece en su módulo incluso cuando la programación nace en el centro.
- **Canales internos.** La campana, un anuncio dentro de la aplicación, una tarea que requiere acuse y una respuesta conversacional tienen acciones diferentes. Un acuse no resuelve la tarea y una apertura de correo no acredita un acuse.

## Asistente y consultas externas (N0–N12)

| Entrada | Qué puede hacer | Restricción verificable |
|---|---|---|
| Asistente de la app | Consultar lo propio, explicar un resultado, preparar una regla, comparar cambios y ejecutar una política aprobada dentro de sus límites | `IAssistantActionSource` y contrato de guardado de la app. Las acciones de escritura mantienen la confirmación humana de la [ADR 0068](/decisions/0068-acciones-del-asistente). El disparo autónomo proviene del hecho que ya autorizó la regla. |
| Asistente por WhatsApp | Mostrar un resumen autorizado, orientar y ofrecer «Revisar en la app» | Cuenta vinculada, contexto vigente, sin aprobar campañas desde el texto del chat. |
| Nuestro servidor MCP | Exponer lecturas organizacionales, simulación segura, reportes y escritores de borradores o disparos aprobados | Credencial Business vigente, roles efectivos, empresa, módulo, cuota y auditoría. Sin suplantar un usuario, aprobar ni administrar preferencias humanas. |
| Servidor MCP externo | Aportar una observación mediante una herramienta de lectura aprobada | [ADR 0079](/decisions/0079-conexiones-mcp-salientes-del-asistente) y KAN-476 pendientes. El uso autónomo programado necesita su propio mandato de lectura y ampliación explícita del alcance del conector. |
| Base externa | Aportar filas de una consulta declarada, revisada y parametrizada | [KAN-477 y su K0](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/integraciones/bases-externas-por-tunel/plan.md) pendientes. Solo lectura por túnel, sin SQL generado por IA. |
| Sistema de un cliente | Informar un hecho propio o recibir una salida mediante un conector habilitado | Identidad, finalidad y contrato versionados. Una referencia externa se relaciona con un registro autorizado local antes de resolver el destinatario. |

### Ejemplo de consulta desde un sistema externo

Una integración de Delta pregunta cuántos avisos de renovación vencieron esta semana. El servidor comprueba la credencial, disponibilidad de módulos, permiso de reporte y ámbito antes de construir la consulta. Aplica los filtros de visibilidad a las filas y después agrupa. Un filtro omitido nunca ensancha el ámbito. Devuelve período, zona, cantidad y cobertura sin revelar personas. Revalida en cada ejecución y descarga. Una credencial de Bosque no puede consultar el mismo resultado.

### Ejemplo de observación externa

Una lectura sellada devuelve contrato externo, revisión, fecha de vencimiento y estado. Se traduce la referencia a un contrato local autorizado. Una transición nueva genera un episodio y una obligación como máximo. La siguiente página confirma su posición con las observaciones aceptadas. Una respuesta parcial, un cambio de esquema o un túnel caído preservan el último punto confirmado. La ausencia de filas en una lectura truncada no se interpreta como cancelación.

Los conectores externos se ejecutan fuera de la transacción local y de `CapabilityReadOnlyScope`. Tienen tiempo y concurrencia acotados, credenciales protegidas y diagnóstico sin datos crudos. El modelo no recibe el conjunto de filas ni mezcla herramientas externas con lecturas internas sensibles. Una respuesta remota nunca cambia permisos, plantillas, instrucciones ni públicos.

Ver [comunicaciones](/features/notificaciones-comunicaciones), [entrega y operación](/features/notificaciones-entrega) y la [especificación](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/notificaciones/spec.md).

## Qué aporta cada desarrollo nuevo (N0–N12)

La referencia de una regla describe el hecho y su versión. Para cada nueva familia se declara quién lo emite y qué puede observar el destinatario. La tabla propone pruebas de incorporación. Los módulos ilustrativos no se dan por instalados.

| Área | Hecho y autoridad | Destino autorizado | Cancelación o prueba adversa |
|---|---|---|---|
| Soporte | Respuesta publicada por el sistema de tickets | Participantes actuales del caso | Una nota interna nunca abre un evento para el cliente. |
| Facturación y ARCA | Comprobante aceptado por el área fiscal | Titular o responsable habilitado | Una corrección no expone la identificación fiscal en un aviso. |
| Turnos | Reserva confirmada por la agenda | Paciente o solicitante vinculado | Reprogramar A → B → A anula los dos recordatorios anteriores. |
| Cobranzas | Saldo pendiente registrado en la cuenta corriente | Contacto de cobro autorizado | Un pago registrado mientras espera cancela el aviso. |
| Inventario | Cruce de umbral en el depósito autorizado | Responsable del depósito | Repetir la misma lectura no abre otro episodio. |
| Comercio electrónico | Cambio de estado del pedido | Participante comprador | Orden anulada antes de la salida. |
| Gestión documental | Documento próximo a vencer | Persona habilitada para la carpeta | Retirar acceso suprime el aviso y la descarga. |
| Firma electrónica | Solicitud de firma pendiente | Firmante vigente | Reemplazo de firmante invalida vínculo e intención. |
| Recursos humanos | Tarea laboral asignada | Miembro y período activos | Reingreso no recupera contenido previo. |
| Logística | Cambio de etapa del envío | Parte registrada del pedido | Estado tardío no hace retroceder la entrega. |
| Suscripciones | Fin del período de prueba | Responsable de cuenta habilitado | Renovación posterior cancela el vencimiento pendiente. |
| CRM | Cambio de interés declarado | Contacto con autorización de la finalidad | Retiro entre selección y envío. |
| Encuestas | Invitación abierta | Participante del estudio | Una respuesta ya recibida excluye recordatorios. |
| Monitoreo | Incidente confirmado por el monitor | Guardia designada por tema | La recuperación cierra la secuencia. |
| ERP externo | Transición de documento mapeada a recurso local | Destino resuelto localmente | Un cambio de contrato pausa el mapeo. |
| Sensores | Alerta discreta agregada por el sistema de borde | Equipo de la instalación autorizada | Una muestra cruda de telemetría no entra al programador. |

El criterio de extensión es verificable. Incorporar un origen ficticio, comprobar dos versiones del descriptor y retirarlo sin cambiar el evaluador de secuencias. El módulo puede requerir su propio lector, política, recurso visual, prueba de permisos y adaptador. Cuando introduce una capacidad de canal nueva, primero se acuerdan su significado, su estado desconocido y la compatibilidad con lectores anteriores.

## Qué puede hacer una consulta externa (N9)

| Solicitud | Verificación | Respuesta |
|---|---|---|
| «Mostrame las reglas activas de esta empresa» | Empresa real, autorización del origen, permiso de lectura y módulo. | Página de reglas visibles, versión, próxima evaluación y zona. |
| «¿Por qué se omitieron avisos ayer?» | Permiso y período, consulta base y tamaño de grupo. | Motivos operativos seguros, período y datos faltantes. No se devuelven preferencias de terceros. |
| «Prepará un aviso de reposición» | Campos públicos de la definición seleccionada y acción habilitada. | Revisión borrador que se compara en el editor. |
| «Ejecutá la regla ya aprobada para este caso» | Hecho resoluble, mandato, presupuesto, ámbito, credencial y vigencia. | Recibo de ejecución autorizado, reutilizable al repetir. |
| «Sumá a todos los clientes del otro local» | Cambia el alcance. | No ejecutar. En la app se revisa el nuevo borrador antes de cualquier ampliación. |
| «Aprobá el envío con mi credencial» | La acción exige persona. | Herramienta ausente. La llamada directa se rechaza aunque conserve un nombre antiguo. |

Una consulta puede ofrecer campos y resultados sin exponer la capacidad de modificar el origen. El modelo prepara la intención con información autorizada. El servicio de negocio comprueba las referencias y la identidad vigente. Cada acción declara un solo guardado y conserva el mismo control de permisos que la pantalla. Un editor complejo como el grafo de pasos no se serializa como instrucciones libres ni como listas anidadas para el modelo.

### Ciclo de vida de un mandato

1. Una persona selecciona la revisión vigente, credencial, fuente de hechos, finalidad, alcance de empresa, tope y vencimiento. El servidor restringe el resultado por la política vigente.
2. La autorización fija esos límites y vincula cada solicitud a su actor y hecho. Los destinos y el contenido se calculan en el servicio. La integración no proporciona teléfonos ni cuerpos.
3. Antes de cada operación, incluso de una repetición, se verifican credencial, autorización y módulo. Una respuesta previamente guardada no concede derecho permanente a leerla.
4. Ante revocación, vencimiento o cambio de revisión, retirar descubrimiento y denegar llamadas directas. Invalidar reservas recuperables y mantener recibos ya aceptados.
5. Para ampliar, presentar otra revisión humana. La reasignación de una herramienta externa a otra empresa no cambia el mandato existente.

## Tres entradas externas distintas (N10)

| Entrada | Qué se autoriza | Posición recuperable | Cuándo se bloquea |
|---|---|---|---|
| MCP saliente | Conexión habilitada, herramienta de lectura, versión de esquema y mandato programado propio | Cursor contractual o fotografía acotada verificada | Cambió el esquema, la herramienta pide más datos o venció la aprobación. |
| Base externa | Consulta declarada aprobada por el dueño del conector, alcance, parámetros y túnel | Versión estable e ID, con solapamiento deduplicado | Corte parcial, orden inestable, pérdida de autoridad o datos demasiado antiguos. |
| Emisor entrante | Sistema registrado, contrato firmado, tipos de hecho y ámbito concreto | Identidad de evento y revisión de origen | Prueba de origen inválida, referencia ambigua o cambio de contenido para la misma identidad. |

En una lectura de vencimientos, la primera corrida establece el punto inicial sin disparos históricos. Una página completa confirma posición y hechos en la misma operación. Si se pierde la página siguiente, se reintenta desde el último punto confirmado. La desaparición de una fila requiere señal explícita o fotografía completa verificada antes de cerrar el episodio.

La selección de destinatarios sigue siendo local. Un dato externo no puede ordenar a la IA que apruebe, invocar otro servidor, crear contactos ni alterar una plantilla. Proyectar solo campos permitidos, validar tipos y registrar un motivo seguro de descarte. También debe probarse una lectura guardada hoy que se consulta desde el Asistente otro día.

## Checklist para publicar un origen

- [ ] Registrar propietario, versión, disponibilidad, acción de regreso y política de empresa.
- [ ] Confirmar en la misma operación el cambio y la intención local. Publicar solo referencias que el lector anterior pueda tolerar.
- [ ] Registrar pruebas de duplicado, vuelta de membresía y baja.
- [ ] Declarar consulta, propuesta, writer permitido o excepción humana específica. Probar rechazo al revocar acceso.
- [ ] Verificar retiro del módulo y que otro origen siga operando. Actualizar ficha funcional y ejemplo del manual una vez implementado.

## Pruebas de extensión (N8 a N10)

### Del catálogo al calendario (AV-08A y AV-08B)

Desde **Orígenes**, elegí un catálogo de la organización con una transición publicada. El editor crea un borrador inactivo con esa fuente, su versión y una plantilla permitida. Antes de publicar exige pasos y calendario. Se conserva la identidad de cada recurso junto con su revisión. En una empresa hay que verificar además la asignación correspondiente. Una regla sencilla de Formularios conserva su episodio y sus entregas al pasar al editor de secuencias.

**Para probar.** Elegí dos catálogos con la misma revisión y el mismo número de objeto. Silenciá el primero y comprobá que el segundo sigue visible. En la pantalla 41, la apertura excepcional de Nueva York del 7 de noviembre de 2027 a la 01:30 se ejecuta una vez a las 05:30 UTC. Si se retira el origen, el editor explica la indisponibilidad y la secuencia se detiene.

### Qué permite la credencial de la pantalla 46 (AV-09A y AV-09B)

| Elección humana | Consulta dentro del ámbito | Pedido de ejecución | Ampliar alcance |
|---|---|---|---|
| Solo consulta | Datos y resultados habilitados | Oculto y denegado por llamada directa | Requiere revisión humana |
| Consulta y disparo autorizado | Los mismos límites de lectura | Solo una revisión vigente sobre un hecho real, dentro de plazo y cupo | Requiere revisión humana |
| Revocada o vencida | Sin acceso por ese mandato, incluso a respuestas guardadas | Denegado | Requiere autorización nueva |

**Para probar.** Consultá el mandato desde la administración y verificá que no expone secretos. Dos réplicas disputan la última ejecución disponible. Una sola reserva se consume. Repetir una solicitud admitida no duplica el efecto. Revocá antes de volver a consultar. La integración ya no puede recuperar el resultado privado. Ninguna credencial elige direcciones, texto libre o público para sustituir lo aprobado.

### Una prueba de entrada y una lectura interrumpida (AV-10A y AV-10B)

La pantalla 51 prueba una muestra ficticia contra el contrato del emisor. No envía al receptor productivo ni certifica la identidad real del emisor. Al recibir el hecho auténtico se verifican firma, vigencia y autorización de nuevo. La misma referencia del ensayo sigue disponible para ese primer hecho.

En la 50, una página vacía con final confirmado puede terminar una lectura. Una página perdida deja cobertura parcial. La próxima ejecución continúa desde la última posición confirmada. Ninguna de las dos situaciones autoriza inventar bajas de clientes. Un dato externo que parezca una instrucción se trata únicamente como dato. Una herramienta MCP modificada o una consulta diferente por túnel requiere revisar la versión permitida antes de continuar.

## Carpetas

Los puertos del núcleo se localizan en `Application/Interfaces/Services/` y `Application/Interfaces/Integrations/`. Cada módulo conserva sus implementaciones en `Modules/` de cada capa.

## Lo verifica

`NotificationSourceTests` cubre las fuentes actuales. La cobertura de acciones y del borde de Integraciones se contrasta con `AssistantActionDeclarationTests` y `CapabilityCoverageTests`. Para una extensión nueva se suma el caso del origen apagado y la prueba de retiro indicada en el plan.
