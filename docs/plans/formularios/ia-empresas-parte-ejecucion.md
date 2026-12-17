# Un asistente con herramientas internas, remotas y locales

**Estado:** pendiente · Parte de la [spec de IA y MCP](ia-empresas.md). Complementa los [contratos de MCP](ia-empresas-parte-mcp.md). Diseño sin implementación. La entrega gradual conserva la arquitectura completa.

## Una capacidad y varios accesos

Aplicar la [regla de extensibilidad](../../guides/nuevo-desarrollo.md#matriz-por-operación) desde el primer desarrollo. Una operación de negocio tiene un dueño, contrato API, capacidad versionada, permisos, validación y pruebas. El módulo aporta el registro. El mismo núcleo sirve a la pantalla, el Asistente, WhatsApp y MCP en los canales habilitados. El Asistente resuelve capacidades por contrato. No debe conocer nombres comerciales, tablas ni comandos de un conector. Una funcionalidad nueva requiere implementar su negocio. Su incorporación al catálogo no requiere modificar la conversación, el bucle del modelo ni el transporte de mensajes.

**Hacia afuera.** Conservar `https://<dominio>/mcp` para las capacidades del sistema de organización. La URL es el punto de entrada. La identidad autenticada, sus permisos y el consentimiento deciden qué se descubre y ejecuta. Mantener la integración técnica existente. Proponer OAuth individual para Codex, Claude y otros clientes compatibles. Probar alta, listado, llamada, confirmación y revocación por cliente. Plataforma conserva su ámbito y audiencia propios. Los clientes externos eligen su LLM y no heredan nuestra clave. Una conexión entrante no da derecho a invocar conexiones de terceros.

**Hacia adentro.** Una conexión se registra una vez y ofrece herramientas aprobadas a los asistentes seleccionados. El Asistente propio invoca capacidades internas directamente. Si otro producto de la misma empresa publica su MCP independiente, tratarlo como conexión remota autorizada solo si cumple la política de destino. Evitar llamadas de la plataforma a su propia API pública o circuitos entre servidores. Un protocolo nuevo requiere un adaptador revisado. Una herramienta nueva que cumple el contrato no requiere ese trabajo.

## Conector de datos reutilizable

Un catálogo lógico combina operaciones internas, herramientas externas aprobadas y lecturas versionadas. Compartir identidad de capacidad, esquema, procedencia, versión, canales y autorización. Conservar los registros de cada módulo y sus ejecutores. Usar las vistas específicas de AssistantToolCatalog y McpCapabilityCatalog sobre las mismas definiciones. No transformar el inventario estático de IReadCapabilitySource en un registro mutable de clientes. Incorporar las lecturas dinámicas al resolver el alcance. Filtrar antes de buscar y revelar el esquema solo de las candidatas elegibles.

**Separación física.** Una sola integración mantenida por tecnología. Cada conexión tiene titular, destino verificado, referencia de credencial, túnel y revisión. Un MCP personalizado referencia lecturas de esa conexión. Cambiar el rol nunca cambia la cadena de conexión. La instancia privada de DAB solo puede reutilizarse dentro del mismo titular, conexión, contexto de seguridad y revisión compatibles. No compartir estado entre clientes ni crear un servicio permanente por rol. Si una sola instancia no puede imponer dos políticas con garantías, aislarlas o bloquear el caso.

**Bajo demanda, sujeto a K0.** Agrupar arranques simultáneos del mismo contexto, acotar concurrencia por titular y globalmente, reutilizar mientras esté autorizado y retirar al vencer la inactividad. Drenar al rotar credenciales, cambiar esquema o revocar. Revalidar antes de iniciar, llamar y entregar, incluso si la instancia sigue viva. La API y los procesadores nunca mantienen una transacción de PostgreSQL durante la red. Ningún modelo recibe credenciales o elige el destino.

SQL Server abre el piloto. PostgreSQL y MySQL quedan en evaluación independiente. Verificar [operaciones MCP por motor](https://learn.microsoft.com/azure/data-api-builder/feature-availability) y [descubrimiento de entidades](https://learn.microsoft.com/azure/data-api-builder/concept/config/auto-config) contra la versión fijada. No asumir conteos ni descubrimiento equivalentes. El espejo del catálogo guarda metadatos autorizados, sin copiar filas.

## API y RabbitMQ

```mermaid
flowchart TD
  A[Administración] -->|API de configuración| B[Conexión, versión y asignaciones]
  I[Inicio] --> Q[Turno Assistant existente]
  W[WhatsApp] --> R[Turno de WhatsApp existente]
  Q -->|RabbitMQ| T[Procesador del canal]
  R -->|RabbitMQ| T
  B -->|Configuración vigente| T
  T --> C[Catálogo autorizado]
  T -->|Inferencia| M[Modelo habilitado]
  M -->|Propone una herramienta| T
  C --> S[Servicio interno]
  C --> H[MCP remoto por HTTPS]
  C --> L[Enlace seguro al conector local]
  L -->|stdio| P[Proceso local aprobado]
  X[Cliente externo] -->|POST /mcp| V[Autenticación y permiso por operación]
  V -->|MCP del sistema| S
  X -->|MCP personalizado| U[Identidad, publicación y permiso vigente]
  U --> D[Lectura autorizada]
  C -->|Directa o publicada| D
  D --> G[Conector genérico privado]
  G -->|Túnel de la conexión| DB[Base de solo lectura]
```

| Operación | Circuito | Qué debe conservar |
|---|---|---|
| Configurar MCP, modelo, referencia a clave, alcance o asistente | API habitual, autorización, versión, transacción corta y auditoría | Guardar no invoca al LLM ni ejecuta herramientas. Mantener los efectos de publicación o invalidación ya exigidos por el núcleo. |
| Detección, OAuth, prueba de acceso y catálogo | Solicitud explícita y acotada por API, red fuera de transacción, guardar resultado solo si sigue vigente | Sin cola por herramienta. Si se pierde una respuesta, recuperar el intento antes de repetir. Una prueba de inferencia se autoriza y presupuesta aparte. |
| Mensaje de Inicio | Conservar [AssistantTurnSignalIssuer](../../../src/ArquitecturaBaseMultitenant.Application/Modules/Assistant/Services/AssistantTurnSignalIssuer.cs) y `ExecuteAssistantTurn` | Cola `assistant`, reserva, plazos, recuperación y respuesta en vivo existentes. |
| Mensaje de WhatsApp | Conservar ingreso, agrupación, [WhatsAppAssistantTurnIssuer](../../../src/ArquitecturaBaseMultitenant.Application/Modules/WhatsApp/Services/WhatsAppAssistantTurnIssuer.cs), [consumidor](../../../src/ArquitecturaBaseMultitenant.Application/Modules/WhatsApp/Services/WhatsAppAssistantTurnService.cs) y salida | Turnos por organización, compatibilidad de mensajes, identidad, ventana, derivación y entrega vigentes. Un chat sin identidad vinculada no adquiere privilegios de empleado. |
| Uso de una herramienta durante el turno | El procesador actual resuelve permisos y ejecuta el servicio o la llamada MCP dentro del presupuesto | Esperar red sin transacción ni conexión PostgreSQL retenida. Si se pierde la respuesta, recuperar el intento por turno, operación y versión antes de continuar. Una reentrega con resultado incierto no repite la invocación. |
| Cliente que invoca nuestro MCP | MCP por HTTP al mismo servicio con el actor del cliente | Sin turno conversacional ni inferencia propia por defecto. Si la operación de negocio ya emite eventos o encola una invitación, conserva ese flujo. |

Conservar [ADR 0083](../../decisions/0083-transporte-rabbitmq.md). Ninguna cola adicional para configurar o ejecutar herramientas. Toda necesidad futura de trabajo durable independiente se justifica según la familia existente. Nunca enviar claves, instrucciones de consola o catálogos completos por el broker. Si cambia una concesión durante una espera, descartar la respuesta y detener el turno afectado. Conservar el estado técnico de cualquier efecto ya realizado para impedir duplicados.

## MCP remoto y local

- **Remoto.** Streamable HTTP por HTTPS con descubrimiento y autenticación de la [matriz de métodos](ia-empresas-parte-mcp.md#métodos-de-acceso). Una URL no garantiza compatibilidad. Respetar [ADR 0079](../../decisions/0079-conexiones-mcp-salientes-del-asistente.md).
- **Local.** Un servidor `stdio` requiere un proceso en su equipo, según los [transportes MCP](https://modelcontextprotocol.io/specification/latest/basic/transports). Proponemos un conector instalado y administrado allí. El operador local configura qué servicio se permite. El equipo inicia un vínculo saliente autenticado con una pasarela de confianza. La aplicación opera por un adaptador acotado al vínculo, sin abrir puertos entrantes del cliente, recibir una ruta de ejecutable ni permitir destinos privados en el cliente HTTP general. Validar el diseño y el cambio de ADR antes de habilitarlo. Mantener el conector SQL de DAB como caso separado.
- **Vinculación.** En el portal elegir ámbito, equipo y servicio registrados. Proponer autorización de un solo uso, con vencimiento, verificación de huella independiente y credencial revocable por instalación. Verificar la identidad de la instalación y además la del usuario o cuenta del servicio. Para el primer caso local, cuenta técnica restringida en el equipo. No compartir identidades entre clientes. Cambio de huella, baja, desconexión o esquema nuevo bloquean el acceso afectado. Ningún cambio automático a otra fuente.
- **Contrato B11/F11.** Extender C con `transportKind` y la referencia `installationId, serviceId, fingerprintRevision` para local o `endpoint, authProfile` para remoto, mutuamente excluyentes. Listar solo instalaciones propias y autorizadas. Alta, verificación y baja de instalación restringidas al administrador de ese ámbito, en pantalla y con auditoría. Reutilizar prueba, aprobación, asignación, suspensión y revocación. Sin alta de instalaciones por MCP ni por el modelo.

## Cómo encuentra la herramienta

1. Generar una vista local del catálogo aprobado y vigente, filtrada por acceso, organización, empresa, asistente, canal, módulo, identidad, permiso y versión. Evitar descubrir todos los servidores en vivo en cada turno. Revalidar el contrato y permiso de la herramienta elegida antes de usarla y de entregar la respuesta.
2. Dar a cada herramienta una identidad estable por origen, conexión, operación y versión. Un nombre remoto repetido nunca alcanza para ejecutarla. Descripciones, esquemas y resultados son datos no confiables. En el catálogo chico ofrecer las definiciones pertinentes directamente. Incluir lo necesario para acciones y reportes existentes.
3. Si el conjunto autorizado compite con el presupuesto de contexto, preseleccionar localmente por origen, nombre, descripción, parámetros y contexto reciente compatible. Incluir búsqueda local bajo demanda para ampliar la selección ante una omisión. Usar contratos aprobados, sin ejecutar herramientas para averiguar qué hacen. Solo ofrecer esquemas completos de candidatos. Comparar precisión, omisiones, aclaraciones, llamadas, latencia y tokens totales por respuesta correcta antes de sumar búsqueda semántica. Ninguna cantidad fija de conexiones define el alcance.
4. Ante dos fuentes plausibles pedir una aclaración en lenguaje común. Conservar la preferencia puntual dentro del contexto autorizado. No arrastrar datos al cambiar empresa, finalidad o servidor. Una consulta interna seguida de una externa puede ocurrir en la misma conversación, en turnos aislados. No transmitir la invitación, datos de la persona ni el resultado interno al otro servicio.
5. La búsqueda de metadatos locales no habilita encadenar llamadas externas. Conservar la tanda única de KAN-476 y la excepción SQL pendiente. Si una instrucción mezcla una lectura externa y una escritura, separar los pasos, exigir autoridad y confirmación nuevas y no transformar el resultado externo en una acción automática. Los clientes externos eligen sus propias herramientas dentro del catálogo permitido.

## OpenRouter

Plataforma y cada organización pueden configurar su propia clave de inferencia desde el portal. Conservar la alternativa de prepago de Plataforma por organización, sin recargas automáticas. Un administrador autorizado elige titular, asistente, modelo aprobado, proveedor de procesamiento y tope. Los permisos de solo consumo nunca habilitan editar claves. El modelo elegido no cambia las herramientas autorizadas.

Separar [clave de inferencia](https://openrouter.ai/docs/api/reference/authentication), [clave de administración](https://openrouter.ai/docs/guides/overview/auth/management-api-keys) y credenciales MCP. La primera solo se envía al proveedor de inferencia. La segunda queda en el servicio financiero cuando haga falta. El modelo no recibe secretos. En alta y rotación la entrada es de solo escritura. Guardar referencia protegida por titular, mostrar estado y versión opaca, verificar sin datos de clientes y registrar gasto técnico por titular. Ante clave revocada, tope o modelo incompatible detener y explicar. Nunca usar saldo ajeno como alternativa.

## Prueba de aceptación del diseño

- **B9/F9.** Registrar una capacidad interna de prueba con nombre y esquema inéditos. Comprobar API, Asistente, WhatsApp vinculado y catálogo entrante con identidad autorizada y revocada, sin cambiar el motor. Probar denegación en canales excluidos. Revisar `AssistantActionDeclarationTests`, `CapabilityCoverageTests` y `McpDocumentationTests`. Agregar al implementar un control de comportamiento con un módulo y un MCP ficticios. El inventario estático no prueba la extensibilidad.
- **B10–B12.** Añadir dos proveedores con herramientas homónimas, una conexión local y otra remota sin editar el asistente. Probar 10 servidores ficticios con 50 herramientas, preguntas sin herramienta y una consulta en español sobre etiquetas en inglés. Verificar que un permiso retirado entre búsqueda y llamada bloquee la ejecución. Contrastar una pregunta clara con una ambigua. Probar destinos cruzados, caída del equipo y otro cliente que sigue operando.
- **B3/F3 y B5/F5.** Cambiar de canal y modelo. Verificar la misma decisión de autorización, perfil técnico y costo correcto, sin mezclar conversaciones. Confirmar con dobles que guardar no encola un turno, cada mensaje conserva su circuito de RabbitMQ y una reentrega no duplica una acción ni una invocación incierta. Verificar revocación en otra réplica y turno pendiente.
- **Ejemplos de laboratorio.** Simular un servicio remoto como Tareas, uno propio como Nexo y un conector local sobre API como el de SIMA en Ocha. Usar contratos ficticios, sin datos, credenciales ni dependencias de esos proyectos. Ningún nombre de proveedor es requisito del motor.

Para la prueba de datos usar nombres y claves idénticos en dos organizaciones y dos empresas. Alternar permisos, reutilizar una instancia autorizada, pausar una publicación y rotar credenciales durante una llamada. Verificar también totales, filtros ocultos, cursores, caché, herramientas sugeridas y entrega tardía. Una concesión retirada debe desaparecer sin reiniciar el Asistente.
