# N3 · Correo, resúmenes y diagnóstico

_Fecha de origen · 2026-12-15_

**Estado:** pendiente · [V3B aprobada · 10–14](../../diseno/n1-n3.md) · [Programa](../../plan-maestro.md) · [Criterios de corrección](../../trazabilidad.md)

**Spec:** [Spec de n3 correo](spec.md)

**Resultado exigido.** Aceptación idempotente por efecto, correo operativo separado de identidad y diagnóstico propio.

**Escenario de entrega.** Un proveedor demora la respuesta mientras otro proceso intenta recuperar el trabajo. Recuperar una aceptación y rechazar el segundo contenido.

## Forma de trabajo

[Conductor](../../../../guides/conducir-una-etapa.md) en modo rápido. Programar primero el contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos individuales, última revisión y cierre dejan **Código listo**. La verificación sobre el corte da el segundo hito. Cada fila indica qué commit espera. El orden interno es conservador para evitar que dos tareas compartan archivos o migración. Back y front pueden avanzar en paralelo después de K1. (R) exige revisión adversarial en el cierre.

### Referencias que se contrastan al arrancar

- `Application/Services/Messaging/OutboxDispatchService.cs`
- `Infrastructure/Messaging/OutboxDrain.cs`
- `Application/Interfaces/Integrations/Messaging/IOutbox.cs`
- `Application/Services/Messaging/MessageQuotaGuard.cs`
- `Infrastructure/Queues/DispatchHost.cs`

Rutas de producción del back relativas a `src/ArquitecturaBaseMultitenant.<capa>`. Las del front son relativas a su repositorio. Cada ruta de destino es una previsión. Mantener el archivo existente cuando corresponda y colocar tests de dominio, aplicación, integración o arquitectura en su proyecto. El test específico indicado en la tabla se crea o amplía con el comportamiento de la última columna.

## Contrato

### K0 · Lo que dejaron las etapas anteriores (R) · pendiente

N2 y aceptación idempotente del despacho aprobada en H07. Comprobar presupuesto SMTP, contratos de vigencia y observadores de salida.

- Contrastar el caso «Un proveedor demora la respuesta mientras otro proceso intenta recuperar el trabajo.» con las fuentes, los [datos y la conducta](spec.md#datos). Resolver antes de dividir el trabajo los tipos, dueños y permisos de cada referencia.
- Cotejar con el [pedido de Diseño](../../diseno/general.md) los 5 elementos de esta tanda y sus pares en teléfono. Comprobar el tablero aprobado, estado alternativo y regreso desde cada enlace. Solo se programa la pantalla aprobada.
- **Riesgo a resolver.** La aceptación y el mensaje se confirman en el destino receptor. Ante pérdida de respuesta, consultar la clave original. No confundir intento de transporte con nueva intención humana. El proveedor se espera fuera de toda transacción y una revisión no libera una reserva incierta.

### K1 · Espera K0 (R) · pendiente

Publicar las **16 operaciones** del [contrato de la spec](spec.md#contrato). La [base común](../../contratos.md) fija tipos, cuotas, privacidad, headers y errores. La siguiente tabla separa las familias de controllers. Dividir cada familia por recurso cuando cambie el permiso o la capacidad.

| Familia y archivo propuesto | Operaciones y permisos | Prueba obligatoria |
|---|---|---|
| `Api/Modules/Automations/Controllers/BusinessDeliveryController.cs` | 11 · `propio`, `automations.read`, `automations.manage`, `automations.export` | 404 con módulo apagado antes de comprobar el permiso. Validar un recurso ajeno. |
| `Api/Controllers/Platform/PlatformDeliveryController.cs` | 5 · `platform.notifications.read`, `platform.notifications.manage` | Operador individual, evidencia y motivo donde corresponda. Sin entrar a una organización desde la transacción. |

Los contratos van en la carpeta hermana `Contracts` del dueño, por recurso y verbo. Formar `DeliveryContractTests.cs` con éxito, entrada inválida, ámbito ajeno y conflicto. Comparar con `Api/Controllers/Account/NotificationsController.cs` y `Api/Modules/Forms/Controllers/BusinessFormCatalogsController.cs`. Generar OpenAPI y ejecutar `npm run contracts` en el front. La primera prueba de aceptación debe distinguir este resultado concreto. **Recuperar una aceptación y rechazar el segundo contenido.**

#### Contrato y casos dirigidos

Incluir el comprobante del receptor H07 en B4–B6. En B7 sumar DeliveryExportService y el despacho paginado por el puerto de archivos, sin ampliar las responsabilidades de revisión. B9 incorpora DeliveryExports y la liberación de sus vínculos. B11 registra automations.export y mantiene separadas la consulta semántica y la exportación humana. F2 solicita, sigue y descarga mediante el cliente común.

| Caso y resultado en la spec | Tareas responsables |
|---|---|
| [AV-03A · Aceptación local y efecto](spec.md#aceptación-de-contrato) | B1, B4–B7, B9–B10, F2–F4 |
| [AV-03B · Exportación de entregas](spec.md#aceptación-de-contrato) | B7, B9–B11, F2 |
| [AV-03C · Aviso común y entrega única](spec.md#aceptación-de-contrato) | B2–B7, B10, F1–F4 |

> Contrato N3. Incluí AV-03A, AV-03B, AV-03C en los ejemplos de K1 y en los tests dirigidos de las tareas indicadas. Tomá docs/plans/notificaciones/etapas/n03-correo/plan.md. Completá K0 y K1. Comprobá en particular «Receptor confirma y se corta la respuesta». Anotá toda diferencia en Cambios al contrato y dejá los ejemplos del caso válido, del rechazo y del cambio concurrente disponibles para los dos carriles.

### Límites físicos de esta entrega

Los perfiles operativos pertenecen a Plataforma. La selección de resumen del miembro y las entregas configurables pertenecen al módulo. Los contratos entre bases van en la autoridad de Mensajería. El proveedor no se referencia desde Domain ni desde el servicio de aprobación.

**Alcance del 20/12 · AV-03C.** B2–B7, B10, F1–F4 cubren el caso de la spec en contrato, implementación y prueba dirigida. D5. Mantener trazas de coincidencia separadas del costo por efecto y de cada intento. Para el relevo de credenciales de E10 verificar alta, rotación, credenciales existentes y cambio de anticipación por evento. Reutilizar los resultados de baja de cuenta sin exigir sesión. Aplicar la [matriz por canal](../../creacion-asistida.md#matriz-de-operación-y-canal) y verificar el [transporte](../../entrega-programada.md) con el productor de esta fase.

## Back

| Estado y tarea | Espera | Destino y cambio | Referencia y prueba dirigida |
|---|---|---|---|
| Pendiente · B1 (R) | K1 | `Domain/Automations/AutomationDelivery.cs` · Separar estados de admisión, intento, aceptación e incertidumbre. Enlazar intentos causales y vigencia inmutable | `Domain/Authorization/Role.cs` · `DeliveryAutomationDeliveryTests.cs` → Rechazo recuperable habilita nuevo intento y el estado incierto nunca lo habilita |
| Pendiente · B2 (R) | B1 | `Application/Modules/Automations/Services/DigestService.cs` · Resolver preferencia propia y calendario, agrupación breve por episodio separada de ventana diaria y silencio | `Application/Services/Messaging/OutboxDispatchService.cs` · `DeliveryDigestServiceTests.cs` → Repetición de hora civil y ventana nocturna producen una sola programación |
| Pendiente · B3 (R) | B2 | `Application/Modules/Automations/Services/DigestAssemblyService.cs` · Releer referencias y elegibilidad al componer. Generar contenido mínimo por DisplayFormatter y destino canónico | `Application/Services/Messaging/OutboxDispatchService.cs` · `DeliveryDigestAssemblyServiceTests.cs` → Revocación durante espera, lista vacía y falta de correo verificado |
| Pendiente · B4 (R) | B3 | `Application/Services/Messaging/OutboxDispatchService.cs` · AV-03C y trabajo 10. Desde `IntegrationCredentialService` programar por el puerto del núcleo el aviso con su revisión al alta o rotación. Probar vigentes previas y cambio de anticipación sin Automations, sin duplicar el emisor. Integrar aceptación definida por H07 y observador recuperable por referencia. No acoplar commits entre destinos ni repetir observadores | `Application/Services/Messaging/OutboxDispatchService.cs` · `DeliveryOutboxDispatchServiceTests.cs` → Pérdida de respuesta en ambas direcciones y cambio de generación |
| Pendiente · B5 (R) | B4 | `Application/Modules/Automations/Services/DeliveryAdmissionService.cs` · Reservar presupuesto por identidad de efecto y propósito. Aplicar KAN-475 y proteger prioridades de códigos | `Application/Services/Messaging/OutboxDispatchService.cs` · `DeliveryAdmissionServiceTests.cs` → Volumen de resúmenes no consume el cupo de Identidad |
| Pendiente · B6 (R) | B5 | `Infrastructure/Messaging/OutboxDrain.cs` · Conectar perfil de salida operacional acordado en E10, medir servicio y freno separado antes de habilitar. No multiplicar hosts por regla | `Infrastructure/Messaging/OutboxDrain.cs` · `DeliveryOutboxDrainTests.cs` → Proveedor demorado, reserva de conexiones respetada y progreso de otra organización |
| Pendiente · B7 (R) | B6 | `Application/Modules/Automations/Services/DeliveryReviewService.cs` · Separar revisión de reintento y lector de diagnóstico propio. Correlacionar recepción tardía con versión | `Application/Services/Messaging/OutboxDispatchService.cs` · `DeliveryReviewServiceTests.cs` → Dos operadores revisan el mismo efecto y un único cambio prospera |
| Pendiente · B8 (R) | B7 | `Application/Services/Platform/OperationalSenderService.cs` · Registrar `platform.notifications.read` y `platform.notifications.manage` en el catálogo de Plataforma y recursos es/en. Probar operador de solo lectura sin conceder gestión ni roles. Administrar perfil, verificación y prueba aislada bajo permiso individual. Sin exponer secretos | `Application/Services/Messaging/OutboxDispatchService.cs` · `DeliveryOperationalSenderServiceTests.cs` → Dominio no verificado bloquea admisión incluso desde otra réplica |
| Pendiente · B9 (R) | B8 | `Infrastructure/Modules/Automations/Persistence/Configurations/DeliveryConfiguration.cs` · Distribuir por dueño los mapeos de la spec, índices, protecciones y filtros por destino. Separar la configuración del núcleo y la del módulo. Una migración por destino bajo un único responsable, con snapshot y datos de versión anterior | `RoleConfiguration.cs` · `DeliveryMigrationTests.cs` → Recuperar una aceptación y rechazar el segundo contenido |
| Pendiente · B10 (R) | B9 | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/DeliveryIsolationTests.cs` · Ejecutar la misma operación visible, ajena y revocada en dos copias. Cubrir cierre, purga y exclusión de datos del perfil anterior | `LiveNoticesMultiCopyTests.cs` · `DeliveryIsolationTests.cs` → Como máximo un resumen vigente por período y sin inundar el proveedor |
| Pendiente · B11 (R) | B10 | `Application/Modules/Automations/Services/DeliveryReadSource.cs` · Aplicar la matriz de acciones de esta etapa. Separar fuentes, adaptadores y pruebas de exclusión humana. Actualizar el inventario MCP solo para capacidades efectivamente registradas | `RoleActionSource.cs` · `DeliveryCapabilityTests.cs` → La ruta y el permiso coinciden con la operación y se rechaza el acceso revocado |

**Datos bajo control de la migración.** `AutomationDigests`, `DigestWindows`, `AutomationDeliveries`, `DeliveryAttempts`, `DeliveryAcceptances`, `OperationalSenderProfiles`. La primera tarea que use una tabla introduce su mapeo y lector mínimo en la misma unidad compilable. La tarea de persistencia integra las configuraciones, revisa el inventario de tablas, ejecuta la migración y compara el snapshot. Registrar sujetos en la exportación y el cierre y comprobar la purga también en organizaciones suspendidas.

**Trabajo con carga.** Una página de referencias por resumen, sin cargar toda la historia. Devolver conexiones locales antes de esperar al proveedor. Rotar organizaciones y preservar orden por destino.

**Paso entre versiones.** Instalar primero el lector de resultados y el comprobante de aceptación H07. Poner el canal en modo de ensayo. Comparar un día civil de ventanas. Abrir un perfil de prueba controlada. Para revertir, congelar admisión, drenar y consultar efectos existentes por clave.

> Back N3. Seguí docs/plans/notificaciones/etapas/n03-correo/plan.md con el contrato cerrado. Ejecutá B1 a B11 en orden. Hacé fallar el caso «Cambiar de zona y perder visibilidad del único ítem», implementá y comprobá «Suprimir el resumen sin cobrar envío». Un test dirigido y el build por tarea. Conservá los límites de dependencias y la autoridad de cada capa.

## Front

**AV-03C · F1–F4.** Aplicar los [cambios de Diseño](../../diseno/general.md#variantes-compartidas) y la [prueba de la spec](spec.md#aceptación-de-contrato) en las tareas indicadas. Aplicar [NA-Revision aprobada el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado) en los pares indicados en [Pantallas](spec.md#pantallas) y conservar la base en lo demás.

Referencia real para estructura y estados en `src/modules/assistant/components/AssistantReportCard.tsx`. El detalle funcional de cada fila está en [Pantallas](spec.md#pantallas). Usar la estructura del propietario, clientes en `api/`, códigos en `errors.ts`, textos es/en y carga diferida de páginas. Compartir en `shared/` únicamente presentación y contratos neutrales.

| Tarea | Espera | Tablero y destino | Prueba de interacción |
|---|---|---|---|
| Pendiente · F1 (R) | K1 | `NT-Resumen` · `V3B-Resumen` → `src/modules/automations/pages/DigestPreferencesPage.tsx` | `DigestPreferencesPage.test.tsx` · En teléfono mostrar el efecto de cruzar medianoche y el próximo día hábil cuando corresponda a un calendario instalado. Sin correo verificado ofrecer ir a Mi cuenta. Evitar resumen vacío. |
| Pendiente · F2 (R) | F1 | `NT-Entregas` · `V3B-Entregas` → `src/modules/automations/pages/NoticeDeliveriesPage.tsx` | `NoticeDeliveriesPage.test.tsx` · En teléfono el detalle sustituye columnas secundarias. Separar aceptación de lectura. Sin permiso de origen desaparece también de totales y descarga. |
| Pendiente · F3 (R) | F2 | `NT-Diagnostico` · `V3B-Diagnostico` → `src/modules/automations/pages/MyDeliveryDiagnosisPage.tsx` | `MyDeliveryDiagnosisPage.test.tsx` · En móvil una explicación y una acción. No identificar reglas privadas, roles o decisiones de otro usuario. El administrador solo recibe una causa operacional. |
| Pendiente · F4 (R) | F3 | `NT-Revision` · `V3B-Revision` → `src/modules/automations/pages/DeliveryReviewPage.tsx` | `DeliveryReviewPage.test.tsx` · En teléfono separar revisión de reintento. Doble clic conserva la operación original. Un recibo tardío durante la confirmación invalida la acción. |
| Pendiente · F5 (R) | F4 | `Plat-NT-Remitentes` · `V3B-Remitentes` → `src/areas/platform/notifications/pages/OperationalSendersPage.tsx` | `OperationalSendersPage.test.tsx` · En teléfono ocultar material de conexión. Credencial inválida o falta de capacidad impide habilitar. Un fallo del grupo operativo no toca códigos ni invitaciones. |

Al completar el primer componente de cada acceso, enlazar la ruta del dueño, consulta, permisos, retorno y caché. Las escenas compartidas se montan en los contenedores de `src/areas/personal/notifications/pages/` y `src/areas/business/notifications/pages/` según su acceso, con pruebas por separado. No cargar páginas de módulos desde layouts. El adaptador de acción se incorpora con su formulario, siguiendo `src/areas/business/roles/assistantActions.ts`.

> Front N3. Tomá docs/plans/notificaciones/etapas/n03-correo/plan.md. Con K1 cerrado, resolvé F1 a F5 con los estados descritos en la spec. Mostrá cómo se verifica «Ejecutar la misma ocurrencia contra base compartida y dedicada, simular respuesta perdida, observar reserva incierta y medir que siga entrando un código de acceso. Hacer la prueba real solo con remitente y destino controlados.» con los datos de prueba. Corré prueba dirigida, tsc -b y lint de lo tocado. Registrá la entrada al recorrido sin repetir la verificación de la etapa.

## IA, reportes y MCP de la etapa

NT-Resumen solo admite preferencia del miembro. org_automation_delivery_status y dataset automation_deliveries por finalidad, canal, período y resultado. Cantidad de efectos distintos, sin direcciones. Exportar exige automations.export y permiso del origen. Incertidumbre, revisión y reintento son humanos.

No se agrega un guardado conversacional en esta etapa. Las operaciones humanas con efectos quedan en su trámite autorizado.



Comparar lecturas con `RoleReadSource.cs` y datasets con `FormCatalogDatasetSource.cs`. Declarar filtros en la consulta base, dimensiones y medidas tipadas. Revisar `McpDocumentationTests`, `AssistantActionDeclarationTests` y `CapabilityCoverageTests`. Las rutas H de la spec llevan razón humana y exclusión comprobada sin elevar el máximo histórico.

## Revisión y cierre

**Continuidad del despacho operativo.** La aceptación y el mensaje se confirman en el destino receptor. Ante pérdida de respuesta, consultar la clave original. No confundir intento de transporte con nueva intención humana. El proveedor se espera fuera de toda transacción y una revisión no libera una reserva incierta. Cruzar con el [backlog](../../../../backlog.md) y las [reglas de verificación](../../verificacion.md). Al cerrar, actualizar `docs/features/notificaciones.md`, comunicaciones, remitentes y permisos, el manual de las tareas verificables y los AGENTS de carpetas nuevas. La revisión de E10 conserva los ensayos que requieran topología de despliegue. Trasladar la sección siguiente al backlog y conservar el vínculo a la spec hasta completar el cierre.

## Verificación de la etapa n3-correo

Cruzar AV-03A, AV-03B, AV-03C con los resultados de los dos carriles y el [criterio común de aceptación](../../verificacion.md#aceptación-por-etapa). En la copia del corte, reproducir el recorrido de usuario y la pérdida de autoridad o el fallo indicado en la spec. Verificar efectos persistidos y efectos ausentes.

Ejecutar la misma ocurrencia contra base compartida y dedicada, simular respuesta perdida, observar reserva incierta y medir que siga entrando un código de acceso. Hacer la prueba real solo con remitente y destino controlados.

Cortar tras commit receptor, repetir recepción y verificar una obligación. Revocar correo, rol y módulo antes del despacho. Probar zona que repite hora, resumen vacío, suspensión, cuota agotada y entrega incierta sin fallback ni reintento MCP.

En el front, `scripts/test-e2e-real-n3.mjs` recorre los casos de [Cómo se cierra](spec.md#cómo-se-cierra). `scripts/recorrido-usuario-n3.mjs` y `docs/design/recorridos/n3-correo.json` conservan identidad inicial, regreso y resultado. `scripts/galeria-etapa-n3.mjs` contrasta `NT-Resumen`, `NT-Entregas`, `NT-Diagnostico`, `NT-Revision`, `Plat-NT-Remitentes` y variantes móviles como antecedentes. La referencia visual definitiva es `V3B-Resumen`, `V3B-Entregas`, `V3B-Diagnostico`, `V3B-Revision`, `V3B-Remitentes` con sus pares `M-` en las cuatro marcas. Cubrir 1440, 390 y 320, con control del quiebre a 768. Verificar contrato y E2E una vez en la copia del corte. Proveedores reales solo con autorización explícita.

## Relación con otras etapas

- **Usa de las anteriores.** [N2](../n02-escalamientos/plan.md) · El núcleo recuerda sin suscripción. Automations escalona una sola vez la tarea de aprobación todavía abierta.
- **Deja para las siguientes.** Aceptación idempotente por efecto, correo operativo separado de identidad y diagnóstico propio. Consumidores directos [N4](../n04-politicas/plan.md).

## Cambios al contrato

## Para decidir

Producto cerrado según [NOT-048–054 y D1–D7](../../plan-maestro.md#decisiones-y-alcance). Las [ampliaciones visuales](../../diseno/general.md#ampliaciones-del-20-de-diciembre) conservan su propia validación. La validación visual pertenece al lienzo de esta tanda.
