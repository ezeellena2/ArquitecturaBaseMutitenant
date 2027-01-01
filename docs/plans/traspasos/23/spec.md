# T23 · WhatsApp sin destino y cortesía con formulario · spec

_Fecha de origen · 2026-12-28_

**Estado:** en curso · KAN-876 y KAN-877 integrados en #274 y #286. Mantener la interfaz vigente y el [alcance de T23](plan.md#alcance-y-dependencias). El 29/12 se autorizó la segunda entrega de KAN-876 solo para la organización ficticia del [recorrido de Fotos en la PC aislada](../../../guides/e2e-whatsapp.md#probar-fotos-sin-formulario-en-la-pc), con WhatsApp e IA simulados. La emisión de listas para adjuntos sigue apagada en la aplicación habitual.

## Qué leer ✓

1. [Decisiones](../../../plans/formularios/hoja-de-ruta.md#traspaso-23), [guía de desarrollo](../../../guides/nuevo-desarrollo.md) y guías AGENTS de cada carpeta. ArquitecturaBase solo aporta casos.
2. [Reglas](../../../rules/README.md) de capas y duplicación para elegir responsabilidades y patrones, multitenancy, datos personales, módulos y permisos para aislar, validación, Result, textos y pruebas para cada salida. Archivos y privacidad separan adjunto de documento. Idempotencia, concurrencia, mensajería, cuotas y trabajos de fondo protegen la entrega. Aplicar ADR 0054 y el contrato de identidad por canal.
3. Contrastar las referencias de Pasos con el código de main y [condición de cierre](../../../guides/condicion-de-cierre.md). Cambios de alcance vuelven al titular.

## Indicador de escritura

**KAN-880, aprobado el 31/12/2026.** En T23-Atencion, escritorio y teléfono, señalar la preparación de una respuesta automática pendiente solo si la organización, el número, el chat y la entrada coinciden con el turno admitido. `AssistantChannelExecutionRequester` observa la llamada en curso después de adquirirla. `IConversationPreparation` comunica identificadores sin texto y `WhatsAppTypingWriter` exige el permiso de lectura de ese mensaje por separado. Sin permiso inequívoco, sin ventana vigente, en borradores manuales, recuperación o respuesta inmediata se omite. No hay sondeo ni reintento del indicador.

[El contrato de Meta](https://developers.facebook.com/documentation/business-messaging/whatsapp/typing-indicators) incluye el leído en WhatsApp. Se acepta que la señal permanezca hasta la respuesta o 25 segundos desde la emisión. Al terminar, fallar, cancelar, tomar el chat una persona o perder el permiso se detiene la actividad local. Sin renovar ni enviar para ocultarla. `WhatsAppTypingTests.cs` usa dobles y reloj controlado. No altera mensajes, visto manual, oferta de herramientas, permisos, liquidación, reportes ni MCP. El transporte habitual permanece sin activar.

## Qué se construye

En un chat ya iniciado y atendido por el Asistente, si una foto o un PDF válido no tiene formulario posible, explicar que no se pudo asociar y ofrecer una vez la lista vigente. Nunca anunciar una carga inexistente. Pasar a una persona solo si se lo piden o si existe una regla explícita aplicable de la organización. «Hola, quiero cargar gastos» conserva una oferta válida única, sin ejecutar dos acciones.

## Pantallas ✓

| Tablero | Qué muestra |
|---|---|
| T23-Atencion | Adjunto sin destino con «Ver opciones», oferta única y ventana cerrada |
| T23-Aclaracion | Seis momentos aprobados el 29/12/2026 para Motor, con su par de teléfono. Incluye saludos solos, falla y tope. |

[Fuentes del Estudio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/tree/ee5b97a18f6bd7075c3460978744e42a15f454a1/docs/design/estudio/T23-Respuestas). La confirmación de los demás tableros (347) sigue pendiente para cada ID de escritorio y su par de teléfono `M-` en Genérico, Nexobyte, Tower Travel y Del Sud.

### Menú de respuestas · decisión del 29/12/2026

Dentro de [Motor](../../inteligencia-artificial/etapas/ia-base-comun/spec-parte-casos.md#motor-de-respuestas), la entrada de WhatsApp aplica estas salidas en Clientes e Internos. Se conserva el menú de equipos. No se crean herramientas de MCP, consultas privadas por teléfono, reportes ni etapas.

| Entrada | Qué recibe la persona |
|---|---|
| Saludo solo o consulta vaga | Una orientación con «Ver menú» y acceso a una persona. El saludo con un formulario deja una sola oferta y el saludo con una pregunta conserva la consulta. |
| Ver menú | Lista de opciones vigentes del número y formularios publicados para esa audiencia. Un renglón e ícono por opción. El botón corto de atención se identifica como «Pedir una persona» y en la lista figura «Hablar con una persona». |
| Falta un dato | Reconocerlo y ofrecer lo que sí se conoce, sin inventar la respuesta. Registrar el tema solo con contexto válido. |
| Pedido de una persona | Un solo pase al solicitarlo o por una regla expresa vigente. La toma manual detiene los envíos automáticos. |
| Límite mensual | «Ahora no puedo responder esa consulta. Podés elegir otra opción o pedir ayuda.» Sin mencionar presupuesto, consumo ni precios internos. |
| Falla de IA o reintentos agotados | «No pude consultar ese dato. Podés elegir otra opción o pedir ayuda.» Sin otra inferencia. Una entrega externa incierta no se repite a ciegas. |

Para orientación, respuesta, falta de datos, falla y límite, ofrecer el menú y el acceso a una persona cuando se habilite la emisión. El servidor revalida organización, canal, bandeja, identidad, acceso y versiones al elegir y antes del efecto. Una opción retirada no revela su contenido. La respuesta y la marca de elección se guardan juntas. Comprobar los seis casos en `WhatsAppResponseMenuTests`, el agotamiento en `WhatsAppAssistantTurnTests` y el rechazo de la oferta mixta en `WhatsAppMixedOfferTests`.

**Convivencia (ADR 0060).** Los lectores anteriores reconocen el formato de identificación pero no saben resolver estas opciones. Primero instalar lectores y ofrecer solo texto en la composición normal. Ensayar emisión y reversión con dobles, incluida una elección pendiente atendida una vez por la versión lectora. Habilitar los botones en una entrega separada tras comprobar todas las réplicas y las versiones de reversión. La activación de adjuntos 876 se decide por separado.

## Contrato ✓

No agregar endpoint. WhatsAppChatMediaWriter encola PrepareWhatsAppFormDocument tras adjuntar al chat. WhatsAppFormDocumentService distingue recibo existente, autoría aplicada, caso atendido, propuesta de documento y ausencia de destino. Un recibo con Guid.Empty sin atención previa no confirma una carga. Si el chat ya es humano, no abrir turno automático. Si un caso ya derivó, no derivar otra vez. Conservar para el equipo únicamente un documento autorizado que tenga destino válido. Sin permiso para cargar, conservar solo el adjunto permitido por la política del chat. Si hay texto al pie, incorporarlo como dato no confiable del mismo mensaje, sin otro turno. Verificar duplicado propio antes de referir número y fecha. Sin confirmación real no afirmar «cargado». No revelar duplicado ajeno.

Con Formularios retirado, DisabledStructuredDocumentSink devuelve NotImplemented. Con el módulo apagado, FormDocumentReceiveService puede devolver NotFound. No convertir cualquier 404 en derivación. Verificar disponibilidad y contexto vigente. Si el chat sigue bajo atención automática de WhatsApp y solo falta Formularios, ofrecer la lista actual sin opciones de Formularios y sin conservar el archivo como documento. Si cambió el ámbito, se revocó el acceso o se apagó WhatsApp, detener la operación. Recuperar fallas transitorias con la política actual del evento antes de dar salida definitiva.

AssistantChannelTurnBuilder ya pide que OfferForm vaya solo. Concretar en las instrucciones y ejemplos del productor que un saludo o agradecimiento accesorio del mensaje de entrada se omite cuando acompaña a una oferta, y que no recibe acción propia. No hay un tipo «saludo» en el contrato actual. No intentar identificarlo por el texto libre de ExactReply. Exigir una sola oferta válida en la respuesta estructurada. Conservar el rechazo de dos acciones reales o ambiguas en Parse y Restore, sin ejecutar la oferta ambigua ni solicitar atención humana por ese solo motivo. Un saludo con una consulta sin formulario conserva la consulta. Si se pide a una persona, esa petición tiene prioridad. Incluir el caso en la calificación con IA simulada, sin un segundo llamado automático.

**Lista vigente en KAN-876.** Conservar `WhatsAppDocumentMenuWriter` y `WhatsAppDocumentChoiceWriter`. La aprobación del menú de Motor no habilita la emisión de listas de adjuntos. Respetar los [dos despliegues compatibles](../../../features/whatsapp-atencion.md). Usar el emisor de listas de WhatsApp y las opciones activas del número y la bandeja. Respetar idioma, límites, equipo y destino autorizado. Al seleccionar, validar que la opción ofrecida siga disponible. No reiniciar la bienvenida ni cambiar a la persona de equipo por mostrar la lista. Si no hay opciones, explicar la limitación y cómo pedir a una persona, sin botón vacío, formulario inventado ni pase. Si hay pedido de persona en el pie o una regla expresa de pase, respetar ese destino una sola vez, sin otra respuesta automática.

La toma humana prevalece en cualquier momento. Fuera de las 24 horas, cero mensajes y cero plantillas automáticas, sin generar un pase por vencimiento. Conservar el motivo interno y la opción manual de 321. El indicador de 880 va aparte. Una falla o un tope tampoco provocan un pase automático. El [motor posterior a E1b](../../inteligencia-artificial/etapas/ia-base-comun/plan.md#motor) incorpora la salida aprobada y el menú nuevo fuera de 876 y 877.

Antes de descubrir, ejecutar y entregar, revalidar cuenta registrada, sesión, acceso, organización, empresa aplicable, suscripción, módulo y permisos. El canal solo restringe. Fuera de ámbito, 404 sin pistas. Denegación de operación propia, 403. Conservar el contrato de mantenimiento y cuotas de la ruta. La interfaz cancela respuestas tardías, borra datos privados al perder acceso y no ofrece datos viejos en otro contexto.

## Datos ✓

Mantener StoredFiles y los vínculos existentes. Bloquear por organización, chat y mensaje de origen, releer toma y permisos. Usar recibo y acción de turno persistidos, transacción y salida durable existentes. Confirmar una sola transición y emisión. Con resultado incierto, conciliar el identificador previo antes de repetir. No duplicar por caída tras commit o tras llamada. Sin migración prevista. Dos versiones leen la forma actual, activar el nuevo enrutamiento cuando todos los consumidores lo entiendan.

Hoy una base. El tenant sale del contexto autenticado, nunca del cuerpo. Datos operativos privados bajo RLS de su organización, sin estado de autoridad en memoria de una réplica. No adelantar E10-H ni crear dependencias del núcleo a módulos. Sin contenido, tokens ni identificadores personales en logs. Fechas UTC con TimeProvider y presentación regional.

## Pasos ✓

| # | Qué hace | Archivos | Copia de | Test |
|---|---|---|---|---|
| B1 | Resolver recibo vacío y ofrecer la lista una vez | WhatsAppFormDocumentService.cs, FormDocumentReceiveService.cs | WhatsAppAssistantTurnService.cs | Foto sin candidato y carrera con toma |
| B2 | Conservar oferta única | AssistantChannelTurnBuilder.cs, AssistantChannelProposalPolicy.cs, AssistantChannelExecutionRequester.cs | ConversationCasePolicy.cs | AssistantChannelProposalTests, rechazo real y saludo |
| F1 | Contrastar textos de chat, motivo y lector, sin operación extra | MessageThread.tsx | AssistantActionDetails.tsx | Mensaje único y permisos |

## Aceptación de contrato

### WA-01 · Archivo sin respuesta y saludo

**Cambio.** Modificado

**Prueba.** En chat automático ya abierto sin destino enviar foto con pie y PDF sin pie. Repetir el mismo evento en otra copia. Probar número con y sin opciones, opción retirada, pedido de persona, configuración de pase, toma concurrente y ventana vencida. En otro turno ingresar «Hola, quiero cargar gastos» y verificar el contrato enviado al productor y una respuesta de oferta única. Mantener un tercer caso con una pregunta real y una oferta.

**Resultado exigido.** Primero falla si el éxito vacío deja el chat sin atención. Dentro de ventana, una respuesta con la lista autorizada cuando exista, ninguna carga y cero pases salvo solicitud o regla expresa. En esas dos excepciones, un pase sin lista adicional. Tras una toma o fuera de ventana, ningún envío automático. En el segundo caso una oferta y ningún saludo separado. En el tercero no se ejecutan juntas. Una salida ambigua de dos acciones sigue rechazada incluso al recuperar el turno.

### WA-02 · Aislamiento y continuidad

**Cambio.** Modificado

**Prueba.** Crear Acme y Delta con Norte y Sur en ambas, usar dos réplicas N y N+1 y un mismo actor con alcances distintos. Revocar permiso durante el turno, repetir con módulo apagado y luego quitado. Intentar desde Personal y Plataforma.

**Resultado exigido.** Ningún dato de otra organización ni efecto con autoridad caduca. Sin acceso implícito de Personal o Plataforma. La empresa solo restringe donde el recurso la usa. Sin acceso alternativo por historial, voz, exportación o MCP. El área base funciona con IA apagada.

## Acciones del asistente ✓

| Operación y ruta | Acceso, dueño, módulo y permiso | Acción del asistente y confirmación | Lectura interna y reporte | WhatsApp empleado y cliente | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|---|
| Recibir adjunto, mensaje interno | Organización, chat y equipo. WhatsApp, Formularios e IA según operación | Enrutamiento interno, sin acción abierta al modelo | Sin dataset de adjuntos. Historial solo para operador autorizado | Empleado identificado y cliente solo en su vínculo de participación. Ninguna actuación por cuenta sin identidad | Excluido, entrada de canal | WA-01/02 B1 F1 |
| Ofrecer formulario | Organización, versión publicada y permiso de carga aplicable | Oferta única validada, el participante confirma al completar | Sin nueva consulta de filas | Oferta permitida por audiencia y alcance. Sin acceso a administración | Excluido, no se delega envío | WA-01/02 B2 |

Usar el catálogo de capacidades con el chat IA. Voz y texto usan la misma operación y contexto mínimo permitido. Ningún prompt, teléfono o clave de proveedor autoriza. Cobertura en inventario de acciones, lecturas y exclusiones con prueba de paridad. No ampliar las capacidades de un cliente externo por analogía.

## Con qué se integra

| Pieza | Sí, no o pendiente | Con qué clase, por qué no o qué tarea lo hace |
|---|---|---|
| Motor, archivos y Formularios | Sí | Puerto estructurado, vínculo vigente y lectura por candidato |
| Atención, Inicio, avisos y SSE | Sí | Reusar cola humana, indicador actual, motivo autorizado y señal poscommit. Sin nuevo aviso por duplicado |
| Auditoría y recuperación | Sí | Recibo por mensaje y acción, sin adjunto en bitácora |
| Marca, ayuda y manual | Sí | Marco y componentes existentes. Ayuda contextual según acceso y las páginas de cierre |
| Módulos, baja y reingreso | Sí | Respetar activación, retiro, borrado y pertenencia vigentes. No restaurar información al reingresar |
| Novedades, recordatorios, Soporte y pedidos de módulo | No | No se abre un pedido, suscripción ni vencimiento adicional |
| Exportar mis datos y panel de trabajos | Sin superficie nueva | Mismo titular y ciclo de vida. No crear tareas periódicas ni copias independientes |

## Qué verificar al arrancar ✓

| Marca | Qué hay que confirmar | Qué asume esta spec |
|---|---|---|
| K0 | Lectura genérica del punto 8, saludo accesorio con oferta única y rutas de fallback en E1b | El rechazo actual de dos acciones sigue protegido por prueba |
| K1 | Catálogo y OpenAPI de ambas versiones, permisos y módulos, reservas de archivos | No hay otra implementación del mismo puerto ni migración superpuesta |

## Decisiones tomadas

Rigen 340 y 344. Corregir la falta de respuesta dentro del circuito actual. P3 amplía el trabajo del asesor, sin redefinir cuándo pasar.

## Fuera de esta etapa

Nuevos casos configurables, carga conversacional completa, cambios a plantillas y resolver KAN-776 por segunda vez.

## Cómo se cierra ✓

Primero la regresión, después prueba dirigida y build por tarea. Revisar arquitectura limpia, SOLID, patrones compartidos y los tres cazadores. Verificar dos versiones, reintento, retiro de módulos, idioma es/en y accesibilidad. Actualizar docs/features/asistente-whatsapp.md, whatsapp-atencion.md y formularios-documentos.md y docs/manual/whatsapp/asistentes.mdx y formularios/por-whatsapp.mdx con la lista actual ante archivo sin destino, las dos causas permitidas de pase y qué se ofrece ante un saludo. No cambiar ficha o manual antes del PR de producto. Probar con dobles. Separar código listo de verificación de la etapa.

## Requisitos previos

Coordinar catálogo con IA y la recepción con el dueño de planillas.
