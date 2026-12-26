# N3 · Correo y resumen

**Estado:** pendiente · [spec](spec.md) · [plan del área](../../plan.md)

**Spec:** [Correo y resumen](spec.md)

**Al terminar A:** «mandame un solo correo por día, a las 8» y «¿por qué no me llegó?». **Al terminar B:** se ve qué salió y qué no. Cada una con su PR y su migración.

## Contrato

### K0 · Mirar antes de tocar

Contrastar con `main`: N1 y N2 en uso, el estado de los trabajos 2 y 10, y el cupo de correo de la instalación.

### K1 · Lo que comparten back y front

A y B publican su contrato por separado, cada uno al empezar.

| Caso | Tareas |
|---|---|
| [AV-03A · Un efecto, un correo](spec.md#aceptación-de-contrato) | B3, B5 |
| [AV-03B · Exportar no abre de más](spec.md#aceptación-de-contrato) | B6, F3 |
| [AV-03C · Tres causas, un aviso](spec.md#aceptación-de-contrato) | B3, B5, F3 |
| [AV-03D · El resumen, a su hora](spec.md#aceptación-de-contrato) | B2–B3, F1 |
| [AV-03E · Abrir desde el correo](spec.md#aceptación-de-contrato) | B4, F2 |

## Back

| Tarea | Espera | Archivos | Copia de | Prueba |
|---|---|---|---|---|
| B1 · A · Preferencias | N1, K1 | `NoticePreferences` con su servicio y rutas; el filtro en la campana | `NoticeReminderService.cs` | `NoticePreferenceTests`: Personal no cambia Empresa; los pendientes siguen |
| B2 · A · Cuándo | B1, N2 | `Modules/Automations/Services/DigestService.cs`, sus tablas y la migración | `NoticeReminder.cs` | `DigestScheduleTests`: AV-03D con reloj controlado |
| B3 · A · Armar y mandar | B2 | `DigestJob.cs`, `DigestBuilder.cs` y la plantilla es y en, por la cola de salida | `OutboxDispatchService.cs` y `FormDocumentRetentionJob` | `DigestDeliveryTests`: dos copias, permiso perdido, vacío y corte tras aceptar |
| B4 · A · Enlace y diagnóstico | B3 | la ruta `links/{ref}` y `my_delivery_diagnosis` | `AccessSwitchPolicy.cs` | `NoticeLinkTests`: AV-03E |
| B5 · B · Entregas | B3 | `AutomationDeliveries`, sus lecturas, revisión y reintento | `WhatsAppBroadcast` (resultados) | `NoticeDeliveryTests`: dos operadores a la vez, y el recibo que llega tarde |
| B6 · B · Exportar | B5 | exportación por `IStoredFileService` | la de respuestas de formularios | `DeliveryExportTests` |
| B7 · B · Remitentes | B5 | servicio y rutas de Plataforma, con sus permisos | `PlatformSettingsService.cs` | `OperationalSenderTests`: el dominio sin verificar no manda; los códigos siguen saliendo con la cola llena |
| B8 · Los canales | B4, B5 | lecturas, acciones y reporte | `FormReadSource.cs` | preguntas 11 y 12 |

## Front

| Tarea | Espera | Archivos | Copia de | Prueba |
|---|---|---|---|---|
| F1 · A · Preferencias y correo | K1 | `NoticePreferencesPage.tsx` y `modules/automations/pages/DigestPage.tsx` | la configuración de Organización | cruza medianoche; sin correo verificado |
| F2 · A · Abrir y diagnóstico | F1 | `NoticeReturnPage.tsx` y `NoticeDiagnosisPage.tsx` | el cambio de acceso | nunca muestra el asunto antes |
| F3 · B · Entregas y revisión | K1 | `DeliveriesPage.tsx` y `DeliveryReviewPage.tsx` | `AuditPage.tsx` | dudoso no ofrece reintentar |
| F4 · B · Remitentes | F3 | `areas/platform/notifications/OperationalSendersPage.tsx` | Configuración de Plataforma | sin credenciales a la vista |

## Verificación

E2E y recorrido a 1440 y 390 con correo local: el resumen a su hora, el enlace desde otra organización y un envío dudoso. Correo real, solo con autorización.

## Relación con otras etapas

- **Usa:** [N1](../n01-bandeja/plan.md); el correo, también [N2](../n02-escalamientos/plan.md) B, por el módulo.
- **Deja:** entregas, remitente y enlace seguro a [N4](../n04-politicas/plan.md), [N6](../n06-clientes/plan.md) y [N11](../n11-canales/plan.md).

## Cambios al contrato

Vacía.
