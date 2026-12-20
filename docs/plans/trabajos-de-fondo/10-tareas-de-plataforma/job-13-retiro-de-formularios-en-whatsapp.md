# E10 · Job 13 · Retiro de formularios en WhatsApp

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

Retirar el barrido de `whatsapp.flow-deprecation` según [J13.1–J13.5](../10-mensajeria/plan.md#job-13--retiro-de-formularios-en-whatsapp). El detalle de transporte, espera, recuperación y corte está allí. Mantenerlo protegido hasta probar la recuperación por RabbitMQ. Antes del corte verificar que ni el retiro en Meta ni la limpieza de sesiones (`whatsapp.flow-session-cleanup`) perjudiquen respuestas recibidas a tiempo. La limpieza conserva su calendario independiente y su protección se corrige antes, en el [job 14](job-14-limpieza-de-sesiones-de-formularios-de-whatsapp.md).

## Defectos actuales

Están en el código y siguen pendientes. Se corrigen con el barrido activo, cada uno con su prueba, antes del corte. Responsable: quien implemente J13.1 y J13.4 en Formularios y WhatsApp.

| Defecto | Hoy | Corrección prevista |
|---|---|---|
| Activación solo en la aplicación o sin número | `FormPublicationService.CreateCoreAsync` activa la versión en la misma transacción sin `ScheduleRetirementCheckAsync`. Solo el barrido retira la versión anterior. | Señal en J13.1. |
| Cierre por fallo en reserva o recuperación | `ClaimCoreAsync` (permiso perdido, definición o versión faltante) y `RecoverCoreAsync` fallan la publicación sin señal. | Señal en toda transición terminal (J13.1). |
| Descarte de una publicación incierta | `DiscardCoreAsync` cierra la publicación sin `ResolvePublicationAsync`. Un vínculo `Uncertain` con `MetaFlowId` queda fuera de `WhatsAppFlowBinding.MayBePublishedInMeta` y no se retira nunca, ni con el barrido. La prueba de `WhatsAppFlowDeprecationTests` titulada «Descartar esta publicación» llama a `ResolveAsync`. | Resolver en el canal como no publicado y probar `DiscardAsync` real (J13.1). |
| Respuesta ambigua de Meta | `WhatsAppFlowClient.CheckDeprecationAsync` agrupa objeto ilegible e identidad discordante en `Other`. | Distinguir ausencia comprobada de falta de acceso. Aplicar J13.4 y probar cada resultado en J13.5. |
| Consumidor | `CheckWhatsAppFlowDeprecation` no declara `OnInterruption = Retry` y su consumidor descarta el `Result`. Los cortes por 20 retiros, un minuto o 200 vínculos no dejan continuación. | J13.4. |
| Costo en reposo | `WhatsAppFlowDeprecationService` vuelve a diferir 15 minutos cada versión vigente en cada revisión. `WhatsAppMinuteJobsDiscoveryTests` siembra los vigentes a +30 minutos y oculta ese costo. | Revisión solo por señal (J13.1). |
| Documentación del código | El comentario de `WhatsAppFlowDeprecationJob` dice «Cada minuto»; el cron es cada 15. | Corregirlo con el cambio. |

**Habilita el retiro:** J13.5 con el barrido deshabilitado, incluida la última transición sin tráfico posterior.
