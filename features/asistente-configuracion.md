---
title: "Configuración y topes"
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/asistente/configurar) · [Recorridos de QA](/manual/pruebas/index)</Tip>

**Revisado:** 2026-12-13

Cuándo el asistente está configurado, las dos claves, el catálogo de modelos, el cupo diario, los topes del mes, sus avisos y la pantalla de uso. Lo común del módulo (accesos, rutas y errores) está en el [resumen](/features/asistente).

## Estado y configuración

- **`configured`** exige clave, un modelo activo compatible con el esfuerzo y, con la clave propia, la política y un Dueño con correo verificado. Sin eso, el chat responde `Assistant.Settings.NotConfigured` y las consultas rápidas siguen andando. `canConfigure` mide su propio permiso. Leer el estado no acepta el aviso ni crea períodos.
- **Dos claves por organización** (`mode`): `PlatformKey` paga Plataforma con sus topes; `OwnKey` usa la clave de Anthropic de la organización, si su política lo permite (`Assistant.Settings.OwnKeyNotAllowed`), y entonces la organización fija sus topes. Con la de Plataforma, tocar los topes da `Assistant.Settings.PlatformLimitsReadOnly`. Guardar `OwnKey` exige un Dueño activo con correo verificado (`Assistant.Settings.AlertRecipientRequired`), porque a él van los avisos del tope.
- **La clave** es de solo escritura: entra con `keyAction: replace` y las respuestas dan solo `hasKey` y `maskedKeySuffix` (los últimos 4). Se guarda cifrada con el anillo de claves de IA (`AiKeyRingControl`, [ADR 0065](/decisions/0065-contenido-del-chat-cifrado)); los pedidos con secretos o texto tienen el `ToString` redactado.
- **Plataforma** fija el modelo por defecto, los modelos que pueden elegir las organizaciones, el esfuerzo, el cupo diario por persona, el tope mensual por organización y el de todas las personas (solo USD), si las personas pueden usarlo, la retención, las consultas a la vez y los máximos del asistente de WhatsApp. Los valores de entrada están en `AssistantFeature`, `AssistantTurnPlaces` y `AssistantAgentLimits`.
- **El catálogo de modelos** (`AssistantModelPrice` con `ModelTechnical`) se edita en la base, sin reinicio: precios por millón, capacidades, esfuerzos, límites de tokens y tarifas de caché. Se ofrece para el chat un modelo Anthropic activo con texto, herramientas y pensamiento adaptativo que entre en los límites técnicos del turno (`AssistantTechnicalLimits`); el resto se guarda sin ofrecerse. Cada turno sella su modelo y sus precios: editarlos no recalcula lo consumido ([ADR 0051](/decisions/0051-precision-tecnica-de-costos-ia)).

## Cupos, topes y uso

- **El cupo diario** es por persona y organización, también con la clave de Plataforma: una persona en dos organizaciones tiene dos cupos. Corta a la medianoche de la zona de la organización o, fuera de una, de la zona del perfil (`AssistantQuotaDayResolver`). Al agotarse: 429 `Assistant.Limit.DailyReached` con `dailyLimit`, `dailyResetAtUtc` y `Retry-After`. El estado da `remainingMessages` solo cuando quedan 10 o menos.
- **El tope mensual** es de la organización y de la clave que paga, por su mes lógico (`AssistantBudgetMonth`): 429 `Assistant.Limit.MonthlyReached`. El tope de Personas es uno solo para el espacio personal de todas las cuentas, por mes UTC, contado bajo un lock global: 429 `Assistant.Limit.PersonalMonthlyReached`, sin montos.
- **Qué cuenta:** lo intentado cuenta aunque termine incierto; el cupo vuelve solo si el turno venció sin reservar un paso con el proveedor. Antes de leer el cuerpo de una subida se miran el cupo y el tope.
- **El progreso del mes** (`monthlyBudgetProgress`) sale del costo confirmado y del presupuesto de la misma clave en una sola lectura; la persona no ve los montos globales (`monthlyUsedCost` es `null` en el acceso personal).
- **Avisos del tope** (`AssistantBudgetAlerts`, por outbox): al 80 % y al 100 %, una vez por organización, clave y mes. Con la clave propia van a los Dueños con correo verificado; con la de Plataforma y el de Personas, al correo de soporte. Son seis correos con el armado común de avisos (`AssistantBudgetAlertNoticeBuilder`), con montos y fechas de `DisplayFormatter` y un botón a «Ver el uso» o «Revisar configuración».
- **Uso** (`IAssistantUsageService`) lee el registro técnico de operaciones completadas: una consulta por operación, con sus llamadas y su título, y conserva el costo después de borrar el contenido. Empresa agrupa por día o por persona; Plataforma, por organización y clave, más un renglón para Personas y otro para Operadores, sin nombres globales ni contenido. No exige `assistant.use`, aviso, clave ni modelo, y no escribe.
