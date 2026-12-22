# N7 · WhatsApp y conversaciones

_Fecha de origen · 2026-12-15_

**Estado:** pendiente · [V3D aprobada · 36–38](../../diseno/n7-n9.md) · [Programa](../../plan-maestro.md) · [Criterios de corrección](../../trazabilidad.md)

**Fuera de ventana.** Antes de habilitar esta salida comprobar 321 y reutilizar la recuperación de KAN-667 y la estimación por plantilla. Interrumpir tras aceptar la plantilla Utility, conciliar y reintentar sin un segundo envío ni cargo.

**Spec:** [Spec de n7 whatsapp](spec.md)

**Resultado exigido.** Canal de organización certificado y conversaciones enlazadas desde reglas o campañas sin motor de envío paralelo.

**Escenario de entrega.** Una campaña con WhatsApp abre el envío original y respeta el estado de ese número. El historial permanece y no se repite la difusión.

## Forma de trabajo

[Conductor](../../../../guides/conducir-una-etapa.md) en modo rápido. Programar primero el contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos individuales, última revisión y cierre dejan **Código listo**. La verificación sobre el corte da el segundo hito. Cada fila indica qué commit espera. El orden interno es conservador para evitar que dos tareas compartan archivos o migración. Back y front pueden avanzar en paralelo después de K1. (R) exige revisión adversarial en el cierre.

### Referencias que se contrastan al arrancar

- `Application/Modules/WhatsApp/Services/WhatsAppWaitingNoticeService.cs`
- `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs`
- `Application/Modules/WhatsApp/Services/WhatsAppTemplateService.cs`
- `Application/Modules/WhatsApp/Services/WhatsAppOptOutPolicy.cs`

Rutas de producción del back relativas a `src/ArquitecturaBaseMultitenant.<capa>`. Las del front son relativas a su repositorio. Cada ruta de destino es una previsión. Mantener el archivo existente cuando corresponda y colocar tests de dominio, aplicación, integración o arquitectura en su proyecto. El test específico indicado en la tabla se crea o amplía con el comportamiento de la última columna.

## Contrato

### K0 · Lo que dejaron las etapas anteriores (R) · pendiente

N6, módulo WhatsApp activo y configuración propia válida. Identificar todos los envíos existentes de E21, difusiones y espera por equipo antes de habilitar.

- Contrastar el caso «Una campaña con WhatsApp abre el envío original y respeta el estado de ese número.» con las fuentes, los [datos y la conducta](spec.md#datos). Resolver antes de dividir el trabajo los tipos, dueños y permisos de cada referencia.
- Cotejar con el [pedido de Diseño](../../diseno/general.md) los 3 elementos de esta tanda y sus pares en teléfono. Comprobar el tablero aprobado, estado alternativo y regreso desde cada enlace. Solo se programa la pantalla aprobada.
- **Riesgo a resolver.** No copiar el consentimiento local de WhatsApp en dos campos editables. Para un destino migrado, el registro de autorización del núcleo es autoridad de finalidad. WhatsApp sigue siendo autoridad de vínculo, estado del número, plantilla, ventana y baja del canal. Una negativa de cualquiera impide admitir.

### K1 · Espera K0 (R) · pendiente

Publicar las **6 operaciones** del [contrato de la spec](spec.md#contrato). La [base común](../../contratos.md) fija tipos, cuotas, privacidad, headers y errores. La siguiente tabla separa las familias de controllers. Dividir cada familia por recurso cuando cambie el permiso o la capacidad.

| Familia y archivo propuesto | Operaciones y permisos | Prueba obligatoria |
|---|---|---|
| `Api/Modules/Automations/Controllers/BusinessWhatsAppDeliveryController.cs` | 6 · `automations.read`, `automations.manage`, `automations.campaigns.manage`, `automations.channels.manage` | 404 con módulo apagado antes de comprobar el permiso. Validar un recurso ajeno. |

Los contratos van en la carpeta hermana `Contracts` del dueño, por recurso y verbo. Formar `WhatsAppDeliveryContractTests.cs` con éxito, entrada inválida, ámbito ajeno y conflicto. Comparar con `Api/Controllers/Account/NotificationsController.cs` y `Api/Modules/Forms/Controllers/BusinessFormCatalogsController.cs`. Generar OpenAPI y ejecutar `npm run contracts` en el front. La primera prueba de aceptación debe distinguir este resultado concreto. **El historial permanece y no se repite la difusión.**

#### Contrato y casos dirigidos

B2 y B3 correlacionan con la difusión existente. B6 verifica emisor y efecto. F2 y F3 contrastan la pérdida de plantilla y la revocación del vínculo antes de navegar. Probar con dobles y dejar separada la certificación del número real.

| Caso y resultado en la spec | Tareas responsables |
|---|---|
| [AV-07A · Un solo envío de WhatsApp](spec.md#aceptación-de-contrato) | B1–B7, F1–F3 |
| [AV-07B · Un solo transporte](spec.md#aceptación-de-contrato) | B2–B6, B8, F1–F3 |

> Contrato N7. Incluí AV-07A, AV-07B en los ejemplos de K1 y en los tests dirigidos de las tareas indicadas. Tomá docs/plans/notificaciones/etapas/n07-whatsapp/plan.md. Completá K0 y K1. Comprobá en particular «Solo WhatsApp instalado». Anotá toda diferencia en Cambios al contrato y dejá los ejemplos del caso válido, del rechazo y del cambio concurrente disponibles para los dos carriles.

### Límites físicos de esta entrega

El puerto vive en Application/Interfaces/Integrations/Notifications. WhatsApp implementa el envío, conserva el vínculo de conversación y la fuente de baja. Automations solo guarda configuración, referencia y estado de su propia ejecución.

**Alcance del 20/12 · AV-07B.** B2–B6, B8, F1–F3 cubren el caso de la spec en contrato, implementación y prueba dirigida. Extender D6 al número propio autorizado. Correlacionar esperas y difusiones con E10, incluido «No avisar». Mantener separado el contacto de seguridad de Identidad. No crear una segunda agenda o ruta de proveedor. Aplicar la [matriz por canal](../../creacion-asistida.md#matriz-de-operación-y-canal) y verificar el [transporte](../../entrega-programada.md) con el productor de esta fase.

## Back

| Estado y tarea | Espera | Destino y cambio | Referencia y prueba dirigida |
|---|---|---|---|
| Pendiente · B1 (R) | K1 | `Domain/WhatsApp/WhatsAppCustomer.cs` · Acordar proyección y precedencia de bajas. Registrar posición y referencia al destino, conservar historial previo | `Domain/Authorization/Role.cs` · `WhatsAppDeliveryWhatsAppCustomerTests.cs` → Baja más reciente gana aun con sincronización inversa |
| Pendiente · B2 (R) | B1 | `Application/Interfaces/Integrations/Notifications/IConversationDelivery.cs` · Separar consulta de opciones, solicitud de envío y lectura de resultado en puertos neutrales | `Application/Modules/WhatsApp/Services/WhatsAppWaitingNoticeService.cs` · `WhatsAppDeliveryIConversationDeliveryTests.cs` → Retirar cualquiera de los dos módulos no rompe la composición |
| Pendiente · B3 (R) | B2 | `Application/Modules/WhatsApp/Services/WhatsAppBroadcastService.cs` · Consumir referencia aprobada y correlacionar difusión con efecto. Mantener el editor simple y su autorización | `Application/Modules/WhatsApp/Services/WhatsAppWaitingNoticeService.cs` · `WhatsAppDeliveryWhatsAppBroadcastServiceTests.cs` → Una difusión visible en dos páginas conserva una entrega |
| Pendiente · B4 (R) | B3 | `Application/Modules/Automations/Services/WhatsAppBindingService.cs` · Validar referencias autorizadas para regla o campaña, idioma y coincidencia de parámetros por revisión | `Application/Modules/WhatsApp/Services/WhatsAppWaitingNoticeService.cs` · `WhatsAppDeliveryWhatsAppBindingServiceTests.cs` → Un writer de regla no edita una campaña por cambiar el ID |
| Pendiente · B5 (R) | B4 | `Application/Modules/WhatsApp/Services/WhatsAppWaitingNoticeService.cs` · Resolver política de espera y origen de atención sin duplicar avisos de equipo. Cortar por episodio | `Application/Modules/WhatsApp/Services/WhatsAppWaitingNoticeService.cs` · `WhatsAppDeliveryWhatsAppWaitingNoticeServiceTests.cs` → Cambiar política con mensajes pendientes no envía dos veces |
| Pendiente · B6 (R) | B5 | `Infrastructure/Modules/WhatsApp/Persistence/WhatsAppEffectLinkConfiguration.cs` · Vincular efecto y mensaje existente, recibo tardío, derivación y supresión de canal. Reusar webhook de WhatsApp | `Infrastructure/Persistence/Readers/RoleReader.cs` · `WhatsAppDeliveryWhatsAppEffectLinkConfigurationTests.cs` → Múltiples recibos conservan orden y resultado incierto para revisar |
| Pendiente · B7 (R) | B6 | `Infrastructure/Modules/Automations/Persistence/Configurations/WhatsAppDeliveryConfiguration.cs` · Distribuir por dueño los mapeos de la spec, índices, protecciones y filtros por destino. Separar la configuración del núcleo y la del módulo. Una migración por destino bajo un único responsable, con snapshot y datos de versión anterior | `RoleConfiguration.cs` · `WhatsAppDeliveryMigrationTests.cs` → El historial permanece y no se repite la difusión |
| Pendiente · B8 (R) | B7 | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/WhatsAppDeliveryIsolationTests.cs` · Ejecutar la misma operación visible, ajena y revocada en dos copias. Cubrir cierre, purga y exclusión de datos del perfil anterior | `LiveNoticesMultiCopyTests.cs` · `WhatsAppDeliveryIsolationTests.cs` → Ningún cambio de canal ni entrega de conversación |
| Pendiente · B9 (R) | B8 | `Application/Modules/Automations/Services/WhatsAppDeliveryReadSource.cs` · Aplicar la matriz de acciones de esta etapa. Separar fuentes, adaptadores y pruebas de exclusión humana. Actualizar el inventario MCP solo para capacidades efectivamente registradas | `RoleActionSource.cs` · `WhatsAppDeliveryCapabilityTests.cs` → La ruta y el permiso coinciden con la operación y se rechaza el acceso revocado |

**Datos bajo control de la migración.** `AutomationWhatsAppBindings`, `WhatsAppEffectLinks`, `WhatsAppConsentPositions`. La primera tarea que use una tabla introduce su mapeo y lector mínimo en la misma unidad compilable. La tarea de persistencia integra las configuraciones, revisa el inventario de tablas, ejecuta la migración y compara el snapshot. Registrar sujetos en la exportación y el cierre y comprobar la purga también en organizaciones suspendidas.

**Trabajo con carga.** Delegar la espera de Meta al ejecutor existente, limitar por número y organización, paginar opciones y correlacionar recibos sin buscar por teléfono en todas las cuentas.

**Paso entre versiones.** Copiar al padrón solo evidencia válida y retiros del canal, conservando la procedencia. Comparar decisiones en lectura paralela sin emitir. Cortar por número y finalidad. Si difieren, mantener supresión y devolver el control al flujo previo sin duplicar la obligación.

> Back N7. Seguí docs/plans/notificaciones/etapas/n07-whatsapp/plan.md con el contrato cerrado. Ejecutá B1 a B9 en orden. Hacé fallar el caso «Revocar plantilla antes de salir», implementá y comprobá «Estado no elegible, ningún texto libre sustituto». Un test dirigido y el build por tarea. Conservá los límites de dependencias y la autoridad de cada capa.

## Front

**AV-07B · F1–F3.** Aplicar los [cambios de Diseño](../../diseno/general.md#avisos-puntuales-internos) y la [prueba de la spec](spec.md#aceptación-de-contrato) en las tareas indicadas. Aplicar [NA-Revision aprobada el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado) en los pares indicados en [Pantallas](spec.md#pantallas) y conservar la base en lo demás.

Referencia real para estructura y estados en `src/modules/whatsapp/templates/pages/TemplatesPage.tsx`. El detalle funcional de cada fila está en [Pantallas](spec.md#pantallas). Usar la estructura del propietario, clientes en `api/`, códigos en `errors.ts`, textos es/en y carga diferida de páginas. Compartir en `shared/` únicamente presentación y contratos neutrales.

| Tarea | Espera | Tablero y destino | Prueba de interacción |
|---|---|---|---|
| Pendiente · F1 (R) | K1 | `NT-WhatsApp` · `V3D-WhatsApp` → `src/modules/automations/pages/WhatsAppDeliveryPage.tsx` | `WhatsAppDeliveryPage.test.tsx` · En móvil destacar el número elegido. Plantilla retirada, ventana cerrada o cuenta ajena bloquean la salida. No ofrecer números de Plataforma. |
| Pendiente · F2 (R) | F1 | `NT-Canal-Estado` · `V3D-Estado` → `src/modules/automations/pages/WhatsAppAvailabilityPage.tsx` | `WhatsAppAvailabilityPage.test.tsx` · En móvil separar disponibilidad de resultado. Ante desconexión mostrar última comprobación y suspender nuevas admisiones sin enviar de nuevo. |
| Pendiente · F3 (R) | F2 | `NT-Conversacion` · `V3D-Conversacion` → `src/modules/whatsapp/components/NoticeConversation.tsx` | `NoticeConversation.test.tsx` · En móvil volver a la conversación y conservar posición. Perder el permiso elimina el vínculo. Con solo WhatsApp contratado subsiste la difusión simple. |

Al completar el primer componente de cada acceso, enlazar la ruta del dueño, consulta, permisos, retorno y caché. Las escenas compartidas se montan en los contenedores de `src/areas/personal/notifications/pages/` y `src/areas/business/notifications/pages/` según su acceso, con pruebas por separado. No cargar páginas de módulos desde layouts. El adaptador de acción se incorpora con su formulario, siguiendo `src/areas/business/roles/assistantActions.ts`.

> Front N7. Tomá docs/plans/notificaciones/etapas/n07-whatsapp/plan.md. Con K1 cerrado, resolvé F1 a F3 con los estados descritos en la spec. Mostrá cómo se verifica «Comparar Difusiones, campaña y conversación sobre un número propio. Cambiar la ventana entre selección y salida. Simular permiso perdido antes de abrir el chat. Certificación real solo con autorización y caso de prueba propio.» con los datos de prueba. Corré prueba dirigida, tsc -b y lint de lo tocado. Registrá la entrada al recorrido sin repetir la verificación de la etapa.

## IA, reportes y MCP de la etapa

NT-WhatsApp usa dos IDs separados para los dos recursos, con referencias ya validadas. org_automation_whatsapp_availability y dimensión WhatsApp en automation_deliveries. Para conversaciones se conservan los permisos, lector y exclusiones del propio módulo.

Guardados que se prueban con una propuesta tipada por acceso y recurso, cada uno con su versión separada.

- `rulewhatsapp.edit@1` → `PUT /api/organization/automations/rules/{id}/whatsapp`
- `campaignwhatsapp.edit@1` → `PUT /api/organization/automations/campaigns/{id}/whatsapp`

Usar `Application/Modules/Automations/Services/WhatsAppDeliveryActionSource.cs` como destino de propuestas siguiendo `Application/Services/Roles/RoleActionSource.cs`. Implementar los writers dentro de `Api/Modules/Automations/` por recurso, con `Api/Modules/Forms/FormCatalogMcpWriter.cs` de referencia. Comparar el digest del pedido y reautorizar al reanudar.

Comparar lecturas con `RoleReadSource.cs` y datasets con `FormCatalogDatasetSource.cs`. Declarar filtros en la consulta base, dimensiones y medidas tipadas. Revisar `McpDocumentationTests`, `AssistantActionDeclarationTests` y `CapabilityCoverageTests`. Las rutas H de la spec llevan razón humana y exclusión comprobada sin elevar el máximo histórico.

## Revisión y cierre

**Una entrega por destinatario autorizado.** No copiar el consentimiento local de WhatsApp en dos campos editables. Para un destino migrado, el registro de autorización del núcleo es autoridad de finalidad. WhatsApp sigue siendo autoridad de vínculo, estado del número, plantilla, ventana y baja del canal. Una negativa de cualquiera impide admitir. Cruzar con el [backlog](../../../../backlog.md) y las [reglas de verificación](../../verificacion.md). Al cerrar, actualizar `docs/features/notificaciones.md`, integraciones, Asistente y MCP, el manual de las tareas verificables y los AGENTS de carpetas nuevas. La revisión de E10 conserva los ensayos que requieran topología de despliegue. Trasladar la sección siguiente al backlog y conservar el vínculo a la spec hasta completar el cierre.

## Verificación de la etapa n7-whatsapp

En AV-07A contrastar la bandeja con los [pares aprobados T22R-Plantilla y T22R-Pendientes](../../../traspasos/22/spec.md#diseño-aprobado-del-traspaso-22) de WhatsApp. Dentro de B1–B7 y F1–F3, probar en la misma bandeja una campaña en curso, una revisión manual de KAN-825 y un formulario fuera de ventana. Al retirar la plantilla entre vista previa y confirmación, no hay envío alternativo. La campaña no resuelve la entrada ni cambia la ventana. Verificar un único efecto al reentregar y conservar el emisor de Soporte.

Cruzar AV-07A, AV-07B con los resultados de los dos carriles y el [criterio común de aceptación](../../verificacion.md#aceptación-por-etapa). En la copia del corte, reproducir el recorrido de usuario y la pérdida de autoridad o el fallo indicado en la spec. Verificar efectos persistidos y efectos ausentes.

Comparar Difusiones, campaña y conversación sobre un número propio. Cambiar la ventana entre selección y salida. Simular permiso perdido antes de abrir el chat. Certificación real solo con autorización y caso de prueba propio.

Cerrar la ventana después de programar. Revocar plantilla en una WABA, quitar el número y cambiar el contacto vinculado. Repetir webhook, recibir baja y demorar recibo de aceptación. Probar E21 y aviso por equipo simultáneos sin duplicación. Retirar WhatsApp y conservar correo.

En el front, `scripts/test-e2e-real-n7.mjs` recorre los casos de [Cómo se cierra](spec.md#cómo-se-cierra). `scripts/recorrido-usuario-n7.mjs` y `docs/design/recorridos/n7-whatsapp.json` conservan identidad inicial, regreso y resultado. `scripts/galeria-etapa-n7.mjs` contrasta `NT-WhatsApp`, `NT-Canal-Estado`, `NT-Conversacion` y variantes móviles como antecedentes. La referencia visual definitiva es `V3D-WhatsApp`, `V3D-Estado`, `V3D-Conversacion` con sus pares `M-` en las cuatro marcas. Cubrir 1440, 390 y 320, con control del quiebre a 768. Verificar contrato y E2E una vez en la copia del corte. Proveedores reales solo con autorización explícita.

## Relación con otras etapas

- **Usa de las anteriores.** [N6](../n06-clientes/plan.md) · Cortes verificables, preferencias independientes del módulo comercial, baja sin cuenta y campaña B2C con remitente autorizado.
- **Deja para las siguientes.** Canal de organización certificado y conversaciones enlazadas desde reglas o campañas sin motor de envío paralelo. Consumidores directos [N8](../n08-secuencias/plan.md).

## Cambios al contrato

## Para decidir

Producto cerrado según [NOT-048–054 y D1–D7](../../plan-maestro.md#decisiones-y-alcance). Las [ampliaciones visuales](../../diseno/general.md#ampliaciones-del-20-de-diciembre) conservan su propia validación. La validación visual pertenece al lienzo de esta tanda.
