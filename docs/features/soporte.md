# Soporte y seguimiento de pedidos

En una organización, la persona puede [pedir ayuda y seguir un pedido](../manual/organizacion/soporte.mdx). En Plataforma, el operador puede [consultar la bandeja](../manual/plataforma/soporte.mdx). El pedido se guarda primero en la aplicación. Si Jira tarda o falla, la persona conserva su comprobante.

## Quién puede ver un pedido

| Acceso | Qué permite |
| --- | --- |
| Organización con `helpdesk.request` | Crear y consultar los pedidos propios de la membresía actual. Un enlace compartido permite abrir un pedido de otra persona de la misma organización mientras siga abierto. |
| Organización con `helpdesk.readall` | Consultar todos los pedidos de la organización, incluidos los privados. |
| Plataforma con `platform.helpdesk.read` | Leer la bandeja de todas las organizaciones. Abrir el detalle y cada captura registra por separado quién accedió, la organización, el pedido y su privacidad. |
| Plataforma con permiso de configuración | Ajustar [topes y conservación](../manual/plataforma/soporte-topes.mdx). Guardar requiere segundo factor reciente, motivo y versión vigente. |

El servidor vuelve a comprobar el acceso. El título y el texto de un pedido privado no se incluyen en el registro de acceso. Una persona que sale de la organización y vuelve a entrar tiene un nuevo período de membresía. Sus pedidos anteriores ya no figuran en **Míos**.

## Buscar y continuar

La búsqueda se hace en el servidor, sobre todos los pedidos que permite el acceso. Con 1.000 coincidencias el total es exacto. A partir de 1.001 dice **más de 1.000**. **Ver más** sigue después de la última fila del orden elegido, incluso cuando varios pedidos tienen la misma fecha. Al cambiar los filtros se empieza de nuevo.

## Canales

El [plan de Soporte](../plans/soporte/plan.md) separa la entrega de pantallas de la de canales. La [matriz por operación](../plans/soporte/spec-parte-matriz-y-auditoria.md#matriz-por-operación) identifica los permisos, pruebas y exclusiones del Asistente, reportes y MCP. La credencial de integración con permiso explícito puede enviar un pedido compartido mediante `helpdesk.create@1`. El comprobante permite repetir la misma solicitud sin abrir otro pedido. Una credencial técnica no hereda el permiso por membresía. La entrega de pantallas no habilita las consultas por chat ni el envío por WhatsApp.

## Cómo se guarda y se entrega

1. La API comprueba permisos, disponibilidad, formato de las capturas y cupo. Guarda el pedido y el turno de envío en la misma transacción. La clave de idempotencia evita duplicar el alta si se pierde la respuesta.
2. El turno `helpdesk.sync-requests` actualiza la fila de Plataforma por revisión. El detalle se consulta en la organización de origen. Las capturas se referencian desde el registro común de archivos.
3. El envío usa la [conexión con Jira](../despliegue/jira.md). Si se pierde el acuse, busca la coincidencia antes de volver a crear. La campana puede avisar al operador de entregas demoradas sin mostrar el título.
4. Una señal firmada inicia la relectura. Un borrado confirmado se registra directamente. Los avisos en vivo hacen que el navegador consulte con los permisos actuales.
5. El trabajo diario contrasta cambios y retira pedidos vencidos. Durante el mantenimiento de una organización espera al siguiente recorrido. Apagar el módulo mantiene la conservación de los datos.

## Rutas y pruebas

| Ruta | Uso |
| --- | --- |
| `/api/organization/helpdesk` | Límites, pedidos propios, todos los autorizados, alta, detalle y capturas. |
| `/api/platform/helpdesk/requests` | Bandeja, detalle y capturas. |
| `/api/platform/helpdesk/settings` | Lectura y actualización de topes. |
| `/webhooks/helpdesk/jira` | Recepción técnica de señales firmadas. |

## Carpetas

| Carpeta | Responsabilidad |
| --- | --- |
| `Domain/Helpdesk/` | Pedido, período de membresía, visibilidad, topes y transiciones. |
| `Application/Modules/Helpdesk/` | Autorización, alta, detalle, sincronización y conservación. |
| `Infrastructure/Modules/Helpdesk/` | Consultas, guardado, transporte, tarea diaria y cliente de Jira. |
| `Api/Modules/Helpdesk/` | Rutas de la organización, de Plataforma y recepción de señales. |
| `src/modules/helpdesk/` del front | Listas, formulario, paneles, accesos y traducciones. |

## Lo verifica

Probá dos organizaciones, el retiro de permisos con el detalle abierto, una baja y reingreso, la última plaza simultánea y la pérdida de confirmación. Los casos de referencia están en `HelpdeskRequestPersistenceTests`, `HelpdeskInboxTests`, `HelpdeskDeliveryTests` y `HelpdeskRetentionTests`. Para sacar el módulo completo seguí la [guía de retiro](../guides/quitar-soporte.md).
