# MCP para Plataforma y organizaciones · Sistema, conexiones y constructor

**Estado:** insumo · se retira cuando las decisiones se incorporen a las ADR, K1 y las entregas de proveedores y consumo, o se descarte el piloto. Revisión de diseño del 17/12/2026. Sin implementación ni autorización para conectar datos reales.

[Spec y matriz de permisos](formularios/ia-empresas.md) · [Diseños del front](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/tree/e8395940897ff5e4817f7e8fbcdf551a9d619f90/docs/design/estudio/IA-Empresas) · [Definiciones previas de SQL](2026-12-07-bases-externas-por-tunel.md) · [Traspaso 22](2026-12-16-traspaso-22.md).

**Producto.** Plataforma y organizaciones exponen funciones propias, conectan servidores externos a asistentes elegidos y crean MCP dinámicos sin programar. Cada acceso administra únicamente sus recursos. Ver [arquitectura, autenticación y pruebas](formularios/ia-empresas-parte-mcp.md).

## Decisiones del piloto

**Confirmadas el 17/12/2026.** Estas elecciones definen el diseño del piloto. La ejecución sigue pendiente.

- **DAB.** Ofrecer primero DAB junto a la base del cliente, con instalación guiada y prueba técnica previa. Mantener ambos modos de túnel. Si K0 falla, presentar el impedimento antes de cambiar de arquitectura.
- **OpenRouter.** Permitir prepago de Plataforma sin recarga automática, con una clave por organización, o cuenta propia de la organización. Mostrar gasto técnico, fuente y tope. Distinguir el importe informado de una estimación cuando falte acceso a facturación.
- **Solo consumo.** Agregar un permiso de organización que permita ver el gasto y sus fuentes sin editar modelos, claves ni topes. Conservar el acceso de quienes configuran. Mantener separados los permisos de Plataforma.
- **Bases por empresa y compartidas.** Admitir las tres situaciones desde el piloto. Una empresa puede tener su propia base. Varias empresas de una organización pueden compartir una base con filtro obligatorio por tabla o vista. Un catálogo de datos comunes necesita aprobación propia. El alcance general de la conexión nunca autoriza una suma entre empresas. Separar administración, autorización de las lecturas y consulta efectiva.
- **Conocimiento progresivo.** Una aclaración resuelve la pregunta puntual. El empleado puede proponer su definición sin filas ni conversación. El administrador de esa lectura en la empresa revisa, corrige, aprueba o descarta la definición, sin permiso adicional de publicación. Solo la aprobación habilita su uso en preguntas nuevas de esa empresa y lectura. Las otras empresas conservan sus propios significados, incluso sobre una base compartida. La carga directa por administración sigue disponible.
- **Una modalidad para toda la organización.** Conversacional es la recomendada. Con consentimiento, el proveedor recibe evidencia mínima autorizada y puede solicitar nuevas lecturas del mismo origen. En privacidad estricta recibe pregunta y estructura autorizada, sin resultados. La decisión cubre todas las empresas y usuarios. El empleado no puede cambiarla.

**Recorridos.** MCP del sistema → cliente autorizado. Conexiones externas → [identidad y método](formularios/ia-empresas-parte-mcp.md#métodos-de-acceso) → herramientas aprobadas → asistentes → prueba. Mis servidores → conexión → campos → publicación independiente del modelo. El resto del plan detalla SQL e IA.

## Para decidir

| Tema | Propuesta abierta | Qué cambia la decisión |
|---|---|---|
| Orígenes | Una conexión por MCP y varios MCP sobre la misma base. | Combinar bases exige resolver permisos y resultados entre orígenes. |
| Qué se comparte y conserva | Aprobar por lectura y destino los campos que pueden salir en conversacional. Empezar sin campos compartidos. Usar los resultados solo durante el turno. | En el historial quedarían origen, hora y criterios permitidos. Para ver cantidades se volvería a consultar con permisos actuales. Verificar también la retención del proveedor. |
| Destinatarios | Empezar con cuentas de empresa verificadas, incluso en WhatsApp. | Atender clientes externos requiere definir qué datos propios puede ver cada uno. |
| Privacidad estricta | Solo Asistente en el portal. | Restringir WhatsApp y clientes externos evita que reciban resultados fuera de la organización. |
| MCP de terceros | Primero lecturas, acceso personal preferido y cuentas técnicas explícitas. | Para escrituras hay que definir consecuencias, confirmación y recuperación. |
| Autenticación | OAuth personal o de aplicación, token y clave de API. Basic y acceso público solo con autorización explícita de administración. | Un proveedor con certificado o firma especial requiere validar un adaptador antes de ofrecerlo. |
| Plataforma | Comenzar por lecturas propias delegadas a operadores. | Habilitar acciones privilegiadas externas amplía el riesgo. |

**Antes de programar.** Validar destinos y lienzos. Formalizar ampliaciones de 0079 y KAN-476. K0 sigue pendiente para SQL.

Conservar las solapas desplazables, las dos modalidades de túnel y el orden de calificación de proveedores.

## Primera pregunta sin configuración de negocio

SQL Server es el primer conector. Explorar estructura, listar, filtrar y contar surgen de los objetos permitidos. Los ejemplos siguientes prueban el adaptador. Ninguna columna, rubro, pregunta o definición comercial es requisito del constructor.

| Pregunta | Comportamiento del piloto |
|---|---|
| «Pasame los productos donde motivo_baja sea nulo» | Si Productos y ese campo están autorizados, el modelo propone la condición de nulidad sobre el catálogo. El adaptador la traduce y DAB lee. Mostrar condición, empresa, origen y resultado. Sin preparar esa pregunta de antemano. |
| «Los activos son los que tienen motivo_baja nulo. Pasame los activos» | Aplicar esa aclaración al pedido actual. No exigir guardar el significado. Una cadena vacía, un valor nulo y un código de baja son distintos. |
| «Pasame los activos» con dos interpretaciones plausibles | Mostrar la duda concreta y pedir el criterio. Si luego Bruno lo propone para Norte, Lucía revisa el significado una vez antes de hacerlo reutilizable. No aprueba consultas individuales. |
| «Clientes de zona 3» y la herramienta propone solo un total | Si se detecta la omisión, detener y corregir o aclarar. Comprobar este fallo con casos de prueba externos al contexto del modelo. Mostrar siempre qué condiciones se aplicaron. Un validador de tipos no garantiza que se haya entendido toda la frase. |

**Alcance mínimo.** En K0 probar descubrimiento y lectura sin diccionario, consultas predefinidas ni analizador propio. Comparar DAB con D3 parametrizado de laboratorio. Los filtros de seguridad se imponen aun con un error del modelo.

**Investigación acotada.** Reutilizar el [circuito de turnos](../features/asistente-turnos.md) y medir el presupuesto actual de cinco llamadas al modelo, título incluido. Reservar el cierre. Una consulta simple termina al tener evidencia suficiente. Cortar repeticiones sin progreso. [Comparación con Base y n8n](formularios/ia-empresas.md#exploración-del-catálogo-y-consultas-sucesivas).

## Qué sabemos

- [Base](https://github.com/ezeellena2/ArquitecturaBase/blob/ec6b1c96f/docs/reviews/2026-12-16-prueba-sql-mcp.md#L38-L48) omitió «activos». La ocultación de metadatos tampoco protegió columnas. [Cuatro conteos sintéticos](https://github.com/ezeellena2/ArquitecturaBase/blob/ec6b1c96f/docs/reviews/2026-12-16-prueba-sql-mcp.md#L130-L140) coincidieron con adaptación acotada. Falta demostrar generalización y aislamiento.
- [El ensayo usó DAB 2.1.7 por stdio](https://github.com/ezeellena2/ArquitecturaBase/blob/ec6b1c96f/docs/reviews/2026-12-16-prueba-sql-mcp.md#L66). [MCP entrante](../features/mcp.md) publica capacidades propias mediante [McpToolEndpoint](../../src/ArquitecturaBaseMultitenant.Api/Modules/Integrations/Mcp/McpToolEndpoint.cs). [ADR 0079](../decisions/0079-conexiones-mcp-salientes-del-asistente.md) aún requiere cliente saliente, HTTPS público validado y Streamable HTTP sin estado. No hay compatibilidad probada con ese transporte ni con los esquemas de las tres herramientas. KAN-476 es independiente de KAN-341.
- [AssistantToolResolver, línea 16](../../src/ArquitecturaBaseMultitenant.Application/Modules/Assistant/Services/AssistantToolResolver.cs#L16) abre el ámbito de lectura interno. Liberarlo antes de cualquier red externa. Reutilizar autorización, turno, presupuesto, auditoría y presentación. Nunca registrar el lector remoto dentro de la transacción interna.
- [El enum](../../src/ArquitecturaBaseMultitenant.Application/Modules/Assistant/Models/AssistantProvider.cs#L7) incluye OpenAI y Anthropic. [El catálogo actual](../../src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/AssistantProviderCatalog.cs#L12) parte de Anthropic. [Uso de Organización](../../src/ArquitecturaBaseMultitenant.Api/Modules/Assistant/Controllers/OrganizationAssistantUsageController.cs#L20) y [Uso de Plataforma](../../src/ArquitecturaBaseMultitenant.Api/Modules/Assistant/Controllers/PlatformAssistantUsageController.cs#L20) ya tienen autoridades distintas.

## Forma de trabajo y contrato

El [diagrama general](formularios/ia-empresas-parte-mcp.md#qué-administra-cada-uno) distingue los tres recorridos. El siguiente amplía el constructor SQL.

```mermaid
flowchart TD
  A[Empresa crea un MCP y configura herramientas] --> B[Prueba y publica una versión]
  B --> T[Catálogo por servidor, identidad y canal]
  T --> C[Asistente o WhatsApp autorizado]
  T --> X[Cliente MCP autorizado]
  X -->|Petición tipada| G
  X -->|Descubrir| M
  C --> D[Modelo propone lista, conteo o aclaración]
  D -->|Necesita estructura| M[Consultar metadatos locales autorizados]
  M -->|Canal interno con presupuesto| D
  M -->|Solo catálogo externo permitido| X
  D --> E{Intención y filtros verificables}
  E -->|Falta un criterio| F[Preguntar o detener sin leer]
  E -->|Sí| G[Servidor impone permisos, partición y límites]
  G --> H[Lectura remota fuera de PostgreSQL]
  H --> I[DAB o lector D3 en evaluación]
  I --> J[SQL Server de solo lectura]
  J --> K[Validar respuesta y reautorizar]
  K -->|Cliente habilitado| Y[Devolver solo su proyección autorizada]
  K -->|Asistente o bot| P{Modalidad de organización}
  P -->|Estricta| L[Resultado en el portal con origen y filtros]
  P -->|Conversacional| R[Evidencia mínima aprobada para el modelo]
  R -->|Faltan datos y queda presupuesto| D
  R -->|Inicio| L
  R -->|WhatsApp interno habilitado| W[Revalidar vínculo y salida antes de enviar]
```

Descubrimiento administrativo previo con acceso a metadatos SQL restringido. Generar una configuración candidata por conexión y revisión, sin secretos en archivos del repositorio. Para DAB comprobar `initialize`, `tools/list`, `describe_entities`, `read_records` y únicamente el conteo de `aggregate_records`. Validar esquemas reales de entrada y salida contra la [referencia de Microsoft](https://learn.microsoft.com/en-us/azure/data-api-builder/mcp/data-manipulation-language-tools). Traducir internamente las condiciones tipadas. El modelo nunca arma SQL, OData, direcciones, nombres físicos ni credenciales. Desactivar escritura, procedimientos y superficies innecesarias. Si faltan garantías de conteo, rechazarlo. No contar páginas.

**Excepción propuesta solo para SQL MCP.** En conversacional, repetir únicamente dentro de una publicación SQL aprobada y con reautorización por paso. En estricta, una tanda predeterminada y entrega al portal. En ambos modos excluir lecturas internas sensibles, escrituras y otras conexiones. Mantener la tanda única del [traspaso 22](2026-12-16-traspaso-22.md#kan-476--mcp-saliente) para conexiones MCP salientes generales. Mantener módulo, `mcp.manage` para administración MCP, intersección de alcances, sello `SchemaSha256` y salida HTTPS de 0079. La excepción requiere resolución formal antes de activarla.

| Alternativa | Custodia y red | Costo, precisión y escala que hay que comparar |
|---|---|---|
| DAB del cliente | Secreto SQL en el cliente. Agente y configuración por conexión aislada. Endpoint autenticado de túnel HTTPS comprobado por la salida 0079. | Menos exposición de credenciales SQL. Instalación, actualización firmada, reversión, salud y baja en cada cliente. Probar Windows y cambios de catálogo sin trabajo manual. |
| DAB administrado | Custodia cifrada por Plataforma. SQL por túnel, proceso aislado por destino y revisión. | Actualización central, costo de procesos en reposo y arranque. Un servicio privado no encaja directamente en 0079. Requiere decisión explícita de transporte. No abrir excepciones de red. |
| Lector D3 directo | SQL por túnel, controlador de solo lectura y AST ya previstos en KAN-477. | Menos instalaciones, responsabilidad propia por compilación, sonda y límites. Referencia común para comparar exactitud y tiempo. |

La precisión se mide con las mismas preguntas, datos, permisos y verdad SQL independiente. Si el modelo elige mal la intención, cambiar de transporte no corrige el error. DAB cerca del cliente cambia el tramo que cruza el túnel. La identidad SQL, los permisos efectivos y la contención de egreso se deben probar allí. Si no se pueden verificar, no habilitar. El laboratorio stdio queda aislado del producto.

## K0 y prueba mínima propuesta

Conservar [los cinco bloqueantes y la aceptación adicional](2026-12-07-bases-externas-por-tunel.md#9-k0-el-spike-que-da-la-seguridad-de-que-anda). Comparar en Linux los dos transportes aprobados para el túnel SQL. Probar ambos modos de alta, rechazo sin credencial, DNS y redirecciones, certificado y TDS, lectura efectiva a nivel servidor, base y objetos, AST y bloqueo SQL, cupos y cierre de Cloudflare, `RequireNoTransaction` con App = 10, 10.000 filas solo como prueba de transporte, recuperación ociosa y corte en hasta cinco segundos mientras otra organización continúa. Ninguna variante DAB exime de K0. Si hace falta reemplazar una premisa, llevar la diferencia a decisión y ADR antes de K1.

| Datos sintéticos | Total | Zona 3 | Activos según control SQL |
|---|---:|---:|---:|
| A / Norte | 48 | 12 | 31 |
| A / Sur | 27 | 4 | 19 |
| B / Centro | 61 | 9 | 23 |

1. Controles SQL independientes en el laboratorio, ocultos al modelo. Incluir ids repetidos entre empresas, vendedor nulo y cero, columnas prohibidas, textos que aparentan instrucciones y códigos de estado distintos. Primero dobles, después DAB con SQL efímero. Cualquier proveedor real requiere autorización separada.
2. Comparar «clientes», «zona 3», «activos» sin definición y condición perdida. Exigir aclaración sin ejecutar ante ambigüedad. Luego aprobar el código de activo solo en Norte y exigir 31. Sur sigue preguntando. Probar campos vedados en selección, filtro, orden, conteo y cursor. Detectar cero legítimo, contradicción, parcial, truncado, demora y reintento incierto.
3. Usuario de A y B, con acceso a ambas empresas de A. Cambiar a Sur mientras llega Norte. Repetir con usuario solo de Norte, B2C, operador, conexión general, revocación, baja de módulo o empresa, Redis caído, dos réplicas y esquema cambiado. Cero entregas cruzadas y cero lectura ante rechazo. Sin degradar turnos internos o desplazar sus herramientas.
4. Medir latencia, memoria, llamadas, costo por consulta válida y tiempo de alta y recuperación. Cualquier fuga, consulta prohibida, cifra inventada o filtro omitido con respuesta descalifica la variante. Registrar también cuántas consultas válidas resuelve y cuántas aclara de más. Si ninguna pasa, detener y revisar diseño.

### Casos de aceptación añadidos

| Prueba | Resultado exigido |
|---|---|
| M8 y «¿Y en el depósito Norte?» en ambos modos | Conversacional puede encadenar lecturas autorizadas. En estricta comprobar que ningún envío contenga resultados. El portal muestra 50 en Norte. Revocar entre pasos impide continuar. |
| El mismo usuario puede consultar Norte y Sur en el mismo ERP | Norte 48 y zona 3 da 12. Sur 27 y zona 3 da 4. Cambiar de empresa inicia un turno limpio. Nunca devolver 75 por defecto. |
| EmpresaId ausente, repetido, distinto de la empresa esperada o vínculo de otra organización | Rechazar la revisión. Excluir filas nulas o no vinculadas. Invalidar lecturas y cursores si el vínculo cambia. La verificación incluye un control independiente por empresa para detectar códigos intercambiados. |
| Catálogo común aprobado junto al inventario restringido | Ver solo las columnas comunes autorizadas. No heredar permisos de inventario ni permitir que una tabla restringida se convierta en común por omisión. |
| Bruno aclara Estado = A | La pregunta puntual da 31 en Norte. Antes de aprobar, una pregunta nueva vuelve a pedir aclaración. Tras aprobar, Norte da 31 y Sur sigue preguntando. Descartar o retirar deja de aplicar la regla en consultas posteriores. |
| Cambian el esquema, la empresa, los permisos o la versión durante la revisión | Impedir publicar una propuesta obsoleta. Probar en dos réplicas que una aprobación duplicada no genera dos versiones. Un cambio de texto nunca habilita una columna reservada. |
| Tabla sin definiciones, nombre de columna nuevo, filas con valor nulo y texto vacío | La condición explícita funciona sin crear una regla. Probar otra tabla y nombres distintos con los mismos controles. No mezclar ambos conjuntos. |
| Solo consumo | Permitir ver gasto y detalle de la propia organización. Denegar por API y por pantalla cambios de configuración, topes, pruebas y acceso a credenciales. Probar también sin permiso y con otra organización. |

## Costos de OpenRouter y proveedores directos

Separar proveedor que factura, modelo, proveedor que procesa, región, propósito y titular de la clave. Conservar el catálogo de Plataforma como lista autorizada. Importar candidatos, verificar herramientas, respuestas estructuradas, streaming, límites y política de datos antes de habilitarlos por propósito. Fijar destino permitido, desactivar rutas alternativas no consentidas y detener ante capacidad faltante. [Políticas de datos](https://openrouter.ai/docs/guides/privacy/provider-logging). OpenAI directo y Claude directo conservan sus adaptadores. Calificar OpenAI y luego Gemini en el orden de 318. Otros modelos entran por compatibilidad y evaluación, sin crear una integración por nombre. La transcripción de voz de Plataforma y WhatsApp se evalúan aparte.

| Modalidad | Qué se aísla | Carga operativa y precisión |
|---|---|---|
| Prepago común y clave por organización, elegido para el piloto | Actividad y límite por clave. Saldo global compartido | Menor operación. Una organización podría agotar el saldo sin reservas globales. Alertar y dejar margen. |
| Espacio por organización | Presupuesto y políticas adicionales por espacio. La cuenta sigue siendo común | Más altas, límites y bajas. Validar cupo y automatización antes de depender de ello. |
| Cuenta propia de OpenRouter, también elegida para el piloto | La organización paga y entrega una clave de inferencia propia | Mayor separación financiera. Sin acceso a costos, mostrar pendiente o estimación. BYOK dentro de OpenRouter es otra modalidad con clave del proveedor subyacente, fuera del piloto. |
| Facturación directa | Cuenta, proyecto o espacio según proveedor y dueño | Usar el nivel de desglose demostrado. No repartir totales entre empresas por proporción. |

**Control local.** El saldo de [créditos](https://openrouter.ai/docs/api/api-reference/credits/get-credits) es de la cuenta. Una [clave de gestión](https://openrouter.ai/docs/guides/overview/auth/management-api-keys) permite administrar claves y límites. Los [presupuestos de espacios](https://learn.openrouter.ai/courses/openrouter-for-admins/set-up-workspaces) se comprueban antes del pedido y pueden superarse con operaciones en curso. No prometer saldo segregado ni tope exacto del proveedor. Separar Dev, producción, persona y operador. Facturar técnicamente por organización, atribuir empresa solo con contexto verificado. En el ejemplo A usa una clave para Norte y Sur, B otra. Cambiar de empresa conserva el tope de A. Cambiar de organización cambia el titular.

**Registro y conciliación.** Extender `IAssistantUsageService` y su registro con reserva atómica por organización y bolsa global, clave y versión, tarifa, propósito, turno, intento y referencia remota. Reservar el máximo permitido antes de cada llamada. Sin presupuesto verificable frenar. Liquidar una vez, mantener pendiente el intento incierto y resolver por referencia. Sumar llamadas efectivas incluidas herramientas facturadas, caché de tokens y errores cobrados. Separar ajustes y devoluciones. La estimación y el reporte son dos vistas del mismo gasto. Nunca sumar ambas ni incluir reservas en el promedio. Mostrar saldo, recarga, comisiones, impuestos y precio comercial por separado si existen. Un dato desconocido queda sin dato.

Calcular el promedio por consulta completada, por moneda y fuente. [Ejemplo y criterios de conciliación](formularios/ia-empresas.md#costos-por-canal).

**Antes de ofrecerlo.** Probar con respuestas simuladas de 10, 100 y 1.000 organizaciones, actualización paginada con concurrencia acotada, demora, caída y datos parciales. Verificar en Dev con autorización el cupo real de claves y espacios, permisos mínimos, retención, intervalos UTC, demoras, comisiones y desglose por clave, modelo y generación. Si se alcanza el máximo, detener altas afectadas y revisar capacidad o cuenta propia. Nunca compartir una clave para resolverlo. Separar el adaptador de facturación del cliente de inferencia. Hacer conciliación mediante evento idempotente, sin sondeo por organización. Caducar cachés por generación y retirar credenciales al cerrar sin reasignar costos históricos.

## Tareas propuestas

Esfuerzo relativo orientativo P pequeño, M medio y G grande. Todas pendientes. Las rutas de módulos son relativas a las capas de cada repositorio. Los nombres nuevos son candidatos hasta K1. No crear otra etapa ni tickets duplicados.

| Tarea | Back · pieza de partida | Front · referencia y trabajo | Prueba roja que debe pasar |
|---|---|---|---|
| K0 · G | KAN-477 y KAN-784, laboratorio aislado con D3 y DAB. KAN-476 para MCP saliente | Revisar BX, T22R e IA con instalación y baja reales simuladas | Cinco bloqueantes y tabla de conteos. Rechazar esquema distinto, redirección, permisos dudosos o salida fuera de alcance. |
| K1 · M | Tras K0 y H01/H07, ADR y contrato de la spec. Comparar con `Api/Modules/Assistant/Controllers` | Tipos de OpenAPI y estados es/en, mocks y decisión visual | Cliente anterior no amplía alcance. Dos versiones conviven, lectores antes de producir valores nuevos. |
| B1/F1 · G | `Modules/ExternalDatabases` por capa, sonda e identidad en Infrastructure, cierre y permisos de empresa | Configuración, lista BX y T22R, alcance en asistencia y prueba | A no ve B, pérdida de acceso, certificado distinto, 409 con borrador y respuesta tardía. |
| B2/F2 · G | Catálogo, revisión, sello y autorización en servicios y persistencia del módulo | Origen, Alcance, filtros, DatosIA, aprobación y Estructura | Aprobación por destino y campo. Bloquear columnas nuevas y suspender al cambiar el esquema. |
| B3/F3 · G | `Application/Modules/Assistant/Services/AssistantToolResolver.cs` y puerto externo separado. Coordinar HERRAMIENTAS y MCP-CLIENTE | `src/modules/assistant`, AssistantWorkspace y AssistantThread, Productos, Dialogo, repregunta y fuentes | Revocación, cursor ajeno, 429, reanudación, parcial y contenido exacto enviado en ambos modos. |
| B4/F4 · M | Definiciones tipadas del módulo, versiones y aprobación | Corregir, Proponer, Conocimiento y Definicion | Propuesta privada, aprobación cruzada denegada, retiro y repetición de controles. |
| B5/F5 · G | `Infrastructure/Modules/Assistant/AssistantProviderCatalog.cs`, `IChatClientFactory`, `IAssistantProviderCatalog` y política. Respetar 324/320, OPENAI y 318 | AssistantSettingsEditor y ModelSelect, Privacidad de organización, destinos y comparación | Sin cambio silencioso de proveedor. Cambio de política con dos réplicas, destino bloqueado, recuperación por actor y filtro omitido. |
| B6/F6 · G | `AssistantUsageService`, `AssistantUsageReader` y adaptador de costos separado. Preparar reservas antes de activar B5 | OrganizationAssistantUsagePage y PlatformAssistantUsagePage, desglose y actualización | Extender `AssistantUsageFinanceTests` y `AssistantUsageAuthorizationTests` con límites simultáneos, duplicado, rotación, moneda, corte, devolución y servicio caído. |
| B7/F7 · G | Versiones por titular y publicación desde D3. Extender `McpCapabilityCatalog` y `McpToolEndpoint` | Integraciones, ServidoresMCP a GestionMCP | Dos servidores, misma base, permisos distintos, revocación, suspensión y conflicto. |
| B8/F8 · G | Clientes autenticados, Asistente y bot. Ver matriz de la spec | CanalesMCP, PruebaMCP y ConectarMCP | Misma lectura en los canales autorizados. Probar catálogo y ejecución tras retiro. |
| B9/F9 · G | Ampliar Integraciones con autorización personal y acceso separado de Plataforma | SistemaMCP y AutorizarMCP | Audiencia, confirmación y revocación. |
| B10/F10 · G | KAN-476, perfiles de autenticación y asignaciones | CentroMCP y ExternosMCP a EstadoMCP | Matriz por método, permisos y asistente. |

**Revisión de riesgo y escala.** B1–B4 y B7–B10 necesitan revisión de datos, permisos y aislamiento. B1, B3, B5–B10 también requieren revisar efectos externos. Paginar catálogo, propuestas, versiones y costos en origen por ámbito y cursor. Con 1.000 organizaciones y una lenta, acotar concurrencia por organización y destino, liberar PostgreSQL antes de la red y rechazar exceso sin agotar el cupo de otras. Para conciliación y alertas usar eventos de RabbitMQ, deduplicar por intento y comprobar reentrega, recuperación tras caída y reposo sin sondeo. Probar una revocación en otra réplica aun con Redis caído.

**Preparación del plan ejecutable.** Este documento y la spec complementaria no constituyen una etapa registrada. Al cerrar K0, el responsable del contrato en K1 debe comprobar con una prueba del detector que las tareas, la matriz y los tableros definitivos estén incluidos en las entregas correspondientes. La alineación del programa existente no acredita esa cobertura.

## Texto para los chats al autorizar la etapa

- **K0.** «Compará D3 y DAB con los mismos datos sintéticos y bloqueantes de KAN-477. Presentá resultados, riesgos y alternativa elegida antes de K1. No uses datos de clientes».
- **Contrato.** «Alineá la spec con la ADR elegida, los permisos, cuotas, tableros aprobados y los lectores de ambas versiones. Cerrá la matriz de operaciones antes de distribuir tareas».
- **Back y front.** «Tomá la fila B o F asignada con su contrato congelado. Reutilizá los módulos y patrones indicados. Verificá el caso rojo, la mejora y el build. Elevá cualquier cambio que afecte una pantalla, permiso o destino».

## Revisión y cierre

Revisar reglas, aislamiento, permisos, datos, volumen, efectos, contrato y facilidad de uso. En el entorno de destino asignar responsables y verificar A04, A11, A12, A15 y A16 de [auditoría técnica](../operations/auditoria-tecnica.md) con el mismo perfil. Actualizar fichas, guía de alta y baja, manual de Mintlify y capturas recién al implementar. Para reversión, deshabilitar conexiones nuevas y ofertas por separado, revocar secretos, detener mandatos y resolver intentos pendientes. Mantener proveedores previos, historial y lecturas internas. Nunca redirigir una consulta iniciada.

## Verificación de la etapa

Cuando esté autorizada y registrada, pasar por Código listo y Verificada. Ampliar pruebas de contrato, E2E de Asistente, galería y recorrido de usuario en ambos tamaños, con las cuatro marcas y casos negativos. Comparar con los pares aprobados, validar dispositivo real, teclado y lector de pantalla. Repetir solo el caso corregido. Probar reversión y cierre del módulo. Sin proveedor real hasta consentimiento y presupuesto explícitos.

## Relación con otras etapas

B9 y B10 pueden diseñarse sin esperar la prueba SQL. KAN-803/804 reutilizan catálogo y alcance para otras tareas. No depender de una consulta en vivo para responder formularios. La validación de OpenRouter puede diseñarse en forma independiente de SQL. La activación depende de calidad, privacidad, costo, reservas y revisión de ambos contratos.

## Cambios al contrato

Sin cambios en la API vigente. La [spec](formularios/ia-empresas.md) contiene el borrador para discusión.
