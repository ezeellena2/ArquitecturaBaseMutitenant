# Traspaso 23 · proteger lo que falta mandar

> Premisas · 🔴 0 · 🟡 0

_Fecha de origen · 2027-01-02_

**Estado:** en curso · KAN-884, del [traspaso 23](../plan.md). Diseño y funcionamiento aprobados el 01/01/2027 para computadora y teléfono.

## Qué hace

| Operación | Quién | Qué pasa |
|---|---|---|
| Abrir otro chat, cambiar de bandeja o volver a la lista con algo escrito en WhatsApp | Quien atiende esa bandeja, en la organización o en Plataforma | Pregunta antes. Abrir el mismo chat o ir a otra pantalla no pregunta |
| Abrir otra conversación o empezar una nueva en el Asistente, desde el Inicio o el panel | Quien tiene acceso al Asistente | Pregunta si hay texto, un archivo o un audio sin mandar |
| Seguir escribiendo, cerrar el aviso o Escape | La misma persona | Lo escrito queda en su conversación |
| Descartar y cambiar | La misma persona | Se elimina y se abre la otra, vacía |
| Perder el acceso | El servidor | Se elimina el borrador y se cierra el aviso |

Sin rutas, permisos, acciones del Asistente, MCP ni reportes nuevos.


## 1. Qué es

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Qué resuelve y para quién](../../../../rules/documentacion.md) | Sí | T1 · No perder un mensaje, una nota interna o un adjunto al cambiar de conversación | ConversationDraftGuard.tsx | El aviso aparece antes de abrir el otro chat | Hecho · front/src/modules/whatsapp/chats/components/ConversationDraftGuard.tsx · front/src/modules/whatsapp/chats/pages/ChatsPage.test.tsx · pregunta antes de abrir otro chat |
| ★ [Qué queda afuera](../../../../rules/capas-y-flujo.md) | No | Sin guardado automático, sin aviso al ir a otra pantalla y sin cambios en lo que se manda | — | — | Revisado · sigue vigente |
| ★ [Qué puede fallar](../../../../rules/result-y-errores.md) | Sí | T2 · Cerrar el aviso de cualquier forma conserva lo escrito en su conversación | DraftSwitchDialog.tsx | Escape deja el texto donde estaba | Hecho · front/src/shared/ui/DraftSwitchDialog.tsx · front/src/modules/whatsapp/chats/pages/ChatsPage.test.tsx · Escape deja el texto en su chat |

## 2. Módulo

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Va en el núcleo o es un módulo](../../../../rules/modulos.md) | Sí | T3 · El aviso común vive en shared y cada módulo decide cuándo mostrarlo | DraftSwitchDialog.tsx | El aviso no nombra a WhatsApp ni al Asistente |  |
| ★ [Se quita sin romper nada](../../../../rules/modulos.md) | Sí | T4 · Cada módulo conserva su propia guarda | ConversationDraftGuard.tsx | Retirar WhatsApp no toca la del Asistente |  |
| ★ [A quién necesita y quién lo necesita](../../../../rules/modulos.md) | No | Ningún módulo llama al otro. Los dos usan la misma pieza de shared | — | — | Revisado · sigue vigente |
| ☆ [Se prende por organización](../../../../rules/modulos-habilitados.md) | No | Sigue la habilitación de cada módulo, sin opción propia | — | — | Revisado · sigue vigente |
| ☆ [Podría separarse como servicio](../../../../rules/capas-y-flujo.md) | No | Es estado local de la pantalla | — | — | Revisado · sigue vigente |

## 3. Datos y seguridad

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [De quién es cada dato](../../../../rules/multitenancy.md) | No | No se guarda ningún dato. Lo escrito queda en memoria de la pantalla | — | — | Revisado · sigue vigente |
| ★ [Permisos](../../../../rules/permisos.md) | Sí | T5 · Perder el acceso elimina el borrador y el aviso | useAssistantSession.ts | Al cerrarse la sesión del Asistente se vacía la caja |  |
| ★ [Base y migración, con dos versiones a la vez](../../../../rules/persistencia-ef.md) | No | Sin cambios de base ni de contrato | — | — | Revisado · sigue vigente |
| ★ [Datos personales, exportar, baja de la cuenta y fin de la membresía](../../../../rules/datos-personales.md) | No | Nada se persiste ni se transfiere a otra conversación | — | — | Revisado · sigue vigente |
| ★ [Auditoría](../../../../rules/auditoria.md) | No | Descartar un borrador no es un hecho del negocio | — | — | Revisado · sigue vigente |
| ★ [Crecimiento e históricos a diez años](../../../../rules/ciclo-de-vida.md) | No | No genera ni consulta datos crecientes · Solo lee el estado de la caja de escribir | — | — | Revisado · sigue vigente |

## 4. Reglas del negocio

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Validaciones y errores](../../../../rules/validacion.md) | No | Las validaciones del envío no cambian | — | — | Revisado · sigue vigente |
| ★ [Dos personas a la vez y no repetir](../../../../rules/concurrencia.md) | Sí | T6 · Un cambio en la bandeja no reemplaza el chat que tiene algo escrito | ChatsWorkspace.tsx | Buscar otro contacto no cierra el chat abierto | Hecho · front/src/modules/whatsapp/chats/components/ChatsWorkspace.tsx · front/src/modules/whatsapp/chats/pages/ChatsPage.test.tsx · buscar otro contacto no cierra el chat con algo escrito |
| ☆ [Fechas, montos, monedas, teléfonos e identificación fiscal](../../../../rules/fechas-y-zonas.md) | No | No muestra ninguno de esos datos | — | — | Revisado · sigue vigente |
| ☆ [Límites que se cambian en pantalla](../../../../rules/validacion.md) | No | No hay límites | — | — | Revisado · sigue vigente |

## 5. Pantallas

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Diseño aprobado](../../../../rules/documentacion.md) | Sí | T7 · Aplicar T23-Borrador y T23-Asistente, aprobados el 01/01/2027 | DraftSwitchDialog.tsx | Título, texto y botones iguales al tablero |  |
| ★ [Textos y traducciones](../../../../rules/textos-y-traducciones.md) | Sí | T8 · Textos propios en español e inglés | common.json | Las claves existen en los dos idiomas |  |
| ★ [Paginado, búsqueda y filtros](../../../../rules/paginado-y-busqueda.md) | Sí | T9 · Buscar o filtrar conserva el chat con algo escrito | ChatsWorkspace.tsx | La lista cambia y el chat sigue abierto | Hecho · front/src/modules/whatsapp/chats/components/ChatsWorkspace.tsx · front/src/modules/whatsapp/chats/pages/ChatsPage.test.tsx · la lista cambia y el texto sigue |
| ★ [Celular y accesibilidad](../../../../rules/tests.md) | Sí | T10 · En el teléfono, volver a la bandeja pregunta y nunca hay dos diálogos | useAssistantSession.ts | Una sola ventana a la vez y Escape la cierra | Hecho · front/src/modules/assistant/hooks/useAssistantSession.ts · front/src/modules/assistant/pages/AssistantHome.test.tsx · un solo diálogo también en el teléfono |
| ☆ [Marca](../../../../rules/integrarse-con-lo-comun.md) | No | Usa el diálogo de confirmación común, sin estilos propios | — | — | Revisado · sigue vigente |
| ☆ [Inicio](../../../../rules/integrarse-con-lo-comun.md) | Sí | T11 · El Asistente del Inicio usa la misma guarda que su panel | AssistantWorkspace.tsx | Nueva conversación pregunta si hay un archivo | Hecho · front/src/modules/assistant/components/AssistantWorkspace.tsx · front/src/modules/assistant/panel/AssistantPanel.test.tsx · nueva conversación pregunta también en el panel |
| ☆ [Ver cambios sin recargar](../../../../rules/concurrencia.md) | No | La relectura de la bandeja y del chat no cambia | — | — | Revisado · sigue vigente |

## 6. Avisos

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Campana y «Para resolver»](../../../../rules/integrarse-con-lo-comun.md) | No | No hay nada que resolver después | — | — | Revisado · sigue vigente |
| ☆ [Correo](../../../../rules/emails.md) | No | No se avisa por correo | — | — | Revisado · sigue vigente |
| ☆ [WhatsApp](../../../../rules/integrarse-con-lo-comun.md) | No | No se manda ningún mensaje | — | — | Revisado · sigue vigente |
| ☆ [Recordatorios y demoras](../../../../rules/trabajos-de-fondo.md) | No | Sin guardado no hay recordatorio | — | — | Revisado · sigue vigente |

## 7. IA

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Preguntar](../../../../rules/capas-y-flujo.md) | No | Un borrador sin mandar no es un dato que se pueda consultar | — | — | Revisado · sigue vigente |
| ★ [Pedir que lo haga](../../../../rules/capas-y-flujo.md) | No | Mandar, descartar o seguir escribiendo lo decide la persona en la pantalla | — | — | Revisado · sigue vigente |
| ★ [Ícono en la pantalla](../../../../rules/capas-y-flujo.md) | No | El ícono y el contexto compartido no cambian. El borrador no viaja como contexto | — | — | Revisado · sigue vigente |
| ★ [Usarlo desde Claude u otra IA](../../../../rules/integrarse-con-lo-comun.md) | No | Es una confirmación de la interfaz | — | — | Revisado · sigue vigente |
| ★ [Ayuda](../../../../rules/documentacion.md) | Sí | T12 · Explicar en el manual qué se conserva y qué se pierde | conversaciones.mdx | La guía dice lo mismo que el aviso | Hecho · docs/manual/asistente/conversaciones.mdx · front/src/modules/assistant/pages/AssistantHome.test.tsx · descartar no lleva el texto a la otra conversación |
| ★ [MCP](../../../../rules/api-http.md) | No | Sin operación nueva | — | — | Revisado · sigue vigente |
| ☆ [Por WhatsApp](../../../../rules/permisos.md) | No | El contacto no participa | — | — | Revisado · sigue vigente |
| ☆ [Reportes](../../../../rules/paginado-y-busqueda.md) | No | No hay datos para informar | — | — | Revisado · sigue vigente |

## 8. Por detrás

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ☆ [RabbitMQ](../../../../rules/rabbitmq.md) | No | Sin mensajes en cola | — | — | Revisado · sigue vigente |
| ☆ [Hangfire](../../../../rules/trabajos-de-fondo.md) | No | Sin trabajos programados | — | — | Revisado · sigue vigente |
| ☆ [Caché en Redis](../../../../rules/cache.md) | No | El estado es local | — | — | Revisado · sigue vigente |
| ☆ [Cuotas](../../../../rules/cuotas.md) | No | Sin pedidos nuevos | — | — | Revisado · sigue vigente |
| ☆ [Archivos](../../../../rules/archivos.md) | Sí | T13 · Un adjunto sin texto también se protege y al descartar no pasa a la otra conversación | useAssistantSession.ts | El archivo sigue adjunto al elegir seguir escribiendo | Hecho · front/src/modules/assistant/hooks/useAssistantSession.ts · front/src/modules/assistant/pages/AssistantHome.test.tsx · seguir escribiendo deja el archivo adjunto |
| ☆ [Formularios](../../../../rules/integrarse-con-lo-comun.md) | No | No cambia el envío de formularios | — | — | Revisado · sigue vigente |
| ★ [Paneles de Plataforma, si hay trabajos](../../../../rules/trabajos-de-fondo.md) | No | Sin trabajos | — | — | Revisado · sigue vigente |
| ★ [Registros](../../../../rules/logs.md) | No | Lo escrito nunca se registra | — | — | Revisado · sigue vigente |
| ★ [Volumen y varias copias](../../../../rules/rendimiento.md) | No | Sin efecto en el servidor | — | — | Revisado · sigue vigente |

## 9. Código

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Capas](../../../../rules/capas-y-flujo.md) | Sí | T14 · La pieza común no conoce módulos y cada módulo aporta su condición | DraftSwitchDialog.tsx | Los controles de dependencias del front siguen en verde |  |
| ★ [SOLID y responsabilidades](../../../../rules/capas-y-flujo.md) | Sí | T15 · Separar cuándo preguntar de cómo se pregunta | ConversationDraftGuard.tsx | La guarda decide por ruta y el diálogo solo muestra | Hecho · front/src/modules/whatsapp/chats/components/ConversationDraftGuard.tsx · front/src/modules/whatsapp/chats/pages/ChatsPage.test.tsx · abrir el mismo chat no pregunta |
| ★ [Patrones y piezas que ya existen](../../../../rules/duplicacion.md) | Sí | T16 · Reutilizar la guarda de cambios sin guardar y el diálogo de confirmación | useUnsavedChangesGuard.ts | Los editores que ya la usan no cambian | Hecho · front/src/shared/hooks/useUnsavedChangesGuard.ts · front/src/modules/whatsapp/chats/pages/ChatsPage.test.tsx · la guarda común frena el cambio de chat |
| ★ [Inyección de dependencias](../../../../rules/capas-y-flujo.md) | No | Sin servicios nuevos | — | — | Revisado · sigue vigente |
| ☆ [Librería antes que código propio](../../../../rules/duplicacion.md) | Sí | T17 · Frenar la navegación con el enrutador instalado | useUnsavedChangesGuard.ts | Atrás y los enlaces pasan por el mismo freno | Hecho · front/src/shared/hooks/useUnsavedChangesGuard.ts · front/src/modules/whatsapp/chats/pages/ChatsPage.test.tsx · el enlace para volver a la bandeja pregunta |

## 10. Cierre

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Pruebas que pueden fallar](../../../../rules/tests.md) | Sí | T18 · Cubrir mensaje, nota, adjunto, Escape y descarte | ChatsPage.test.tsx | Sin la guarda, el texto se pierde y la prueba falla | Hecho · front/src/modules/whatsapp/chats/components/ConversationDraftGuard.tsx · front/src/modules/whatsapp/chats/pages/ChatsPage.test.tsx · mensaje, nota y descarte, en computadora y teléfono |
| ★ [Manual y documentación](../../../../rules/documentacion.md) | Sí | T19 · Actualizar los chats y las conversaciones del Asistente | chats.mdx | Para probar incluye descartar y conservar | Hecho · docs/manual/whatsapp/chats.mdx · front/src/modules/whatsapp/chats/pages/ChatsPage.test.tsx · el aviso dice lo mismo que la guía |
| ★ [Qué se le muestra a Ezequiel](../../../../rules/tests.md) | Sí | T20 · Mostrar el aviso en los chats y en el Asistente | DraftSwitchDialog.tsx | Comparar con los tableros en computadora y teléfono |  |
