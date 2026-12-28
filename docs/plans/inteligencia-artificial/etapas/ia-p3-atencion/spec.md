# P3 · Asistentes y atención humana · Especificación

**Estado:** pendiente · propuesta de diseño. [Plan](plan.md) · [Plan maestro](../../plan-maestro.md).

## Qué leer ✓

[Atención](../../ia-empresas/spec-parte-atencion.md), [WhatsApp](../../../../features/whatsapp-atencion.md), [privacidad](../../../../features/whatsapp-privacidad.md) y [turnos del canal](../../../../features/asistente-whatsapp.md). Aplicar el contrato común del maestro y la [guía de desarrollo](../../../../guides/nuevo-desarrollo.md).

## Qué se construye

Configurar la atención y pasar de IA a una persona y luego a otra sin perder el hilo.

Existen perfiles por equipo, caso general, mensaje de bienvenida, derivación, cola, toma, transferencia y borradores. En Person puede dispararse una sugerencia por ráfaga. La toma borra la referencia de ráfaga y el consumidor descarta la respuesta tardía aunque la ficha habla de conservarla. H-05 exige resolver esa diferencia sin reactivar envíos.

## Pantallas ✓

**Identidad por canal.** IdWhatsApp, IdCuenta e IdPolitica, en escritorio y celular. Propuesta pendiente de aprobación.

**Contexto.** CtxCanal y CtxPersona. Usar la familia IA-Ctx del [inventario](../../plan-maestro.md#inventario-de-diseño) y sus pares móviles. Propuesta sujeta a revisión visual.

AtPerfil, AtEnsayo, AtSaludo, AtMotivo, AtEspera, AtCola, AtResumen, AtAtender, AtAyuda, AtPasar, AtVolver y AtWeb. Reusar bandejas, AgentTestPanel y ChatComposer. Mostrar quién atiende, gasto de ensayo, espera real, cancelación y devolución. Reserva de AtProceso para P4.

Guías de escritorio y teléfono en el [inventario de diseño](../../plan-maestro.md#inventario-de-diseño) · agente, atencion, operador.

## Contrato ✓

**Aceptación T23 · 28/12/2026.** La pareja [T23-Aclaracion y M-T23-Aclaracion](../../../traspasos/23/plan.md#diseños-por-confirmar) queda por confirmar en las cuatro marcas (decisión 347). La orientación y el pase siguen en P3. Decisión 340 y ADR 0054. Ante pedido vago dar una orientación acotada a capacidades disponibles o una sola repregunta. Si sigue ambiguo, derivar. Ante pedido humano, falla terminal, tope o dato del negocio ausente, pasar directamente a Necesita una persona. Registrar el dato faltante en Preguntas sin respuesta, sin inventar contenido ni esperar otro mensaje. La toma humana prevalece. Conservar una sola aclaración por asunto entre réplicas y reintentos, reiniciar al resolver o cambiar de asunto. No inferir silencio por un fallback heredado sin acción. Distinguir silencio explícito permitido de ausencia de caso y comprobar guardado y relectura de «Cualquier otra cosa». Si no se distingue, aplicar la salida segura. No enviar fuera de ventana. Solo capacidades vigentes del actor y equipo, sin exponer datos por MCP. Probar saludo más oferta, foto sin destino y revocación contra la spec T23.

[Identidad por canal](../ia-p1-capacidades/spec-parte-identidad.md). Validar el canal receptor y remitente con el mecanismo de entrega de WhatsApp. Resolver el número verificado contra la cuenta activa y su membresía en la organización del canal. Exigir vinculación y habilitación antes de consultar datos internos. Ante múltiples empresas habilitadas preguntar. Al cambiar de empresa recomenzar el contexto de operación. Un contacto importado o una invitación pendiente no acceden. Una persona desconocida solo dispone de atención pública si existe esa bandeja. Un interno sin permiso no se transforma automáticamente en cliente para completar la misma consulta. Confirmar acciones sensibles en portal y dar salida humana.

**Coordinación de canales.** En Internos, “invitá a Martín a Ventas” requiere empresa inequívoca y correo. Preparar la acción y volver al portal para revisar. Para Continuar en WhatsApp proponer un vínculo opaco, de uso único y vencimiento breve, ligado a titular, canal, operación, ámbito y revisión. Verificar de nuevo al canjear. Solo se recupera la referencia elegida, nunca la pestaña activa, el historial web ni un borrador del asesor. Sin vínculo, pedir el dato que falta. La ayuda al asesor queda privada. El pase conserva motivo autorizado y pausa automatización aunque el proveedor esté caído.

Extender GET/PUT whatsapp/attention, assistant/agents y su test dentro de WhatsApp. Conservar dos modos, Assistant y Person. En Person proponer ayuda desactivada, a demanda o automática por bandeja. Preservar la configuración efectiva de instalaciones existentes hasta elección explícita. Distinguir simulación local de ensayo facturable.

Extender toma, envío, transferencia y devolución con versión, responsable, motivo y pasos confirmados. Proponer POST de sugerencia privada sobre la conversación vigente. La sugerencia no crea un envío. El resumen es prescindible. El pase verifica destino antes de cambiar responsable y responde conflicto conservando el texto local.

**Recursos de conversación.** Conservar `POST conversations/{id}/take`, `.../transfer` y `.../assistant-mode` en sus ámbitos actuales. Para `.../suggestions` proponer versión de conversación y último mensaje como entrada. Devolver identificador y estado de la solicitud para recuperar un resultado pendiente. En el pase incluir equipo o destinatario, motivo y versión. Ante una toma por otro asesor devolver `409 WhatsApp.Conversation.TakenByOther` sin enviar.

## Datos ✓

Conservar chat y cola existentes, identificador de mensaje, revisión de asignación, última actividad, origen del turno, vigencia, destinatario y estado privado de sugerencia. Motivo estructurado sin datos privados del trámite. El equipo organiza el trabajo y no restringe por sí solo la visibilidad de una bandeja.

## Pasos ✓

1. Lucía arma un perfil por equipo con tono, hechos, horarios, casos, canales, herramientas permitidas y alternativa humana. Ensaya, confirma y puede desactivar o reemplazar. Conservar menú configurado y ofrecer conversación directa sin menú obligatorio.
2. Camila saluda y consulta por audio. Responder un hecho confirmado o aclarar. Si pide una persona en cualquier paso, pausar respuestas automáticas, registrar motivo, avisar una vez y encolar. Fuera de horario indicar disponibilidad conocida y conservar espera. Sin promesas de tiempo.
3. Ana toma. Solo rescatar como borrador privado una respuesta en vuelo si la única transición fue esa toma, coinciden mensaje, destinatario y permisos, sigue habilitada la ayuda y no hubo envío ni edición que se deba pisar. En otra situación descartar. Ningún resultado tardío sale por Meta.
4. Ana pide sugerencia, revisa y envía. Pasa a Marcos o a un equipo. Una persona recibe asignación y un equipo queda en espera. Mostrar historial permitido, motivo y responsable previo. Descartar borradores del anterior. Si falta resumen o presupuesto, el pase funciona igual.
5. Devolver expresamente al asistente con permiso y esperar una entrada nueva. Inicio usa su propia sesión. Una futura atención humana web requiere bandeja, consentimiento y alcance propios antes de transferir contexto entre canales.

## Acciones del asistente ✓

| Operación y ruta | Acceso, dueño, módulo y permiso | Acción del asistente y confirmación | Lectura interna y reporte | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|
| Configurar perfil, atención y ensayo | Administración WhatsApp del ámbito, Plataforma separada | Confirmar guardado y ensayo pago | Hechos permitidos, sin dataset | Sin exposición | Perfil · baja |
| Responder o pedir persona | Contacto del canal autorizado | Derivación directa | Sin registros privados | Sin publicación | Cola · fuera de hora |
| Tomar, sugerir y enviar | whatsapp.customers o whatsapp.internal, operador platform.whatsapp.attend en su ámbito | Envío manual explícito | Borrador privado, sin reporte | Prohibido | Ayuda · carrera |
| Transferir y devolver | Asesor habilitado, gestión según operación | Confirmar destinatario o retorno | Historial permitido | Prohibido | Pase · conflicto |
| Transferir referencia entre canales | Titular comprobado y canal permitido | Elegir qué compartir y aceptar | Releer con permisos actuales | Ningún token en herramientas | Continuidad · Otro destinatario o expiración |
| Vincular o retirar WhatsApp interno | Cuenta autenticada, número verificado, membresía y empresa válidas | Confirmar vínculo o retiro en Mi cuenta | Alcance elegido y permiso vigente | No transferir sesión por audio | Teléfono · Teléfono reciclado y mensaje en cola |

## Qué verificar al arrancar ✓

Comparar WhatsAppChat.Attention, WhatsAppAssistantTurnIssuer, WhatsAppAssistantTurnService y WhatsAppConversationEditor con la ficha y los permisos reales. Confirmar ventana, reclamos, avisos, equipos alternativos y datos visibles a toda la bandeja.

## Decisiones tomadas

Conservar atención automática y humana, configuración por equipo y posibilidad de pasar a otra persona. Las alternativas de producto siguen en [Para decidir](plan.md#para-decidir).

## Fuera de esta etapa

Nueva cola por asistente, compartir automáticamente hilos entre accesos o exponer una gestión privada en el resumen.

## Cómo se cierra ✓

Recorrer Camila → asistente → Ana → Marcos → asistente. Repetir con ayuda apagada, sin saldo y con toma simultánea. En teléfono autorizado validar texto, nota de voz y ausencia de salida tardía. Aplicar los controles de regresión del maestro y trasladar a documentación vigente únicamente lo comprobado.

## Requisitos previos

Usa P1 para nuevas capacidades y P2 para nuevas modalidades. La atención existente puede mejorar antes. Exige KAN-667 y 321 para salida fuera de ventana. Deja toma y pausa para P4.
