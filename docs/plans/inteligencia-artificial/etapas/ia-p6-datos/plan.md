# P6 · Conectores, consultas y MCP personalizados

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · propuesta sin autorización de implementación. [Plan maestro](../../plan-maestro.md).

**Spec:** [P6 · contrato y escenarios](spec.md)

Conectar una base, preguntar y publicar herramientas por alcance sin programar. Alcance original · IA-09, IA-10 e IA-11 · B1/F1, B2/F2, B3/F3, B4/F4, B7/F7, B8/F8 y A5.

## Forma de trabajo

Tras autorización, contrato primero y luego back y front en paralelo. Seguir las cinco fases de [conducción](../../../../guides/conducir-una-etapa.md) y los dos hitos del maestro. Cada tarea lleva test dirigido y build del repo afectado. Referencias de partida · AssistantToolResolver y AssistantThread.

## Contrato

**Aceptación T23 · 28/12/2026.** Extender datos y definiciones con dos operadores de permisos distintos, baja a mitad del turno, versión de consulta obsoleta y acceso cruzado por resumen. Misma fuente semántica para reporte y Asistente.

Aplicar el [contrato transversal de identidad por canal](../ia-p1-capacidades/spec-parte-identidad.md) en la tarea «Concesiones».

Aplicar [un motor de preguntas, varios canales](../../plan-maestro.md#un-motor-de-preguntas-varios-canales). Ver la tarea Composición y el alcance específico de la spec. Se conserva la funcionalidad del área con el panel cerrado o el módulo apagado.

Aplicar el [contrato de la spec](spec.md#contrato-) y el [contrato común](../../plan-maestro.md#contrato-común). En K1 cotejar rutas, cuerpos, errores, cuotas, permisos, versiones y estados del front con OpenAPI. Mantener el comportamiento anterior hasta habilitar la capacidad.

## Tareas

| ID | Responsable | Trabajo y prueba de aceptación | Estado |
|---|---|---|---|
| K0 | Contrato | Verificar KAN-477, KAN-784, ADR y K0 del motor, K1 del módulo quitable, H01, permisos de empresa y modalidad de P2. Revisar que los ejemplos comerciales no definan lógica fija del producto. | Pendiente |
| K1 | Contrato y diseño | Separar descubrir, autorizar, consultar y publicar. Contrastar con los controles independientes de la spec y McpCapabilityCatalogTests. Probar el mismo identificador en dos empresas, omisión de filtro y cursor revocado. Fijar el contrato, la matriz y las diferencias de diseño antes de dividir tareas. | Pendiente |
| Conexión | Back y front B1/F1 | En Modules/ExternalDatabases por capa y pantalla EnlaceBDMCP implementar asistentes de instalación, sonda, rotación y baja. Probar permiso excesivo, identidad distinta, 409 con borrador, pérdida de túnel y recuperación sin fuga. | Pendiente |
| Permisos | Back y front B2/F2 | En catálogo y PermisosBDMCP probar selección amplia y granular, destino, esquema cambiado, empresa sin partición, columna excluida y permiso directo ausente. | Pendiente |
| Consulta | Back y front B3/F3 | En puerto de lectura y AssistantThread ejecutar batería de la spec. Probar límites, cursor ajeno, 429, parcial, repregunta, omisión y contenido exacto enviado en ambos modos. Aislar cupos por titular y destino. | Pendiente |
| Saber | Back y front B4/F4 | En definiciones y Conocimiento probar aclaración puntual, sugerencia limpia, edición, aprobación concurrente, retiro y falta de herencia en Sur. | Pendiente |
| Publicación | Back y front B7/F7 | En McpCapabilityCatalog, McpToolEndpoint y constructor usar proyección explícita. Probar dos publicaciones, mismos nombres, prueba sin acceso real, rol cambiado, borrador conflictivo y revocación sin afectar a la otra. | Pendiente |
| Canales | Back y front B8/F8 | En el servicio de autorización del catálogo y canales probar solo directo, solo MCP, ambos y ninguno. Repetir en Plataforma, WhatsApp, Inicio y cliente externo permitido. Una llamada directa no consume inferencia propia. | Pendiente |
| Motores | Infraestructura y diseño | Repetir P0 y la batería por adaptador PostgreSQL y MySQL. Verificar tipos, comillas, nulos, paginado, aislamiento y baja antes de anunciar compatibilidad. | Pendiente |
| Composición | Lecturas, integraciones y Forms | En AssistantThread y conector ejecutar TO-087 con datos ficticios. Inspeccionar argumentos por paso. Separar consulta a ERP, búsqueda en Mesa externa y nueva propuesta interna. Denegar un campo prohibido incluso si vino de la pantalla. | Pendiente |
| Concesiones | Datos, publicaciones y permisos | Aplicar la autorización de P1 en el lector y en la proyección MCP. Probar misma base con dos empresas, dos publicaciones, permiso directo retirado y un cursor obtenido antes de la revocación. Denegar antes del túnel o descartar la respuesta en vuelo. | Pendiente |
| Cierre | Responsables de área | Actualizar nueva ficha de bases externas, mcp, asistente y manuales de autorización y consulta. Comprobar enlaces, caso «Para probar», manual por acceso y publicación en Mintlify cuando se entregue la funcionalidad. | Pendiente |

## Texto para los chats

**En cada tarea, también al retomarla.** Aplicar [revisión previa y alternativas](../ia-p0-preparacion/spec.md#revisión-previa-por-tarea) para P6. Leer las fichas de las rutas tocadas y vincular la operación con un ejemplo real, su prueba y el control manual que falte. Conservar las decisiones vigentes.

- **Contrato.** «Leé el maestro, ia-p6-datos y sus referencias. Confirmá K0 y K1 del tramo autorizado. Detené solo el tramo sin evidencia o decisión, sin ampliar alcance».
- **Back.** «Aplicá el contrato para el conector, los criterios y las publicaciones. Seguí las filas de back y compartidas. Probá denegación y recuperación en la capa dueña. No uses proveedores reales sin permiso».
- **Front.** «Usá el contrato y las guías datosorg, datosplat, dueno, empleado, mcp, constructor. Cubrí los estados asignados a P6 en ambos anchos, permisos y errores, preservando los tableros aprobados. Probá también la navegación directa.»

## Revisión y cierre

Revisar uso real, entradas hostiles, volumen, reglas y diferencias con la spec. Revisión adversarial de las filas que toquen identidad, permisos, efectos externos, datos o aislamiento. Aplicar [cierre común](../../plan-maestro.md#cierre-y-regresiones). No acreditar un caso pendiente con un doble de proveedor.

## Verificación de la etapa

Comprobar IdPolitica e IdConexion junto a CtxDatos en las guías ia-identidad-escritorio e ia-identidad-telefono. Verificar la denegación con permisos retirados en el caso de esta etapa.

Sumar CtxDatos y CtxOrigen en las guías ia-contexto-escritorio y ia-contexto-telefono del Estudio. Probar volver y quitar referencia sin guardar ni perder filtros. Contrastar interfaz, voz y texto con la misma autorización donde corresponda. Distinguir simulación, experiencia en dispositivo y prueba real.

Conectar una sola vez, contestar sin definiciones, aclarar, aprobar, cambiar de empresa y volver a preguntar. Publicar dos variantes y suspender una con llamada en vuelo. Verificar controles independientes en ambos modos.

Usar en el front scripts/test-e2e-real-assistant.mjs, scripts/recorrido-usuario.mjs y scripts/capturar-etapa.mjs. Incorporar antes el mapeo de ia-p6-datos a las guías y tableros del inventario, sin asumir que el selector ya admite la clave. Galería a 1440, 390 y 320, con revisión intermedia a 768.

## Relación con otras etapas

Conexión tras K0-SQL, ADR y contrato. Consulta usa P1 y P2. El acceso directo no espera la publicación. Solo la exposición de S requiere P5. A5 en Clientes requiere P4 y una operación específica por titular.

## Cambios al contrato

## Para decidir

Recomiendo una URL principal y publicaciones lógicas. Ofrecer alias si el cliente requiere URL por publicación. Confirmar el alcance inicial amplio o granular y la restricción de resultados a portal en estricta antes de habilitar canales.
