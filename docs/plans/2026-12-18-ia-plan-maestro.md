# Plan maestro de IA, atención y MCP

**Estado:** pendiente · diseño para revisar. No habilita desarrollo, despliegue, conexiones reales ni gasto.

## Finalidad

Una empresa configura su asistente y le asigna herramientas. Una persona puede saludar, preguntar, hacer una gestión o pedir un asesor. Un empleado puede usar funciones propias, consultar un origen externo o proponer una acción desde los canales habilitados. Incorporar un módulo o un MCP compatible amplía el catálogo sin reprogramar la conversación. Plataforma administra sus capacidades en su propio ámbito.

Este índice organiza el [diseño original](2026-12-17-ia-empresas.md), la [matriz de permisos](formularios/ia-empresas.md) y los anexos de [atención](formularios/ia-empresas-parte-atencion.md), [MCP](formularios/ia-empresas-parte-mcp.md) y [ejecución](formularios/ia-empresas-parte-ejecucion.md). Conservan casos y restricciones. Para repartir trabajo prevalece P0–P7. Rigen las decisiones aprobadas, ADR y orden de la hoja de ruta. Una propuesta de auditoría no cambia una decisión de producto.

## Ocho entregas con un mismo resultado

| Plan | Spec | Alcance previo | Tareas originales | Resultado comprobable |
|---|---|---|---|---|
| [P0 · Preparación, diseño y pruebas técnicas](2026-12-18-ia-p0-preparacion.md) | [Spec P0](formularios/ia-p0-preparacion.md) | Transversal | K0 y K1 | Separar las decisiones que necesitan evidencia y conservar cada recorrido al unificar pantallas. |
| [P1 · Conversación y catálogo común](2026-12-18-ia-p1-capacidades.md) | [Spec P1](formularios/ia-p1-capacidades.md) | IA-01 y IA-03 | B12/F12, A1 y A5 | Conversar con naturalidad y agregar funciones sin reprogramar el asistente. |
| [P2 · Proveedores, privacidad y consumo](2026-12-18-ia-p2-proveedores.md) | [Spec P2](formularios/ia-p2-proveedores.md) | IA-02 | B5/F5 y B6/F6 | Elegir modelo, origen de fondos y privacidad, con gasto controlado por organización. |
| [P3 · Asistentes y atención humana](2026-12-18-ia-p3-atencion.md) | [Spec P3](formularios/ia-p3-atencion.md) | IA-04 e IA-05 | A1, A2 y A4 | Configurar la atención y pasar de IA a una persona y luego a otra sin perder el hilo. |
| [P4 · Identidad y gestiones guiadas](2026-12-18-ia-p4-gestiones.md) | [Spec P4](formularios/ia-p4-gestiones.md) | IA-06 | A3 y A4 | Completar una gestión y consultar datos propios con identidad comprobada. |
| [P5 · MCP propio, externo y local](2026-12-18-ia-p5-mcp.md) | [Spec P5](formularios/ia-p5-mcp.md) | IA-07 e IA-08 | B9/F9, B10/F10, B11/F11 y A5 | Exponer capacidades propias y conectar otras sin mezclar identidades, canales ni permisos. |
| [P6 · Conectores, consultas y MCP personalizados](2026-12-18-ia-p6-datos.md) | [Spec P6](formularios/ia-p6-datos.md) | IA-09, IA-10 e IA-11 | B1/F1, B2/F2, B3/F3, B4/F4, B7/F7, B8/F8 y A5 | Conectar una base, preguntar y publicar herramientas por alcance sin programar. |
| [P7 · Verificación integral y salida](2026-12-18-ia-p7-integracion.md) | [Spec P7](formularios/ia-p7-integracion.md) | IA-12 | A1–A5 y B1/F1–B12/F12 | Probar el circuito completo con permisos reales, fallos y recuperación antes de habilitarlo. |

Cada fila conserva su objetivo aunque se entregue por partes. P1 define el contrato de A1 y A5, P3 implementa el canal, P5 y P6 prueban las fuentes reales. A4 separa perfil en P3 y gestión en P4. P7 verifica el conjunto. No duplicar tickets ni contar dos veces esas tareas.

Usamos el equivalente documental de OpenSpec del repo. La propuesta y las prioridades viven acá, el diseño y los escenarios en las ocho specs, la ejecución en las tablas de tareas y el cierre en fichas, manual y backlog de verificación. No se crea un segundo árbol de especificaciones. Los nombres nuevos de permisos, DTO y rutas son propuestas hasta K1.

## Orden y dependencias

Respetar el [orden aprobado del traspaso 22](2026-09-27-plan-de-desarrollo.md#orden-aprobado-del-traspaso-22) y las [decisiones 317–324](formularios/ampliaciones-traspaso-22.md). P0–P7 son frentes de planificación. No reasignan etapas verificadas ni cambian el coordinador. Por eso los archivos usan el prefijo de programa IA. Al aprobar cada etapa ejecutable, la tarea Control de P0 debe registrar su clave y requisitos en el coordinador, adoptar el nombre de etapa, actualizar los enlaces y verificar que el detector incluya esa pareja. Mientras tanto, validar cada pareja directamente con leerSpec de conformidad. Un informe limpio de alineación general no valida estas propuestas.

1. Durante el cierre original E12–E25 mantener su alcance. En paralelo siguen 324, 320, KAN-667, mediciones KAN-839/859 y K0-SQL. Revisar diferencias de diseño y K0-OAuth-MCP en forma independiente. P0 registra H01 antes de fijar persistencia y H07 para trabajo durable según [E10-H](2026-12-12-etapa-10-almacenamiento-hibrido.md).
2. Primer corte propuesto tras K1 de cada parte. P1 con conversación interna y calificación de acciones, P2 con Solo consumo y 318, P3 con ayuda privada y pases. Conservar Anthropic. OpenAI chat precede a Gemini. En paralelo 321 tras KAN-667 y luego 317 en P4, texto y confirmación antes de adjuntos. Revisar KAN-835/838. Dentro de ventana puede avanzarse sin Gemini.
3. KAN-476 usa el contrato de herramientas de P1. No espera SQL ni todos los modelos. El ingreso técnico sigue vigente. Delegación espera su propio K0. Conectores de N10 se validan individualmente. No anticipar ampliaciones de 0079.
4. En 322, KAN-477 y KAN-784 comparten K0-SQL, ADR y K1. P6 separa conectar, consultar y publicar. La última operación depende de la proyección de P5. Las lecturas sucesivas de datos son una decisión particular. No relajan KAN-476.
5. P7 incorpora pruebas desde cada corte. Habilitación parcial con alcance visible y cierre integral posterior. Una dependencia solo se acredita con el resultado requerido, nunca por aparecer en el plan.

## Cómo circula una pregunta

```mermaid
flowchart TD
  A[Inicio o WhatsApp] --> B[Turno existente en RabbitMQ]
  B --> C{Qué necesita}
  C -->|Saludo o aclaración| D[Respuesta sin herramientas]
  C -->|Persona| E[Cola y atención humana]
  C -->|Dato o acción| F[Catálogo filtrado por identidad y canal]
  G[Cliente autenticado en /mcp] --> F
  F --> H{Revalidar alcance y permisos}
  H --> I[Servicio del módulo]
  H --> J[MCP externo solo para canales aprobados]
  H --> K[Lectura de datos autorizada]
  I --> L[Confirmación humana para escribir]
  J --> M[Revalidar antes de entregar]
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
| H-09 · Detectores | P0 Control | Verificar descubrimiento de los ocho planes, sus specs, anexos y tableros. La línea Spec permite resolución explícita. Falta cobertura automática de IA en alinear-etapas. |

R1 corresponde al saludo y audio de P1/P3. R2 a la atención de P3. R3 a identidad y gestiones de P4. R4 a costo y privacidad de P2. R5 a extensibilidad de P1. R6 y R7 al ingreso y la salida de P5. R8 a conexión y exactitud de P0/P6. P7 prueba los ocho requisitos en conjunto.

## Inventario de diseño

[Estudio del front](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/tree/259a285ba6028ee580748350978e1fc50792824b/docs/design/estudio/IA-Empresas) y [guías](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/tree/259a285ba6028ee580748350978e1fc50792824b/docs/design/recorridos). Cada sufijo representa IA- y M-IA- en canvas.json. Cada guía tiene ia- como prefijo y las variantes escritorio y telefono. P0 compara y P7 verifica. Son propuestas. Los pares aprobados de T22R conservan su condición, incluidos los cuatro de SQL sujetos a K0.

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

Total de 117 pares, 234 tableros, 28 guías y 862 pasos. Cada consolidación debe enlazar el estado antiguo con su equivalente en ambos anchos. Una entrada de Conectores y permisos integra el recorrido de dueña y da acceso al constructor avanzado. Mantener las solapas de origen, columnas, filtros y revisión desplazables horizontalmente, con separación visible, foco, indicador activo y acceso por teclado. Probar 1440, 768, 390 y 320, controles táctiles de 44 px, es/en, marcas Genérico, Nexobyte, Tower Travel y Del Sud. Reusar componentes de Plataforma y organización conservando sus permisos distintos.

## Cierre y regresiones

1. Al autorizar una entrega, confirmar K0, K1, referencias y diferencias visuales. Registrar tarea por clave de plan. Cada cambio de regla revisa test existente y crea o ajusta el arnés acotado al cambio. El detector de alineación debe reconocer la clave antes de atribuirle cobertura.
2. **Código listo.** Test dirigido rojo y verde más build por tarea. Revisión de reglas, tres cazadores, arquitectura, diferencias de alcance y riesgos. Suites y detectores completos una vez, arreglos dirigidos y revisión final. Actualizar fichas, permisos, ayudas, AGENTS correspondientes, caso de manual, capturas y enlaces Mintlify. Al retirar cada plan trasladar la verificación al backlog y conservar el enlace vigente desde este índice.
3. **Verificada.** Sobre copia del corte, ejecutar contrato, E2E, galería y recorridos pertinentes. Probar módulo ausente, dos réplicas, caché degradada, reentrega, vuelta atrás y cero sondeos nuevos. Con proveedores, Meta o credenciales reales esperar autorización expresa. P7 cierra con prueba integral y revisión de arquitectura. Los resultados simulados quedan identificados.
4. Mantener la capacidad previa si cae una integración. Conservar menús, Flows, voz, reportes, acciones ya habilitadas, credenciales técnicas, límites, bandejas, adjuntos, plantillas y recuperación. Una propuesta que cambie producto, permisos o diseño aprobado vuelve a decisión.

## Decisiones que siguen abiertas

| Tema | Recomendación de diseño | Antes de |
|---|---|---|
| MCP personalizados | Servicio único con publicaciones por alcance y alias opcional si hace falta una URL independiente | P6 Publicación |
| Ayuda y continuidad | A demanda en nuevas bandejas, apagada o automática a elección. Motivo confirmado y resumen opcional. Definir alcance de atención humana web | P3 Ayuda y Web |
| OpenRouter | Claves propias y de Plataforma primero. Mantener prepago por organización sin recarga automática y habilitarlo tras conciliación | P2 Fondos |
| Privacidad y acceso inicial | Sin compartir campos por defecto. En estricta solo resultados en portal. Definir qué proyecciones por titular admite Clientes | P4 Lectura y P6 Canales |
| MCP locales y métodos especiales | HTTPS primero y puente firmado después. Basic, público y métodos particulares solo tras autorización y validación | P5 Método y Local |

La ubicación de DAB y la viabilidad de delegación por cliente dependen de evidencia en P0. Si una prueba obliga a cambiar lo que instala el cliente o a retirar una capacidad, presentar la diferencia antes de avanzar.
