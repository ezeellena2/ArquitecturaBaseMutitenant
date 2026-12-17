# MCP · Sistema, conexiones externas y constructor

**Estado:** pendiente · Parte de la [especificación de IA y MCP](ia-empresas.md). Se revisa con el [plan](../2026-12-17-ia-empresas.md). Diseño propuesto para ambos accesos. Sin habilitación de servicios, proveedores o credenciales. Ver [ejecución, mensajería, selección y claves](ia-empresas-parte-ejecucion.md).

## Pantallas por acceso

| Persona | Pantallas | Prueba de uso propuesta |
|---|---|---|
| Lucía o Martín · permisos propios | Prefijo Org o Plat seguido de ConectoresMCP, EnlaceBDMCP, PermisosBDMCP, PublicacionesMCP y PersonalizarMCP | Conectar, habilitar lectura directa o publicar por perfil, ensayar y suspender |
| Lucía o Martín en sesiones separadas | Prefijo Org o Plat seguido de CentroMCP, SistemaMCP, AutorizarMCP, ExternosMCP, DestinoMCP, MetodoMCP, IdentidadMCP, CatalogoMCP, AsistentesMCP, SimularMCP y EstadoMCP | Entrar por el centro, revisar permisos, autorizar y revocar. Agregar servidor, probar el método y asignar las lecturas a un asistente elegido. Denegar ante acceso vencido o esquema cambiado. |
| Martín, operador · fuentes propias | Prefijo Plat en las once vistas del constructor de la fila siguiente | Crear, probar, publicar y suspender desde Plataforma. Ninguna base de organización disponible. |
| Lucía, administradora de empresa | ServidoresMCP, CrearMCP, OrigenMCP, CamposMCP, HerramientasMCP, EditarMCP, CanalesMCP, PruebaMCP, PublicarMCP, ConectarMCP, GestionMCP | Crear con una vista diferente, omitir la personalización y repetir con un parámetro propio. Verificar denegación y campos de salida. Publicar, elegir canal, crear revisión y suspender sin afectar otro MCP. |
| Lucía, dueña | Conexion, Tunel, Prueba, Origen, Campos, Alcance, Reglas, DatosIA, Revision, Aprobada, Estructura, Conocimiento, Definicion | En ambos túneles confirmar identidad, probar lectura, buscar una vista. Recorrer las solapas, volver con el teclado, revisar los campos que podrían enviarse al proveedor, corregir el filtro, verificar el código por empresa, comparar un conflicto, cancelar la salida. Simular cambio de esquema y revisar una propuesta. |
| Bruno, empleado | Pregunta, Dialogo, Productos, Aclarar, Resultado, Detalle, Corregir, Clientes, Proponer, Limite, Cambio | Preguntar por M8 y luego por el depósito Norte en ambos modos sin poder elegirlos. Aclarar poco stock, ordenar y paginar, distinguir parcial, vacío y dato anterior. Comparar el total y zona 3 en ambas empresas. Aclarar una vez, proponer y comprobar que la aprobación rige solo en Norte. Cancelar conserva estado. Cambiar descarta el contexto. |
| Lucía, administradora | Proveedor, Claves, Modelos, Evaluacion, Privacidad, Accesos, Ensayo, Uso, Costos | Elegir una modalidad para toda la organización, comprobar qué se comparte, comparar la misma tarea, revisar pagador y permisos, recuperar intento, probar rotación, volver a Uso, reconciliar períodos y monedas sin sumar dos fuentes. |
| Martín, operador | Plataforma, caso independiente en la guía de administración | Sesión exclusiva de Plataforma. Ver saldo común, alerta y topes. Sin navegación desde Organización, conversaciones ni secretos. Para asistencia puntual rige T22R-Asistencia. |
| Lucía o Martín en su acceso | Org o Plat seguido de ClienteMCP, ViaMCP, PuenteMCP, InferenciaMCP, SeleccionMCP, ConversarMCP y DetalleUsoMCP | Conectar desde un cliente, elegir remoto o local y elegir quién paga la inferencia. Alternar pedidos internos y externos, aclarar el origen y revisar qué se usó. |

## Qué administra cada uno

| Capacidad | Organización | Plataforma en su propio espacio |
|---|---|---|
| Exponer el sistema | Publicar las capacidades permitidas de la organización y sus empresas. Ejemplo de acción con confirmación personal, invitar a un miembro. | Publicar funciones de operación para operadores autorizados. Proponemos empezar por lecturas como consumo propio. |
| Usar otro MCP | El administrador conecta el servicio para la organización o una empresa. Asigna herramientas a asistentes de ese ámbito, incluidos los personalizados. | El operador autorizado conecta un proveedor de Plataforma para sus propios asistentes. Ninguna organización hereda la conexión. |
| Construir | Uno o varios MCP con definiciones aprobadas de la empresa, incluso sobre una conexión compartida con partición demostrada. | MCP con conexiones y datos propios de Plataforma. Excluir bases de clientes y acceso transversal a sus datos. |

**Tres identidades distintas.** El operador accede con permisos individuales de Plataforma. La organización tiene sus usuarios y roles por empresa. La asistencia de Plataforma a una organización sigue siendo una operación separada bajo solicitud, motivo, permiso y `SecurityEvent` antes de `ITenantScope.Enter`. Nunca usar ese camino para habilitar conexiones propias o apropiarse de una cuenta vinculada. Ver [ADR 0042](../../decisions/0042-operadores-de-plataforma.md).

```mermaid
flowchart LR
  C[Cliente autorizado] --> I[MCP del sistema]
  I --> N[Servicios y permisos propios]
  A[Asistente principal o personalizado] --> N
  W[WhatsApp interno verificado] --> A
  A --> R[Conexión saliente aprobada]
  R --> S[MCP remoto por HTTPS]
  R --> P[Conector local vinculado]
  P --> T[MCP del equipo]
  A -->|Acceso directo| L[Lectura autorizada]
  A -->|Según asignación| J[MCP personalizado]
  E[Cliente de un MCP creado] --> J
  J -->|Perfil y versión| L
  L --> D[Conector genérico privado]
  D --> B[(Base autorizada por túnel)]
```

Cada recorrido resuelve un único ámbito y un destinatario antes de revelar el catálogo. El diagrama muestra rutas posibles. Una herramienta externa nunca se vuelve a publicar automáticamente ni se mezcla con capacidades incompatibles en un turno.

## MCP del sistema

[Integraciones](../../features/mcp.md) ya admite `POST /mcp` con credencial de organización, roles propios y validación en [catálogo](../../../src/ArquitecturaBaseMultitenant.Api/Modules/Integrations/Mcp/McpCapabilityCatalog.cs) y [ejecución](../../../src/ArquitecturaBaseMultitenant.Api/Modules/Integrations/Mcp/McpToolEndpoint.cs). Conservar sus clientes y recibos. El [Asistente](../../features/asistente.md) y la web reutilizan los servicios internos sin pasar por la URL pública. Mantener la matriz de [ADR 0074](../../decisions/0074-ia-integral-reportes-y-mcp.md) para lecturas, acciones y reportes. Documentar exclusiones por operación.

**Ampliación propuesta.** Acceso delegado por persona y aplicación con consentimiento acotado y revocable. Separar emisor, audiencia y acceso de Plataforma (`/platform/mcp` propuesto) de organización. La misma URL de organización puede atender distintas cuentas. La identidad autenticada y el ámbito autorizado deciden el acceso. El cliente elige entre lo permitido. Una integración técnica mantiene sus roles y su auditoría propia, sin admitir el rol Dueño. Sin credencial técnica universal de Plataforma. En Codex y Claude probar el acceso desde la URL hasta la revocación. Copiar la dirección no concede permisos.

Al listar y ejecutar, intersectar permiso vivo, módulo, ámbito, autorización del cliente y restricciones del canal. Si se pide invitar, el usuario necesita `users.invite` y permiso para delegar los roles. Para acciones delegadas exigir confirmación humana vinculada a identidad, alcance, acción, destinatario y contenido. Un cambio invalida la confirmación. Si el cliente no puede acreditarla, derivar a la pantalla segura. Para integraciones técnicas existentes conservar contrato e idempotencia. Los secretos y el gobierno de accesos se administran en el portal.

## Conectar un MCP externo

**Límite actual.** [ADR 0079](../../decisions/0079-conexiones-mcp-salientes-del-asistente.md) y [KAN-476](../2026-12-16-traspaso-22.md#kan-476--mcp-saliente) cubren Inicio de organización, lecturas y asistencia de Plataforma a pedido. El alcance propio de Plataforma, las identidades individuales, los asistentes personalizados y el bot interno son ampliaciones propuestas. Requieren ajustar la decisión y el contrato antes de habilitarse. El MCP del sistema puede tener acciones y el externo continuar solo con lecturas.

1. **Destino.** Crear un borrador sin contacto remoto. Elegir titular, alcance y transporte antes de la credencial. Para equipo local seleccionar instalación vinculada y servicio aprobado. Para remoto ingresar HTTPS. Al pedir detección validar la URL y consultar solo metadatos, sin secretos ni ejecución. Distinguir método anunciado, información insuficiente, destino bloqueado e indisponibilidad. Si hay varios emisores, mostrar los verificados y fijar el elegido.
2. **Identidad.** Elegir quién se identifica y después cómo. Preferir una cuenta por persona si los permisos dependen de ella. Para una tarea compartida elegir una identidad técnica restringida y aprobada. Vincular la cuenta del administrador para una prueba jamás autoriza a actuar en nombre de otros usuarios.
3. **Verificar.** Completar el consentimiento en el proveedor o vincular un secreto de solo escritura. Probar autenticación y compatibilidad del transporte. Distinguir acceso vencido, alcance insuficiente y catálogo vacío. La detección inicial nunca prueba una lista de claves o protocolos para ver cuál funciona.
4. **Descubrir y aprobar.** Listar por páginas. Tratar nombres, texto y anotaciones como contenido no confiable. Revisar cada herramienta, entradas, salida, finalidad, permisos y sensibilidad. Verificar que efectivamente sea lectura. Rechazar lo incierto. Guardar revisión y sello `SchemaSha256`. Altas apagadas. Cambios de contrato o destino invalidan la aprobación y la prueba afectadas.
5. **Asignar y probar.** Limitar por asistente, herramienta, canal, actor y empresa. Probar con identidad propia autorizada y denegada sin suplantar a nadie. Mostrar datos a enviar y destino antes de habilitar. La vista previa usa datos sintéticos. Repetir la prueba si cambian identidad, método, credencial, destino, alcance o herramientas. Sin asignación no se ofrece al modelo.
6. **Ejecutar.** Ofrecer al asistente únicamente la intersección de la revisión aprobada, la cuenta remota, la persona, la publicación, el canal y el asistente concretos. Usar identificadores internos por conexión para nombres repetidos. Una cuenta técnica amplia no concede permisos locales. Si el proveedor no garantiza el aislamiento que exige esa empresa o persona, bloquear o exigir una cuenta dedicada.
7. **Mantener.** Pausar, volver a vincular, rotar, retirar un usuario o quitar toda la conexión. Invalidar permisos locales inmediatamente y gestionar la revocación remota si existe. Sin reactivación silenciosa ante cambios. Explicar cuándo resta revocar en el proveedor. En WhatsApp pedir la vinculación en el portal, jamás pedir una clave por chat.

## Métodos de acceso

Guardar por separado titular, ámbito, tipo de identidad, método, registro de aplicación, referencia al secreto, emisor, recurso y permisos concedidos. La ficha del método declara campos, validación, renovación, revocación y prueba. Un proveedor nuevo que utiliza un método conocido solo requiere configuración. Un protocolo diferente necesita un adaptador revisado. El catálogo de métodos se amplía sin cambiar el permiso de una herramienta ni el circuito del asistente.

| Perfil | Qué ve quien configura | Qué verificar antes de ofrecerlo |
|---|---|---|
| OAuth personal · preferido | Emisor, cuenta, permisos y retorno. Cada usuario inicia sesión en el proveedor. | Código de autorización y PKCE S256, estado de un solo uso, retorno exacto, emisor, recurso y audiencia correctos. No usar la cuenta de quien configuró como respaldo. |
| OAuth de aplicación | Registro previo, ID, referencia a secreto o clave de firma y permisos mínimos. | Compatibilidad explícita con [Client Credentials](https://modelcontextprotocol.io/extensions/auth/oauth-client-credentials). Sin usuario implícito. Renovar solicitando un token para ese recurso. |
| Token Bearer preemitido | Credencial oculta, responsable, fecha de rotación si se conoce. | Compatibilidad del proveedor. Sin inferir identidad humana ni renovación automática. |
| Clave de API | Nombre de encabezado permitido por el perfil y valor oculto. | Admitir nombres revisados. Bloquear encabezados de transporte, sesión, cookies y metadatos internos. Nunca poner claves en la URL. |
| HTTP Basic | Usuario técnico y contraseña oculta. | Propuesta de compatibilidad heredada, restringida por política y solo HTTPS. Sin reutilizar contraseñas del portal. |
| Servicio público | Confirmación explícita de acceso sin credencial remota. | Conservar autenticación local, aprobación, cuotas y restricciones de datos. Nunca degradar a público después de una falla. |
| Método especial | Informar incompatibilidad sin pedir secretos. Guardar borrador deshabilitado. | Evaluar certificados de cliente, firmas propietarias o [autorización empresarial](https://modelcontextprotocol.io/extensions/auth/enterprise-managed-authorization) por proveedor. Sin comandos, scripts o plantillas arbitrarias de autenticación. |

**Descubrimiento y registro.** Para [autorización MCP por HTTP](https://modelcontextprotocol.io/specification/latest/basic/authorization), resolver el recurso protegido y los metadatos del servidor de autorización. Validar la relación recurso-emisor antes del navegador. Respetar el registro compatible con la versión negociada, con aplicación preregistrada o documento de metadatos de cliente (CIMD). Registro dinámico (DCR) solo para compatibilidad revisada. El registro identifica nuestra aplicación. Cada persona otorga su consentimiento por separado. Un token fijo, Basic o una clave de API son alternativas específicas de algunos proveedores, no capacidades universales de MCP.

**Límites de red.** Para acceso remoto directo, solo Streamable HTTP por HTTPS público según 0079. La propuesta local exige un adaptador separado y enmienda previa. Aplicar la misma validación al servidor, descubrimiento, emisor, registro, claves y endpoints de token. Verificar TLS, host y resolución en cada conexión. Sin redirecciones HTTP automáticas, destinos privados o internos ni envío de credenciales de un host a otro. Distinguir la navegación autorizada del usuario para OAuth. Vincular el retorno a sesión, iniciador, ámbito, emisor, recurso y revisión. No reenviar tokens entrantes, cookies o secretos al modelo, herramientas, URL, trazas o historial. Seguir las [prácticas de seguridad MCP](https://modelcontextprotocol.io/specification/latest/basic/security_best_practices).

**Credenciales individuales o compartidas.** Para tokens y claves de API permitir que cada persona vincule el suyo cuando el proveedor identifica personas. Una credencial para todo el equipo se declara técnica aunque la haya cargado una persona. Cambiar de titular invalida vínculo y prueba. Un asistente personalizado hereda solo su asignación, nunca la identidad de su creador. Si falta una persona identificada, descartar herramientas personales. Solo una tarea explícitamente autorizada para servicio puede usar la cuenta técnica.

**Durante el turno.** Mantener la tanda única de KAN-476 y excluir lecturas internas sensibles. No aceptar instrucciones del resultado. Revisar antes de enviar argumentos y después de recibir. Privacidad estricta no impide por sí sola que un argumento revele información al tercero. Exigir destino y finalidad aprobados incluso sin credenciales. Limitar duración, bytes, llamadas y concurrencia por titular y destino. Liberar PostgreSQL antes de usar la red. Las lecturas sucesivas de DAB son una excepción SQL a decidir por separado. Sin reintentos automáticos tras un resultado incierto.

## Contratos y pruebas de las tres capacidades

Prefijos de propuesta `/api/organization` y `/api/platform`, separados por acceso y autorización. Usar `mcp-connections` (C) para destinos externos. Aplicar errores, cuotas, auditoría, concurrencia y claves de idempotencia de la [spec](ia-empresas.md). Nombres candidatos hasta K1. Probar los tres catálogos en dos versiones y dos réplicas.

| Operación | Acceso y datos | Responsable y prueba |
|---|---|---|
| Sistema · catálogo y llamada MCP, altas y revocaciones de autorizaciones personales | Credencial vigente de organización o consentimiento individual. Plataforma solo delegación individual. Registrar cliente, actor y acción. | B9/F9. Contrastar catálogo y ejecución al retirar un permiso. Confirmaciones alteradas, reintento, token de otro recurso y revocación. |
| GET, POST C y PUT C/{id} | `mcp.manage` en organización o nuevo `platform.mcp.manage` individual para espacio propio. Nombre, destino, alcance, perfil, revisión. Referencia protegida de secreto solo al escribir. | B10/F10. Denegar cruce por URL, id, búsqueda o ámbito. Verificar que crear no haga llamadas. |
| POST C/{id}/discover-auth, …/authorize, retorno y …/disconnect | Detección administrativa. Consentimiento personal limitado a vincular o quitar la cuenta propia. Para una cuenta de servicio solo administración. | B10/F10. Dos emisores, retorno ajeno, consentimiento cancelado, estado repetido, clave vencida y rechazo del proveedor. |
| POST …/checks, …/discover-tools, PUT …/approvals y …/assignments | Administrar dentro del ámbito. Sellos de herramientas, asistentes, canales, destinatarios y versión. Probar datos requiere también acceso de lectura. | B10/F10. Nueva herramienta apagada, mutación en carrera, escritura encubierta, asignación a asistente ajeno y prueba denegada. |
| POST …/enable, …/pause y …/revoke | Decisión administrativa explícita. Devolver estado y revisión, sin secreto. La baja local no depende de disponibilidad remota. | B10/F10. Revisión obsoleta, resultado tardío, caché caída y conexión compartida por dos asistentes. |
| Ejecución por el Asistente | Acceso al canal y al asistente, concesión de uso, herramienta y revisión actuales. Resolver la identidad en el servidor. Sin acciones, dataset o republicación externa. | B10/F10. Comparar dos personas, operador, bot sin vínculo y tarea sin persona. Impedir cambiar a otro método tras 401 o 403. |
| Instalaciones locales · listar, vincular, comprobar y revocar por API | Mismo administrador de C en su espacio. Verificar identidad de instalación y servicio, caducidad y versión. Sin comandos ni secretos en el catálogo. | B11/F11. Detectar cambio de huella, doble uso del vínculo y baja con turno pendiente. |
| Selección en el turno de Inicio o WhatsApp | Vista filtrada por identidad y asistente. Revalidar al ejecutar. Mostrar origen sin revelar herramientas prohibidas. | B12/F12. Comparar catálogo chico y grande, orígenes homónimos, falta de coincidencia y aclaración. Mantener consumidores actuales. |
| Constructor · borrador, prueba, publicación y suspensión | B7/B8 de la matriz principal. En Plataforma, equivalentes individuales `platform.mcpservers.manage/publish/use` y una fuente exclusiva. | F7/F8. Cambiar entre empresa y Plataforma en otra sesión. Una versión ajena no se ve ni se invoca. |

Persistir conexiones, asignaciones y concesiones privadas de organización bajo RLS. Separar físicamente los registros de Plataforma en su esquema y protegerlos con autoridad propia. No representar Plataforma mediante una organización ficticia ni un identificador nulo. Vincular secreto cifrado a titular, empresa, conexión, cuenta remota, emisor y revisión. Rotación y renovación serializadas entre réplicas por credencial y revisión. No mantener una transacción abierta durante la renovación. Rechazar respuestas de una versión retirada. No compartir caché entre identidades. Paginación y límites por ámbito. Historial técnico con actor, asistente, operación, decisión y fecha, sin texto de conversación ni valores de credenciales.

Probar con dobles de cada método antes de ofrecerlo. Sin pruebas contra proveedores reales en esta fase. No dar por resueltos OAuth, los clientes de terceros, la instalación de DAB o los cambios de ADR por aprobar un lienzo.

## Conectores genéricos y acceso directo

**Entrada preferida para bases.** Elegir tecnología en Conectores, indicar servidor, base, cuenta de lectura y túnel, comprobar identidad y abrir **Quién puede consultar**. SQL Server primero. Mostrar por separado los MCP remotos y locales. La ficha de un motor declara qué sabe descubrir, leer, filtrar y contar. Ofrecer solo operaciones verificadas. Conectar prueba la ruta y la cuenta sin habilitar personas ni mostrar registros.

**Confirmación breve.** Con una vista dedicada de alcance comprobado, mostrar su nombre, campos, empresa y destinatarios antes de habilitar. Proponer el conjunto visible actual y permitir reducirlo. Si hay varias fuentes, datos comunes o una base compartida, exigir la selección y partición que correspondan. Sin autorización demostrable, bloquear. Los objetos nuevos nunca entran automáticamente.

**Dos usos independientes de la misma conexión.** La administración puede habilitar la lectura en Inicio, agregar WhatsApp interno si corresponde o pasar directamente a Crear MCP. Ninguna publicación exige conceder antes el acceso directo. Si el mismo destinatario ya tiene una vía más amplia, advertirlo y mostrarla antes de confirmar. Restringir un MCP no revoca otro acceso. Al retirar la lectura base se invalidan todos los usos que dependen de ella.

| Ejemplo sobre una vista de Norte | Herramientas | Datos disponibles |
|---|---|---|
| Comercial · rol Ventas | Listar y contar | Código y Zona, solo zona 3 |
| Administración · rol Administración | Listar y contar | También Vendedor, zonas permitidas de Norte |
| Persona con solo configuración | Prueba técnica | Sin catálogo de consulta ni registros |

La persona puede variar filtros y preguntas sin guardarlas. La restricción de zona es un ejemplo opcional, adicional a la separación obligatoria por empresa. Los roles agrupan permisos de empresa. Revalidar pertenencia y permiso efectivo en cada operación. Para Plataforma asignar operadores con permisos individuales sobre sus propias fuentes. Una cuenta de integración requiere concesión propia.

**Propuesta para varios roles.** Cada publicación tiene una sola política de datos y puede tener varios destinatarios. Para alcances diferentes crear otra publicación. Si una persona accede a ambas, mostrar ambas identificadas, pedir aclaración ante ambigüedad y ejecutar en una sola. Prohibir mezclar campos o ampliar filas automáticamente. Si una llamada falla, nunca reintentar con otra identidad o permiso más amplio.

## Constructor de servidores MCP

**Una configuración por servidor.** En el acceso de organización, un MCP pertenece a una organización y una empresa. En Plataforma, tiene como titular exclusivo a Plataforma. Puede usar una conexión compartida con partición comprobada. Proponemos empezar con una conexión por MCP y permitir varios MCP sobre ella. Una URL estable con identificador opaco distingue publicaciones alojadas por la plataforma. Reconocer la URL nunca acredita identidad. Cada publicación tiene versión, catálogo y accesos propios. Los borradores son privados. La operación administrativa se realiza en pantalla.

1. **Descubrir.** Desde la conexión verificada explorar tablas, vistas, columnas, tipos y relaciones declaradas visibles. Mostrar ambas puntas de una relación solo con autorización. Un objeto nuevo empieza sin autorización. Los vínculos son informativos. No inferir relaciones de negocio ni habilitar cruces. Reutilizar el alta y el control de partición de las guías de conexión.
2. **Generar.** A partir de la selección aprobada, producir herramientas para describir el catálogo autorizado, listar con filtros tipados y contar donde el origen lo permita. Paginar el descubrimiento. Cada herramienta tiene identificador estable, descripción y esquema de entradas y salidas derivados de la versión. No generar clases, código de negocio, consultas guardadas ni despliegues a medida.

3. **Personalizar, opcional.** Agregar una o varias herramientas por formulario. Nombre único, descripción, objeto autorizado, parámetros tipados, condición, campos devueltos y límites. El recorrido breve ofrece destinatarios, herramientas, campos y filas, y prueba en solapas desplazables. El ejemplo avanzado permite definir una herramienta adicional. El compilador de la lectura valida tipos, nulabilidad, operadores, campos y valores. Una descripción ayuda al modelo y nunca amplía permisos. Rechazar SQL, scripts, URL arbitraria y campos reservados, también para ordenar, filtrar o contar.

4. **Probar y publicar.** Elegir destinatarios y canales, comparar el resultado autorizado con el de acceso denegado y revisar qué sale. La simulación usa datos ficticios. Una prueba real requiere permiso de consulta. Invalidar la prueba al cambiar borrador, acceso, política, esquema o destino. Publicar una versión inmutable y activar de forma atómica. Un conflicto conserva el borrador y la revisión vigente. Un cambio incompatible de origen bloquea las lecturas afectadas. Revertir mediante una nueva revisión probada. Suspender corta descubrimiento, invocaciones, entregas tardías y cursores sin afectar otros MCP. No puede borrar lo ya entregado.

5. **Conectar.** Reutilizar el [servidor de Integraciones](../../features/mcp.md). Conservar `/mcp` y su autenticación actual. Para cada publicación proponer `/mcp/s/{publicId}` o su alias de entrada HTTPS. En `tools/list` y `tools/call` resolver la misma versión autorizada. No heredar el catálogo general, acciones ni reportes. El conector DAB queda privado y separado del MCP presentado al cliente. Para Plataforma, separar la dirección y la audiencia de sus publicaciones. En el portal y el bot usar el mismo catálogo y ejecutor sin llamar por red a la propia API. La llamada remota al origen queda fuera de la transacción.

**Contrato propuesto.** Bajo `/api/organization/mcp-servers` (S) o `/api/platform/mcp-servers` (sin empresa), borrador con `name, description, companyId, connectionId, readingRevisions[], tools[], grants[], channels[], version`. Las herramientas referencian identificadores de objetos, campos y parámetros. Cada concesión identifica destinatario y canal. Cada destino acota su proyección. Resolver la política vigente y la organización en el servidor. Responder con identificadores, estado, revisión, prueba vigente y dirección cuando corresponda. Sin secretos. Aplicar concurrencia, idempotencia, cuotas, respuestas y errores del contrato común. RLS, claves compuestas, versiones y auditoría por actor, canal, MCP y herramienta. Nunca registrar argumentos o resultados.

**Autorización en cada canal.** Validar identidad, permiso vigente en el acceso correspondiente, alcance de la conexión, publicación activa, herramienta, destino y política en cada paso. Combinar por intersección. El identificador enviado por el cliente nunca selecciona una empresa fuera de su acceso. Revalidar al entregar. Aislar cachés y cursores por actor, organización, empresa, servidor, versión, herramienta, política y canal. Las restricciones de salida aplican también a estructura, filtros, conteos y datos derivados.

| Canal | Identidad y entrega propuestas | Comprobación pendiente |
|---|---|---|
| Asistente | Sesión de operador o de negocio con empresa activa y permiso de consulta. Mostrar origen, versión y filtros. | Cambio de empresa o servidor limpia el contexto. |
| WhatsApp | Bot interno con cuenta vinculada, teléfono verificado y ámbito inequívoco. Solo campos aprobados para ese destino. | Desvincular antes de enviar, remitente desconocido y chat externo sin acceso. |
| Codex, ChatGPT y otros clientes | URL HTTPS y autorización individual delegada. Probar OAuth, audiencia, permisos y revocación. Cliente explícitamente permitido. | Probar inicio de sesión, descubrimiento, ejecución, actualización del catálogo y denegación en cada cliente compatible. La credencial técnica actual no representa a una persona. |

En estricta proponemos bloquear WhatsApp y clientes externos para estas lecturas. En conversacional habilitar cada salida expresamente. El modelo del cliente externo puede pedir varias lecturas independientes. La plataforma controla cada llamada y el consumo acumulado por identidad, MCP y organización. No controla el razonamiento ni la retención del cliente. Antes de autorizarlo informar ese límite. El presupuesto de turnos de Inicio y la excepción SQL de KAN-476 se aplican al agente propio.
