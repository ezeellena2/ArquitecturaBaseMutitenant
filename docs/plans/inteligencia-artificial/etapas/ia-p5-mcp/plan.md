# P5 · MCP propio, externo y local

> Premisas · 🔴 0 · 🟡 0

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · propuesta sin autorización de implementación. [Plan maestro](../../plan-maestro.md).

**Spec:** [P5 · contrato y escenarios](spec.md)

Exponer capacidades propias y conectar otras sin mezclar identidades, canales ni permisos. Alcance original · IA-07 e IA-08 · B9/F9, B10/F10, B11/F11 y A5.

## Forma de trabajo

Tras autorización, contrato primero y luego back y front en paralelo. Seguir las cinco fases de [conducción](../../../../guides/conducir-una-etapa.md) y los dos hitos del maestro. Cada tarea lleva test dirigido y build del repo afectado. Referencias de partida · McpCapabilityCatalog y el área de Integraciones.

## Contrato

**Aceptación T23 · 28/12/2026.** En la prueba de delegación sumar cliente simulado con recurso cambiado, revocación y sesión vencida. Mantener KAN-476 como cliente saliente independiente.

Aplicar el [contrato transversal de identidad por canal](../ia-p1-capacidades/spec-parte-identidad.md) en la tarea «Delegación por cliente».

Aplicar [un motor de preguntas, varios canales](../../plan-maestro.md#un-motor-de-preguntas-varios-canales). Ver la tarea Resolución y el alcance específico de la spec. Se conserva la funcionalidad del área con el panel cerrado o el módulo apagado.

Aplicar el [contrato de la spec](spec.md#contrato-) y el [contrato común](../../plan-maestro.md#contrato-común). En K1 cotejar rutas, cuerpos, errores, cuotas, permisos, versiones y estados del front con OpenAPI. Mantener el comportamiento anterior hasta habilitar la capacidad.

## Primer acceso de un empleado

**Decisión del 28/12, previa a K1.** Después de la presentación y antes de ofrecer la conexión personal a clientes, verificar este recorrido de Empresa con un cliente simulado.

1. El empleado ingresa en nuestra pantalla con su cuenta y sus métodos habituales. Claude no recibe contraseñas ni códigos. No se compara la cuenta de Claude con la del sistema.
2. Comprobar membresía activa en la organización, Integraciones habilitado y permiso de conexión en el rol. El empleado consiente el acceso solicitado. La primera vez, quien administra Integraciones en esa organización (`integrations.manage`) debe aprobarlo. El pedido aparece en «Para resolver» y se avisa por la campana. Abrir el aviso no aprueba el pedido.
3. Sin aprobación, mientras esté pendiente o si se rechaza, no listar ni invocar herramientas en nombre del empleado. Una vez aprobado, en cada pedido revalidar también el módulo, la empresa y los permisos vigentes de la operación antes de descubrir, ejecutar y entregar. La conexión solo puede restringirlos. Nunca sustituir al titular por una clave de organización.
4. Probar pérdida de permiso o membresía y apagado del módulo entre listado, llamada y entrega. No devolver resultados tardíos. La aprobación de Empresa no rige para operadores de Plataforma, que usan su cuenta, recurso y permisos individuales. Las integraciones técnicas conservan su circuito.

La opción de desactivar la aprobación inicial queda pendiente de decisión al revisar el diseño. Esta planificación no habilita la conexión.

## Usarlo desde Claude u otra IA

Partir de la [guía vigente](../../../../manual/organizacion/conectar-un-cliente-mcp.mdx) y de la [matriz por operación](spec.md#acciones-del-asistente-). Hoy una organización puede conectar su integración técnica. Configurar una URL para Claude no da acceso en nombre del usuario.

| Operación | Quién y estado | Qué se comprueba |
|---|---|---|
| Listar, consultar, informar y ejecutar acciones técnicas propias | Sí, credencial de organización con Integraciones, permiso y empresa autorizados. Conservar la salida de cada herramienta. | `IntegrationCapabilityCaller`, `McpCapabilityCatalog` y `McpActionInvoker` ya aplican el alcance de Empresa. Conservar confirmación y recibos donde corresponda. |
| Vincular, revisar o retirar el consentimiento de un cliente | Después, Delegación B9/F9. El titular elige el acceso y el destinatario en el portal. Para empleados aplicar [la aprobación inicial](#primer-acceso-de-un-empleado). | P0 y K0-OAuth-MCP por cliente. Probar que un token web, una clave de organización y un número de teléfono no sustituyen esa autorización. |
| Consultar y proponer cambios en nombre de la persona | Después, Delegación por cliente. Vista de datos permitidos y propuesta sujeta a confirmación. | Sin soporte de confirmación, orientar a la pantalla. No repetir una escritura con resultado desconocido. La [vista de acciones](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/pull/284) sigue en revisión. |
| Operar en Plataforma | Después, recurso separado y operador propio. Las cinco lecturas declaradas para MCP siguen pendientes de identidad en P5. | Empezar por lectura. Para cambios, respetar la decisión pendiente de integración en #284, con permiso individual, factor adicional por operación y confirmación humana. Sin credencial de Empresa. |
| Administrar servidores, vincular secretos y emparejar un puente | No por la puerta publicada. Son decisiones de administración o del titular que requieren una superficie de confianza. | Probar revocación local aun sin acceso al origen. Nunca devolver secretos. |
| Consultar un tercero | Después, Salida B10 con el alcance de [ADR 0079](../../../../decisions/0079-conexiones-mcp-salientes-del-asistente.md). No se publica en el MCP propio. | El administrador aprueba el origen y las herramientas. Inicio usa una tanda de lectura por HTTPS público. Si el destino es ambiguo, preguntar antes de transmitir. |

Retirar Integraciones corta la entrada técnica. Retirar el cliente saliente corta las fuentes remotas. Quitar Asistente elimina sus accesos sin desactivar operaciones propias independientes. Verificar los tres escenarios por separado. La [matriz generada](../../../../../scripts/arneses/README.md) coteja declaraciones. Para demostrar paridad, ejecutar la misma operación permitida y denegada por cada canal aplicable con el mismo recurso y comparar resultado, efectos, errores y auditoría. No crear otra lista de herramientas.

## Tareas

| ID | Responsable | Trabajo y prueba de aceptación | Estado |
|---|---|---|---|
| K0 | Contrato | Verificar alcance de KAN-341 y KAN-476, autenticación de Integraciones, McpToolEndpoint, McpCapabilityCatalog, ExternalHttpClientExtensions y K0 por cliente. Contrastar 0079 con los cambios propuestos antes de ampliar exposición. | Pendiente |
| K1 | Contrato y diseño | Separar entrada técnica, delegación personal, salida remota y puente. Revisar cada límite de ADR 0079. Partir de McpCapabilityCatalogTests y McpActionInvokerTests para comparar listar, invocar y revocar sin republicar. Fijar el contrato, la matriz y las diferencias de diseño antes de dividir tareas. | Pendiente |
| Entrada | Back y front B9/F9 | En Api/Modules/Integrations/Mcp y área de integraciones probar clientes técnicos existentes, catálogo por rol, operador aislado, módulo ausente y herramienta nueva sin editar el asistente. | Pendiente |
| Delegación | Identidad y front B9/F9 | Tras P0 y K0-OAuth-MCP por cliente verificar el consentimiento y la autorización separada del [primer acceso](#primer-acceso-de-un-empleado). Probar token de portal, audiencia ajena, revocación y error de callback. Mostrar URL, alcance y desconexión por cliente. | Pendiente |
| Salida | Back B10 | Consumir KAN-476 en el módulo quitable Modules/McpClient según ADR 0079, por puerto remoto sin transacción local. Probar DNS cambiado, redirección, esquema modificado, cuota, tiempo y 12 llamadas lentas sin bloquear B. | Pendiente |
| Método | Back y front B10/F10 | En administración de conexiones y asignaciones probar cada método del anexo, rotación, pérdida de vínculo y ausencia de sustitución de titular. Separar compatibilidad inicial de ampliaciones. | Pendiente |
| Local | Back y front B11/F11 | Preparar ADR y contrato de instalación antes del puente. Probar firma, instalación ajena, desconexión y baja inmediata local aunque el equipo no responda. Mostrar estado recuperable. | Pendiente |
| Canales | Back y front A5 | Tras enmienda verificar asignación por asistente en WhatsApp, Inicio y Plataforma. Simular homónimos, instrucción engañosa en descripción y revocación en vuelo sin reintentar un efecto incierto. | Pendiente |
| Resolución | Integraciones y front | En McpCapabilityCatalog, selector de herramientas y Centro MCP probar dos operaciones homónimas, un tercero no disponible y una publicación con menos campos. Verificar el listado y la invocación directa. Un adaptador nuevo no agrega casos al agente. | Pendiente |
| Delegación por cliente | Identidad e Integraciones | En /mcp, el centro de conexiones y el portal separar el consentimiento del titular de la primera aprobación de Empresa. Simular cliente personal y técnico, salida con identidad individual y puente. Probar token web, recurso incorrecto, vínculo ausente y baja local con proveedor inaccesible. | Pendiente |
| Cierre | Responsables de área | Actualizar mcp, asistente, guía de clientes, autenticación y soporte de instalación. Comprobar enlaces, caso «Para probar», manual por acceso y publicación en Mintlify cuando se entregue la funcionalidad. | Pendiente |

## Texto para los chats

**En cada tarea, también al retomarla.** Aplicar [revisión previa y alternativas](../ia-p0-preparacion/spec.md#revisión-previa-por-tarea) para P5. Leer las fichas de las rutas tocadas y vincular la operación con un ejemplo real, su prueba y el control manual que falte. Conservar las decisiones vigentes.

- **Contrato.** «Leé el maestro, ia-p5-mcp y sus referencias. Confirmá K0 y K1 del tramo autorizado. Detené solo el tramo sin evidencia o decisión, sin ampliar alcance».
- **Back.** «Aplicá el contrato para la entrada, la salida y los métodos de acceso. Seguí las filas de back y compartidas. Probá denegación y recuperación en la capa dueña. No uses proveedores reales sin permiso».
- **Front.** «Usá el contrato y las guías propio, operacion, flujoorg, flujoplat. Cubrí los estados asignados a P5 en ambos anchos, permisos y errores, preservando los tableros aprobados. Probá también la navegación directa.»

## Revisión y cierre

Revisar uso real, entradas hostiles, volumen, reglas y diferencias con la spec. Revisión adversarial de las filas que toquen identidad, permisos, efectos externos, datos o aislamiento. Aplicar [cierre común](../../plan-maestro.md#cierre-y-regresiones). No acreditar un caso pendiente con un doble de proveedor.

## Verificación de la etapa

Comprobar IdAutorizar, IdConexion, IdPolitica e IdCorte en las guías ia-identidad-escritorio e ia-identidad-telefono. Verificar la denegación con permisos retirados en el caso de esta etapa.

Sumar CtxOrigen en las guías ia-contexto-escritorio y ia-contexto-telefono del Estudio. Probar volver y quitar referencia sin guardar ni perder filtros. Contrastar interfaz, voz y texto con la misma autorización donde corresponda. Distinguir simulación, experiencia en dispositivo y prueba real.

En Inicio invitar por acción interna y en otro turno consultar un servidor externo simulado. Conectar y revocar clientes, comprobar que el catálogo propio nunca enumera la herramienta de terceros. Verificar cada cliente real solo con autorización.

Usar en el front scripts/test-e2e-real-assistant.mjs, scripts/recorrido-usuario.mjs y scripts/capturar-etapa.mjs. Incorporar antes el mapeo de ia-p5-mcp a las guías y tableros del inventario, sin asumir que el selector ya admite la clave. Galería a 1440, 390 y 320, con revisión intermedia a 768.

## Relación con otras etapas

Usa P1 para selección. KAN-476 es independiente de SQL y de completar 318. Solo delegación espera K0-OAuth-MCP. Entrega a P6 la proyección de publicaciones autorizadas.

## Cambios al contrato

## Para decidir

Recomiendo HTTPS primero y conservar el puente local como entrega separada para servidores exclusivamente stdio. Alternativa, anticipar el puente con su ciclo completo de soporte. Para Plataforma empezar por lecturas propias.

## 1. Qué es

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Qué resuelve y para quién](../../../../rules/documentacion.md) | Sí | K0-uso · Conectar un cliente a la cuenta correcta y distinguirlo del servidor externo | `McpCapabilityCatalog.cs` | Una misma pregunta muestra solo operaciones autorizadas para el origen elegido. |  |
| ★ [Qué queda afuera](../../../../rules/capas-y-flujo.md) | No | Sin pasarela general, republicación de terceros ni sustitución de identidad. P6 decide la publicación personalizada. |  |  |  |
| ★ [Qué puede fallar](../../../../rules/result-y-errores.md) | Sí | K0-corte · Probar revocación entre lista, ejecución y entrega | `McpToolEndpoint.cs` | No devolver datos obtenidos tras la baja ni reintentar un efecto incierto. |  |

## 2. Módulo

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Va en el núcleo o es un módulo](../../../../rules/modulos.md) | Sí | K1-limites · Integraciones recibe. El módulo propuesto por ADR 0079 consume servicios externos | `IntegrationsModule.cs` | El núcleo no depende de los adaptadores. |  |
| ★ [Se quita sin romper nada](../../../../rules/modulos.md) | Sí | B9-retiro · Retirar aportes al apagar o quitar el módulo de la función | `ModuleIsolationTests.cs` | Comprobar ausencia en Asistente y Claude, invocación directa denegada y resultado tardío descartado. |  |
| ★ [A quién necesita y quién lo necesita](../../../../rules/modulos.md) | Sí | B10-puerto · Aislar llamada externa de las lecturas locales | `CapabilityReadOnlyScope.cs` | Comprobar que la conexión remota no retiene transacción durante la espera. |  |
| ☆ [Se prende por organización](../../../../rules/modulos-habilitados.md) | Sí | B9-ambito · Respetar activación por organización y empresa | `IntegrationCapabilityCaller.cs` | Una empresa asignada no habilita otra ni al operador de Plataforma. |  |
| ☆ [Podría separarse como servicio](../../../../rules/capas-y-flujo.md) | Después | B11-ADR · Evaluar el puente para servidores locales en B11. Requiere contrato de instalación y soporte. |  |  |  |

## 3. Datos y seguridad

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [De quién es cada dato](../../../../rules/multitenancy.md) | Sí | F9-titular · Vincular concesión al cliente, titular, recurso y ámbito | `IntegrationCredentialService.cs` | Otro cliente no reutiliza el consentimiento ni cambia de empresa. Una decisión de otra organización no habilita al empleado. |  |
| ★ [Permisos](../../../../rules/permisos.md) | Sí | B9-permisos · Comprobar [primer acceso](#primer-acceso-de-un-empleado), membresía, permiso de conexión del rol y módulos | `McpCapabilityCatalogTests.cs` | Sin aprobación inicial o tras quitar el permiso, denegar listado y llamada directa aunque el cliente conserve la lista anterior. |  |
| ★ [Base y migración, con dos versiones a la vez](../../../../rules/persistencia-ef.md) | Sí | K1-versiones · Definir lectores de vínculos antes de escribirlos | `IntegrationCredentialManagementTests.cs` | Mantener credenciales técnicas previas y fallar cerrado ante un método desconocido. |  |
| ★ [Datos personales, exportar, baja de la cuenta y fin de la membresía](../../../../rules/datos-personales.md) | Sí | F9-baja · Revisar exportación, baja y pérdida de membresía | `IntegrationCapabilityCaller.cs` | Al volver a ingresar no recuperar permisos ni vínculos vencidos. |  |
| ★ [Auditoría](../../../../rules/auditoria.md) | Sí | B9-autoria · Diferenciar operador, persona e integración en los eventos | `McpActionInvoker.cs` | Conservar autor efectivo, motivo cuando corresponda y un solo efecto auditado. |  |

## 4. Reglas del negocio

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Validaciones y errores](../../../../rules/validacion.md) | Sí | F9-error · Rechazar recurso o destinatario incorrecto y retorno repetido | `McpToolEndpoint.cs` | Explicar el siguiente paso sin exponer credenciales. |  |
| ★ [Dos personas a la vez y no repetir](../../../../rules/concurrencia.md) | Sí | B9-repeticion · Reusar recibos para las acciones técnicas vigentes | `McpActionInvokerTests.cs` | Dos solicitudes equivalentes no duplican el efecto. No extender esa garantía a terceros. |  |
| ☆ [Fechas, montos, monedas, teléfonos e identificación fiscal](../../../../rules/fechas-y-zonas.md) | Sí | B10-vencimiento · Revisar vigencia del vínculo antes de cada uso | `IntegrationExpiryPicker.tsx` | Probar el instante límite y la representación en la zona de la persona. |  |
| ☆ [Límites que se cambian en pantalla](../../../../rules/validacion.md) | Sí | K1-topes · Separar cuotas técnicas de límites administrables de la oferta | `McpIpAdmissionTests.cs` | No ampliar el cupo ni permitir eludirlo cambiando de cliente. |  |

## 5. Pantallas

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Diseño aprobado](../../../../rules/documentacion.md) | Después | K1-diseno · Contrastar el inventario existente y aprobar diferencias antes del front. La guía técnica actual no aprueba el consentimiento personal. |  |  |  |
| ★ [Textos y traducciones](../../../../rules/textos-y-traducciones.md) | Sí | F9-textos · Explicar empresa, recurso, permisos y desconexión | `OrganizationIntegrations.test.tsx` | Verificar español e inglés sin mostrar tokens ni errores crudos. |  |
| ★ [Paginado, búsqueda y filtros](../../../../rules/paginado-y-busqueda.md) | Sí | B9-paginas · Mantener paginación del catálogo autorizado | `McpCapabilityCatalog.cs` | Al revocar entre páginas no filtrar nombres, cantidades ni esquemas del acceso perdido. |  |
| ★ [Celular y accesibilidad](../../../../rules/tests.md) | Sí | K1-acceso · Verificar foco y lectura de la confirmación | `IntegrationReview.tsx` | Probar teclado y tacto a 320, 390, 768 y 1440. |  |
| ☆ [Marca](../../../../rules/integrarse-con-lo-comun.md) | Sí | K1-marca · Conservar componentes de Integraciones | `IntegrationSteps.tsx` | Comprobar contraste y estados en las cuatro marcas. |  |
| ☆ [Inicio](../../../../rules/integrarse-con-lo-comun.md) | Sí | B10-inicio · Aplicar ADR 0079 a la consulta de Inicio | `AssistantToolSelectionPolicy.cs` | Si hay dos orígenes plausibles preguntar antes de enviar información. |  |
| ☆ [Ver cambios sin recargar](../../../../rules/concurrencia.md) | Sí | F9-estado · Reflejar desconexión y caducidad al actualizar el ámbito | `IntegrationCredentialActions.tsx` | Una respuesta anterior no recupera el vínculo retirado. |  |

## 6. Avisos

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Campana y «Para resolver»](../../../../rules/integrarse-con-lo-comun.md) | Sí | B9-avisos · Mostrar a quien administra Integraciones el pedido inicial del empleado en «Para resolver» y avisar por campana | `OrganizationUserPendingItems.cs` | Usar `IPendingGroupSource` e `INotificationSource` para el mismo pedido. Probar pendiente, rechazo y aprobación, sin decidir al abrir. No generar pedidos para operadores. Conservar `IntegrationCredentialExpiryNoticeTests`. |  |
| ☆ [Correo](../../../../rules/emails.md) | No | La autorización y la revocación ocurren en el ámbito del titular. No se agrega correo de vinculación. |  |  |  |
| ☆ [WhatsApp](../../../../rules/integrarse-con-lo-comun.md) | Después | A5-WhatsApp · Solo tras enmendar 0079 para el alcance adicional. Revalidar persona, asistente y finalidad. |  |  |  |
| ☆ [Recordatorios y demoras](../../../../rules/trabajos-de-fondo.md) | No | Sin recordatorio nuevo. No trasladar a una concesión personal las reglas de caducidad de una clave técnica. |  |  |  |

## 7. IA

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Preguntar](../../../../rules/capas-y-flujo.md) | Sí | K1-consulta · Proyectar fuentes con permiso y origen visible | `AssistantToolSelectionPolicy.cs` | Agregar una capacidad distinta sin modificar el agente ni cargar todo el inventario. |  |
| ★ [Pedir que lo haga](../../../../rules/capas-y-flujo.md) | Sí | F9-accion · Usar propuesta y confirmación humana cuando corresponda | `McpActionInvoker.cs` | Si el cliente no permite confirmar, indicar el paso seguro sin ejecutar. |  |
| ★ [Ícono en la pantalla](../../../../rules/capas-y-flujo.md) | No | No se agrega un botón de asistente por proveedor. Se usa el contexto del área existente. |  |  |  |
| ★ [Usarlo desde Claude u otra IA](../../../../rules/integrarse-con-lo-comun.md) | Sí | B9-vista · Aplicar la tabla de accesos del plan a cada operación | `McpCapabilityCatalogTests.cs` | Contrastar web, Asistente y MCP por titular. Una vista no concede permisos. |  |
| ★ [Ayuda](../../../../rules/documentacion.md) | Sí | B9-ayuda · Mantener la ayuda limitada por acceso | `McpHelpTests.cs` | No ofrecer artículos de módulos retirados ni conexiones de otra empresa. |  |
| ★ [MCP](../../../../rules/api-http.md) | Sí | B9-protocolo · Preservar POST /mcp y los contratos técnicos | `McpToolEndpoint.cs` | Comprobar listado, llamada, errores, versiones y ausencia de herramientas remotas republicadas. |  |
| ☆ [Por WhatsApp](../../../../rules/permisos.md) | Después | A5-turno · En A5, tras autorización, probar revocación durante un turno y nombres iguales sin enviar datos al origen equivocado. |  |  |  |
| ☆ [Reportes](../../../../rules/paginado-y-busqueda.md) | Sí | B9-reportes · Conservar proyección autorizada del catálogo propio | `McpToolEndpoint.cs` | No convertir resultados externos en datos compartidos ni exponer informes ajenos. |  |

## 8. Por detrás

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ☆ [RabbitMQ](../../../../rules/rabbitmq.md) | No | Descubrir, autorizar y consultar son interacciones directas. No se cambia el transporte de los turnos existentes. |  |  |  |
| ☆ [Hangfire](../../../../rules/trabajos-de-fondo.md) | No | No hay trabajo programado nuevo. Validar vigencia al usar la conexión. |  |  |  |
| ☆ [Caché en Redis](../../../../rules/cache.md) | Sí | B10-cache · Invalidar selección obsoleta sin confiar en datos retenidos por el cliente | `IntegrationCapabilityCaller.cs` | Una segunda réplica rechaza la credencial revocada. |  |
| ☆ [Cuotas](../../../../rules/cuotas.md) | Sí | B10-cuotas · Comprobar límites y tiempos por ámbito | `ExternalHttpClientExtensions.cs` | Doce llamadas lentas de una organización no impiden atender a otra. |  |
| ☆ [Archivos](../../../../rules/archivos.md) | No | El puente no publica el sistema de archivos y la tanda inicial no intercambia adjuntos. |  |  |  |
| ☆ [Formularios](../../../../rules/integrarse-con-lo-comun.md) | Sí | B9-formularios · Conservar las consultas autorizadas existentes | `McpFormManagementTests.cs` | La integración no gana acceso a documentos privados ni a confirmaciones personales. |  |
| ★ [Paneles de Plataforma, si hay trabajos](../../../../rules/trabajos-de-fondo.md) | No | Sin panel de trabajos nuevo. El estado de cada conexión pertenece a su administración. |  |  |  |
| ★ [Registros](../../../../rules/logs.md) | Sí | B10-trazas · Registrar correlación y motivo depurado | `McpIpAdmissionTests.cs` | Buscar en errores de conexión y rechazo sin tokens, cabeceras ni resultados privados. |  |
| ★ [Volumen y varias copias](../../../../rules/rendimiento.md) | Sí | B10-volumen · Acotar tamaño, profundidad y revisiones del esquema | `ExternalHttpClientRegistrationTests.cs` | Probar cambio anidado, esquema cíclico y versiones concurrentes. |  |

## 9. Código

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Capas](../../../../rules/capas-y-flujo.md) | Sí | B10-capas · Mantener la orquestación en aplicación y los transportes en infraestructura | `ExternalHttpClientExtensions.cs` | Comprobar módulos ausentes y ausencia de llamadas remotas dentro del guardado. |  |
| ★ [SOLID y responsabilidades](../../../../rules/capas-y-flujo.md) | Sí | B9-responsabilidad · Separar autorización, catálogo e invocación | `IntegrationCapabilityCaller.cs` | Las mismas restricciones se aplican al listar e invocar. |  |
| ★ [Patrones y piezas que ya existen](../../../../rules/duplicacion.md) | Sí | B9-reuso · Aprovechar fuentes y escritores registrados | `McpActionWriterRegistrationTests.cs` | Una acción de prueba no requiere otro despachador. |  |
| ★ [Inyección de dependencias](../../../../rules/capas-y-flujo.md) | Sí | B9-registro · Registrar adaptadores solo con su módulo | `IntegrationsModule.cs` | Componer el servidor con la función ausente y sin herramientas huérfanas. |  |
| ☆ [Librería antes que código propio](../../../../rules/duplicacion.md) | Sí | K0-compatibilidad · Contrastar el transporte disponible antes de sumar dependencias | `McpToolEndpoint.cs` | Probar listado y llamada con cliente simulado por versión admitida. |  |

## 10. Cierre

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Pruebas que pueden fallar](../../../../rules/tests.md) | Sí | K0-prueba · Separar prueba técnica de compatibilidad de delegación | `McpModuleTests.cs` | Cliente simulado, otro recurso, retorno repetido, permiso retirado y sesión vencida. |  |
| ★ [Manual y documentación](../../../../rules/documentacion.md) | Sí | A5-guia · Separar conexión de organización y consentimiento por cliente | `conectar-un-cliente-mcp.mdx` | Conservar ejemplos técnicos. Publicar solo lo comprobado para cada cliente. |  |
| ★ [Qué se le muestra a Ezequiel](../../../../rules/tests.md) | Sí | A5-demo · Mostrar conectar, preguntar, retirar y volver a intentar | `recorrido-usuario-mcp.mjs` | Comparar teléfono y escritorio con dobles. No acreditar clientes reales sin ensayo autorizado. |  |
