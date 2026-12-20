# Administración global de Plataforma · Diseño V2D

_Fecha de origen · 2026-12-16_

**Estado:** insumo · se retira cuando el diseño aprobado esté en el Estudio, las decisiones particulares se hayan trasladado a las fichas y las pruebas pendientes estén asignadas a la implementación.

[Modernización progresiva](../plan-maestro.md#v2d-aprobada) · Aprobación visual del 16/12/2026. Las [24 parejas y 104 situaciones](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/731aee673675c7438268b9b7bdc316250c2e2776/docs/design/estudio/V2D-Plataforma/README.md) están en el Estudio. Los recorridos `v2d-escritorio` y `v2d-telefono` presentan primero los 24 pasos principales y luego sus alternativas independientes. La implementación sigue pendiente.

La administración global de Plataforma cubre cuatro rutas del front, agrupadas en tres familias. Las seis fuentes de partida son `Config-Plat`, `Recuperaciones`, `Legales` y sus pares móviles. Complementan la comparación `Config-Plat-Base2`, su par móvil y las decisiones posteriores de presentación de Legales. No cambia su clasificación en V6. La revisión de V2D comprende 24 vistas principales y 104 situaciones independientes en Genérico, Nexobyte, Tower Travel y Del Sud, escritorio y celular.

| Pasos | Fuente y autorización | Decisión y control de aceptación visual |
| --- | --- | --- |
| 01–02 | `PlatformSettingsPage` · `platform.settings.read` y `platform.settings.manage` para escribir | Mantener un formulario y un guardado. Navegar las secciones con pestañas en escritorio y un selector con flechas en celular. No perder el borrador entre secciones. Distinguir registro de personas de alta de organizaciones y contactos públicos. |
| 03–04 | `EmailPreview` y Configuración | Nombre de aplicación, nombre del remitente y URL opcional del logo. Dirección de envío de solo lectura. La vista del correo conserva su composición, sin copiar la marca privada del panel. |
| 05–06 | `PlatformAssistantRetentionPart` y `OutboxValiditySection` | Separar datos de ingreso en meses y demás retenciones en días. El historial del Asistente depende de la capacidad de configuración. El plazo de comentarios MCP pertenece al núcleo. Las cinco vigencias se guardan juntas si el servidor las admite. Diferenciar bot en minutos, resto en horas, ventana de Meta, salida programada, formularios, códigos e invitaciones. |
| 07–08 | `PlatformWhatsAppSettingsPart` · módulo presente y permiso de gestión | Países habilitados para códigos de ingreso, aviso de costo por país, plazos de chat y máximo para responder formularios. Diferenciar lista vacía, fallo de lectura y ausencia del módulo. Los países reales provienen del catálogo. |
| 09–10 | `RateLimitsSection` | Trece perfiles cerrados. Cuatro de servicio, cuatro de ingreso e invitaciones, tres del Asistente, uno de Meta y uno por credencial MCP. Conservar unidad, cantidad y ventana al cambiar de sección. Los ejemplos de valores no establecen política. |
| 11–12 | Guardado de Configuración · motivo, versión y prueba reciente | Si hay cambios generales se confirma el núcleo primero. Cada parte pendiente guarda su versión y se detiene al primer fallo. No atribuir un éxito global a un guardado parcial. Un cambio exclusivo de módulo no abre el diálogo de motivo del núcleo. Mantener separada la confirmación de identidad. |
| 13–14 | `RecoveriesPage` · `platform.recoveries.manage` | Búsqueda por cuenta, correo o teléfono, filtros por estado y retorno a la consulta. Diferenciar cantidad total, pendientes y resultados del filtro. |
| 15–16 | `ReviewRecoveryDialog` | Contrastar cuenta encontrada, método anterior y nuevo verificado. Explicar el efecto antes de decidir. Sin cuenta se puede rechazar únicamente. No aprobar cuenta de operador ni destino ocupado o ya asociado. |
| 17–20 | Revisión de Plataforma | Ambas decisiones requieren motivo, versión e idempotencia. Si la prueba está vencida debe indicar propósito. Aprobar conserva métodos anteriores y no abre una sesión. Rechazar conserva todos los métodos. No enviar el motivo interno en los avisos. Un resuelto queda de consulta. |
| 21–22 | `LegalDocumentsPage` y `PublishLegalVersionPage` · `platform.legal.manage` | Mostrar vigencia actual y próxima por tipo, versión y fecha. Editar solo una nueva versión, contenido por cultura habilitada y fecha civil desde hoy en la zona del operador. Sin textos legales reales en el ejemplo. |
| 23–24 | `LegalPublicationOwner` | Confirmar tipo, número y fecha. Sin motivo de publicación. Si corresponde renovar la prueba, vincularla a la acción elegida. La versión publicada no se modifica y desde la vigencia exige aceptación incluso a operadores. Mantener el número devuelto por el servicio ante publicaciones concurrentes. |

Revisar [Configuración](../../../features/plataforma-configuracion.md), [Recuperaciones](../../../features/plataforma-recuperaciones.md), [Legales](../../../features/plataforma-legales-y-auditoria.md) y [Segundo factor](../../../features/plataforma-segundo-factor.md). Las secciones de diseño no crean rutas, permisos ni grupos de guardado. Los flujos públicos de recuperación y aceptación siguen en V5. Quedan para la aplicación las comprobaciones de guardado, reintentos, aislamiento, segundo factor, distribución de cuotas, vencimientos, entrega de avisos, accesibilidad y traducciones. La decisión visual de V2D corresponde al usuario.

## Criterios para decidir

1. Modificá el tope de organizaciones en 01, cambiá de sección y volvé. El control debe conservar el dato. En celular se usa el nombre de la sección, su posición, flechas y selector. En consulta no se habilitan escrituras por navegar.
2. Compará el paso 11 con Solo cambió WhatsApp y Guardado parcial. Identificá qué se confirmó, qué queda pendiente y qué hay que revisar. La acción administrativa no publica cambios en la política de privacidad.
3. En 13 filtrá pendientes, abrí el pedido sin cuenta y volvé. El estado y la consulta se conservan. Contrastá con cuenta de operador, destino ya asociado y conflicto. El estado resuelto no ofrece una segunda decisión.
4. En 21 distinguí la versión actual y la programada de cada tipo. Compará las dos fechas de 23 y verificá que el aviso de aceptación indique el momento y las personas afectadas. No se confirma en nombre de otro operador.
5. Ante permisos revocados, ningún detalle anterior debe quedar expuesto. En 12, 17, 18 y 24 verificá el propósito del segundo factor. La muestra no admite códigos reales. Usar el catálogo y la zona del servicio al implementar.
