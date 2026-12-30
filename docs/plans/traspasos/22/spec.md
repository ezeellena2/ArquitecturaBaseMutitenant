# Ampliaciones del traspaso 22 · spec complementaria

**Estado:** en curso · Producto, [diseño](#diseño-aprobado-del-traspaso-22) y [orden](#secuencia-de-implementación) aprobados el 16/12/2026. Visor y recuperación del envío verificados. El borrado definitivo de catálogos se limita al entorno de desarrollo. Esta spec complementa los contratos de las áreas existentes, sin constituir una etapa. [Hoja de ruta](../../plan-de-desarrollo.md) · [Decisiones 317–324](../../formularios/hoja-de-ruta.md#decisiones-del-traspaso-22).

## Qué leer ✓

Consultar el [plan vigente](plan.md) y la [comparación de origen](spec-parte-contraste.md) antes de retomar una operación.

1. [Comparación y ejemplos de origen](plan.md). Validar las rutas previstas contra el contrato multitenant de cada entrega.
2. [Canal de WhatsApp](../../../features/whatsapp-flows.md), [entrega](../../../features/whatsapp-entrega.md), [Asistente del canal](../../../features/asistente-whatsapp.md), [configuración de IA](../../../features/asistente-configuracion.md), [catálogos](../../../features/formularios-catalogos.md) y [respuestas](../../../features/formularios-respuestas.md). Los archivos y pruebas de referencia están en Pasos.
3. [Permisos](../../../rules/permisos.md), [aislamiento](../../../rules/multitenancy.md) y [módulos](../../../rules/modulos-habilitados.md) determinan quién actúa y ve el resultado. Aplicar [guardado](../../../rules/guardado.md), [idempotencia](../../../rules/idempotencia.md), [archivos](../../../rules/archivos.md), [concurrencia](../../../rules/concurrencia.md), [caché](../../../rules/cache.md) y [trabajos](../../../rules/trabajos-de-fondo.md) a la ejecución y la recuperación.

## Qué se construye

### Secuencia de implementación

Rige el [orden aprobado el 16/12/2026](../../plan-de-desarrollo.md#orden-aprobado-del-traspaso-22). Contrato primero. Validar con datos ficticios antes del piloto. Registrar en [H01](../../almacenamiento/10-almacenamiento-hibrido/plan.md) el destino, las transacciones y la recuperación antes de cerrar cambios de persistencia. La integral local de [Formularios](../../formularios/hoja-de-ruta.md) conserva sus pruebas diferidas.

| Decisión | Cuándo avanzar | Condición para habilitar |
|---|---|---|
| 324 · KAN-664 | Visor y tarjeta empresarial verificados. | Dos fotos, distinta procedencia, zona y ausencia de datos. Sin nueva API ni migración. |
| 320 · Catálogos | K0–K6. En desarrollo se puede confirmar la eliminación de un catálogo local nunca usado con historial continuo. Para habilitarla en otros entornos, ver [qué falta](spec-parte-catalogos.md). | Bloquear ante historial insuficiente o alta concurrente. Preservar descarte de propuestas. |
| 318 · Asistente | Tras 324 y 320, en paralelo con 321. Configuración, claves y capacidades → prueba de herramientas → chat OpenAI → Gemini. Mantener Anthropic y voz actual. | Lectores de ambas versiones compatibles antes de escribir valores nuevos. Calificar por proveedor y capacidad en piloto autorizado, con prueba de rotación, límites y recuperación sin doble cargo. |
| 321 · WhatsApp | [KAN-667](https://ezequielellena0003.atlassian.net/browse/KAN-667) verificado para el envío existente. Tras 324 y 320, ofrecer retomar la conversación o enviar el Flow por plantilla. | Dos operadores y pérdida de respuesta deben recuperar el mismo envío por identidad. Verificar plantilla, ventana, baja y costo con Meta en I1 o piloto autorizado antes de activar. |
| 317 · Formularios | Después de 321 por prioridad. Dentro de ventana funciona con Anthropic sin depender de Gemini ni de la plantilla. | Modo y publicación → texto → resumen, corrección y confirmación → pausa, descarte y límites → audio, foto y documentos. Probar cortes y duplicados en cada paso, aislamiento, traslado y piloto antes de activar. |
| 322 · KAN-784 | El [K0 de KAN-477](../../integraciones/bases-externas-por-tunel/plan.md#kan-784--alcance-por-empresa) valida D3 tras MCP y T22. La decisión de alcance está cerrada. Tras K0, ADR y K1 propio. Implementar tras SQL-K1 y H01. | Validar los cinco puntos, aislamiento de empresa, suspensión y recuperación. KAN-803/804 consumen después las consultas autorizadas. La disponibilidad de SQL no condiciona N0. |
| 319 · Plataforma | Un solo [desarrollo](../../trabajos-de-fondo/10-tareas-de-plataforma/plan.md) con el panel de colas, sin esperar E10. Primero ver; después, guardar un horario y ejecutar, según los [modos por tarea](../../despliegue/10-contrato/plan.md#matriz-por-tarea). Integrar con el calendario de J1–J3. | En I1 probar que guardar no ejecuta y que el disparo manual y el vencimiento coincidentes producen un solo efecto entre réplicas. |
| 323 · KAN-825 | En [MS](../../modulos-y-suscripciones/spec-parte-pasos-y-verificar.md#kan-825--reactivación-de-whatsapp), tras validar K0 y fijar K1. B4 determina el último derecho, B10/B11 retienen y revalidan, F2 refleja el estado. | Antes de reanudar, impedir que consumidores antiguos procesen entradas retenidas. Registrar una vez cada respuesta de Flow válida aceptada antes del corte, sin activar el bot. Revisión humana de mensajes comunes, con 321 fuera de ventana. |

### Conversación y ventana

**Referencia visual de 317.** En [V4E](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e9420af0bcd01fb9027b9c428813fae1bcd069b/docs/design/estudio/V4E-Plataforma/README.md) E04 revisa compatibilidad de WhatsApp antes de publicar. E10 distingue los máximos del Asistente del tope de carga conversacional previsto por 317. Probar con C09 y C19 sin inferir que el tope ya está operativo. [V4B](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/43dcafcd5f74151b3bb38a9feb4c5ef48e696426/docs/design/estudio/V4B-Editor/README.md) aprobada el 17/12/2026. B09 presenta la oferta, B17 informa el resultado y B18 selecciona modalidad por versión. B12 corresponde al diseño solicitado desde WhatsApp. Para la respuesta usar [V4C](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f65db7a9b1bdab752dec1bfaa4ec012a49741143/docs/design/estudio/V4C-Carga/README.md) aprobada el 17/12/2026. C07 exige otro resumen al corregir. C08 separa seguimiento y lectura de valores, limita el descarte a la pausa con control vigente y lo bloquea con recibo incierto. C09 distingue el límite por carga de los topes de chat y del presupuesto. C12 conserva la revisión externa. Conservar los perfiles y requisitos de disponibilidad de esta sección.

- **321.** Dentro de ventana conservar el envío directo. Fuera de ventana ofrecer por separado retomar con respuesta rápida y enviar el Flow. Mostrar destinatario, número, idioma, plantilla, vista previa y posible cargo. Si cierra mientras se edita, conservar los datos y pedir nueva confirmación. Nunca convertir un texto en envío pago por cuenta del operador.
- Comprobar cuenta, finalidad, baja, número, idioma, estado aprobado, identificación exacta del Flow, versión y pantalla inicial antes de reservar y al despachar. Separar falta de aprobación, indisponibilidad temporal y revocación. Si solo admite conversación, no ofrecer la plantilla de Flow. El envío no abre la ventana. Conservar también la opción de retomar y esperar la respuesta. No sustituir el número de la organización por el de Plataforma.
- **317.** Validar antes de publicar. «Solo en la app» mantiene reglas generales. Solo conversación conserva controles comunes y conversacionales, sin generar Flow ni aplicar sus restricciones en `FormPublicationPolicy`, listas, archivos o preguntas. Solo Flow aplica su perfil. Ambos requieren ambos perfiles, explican incompatibilidades y capturan una sola vez por intento. Mantener versión, destinatarios y `AppOnly` durante la transición.
- **Participante.** Respetar número, equipo, formulario y versión. Internos requiere identidad vinculada y habilitada para cargar. Clientes admite contacto sin cuenta cuando corresponda. Vincular una cuenta Personal no otorga acceso a la organización. Procesar la ráfaga en orden. Resolver botones deterministas sin llamada al modelo. Para texto, audio, foto o documento, usar solo capacidades habilitadas, asociar cada archivo a su pregunta y pedir aclaración ante ambigüedad.
- **Confirmación.** Preguntar faltantes visibles, presentar resumen, corregir, quitar adjuntos o cancelar sin cerrar el chat. Conservar la carga manual de ítems (181) y la validación por fila. La excepción de carga automática de documentos no autoriza confirmar una conversación. Una corrección invalida el resumen anterior. Si cambia la versión, comprobar primero si ya se guardó. Si no se guardó, conservar solo datos compatibles y exigir otro resumen. Si el permiso o canal se pierde, impedir la captura. En Mensajes B2C conservar solo el diálogo vinculado autorizado. Mostrar en Mis respuestas después de confirmar y guardar, según autoría. Adjuntos temporales en `StoredFiles` con acceso restringido, vínculo al confirmar y limpieza al descartar o vencer, respetando retención y recibos inciertos.
- **Operador.** Ver estado en la bandeja autorizada. Para ver valores exigir además lectura de respuestas. Descartar solo en pausa con control de la conversación, confirmación y revisión vigente. Respetar el límite del agente dentro del techo de Plataforma. Un recibo incierto impide descartar, reiniciar o prometer cancelación hasta conciliar.
- **Pase de 317 · decisión 340.** Conservar el borrador al alcanzar el tope de la carga. Si la organización configuró expresamente el pase al equipo para ese caso, derivar al equipo elegido. Sin esa regla ni pedido de la persona, el tope por sí solo no deriva. Probar ambos casos y el pedido expreso de asistencia, sin duplicar el pase ni registrar una respuesta sin confirmar. Ver [decisión 340](../../formularios/hoja-de-ruta.md#traspaso-23).

### Proveedores y modelos

Conservar Anthropic y la selección actual de voz. Habilitar primero chat OpenAI y después Gemini. Evaluar DeepSeek, Alibaba y otros con la misma batería de calidad, latencia, costo, privacidad y errores. No habilitar destinos arbitrarios ni sustituciones automáticas de proveedor. El piloto usa datos ficticios y requiere autorización para consumo real.

Plataforma califica por proveedor y finalidad (chat, WhatsApp, documentos, autoría y carga conversacional). Validar herramientas con resultado controlado, esfuerzo, visión y archivos. Resolver modelo habilitado y credencial del mismo proveedor y propietario. Si falta capacidad, bloquear esa operación y explicar el motivo. Organización elige clave propia u oferta habilitada. Personal solo usa Plataforma. Voz OpenAI sigue independiente a cargo de Plataforma. Mostrar disponibilidad, origen y consumo incluso con clave propia de texto.

**318 · OpenRouter.** Aplicar el [contrato compartido de P2](../../inteligencia-artificial/etapas/ia-p2-proveedores/spec.md#contrato-). Mantener la selección del modelo en Funcionamiento. La conexión de Plataforma se gestiona en Integraciones y queda disponible para Soporte y otros módulos incluso sin el Asistente. Separar la clave opcional de cada organización y comprobar su alcance antes de cada llamada.

Cambiar proveedor, región o destino invalida la reutilización de la clave. Mostrar solo estado de credencial. Sellar en el turno el propietario de la clave, conexión, revisión, modelo y tarifa. Si cambia la autorización, impedir el siguiente paso y conciliar el ya intentado. Recuperar un corte por identificador de solicitud sin repetir cargos. Mantener límites, política de clave propia y registro de consumo.

### Catálogos

La pareja A16 de [V4A](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/da83aa32a50bf22b327a7ab51447b72aa57e960f/docs/design/estudio/V4A-Formularios/README.md) aprobada el 17/12/2026 actualiza la presentación de T22R-Catalogos en escritorio y celular. A08–A09 distinguen falta de referencias actuales y permiso para consultar usos. La evidencia histórica de 320 sigue siendo necesaria.

BC1-A exige demostrar que el catálogo local nunca se usó. Excluir orígenes externos y propuestas pendientes. Informar cuántas opciones propias desaparecerán. Ocultar datos de dependencias privadas. Conservar descarte de propuestas y decisión 129 (borrar opción sin uso, permitir baja si está usada).

Registrar una marca irreversible de uso en la transacción que incorpora la referencia. Reconstruir con borradores, formularios borrados, versiones retiradas, reglas, respuestas, campos y opciones dependientes y datos de persona incluso inactivos. Si falta evidencia, bloquear. Reutilizar `FormDraftEditor.LockReferencesAsync` y los bloqueos de catálogo en orden común. Revalidar revisión e historial antes de eliminar dependientes propios y auditar en una transacción. Ante conflicto conservar y explicar.

El [contrato de Catálogos y sus pruebas](spec-parte-catalogos.md) detalla la validación de la continuidad local. El listado comprueba el nombre y la revisión de la ficha antes de confirmar. El editor exige guardar o descartar los cambios. Ante un conflicto se requiere una nueva confirmación. Con E26 probar también la asignación simultánea a una carpeta en ambos órdenes.

### Visor de respuestas

La referencia visual de 324 es D15 de [V4D](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/41b07d4a30f01ba2836f15e219e00abb8b694bbd/docs/design/estudio/V4D-Resultados/README.md) aprobada el 17/12/2026. D04 y D06 conservan el acceso propio y D14 el contexto del mensaje en Internos. D16 y D18 vuelven a verificar el acceso al archivo o destino.

En Respuestas y Mis respuestas usar `location.submittedAtUtc`, «Fecha de respuesta» y «Response date», con formato y zona personales. Varias fotos comparten fecha. `PhotoViewer` recibe el significado de la fecha. En Chats empresariales, si `FormResponseFiles` solo conoce `message.createdAtUtc`, indicar «Fecha del mensaje». Sin ampliar archivos de Personal ni alterar los demás usos, incluido video de Soporte S3. Omitir fecha de respuesta en borrador y respetar ausencia de dato.

Sin extraer EXIF ni adquirir datos personales. Solo identificar captura con fuente fiable independiente de recepción y subida.

## Pantallas ✓

### Diseño aprobado del traspaso 22

**Aprobación del usuario · 16/12/2026.** De los 46 tableros aprobados, [T22R](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e36c67a9a4e4e16ad16a3df0e1360add869bc8e/docs/design/estudio/T22R-Modalidad/canvas.json) aporta 34 y [E26](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e36c67a9a4e4e16ad16a3df0e1360add869bc8e/docs/design/estudio/E26-CM1/README.md) otros 12. Son 23 pares de escritorio y teléfono en Genérico, Nexobyte, Tower Travel y Del Sud, 184 combinaciones. Cada ID incluye su par `M-`. Los manifiestos fijan la fuente y `controles.*.revisiones`. **Los cuatro pares de SQL quedan sujetos a K0 de KAN-477.**

T22R prevalece sobre los [32 originales](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f434fe936b75d4363d041e8bd2d4a862a6ef5eb7/docs/design/estudio/T22-Modalidad/canvas.json) en lo modificado. Conservar los casos anteriores compatibles. Los ajustes se recorren en [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e36c67a9a4e4e16ad16a3df0e1360add869bc8e/docs/design/recorridos/ajustes-traspaso22-escritorio.json) y [teléfono](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e36c67a9a4e4e16ad16a3df0e1360add869bc8e/docs/design/recorridos/ajustes-traspaso22-telefono.json), 32 pasos por tamaño. Cada entrega absorbe sus casos en la galería y el recorrido propios.

| Decisión | Tableros aprobados | Qué contrastar al implementar |
|---|---|---|
| 317 · Formularios y WhatsApp | `T22R-Modalidad`, `T22R-Participante`, `T22R-Carga`, `T22R-Limites` | Modo, compatibilidad y publicación por versión. Contacto sin navegación interna, corrección, adjuntos y confirmación única del resumen vigente. Franja en Chats, adjuntos vencidos, lectura restringida, pausa y descarte. En Personal, diálogo vinculado y respuesta solo al guardar. En Límites, ubicar junto a los demás topes el de mensajes de la persona por carga y comprobar el pase con regla expresa y su ausencia sin regla ni pedido. |
| 318 · Asistente | `T22R-Proveedor`, `T22R-Modelos` | Credencial propia o de Plataforma, cambio de destino, capacidades, prueba de herramientas, costo, voz de Plataforma, propósito sin modelo e incertidumbre. Personal solo recibe la oferta habilitada. |
| 319 · Plataforma | `T22R-Tareas`, `T22R-Horario` | Lista, programación, permisos independientes, historial y confirmación para ejecutar. Separar aceptación de resultado y contemplar coincidencias de horario. |
| 320 · Catálogos | `T22R-Catalogos` | Acción en listado y editor, motivo accesible sin revelar dependencias privadas, cantidad de opciones propias, confirmación y uso concurrente. |
| 321 · WhatsApp | `T22R-Plantilla` | Retomar o enviar el Flow exacto. Revisar destinatario, número, idioma, vista previa, costo aproximado, sin tarifa y sin plantilla compatible aprobada. Conservar el borrador si se cierra la ventana. |
| 322 · KAN-784 en KAN-477 | `T22R-Bases`, `T22R-Conexion`, `T22R-Consulta`, `T22R-Asistencia` | Mantener el selector BX de túnel. Mostrar alcance en lista, edición, prueba y asistencia. Verificar certificado y destino antes de probar. En el constructor elegir origen, columnas y filtros tipados, revisar y aprobar. Suspender al cambiar el esquema o retirar la empresa. Descartar pruebas antiguas. |
| 323 · KAN-825 | `T22R-Reactivar`, `T22R-Pendientes` | Módulos refleja el derecho efectivo. La bandeja autorizada resuelve mensajes comunes anteriores vigentes. Un Flow válido se registra sin pasar por la bandeja de revisión. Distinguir contacto nuevo, eco conciliado, vencimiento, resolución concurrente y entrega incierta. |
| 324 · KAN-664 | `T22R-Visor` | Fecha de respuesta en ambas vistas y al cambiar de foto. En la tarjeta empresarial distinguir fecha del mensaje. Cubrir borrador, zona, ausencia de dato y captura solo con fuente fiable. |

Importes y topes son ejemplos. Conservar Soporte, Centro y MS. Comprobar en la galería tipografía local sin red, Tinta compacta, `Picker`, `RowActions` con motivo accesible y confirmación sin superponer diálogos, `ListCard` y `DetailGrid` con rótulos, fechas regionales con coma (205, 209, 211, 261–263). Si K0 u otro cambio altera la vista aprobada, presentar solo la diferencia.

## Contrato ✓

Rutas previstas para contrastar con OpenAPI. Conservar la semántica publicada.

| Operación | Entrada y salida previstas |
|---|---|
| `PUT /api/organization/forms/{id}/draft` | Modos por versión y revisión del borrador. |
| `POST /api/organization/forms/{id}/publications` | Configuración sellada, incompatibilidades localizadas y estado por canal. |
| `GET /api/organization/whatsapp/customers/conversations/{id}/load` y `GET /api/organization/whatsapp/internal/conversations/{id}/load` | Estado y detalle autorizado. Captura y confirmación por webhook existente. |
| `POST /api/organization/whatsapp/customers/conversations/{id}/load/{loadId}/discard` y `POST /api/organization/whatsapp/internal/conversations/{id}/load/{loadId}/discard` | Descarte con revisión y control manual. |
| `GET /api/organization/whatsapp/customers/conversations/{id}/forms` y `GET /api/organization/whatsapp/internal/conversations/{id}/forms` | Separar ventana y disponibilidad. Listar fuera de ventana cuando el canal admita plantillas. Indicar por formulario la compatibilidad o el motivo de bloqueo. |
| `GET /api/organization/whatsapp/customers/conversations/{id}/template-options` y `GET /api/organization/whatsapp/internal/conversations/{id}/template-options` | Proyectar las aprobadas por cuenta WABA, formulario, versión, Flow, pantalla e idioma o motivo de ausencia. Previsualizar sin efecto. Reutilizar `WhatsAppCostResolver` y `TemplateDialog`. Conservar `estimatedCost`, `isApproximate` y el estado sin tarifa cuando el importe sea nulo. La 296 informa consumo posterior. |
| `POST /api/organization/whatsapp/customers/conversations/{id}/templates` y `POST /api/organization/whatsapp/internal/conversations/{id}/templates` | Retomar con respuesta rápida aprobada. Esperar la respuesta del contacto. |
| `POST /api/organization/whatsapp/customers/conversations/{id}/forms` y `POST /api/organization/whatsapp/internal/conversations/{id}/forms` | Fuera de ventana exigir selección explícita de plantilla, versión, idioma y Flow exactos. Conservar la correlación de recibo e intento de KAN-667. Conservar la clave si hay duda. Otra tarjeta no prueba el envío. |
| `GET /api/organization/whatsapp/customers/conversations/{id}/pending-inputs` y `GET /api/organization/whatsapp/internal/conversations/{id}/pending-inputs` | [MS clasifica antes de listar](../../modulos-y-suscripciones/spec-parte-pasos-y-verificar.md#kan-825--reactivación-de-whatsapp). Mensajes vigentes paginados. |
| `POST /api/organization/whatsapp/customers/conversations/{id}/pending-inputs/{entryId}/resolution` y `POST /api/organization/whatsapp/internal/conversations/{id}/pending-inputs/{entryId}/resolution` | Resolver con revisión y decisión. Vincular una salida normal o plantilla, separada de la entrega incierta. |
| `GET /api/organization/assistant/settings` y `GET /api/platform/assistant/settings` | Leer capacidades por propósito y estado sin secretos. |
| `PUT /api/organization/assistant/settings` y `PUT /api/platform/assistant/settings` | Cambio versionado y recuperable por ámbito y operador. |
| `GET /api/platform/assistant/models` | Oferta del catálogo de Plataforma. |
| `POST /api/organization/assistant/settings/checks` y `POST /api/platform/assistant/settings/checks` | Prueba controlada del proveedor y sus herramientas. |
| `GET /api/organization/assistant/settings/checks/{requestId}` y `GET /api/platform/assistant/settings/checks/{requestId}` | Recuperar prueba del mismo operador y ámbito. |
| `GET /api/organization/assistant/settings/changes/{requestId}` y `GET /api/platform/assistant/settings/changes/{requestId}` | Recuperar cambio del mismo operador y ámbito. |
| `GET /api/organization/forms/catalogs/{id}/deletion` | Elegibilidad, revisión y motivos filtrados. |
| `DELETE /api/organization/forms/catalogs/{id}/deletion?version=` | Eliminar con revisión tras revalidar el historial. |
| `DELETE /api/organization/forms/catalogs/{id}` | Conservar el descarte exclusivo de propuestas. |
| `GET /api/organization/forms/{id}/records/{recordId}` y `GET /api/organization/forms/{id}/own-records/{recordId}` | Conservar permisos, miniatura y descarga. Sin cambios de API. |
| Tareas y SQL | [Contrato de Plataforma](../../despliegue/10-contrato/plan.md#tareas-configurables-de-plataforma) y [K1 de KAN-477](../../integraciones/bases-externas-por-tunel/plan.md#kan-784--alcance-por-empresa). K0 precede al contrato SQL definitivo. |

POST que crea, ejecuta o envía con Idempotency-Key por operación, actor y ámbito, comparando el contenido. Webhooks por identidad estable del proveedor y cuenta. PUT con revisión e identificador recuperable para cambios de conexión. No registrar payloads, claves, enlaces o identificadores personales. ProblemDetails con code y traceId. Usar errores existentes donde coincidan. Distinguir entrada inválida (400), permiso ausente (403), recurso ajeno o módulo ausente (404), edición o resolución concurrente (409), límite (429) y dependencia temporalmente indisponible (503). Una aceptación pendiente devuelve su identificador y estado consultable.

## Datos ✓

Diseño lógico sujeto a H01 y al contrato de cada entrega. PostgreSQL conserva la autoridad. Organización desde el contexto autenticado o la resolución confiable del canal. Ningún identificador del cliente elige base ni organización. Datos operativos privados con ITenantOwned, RLS y protección de cambio de organización. Plataforma entra a pedido con autorización, motivo y SecurityEvent antes de ITenantScope. Conservar la separación de sus datos globales.

| Dueño | Persistencia e invariantes |
|---|---|
| Formularios y WhatsApp | En 317 y 321, trasladar con la organización el estado de la captura, vínculos, reservas y recibos. Conservar la atomicidad del cambio y su señal. Modos de versión aditivos. Carga con identificadores UUID de conversación, versión y recibo, estado, revisión, resumen protegido y vencimiento UTC. Una activa por organización, número y conversación. Un recibo por efecto. Referencias a StoredFiles. En cancelación o caducidad liberar solo adjuntos temporales sin vínculos vigentes. Índice por estado y vencimiento. El módulo de captura valida por puerto neutral. |
| Reactivación y salida | Identificar período de suspensión, entrada y resolución única. Conservar solo durante la retención aplicable. Reutilizar la cola de salida y su clave de efecto para la plantilla, con identidad de cuenta, versión e idioma. No duplicar cuerpos privados en la auditoría. |
| Asistente | Catálogo global y conexiones separadas por propietario. Secretos cifrados, revisión y comprobantes de prueba y cambio por ámbito y solicitud. Conservar la liquidación del turno y su identidad al recuperar. |
| Catálogos y fotos | Trasladar con la organización catálogos, claves de alta y marcas de uso. Reutilizar referencias, revisión e historial. Si falta evidencia histórica bloquear el borrado. Sin tablas para el rótulo del visor. |
| Plataforma y SQL | Política y ejecuciones según K1 de E10. CompanyId opcional con integridad dentro de la organización en KAN-477. Al retirar la empresa, mantener la restricción y suspender. |

Agregar y leer antes de escribir modos o proveedores nuevos. Mantener lectura de `AppOnly` y escritura compatible durante la transición. Activar cada capacidad nueva cuando todos los lectores y consumidores sean compatibles. Un cliente antiguo no puede borrar modalidades, ampliar alcance, reactivar mensajes o descartar una credencial por omisión. Antes de activar KAN-825 impedir que un consumidor antiguo procese entradas retenidas. Migrar por familia y conservar un productor activo. En el retorno mantener las entradas protegidas hasta contar con un lector compatible.

Para trabajo nuevo usar el puerto común, outbox y señal RabbitMQ según [ADR 0083](../../../decisions/0083-transporte-rabbitmq.md). Entrada y resumen se ordenan por conversación. Salida por destinatario y efecto. Revisión por organización e intervalo de suspensión. Tareas por destino y ocurrencia. SQL por conexión, alcance y revisión. Sin consultas periódicas de descubrimiento. Reservas breves, proveedor fuera de transacción y cierre por token vigente. Reentregar recupera el recibo. Si el resultado externo es incierto bloquear repetición y conciliar. Las lecturas del visor y los cambios locales de catálogo no necesitan un consumidor nuevo.

Redis comparte caché por generaciones, destino, ámbito y revisión. Su pérdida en una réplica no concede permisos, duplica cargos ni libera reservas. Aplicar [traslado y recuperación](../../almacenamiento/10-almacenamiento-hibrido/plan.md) antes de abrir el destino.

## Pasos ✓

[Orden aprobado](#secuencia-de-implementación). Contrato y prueba dirigida por entrega. Conservar las regresiones de 324 y KAN-667. Completar las pruebas de cada ampliación antes de cerrarla.

| Entrega | Back y referencia | Front y referencia | Prueba dirigida |
|---|---|---|---|
| 324 | DTO existente | RecordFiles, FormResponseFiles, FormMessageCard, PhotoViewer es/en | PhotoViewer.test y FormRecordsPage.test, dos fotos, zona, chat y Personal sin adjuntos nuevos |
| 320 | BusinessFormCatalogsController y FormCatalogRepository | CatalogsPage, CatalogEditorPage y RowActions | FormCatalogProposalTests y CatalogEditorPage.test, historial, alta concurrente por origen, dependencia privada, descarte y convivencia con la versión anterior. No habilitar el borrado mientras una versión pueda registrar uso sin dejar la marca histórica |
| 318 | AssistantModelCompatibilityPolicy, AssistantChannelModelPolicy, AssistantAuthoringModelPolicy y voz | AssistantSettingsEditor y Plataforma | AssistantModelCatalogTests, AssistantProviderAdapterTests y AssistantSettings.test, clave propia y global por propósito, rotación, falta de herramientas y cero cruces de claves |
| 321 | WhatsAppFormSendPolicy, WhatsAppFormSendService, selector y salida | SendFormDialog y TemplateDialog | WhatsAppFormSendServiceTests.ReplyLoss y SendFormDialog.test, KAN-667 con dos operadores, ventana cerrada, otra WABA, revocación y sin tarifa |
| 317 | FormPublicationPolicy, IStructuredFormSource, WhatsAppFlowPrefillPolicy, ConversationAgentService. Primero texto, después medios | Editor, detalle de chat y límites de agente | Extender WhatsAppFormSendServiceTests.ChatPrefill y ChatsPage.test, los cuatro modos, lectores anteriores, archivos al cancelar, Mensajes B2C, corregir, republicar y repetir confirmación en dos copias |
| 322 | KAN-477 K0, K1 y B1–B6. Preparar el alcance para KAN-803/804 | F1–F3 y BX-Conexion | Prueba Norte y Sur de KAN-784 y AV-10B |
| 319 | E10 B13, ScheduledJobRegistration y ScheduledJobLocks | F8, patrón de ajustes de Plataforma y diálogo con revisión | ScheduledJobClusterTests e I1, dos operadores, mismo vencimiento y horario repetido |
| 323 | B4, B10 y B11, WhatsAppModuleActivationObserver, WhatsAppInboundService y WhatsAppFlowReplyService | F2 y bandeja autorizada | WhatsAppOrganizationInboundTests y ChatsPage.test, dos reactivaciones y una resolución por entrada |

## Acciones del asistente ✓

Aplicar [0068](../../../decisions/0068-acciones-del-asistente.md) y [0074](../../../decisions/0074-ia-integral-reportes-y-mcp.md). Se conservan acciones y datasets autorizados del área. Estas ampliaciones no dan acceso implícito a secretos, conversaciones o mandatos programados.

| Operación | Acceso y permiso | Acción y confirmación | Lectura y reporte | MCP externo | Prueba |
|---|---|---|---|---|---|
| Borrador de modos | Forms, B2B, forms.manage | Extender la preparación del editor, guardar allí | Modos de versión con forms.read, sin datos de respuestas | No publicar desde la propuesta | 317, lector anterior |
| Publicar | Forms, forms.publish | Confirmación en editor | Estado autorizado de versión | Sin nuevo disparo remoto del canal | 317, pregunta incompatible |
| Proponer y confirmar carga | Participante habilitado del canal y formulario | El modelo propone, el contacto confirma | Solo la respuesta final entra en reportes existentes | Sin suplantar al contacto | 317, botón viejo |
| Leer o descartar carga | WhatsApp, permiso de bandeja y equipo. Valores con formrecords.read, descarte bajo control manual | Sin acción autónoma sobre borradores privados | Sin dataset de carga en curso | Excluido por privacidad | 317, cambio de equipo |
| Previsualizar o enviar | whatsapp.customers o whatsapp.internal y autorizaciones del formulario y número | Operador confirma el envío con costo | Estado de entrega y consumo existente | Sin envío nuevo por máquina | 321, plantilla retirada |
| Configurar o probar IA | En el Asistente, assistant.configure o platform.assistant.configure según titular. Para OpenRouter, settings.manage o platform.settings.manage en su ámbito | Solo administrador por credencial y costo | Capacidades autorizadas y gasto existente, sin secretos | Sin redirección de claves ni gestión de secretos por MCP | 318, otra organización |
| Consultar, programar y ejecutar | Plataforma, con un permiso para ver, otro para cambiar y otro para correr | El operador pregunta por el Asistente. Un cambio se prepara por chat y se confirma en la pantalla, con segundo factor | Estado e historial, sin datos de una organización | Una organización, nunca. El operador, desde su propio programa y solo para consultar | 319, operador lector |
| Verificar y borrar catálogo | formcatalogs.manage, motivos filtrados por acceso | Solo humano para el borrado irreversible | Sin divulgar dependencias privadas | Mantener únicamente las capacidades anteriores | 320, historial insuficiente |
| Configurar, definir y probar SQL | externaldatabases.manage y empresa efectiva, o asistencia auditada | Credenciales e identidad solo en configuración | Metadatos autorizados sin filas | Sin publicar credenciales ni SQL | 322, retiro de empresa |
| Consultar SQL | Mandato de lectura aprobado y ámbito vigente | Inicio usa consulta declarada, sin SQL libre | Solo resultados permitidos, sin dataset general del ERP | Sin reexportación automática | 322, revocación |
| Revisar y resolver mensajes | Operador de bandeja y equipo vigentes | Exclusivo del operador, sin bot retroactivo | Estado y motivo autorizados, sin exportar contenido | Sin resolución técnica | 323, doble acción |
| Ver foto | formrecords.read o acceso propio a la respuesta | Sin acción nueva por ser presentación | Fecha del detalle existente | Sin acceso nuevo a archivos | 324, respuesta ajena |

## Qué verificar al arrancar ✓

Contrastar cada fila con OpenAPI, capacidades, permisos, tableros, transporte, historial, ventanas y retención. Validar K0 de SQL. Antes de confiar en la automatización aplicar las [pruebas de arneses](plan.md#controles-de-planificación).

## Decisiones tomadas

Rigen 317–324 con las precisiones aprobadas el 16/12. Se conservan ambos túneles, KAN-476, Soporte y Centro.

## Fuera de esta etapa

Sin prellenado automático de bloques, proveedores arbitrarios, SQL libre, publicación autónoma, extracción de metadatos ni segundo planificador.

## Cómo se cierra ✓

Cada dueño verifica contrato, aislamiento en dos organizaciones y dos empresas, cambio a Personal, revocación con trabajo en vuelo, apagado y retiro del módulo. Probar competencia de dos copias, fallo parcial de Redis, versiones simultáneas, traslado y recuperación por efecto. Comprobar 404 ajeno y 403 por permiso insuficiente. Medir consultas y consumo en reposo. Para interfaz, contrastar las vistas de la entrega con las cuatro marcas a 1440 y 390, comprobar 768 y 320, teclado, lector, ambos idiomas, vacío, fallo, reintento y conflicto sin perder el borrador. La aprobación visual no certifica las traducciones, los proveedores ni la implementación.

Actualizar ficha, matriz, manual y casos del área al implementar. Ejecutar la integración de Meta y de IA solo con autorización y en el hito correspondiente. Los dobles no certifican el proveedor real. Registrar el cierre en la entrega responsable sin repetir verificaciones del bloque anterior.
