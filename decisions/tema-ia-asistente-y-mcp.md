---
title: "IA, asistente y MCP"
sidebarTitle: "Todas las de este tema"
icon: "list"
description: "Qué puede hacer la IA, cuánto cuesta y quién confirma."
---

- **[El asistente](/decisions/0048-asistente)** (0048, enmendada). Un chat con IA en el inicio de los tres lados, como módulo quitable, que responde en nombre de quien pregunta, con `IChatClient` y el SDK de Anthropic. Las conversaciones son privadas y vencen a los 30 días.
- **[Costos de la IA](/decisions/0051-precision-tecnica-de-costos-ia)** (0051). Los costos de IA no se redondean por llamada: las tarifas por millón llevan seis decimales, y los costos y las reservas, doce. Vale solo para las estimaciones de IA; el contrato HTTP no cambia.
- **[Respuestas redactadas](/decisions/0054-respuestas-redactadas-por-el-asistente)** (0054, enmendada). El asistente de WhatsApp redacta sus respuestas dentro de límites: solo hechos que cargó la organización, sin enlaces, teléfonos, precios ni compromisos que no estén cargados. Lo que no sabe lo deriva a una persona y lo anota.
- **[Audios a texto](/decisions/0055-transcripcion-de-audios)** (0055, enmendada). Los audios se transcriben con OpenAI (`gpt-4o-mini-transcribe`) detrás del puerto `ISpeechTranscriber` del núcleo, y el costo entra en el tope de IA de la organización.
- **[Leer documentos](/decisions/0056-lectura-de-documentos-con-ia)** (0056, enmendada). La IA lee las fotos, los PDF y los archivos de Word y Excel que llegan por WhatsApp para proponer un formulario prellenado. Las validaciones son fijas, sin IA, y siempre confirma una persona.
- **[La IA propone](/decisions/0057-la-ia-propone-y-una-persona-crea)** (0057, enmendada). La IA propone formularios y catálogos, y una persona los crea con un botón. La IA nunca publica, activa ni cambia lo que existe.
- **[Reglas de toda la IA](/decisions/0064-reglas-de-toda-la-ia)** (0064, enmendada). Reglas de toda la IA con varias copias y organizaciones: el cupo vuelve solo si el pedido no llegó al proveedor, sin cupo no se lee el archivo y cada falla del proveedor tiene su código.
- **[Acciones del asistente](/decisions/0068-acciones-del-asistente)** (0068, enmendada, programada: parcial). La IA prepara una acción que declara el área y una persona la confirma: lo delicado, en la pantalla de siempre; lo simple, con un botón en el chat (sin programar). Por MCP, una credencial autorizada guarda directo.
- **[Un núcleo, tres canales](/decisions/0074-ia-integral-reportes-y-mcp)** (0074, enmendada, programada: parcial). Un solo núcleo para tres canales: la web, el asistente y el servidor MCP usan el catálogo de capacidades de cada área (lecturas, reportes sin SQL libre y acciones). Las credenciales de integración llevan roles y vencen. Los operadores van a poder preguntar por WhatsApp y MCP, solo consultas (sin programar).
- **[Conexiones MCP salientes](/decisions/0079-conexiones-mcp-salientes-del-asistente)** (0079, programada: no). El asistente se conecta a servidores MCP externos con el módulo quitable `mcp-client`, que administra la organización: solo `https://` públicos, definiciones selladas y sin mezclar en el mismo turno datos internos sensibles.
