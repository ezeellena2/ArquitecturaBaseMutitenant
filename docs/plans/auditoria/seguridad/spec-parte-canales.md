# Seguridad · Navegador, datos, canales y operación

**Estado:** en curso · Catálogo para la [especificación](spec.md) y el [plan](plan.md). Ningún resultado está acreditado.

V identifica ejemplos del video y A controles adicionales. El orden 1, 2 o 3 indica prioridad de incorporación. El control depende del cambio, incluso cuando su orden es 3. Q identifica la [pregunta que lo activa](spec-parte-preguntas.md). Aplicar también los demás disparadores del flujo. Los enlaces son antecedentes que hay que contrastar con las aserciones reales.

Cada fila es una prueba de comportamiento y una prueba del arnés. Primero ejecutar el caso permitido y luego el escenario indicado. Con el mismo identificador, alimentar al detector con un resultado sintético que contenga la desviación descrita. Exigir que el detector la rechace, que acepte el resultado correcto y que diagnostique la falta de cualquiera de los dos. Un simulacro valida la detección, nunca sustituye al caso real.

Sección generada desde el [catálogo](../../../../scripts/arneses/seguridad/catalogo.mjs). [Cómo actualizarla](../../../../scripts/arneses/seguridad/instrucciones.md).

<!-- catálogo -->
## A17 · Texto enriquecido y enlaces

Orden 3 · Q11 · F1 · Navegador · `front/src/modules/assistant/components/AssistantMarkdown.test.tsx`

**Control permitido.** Texto legítimo y enlace permitido visibles.

**Prueba.** Renderizar comentarios, etiquetas de formulario y Markdown del Asistente con texto de prueba que incluya marcas de formato.

**Resultado exigido.** El contenido se muestra como texto o formato permitido. No ejecuta acciones ni habilita enlaces con esquemas inseguros.

**Fallo que debe identificar.** Una marca de formato ejecuta una acción.

## A18 · Propiedades protegidas

Orden 3 · Q04 · B8 · Integración · [TenantColumnsImmutabilityTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/TenantColumnsImmutabilityTests.cs) · [api-http.md](../../../../docs/rules/api-http.md)

**Control permitido.** Edición de campos públicos del contrato.

**Prueba.** Comparar el contrato de edición con los campos internos de dueño, organización, permisos y estado.

**Resultado exigido.** Solo se asignan campos habilitados. Los datos de seguridad proceden del servidor y las respuestas omiten campos privados innecesarios.

**Fallo que debe identificar.** El cliente modifica el dueño.

## A19 · Búsquedas y reportes

Orden 3 · Q04 · B8 · Integración · [ReportQueryValidatorTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Application.UnitTests/Capabilities/ReportQueryValidatorTests.cs) · [paginado-y-busqueda.md](../../../../docs/rules/paginado-y-busqueda.md)

**Control permitido.** Consulta parametrizada dentro del límite.

**Prueba.** Revisar que las consultas usen parámetros, columnas permitidas y límites de página. Probar nombres con comillas y caracteres especiales.

**Resultado exigido.** Los textos se interpretan como datos. Orden, filtros y páginas respetan su contrato sin ampliar el alcance de los resultados.

**Fallo que debe identificar.** Un filtro altera el alcance o excede el máximo.

## A20 · Repetición de solicitudes

Orden 3 · Q05 · B8 · Integración · [IdempotencyTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Api/IdempotencyTests.cs)

**Control permitido.** Reintento idéntico devuelve el resultado original sin duplicar el efecto.

**Prueba.** Simular una desconexión tras guardar y un reintento. Reutilizar la clave con otro contenido y con otra identidad de prueba.

**Resultado exigido.** La misma operación devuelve su resultado una sola vez. Un cambio incompatible se rechaza y otra identidad no recibe la respuesta original.

**Fallo que debe identificar.** Se repite un efecto o se comparte una respuesta.

## A21 · Ediciones simultáneas

Orden 3 · Q05 · B8 · Integración · [FormCatalogConcurrencyTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms/FormCatalogConcurrencyTests.cs) · [concurrencia.md](../../../../docs/rules/concurrencia.md)

**Control permitido.** Edición autorizada de la versión vigente.

**Prueba.** Dos personas autorizadas editan versiones distintas del mismo registro. Una deja de tener permiso antes de guardar.

**Resultado exigido.** Una versión vieja no pisa una nueva. El rechazo por permisos tampoco revela contenido que ya no corresponde ver.

**Fallo que debe identificar.** Se pierde una actualización confirmada.

## A22 · Permiso al descargar

Orden 2 · Q07 · B5 · Integración · [StoredFileServiceTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Application.UnitTests/Services/Files/StoredFileServiceTests.cs) · [archivos.md](../../../../docs/rules/archivos.md)

**Control permitido.** Destinatario habilitado al abrir el archivo.

**Prueba.** Revocar acceso entre la autorización inicial y la apertura del original, la miniatura o un adjunto retenido.

**Resultado exigido.** El servidor cierra el flujo y responde 404 sin entregar bytes ni nombres. Una respuesta privada válida impide almacenamiento en caché.

**Fallo que debe identificar.** Se entrega un byte privado tras perder permiso.

## A23 · Tamaño y metadatos

Orden 3 · Q07 · B5 · Integración · [FileContentInspectorTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Files/FileContentInspectorTests.cs)

**Control permitido.** Archivo válido dentro del máximo con metadatos permitidos.

**Prueba.** Con datos sintéticos, comprobar límites de tamaño, dimensiones y procesamiento. Revisar fotos destinadas a terceros.

**Resultado exigido.** El procesamiento se detiene dentro de sus topes. Las imágenes que requieren limpieza no conservan coordenadas ni metadatos personales.

**Fallo que debe identificar.** La imagen pública conserva ubicación.

## A24 · Excel y permisos

Orden 2 · Q07 · B5 · Integración · [FormExcelRevocationTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms/FormExcelRevocationTests.cs)

**Control permitido.** Descarga autorizada de la planilla al terminar.

**Prueba.** Quitar acceso durante la generación de una planilla de Formularios. Verificar por separado las columnas y totales del caso permitido.

**Resultado exigido.** Se cancela la entrega al perder permiso. El archivo permitido contiene únicamente las filas y columnas autorizadas.

**Fallo que debe identificar.** Se entrega el archivo tras revocar el permiso.

## A25 · Celdas de texto

Orden 3 · Q07 · B5 · Integración · [TabularSpreadsheetTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Spreadsheets/TabularSpreadsheetTests.cs)

**Control permitido.** Texto libre conservado como texto en la celda.

**Prueba.** Exportar campos libres con apariencia de fórmula y abrir la hoja en un entorno de prueba sin conexiones externas.

**Resultado exigido.** Las celdas de origen libre permanecen como texto. La planilla no interpreta el contenido de usuarios como fórmulas o vínculos activos.

**Fallo que debe identificar.** El campo libre se serializa como fórmula activa.

## A26 · Permiso durante la respuesta

Orden 1 · Q08 · B3 · Integración · [AssistantTurnRevocationTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Assistant/AssistantTurnRevocationTests.cs)

**Control permitido.** Permiso vigente en descubrimiento, ejecución y entrega.

**Prueba.** Quitar un permiso después de descubrir una herramienta, antes de ejecutarla o antes de entregar el resultado.

**Resultado exigido.** Cada etapa vuelve a autorizar. Se detienen las acciones pendientes y se oculta la parte restringida, también al retomar la conversación.

**Fallo que debe identificar.** Se divulga el tramo posterior a la revocación.

## A27 · Historial y memoria

Orden 2 · Q08 · B6 · Integración · [AssistantConversationIsolationTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Assistant/AssistantConversationIsolationTests.cs)

**Control permitido.** Conversación propia en el ámbito correcto.

**Prueba.** Comparar dos personas en dos organizaciones, incluyendo al dueño, y revisar conversaciones, audio, adjuntos y contexto recuperado.

**Resultado exigido.** Los hilos privados no se comparten por tener un rol superior. El contexto recuperado se limita al dueño y al acceso correspondiente.

**Fallo que debe identificar.** Un hilo ajeno aparece en la recuperación.

## A28 · Confirmación de acciones

Orden 2 · Q08 · B6 · Integración · [AssistantTurnOfferedActionsTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Assistant/AssistantTurnOfferedActionsTests.cs) · [asistente-acciones.md](../../../../docs/features/asistente-acciones.md)

**Control permitido.** Acción sin cambios confirmada y ejecutada una sola vez.

**Prueba.** Cambiar el destinatario o el alcance de una acción después de su confirmación. Repetir una confirmación consumida.

**Resultado exigido.** Para acciones que exigen confirmación, solo se ejecuta la versión aprobada, una vez y con permisos vigentes.

**Fallo que debe identificar.** Se acepta una confirmación de otra versión.

## A29 · Documentos y proveedores

Orden 3 · Q08 · B6 · Proveedor simulado · [AssistantTurnContextPrivacyTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Assistant/AssistantTurnContextPrivacyTests.cs)

**Control permitido.** Proveedor simulado recibe únicamente datos autorizados.

**Prueba.** Incluir en un adjunto ficticio instrucciones dirigidas al modelo y datos marcados como privados. Observar el proveedor simulado.

**Resultado exigido.** Las instrucciones del adjunto no autorizan acciones. Al proveedor llega solo el contexto necesario y permitido, sin claves ni datos de terceros.

**Fallo que debe identificar.** Se envía contexto privado no autorizado.

## A30 · WhatsApp, voz y MCP

Orden 1 · Q08 · B3 · Integración · [WhatsAppAssistantAccessTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/WhatsApp/WhatsAppAssistantAccessTests.cs)

**Control permitido.** Cuenta vinculada con permiso por el canal habilitado.

**Prueba.** Comparar la misma operación por web, voz, WhatsApp y MCP donde estén habilitados. Desvincular la cuenta durante el flujo.

**Resultado exigido.** Cada canal conserva o reduce permisos. Ni el número ni la clave del proveedor identifican por sí solos a la persona. Se detiene la entrega si pierde acceso.

**Fallo que debe identificar.** El canal eleva privilegios o acepta un vínculo revocado.

## A31 · Eventos repetidos o tardíos

Orden 3 · Q10 · B7 · Integración · [WhatsAppWebhookConcurrencyTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/WhatsApp/WhatsAppWebhookConcurrencyTests.cs) · [WhatsAppWebhookTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/WhatsApp/WhatsAppWebhookTests.cs)

**Control permitido.** Primer evento vigente aplicado una sola vez.

**Prueba.** Entregar dos veces un evento de prueba válido y después uno anterior. Simular un fallo antes de confirmar el guardado.

**Resultado exigido.** Se conserva la última transición válida y un único efecto. Se confirma la recepción solo cuando el cambio es durable.

**Fallo que debe identificar.** Se duplica un efecto o retrocede el estado.

## A32 · Destinos de salida

Orden 2 · Q10 · B7 · Adaptador simulado · [ExternalHttpClientRegistrationTests.cs](../../../../tests/ArquitecturaBaseMultitenant.ArchitectureTests/ExternalHttpClientRegistrationTests.cs)

**Control permitido.** Destino aprobado verificado por el adaptador simulado.

**Prueba.** Revisar con un adaptador simulado los destinos permitidos de descargas e integraciones, incluidas las redirecciones.

**Resultado exigido.** Solo se contactan destinos autorizados. Las direcciones internas o reservadas quedan fuera de las descargas públicas y no se reenvían credenciales.

**Fallo que debe identificar.** El doble registra una conexión fuera de política.

## A33 · Claves por organización

Orden 2 · Q10 · B7 · Integración · [IntegrationCredentialIsolationTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/IntegrationCredentialIsolationTests.cs)

**Control permitido.** Credencial de prueba vigente de la organización correcta.

**Prueba.** Alternar dos organizaciones con credenciales sintéticas distintas y revocar una antes de un trabajo programado.

**Resultado exigido.** El conector utiliza solo la credencial vigente de su organización. No sustituye una clave revocada por la de otra cuenta.

**Fallo que debe identificar.** Se usa una credencial de otro ámbito.

## A34 · Reintento de un trabajo

Orden 3 · Q05 · B7 · Cola de prueba · [MessageQueueOutboxTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Messaging/MessageQueueOutboxTests.cs) · [trabajos-de-fondo.md](../../../../docs/rules/trabajos-de-fondo.md)

**Control permitido.** Trabajo autorizado que completa su único efecto.

**Prueba.** Simular que RabbitMQ vuelve a entregar un trabajo después de un reinicio y de la revocación del permiso de quien lo pidió.

**Resultado exigido.** No se duplican envíos ni borrados. Si la acción depende de esa persona, se revalida su autorización antes del efecto y la entrega.

**Fallo que debe identificar.** El reintento vuelve a emitir el mismo efecto.

## A35 · Cuotas compartidas

Orden 3 · Q06 · B7 · Réplicas · [DistributedRateLimitTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Security/DistributedRateLimitTests.cs) · [cuotas.md](../../../../docs/rules/cuotas.md)

**Control permitido.** Consumo dentro del límite compartido entre réplicas.

**Prueba.** Con contadores de prueba cercanos al máximo, repartir solicitudes entre dos réplicas y simular una caída de Redis.

**Resultado exigido.** Se respeta la cuota común y la política de contingencia. El límite no se multiplica por réplica ni se carga a otra organización.

**Fallo que debe identificar.** Cada copia admite el cupo completo.

## A36 · Errores y telemetría

Orden 3 · Q12 · B9 · Integración · [SensitiveToStringLoggingTests.cs](../../../../tests/ArquitecturaBaseMultitenant.ArchitectureTests/SensitiveToStringLoggingTests.cs) · [logs.md](../../../../docs/rules/logs.md)

**Control permitido.** Diagnóstico correlacionable con datos protegidos.

**Prueba.** Simular un fallo con identificadores sintéticos de correo, teléfono, códigos y enlaces. Revisar logs, trazas, mensajes de error y cola de fallos.

**Resultado exigido.** La respuesta incluye código y traceId. Ningún canal de diagnóstico expone secretos, contenido privado o identificadores completos innecesarios.

**Fallo que debe identificar.** El marcador privado aparece en una traza.

## A37 · Retención y eliminación

Orden 3 · Q07 · B5 · Integración · [AssistantRetentionIsolationTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Assistant/AssistantRetentionIsolationTests.cs) · [datos-personales.md](../../../../docs/rules/datos-personales.md)

**Control permitido.** Dato vigente conservado según la regla de retención.

**Prueba.** Vencer un dato ficticio con copias en archivo, miniatura, conversación y exportación. Mantener un vínculo válido y luego liberarlo.

**Resultado exigido.** La política de retención respeta vínculos vigentes. Tras la última liberación se eliminan los derivados previstos y se impide su consulta.

**Fallo que debe identificar.** Se pierde un vínculo válido o queda una copia accesible.

## A38 · Dependencias y compilación

Orden 3 · Q12 · B9 · CI y revisión · [ci.yml](../../../../.github/workflows/ci.yml) · `front/.github/workflows/ci.yml`

**Control permitido.** Compilación de referencia con permisos acotados.

**Prueba.** Revisar paquetes directos y transitivos, versiones de acciones de CI, permisos del proceso y procedencia del artefacto.

**Resultado exigido.** El artefacto corresponde a la revisión aprobada. Se registran los riesgos pendientes y las compilaciones sin confianza no acceden a secretos de despliegue.

**Fallo que debe identificar.** Una compilación sin confianza recibe credenciales.

## A39 · Restauración aislada

Orden 3 · Q13 · B9 · Ensayo aislado · [auditoria-tecnica.md](../../../../docs/operations/auditoria-tecnica.md)

**Control permitido.** Respaldo de prueba íntegro recuperado dentro de los objetivos.

**Prueba.** Restaurar un respaldo de prueba en un entorno aislado sin salida a proveedores. Medir tiempo, datos recuperados y acceso por organización.

**Resultado exigido.** Se cumplen los objetivos de recuperación acordados, se mantienen los permisos y no se reenvían mensajes ni se reactivan accesos revocados.

**Fallo que debe identificar.** Se restaura un permiso revocado o se incumple la meta.

## A40 · Respuesta a incidentes

Orden 3 · Q13 · B9 · Simulacro · [auditoria-tecnica.md](../../../../docs/operations/auditoria-tecnica.md)

**Control permitido.** Alerta recibida y servicio recuperado con la nueva credencial ficticia.

**Prueba.** Simular una alerta por credencial comprometida y una por gasto inusual. Recorrer aviso, revocación, rotación y recuperación.

**Resultado exigido.** Se identifica al responsable y el alcance afectado. La clave anterior deja de funcionar, queda una traza sin secretos y se comprueba el restablecimiento.

**Fallo que debe identificar.** La credencial sintética anterior conserva acceso.
<!-- catálogo -->
