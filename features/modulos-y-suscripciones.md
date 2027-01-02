---
title: "Módulos y suscripciones"
sidebarTitle: "Resumen"
icon: "compass"
description: "Qué módulo tiene prendido cada organización y por qué."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/plataforma/modulos) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Un módulo es una parte del sistema que se prende por organización, como Formularios, WhatsApp o el Asistente. En **Administración → Módulos** la organización puede [consultar y pedir](/manual/organizacion/modulos). Desde **Gestión → Módulos**, Plataforma decide qué se ofrece y resuelve los pedidos. También puede [cambiar la vigencia](/manual/plataforma/modulos) desde la ficha de la organización. La entrega 1 permite estas operaciones sin precio ni cobro.

La tabla separa la primera entrega de las cuatro previstas. Consultá [operación y pruebas](/features/modulos-operacion) para comprobar cada parte.

| Entrega | Qué suma |
| --- | --- |
| 1 · Ver y pedir | La organización ve sus módulos y hasta cuándo, pide uno y sigue su pedido. Plataforma decide qué se ofrece, y aprueba o rechaza. Sin precio ni cobro |
| 2 · Prueba, precios y topes | Probar gratis una vez, precio publicado, qué límite rige, y un correo antes de que un módulo se termine |
| 3 · WhatsApp apagado y de vuelta | El corte de emergencia frena todo. Al reactivar, una persona revisa lo que quedó esperando |
| 4 · Mercado Pago | Suscribirse, cambiar la tarjeta y darse de baja. Con plata real, recién cuando Plataforma pueda facturar |
| 5 · Exportar y borrar | Llevarse los datos de un módulo apagado. Hasta entonces no se borra nada |

## Qué pasa hoy cuando se prende un módulo

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Plataforma lo ofrece"] --> P["Una persona autorizada lo pide"]
  P --> R{"¿Se aprueba?"}
  R -->|Sí| B["Aparece en el menú de esa organización"]
  R -->|No| N["Se comunica el motivo del rechazo"]
  M["Plataforma lo prende desde la ficha"] --> B
  B --> C["Lo usa quien tiene un rol que lo permite"]
  C --> D["Plataforma lo apaga, o llega la fecha de fin"]
  D --> E["Deja de verse, y sus datos se conservan"]
```

**Por ejemplo:** Plataforma le prende Formularios a Grupo Delta como prueba, con fecha de fin. Al terminar ese día, el módulo sale del menú y sus rutas responden 404. Si después lo vuelve a prender, los formularios y los permisos de cada rol siguen ahí.

## Qué ve cada persona

Lucía administra Grupo Delta. Puede tener acceso Personal y trabajar también en otra organización. Cuando entra a Grupo Delta, el sistema usa exclusivamente esa organización y los permisos del acceso activo. Poder administrar módulos y poder usar Formularios son facultades independientes.

| Perfil | Facultades previstas |
| --- | --- |
| Persona en acceso Personal | Sus interacciones personales. Sin pedidos, suscripciones ni archivos privados de la organización. |
| Integrante de la organización | Uso funcional sujeto al permiso y a la disponibilidad. Sin gestión comercial por el solo hecho de usar el módulo. |
| Quien tiene «Ver módulos» (`modules.read`) | Qué módulos hay, cuáles están prendidos, hasta cuándo y en qué quedó cada pedido. No pide. |
| Quien tiene «Administrar módulos» (`modules.manage`) | Lo anterior, y además pide y cancela. Con las entregas siguientes, prueba, suscripción, tarjeta, baja y exportación, según el estado. |
| Operador de Plataforma | Las funciones individuales que tenga habilitadas para catálogo, precios, pedidos, suscripciones, organizaciones o configuración. |
| Asistente, en el Inicio o con el ícono | Consulta con los permisos de quien pregunta. La confirmación de pedidos mediante un botón depende de E3. |
| WhatsApp del empleado | Las preguntas del empleado con su teléfono vinculado dependen de E2. Un cliente no recibe nada de módulos. |
| Cliente MCP | Consulta estado, fecha de fin y pedidos, si la credencial tiene «Ver módulos». No pide ni contrata. |

La [matriz de canales](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/modulos-y-suscripciones/spec-parte-canales.md) dice qué se puede desde cada lugar, cómo se confirma y por qué no se puede desde los demás.

## Operaciones de la primera entrega

| Lugar | Acceso necesario | Qué se puede hacer |
| --- | --- | --- |
| Administración → Módulos | `modules.read` | Ver la disponibilidad, las vías de acceso, la fecha de fin y el último pedido de la organización activa. |
| Detalle de un módulo | `modules.manage` | Pedir, pedir para seguir o cancelar mientras esté pendiente. Volver a pedir tras cancelar reabre el mismo pedido. |
| Gestión → Módulos | `platform.modules.read` | Ver las ofertas y los pedidos, filtrarlos y distinguir organizaciones homónimas por su dirección. |
| Catálogo y Pedidos | `platform.modules.manage` y segundo factor reciente | Cambiar la oferta, aprobar con motivo interno o rechazar con una explicación para la organización. |
| Ficha de la organización | Permisos individuales para consultar o administrar organizaciones | Examinar las vías, prender, apagar o corregir una fecha. Una organización suspendida o cerrada solo admite apagar. |

Las pantallas usan las acciones que devuelve la API. Si alguien modifica la vigencia mientras otra persona tiene abierto el pedido, hay que volver a leerlo antes de decidir. Una aprobación para seguir mantiene como mínimo el último día de acceso en la zona de la organización. Retirar la oferta conserva los accesos vigentes y deja cancelar o rechazar los pedidos pendientes.

La campana de Plataforma muestra el pendiente a quienes pueden resolverlo. Reabrirlo conserva el identificador y evita otro aviso en vivo. Al resolver para una organización activa se encola un correo por administrador con un contacto verificado apto. Se usa el idioma de la cuenta y la fecha de la organización. El correo omite el motivo interno. El detalle permite consultar el resultado aunque nadie tenga una dirección válida.

## Recorrido de una organización

### Elegir y solicitar

El diseño aprobado presenta los módulos en filas comparables en escritorio y fichas en celular. En Administración → Módulos, Lucía encuentra qué tiene prendido, hasta cuándo y qué puede hacer. Desde la entrega 2, también el precio por mes en pesos y el que viene. En el menú de Formularios elige Pedir. Confirma el envío en la aplicación. Las propuestas del Asistente dependen de la [habilitación de cada canal](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/modulos-y-suscripciones/plan.md#back). El pedido no inicia una suscripción ni genera un cargo. Si cambian el permiso o la oferta antes de confirmar, el pedido no se envía. Se crea sin texto libre. Otro administrador que lo intenta ve que ya hay un pedido pendiente. La organización puede cancelarlo mientras siga pendiente.

Al aprobar, Plataforma puede fijar un vencimiento al final de un día en la zona de Grupo Delta. El acceso se habilita sin cargo. Al rechazar, se muestra únicamente el motivo comunicable. La nota de seguridad del operador permanece privada. La respuesta queda en Módulos y llega por correo a quien administra los módulos y tiene uno verificado.

Un módulo con fecha de fin se puede volver a pedir antes de que venza, para que no haya un corte. Aprobar nunca lo acorta. Si Plataforma puso mal una fecha, la corrige desde la ficha de la organización.

### Probar sin tarjeta

Una cortesía puede terminar el 15 de diciembre. Si Lucía nunca usó la prueba comercial, al día siguiente todavía puede probar el módulo. Antes de confirmar, el calendario indica el día de inicio y el vencimiento. La prueba se usa una vez por organización y módulo, aunque cambien administradores. La decisión y el vencimiento quedan registrados.

### Contratar y pagar

Antes de confirmar se revisan importe, topes, primer cobro y precio anunciado. La aceptación comienza desmarcada. Si cambia la cotización, se informa la diferencia y se solicita una nueva aceptación. El diseño aprobado de **Suscribirme** reúne el precio y los beneficios junto al calendario en escritorio. En celular el calendario queda debajo del plan. Genérico, Nexobyte, Tower Travel y Del Sud conservan la misma secuencia.

1. Revisá cuánto pagarías hoy y en el primer vencimiento. La fecha publicada de un aumento puede ser anterior a la primera cuota que te corresponda con ese precio.
2. Marcá la autorización de cobros mensuales para habilitar **Continuar con Mercado Pago**. La baja rige al final del período pagado, sin reembolso.
3. Elegí el medio de pago en el checkout externo. El alta no solicita la tarjeta dentro de la aplicación.
4. Al volver, revisá el estado en **Módulos**. Si sigue pendiente, esperá la confirmación antes de volver a intentarlo.

Este recorrido está aprobado como diseño. Siguen pendientes la implementación y la prueba de la modalidad alojada. Cambiar la tarjeta de una suscripción vigente es una operación separada.

Si quedan diez días de prueba, el primer cobro respeta esos diez días. Si se pierde la respuesta, la pantalla muestra «Estamos confirmando tu suscripción». Se recupera la misma operación aun después de recargar. Al vencer la prueba sin pago confirmado, el servicio conserva únicamente las demás habilitaciones vigentes.

### Entender un rechazo

El primer rechazo válido abre la gracia. Los reintentos no reinician el plazo. Un pago confirmado resuelve el pendiente de la cuota. La organización puede cambiar la tarjeta. Un contracargo abre una revisión en Plataforma, y permanecen las habilitaciones independientes.

Por ejemplo, la gracia termina el 26 de diciembre y existe una cortesía hasta el 31 de enero. El 27 de diciembre sigue siendo posible usar Formularios. La pantalla diferencia la suscripción afectada del acceso que sigue vigente.

### Dar de baja y retirar datos

La baja es definitiva y conserva el período pagado, sin reembolso. Si la contratación se cancela durante una prueba independiente, esta conserva su fecha. Cuando Plataforma retira una oferta se mantienen las operaciones necesarias para gestionar lo ya contratado.

Al vencer la última habilitación comercial comienza la guarda de datos. Durante ese tiempo el administrador puede pedir un archivo. Solo la persona solicitante con permiso vigente puede descargarlo. Otro administrador puede generar uno nuevo. El archivo anterior permanece hasta que el nuevo esté listo. Si no hay un destino autorizado para el aviso previo al borrado se bloquea el borrado y se escala la incidencia.

En el diseño aprobado de **Exportar datos**, el solicitante ve el progreso, el tamaño y el vencimiento del ZIP. La acción de descarga aparece cuando el archivo está preparado. Para otra persona autorizada, la acción disponible es generar su propio archivo. El borrado en curso informa los lotes ya procesados.

Reactivar antes de borrar conserva los datos. Una vez confirmado el primer lote, se informa «Borrado en curso». Al terminar se permite una nueva alta sin los datos anteriores. Los comprobantes conservan su tratamiento propio.

## Qué administra Plataforma

En el **Catálogo**, el operador ve qué se ofrece, cuántas organizaciones lo usan y cuántos pedidos esperan. Desde la entrega 2 compara además las modalidades y los precios. Retirar un módulo de la oferta cierra las altas y conserva la gestión de contratos y datos anteriores. Desde la **Ficha** puede revisar el motivo del último cambio, el historial de precios y el detalle de cada vigencia.

Al registrar un **Nuevo precio** se muestran los topes del plan, el motivo y las organizaciones que recibirán el aviso. El precio publicado queda en el historial. Si el aviso llega el 16 de diciembre y se requieren 30 días, la cuota del 5 de enero mantiene el importe anterior. La del 5 de febrero puede aplicar el aumento si el proveedor lo confirma a tiempo.

En **Pedidos**, se puede volver del detalle sin perder los filtros. Aprobar requiere motivo interno y permite fijar un vencimiento. Rechazar comunica exclusivamente el motivo destinado a la organización. Si otra persona ya resolvió el pedido, se actualiza la bandeja sin repetir la decisión.

En **Suscripciones**, el operador filtra por estado y módulo. Al abrir un contrato puede comparar los cobros del mismo período por importe e identificador. Al cerrar la ficha recupera los filtros. El aviso de cobro repetido requiere revisión manual en Mercado Pago.

En **Organización → Módulos**, la vista **Orígenes** permite identificar qué habilitación sostiene el acceso. En **Topes** se comparan el máximo de Plataforma, el plan y la excepción particular con el valor que rige. Por ejemplo, al vencer una excepción de 800 respuestas diarias vuelve a regir el plan de 500, aunque el máximo sea 2.000. Una organización suspendida o cerrada conserva la consulta autorizada y bloquea los cambios.

| Panel | Controles previstos |
| --- | --- |
| Catálogo y ficha | Ofrecer, permitir pedidos, pruebas o pago. Consultar precios y suscripciones vivas. Retirar nuevas altas sin ocultar obligaciones. |
| Nuevo precio | Monto y moneda, vigencia, límites y motivo. Precio inmutable, cobertura de aviso por contrato y aumento diferido cuando corresponda. |
| Pedidos | Filtros, cantidades, aprobación con vencimiento o rechazo. Un pedido resuelto por otro operador requiere actualizar la vista. |
| Suscripciones | Estado, período, próximo cobro, duplicados reales, revisión de pagos y estado de facturación. La devolución se realiza en el proveedor. |
| Organización → Módulos | Orígenes de uso y vencimientos. Máximo, plan, excepción, vencimiento y límite que rige. |
| Configuración | Plazos, cuenta del proveedor, claves enmascaradas, ambiente y recepción de eventos. El modo Real depende de facturación de Plataforma. |

### Configuración de cobros

En el diseño aprobado, **Plazos** y **Mercado Pago** se consultan por separado. En cada plazo podés abrir la ayuda para ver qué cambia y qué valores acepta. La ayuda se despliega junto al dato y deja visible el siguiente campo. Antes de guardar se revisan el motivo y los requisitos. Si otra persona guardó primero, compará la versión actual con tu borrador antes de decidir qué conservar.

En **Mercado Pago** distinguí el ambiente, la cuenta y la recepción de eventos. Solo se muestran los últimos caracteres de las credenciales configuradas. Reemplazarlas y retirar la conexión son acciones diferentes. El retiro se bloquea si hay cobros pendientes. Mientras Plataforma no pueda facturar a las organizaciones, Real sigue bloqueado aunque la conexión de prueba funcione.

### Plazos configurables

| Plazo | Inicial | Intervalo admitido |
| --- | ---: | ---: |
| Prueba comercial | 14 días | 1–90 |
| Gracia | 10 días | 1–30 |
| Conservación | 90 días | 30–365 |
| Aviso de borrado | 7 días | 1–30 |
| Aviso de aumento | 30 días | 1–90 |

Cada cambio requiere autorización, versión y motivo. Se conserva lo prometido a cada organización. Si la cuota del 5 de enero ya está preparada o no recibió el aviso con tiempo, conserva el precio anterior. Se vuelve a programar el aumento respetando todo el preaviso.

### Qué avisos recibe la organización

Los ejemplos aprobados cubren ocho hechos. El 26/12 se sumaron dos, sobre un módulo que está por terminar o que terminó. Para cada persona se evalúan por separado el permiso, el destino y el canal. Volver a comprobarlos justo antes de entregar es de Notificaciones: hasta entonces se miran al encolar. Un correo ya aceptado se conserva aunque falte confirmar WhatsApp.

| Hecho | Qué debe quedar claro | Canal previsto |
| --- | --- | --- |
| Resolución del pedido | Aprobar no autoriza un cobro. Al rechazar se comunica solo el motivo público | Correo y WhatsApp autorizado |
| Un módulo está por terminar | Último día y cómo pedir para seguir. Sale una semana antes | Solo correo |
| Un módulo terminó | Qué día, si llegó su fecha o si lo apagó Plataforma, y cómo pedirlo de nuevo | Solo correo |
| Fin de prueba | Fecha y continuidad por otro acceso, por ejemplo una cortesía | Correo y WhatsApp autorizado |
| Cobro rechazado | Cuota afectada y cómo regularizarla | Correo y WhatsApp autorizado |
| Suspensión | Alcance y qué gestión sigue disponible | Correo y WhatsApp autorizado |
| Riesgo de borrado | Plazo y acción antes de perder los datos, si corresponde | Correo y WhatsApp autorizado |
| Precio nuevo | Importe y primera cuota afectada. La vigencia publicada puede diferir de la fecha efectiva | Correo y WhatsApp autorizado |
| Baja | Fin del período y conservación de datos son fechas distintas | Solo correo |
| Archivo disponible | Solo para quien lo solicitó y sigue autorizado. El enlace abre Módulos y allí se verifica la descarga | Solo correo |

Los 18 ejemplos incluyen variantes de pedido y vigencia. Las seis plantillas de WhatsApp requieren configuración y autorización. La vista de ejemplos permite revisar el contenido sin enviar mensajes. Ver [operación y pruebas](/features/modulos-operacion).

## Asistente, límites y consultas externas

Una organización tiene un plan de 500 respuestas diarias, una excepción de 800 y un máximo de 2.000. Al terminar la excepción, la consulta «¿Cuántas respuestas podemos registrar por día?» devuelve 500. Si Plataforma reduce el máximo a 350, pasan a regir 350. Se conservan los registros anteriores.

La lectura segura excluye referencias financieras, medios de pago, motivos internos y archivos. Una proyección agregada tampoco puede revelarlos mediante filtros. Una credencial revocada pierde descubrimiento y ejecución. Un documento externo o una respuesta de otro MCP no concede derechos comerciales.

## Diseño aprobado

**Diseño de las listas.** Rige la [decisión 327](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/formularios/hoja-de-ruta.md#decisiones-del-traspaso-22) y se programa con la etapa MS. Conservar en la lista importe, período, vigencia y cualquier rechazo relevante. La ficha amplía el alcance. La vuelta del proveedor no acredita el pago.

## Carpetas

- El comportamiento vigente de acceso está en [Módulos habilitados](/rules/modulos-habilitados), `Domain/Features`, `Application/Services/Features`, `Application/Services/Platform` y `Infrastructure/Features`.
- La oferta y los pedidos van en las mismas carpetas `Features`, junto al derecho de uso. El cobro suma el área `Billing` del núcleo. [Decisiones D1–D7](/decisions/0069-modulos-y-suscripciones).
- [Guía visual y recorrido](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/modulos-y-suscripciones/diseno.md) y [contrato de integración](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/modulos-y-suscripciones/spec-parte-invariantes.md).

## Lo verifica

`ModuleOfferTests`, `OrganizationModuleTests`, `ModuleRequestNoticeTests` y `ModuleContractExamplesTests` prueban los cambios de oferta, las carreras entre dos réplicas, los destinatarios y los contratos compartidos. `TenantFeatureMultipleSourcesTests`, `FeatureGateTests` y `ModuleLimitResolverTests` cubren la vigencia y los límites. Cada tarea del [plan](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/modulos-y-suscripciones/plan.md) trae la suya, y las [catorce preguntas](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/modulos-y-suscripciones/spec-parte-canales.md#las-preguntas-con-que-se-cierra) se repiten por el Asistente, WhatsApp y MCP. La aprobación de producto no acredita cobros reales, recorridos de la aplicación ni entrega efectiva de avisos.
