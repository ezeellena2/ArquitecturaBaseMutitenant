# Plan maestro de IA, atención y MCP

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · diseño para revisar. No habilita desarrollo, despliegue, conexiones reales ni gasto.

## Finalidad

Una empresa configura su asistente y le asigna herramientas. Una persona puede saludar, preguntar, hacer una gestión o pedir un asesor. Un empleado puede usar funciones propias, consultar un origen externo o proponer una acción desde los canales habilitados. Incorporar un módulo o un MCP compatible amplía el catálogo sin reprogramar la conversación. Plataforma administra sus capacidades en su propio ámbito.

Este índice organiza el [diseño original](ia-empresas/plan.md), la [matriz de permisos](ia-empresas/spec.md) y los anexos de [atención](ia-empresas/spec-parte-atencion.md), [MCP](ia-empresas/spec-parte-mcp.md) y [ejecución](ia-empresas/spec-parte-ejecucion.md). Conservan casos y restricciones. Para repartir trabajo prevalece P0–P7. Rigen las decisiones aprobadas, ADR y orden de la hoja de ruta. Una propuesta de auditoría no cambia una decisión de producto.

## Identidad y permisos por canal

**Plataforma** opera el sistema. Cada **organización** es un cliente y puede tener varias **empresas** independientes. Administrar el servicio no concede acceso al negocio. La misma cuenta puede actuar como Persona o como miembro de una organización. Los operadores de Plataforma usan cuentas exclusivas.

Toda operación en nombre de una persona exige su cuenta registrada, autenticada y autorizada. El canal solo puede restringir los permisos vigentes. Revalidá antes de descubrir, ejecutar y entregar, incluso si la operación ya estaba en curso. Un contacto, un número agendado o una clave de IA no acreditan identidad. Separar consultas públicas, delegación personal e integraciones técnicas.

P1 define el [contrato común](etapas/ia-p1-capacidades/spec-parte-identidad.md). P0 verifica compatibilidad y P2–P7 aplican y prueban sus límites. Recorré el mapa en [escritorio](http://127.0.0.1:4198/?tablero=IA-IdMapa&marca=generico) o [celular](http://127.0.0.1:4198/?tablero=M-IA-IdMapa&marca=generico).

## Ocho entregas con un mismo resultado

| Plan | Spec | Alcance previo | Tareas originales | Resultado comprobable |
|---|---|---|---|---|
| [P0 · Preparación, diseño y pruebas técnicas](etapas/ia-p0-preparacion/plan.md) | [Spec P0](etapas/ia-p0-preparacion/spec.md) | Transversal | K0 y K1 | Separar las decisiones que necesitan evidencia y conservar cada recorrido al unificar pantallas. |
| [P1 · Conversación y catálogo común](etapas/ia-p1-capacidades/plan.md) | [Spec P1](etapas/ia-p1-capacidades/spec.md) | IA-01 y IA-03 | B12/F12, A1 y A5 | Conversar con naturalidad y agregar funciones sin reprogramar el asistente. |
| [P2 · Proveedores, privacidad y consumo](etapas/ia-p2-proveedores/plan.md) | [Spec P2](etapas/ia-p2-proveedores/spec.md) | IA-02 | B5/F5 y B6/F6 | [OpenRouter común de Plataforma y clave opcional por organización](etapas/ia-p2-proveedores/plan.md#openrouter), con privacidad, límites y consumo separados por titular. |
| [P3 · Asistentes y atención humana](etapas/ia-p3-atencion/plan.md) | [Spec P3](etapas/ia-p3-atencion/spec.md) | IA-04 e IA-05 | A1, A2 y A4 | Configurar la atención y pasar de IA a una persona y luego a otra sin perder el hilo. |
| [P4 · Identidad y gestiones guiadas](etapas/ia-p4-gestiones/plan.md) | [Spec P4](etapas/ia-p4-gestiones/spec.md) | IA-06 | A3 y A4 | Completar una gestión y consultar datos propios con identidad comprobada. |
| [P5 · MCP propio, externo y local](etapas/ia-p5-mcp/plan.md) | [Spec P5](etapas/ia-p5-mcp/spec.md) | IA-07 e IA-08 | B9/F9, B10/F10, B11/F11 y A5 | Exponer capacidades propias y conectar otras sin mezclar identidades, canales ni permisos. |
| [P6 · Conectores, consultas y MCP personalizados](etapas/ia-p6-datos/plan.md) | [Spec P6](etapas/ia-p6-datos/spec.md) | IA-09, IA-10 e IA-11 | B1/F1, B2/F2, B3/F3, B4/F4, B7/F7, B8/F8 y A5 | Conectar una base, preguntar y publicar herramientas por alcance sin programar. |
| [P7 · Verificación integral y salida](etapas/ia-p7-integracion/plan.md) | [Spec P7](etapas/ia-p7-integracion/spec.md) | IA-12 | A1–A5 y B1/F1–B12/F12 | Probar el circuito completo con permisos reales, fallos y recuperación antes de habilitarlo. |

Cada fila conserva su objetivo aunque se entregue por partes. P1 define el contrato de A1 y A5, P3 implementa el canal, P5 y P6 prueban las fuentes reales. A4 separa perfil en P3 y gestión en P4. P7 verifica el conjunto. No duplicar tickets ni contar dos veces esas tareas.

Usamos el equivalente documental de OpenSpec del repo. La propuesta y las prioridades viven acá, el diseño y los escenarios en las ocho specs, la ejecución en las tablas de tareas y el cierre en fichas, manual y backlog de verificación. No se crea un segundo árbol de especificaciones. Los nombres nuevos de permisos, DTO y rutas son propuestas hasta K1.

## Orden y dependencias

Respetar el [orden aprobado del traspaso 22](../plan-de-desarrollo.md#orden-aprobado-del-traspaso-22) y las [decisiones 317–324](../traspasos/22/spec.md). P0–P7 son propuestas. Aplicar la [revisión previa por tarea](etapas/ia-p0-preparacion/spec.md#revisión-previa-por-tarea) y la [selección técnica](etapas/ia-p0-preparacion/spec.md#selección-técnica-del-programa). Al aprobar cada etapa, P0 Control registra clave y requisitos, adapta nombres y enlaces y comprueba selección por el coordinador, alineación y conformidad.

1. Tras el cierre local E12–E25, 324, 320 y KAN-667 están integrados. Siguen las mediciones KAN-839/859 y SQL-K0. Revisar diferencias de diseño y K0-OAuth-MCP en forma independiente. P0 registra H01 antes de fijar persistencia, según [E10-H](../almacenamiento/10-almacenamiento-hibrido/plan.md).
2. P1–P5 consumen las entregas aprobadas de 317, 318 y KAN-476. Sus propuestas y sus K1 no condicionan lo ya aprobado. OPENAI y 321 requieren terminar 320. Para las ampliaciones, primer corte propuesto tras K1 de cada parte. P1 con conversación interna y calificación de acciones, P2 con Solo consumo y 318, P3 con ayuda privada y pases. Conservar Anthropic. OpenAI chat precede a Gemini. En paralelo 321 tras KAN-667 y luego 317 en P4, texto y confirmación antes de adjuntos. Revisar KAN-835/838. Dentro de ventana puede avanzarse sin Gemini.
3. KAN-476 utiliza el contrato HERRAMIENTAS que también consume P1. No espera SQL ni todos los modelos. El ingreso técnico sigue vigente. Delegación espera su propio K0. Conectores de N10 se validan individualmente. No anticipar ampliaciones de 0079.
4. En 322, KAN-477 y KAN-784 comparten K0-SQL, ADR y K1. P6 separa conectar, consultar y publicar. La última operación depende de la proyección de P5. Las lecturas sucesivas de datos son una decisión particular. No relajan KAN-476.
5. P7 incorpora pruebas desde cada corte. Habilitación parcial con alcance visible y cierre integral posterior. Una dependencia solo se acredita con el resultado requerido, nunca por aparecer en el plan.

## Contrato compartido de herramientas

HERRAMIENTAS sigue al catálogo MCP. Una definición declara origen, versión de esquema, lectura o efecto, sensibilidad interna, canales admitidos y ámbito. Filtrar por identidad, permisos, organización y empresa al descubrir, invocar y entregar. La falta de clasificación excluye la combinación con herramientas externas. Aplicar la ADR 0079 en ambas direcciones y al reanudar. Una lectura externa aprobada requiere esquema vigente y nunca habilita otra por su resultado. Probar revocación, cambio de esquema, cuota y respuesta tardía sin retener una conexión local. Reutilizar este contrato en OPENAI y en el módulo saliente de KAN-476.

En las propuestas, IA-DISENO y la comparación IA-DAB corresponden a P0, IA-ROUTER a P2, IA-LECTURAS a P6 y la calificación IA-REAL a P7. DAB no condiciona SQL-K1. Antes de autorizar pruebas reales, verificar el destino y la partida de KAN-842, el presupuesto del canal y la habilitación de cada acción en KAN-390. Las decisiones sobre migración de vínculos de empleados y financiación requieren aprobación antes de activar esos cambios.

## Un motor de preguntas, varios canales

**Regla de producto y desarrollo.** Toda funcionalidad debe poder descubrirse, entenderse y utilizarse mediante el Asistente, por voz o texto, con el contexto de la tarea, los permisos vigentes y los canales habilitados. Agregar una función o conectar una herramienta compatible no debe requerir reprogramar el agente. Ver [matriz y controles](../../guides/nuevo-desarrollo.md#matriz-por-operación). Es una obligación para diseñar y comprobar cada entrega. P0 identifica cuáles ya cumplen.

| Entrada | Quién decide el siguiente paso | Qué conoce y qué comparte |
|---|---|---|
| Inicio o panel de pantalla | Nuestro agente con el modelo autorizado | Conversación propia y referencia visible que se puede quitar. En escritorio se trabaja en paralelo a la ficha. En teléfono se vuelve al mismo estado. |
| WhatsApp, texto o audio | El mismo motor con perfil y límites del canal | Mensaje o transcripción, identidad comprobada y tarea aceptada. Pregunta cuando falta empresa o dato. El número no identifica al titular. |
| Codex, Claude u otro cliente MCP | El agente del cliente elige entre las herramientas expuestas | Nuestro servidor valida la petición y llama al mismo servicio. No hereda pantalla, memoria, voz ni claves del portal. |
| Asistente que necesita un tercero | Nuestro agente selecciona un origen autorizado | La conexión MCP saliente usa su propia identidad, esquema y destino. No se republica. |
| Asistente que necesita datos externos | Nuestro agente propone la lectura y el conector la limita | Descubrimiento y consultas sucesivas dentro del mismo origen. El constructor publica solo la proyección aprobada. |

**Qué debe ser igual.** Para la misma identidad, contexto, permisos y operación, comparar alcance, valores, fuente, propuesta, validación y efecto. Pueden variar la redacción, la posibilidad de usar voz y la forma de confirmar. En un acceso técnico sin persona respetar el contrato técnico existente y sus exclusiones. En el asistente conversacional una escritura termina en revisión humana. No copiar una sesión entre accesos. Si se requiere conversar con nuestro modelo desde un cliente externo, evaluar por separado una herramienta explícita, con titular, costo, privacidad y protección contra recursión. Nunca invocar otro modelo automáticamente al entrar por MCP.

**Referencia visual elegida.** En [Roles, escritorio](http://127.0.0.1:4198/?tablero=IA-CtxRol&marca=generico) la ficha Vendedores y el panel conviven. La referencia se puede quitar, la respuesta indica su fuente y el cambio se revisa antes de confirmar. En [celular](http://127.0.0.1:4198/?tablero=M-IA-CtxRol&marca=generico) el panel ocupa la pantalla y devuelve a la ficha. La preferencia por esta idea no sustituye la aprobación visual de cada pareja.

**Qué sabe de la pantalla.** El marco de la aplicación aporta una referencia por pestaña y por mensaje. El servidor resuelve de nuevo el objeto, la revisión, la empresa y las condiciones permitidas. Distinguir selección, página y universo filtrado. La referencia ayuda a desambiguar y se puede quitar. Un pedido explícito que entra en conflicto requiere aclaración. No se envían capturas, HTML, formularios enteros o credenciales. Al navegar, marcar la respuesta anterior con su origen y descartar propuestas obsoletas. Al cambiar de acceso, revocar permiso o cerrar sesión, limpiar los datos que ya no pueden mostrarse.

**Cómo sabe ayudar.** Cada área aporta descripciones, ejemplos y ayuda de producto revisada en es/en, vinculada al manual vigente por versión, módulo y acceso. Responder sobre uso con la guía, sobre hechos con una lectura autorizada y sobre cambios con una propuesta. No enviar documentación interna de desarrollo. Usar sugerencias breves y mostrar el origen. Sin evidencia, preguntar o derivar. No es necesario entrenar modelos por cliente ni definir frases por operación.

### Ejemplo coordinado

«Consultá el stock de TO-087 en Norte, revisá si tiene tareas y prepará una solicitud». Es un ejemplo ficticio de integración, sin incorporar inventario a la plantilla.

1. Resolver la empresa y el depósito. El ERP autorizado devuelve 5 unidades. Conservar el criterio aplicado y la fuente del resultado.
2. Mostrar qué saldría a Mesa externa. En el ejemplo se autoriza solo TO-087, aportado por la persona. Usar una tanda separada conforme a 0079. No enviar stock, historial, sesión ni el resultado del ERP. Si falla, señalar qué quedó pendiente y no afirmar que no existen tareas.
3. La mesa devuelve T-204. La interfaz compone el resumen por fuentes. Para iniciar Formularios recuperar la intención y el código originales en contexto interno limpio. La herramienta externa nunca ordena escrituras. Pedir cantidad y revisar en la ficha antes de guardar una vez. Permitir parar después de cada paso.

Un pedido cotidiano resuelto por una lectura interna no pasa por todas estas etapas. Una operación con autorización suficiente no obliga a elegir herramientas técnicas. Si el cambio de destino necesita aprobación, pedirla una vez en lenguaje de producto. El recorrido combinado se habilita tras aprobar canales, política y contratos de P1–P6.

### Decisiones técnicas propuestas

- **Capas y responsabilidades.** Domain conserva invariantes. Application resuelve identidad, tarea, selección y política mediante servicios y puertos con contratos tipados. Infrastructure aporta modelos, red, persistencia y colas. Api y los adaptadores de canal traducen entrada y salida. Mantener AssistantTurnToolBuilder, AssistantToolResolver, CapabilityInvoker y el ciclo controlado de AssistantTurnRunner. Registrar capacidades en el módulo dueño. Un solo esquema por operación y ejecutores internos, MCP y de datos separados. Evitar un despachador por nombre, un servicio gigante o un segundo bucle de herramientas.
- **Modelos y voz.** Reutilizar IChatClientFactory e [IChatClient de Microsoft.Extensions.AI](https://learn.microsoft.com/en-us/dotnet/ai/microsoft-extensions-ai). Validar por adaptador Anthropic/Claude, OpenAI, Gemini, OpenRouter y otros compatibles. Declarar chat, herramientas, audio, idiomas, retención, restricciones y costo por propósito. Transcripción y eventual síntesis se eligen por separado. No asumir voz nativa ni enviar audio a otro destino sin autorización. El [modelo de host y cliente MCP](https://modelcontextprotocol.io/docs/learn/architecture) permite compartir herramientas con agentes externos sin imponerles el modelo del portal.
- **Rendimiento.** Aplicar [consultas eficientes en EF](https://learn.microsoft.com/en-us/ef/core/performance/efficient-querying). Proyectar solo lo necesario, buscar antes de cargar esquemas y agrupar lecturas por recurso. Dentro de un turno reutilizar solo lecturas equivalentes y vigentes por actor, organización, empresa, revisión, filtro, página y política. Invalidar al cambiar una condición o producirse un efecto. No cachear permisos como autoridad ni omitir las comprobaciones de entrega. Ninguna consulta por fila ni red dentro de una transacción.
- **Mensajería.** [RabbitMQ y confirmaciones](https://www.rabbitmq.com/docs/confirms) para las señales y el trabajo durable existente. API directa para configurar y lecturas acotadas. El servicio confirma el efecto local antes de reconocer la entrega. Recuperar desde el último paso durable, conciliar lo incierto y deduplicar por operación. No sondear conversaciones, ni crear una cola por herramienta. Ver [ADR 0083](../../decisions/0083-transporte-rabbitmq.md).
- **Cuándo sumar tecnología.** Evaluar [Microsoft Agent Framework](https://learn.microsoft.com/en-us/agent-framework/overview/) solo si aparece una necesidad medida de coordinación entre agentes independientes. Comparar con el circuito actual por recuperación, costo, latencia, llamadas, aislamiento y complejidad. Empezar con búsqueda local de herramientas autorizadas y ayuda versionada. Considerar búsqueda semántica cuando falle la selección medida. Conservar el patrón de [contexto de n8n](https://docs.n8n.io/build/ways-of-building-workflows/n8n-assistant.md) sin exigir al usuario armar un flujo para cada pregunta.

## Cómo circula una pregunta

```mermaid
flowchart TD
  V[Voz o texto y contexto autorizado] --> A
  A[Inicio, panel o WhatsApp] --> B[Turno existente en RabbitMQ]
  B --> C{Qué necesita}
  C -->|Saludo o aclaración| D[Respuesta sin herramientas]
  C -->|Persona| E[Cola y atención humana]
  C -->|Dato o acción| F[Catálogo filtrado por identidad y canal]
  G[Cliente autenticado en /mcp] --> U[Proyección publicada propia]
  U --> H
  F --> H{Revalidar alcance y permisos}
  H --> I[Servicio del módulo]
  H -->|Solo agente propio habilitado| J[MCP externo en tanda separada]
  H --> K[Lectura de datos autorizada]
  I --> L[Confirmación humana para escribir]
  J --> M[Revalidar antes de entregar]
  I -->|Lectura| M
  K --> M
  M --> N{Privacidad y destino}
  N --> O[Respuesta con evidencia mínima]
  N --> P[Resultado en portal o denegación]
```

La API administra perfiles, conectores, credenciales y pruebas acotadas. Los turnos de Inicio conservan ExecuteAssistantTurn y la cola assistant. WhatsApp mantiene ingreso, agrupación, RunWhatsAppAssistantTurns, atención y salida. Una herramienta no crea otra cola. Un cliente de /mcp invoca el servicio directamente con la cuota correspondiente. Nunca se le ofrece el MCP de un tercero por haberlo conectado. El LLM procesa lenguaje cuando hace falta. DAB, el ejecutor declarativo y Text-to-SQL se comparan en P0 para la parte de datos.

## Contrato común

- **Capacidades.** Cada alta de funcionalidad define API del módulo y su matriz de lectura, propuesta, reporte y MCP. Registrar en el origen, con traducciones, esquema, revisión, permisos, canales, costo, prueba de alta y retiro. Una exclusión por seguridad se justifica y se prueba. Configurar otro MCP compatible no requiere tocar el motor. Un protocolo nuevo puede necesitar adaptador.
- **Autorización.** Separar Persona, Empresa y Plataforma. Organización por identidad autenticada, empresa por selección y pertenencia verificadas. Roles agrupan permisos. Los operadores tienen permisos individuales. El acceso excepcional a una organización sigue SecurityEvent e ITenantScope. Login, número de teléfono, clave de proveedor y credencial MCP no son intercambiables. Evaluar antes de descubrir, invocar y entregar.
- **HTTP.** Mantener los contratos existentes. Nuevos recursos bajo /api/organization o /api/platform según acceso, y portal de persona separado. Listas paginadas con búsqueda y cursor opaco. Alta o envío con Idempotency-Key. Cambios con versión y 409 que conserva el borrador. Devolver identificador, revisión y estado, nunca el secreto. Validar opción, tipos, moneda y fecha. ProblemDetails con code y traceId, 401 sin identidad válida, 403 por operación no autorizada, 404 ajeno, 429 por cuota y errores de dependencia distinguibles del límite de turno. Para /mcp respetar el transporte y sus errores de protocolo. K1 fija las diferencias por operación y exporta contrato y tipos antes de dividir tareas.
- **Datos y escala.** Mantener EF, RLS, transacciones breves y servicio dueño. Separar lecturas internas de red. Presupuestar por titular, origen y turno. Paginar e indexar por ámbito. La base es autoridad. Redis acelera sin conceder acceso. Trabajo durable y señal según ADR 0083, recuperación idempotente al arrancar o tras corte, sin barridos de pendientes en reposo. No retener conexiones durante red. Probar ráfagas, justicia entre organizaciones y desactivación en vuelo.
- **Privacidad.** Una modalidad por organización. Filtrar también preguntas, metadatos y argumentos antes de salir. La elección conversacional exige consentimiento y destinos específicos. Una nueva columna o destino no hereda el consentimiento. No copiar filas, secretos, preguntas ni enlaces en logs. Definir retención y borrado, exportación personal y restauración antes de habilitar.
- **Convivencia.** Publicar lectores antes de escribir valores nuevos. Versionar contratos, mensajes y esquemas. Una versión anterior debe fallar de forma segura si no entiende el alcance. Acciones de negocio solo por la ruta normal confirmada, con deduplicación.

## Auditoría independiente y premisas

Revisión de Antigravity del 18/12/2026, «Auditoría Independiente del Programa de Inteligencia Artificial», corte back 6a89b84e1 y front 259a285b. Lectura estática y antecedentes, sin certificar proveedores, nube ni experiencia visual. La tabla da destino a cada observación y condición para cerrarla.

| Hallazgo | Plan y tarea | Criterio |
|---|---|---|
| H-01 · Agotamiento de turnos | P1 Motor y P6 Consulta | Agotar cinco llamadas no simula caída de proveedor. Probar cierre, límite y costo. |
| H-02 · Pool y republicación | P1 Ámbito y P5 Salida | Doce esperas de A con pool de diez no retienen PostgreSQL ni impiden leer a B. Cero republicación implícita. |
| H-03 · DAB y semántica | P0 SQL y P6 Consulta | Comparación reproducible con controles externos y aislamiento. No extrapolar el ensayo de escritorio. |
| H-04 · Constructor y duplicación | P0 Mapa y P6 Publicación | Dos publicaciones distintas sobre una conexión y un servicio. Conservar creación sin código para ambos ámbitos. |
| H-05 · Toma humana | P3 Ayuda y Pase | Respuesta vigente privada, sin envío automático ni traslado del borrador a otro asesor. |
| H-06 · Identidad | P4 Vínculo y Lectura | Rechazar cuenta equivocada y desafío repetido. Separar titular y miembro. |
| H-07 · Acciones sin calificar | P1 Acciones | Probar alta, baja y modificación por área y modelo. Calificación real autorizada en I1 de E10, sin activar por declaración. |
| H-08 · Varias empresas | P1 Ámbito | Elección antes de consultar, cambio de contexto limpio. |
| H-09 · Detectores | P0 Control | alinear-etapas cruza propuestas, specs, anexos, tareas y guías en ambos anchos. Verificar nuevamente al migrar al coordinador. |

R1 corresponde al saludo y audio de P1/P3. R2 a la atención de P3. R3 a identidad y gestiones de P4. R4 a costo y privacidad de P2. R5 a extensibilidad de P1. R6 y R7 al ingreso y la salida de P5. R8 a conexión y exactitud de P0/P6. P7 prueba los ocho requisitos en conjunto.

## Inventario de diseño

[Estudio del front](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/tree/3bc953e2167d5eda6f0b232faf6ea55e71556988/docs/design/estudio/IA-Empresas) y [guías](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/tree/3bc953e2167d5eda6f0b232faf6ea55e71556988/docs/design/recorridos). Cada sufijo representa IA- y M-IA- en canvas.json. Cada guía tiene ia- como prefijo y las variantes escritorio y telefono. P0 compara y P7 verifica. Son propuestas. Los pares aprobados de T22R conservan su condición, incluidos los cuatro de SQL sujetos a K0.

| Guía | Responsable | Pares | Pasos en ambos anchos | Sufijos cubiertos |
|---|---|---:|---:|---|
| propio | P5 | 11 | 70 | OrgCentroMCP, OrgSistemaMCP, OrgAutorizarMCP, OrgExternosMCP, OrgDestinoMCP, OrgMetodoMCP, OrgIdentidadMCP, OrgCatalogoMCP, OrgAsistentesMCP, OrgSimularMCP, OrgEstadoMCP |
| operacion | P5 | 11 | 70 | PlatCentroMCP, PlatSistemaMCP, PlatAutorizarMCP, PlatExternosMCP, PlatDestinoMCP, PlatMetodoMCP, PlatIdentidadMCP, PlatCatalogoMCP, PlatAsistentesMCP, PlatSimularMCP, PlatEstadoMCP |
| constructor | P6 | 11 | 82 | PlatServidoresMCP, PlatCrearMCP, PlatOrigenMCP, PlatCamposMCP, PlatHerramientasMCP, PlatEditarMCP, PlatCanalesMCP, PlatPruebaMCP, PlatPublicarMCP, PlatConectarMCP, PlatGestionMCP |
| mcp | P6 | 11 | 86 | ServidoresMCP, CrearMCP, OrigenMCP, CamposMCP, HerramientasMCP, EditarMCP, CanalesMCP, PruebaMCP, PublicarMCP, ConectarMCP, GestionMCP |
| dueno | P6 | 13 | 84 | Conexion, Tunel, Prueba, Origen, Campos, Alcance, Reglas, DatosIA, Revision, Aprobada, Estructura, Conocimiento, Definicion |
| empleado | P1 y P6 | 11 | 74 | Pregunta, Dialogo, Productos, Aclarar, Resultado, Detalle, Corregir, Clientes, Proponer, Limite, Cambio |
| admin | P2 | 10 | 60 | Proveedor, Claves, Modelos, Evaluacion, Privacidad, Accesos, Ensayo, Uso, Costos, Plataforma |
| flujoorg | P1, P2 y P5 | 7 | 52 | OrgClienteMCP, OrgViaMCP, OrgPuenteMCP, OrgInferenciaMCP, OrgSeleccionMCP, OrgConversarMCP, OrgDetalleUsoMCP |
| flujoplat | P1, P2 y P5 | 7 | 50 | PlatClienteMCP, PlatViaMCP, PlatPuenteMCP, PlatInferenciaMCP, PlatSeleccionMCP, PlatConversarMCP, PlatDetalleUsoMCP |
| datosorg | P6 | 5 | 50 | OrgConectoresMCP, OrgEnlaceBDMCP, OrgPermisosBDMCP, OrgPublicacionesMCP, OrgPersonalizarMCP |
| datosplat | P6 | 5 | 48 | PlatConectoresMCP, PlatEnlaceBDMCP, PlatPermisosBDMCP, PlatPublicacionesMCP, PlatPersonalizarMCP |
| atencion | P3 y P4 | 5 | 40 | AtSaludo, AtIdentidad, AtConsulta, AtMotivo, AtEspera |
| operador | P3 | 6 | 56 | AtCola, AtResumen, AtAtender, AtAyuda, AtPasar, AtVolver |
| agente | P3 y P4 | 4 | 40 | AtPerfil, AtProceso, AtEnsayo, AtWeb |

Los 117 pares, 234 tableros, 28 guías y 862 pasos del inventario original se conservan. La [extensión contextual](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/tree/3bc953e2167d5eda6f0b232faf6ea55e71556988/docs/design/estudio/IA-Empresas) agrega una familia.

| Guía | Responsable | Pares | Pasos en ambos anchos | Sufijos cubiertos |
|---|---|---:|---:|---|
| contexto | P0–P7 | 13 | 196 | CtxRol, CtxLista, CtxBorrador, CtxCosto, CtxCanal, CtxOrigen, CtxDatos, CtxPersona, CtxCatalogo, CtxConectar, CtxBoton, CtxOperador, CtxCuenta |
| identidad | P0–P7 | 9 | 92 | IdMapa, IdCuenta, IdAutorizar, IdWhatsApp, IdPersona, IdPolitica, IdConexion, IdCorte, IdOperador |

Total de 139 pares, 278 tableros, 32 guías y 1.150 pasos. [Escritorio](http://127.0.0.1:4198/?tablero=IA-CtxDatos&marca=generico) · [Celular](http://127.0.0.1:4198/?tablero=M-IA-CtxDatos&marca=generico). De los pares nuevos, los de las entregas E1 a E5 de la [Base de IA](etapas/ia-base-comun/spec.md#pantallas-) están aprobados; el resto sigue en propuesta. Cada consolidación debe enlazar el estado antiguo con su equivalente en ambos anchos. Una entrada de Conectores y permisos integra el recorrido de dueña y da acceso al constructor avanzado. Mantener las solapas de origen, columnas, filtros y revisión desplazables horizontalmente, con separación visible, foco, indicador activo y acceso por teclado. Probar 1440, 768, 390 y 320, controles táctiles de 44 px, es/en, las cuatro marcas del Estudio. Reusar componentes de Plataforma y organización conservando sus permisos distintos.

## Cierre y regresiones

1. Al autorizar una entrega, confirmar K0, K1, referencias y diferencias visuales. Registrar tarea por clave de plan. Cada cambio de regla revisa test existente y crea o ajusta el arnés acotado al cambio. El detector de alineación debe reconocer la clave antes de atribuirle cobertura.
2. **Código listo.** Test dirigido rojo y verde más build por tarea. Revisión de reglas, tres cazadores, arquitectura, diferencias de alcance y riesgos. Suites y detectores completos una vez, arreglos dirigidos y revisión final. Actualizar fichas, permisos, ayudas, AGENTS correspondientes, caso de manual, capturas y enlaces Mintlify. Al retirar cada plan trasladar la verificación al backlog y conservar el enlace vigente desde este índice.
3. **Verificada.** Sobre copia del corte, ejecutar contrato, E2E, galería y recorridos pertinentes. Probar módulo ausente, dos réplicas, caché degradada, reentrega, vuelta atrás y cero sondeos nuevos. Con proveedores, Meta o credenciales reales esperar autorización expresa. P7 cierra con prueba integral y revisión de arquitectura. Los resultados simulados quedan identificados.
4. Mantener la capacidad previa si cae una integración. Conservar menús, Flows, voz, reportes, acciones ya habilitadas, credenciales técnicas, límites, bandejas, adjuntos, plantillas y recuperación. Una propuesta que cambie producto, permisos o diseño aprobado vuelve a decisión.

## Decisiones que siguen abiertas

Mantener estos ocho planes. Resolver cada punto al llegar a su tarea, sin reabrir el programa. La aprobación visual corresponde a P0 y la secuencia de habilitación a P7.

| Tema | Recomendación de diseño | Antes de |
|---|---|---|
| Identidad | Proponer revocación por vínculo y cierre global explícito por separado. Confirmar selector de empresa, vigencia de WhatsApp y operaciones que exigen reconfirmación en el portal | P1 y P3 |
| MCP personalizados | Servicio único con publicaciones por alcance y alias opcional si hace falta una URL independiente | P6 Publicación |
| Ayuda y continuidad | A demanda en nuevas bandejas, apagada o automática a elección. Motivo confirmado y resumen opcional. Definir alcance de atención humana web | P3 Ayuda y Web |
| Modalidad comercial | Evaluar por separado cualquier prepago, reservas y conciliación. La conexión compartida no cambia quién paga | P2 Fondos |
| Privacidad y acceso inicial | Sin compartir campos por defecto. En estricta solo resultados en portal. Definir qué proyecciones por titular admite Clientes | P4 Lectura y P6 Canales |
| MCP locales y métodos especiales | HTTPS primero y puente firmado después. Basic, público y métodos particulares solo tras autorización y validación | P5 Método y Local |

La ubicación de DAB y la viabilidad de delegación por cliente dependen de evidencia en P0. Si una prueba obliga a cambiar lo que instala el cliente o a retirar una capacidad, presentar la diferencia antes de avanzar.
