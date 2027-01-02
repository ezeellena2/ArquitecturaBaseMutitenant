---
title: "Soporte y Jira"
sidebarTitle: "Jira y Soporte"
icon: "headset"
description: "Conexión, privacidad y actualización del estado de los pedidos."
---

La [bandeja de Plataforma](/manual/plataforma/soporte) permite consultar el pedido aunque todavía no tenga número en Jira. La conexión se configura por instalación. Los [topes de pedidos y capturas](/manual/plataforma/soporte-topes) se administran en la aplicación.

## Cuenta técnica compartida

Cada operación toma la conexión vigente de Plataforma. Para correos de `@serviceaccount.atlassian.com`, la aplicación consulta `/_edge/tenant_info` en el sitio de Jira Cloud sin enviar credenciales. Con el identificador de nube obtenido arma la dirección de la [API de cuentas de servicio](https://support.atlassian.com/user-management/docs/manage-api-tokens-for-service-accounts/) bajo `https://api.atlassian.com/ex/jira/{cloudId}/`. Si la consulta falla, la operación se detiene antes de enviar la clave. Los enlaces y la validación de los avisos entrantes conservan el sitio de la instalación. Las cuentas anteriores de otros dominios siguen usando la API del sitio.

Para cambiar la conexión, revisá primero el sitio y el correo. Para renovar la clave, probá la nueva con la misma cuenta y confirmala. Si la prueba falla, sigue vigente la anterior. Volvé a probar si otra persona cambió la versión o si venció la comprobación. La clave guardada nunca se muestra. Los pedidos que siguen pendientes conservan sus referencias y se procesan sin depender de la sesión del operador.

Escribí un motivo sin claves ni identificadores de prueba. Si pegás la clave nueva, la anterior reconocible o el comprobante, se rechaza el guardado. Si la aplicación perdió acceso a la clave anterior, podés recuperar la conexión probando una nueva de la misma cuenta. En ese caso la auditoría conserva el operador, el momento y la acción `Jira.Recovery`, sin guardar el texto libre.

## Antes de habilitar Soporte

1. Usá un proyecto `SOP` de acceso restringido y una cuenta de servicio que pueda buscar, leer y crear incidencias. Confirmá los identificadores de los tipos de problema y mejora. Mantené separados los datos de prueba de los reales.
2. Entrá en [Configuración de Plataforma](/manual/plataforma/configuracion) → Integraciones → Jira con permiso para administrar la configuración. Ingresá el sitio de Jira Cloud, el correo técnico y la clave. Probá la conexión y confirmá el cambio con un motivo y el segundo factor de Plataforma. Podés hacerlo aunque Soporte no esté instalado. La prueba comprueba la identidad técnica y, si hay un proyecto configurado, pregunta una sola vez los permisos propios de la cuenta para ver, crear, comentar y cambiar de estado. Para esa consulta la clave necesita el alcance `read:jira-work`, distinto de `read:jira-user`, que alcanza solo para la identidad. Para crear, comentar y cambiar el estado también necesita `write:jira-work`. La prueba informa los permisos de la cuenta y no los alcances de la clave: una clave sin escritura puede mostrar los cuatro permitidos y fallar al crear. Cuatro permisos concedidos no garantizan cada pedido, tipo ni transición. Comprobá además los tipos. El alta no envía el informante: [Jira lo completa](https://support.atlassian.com/jira-cloud-administration/docs/work-item-permissions/) con la cuenta técnica que crea el pedido. Por eso no hace falta darle el permiso de modificar informantes.
3. Aplicá la migración `HelpdeskRequests` después de `OrganizationBrands` y comprobá la ruta de cola `helpdesk` con la [guía de base y mensajería](/despliegue/base-de-datos). Esperá a que todas las copias reconozcan esa ruta antes de activar el módulo.
4. Comprobá quién ve la bandeja. La migración `PlatformOperatorHelpdeskPermissions` da `platform.helpdesk.read` y `platform.helpdesk.manage` a cada operador que ya tiene `platform.operators.manage`, con su registro en Auditoría. Un operador inicial nuevo los recibe al crearse. Los demás los reciben desde su ficha. El permiso incluye los pedidos privados: quitáselo a quien no deba verlos. Una actualización posterior no lo vuelve a dar.
5. Habilitá Soporte solo en las organizaciones que lo necesiten. Probá con datos ficticios. Para las pruebas automatizadas usá el cliente simulado y deshabilitá el consumidor que saldría al proveedor.

Un proyecto nuevo del plan gratis, administrado por el equipo, sirve con estas condiciones:

- **Campos del alta.** La aplicación envía título, descripción, tipo y etiquetas. Si otro campo es obligatorio, Jira rechaza el pedido y queda **Frenado** en la bandeja.
- **Clasificación.** Cada tipo se clasifica si su alta ofrece entre 1 y 50 prioridades, o entre 1 y 50 componentes. Con uno de los dos datos alcanza. Un proyecto nuevo no tiene componentes y puede no mostrar la prioridad. Los [topes de Soporte](/manual/plataforma/soporte-topes#clasificación-con-ia) avisan si ningún tipo se puede clasificar.
- **Columnas.** Puede haber varias en curso, o ninguna. Al reabrir se usa la primera transición a una columna en curso y, si no hay, a una por hacer.
- **Comentarios.** Pueden llevar formato. A la persona le llega solo el texto de los que empiezan con `#cliente`.

| Clave | Valor esperado |
| --- | --- |
| `Helpdesk:Jira:BaseUrl` | Solo para la transición desde una instalación anterior. La conexión de Plataforma tiene prioridad. Una instalación con etiqueta y tipos de SOP puede arrancar sin esta dirección. |
| `Helpdesk:Jira:ProjectKey` | `SOP`. |
| `Helpdesk:Jira:ProblemIssueTypeId` y `Helpdesk:Jira:ImprovementIssueTypeId` | Identificadores de los dos tipos del proyecto. |
| `Helpdesk:Jira:AccountEmail` y `Helpdesk:Jira:ApiToken` | Solo para instalaciones anteriores durante la transición. Después de guardar la conexión común, una clave ilegible bloquea el envío e impide volver a usar las credenciales anteriores. |
| `Helpdesk:CustomerLabel` | Etiqueta única de la instalación. Después de `cliente-` usá de 2 a 12 letras minúsculas sin acentos o dígitos. Empezá con una letra. |
| `Helpdesk:Jira:WebhookSecret` | Secreto de firma de los avisos entrantes, independiente del token. Sin él no se habilita la recepción. |
| `Helpdesk:SyncWorkerEnabled` | Controla el consumo de turnos de esta copia. Apagarlo mantiene el guardado de pedidos y la tarea diaria. |
| `Helpdesk:IncidentWritesEnabled` | Lleva a Jira las fallas automáticas, con referencias internas y un resumen fijo, sin el diagnóstico. Por defecto está apagado. Sin él las fallas se registran y se ven en la aplicación. Encendelo después de probar la conexión y los permisos, en todas las copias a la vez. Al encenderlo, la tarea diaria envía las fallas de los últimos siete días que no habían salido. Las anteriores salen solo si se repiten. |
| `Helpdesk:JoinWritesEnabled` | Permite guardar adhesiones. Por defecto está apagado, incluso con Soporte activo. |

## Cómo habilitar adhesiones entre versiones

1. Aplicá `HelpdeskJoinMessage` después de `HelpdeskSimilarSearch`. Dejá apagada la escritura de adhesiones. La búsqueda y la lectura siguen disponibles. Las copias nuevas ya reconocen los acuses de adhesión.
2. Retirá todas las copias anteriores que puedan procesar turnos, incluidas las que podrían volver ante una reversión. Verificá que la imagen de respaldo también reconozca `IsJoin` y la propiedad `helpdesk.join`.
3. Recién en el despliegue siguiente se puede habilitar `Helpdesk__JoinWritesEnabled`. Para frenar nuevas adhesiones, apagá la escritura y mantené lectores compatibles para procesar las pendientes. La migración impide perder la distinción si existen adhesiones.

## Qué sale del sistema

El alta envía título, descripción, tipo, nombre de la organización y un enlace al detalle autorizado de Plataforma. Agrega etiquetas de instalación, organización y pedido. Cuando corresponda incluye pantalla, ruta, versión y referencia técnica del error. Los archivos quedan en la aplicación. Quien abre el enlace necesita su propio acceso a la bandeja.

Al sumarse, el comentario contiene solo el aviso y la aclaración opcional. La propiedad técnica `helpdesk.join`, legible por API, identifica el mensaje para recuperar el acuse sin duplicarlo. La aplicación no agrega la identidad de quien se suma.

El texto que escriba la persona puede contener datos personales. La marca **Privado** restringe la lectura en la organización. El equipo con acceso a Jira puede leer la copia enviada. Borrar el pedido por vencimiento en la aplicación no elimina por sí solo la copia externa.

## Cómo se actualiza

El receptor `POST /webhooks/helpdesk/jira` espera una sola cabecera `X-Hub-Signature` con `sha256=` y la firma del cuerpo original. El receptor valida el origen y la identidad del pedido. Acepta los eventos de alta, cambio y eliminación. Salvo la eliminación confirmada, el estado se vuelve a consultar. Las categorías `new`, `indeterminate` y `done` corresponden a Recibido, En curso y Resuelto.

Si una entrega figura **Sin confirmar**, conservá sus etiquetas. El proceso busca el pedido existente antes de considerar otra alta. Si Jira niega o no encuentra el pedido al moverlo o comentarlo, el envío se detiene y figura **Frenado**. Ante una demora, revisá el consumidor, los permisos y la conexión. Evitá crear otro ticket manualmente. La tarea `helpdesk.daily` contrasta cambios y después aplica los plazos de conservación. Una organización en mantenimiento conserva sus pedidos para el próximo recorrido.
