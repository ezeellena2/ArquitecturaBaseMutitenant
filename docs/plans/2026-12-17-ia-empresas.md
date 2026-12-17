# IA por empresa · Plan de diseño y prueba de SQL Server y OpenRouter

**Estado:** insumo · se retira cuando las decisiones se incorporen a las ADR, K1 y las entregas de proveedores y consumo, o se descarte el piloto. Segunda pasada de diseño del 17/12/2026. Sin implementación ni autorización para conectar datos reales.

[Spec y matriz de permisos](formularios/ia-empresas.md) · [Diseños del front](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/tree/b29c101fe49e24dd003e2ee2de6d7cdaf265f959/docs/design/estudio/IA-Empresas) · [Definiciones previas de SQL](2026-12-07-bases-externas-por-tunel.md) · [Traspaso 22](2026-12-16-traspaso-22.md).

## Para decidir

**Recomendación.** Mantener el constructor declarativo D3 como contrato común. Probar primero el mismo conjunto de lecturas con SQL parametrizado como control y con DAB junto al SQL Server del cliente como candidato. DAB puede ahorrar trabajo de exposición de datos. Para justificar otro componente tiene que simplificar instalación, permisos y operación en ambos modos de túnel. Elegir un solo camino de producción después de K0. Una persona no debería tener que programar una consulta ni editar JSON.

| Tema | Propuesta abierta | Qué cambia la decisión |
|---|---|---|
| Dónde ejecutar DAB | Probar cerca de SQL, con instalación guiada, SQL local y salida por túnel autenticado. Comparar con ejecución administrada y con el lector D3 directo. | Si requiere intervención por tabla, no se puede actualizar con seguridad o no preserva el aislamiento, preferir D3 directo. |
| Empresa y acceso | Predeterminar empresa activa. Permitir alcance general por elección y aprobación explícitas como contempla KAN-784. Restricción obligatoria de filas antes de filtrar, contar u ordenar. | Una base compartida sin partición verificable solo puede ofrecer vistas comunes expresamente aprobadas. |
| Aprendizaje | Una aclaración vale para la pregunta. Ofrecer proponer una definición sin filas ni chat, revisada por quien administra la lectura. | Si no hay responsable de revisión, solo carga manual por administración. |
| Costos | Prepago de Plataforma sin recarga automática, clave por organización y tope local. Admitir cuenta propia según política. Separar texto, voz y canal. | Si no se puede atribuir el costo con certeza, mostrar solo la estimación y el nivel de detalle disponible. |
| Permisos de uso | Conservar `assistant.configure` para Uso en el piloto. «Solo consumo» explora un permiso nuevo. Ensayo sintético de configuración separado de consultar datos. | Habilitar lectura financiera independiente requiere acuerdo sobre quién ve el detalle y actualizar la matriz. |

La fila desplazable de Origen, Columnas, Filtros y Revisión es la elección del usuario para la maqueta. El resto de las variantes nuevas queda para evaluar. Las decisiones ya aprobadas, incluidas las dos modalidades de túnel y el orden de calificación de proveedores, se conservan.

## Qué sabemos

- En [la prueba de Base, líneas 38–48](https://github.com/ezeellena2/ArquitecturaBase/blob/ec6b1c96f/docs/reviews/2026-12-16-prueba-sql-mcp.md#L38-L48), «clientes» y «clientes activos» llegaron con argumentos idénticos. El total era válido para otra pregunta. Ocultar metadatos manteniendo permisos tampoco protegió las columnas. En [el laboratorio del 17, líneas 130–140](https://github.com/ezeellena2/ArquitecturaBase/blob/ec6b1c96f/docs/reviews/2026-12-16-prueba-sql-mcp.md#L130-L140), cuatro conteos sintéticos coincidieron con el control en una ronda con un adaptador de intención acotada. Una vista proyectada resolvió una falla de descubrimiento con permisos parciales. El resultado no prueba generalización ni transporte multitenant.
- [El ensayo usó DAB 2.1.7 por stdio](https://github.com/ezeellena2/ArquitecturaBase/blob/ec6b1c96f/docs/reviews/2026-12-16-prueba-sql-mcp.md#L66). [MCP entrante](../features/mcp.md) publica capacidades propias mediante [McpToolEndpoint](../../src/ArquitecturaBaseMultitenant.Api/Modules/Integrations/Mcp/McpToolEndpoint.cs). [ADR 0079](../decisions/0079-conexiones-mcp-salientes-del-asistente.md) aún requiere cliente saliente, HTTPS público validado y Streamable HTTP sin estado. No hay compatibilidad probada con ese transporte ni con los esquemas de las tres herramientas. KAN-476 es independiente de KAN-341.
- [AssistantToolResolver, línea 16](../../src/ArquitecturaBaseMultitenant.Application/Modules/Assistant/Services/AssistantToolResolver.cs#L16) abre el ámbito de lectura interno. Liberarlo antes de cualquier red externa. Reutilizar autorización, turno, presupuesto, auditoría y presentación. Nunca registrar el lector remoto dentro de la transacción interna.
- [El enum](../../src/ArquitecturaBaseMultitenant.Application/Modules/Assistant/Models/AssistantProvider.cs#L7) incluye OpenAI y Anthropic. [El catálogo actual](../../src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/AssistantProviderCatalog.cs#L12) parte de Anthropic. La presencia del enum o la voz no certifican el chat. [Uso de Organización](../../src/ArquitecturaBaseMultitenant.Api/Modules/Assistant/Controllers/OrganizationAssistantUsageController.cs#L20) y [Uso de Plataforma](../../src/ArquitecturaBaseMultitenant.Api/Modules/Assistant/Controllers/PlatformAssistantUsageController.cs#L20) ya tienen autoridades distintas. No trasladar la identidad única de una instalación de Base a un servidor que atiende a muchas organizaciones.

## Forma de trabajo y contrato

```mermaid
flowchart TD
  A[Administración verifica conexión y descubre metadatos] --> B[Aprueba lectura y versión]
  B --> C[Inicio resuelve empresa y catálogo autorizado]
  C --> D[Modelo propone lista, conteo o aclaración]
  D --> E{Intención y filtros verificables}
  E -->|Falta un criterio| F[Preguntar o detener sin leer]
  E -->|Sí| G[Servidor impone permisos, partición y límites]
  G --> H[Una tanda remota fuera de PostgreSQL]
  H --> I[DAB o lector D3 en evaluación]
  I --> J[SQL Server de solo lectura]
  J --> K[Validar respuesta y reautorizar]
  K --> L[Portal muestra resultado, fuente, filtros y hora]
```

Descubrimiento administrativo previo con acceso a metadatos SQL restringido. Generar una configuración candidata por conexión y revisión, sin secretos en archivos del repositorio. Para DAB comprobar `initialize`, `tools/list`, `describe_entities`, `read_records` y únicamente el conteo de `aggregate_records`. Validar esquemas reales de entrada y salida contra la [referencia de Microsoft](https://learn.microsoft.com/en-us/azure/data-api-builder/mcp/data-manipulation-language-tools). Traducir internamente las condiciones tipadas. El modelo nunca arma SQL, OData, direcciones, nombres físicos ni credenciales. Desactivar escritura, procedimientos y superficies innecesarias. Si faltan garantías de conteo, rechazarlo. No contar páginas.

Una tanda decidida antes de ver resultados. No descubrir y luego elegir herramientas según esa respuesta en el mismo turno. Excluir lecturas internas sensibles y propuestas incompatibles en ambos órdenes, al reanudar y al cambiar de canal. Tratar catálogo, filas y errores como contenido no confiable. Sin retorno de filas al modelo. Si se usa MCP, aplicar además módulo apagado por defecto, `mcp.manage` para administrar la conexión MCP, intersección de ambos alcances y sello `SchemaSha256`. No exponer simultáneamente el servidor DAB genérico como vía para eludir la lectura.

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

## Costos de OpenRouter y proveedores directos

Separar proveedor que factura, modelo, proveedor que procesa, región, propósito y titular de la clave. Conservar el catálogo de Plataforma como lista autorizada. Importar candidatos, verificar herramientas, respuestas estructuradas, streaming, límites y política de datos antes de habilitarlos por propósito. Fijar destino permitido, desactivar rutas alternativas no consentidas y detener ante capacidad faltante. [Políticas de datos](https://openrouter.ai/docs/guides/privacy/provider-logging). OpenAI directo y Claude directo conservan sus adaptadores. Calificar OpenAI y luego Gemini en el orden de 318. Otros modelos entran por compatibilidad y evaluación, sin crear una integración por nombre. La transcripción de voz de Plataforma y WhatsApp se evalúan aparte.

| Modalidad | Qué se aísla | Carga operativa y precisión |
|---|---|---|
| Prepago común y clave por organización, recomendado para el piloto | Actividad y límite por clave. Saldo global compartido | Menor operación. Una organización podría agotar el saldo sin reservas globales. Alertar y dejar margen. |
| Espacio por organización | Presupuesto y políticas adicionales por espacio. La cuenta sigue siendo común | Más altas, límites y bajas. Validar cupo y automatización antes de depender de ello. |
| Cuenta propia de OpenRouter | La organización paga y entrega una clave de inferencia propia | Mayor separación financiera. Sin acceso a costos, mostrar pendiente o estimación. BYOK dentro de OpenRouter es otra modalidad con clave del proveedor subyacente, fuera del piloto. |
| Facturación directa | Cuenta, proyecto o espacio según proveedor y dueño | Usar el nivel de desglose demostrado. No repartir totales entre empresas por proporción. |

**Control local.** El saldo de [créditos](https://openrouter.ai/docs/api/api-reference/credits/get-credits) es de la cuenta. Una [clave de gestión](https://openrouter.ai/docs/guides/overview/auth/management-api-keys) permite administrar claves y límites. Los [presupuestos de espacios](https://learn.openrouter.ai/courses/openrouter-for-admins/set-up-workspaces) se comprueban antes del pedido y pueden superarse con operaciones en curso. No prometer saldo segregado ni tope exacto del proveedor. Separar Dev, producción, persona y operador. Facturar técnicamente por organización, atribuir empresa solo con contexto verificado. En el ejemplo A usa una clave para Norte y Sur, B otra. Cambiar de empresa conserva el tope de A. Cambiar de organización cambia el titular.

**Registro y conciliación.** Extender `IAssistantUsageService` y su registro con reserva atómica por organización y bolsa global, clave y versión, tarifa, propósito, turno, intento y referencia remota. Reservar el máximo permitido antes de cada llamada. Sin presupuesto verificable frenar. Liquidar una vez, mantener pendiente el intento incierto y resolver por referencia. Sumar llamadas efectivas incluidas herramientas facturadas, caché de tokens y errores cobrados. Separar ajustes y devoluciones. La estimación y el reporte son dos vistas del mismo gasto. Nunca sumar ambas ni incluir reservas en el promedio. Mostrar saldo, recarga, comisiones, impuestos y precio comercial por separado si existen. Un dato desconocido queda sin dato.

Promedio técnico por consulta completada = importes atribuibles a los turnos completados de la cohorte / cantidad de turnos distintos de esa misma cohorte, por moneda, fuente, propósito y período. Con 120 consultas completas y USD 48,00 estimados, el promedio estimado da USD 0,40. Si el proveedor informa USD 47,80 para toda la clave, mostrar la diferencia de −USD 0,20 solo cuando coinciden cortes, alcance y conceptos. No inventar un costo reportado por turno. Mostrar gastos de fallos aparte, zona local junto al corte UTC y fecha del último éxito. Si falta cobertura, marcar parcial. Comparar modelos con la misma batería y volumen proyectado, separado de promedios observados.

**Antes de ofrecerlo.** Probar con respuestas simuladas de 10, 100 y 1.000 organizaciones, actualización paginada con concurrencia acotada, demora, caída y datos parciales. Verificar en Dev con autorización el cupo real de claves y espacios, permisos mínimos, retención, intervalos UTC, demoras, comisiones y desglose por clave, modelo y generación. Si se alcanza el máximo, detener altas afectadas y revisar capacidad o cuenta propia. Nunca compartir una clave para resolverlo. Separar el adaptador de facturación del cliente de inferencia. Hacer conciliación mediante evento idempotente, sin sondeo por organización. Caducar cachés por generación y retirar credenciales al cerrar sin reasignar costos históricos.

## Tareas propuestas

Esfuerzo relativo orientativo P pequeño, M medio y G grande. Todas pendientes. Las rutas de módulos son relativas a las capas de cada repositorio. Los nombres nuevos son candidatos hasta K1. No crear otra etapa ni tickets duplicados.

| Tarea | Back · pieza de partida | Front · referencia y trabajo | Prueba roja que debe pasar |
|---|---|---|---|
| K0 · G | KAN-477 y KAN-784, laboratorio aislado con D3 y DAB. KAN-476 para MCP saliente | Revisar BX, T22R e IA con instalación y baja reales simuladas | Cinco bloqueantes y tabla de conteos. Rechazar esquema distinto, redirección, permisos dudosos o salida fuera de alcance. |
| K1 · M | Tras K0 y H01/H07, ADR y contrato de la spec. Comparar con `Api/Modules/Assistant/Controllers` | Tipos de OpenAPI y estados es/en, mocks y decisión visual | Cliente anterior no amplía alcance. Dos versiones conviven, lectores antes de producir valores nuevos. |
| B1/F1 · G | `Modules/ExternalDatabases` por capa, sonda e identidad en Infrastructure, cierre y permisos de empresa | Configuración, lista BX y T22R, alcance en asistencia y prueba | A no ve B, pérdida de acceso, certificado distinto, 409 con borrador y respuesta tardía. |
| B2/F2 · G | Catálogo, revisión, sello y autorización en servicios y persistencia del módulo | Origen a Estructura, filtros y aprobación | Objeto nuevo excluido, campo eliminado, condición obligatoria, filtro por columna reservada y aprobación concurrente. |
| B3/F3 · G | `Application/Modules/Assistant/Services/AssistantToolResolver.cs` y puerto externo separado. Coordinar HERRAMIENTAS y MCP-CLIENTE | `src/modules/assistant`, AssistantWorkspace y AssistantThread, lista y aclaración | Orden de llamadas, revocación, cursor ajeno, 429, reanudación, parcial y ausencia de filas en el proveedor. |
| B4/F4 · M | Definiciones tipadas del módulo, versiones y aprobación | Corregir y Conocimiento | Propuesta privada, aprobación cruzada denegada, retiro y repetición de controles. |
| B5/F5 · G | `Infrastructure/Modules/Assistant/AssistantProviderCatalog.cs`, `IChatClientFactory`, `IAssistantProviderCatalog` y política. Respetar 324/320, OPENAI y 318 | AssistantSettingsEditor y ModelSelect, destinos y comparación | Sin cambio silencioso de proveedor. Clave incompatible, destino bloqueado, recuperación por actor y fallo de filtro. |
| B6/F6 · G | `AssistantUsageService`, `AssistantUsageReader` y adaptador de costos separado. Preparar reservas antes de activar B5 | OrganizationAssistantUsagePage y PlatformAssistantUsagePage, desglose y actualización | Extender `AssistantUsageFinanceTests` y `AssistantUsageAuthorizationTests` con límites simultáneos, duplicado, rotación, moneda, corte, devolución y servicio caído. |

## Texto para los chats al autorizar la etapa

- **K0.** «Compará D3 y DAB con los mismos datos sintéticos y bloqueantes de KAN-477. Presentá resultados, riesgos y alternativa elegida antes de K1. No uses datos de clientes».
- **Contrato.** «Alineá la spec con la ADR elegida, los permisos, cuotas, tableros aprobados y los lectores de ambas versiones. Cerrá la matriz de operaciones antes de distribuir tareas».
- **Back y front.** «Tomá la fila B o F asignada con su contrato congelado. Reutilizá los módulos y patrones indicados. Verificá el caso rojo, la mejora y el build. Elevá cualquier cambio que afecte una pantalla, permiso o destino».

## Revisión y cierre

Revisar reglas, aislamiento, permisos, datos, volumen, efectos, contrato y facilidad de uso. En el entorno de destino asignar responsables y verificar A04, A11, A12, A15 y A16 de [auditoría técnica](../operations/auditoria-tecnica.md) con el mismo perfil. Actualizar fichas, guía de alta y baja, manual de Mintlify y capturas recién al implementar. Para reversión, deshabilitar conexiones nuevas y ofertas por separado, revocar secretos, detener mandatos y resolver intentos pendientes. Mantener proveedores previos, historial y lecturas internas. Nunca redirigir una consulta iniciada.

## Verificación de la etapa

Cuando esté autorizada y registrada, pasar por Código listo y Verificada. Ampliar pruebas de contrato, E2E de Asistente, galería y recorrido de usuario en ambos tamaños, con las cuatro marcas y casos negativos. Comparar con los pares aprobados, validar dispositivo real, teclado y lector de pantalla. Repetir solo el caso corregido. Probar reversión y cierre del módulo. Sin proveedor real hasta consentimiento y presupuesto explícitos.

## Relación con otras etapas

KAN-803/804 reutilizan catálogo y alcance para otras tareas. No depender de una consulta en vivo para responder formularios. La validación de OpenRouter puede diseñarse en forma independiente de SQL. La activación depende de calidad, privacidad, costo, reservas y revisión de ambos contratos.

## Cambios al contrato

Ninguno aplicado. La [spec](formularios/ia-empresas.md) contiene el borrador para discusión.
