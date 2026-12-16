# Módulos y suscripciones · matriz de operaciones y aceptación

**Estado:** insumo · se retira cuando la spec incorpore las filas, se prueben y la ficha funcional refleje la versión implementada. Complementa la [revisión integral](2026-12-16-revision-modulos-suscripciones.md).

## Alcance, responsables y controles

Corte del [contrato propuesto](formularios/modulos-y-suscripciones-parte-datos-y-contrato.md). 31 combinaciones de verbo y ruta, 15 consultas y 16 operaciones restantes. Se cuentan por separado las páginas y sus conteos. Las tres ampliaciones son P12, P16 y P17. Las otras 28 están previstas. El control manual existente se contrasta aparte. D1–D7 aprobadas el 16/12. Esta matriz es parte del contrato previsto. La implementación sigue pendiente.

- **O** usa `/api/organization/modules`, acceso Business, núcleo, `modules.manage` y la organización del claim. Excluir Personal, operador de Plataforma y permiso limitado a una empresa. La ruta comercial puede servir para salir de un módulo apagado. El uso funcional mantiene su propio gate.
- **P** usa `/api/platform`, cuenta exclusiva de Plataforma. **MR/MM** representan `platform.modules.read/manage`, **TR/TM** representan `platform.tenants.read/manage` y **S** representa `platform.settings.manage`. Cambios con motivo y `SecurityEvent`, prueba reciente según el catálogo, incluida MM. Separar lectura y escritura. Una credencial de organización nunca obtiene estos permisos.
- **H** significa acto humano en la pantalla indicada. **L** es lectura humana. **Q** es proyección de D7 con autorización efectiva según la [spec](formularios/modulos-y-suscripciones-parte-invariantes.md). **Privada** excluye consulta libre, reporte y reutilización en contexto del modelo por la causa indicada. **Operador** excluye herramientas de organización por ser una operación de Plataforma. **T** es entrada técnica exclusiva.
- Cada prueba suma acceso cruzado A/B, recurso de otra organización, permiso revocado entre lectura y ejecución, cambio de acceso y contrato en español e inglés. Para escrituras probar versión vieja, reintento tras respuesta perdida y dos réplicas. Las pruebas no se ejecutaron en esta revisión.

## Organización

| Operación y ruta relativa | Dueño | Acción y confirmación | Lectura interna y reporte | MCP externo | Prueba y tarea |
| --- | --- | --- | --- | --- | --- |
| O01 `GET /` | O | L en Módulos | Q de estado y topes, elección para pedido | Q limitada | B4/B5/F2, otra fuente vigente y oferta retirada |
| O02 `GET /{key}/checkout` | O | L antes de aceptar | Privada, cotización o continuación verificada sin caché | Excluido por pago | B5/B7/F4, precio vencido y primer cobro individual |
| O03 `POST /{key}/requests` | O | `modules.request@1`, H en Pedir | Solo opciones válidas, sin reporte de motivos | Excluido por confirmación | B6/B13/F3, retirar oferta tras proponer. Un único pendiente |
| O04 `DELETE /requests/{id}` | O | H en pedido pendiente | Q solo estado resultante | Excluido por decisión humana | B6/F3, aprobar en otra copia da conflicto al perdedor |
| O05 `POST /{key}/trial` | O | H en prueba única | Q solo vigencia | Excluido por consumo único | B6/F3, segunda alta y carrera con Plataforma |
| O06 `POST /{key}/subscription` | O | H con consentimiento y checkout alojado | Privada, contrato de pago | Excluido por consentimiento | B8/F4, timeout con alta remota, precio cambiado, enlace vencido y replay sin URL |
| O07 `PUT /{key}/subscription/card` | O | H con tarjeta nueva | Privada, medio de pago | Excluido por tarjeta | B8/F4, rechazo conserva situación anterior y no filtra token |
| O08 `POST /{key}/subscription/cancel` | O | H en baja irreversible | Q solo fin de vigencia | Excluido por baja contractual | B8/B10/F3, acuse propio previo a la respuesta y otro origen activo |
| O09 `POST /{key}/exports` | O | H para generar ZIP | Privada, datos retenidos | Excluido por extracción masiva | B11/F3, dos altas, reactivación y traslado antes de construir |
| O10 `GET /exports/{id}` | O | L del progreso | Privada, operación individual | Excluido por titularidad | B11/F3, id reemplazado y usuario sin permiso |
| O11 `GET /exports/{id}/file` | O | H al descargar | Privada, binario protegido | Excluido por contenido | B11/F3, ZIP anterior, ajeno o vencido inaccesible. Adjunto sin caché y `nosniff` |

**Descarga D6.** El aviso de exportación solo se dirige a quien la pidió. El contrato exige `modules.manage` para descargar. Restringirla al solicitante vigente y permitir que otro administrador genere la propia. No deducir permiso de descarga desde un enlace recibido.

## Plataforma y entrada técnica

| Operación y ruta relativa | Dueño | Acción y confirmación | Lectura interna y reporte | MCP externo | Prueba y tarea |
| --- | --- | --- | --- | --- | --- |
| P01 `GET /modules` | MR | L catálogo | Consola global | Operador | B5/F5, módulo instalado sin oferta y total de vivas |
| P02 `GET /modules/{key}` | MR | L ficha | Historial de precios en consola | Operador | B5/F5, vigente, futuros ordenados y anteriores paginados |
| P03 `PUT /modules/{key}` | MM | H con motivo | Configuración global | Operador | B5/F5, versión vieja y retiro sin pérdida de gestión |
| P04 `POST /modules/{key}/prices` | MM | H en nuevo precio | Configuración contractual | Operador | B5/F5, moneda, mínimo de aviso, clave de límite ajena, fecha repetida |
| P05 `GET /modules/requests/paged` | MR | L pedidos | Bandeja global | Operador | B6/F6, pendientes primero, desempate estable y organización cerrada |
| P06 `GET /modules/requests/filter-counts` | MR | L filtros | Totales globales | Operador | B6/F6, comparar con P05 bajo idénticos filtros |
| P07 `POST /modules/requests/{id}/approve` | MM | H con motivo y fin opcional | Decisión de Plataforma | Operador | B6/F6, fin civil local, pedido cancelado, organización cerrada |
| P08 `POST /modules/requests/{id}/reject` | MM | H con motivo | Decisión de Plataforma | Operador | B6/F6, carrera con P07 y separación de nota privada |
| P09 `GET /modules/subscriptions/paged` | MR | L suscripciones | Bandeja financiera global | Operador | B10/F7, aislar filtros por organización, módulo y estado |
| P10 `GET /modules/subscriptions/filter-counts` | MR | L filtros | Totales financieros globales | Operador | B10/F7, correspondencia con P09 y estado sin filas |
| P11 `GET /modules/subscriptions/{id}` | MR | L detalle | Cobros solo en consola | Operador | B10/F7, cargo repetido, pendiente fiscal y paginado estable |
| P12 `GET /tenants/{id}/features` | TR | L orígenes | Gestión de organización | Operador | B4/F8, cliente anterior y origen administrable identificable |
| P13 `GET /tenants/{id}/limits` | TR | L topes | Comparación en consola | Operador | B5/F8, procedencia, versión, máximo y excepción vencida |
| P14 `PUT /tenants/{id}/limits/{key}` | TM | H con motivo y vencimiento | Excepción individual | Operador | B5/F8, alta concurrente, mínimo y techo |
| P15 `DELETE /tenants/{id}/limits/{key}` | TM | H con motivo | Retiro de excepción | Operador | B5/F8, versión vieja y retorno al plan o máximo |
| P16 `GET /settings` | S | L plazos | Gobierno global | Operador | B5/F9, lector anterior y rangos |
| P17 `PUT /settings` | S | H con motivo | Gobierno global | Operador | B5/F9, cambio durante prueba, gracia y retención |
| P18 `GET /payments/mercadopago` | S | L conexión | Privada, solo indicadores y sufijos | Operador | B7/F9, secreto nunca recuperable y URL correcta |
| P19 `PUT /payments/mercadopago` | S | H con motivo | Privada, credenciales | Operador | B7/F9, mantener, reemplazar, limpiar, rotar y bloquear Real |
| T01 `POST /webhooks/mercadopago` (absoluta) | T del núcleo | Solo proveedor autenticado por firma | Privada, bandeja técnica | Excluido por origen | B9, 401 inválida, 404 sin configurar, 200 tras commit o duplicado guardado. Fallo de persistencia sin acuse de éxito |

**Regresión fuera de las 31.** El actual `PUT /api/platform/tenants/{id}/features/{featureKey}` conserva autorización de operador, motivo, prueba aplicable, versión y alcance de fuente. Intentar escribir `Approved` o `Subscription` debe fallar. Repetir edición cuando hay varias fuentes. Verificar [controlador actual](../../src/ArquitecturaBaseMultitenant.Api/Controllers/Platform/PlatformFeaturesController.cs) y [regla de módulos](../rules/modulos-habilitados.md).

## Asistente, reportes y conectores

- **Propuesta admitida.** La persona pregunta qué puede pedir en A. La fuente ofrece solo opciones solicitables y apagadas, sin pedido pendiente. Preparar `Choice` en solo lectura, con adaptador de front y diálogo real. Calificar antes de ofrecer. Revocar el permiso, cambiar a B, aprobar desde Plataforma o retirar la oferta mientras el diálogo está abierto. Recalcular al confirmar y devolver un conflicto comprensible ante datos obsoletos. Repetir la confirmación con la misma identidad. Un pedido, una auditoría de negocio.
- **Consulta aprobada en D7.** Usar el mismo reader de Application para «qué tengo habilitado», «hasta cuándo» y «qué límite efectivo tengo». Proyección por organización y módulo, disponibilidad, estado visible, fin de vigencia y límites permitidos. Para dataset, dimensión módulo y estado, métrica cantidad de módulos distintos, filtros cerrados y período únicamente si hay historia autorizada. Aplicar seguridad antes de agregar, ordenar, contar y exportar. Excluir identificadores de proveedor, últimos dígitos, correo, motivos, expedientes, archivos, credenciales y campos inferibles por filtros. Sin SQL libre.
- **MCP propio.** Para Q, intersecar credencial activa, permiso, organización, Integraciones, capacidad y visibilidad. Cuota `integrationCall` y auditoría. Descubrimiento e invocación deben coincidir. Probar consulta directa sin descubrimiento, tras revocación y con información de otra organización en caché. Si falta un alcance, denegar Q. Ningún comando de cobro, prueba o exportación aparece por derivación de una ruta HTTP.
- **MCP externo y bases conectadas.** Datos observados con procedencia, finalidad, esquema y vigencia. Un resultado externo puede aportar contexto autorizado a una propuesta. Nunca es recibo de pago ni evidencia de habilitación. Un cambio de esquema, credencial o mandato suspende la observación. Una instrucción escrita en un campo externo no amplía alcance, destinos ni acciones.
- **Pruebas de cobertura.** Cruzar contrato, generador de cliente, catálogo y matriz con [AssistantActionDeclarationTests](../../tests/ArquitecturaBaseMultitenant.ArchitectureTests/AssistantActionDeclarationTests.cs), [CapabilityCoverageTests](../../tests/ArquitecturaBaseMultitenant.ArchitectureTests/CapabilityCoverageTests.cs) y [McpDocumentationTests](../../tests/ArquitecturaBaseMultitenant.ArchitectureTests/McpDocumentationTests.cs). Completar con conducta en [el invocador](../../src/ArquitecturaBaseMultitenant.Application/Services/Capabilities/CapabilityInvoker.cs) y el adaptador de la pantalla. [Guía de desarrollo](../guides/nuevo-desarrollo.md) y [catálogo MCP](../features/mcp.md).

## K0 con proveedor de prueba

Solo con autorización para la corrida, identidades de prueba, URL pública de ensayo y claves ingresadas por el usuario en el entorno habilitado. Si la pantalla aún no existe, distinguir las pruebas posibles en las herramientas del proveedor de las que necesitan el flujo integrado F4/F9. No usar dinero, tarjetas ni destinatarios reales para validar la hipótesis.

| Ensayo | Qué debe poder comprobarse |
| --- | --- |
| Dos organizaciones, igual precio y distinto fin de prueba | Probar la modalidad individual alojada. Conservar fechas prometidas y descartar cobros anticipados o un segundo período gratis. |
| Primer cobro y renovación | Distinguir autorización, cargo programado, pago y período. Recuperar el contrato por referencia cuando se pierde la respuesta. |
| Rechazo y tarjeta nueva | Mostrar motivo traducible sin dato sensible. Confirmar qué cargo se recupera, cuándo y con qué monto. |
| Precio comunicado y cuota en reintento | Leer valor efectivo de la próxima cuota y de la anterior pendiente. Identificar el último instante posible para cambiarlo. |
| Baja y vuelta a contratar | Conciliar la causa remota, impedir nuevas cuotas no debidas y reconocer el nuevo vínculo sin reabrir el anterior. |
| Integración web y avisos | Validar correo exigido, orígenes concretos de script, conexión y marco en CSP, firma y eventos disponibles. Verificar la información de privacidad antes de enviar datos. |

Para cada hipótesis registrar resultado y limitaciones sin copiar secretos. Si el entorno no simula el paso del tiempo, distinguir programación visible de cobro observado. Un doble de prueba cubre carreras de la aplicación y deja pendiente la demostración de la capacidad remota.

## Trabajo automático y pruebas de recuperación

En la transición de último derecho inactivo a acceso restablecido aplicar [KAN-825](formularios/modulos-y-suscripciones-parte-pasos-y-verificar.md#kan-825--reactivación-de-whatsapp). El evento permite clasificar las entradas retenidas. Solo el operador de la bandeja puede resolverlas. Una renovación concurrente no crea una segunda revisión ni autoriza respuestas automáticas.

Cada fila es una responsabilidad lógica. El nombre de cola y el contrato físico se resuelven en el inventario de E10. Todas quedan fuera del Asistente y MCP como operaciones directas. Una tarea manual de recuperación requiere operador autorizado, revisión del alcance, motivo y registro del resultado.

| Responsable y trabajo | Identidad y vencimiento | Fallo a reproducir y resultado exigido |
| --- | --- | --- |
| B6/B10 · Prueba o aprobación que vence | Organización, módulo, origen, referencia y vencimiento | Worker tardío. El gate corta por reloj UTC, el cierre omite aviso de apagado si otra fuente habilita. |
| B7/B8 · Alta, tarjeta y baja | Intención local, cuenta, ambiente y contratación | Respuesta perdida. Una operación incierta se concilia antes de otro intento. Enlace de O02 y token de O07 fuera de la cola. |
| B9 · Entrada firmada | Cuenta, ambiente, evento y recurso | Evento válido antes de correlacionar el alta. Mantener pendiente hasta recuperar el vínculo. |
| B10 · Pago, gracia y reanudación | Contratación, cuota, intento, revisión | Dos entregas del mismo pago y dos pagos legítimamente distintos. Distinguir duplicado técnico del financiero. |
| B5/B10/B12 · Precio futuro | Precio, contrato, hito de aviso y aplicación | Interrumpir tras un lote y reanudar sin mensajes repetidos. Detectar contratación posterior al corte. |
| B10 · Organización cerrada | Organización, cierre y cada contrato vivo | Cerrar con proveedor caído. Retener baja pendiente y volver a conciliar. La suspensión temporal no crea bajas. |
| B11 · Retención y purga | Último apagado efectivo, ciclo, lote y asignación | Reabrir y volver a apagar. Descartar el turno del ciclo anterior. Restaurar sin resucitar lo purgado. |
| B11 · Exportar y sustituir | Operación, versión de ciclo y destino operativo | Caer tras subir, antes de publicar. Recuperar o limpiar el huérfano, sin invalidar el último ZIP válido prematuramente. |
| B12 · Avisos y tareas | Hecho, destinatario, canal, destino y revisión | Una vía acepta y otra queda incierta. Mantener la primera y conciliar solo la segunda. |
| B9/B10 · Limpieza y recuperación | Entrada ya resuelta o pendiente con próxima revisión | La limpieza técnica no borra el único vínculo que permite conciliar una operación incierta. |

**Ensayo distribuido.** A y B atienden organizaciones X e Y. Calentar caché en A, aislar solo su Redis y revocar en B permiso o mandato. Disputar la última unidad de cupo y repetir tras cambio de primario si existe. Exigir una reserva durable y un efecto. Probar 1 y 2 réplicas, vencimiento de la reserva, copia vieja tras traslado y nueva con destino caído. Una exclusión local de emergencia no demuestra unicidad distribuida. Medir progreso de Y y consultas de reposo, luego contrastar contra la topología realmente disponible. Vincular al [ensayo de cierre N12](formularios/n12-operacion.md).

## Avisos y Para resolver

**Circuito aprobado.** Destinatarios activos de la organización con `modules.manage` y correo confirmado, excepto exportación que se restringe al solicitante elegible. Correo en el idioma del destinatario, fechas y moneda con `DisplayFormatter` y zona de la organización. Las primeras seis filas contemplan además WhatsApp Utility en español e inglés con plantilla habilitada, destino verificado y política de canal aplicable. Las dos restantes solo correo. Verificar el remitente de Plataforma. Evitar que el canal de la organización suplante al emisor comercial.

| Hecho | Identidad y contenido | Supresión o comprobación antes de entregar |
| --- | --- | --- |
| `ModuleRequestDecided` | Pedido y decisión, resultado y motivo comunicable | Una decisión terminal. Excluir notas internas. |
| `ModuleTrialEnded` | Prueba y vencimiento | Comprobar si ya existe suscripción y si otra fuente conserva el acceso. |
| `ModuleChargeRejected` | Cuota y apertura de gracia, fecha de fin | Un aviso al abrir. Un pago posterior resuelve la tarea y descarta recordatorios vencidos. |
| `ModuleSuspended` | Fuente y suspensión, fecha de borrado solo si existe retención | Evitar anunciar apagado global o fecha de purga si sigue otra fuente. |
| `ModuleDataPurgeScheduled` | Ciclo y fecha efectiva de purga | Reapertura cancela el aviso. Diferenciar generado, aceptado, incierto y sin destino. |
| `ModulePriceChanging` | Precio y contrato alcanzado, importe y vigencia | Distinguir aviso por persona de cobertura por contrato. Detectar faltantes antes de aplicar. |
| `ModuleSubscriptionCanceled` | Baja y fin pagado | Un correo por baja, incluso si se recibe después la confirmación remota. |
| `ModuleExportReady` | Exportación y solicitante | Solo la vigente, con permiso actual. Remitir a pantalla autenticada, sin adjuntar ZIP. |

**Cambio de motor.** Conservar una identidad de hecho por transición y un registro de entrega por efecto. Una actualización del contacto invalida el destino anterior, sin reenviar automáticamente un efecto aceptado. Si hay varios destinatarios o canales, resolverlos de manera independiente. Un contacto repetido por Google y correo se cuenta una vez por destino. Registrar falta de cobertura cuando no haya nadie elegible. Para una organización suspendida aplicar la lista de esenciales y los destinos habilitados de NOT-052. Aplicar la clasificación del [anexo contractual](formularios/modulos-y-suscripciones-parte-invariantes.md).

- **N0–N3.** Declarar el hecho y su propietario. Conectar historial de acceso vigente y tareas de rechazo o suspensión con `IPendingItemSource`. Ver la campana, leer un correo o invocar una consulta no resuelve la deuda. Al recuperar el pago cerrar la tarea causal en ambas réplicas. Conservar la separación entre correo de identidad y aviso operativo.
- **N4–N7.** Proteger contenido y autorizaciones. Un comunicado institucional de N5 usa responsables por tema y canal verificado. Una campaña B2C de N6 exige finalidad y autorización propias. Ninguna amplía por defecto los destinatarios de cobros. N7 reutiliza el adaptador del canal habilitado. Un módulo WhatsApp apagado o retirado no impide el correo admisible.
- **N8–N12.** Un seguimiento opcional no concede permisos ni cambia un aviso obligatorio. Las propuestas y consultas siguen la matriz. Una observación externa jamás acredita pago. Incorporar un canal al catálogo no activa automáticamente SMS, push, chat o webhooks para información comercial. Recuperar por efecto incluso con el broker vacío. Ver [integración](../features/notificaciones-integracion.md), [comunicaciones](../features/notificaciones-comunicaciones.md) y [entrega](../features/notificaciones-entrega.md).

## Tableros y recorrido de aceptación

Se verificó el inventario de archivos de `docs/design/lienzo` del front. El lienzo v4 aprobado tiene trece tableros, doce con contraparte `M-`. `Mensajes-Modulos` carece de teléfono por diseño. Control exigido sobre las doce pantallas interactivas y la nueva pareja de avisos en 1440 y 390 px por Genérico, Nexobyte, Tower Travel y Del Sud. Son 96 combinaciones funcionales y ocho de mensajes, 104 en total más sus estados. Contrastar el original en el Estudio. La existencia del archivo no acredita fidelidad de cada variante. Revisar por separado los ocho correos adaptables.

| Tablero | Escena y criterio observable |
| --- | --- |
| `MOD-Modulos` | F2. Activar por dos orígenes y vencer uno. Menú ⋮ e información de estado coherentes. Gestionar una baja tras ocultar la oferta. |
| `MOD-Pedir` | F3. Pedido manual y propuesta. Confirmar una vez, cancelar y recibir rechazo. Retornar foco al control correcto al cerrar. |
| `MOD-Confirmar` | F3. Prueba única y baja con fecha final, ausencia de reembolso y días de guarda. Evitar doble confirmación. |
| `MS-Suscribir` y `M-MS-Suscribir` | F4, 05–08. Consentimiento vacío, origen verificado, regreso sin alta, pérdida de respuesta y vencimiento. Cambiar de actor o retirar la oferta entre O06 y O02 bloquea el destino. O07 separado, rechazo conserva medio previo. |
| `MOD-Exportar` | F3. Preparando, lista, fallida, sustituida y datos borrados. Invalidar descarga si cambia acceso o ciclo. |
| `Plat-MOD-Catalogo` | F5. Separar ofrecer, permitir pedido, prueba y pago. El conteo de suscripciones no equivale al total habilitado. |
| `Plat-MOD-Modulo` | F5. Guardar motivo, conflicto de versión e historial. Mantener la edición visible tras error. |
| `Plat-MOD-Precio` | F5. Monto ARS, fecha mínima, límites, destinatarios afectados y efecto irreversible. Probar texto largo e importe grande. |
| `Plat-MOD-Pedidos` | F6. Filtros, totales, decisión en otra réplica y organización cerrada con motivo de acciones deshabilitadas. |
| `Plat-MOD-Suscripciones` | F7. Abrir detalle de cargo, diferenciar rechazo, duplicado y factura pendiente. Mantener contexto al volver a la lista. |
| `Plat-Org-Modulos` | F8. Orígenes de solo lectura, control manual, tope y excepción. Mostrar qué valor rige después de vencer. |
| `Config-Plat-Modulos` | F9. Probar cinco plazos, secretos enmascarados y modo Real bloqueado con motivo. |
| `Mensajes-Modulos` | B12. Contrastar los ocho correos, idiomas, zona, enlaces seguros, importes y ausencia de datos ajenos. Revisar seis plantillas en ambos idiomas. |

**Plazos vigentes en la propuesta.** Prueba 14 días (1–90), gracia 10 (1–30), conservación 90 (30–365), aviso de borrado 7 (1–30), aviso de precio 30 (1–90). Configurar cada uno con mínimo, máximo y fuera de rango. Cambiarlo con un caso ya iniciado y otro nuevo. Respetar lo prometido al primero. Con aviso y guarda ambos en 30, comprobar que el aviso pueda emitirse de inmediato y que una demora no acorte el plazo comprometido.

**Control común.** Carga, vacío, error y reintento, acceso revocado, organización suspendida y cerrada donde corresponda. En cada marca comparar navegación, foco visible, uso por teclado, contraste, texto largo, botones táctiles, menú y tablas sin desborde. Verificar ambos idiomas. El usuario aprobó las 104 variantes del [recorrido MS](2026-12-16-modulos-diseno.md) el 16/12/2026. Se conservan los originales.

**Regresión visual para la implementación.** Repetir en cada marca y dispositivo.

- **02, pasos 05–08.** Antes de marcar la casilla comprobar importe del primer cobro, vigencia publicada, nuevo importe y plazo de aviso. Comparar alta con y sin prueba, cuota sin preaviso completo, cuota elegible y cambio de cotización. La primera conserva el importe anterior hasta que proceda el aumento. Verificar que el resumen coincida con la casilla, que al recotizar se quite la selección y que sin aumento anunciado no aparezcan fechas futuras ficticias.
- **08, paso 24.** Enfocar o tocar Guardar precio deshabilitado. Deben leerse completos el motivo, el aviso a las organizaciones y la irreversibilidad del precio. Al salir desaparece la ayuda. En celular comprobarlo al final del formulario.
- **12, paso 36.** Consultar por separado Guardar cambios y la información de Días de prueba gratis. El encabezado deja visible la ayuda completa. Los días de gracia, valores, mínimos y máximos siguen legibles. Con cambios válidos desaparece el motivo de bloqueo.
