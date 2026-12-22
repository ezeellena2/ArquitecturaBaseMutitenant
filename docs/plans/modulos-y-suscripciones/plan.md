# Etapa MS · Módulos y suscripciones

_Fecha de origen · 2026-12-16_

**Estado:** pendiente · planificación consolidada el 16/12/2026. D1–D7 aprobadas. Programación sin iniciar. Diseño MS aprobado en las cuatro marcas y ambos dispositivos. Siguen pendientes las comprobaciones técnicas de K0.

**Spec:** [Módulos y suscripciones](spec.md) · [Datos y contrato](spec-parte-datos-y-contrato.md) · [Invariantes](spec-parte-invariantes.md) · [Pasos](spec-parte-pasos-y-verificar.md).

[ADR 0069](../../decisions/0069-modulos-y-suscripciones.md) · [Matriz O01–T01](matriz-de-operaciones.md) · [Visor y recorrido](diseno.md) · [Revisión](revision.md) · [Hoja de ruta](../plan-de-desarrollo.md).

## Forma de trabajo

**[Orden aprobado](../plan-de-desarrollo.md#orden-aprobado-del-traspaso-22).** Adelantar en paralelo con E10 la preparación de contratos de MS y el relevamiento de K0. Antes de implementar cada operación comercial dependiente, comprobar la ubicación de sus datos, las barreras de traslado y la entrega recuperable de E10. Mantener la calificación de prueba de KAN-789 y la facturación de Plataforma antes del cobro real. MS y E10 preceden a N0.

K0 verifica antecedentes. K1 fija contrato compartido y entrega B1. Desde entonces back y front en paralelo. Seguir [conducción de una etapa](../../guides/conducir-una-etapa.md) y [reglas de desarrollo](../../guides/nuevo-desarrollo.md). TDD en lógica, prueba dirigida y build por tarea. Las marcas R identifican riesgos de la revisión conjunta. Programar, revisar con suites y detectores, corregir con prueba dirigida, revisar el diff final y cerrar «Código listo». Luego verificar el corte con su contrato, E2E, galería y recorrido. Conservar en el backlog los pendientes con dueño. Una sola corrida pesada a la vez.

### K0 · Lo que dejaron las etapas anteriores

El [relevamiento K0 por dependencia y operación](k0.md) separa las comprobaciones de código de las pruebas todavía pendientes. Usar su matriz para decidir qué operaciones pueden avanzar. K0 permanece abierto.

| Dependencia | Comprobación antes de confiar en ella | Salida exigida |
| --- | --- | --- |
| E25 y Costuras | Contrastar `TenantFeatureRow`, `TenantFeatureRepository`, `PlatformFeatureWriter`, `ModuleLimitResolver` y tabla de topes declarados. | Identificar los lectores por acceso y los módulos instalados. El resolvedor actual solo devuelve techo de Plataforma. |
| [E10-H](../almacenamiento/10-almacenamiento-hibrido/plan.md) | H01 inventaría toda tabla y efecto, H02–H06 confirman asignación y exclusión, H07 origen durable y H08–H10 traslado, vuelta atrás y operación. | Fijar destino de archivo, vínculo, auditoría, idempotencia y estado comercial por operación. Probar con destinos realmente separados antes del cierre. |
| [E10 mensajería](../trabajos-de-fondo/10-mensajeria/plan.md) | Comprobar transporte activo por familia, versión y generación. Registrar ruta RabbitMQ por contrato, agenda, cuarentena, rescate y acuse. | No proyectar una validación local como corte en Azure. Bloquear el traspaso de familias sin recuperación reproducible. |
| [Proveedor de prueba](https://ezequielellena0003.atlassian.net/browse/KAN-789) | Aplicar la tabla K0 de la matriz. Validar la modalidad individual, programación, pagos, rechazo, cambio de tarjeta, precio, firma, cuenta y cancelación. | Documentar evidencia y diferencias sin secretos. Una hipótesis fallida impide habilitar esa modalidad. Sin proveedor real usar dobles solo para el circuito local. |
| Meta y facturación | Comprobar remitente, seis plantillas por idioma y clasificación de los ocho hechos. Confirmar restricción Real. | Solicitar operación con proveedor únicamente al ejecutar con autorización. ARCA real queda en KAN-802. |
| Diseño | Usar las [13 parejas aprobadas](diseno.md) en las cuatro marcas. Verificar en la galería el preaviso individual de 02 y las ayudas de 08 y 12 con teclado y toque. KAN-825 ya cuenta con los [dos pares aprobados de la decisión 323](../traspasos/22/spec.md#diseño-aprobado-del-traspaso-22). | Conservar los originales. Llevar al contrato todo cambio visible aprobado. |
| Arnés | El programa registra MS y `alinear-etapas` contrasta el plan con la spec principal y las tres partes. | K0 verifica MS en alineación, conformidad, etapa, cierre y recorrido. Probar ausencia intencional de una parte, una ruta y un tablero. N0 conserva sus propias claves N. |

### Cambios al contrato

En K1 validar el [contrato de O02, O06 y O07](spec-parte-datos-y-contrato.md) para el [alta alojada aprobada](diseno.md#suscribirme-combinado), precisar el replay de O06–O08 y agregar en T01 la consulta firmada y la cuota explícita. KAN-789 debe probar el calendario, la recuperación segura del destino y el reemplazo. Un fallo bloquea el alta afectada hasta resolver la diferencia.

El anexo de invariantes manda sobre el diagnóstico original. Se conservan 31 operaciones, con ampliaciones en P12, P16 y P17. El editor de origen existente permanece como regresión. Registrar cualquier diferencia observada en K0 antes de abrir trabajo simultáneo. Una modalidad de pago que cambie la fecha prometida exige volver a producto.

**Cierre por operación.** MS-K0 y la preparación de MS-K1 pueden avanzar juntas. Antes de congelar un cambio de `PlatformSettings`, coordinar un único contrato y migración con E10 y verificar P16 con lectura sola (200) y P17 sin gestión (403). Cerrar las comprobaciones K0 de cada operación antes de activarla. B12, B13 y F1–F9 se verifican con cada operación de la matriz y se consolidan en MS. F2–F8 cubren las cinco listas LC2 y V4F del [inventario de diseño](diseno.md#inventario-aprobado). Antes de escribir `SelfTrial` desplegar lectores compatibles y probar reversión.

**RETENCION.** [KAN-573](https://ezequielellena0003.atlassian.net/browse/KAN-573) decide antes de MS-BAJA qué respuestas de Formularios se exportan, borran o conservan, por qué y bajo qué responsable. Incluir la referencia de cliente de KAN-783 y las obligaciones de conservación. Distinguirlo del plazo comercial y de la baja de cuenta. La simulación de B11 no acredita un traslado real. Verificarlo con H08 y comprobar KAN-497 antes de dar por verificada 323.

## Contrato

| Grupo | Verbos y rutas de la spec | Permiso y resultados |
| --- | --- | --- |
| O01–O05 | Organización, `GET /`, `GET /{key}/checkout`, `POST /{key}/requests`, `DELETE /requests/{id}`, `POST /{key}/trial` | Business y `modules.manage`. O02 cotiza por actor y vencimiento o devuelve la continuación segura de la intención existente. Altas 201 con lectura autorizada, cancelación 204. |
| O06–O08 | `POST /{key}/subscription`, `PUT /{key}/subscription/card`, `POST /{key}/subscription/cancel` | O06 con consentimiento humano y cotización, sin tarjeta ni enlace en el 201. Admite pendiente. O07 con token y versión. Las modificaciones devuelven versión. |
| O09–O11 | `POST /{key}/exports`, `GET /exports/{id}`, `GET /exports/{id}/file` | 202 y seguimiento. Archivo privado de solicitante, contenido obsoleto o ajeno 404. |
| P01–P04 | Plataforma, catálogo, ficha, PUT oferta y POST precios | `platform.modules.read/manage`. Motivo y prueba reciente en cambios, 201 para precio. |
| P05–P08 | Pedidos, página, conteos y POST aprobar o rechazar | Misma separación. 409 si perdió vigencia. Motivo comunicable separado. |
| P09–P11 | Suscripciones, página, conteos y detalle | `platform.modules.read`. Cobros paginados e incidencias, sin escritura financiera desde el panel. |
| P12–P15 | GET orígenes, GET topes y PUT o DELETE excepción | `platform.tenants.read/manage`. Usar versión del origen o excepción específica. |
| P16–P19 | GET y PUT de settings y conexión | P16 con `platform.settings.read`, P17–P19 con `platform.settings.manage`. Revisión, motivo y redacción de secretos. |
| T01 | `POST /webhooks/mercadopago` | Firma técnica, límite de entrada, 200 solo tras guardar o reconocer duplicado, 401 inválida y 404 sin conexión. |

Cuerpos, códigos y restricciones exactos en Datos y contrato. K1 mantiene al día OpenAPI, contrato generado, ejemplos de errores, permisos, recursos es/en y lista de rutas de aislamiento. Los ejemplos que necesitan ejecución se regeneran con el circuito operativo. Leer primero cada ampliación antes de escribir valores nuevos.

**Texto para Contrato**

> Trabajá solo en K0, K1 y B1 del plan MS. Verificá las fuentes reales, los lectores de la spec, la matriz y las dependencias de E10. Cerrá las diferencias técnicas en Cambios al contrato. Entregá OpenAPI, permisos y errores, ejemplos sin secretos y clientes compatibles. No actives Real ni habilites una modalidad sin evidencia. Avisá cuándo se puede tomar el contrato.

## Back

Los caminos de producción, referencias y pruebas dirigidas de cada fila están en [Pasos](spec-parte-pasos-y-verificar.md). Los nombres de pruebas adicionales son previstos. Cada tarea se encuentra pendiente.

| Tarea | Entrega sobre el archivo de Pasos | Prueba de aceptación adicional |
| --- | --- | --- |
| B1 R · K1 | Contratos y permisos. Actualizar catálogos, seeds, permisos de organización, prueba reciente y generación de roles. | Dos clientes y dos versiones, prueba de 201, replay autorizado, 403 y 404 por acceso. |
| B2 R · B1 | Entidades de `Domain/Billing`, `TenantFeatureSource` y errores del ciclo. | `SubscriptionPeriodTests`, tabla de transiciones incluyendo reversión, primer pago incierto y cuenta cerrada. |
| B3 R · B2 | Configuraciones EF por destino, snapshots y migraciones aditivas. | `DataClassificationTests`, RLS real, índices de unicidad, instalación previa y limpia, reversión. |
| B4 R · B3 | `ModuleUsageWriter`, concesión por origen, bloqueo común y evento de última fuente. | `TenantFeatureMultipleSourcesTests`, `FeatureGateTests`, simultaneidad, delegación y reactivación KAN-825. |
| B5 R · B4 | Oferta, precios, cronograma y resolución en lote e individual. | `ModuleLimitResolverTests`, corte por cuota y caché vencida, límite de importe y conteo. |
| B6 R · B4/B5 | Pedidos, cortesía y registro permanente de prueba. | `ModuleRequestRaceTests`, dos operadores y dos usuarios, zona de cierre, resolución en paralelo. |
| B7 R · B1/B3 | Adaptador, secreto cifrado por revisión, configuración, CSP y modo. | `SecurityHeadersTests`, rotación pendiente, prueba aislada y rechazo del modo Real. |
| B8 R · B5/B7 | Reservar, llamar y confirmar en límites separados. Cola sin enlace ni token. | `PaymentOperationRecoveryTests`, caída antes o después de red y respuesta perdida con alta confirmada. |
| B9 R · B7/B8 | Entrada firmada, bandeja y señal. | `PaymentWebhookTests`, firma, saturación, cuenta obsoleta, orden inverso y webhook antes del alta. |
| B10 R · B4/B8/B9 | Conciliar cuotas y efectos de precio. Agenda por vencimiento y reserva recuperable. Conciliar ciclo y entradas anteriores de KAN-825. | `SubscriptionReconciliationTests`, dos hosts, desorden, caída de broker, reembolso y cierre. |
| B11 R · B4/B10 | Aceptación operativa, archivos, exportadores y progreso de purga por módulo. Aplicar [clasificación y recuperación de KAN-825](spec-parte-pasos-y-verificar.md#kan-825--reactivación-de-whatsapp). | `ModuleRetentionTests`, RLS, traslado, lote disputado, contacto nuevo, Flow único sin bot, KAN-497 y restauración. |
| B12 R · B6/B10/B11 | Publicar ocho hechos y tareas pendientes con destinatario y revisión de canal. | `EmailTemplateTests`, direcciones repetidas, destinatario revocado, preaviso imposible y relevo de emisor. |
| B13 R · B5/B6 | Lectura puntual, dataset y propuesta, matriz de exclusiones y retirada de módulos. | `CapabilityCoverageTests`, `McpDocumentationTests`, `AssistantActionDeclarationTests` y verificación por credencial. |

**Texto para Back**

> Con el contrato MS listo, implementá B2–B13 siguiendo Pasos, Invariantes y la matriz O01–T01. Respetá los dueños por base y la transacción de cada efecto. Usá los puertos comunes para trabajo durable, archivos y canales. Agregá a cada tarea las pruebas de su fila. Cubrí dos réplicas, convivencia de versiones, retiro y referencias tardías. No dependas del Centro N0 ni de ARCA para verificar Prueba.

## Front

| Tarea | Destino y referencia de Pasos | Prueba adicional |
| --- | --- | --- |
| F1 · K1 | Clientes Business y Platform desde contratos, patrón de recuperaciones | Esquemas estrictos, lector transitorio, `Money`, 422 y clave conservada al reintentar. |
| F2 R · F1 | `ModulesPage.tsx`, navegación y permisos | Uso, obligación y oferta independientes. Menú, URL, sesión cambiada y baja tras retiro. KAN-825 muestra la reactivación y abre la revisión solo con permiso de bandeja. |
| F3 R · F2 | Diálogos y adaptador de propuesta según Usuarios | D1, D3, D6 y D7. Confirmación, foco, pedido obsoleto, archivo de otro administrador y eliminación en curso. |
| F4 R · F1/F2 | `SubscribePage.tsx`, MS-Suscribir y M-MS-Suscribir. SDK según `embeddedSignup.ts` solo en O07. | Pasos 05–08. Cambio de cotización borra aceptación. O06 sin campos de tarjeta. Cancelar, volver, cambiar de organización y recargar sin doble alta. O07 con token de un uso. Contrastar con los estados móviles [Suscripto y Cambiando la tarjeta de V3G](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/ca3ef15f04875c4c2e275d35694cd5187995ee8e/docs/design/estudio/V1E-Sistema/pruebas.md#consolidación-v3g). Distinguir alta confirmada de pago pendiente y evitar el doble envío durante O07. |
| F5 R · F1 | Catálogo, ficha y precio según legales | Fechas límite, activación parcial y cuota con aumento diferido. |
| F6 R · F1 | Bandeja y decisión según recuperaciones | Conteos y filtros, motivo público, prueba reciente y competencia entre operadores. |
| F7 R · F1 | Lista y detalle de cobros | Duplicado financiero, revisión de contracargo y factura pendiente. |
| F8 R · F1 | `OrganizationModulesTab.tsx` y edición versionada | Concesiones independientes, plan, techo, edición concurrente y regreso desde otra organización. |
| F9 R · F1 | `ModulesBillingSection.tsx` y `MercadoPagoSection.tsx` | Cinco plazos con rangos, rotación pendiente, credenciales enmascaradas y modo bloqueado incluso con llamada directa. |

**Texto para Front**

> Usá el contrato MS generado y las escenas aprobadas de las cuatro marcas. Implementá F1–F9. Reutilizá el marco, formularios, tablas, navegación y estados existentes. Respetá las decisiones del servidor sobre acciones y permiso. Probá sesiones cruzadas, consentimiento, doble clic, recarga con cobro incierto y salida con el módulo apagado. Comprobá el adaptador del Asistente y el funcionamiento sin módulos opcionales.

## IA, reportes y MCP de la etapa

B13 y F3 entregan juntos `modules.request@1`, lector individual, dataset y MCP autorizados de D7. Comprobar catálogo y ejecución directa, mandato y revocación, cuota `integrationCall`, auditoría y ausencia de datos reservados en errores y conteos. El permiso de proponer no delega confirmación. Las siete escrituras de organización tienen una justificación individual en la matriz. Integraciones se puede retirar sin romper contratación, pagos ni avisos. Fichas vivas del Asistente y MCP se actualizan al implementar el catálogo y comprobarlo.

## Revisión y cierre

Riesgos principales de MS-01–16 en [la matriz de cobertura](../../features/modulos-operacion.md). Comprobar efectos y aislamiento con PostgreSQL real en central y operativa, restauración con datos históricos, señal caída y credencial revocada en pleno proceso. Redis acelera y coordina sin sustituir los índices y barreras durables. Sin afinidad. Aumentar consumidores con cupo acotado por destino y comparar un host con dos. Verificar coste de procesar avisos por lote y consulta de precios con cientos de organizaciones.

Antes de cerrar actualizar fichas, manuales es/en cuando correspondan, soporte operativo, privacidad, mensajes y retiro. Ejecutar contrato de cobertura, migración, inventario, suites y revisión según los dos hitos. Retirar el plan al cierre trasladando las verificaciones al backlog de la etapa.

## Verificación de la etapa

1. Con X e Y, dos empresas de X, un operador lector y uno con gestión, recorrer pedido, aprobación, vencimiento, prueba única y consulta del asistente. Repetir con credencial de Y y permiso revocado.
2. Con proveedor falso, alta en prueba, cambio de precio, rechazo, recuperación, tarjeta, baja, recontratación y acuse del contrato anterior. Conciliar después de restaurar y acreditar un solo derecho por período.
3. Ensayar corte parcial de Redis, pérdida de una réplica y pérdida total del broker. Conservar entrega aceptada, recuperar pendiente e investigar incierta. Medir reposo sin sondeo. Simular traslado durante exportación y disputa en primer lote.
4. En entorno de prueba autorizado ejecutar la matriz K0, plantillas y canales permitidos. Registrar qué se observó y qué queda fuera del simulador. Real sigue cerrado.
5. Galería y recorrido del [diseño](diseno.md). Verificar controles de accesibilidad, 320, 390, 768 y 1440, textos largos, ambos idiomas y cuatro marcas. Para KAN-825 recorrer `T22R-Reactivar` y `T22R-Pendientes` en ambos tamaños. Contrastar «Solo formularios», «Flow registrado», «Eco conciliado» y «Contacto nuevo» con el caso de revisión humana. Para V1A, V1B, V1C y V1D comprobar a 320 y 390 px el área táctil de 44 px, el foco y el texto completo de las acciones. Verificación del diseño y de la implementación son hitos distintos.
6. Entregar a N0 identidad, revisión, política del efecto, vigencia, anulación, canal activo, permisos y procedimiento de rescate. Confirmar que E10 y MS cumplieron las condiciones de la hoja de ruta antes de arrancar N0.

## Para decidir con el usuario

D1–D7 resueltas. Sin nuevas decisiones comerciales abiertas. Las 13 pantallas están aprobadas en ambas vistas y las cuatro marcas, incluidas Suscribirme y [V1A](diseno.md#v1a-aprobada), junto con [V1B aprobada](diseno.md#v1b-aprobada) y [V1C aprobada](diseno.md#v1c-aprobada). Rige [V1D aprobada](diseno.md#v1d-aprobada) en 12 y 13. Usar la [biblioteca V1E](../modernizacion-visual/plan-maestro.md#v1e--biblioteca-de-diseño) para contrastar los pasos 36–56 con los controles comunes. Las pruebas externas siguen requiriendo autorización independiente.
