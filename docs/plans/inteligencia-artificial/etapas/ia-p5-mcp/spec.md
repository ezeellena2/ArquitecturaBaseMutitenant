# P5 · MCP propio, externo y local · Especificación

**Estado:** pendiente · propuesta de diseño. [Plan](plan.md) · [Plan maestro](../../plan-maestro.md).

## Qué leer ✓

[MCP vigente](../../../../features/mcp.md), [ADR 0079](../../../../decisions/0079-conexiones-mcp-salientes-del-asistente.md), [métodos y contratos](../../ia-empresas/spec-parte-mcp.md) y [ejecución](../../ia-empresas/spec-parte-ejecucion.md). Aplicar el contrato común del maestro y la [guía de desarrollo](../../../../guides/nuevo-desarrollo.md).

## Qué se construye

**Cada persona entra con su propio usuario. Decidido por Ezequiel el 28/12/2026.** Hoy un programa como Claude entra con una credencial de la organización. Antes de ofrecérselo a clientes:

1. Solo se conecta quien pertenece a esa organización, con la membresía activa y el módulo prendido.
2. Se identifica con su cuenta de nuestro sistema, en nuestra pantalla de ingreso. El programa no ve su contraseña ni sus códigos. No se compara con su cuenta de Claude, que no conocemos.
3. Rigen sus permisos vigentes en cada pedido. La conexión puede restringirlos y nunca sumar.
4. La organización lo autoriza con un permiso en el rol y, la primera vez, con la aprobación de quien administra integraciones.

Las credenciales siguen para los sistemas que no son una persona. Las [pantallas nuestras adentro de Claude](../ia-pantallas-mcp/spec.md) usan esta conexión cuando exista.

Exponer capacidades propias y conectar otras sin mezclar identidades, canales ni permisos.

El servidor técnico de organización existe. Conectar servidores de terceros es otra dirección. El catálogo entrante proyecta fuentes internas. Registrar sin distinción una fuente remota podría republicarla o retener la transacción del pool de aplicación. H-02 y H-04.

## Pantallas ✓

**Identidad por canal.** IdAutorizar, IdConexion, IdPolitica e IdCorte, en escritorio y celular. Propuesta pendiente de aprobación.

**Contexto.** CtxOrigen. Usar la familia IA-Ctx del [inventario](../../plan-maestro.md#inventario-de-diseño) y sus pares móviles. Propuesta sujeta a revisión visual.

Centro MCP de Organización y de Plataforma. Sistema, cliente, autorización, externos, vía, puente, destino, método, identidad, catálogo, asistentes, simulación y estado. Conservar canvas-mcp.json para KAN-476. [V6C aprobada el 18/12/2026](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2e88e4f2d5dd5e945f29871ba07db8ff78fbb46a/docs/design/estudio/V6C-MCP/README.md) aporta C01–C14 en ambos tamaños y cuatro marcas. Los recorridos v6c-escritorio y v6c-telefono tienen 280 pasos cada uno. La [revisión integral I10](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2e88e4f2d5dd5e945f29871ba07db8ff78fbb46a/docs/design/estudio/revision-integral.md) separa la lista entrante vigente de las conexiones salientes. La decisión visual no aprueba acceso personal, puente local ni publicación de fuentes. Contrastar los circuitos 17–22 y 30 de la [revisión transversal](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2e88e4f2d5dd5e945f29871ba07db8ff78fbb46a/docs/design/estudio/revision-v6.md). Integrar en la administración existente, con guía de URL y comprobación desde el cliente.

Guías de escritorio y teléfono en el [inventario de diseño](../../plan-maestro.md#inventario-de-diseño) · propio, operacion, flujoorg, flujoplat.

## Contrato ✓

**Aceptación T23 · 28/12/2026.** Probar cliente delegado mediante OAuth con PKCE, recurso y alcance fijos, consentimiento y revocación vinculados a cuenta, acceso, organización y empresa. Rechazar cambio de empresa, recurso cruzado y pérdida de permiso entre descubrimiento y entrega. KAN-341 conserva credenciales de integración separadas. Sin prueba real autorizada no afirmar compatibilidad con Claude.

[Identidad por canal](../ia-p1-capacidades/spec-parte-identidad.md). Garantizar tres rutas independientes. Entrada personal con el ingreso del portal y consentimiento revocable. Entrada de servicio con credencial técnica y permisos propios. Salida con credencial del titular externo comprobado o servicio habilitado para esa finalidad. Un cliente externo no hereda la cuenta del operador o creador. El token del portal no se acepta en /mcp. Cuando una consulta represente a la persona y el proveedor no permita limitar por titular, denegar. Listar solo clientes verificados en K0 como conectables. Desconectar localmente aun sin confirmación externa.

**Coordinación de canales.** Resolver “buscá las tareas abiertas” entre sistema propio y MCP externo. Si no hay origen inequívoco, preguntar antes de transmitir. Mostrar el origen elegido. El servicio propio se invoca en proceso. Los clientes de /mcp usan su identidad y catálogo, sin heredar pestaña ni historial web. Las publicaciones de P6 restringen ese catálogo. Aplicar la misma revisión a HTTPS y puente local cuando esté habilitado. Un fallo externo nunca habilita otra identidad ni origen. No copiar al siguiente proveedor la respuesta del anterior.

Entrada. Preservar POST /mcp técnico y compatibilidad de listado, llamada, paginación, errores y cuota. Extender con autorización personal solo tras P0. Resolver en servidor cliente, audiencia, acceso, actor, permisos vigentes y empresa. La delegación nunca supera ni al usuario ni al alcance concedido. Separar el recurso de Plataforma y credenciales individuales de operador.

Salida. Usar C = mcp-connections bajo el prefijo del acceso. Aplicar todas las rutas de la matriz del anexo, con borrador, prueba, descubrimiento, aprobación, asignación, activación, pausa y baja. Separar vínculo personal de la administración. En KAN-476 solo Inicio, lectura por HTTPS público, una tanda remota, sin lecturas internas sensibles en la tanda. La ampliación a otros canales, acceso personal y puente exige enmienda y pruebas por modalidad.

**Rutas de salida.** En `GET/POST C` y `PUT C/{id}` intercambiar nombre, destino, método, alcance y versión. Usar `discover-auth`, `authorize` y `disconnect` para la vinculación, `checks` y `discover-tools` para el inventario, `approvals` y `assignments` para exposición, `enable`, `pause` y `revoke` para el ciclo de vida. Devolver estado, revisión y siguiente paso. Para conexiones personales la baja del usuario impide reutilizar el vínculo técnico de otra persona.

## Datos ✓

Guardar referencias protegidas a credenciales por titular y destino, método, permisos otorgados, revisión, SchemaSha256 por herramienta, canales y estado. Vincular la autorización al emisor, recurso y sesión. Sin credenciales, filas ni argumentos completos en logs. Auditar actor, cliente, herramienta, origen, resultado y traceId.

## Pasos ✓

1. Compartir la URL del MCP propio. Probar con credencial técnica y, por cliente aprobado, con consentimiento personal revocable. Las escrituras autorizables crean propuestas y abren la confirmación real. Un cliente sin esa capacidad recibe el siguiente paso seguro. Ningún token web se acepta por equivalencia.
2. Agregar un servidor por URL. Validar Streamable HTTP, HTTPS, DNS y TLS en destino, descubrimiento, registro, emisor y token. Impedir redes internas, redirección automática y traslado de credenciales entre hosts. Revisar métodos ofrecidos y no degradar el acceso ante errores.
3. Soportar Bearer, clave en encabezado permitido y OAuth Client Credentials en el alcance inicial. Para OAuth personal probar PKCE, retorno, registro y renovación por persona. Evaluar Basic y público solo con habilitación administrativa. Dejar certificados, firmas u otros métodos incompatibles en borrador hasta validar su adaptador. Sin scripts del usuario.
4. Elegir herramientas y asignarlas a asistentes, empresas y canales. Simular sin efectos, probar en el ámbito real habilitado y aprobar. Ante cambio de sello suspender la herramienta afectada. Cada llamada revalida permisos. No sustituir al usuario por la cuenta del administrador.
5. Para un MCP local evaluar primero publicación HTTPS protegida compatible y después puente saliente instalado para stdio. Vincular instalación, propietario, destino fijo, identidad y versión. Requerir binario firmado, actualización, revocación, reconexión acotada y prueba de equipo desconectado. Sin ejecución de comandos arbitrarios desde la nube.

## Acciones del asistente ✓

| Operación y ruta | Acceso, dueño, módulo y permiso | Acción del asistente y confirmación | Lectura interna y reporte | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|
| Listar e invocar en /mcp | Integración de organización con alcance vigente o delegación aprobada | Delegación personal mediante propuesta confirmable. La integración técnica conserva solo sus escrituras expresamente autorizadas según ADR 0068 | Capacidades locales autorizadas | Lista explícita | Entrada · cliente revocado |
| Autorizar cliente personal | Persona habilitada o operador propio | Consentimiento y retiro | Sin reporte de tokens | Audiencia específica | Delegación · retorno repetido |
| Crear y administrar C | mcp.manage o platform.mcp.manage propuesto | Confirmar destino y permisos en pantalla | Metadatos limitados | Nunca republicar terceros | Salida · DNS y sello |
| Vincular identidad y ejecutar | Titular, asistente asignado y permiso vigente | Consentimiento personal o servicio explícito | Evidencia acotada, sin dataset | Solo salida | Método · vínculo ausente |
| Emparejar y revocar puente | Administrador del origen y equipo autorizado | Aprobación local y del ámbito | Solo estado | Sin publicar el puente | Local · suplantación |
| Elegir origen y ejecutar | Cliente o asistente autorizado para esa fuente | Aclarar destino ambiguo | Solo el origen elegido | Listar e invocar por concesión | Resolución · Conector retirado o suplantado |
| Autorizar cliente y retirar permiso | Titular o gestor de la política en su propio ámbito | Mostrar empresa, permisos, vencimiento y consecuencias | Actividad depurada sin credenciales | Delegación sin reenvío de tokens | Delegación por cliente · No sustituir por cuenta técnica |

## Qué verificar al arrancar ✓

Verificar alcance de KAN-341 y KAN-476, autenticación de Integraciones, McpToolEndpoint, McpCapabilityCatalog, ExternalHttpClientExtensions y K0 por cliente. Contrastar 0079 con los cambios propuestos antes de ampliar exposición.

## Decisiones tomadas

Conservar MCP propio, conexiones remotas y locales para ambos ámbitos. Una credencial técnica nunca representa por defecto al empleado. Las alternativas de producto siguen en [Para decidir](plan.md#para-decidir).

## Fuera de esta etapa

Pasarela de red general, ejecución de escrituras de terceros sin contrato de confirmación y recuperación, publicación automática de servicios externos o acceso de Plataforma a organizaciones.

## Cómo se cierra ✓

En Inicio invitar por acción interna y en otro turno consultar un servidor externo simulado. Conectar y revocar clientes, comprobar que el catálogo propio nunca enumera la herramienta de terceros. Verificar cada cliente real solo con autorización. Aplicar los controles de regresión del maestro y trasladar a documentación vigente únicamente lo comprobado.

## Requisitos previos

Usa P1 para selección. KAN-476 es independiente de SQL y de completar 318. Solo delegación espera K0-OAuth-MCP. Entrega a P6 la proyección de publicaciones autorizadas.
