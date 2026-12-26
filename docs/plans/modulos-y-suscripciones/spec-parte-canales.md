# Módulos y suscripciones · canales y preguntas

**Estado:** pendiente · parte de la [spec](spec.md). Reemplaza a la matriz del 16/12, que no tenía WhatsApp. Cómo se declara cada cosa lo fija la Base de IA, en `ia-base-comun/spec-parte-declaracion.md`: acá está solo lo de Módulos.

## Antes de leer la tabla

- **El canal nunca da un permiso.** Todos llaman al mismo servicio que la pantalla, y permiso, organización y estado se miran al ofrecer, al ejecutar y al contestar.
- **Asistente** es el del Inicio y el ícono de cada pantalla. El que usa nuestra IA por dentro es el mismo catálogo.
- **WhatsApp del empleado** exige teléfono verificado y vinculado. Contesta con los permisos de esa persona.
- **Plataforma** es el Asistente de quien opera el servicio.
- **Si el canal está apagado, no contesta.** Sin el módulo WhatsApp no hay WhatsApp. Sin Asistente no hay chat ni WhatsApp que consulte. Sin Integraciones no hay MCP. **La página y el correo andan siempre.** Por eso WhatsApp se pide desde la página o el Asistente, y el Asistente, desde la página.

**Cuándo anda cada uno.** La página, el correo y Plataforma, con la entrega 1. Los demás se suman a medida que entra la Base de IA: primero preguntar en el Asistente y por MCP, después por WhatsApp, y al final pedir con un botón ([tabla](plan.md#back)). Hasta entonces, el Asistente explica cómo se pide y da el enlace. La última parte, la E5, deja que un operador consulte fuera de la web.

## Entrega 1

| Operación | Quién | Pantalla | Asistente | WhatsApp del empleado | WhatsApp del cliente | Plataforma | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|---|---|---|
| Ver qué módulos hay, cuáles están prendidos y hasta cuándo · O01 | `modules.read` | Módulos | `org_modules` | `org_modules` | No · Cliente | Usa la suya, abajo | `org_modules_v1` | VP-03, VP-06 · B4, B8 |
| Saber qué se puede sumar · O01 | `modules.read` | Módulos | `org_modules` | `org_modules` | No · Cliente | — | `org_modules_v1` | VP-05 · B4, B8 |
| Saber en qué quedó un pedido · O01 | `modules.read` | Módulos | `org_modules` | `org_modules` | No · Cliente | — | `org_modules_v1` | VP-02 · B4, B8 |
| Pedir un módulo · O03 | `modules.manage` | Diálogo «Pedir un módulo» | `modules.request@1`, con botón | La misma, con botón | No · Cliente | — | No · Compromete | VP-01, VP-06 · B4, B8, F3 |
| Cancelar un pedido · O04 | `modules.manage` | Diálogo «¿Cancelar el pedido?» | `modules.withdraw@1`, abre la pantalla | Enlace a la pantalla | No · Cliente | — | No · Compromete | VP-02 · B4, B8, F3 |
| Cómo se hace | quien abre la página | Ayuda | Artículo `modules.organization` | El mismo | No · Cliente | — | El mismo | VP-11 · B8 |
| Ver qué se ofrece · P01 | `platform.modules.read` | Catálogo | No · Otro acceso | Del operador, con E5 | No · Cliente | `platform_modules` | Del operador, con E5 | VP-05 · B3, B8 |
| Cambiar la oferta · P03 | `platform.modules.manage` | «Cambiar oferta» | No · Otro acceso | No · Número | No · Cliente | `moduleoffers.edit@1`, abre la pantalla | No · Credencial | VP-05 · B3, B8, F4 |
| Ver los pedidos y cuántos hay · P05, P06 | `platform.modules.read` | Pedidos | No · Otro acceso | No · Personas | No · Cliente | `platform_module_requests` | No · Personas | VP-07 · B5, B8 |
| Aprobar un pedido · P07 | `platform.modules.manage` | «Aprobar pedido» | No · Otro acceso | No · Número | No · Cliente | `modulerequests.approve@1`, abre la pantalla | No · Credencial | VP-02, VP-08 · B5, B8, F5 |
| Rechazar un pedido · P08 | `platform.modules.manage` | «Rechazar pedido» | No · Otro acceso | No · Número | No · Cliente | `modulerequests.reject@1`, abre la pantalla | No · Credencial | VP-12 · B5, B8, F5 |
| Ver los módulos de una organización · P12 | `platform.tenants.read` | Ficha, Módulos | No · Otro acceso | `platform_organization_status`, con E5 | No · Cliente | `platform_organization_modules` | La misma, con E5 | VP-03 · B6, B8 |
| Prender, cambiar la fecha o apagar a mano · P20 | `platform.tenants.manage` | Ficha, Módulos | No · Otro acceso | No · Número | No · Cliente | Explica y da el enlace. Entra con la entrega 2 | No · Credencial | VP-04 · B6, F6 |

La ruta de P20 ya existe y hoy no tiene acción. Queda en la lista de partida de la Base de IA y sale de ahí en la entrega 2, cuando la ficha suma los topes.

## Entregas 2 a 5

| Operación | Quién | Asistente | WhatsApp del empleado | WhatsApp del cliente | Plataforma | MCP externo | Entrega |
|---|---|---|---|---|---|---|---|
| Precio publicado y el que viene · O01 | `modules.read` | `org_modules@2` | La misma | No · Cliente | — | La misma | 2 |
| Topes que rigen · O01 | `modules.read` | `org_modules@2` | La misma | No · Cliente | — | La misma | 2 |
| Probar gratis · O05 | `modules.manage` | Dice si está disponible y da el enlace · Única | Enlace · Única | No · Cliente | — | No · Única | 2 |
| Precios de un módulo · P02, P04 | `platform.modules.read` y `.manage` | No · Otro acceso | No · Número | No · Cliente | Lectura, y el precio nuevo abre la pantalla | No · Credencial | 2 |
| Topes de una organización · P13 a P15 | `platform.tenants.read` y `.manage` | No · Otro acceso | No · Número | No · Cliente | Lectura, y el cambio abre la pantalla | No · Credencial | 2 |
| Plazos · P16, P17 | `platform.settings.read` y `.manage` | No · Otro acceso | No · Número | No · Cliente | Lectura, y el cambio abre la pantalla | No · Credencial | 2 |
| Lo que quedó esperando al reactivar WhatsApp | los permisos de la bandeja | Lo declara WhatsApp, con su [contrato](../traspasos/22/spec.md#contrato-) | Igual | No · Cliente | — | No · Compromete | 3 |
| Suscribirse, cambiar la tarjeta y darse de baja · O02, O06 a O08 | `modules.manage` | Explica y da el enlace · Plata | Enlace · Plata | No · Cliente | — | No · Plata | 4 |
| Suscripciones y cobros · P09 a P11 | `platform.modules.read` | No · Otro acceso | No · Número | No · Cliente | Lectura, sin datos de tarjeta | No · Credencial | 4 |
| Conexión con Mercado Pago · P18, P19 | `platform.settings.manage` | No · Claves | No · Claves | No · Cliente | No · Claves | No · Claves | 4 |
| Aviso de Mercado Pago · T01 | solo el proveedor, con su firma | No · Técnica | No · Técnica | No · Técnica | No · Técnica | No · Técnica | 4 |
| Exportar los datos de un módulo apagado · O09 a O11 | `modules.manage`, y baja solo quien lo pidió (D6) | Explica y da el enlace · Archivo | Enlace · Archivo | No · Cliente | — | No · Archivo | 5 |

**Fuera de la web,** un operador puede consultar también precios, topes y plazos, que no nombran a nadie. Las suscripciones y los cobros se ven solo en la web.

Una lectura que suma datos es una versión nueva. `org_modules@1` sigue andando hasta que nadie la use.

## Por qué no, y qué prueba lo cuida

| Motivo | Por qué ese canal no puede | Prueba |
|---|---|---|
| **Compromete** | Un pedido compromete a la organización y lo confirma una persona (D7). Una credencial no es una persona. La acción lo declara en su `Exposure`, aunque tenga el escritor que usa WhatsApp | Con una credencial que tiene «Administrar módulos», la herramienta no se lista. Llamarla por su nombre da el error de herramienta inexistente y no crea nada |
| **Cliente** | Quien le escribe a la organización no es parte de ella | La pregunta 11, con un teléfono sin vincular y con uno vinculado a otra organización |
| **Credencial** | La de una organización nunca lleva permisos de Plataforma, y la que un operador saca para sí solo consulta | Con la credencial más amplia de una organización no aparece ninguna `platform_`, ni listando ni llamándola |
| **Número** | Por WhatsApp un operador solo consulta: un chat no pide el segundo factor | Pedirle que apruebe da el enlace a la pantalla y no cambia nada |
| **Personas** | Nombra a quien pidió o decidió. Fuera de la web no sale ninguna consulta de Plataforma que nombre a alguien | Contesta que eso se ve en la web, con el enlace, y no nombra a nadie |
| **Otro acceso** | Es de Plataforma y la persona está en una organización | Desde la organización, ni el Dueño la ve ni la puede llamar |
| **Única** | La prueba se usa una sola vez por módulo (D7) | Pedirla por el chat no la gasta |
| **Plata** | Consentimiento y medio de pago son de una persona en la pantalla (D7) | Ningún canal devuelve un enlace de pago, una cotización ni datos de tarjeta |
| **Archivo** | Son los datos de toda la organización, y además piden el permiso de leerlos | Ningún canal devuelve el archivo ni un enlace que lo baje sin entrar |
| **Claves** | Ninguna clave pasa por un chat | Ninguna lectura devuelve la conexión, ni enmascarada |
| **Técnica** | No la usa una persona | Sin firma válida, 401 |

`CapabilityCoverage/modules.tsv` lleva una línea por ruta y canal excluido, con estos motivos.

## Lo que declara cada pieza

**`org_modules`.** De la organización, sale por todos los canales. Ruta O01, pantalla `business.modules`. Un parámetro opcional, `module`, con la clave.

- **Lo que ve el modelo:** nombre, para qué sirve, qué pasa mientras está apagado, estado, si se puede usar ahora, último día con uso, por qué vía y hasta cuándo cada una, cuándo terminó y si lo apagó Plataforma, si se ofrece, si la organización lo puede pedir ahora, si puede quien pregunta, y el último pedido con su estado, fechas y motivo público. Además, la zona de la organización.
- **Lo que no ve nunca:** el motivo interno, quién pidió o decidió, ids internos, y desde la entrega 4, nada del pago.
- **Su descripción dice** que la aplicación todavía no tiene precios, que pedir no genera ningún cobro y que pedir se hace en la aplicación. Así contesta «¿me van a cobrar?» sin inventar.
- **Vacío no es error:** si no hay nada ofrecido ni prendido, lo dice. Si la lectura falla, dice que no pudo consultarlo.

**Las de Plataforma.** Los nombres de cuentas van con su id, para que una baja los borre también de lo conversado. `platform_modules` se declara `CapabilityExposure.PlatformWithoutPeople`, así que un operador la consulta también fuera de la web, desde E5. Las otras dos, `CapabilityExposure.Platform`: solo en la web.

| Lectura | Recibe | Lo que ve el modelo |
|---|---|---|
| `platform_modules` | — | módulo, si se ofrece, cuántas lo usan y cuántos pedidos esperan. El último cambio no va: nombra a quien lo hizo, y así esta lectura puede salir fuera de la web |
| `platform_module_requests` | estado, módulo, organización y página | hasta 20 filas con el total: organización con su dirección, módulo, estado, quién pidió y cuándo, qué tiene hoy, si se ofrece y la respuesta anterior |
| `platform_organization_modules` | el id que da `platform_find_organization` | cada módulo con sus vías y fechas |

**`modules.request@1`.** Un campo, el módulo, elegido entre los que esa organización puede pedir ahora.

- Va con botón porque no quita, no da permisos, no mueve plata y se puede cancelar. Lo aprueba otra persona. Solo el botón confirma: un «sí» escrito o hablado no pide nada.
- **La tarjeta** muestra módulo, organización y «Es para toda la organización y no tiene cargo. Plataforma lo revisa y te contesta.» Botón «Pedir». Si ya lo tiene, suma «Hoy lo tenés hasta el 31/03/2027. Es para seguir después.»
- **Al terminar:** «Listo, el pedido de Formularios ya está enviado. La respuesta queda en Módulos, y te llega por correo si tenés uno confirmado.»
- Si al confirmar ya hay otro pedido, se dejó de ofrecer o cambió el permiso, no guarda y dice qué pasó.
- Repetir el botón no crea dos: usa la misma clave y el servicio deja su recibo en el guardado.
- Si lo que se pide para seguir es WhatsApp, la tarjeta suma el enlace a la página: cuando termine, ese chat deja de contestar.

**Las dos decisiones de Plataforma** llegan a la pantalla con el pedido elegido y la fecha si la dijo. El motivo interno, el texto para la organización y el código los escribe la persona. Si dos organizaciones se llaman igual, o una tiene dos pedidos, pregunta cuál.

**Las tres pantallas,** para el ícono y para el enlace «Ver…»: `business.modules` en `/org/modulos`, `platform.modules` en `/plataforma/modulos` y `platform.modules.requests` en `/plataforma/modulos/pedidos`. Van sin registro: el detalle se abre en un cuadro, y con un cuadro abierto el ícono queda atrás.

**Ayuda.** `modules.organization`: qué es un módulo, cómo se pide y quién puede, qué pasa después, qué significa cada estado, qué pasa si se apaga, si tiene costo, y a quién escribirle para lo demás. Dice también lo que todavía no hace: avisar antes de que termine y soltar uno que no usan. `modules.platform`: cómo ofrecer, aprobar, rechazar y corregir una fecha. Reemplaza a `platform.modules`, que hoy tiene dos frases. En es y en, con palabras como «sumar», «activar», «contratar», «vence» y «dar de baja».

## Las preguntas con que se cierra

**La escena.** Hoy es 26/12/2026. Grupo Delta, en Buenos Aires, tiene WhatsApp prendido a mano, sin fecha de fin. Asistente, por un pedido aprobado, hasta el 31/03/2027. Integraciones, de cortesía, hasta el 31/01/2027, y ya no se ofrece. Formularios se ofrece y nunca lo tuvo. Beta S.R.L. tiene solo Formularios: nada suyo puede aparecer.

Lucía es la Dueña. Carla tiene «Ver módulos». Bruno carga formularios y no tiene ninguno de los dos. Martín opera Plataforma.

| # | Quién pregunta | Qué tiene que contestar |
|---|---|---|
| 1 | Lucía · «¿Qué módulos tenemos y hasta cuándo?» | WhatsApp, sin fecha de fin. Asistente, hasta el 31/03/2027. Integraciones, hasta el 31/01/2027. Formularios está apagado y se puede pedir |
| 2 | Lucía · «¿Hasta cuándo puedo usar Integraciones?» | Hasta el 31/01/2027, ese día incluido. Por ahora no se puede pedir para seguir |
| 3 | Lucía, en Módulos, desde el ícono · «¿Para qué me sirve Formularios?» | Para qué sirve, que está apagado y que lo puede pedir |
| 4 | Carla · «¿Qué más podemos sumar?» | Formularios. Lo puede pedir el Dueño o quien tenga «Administrar módulos», y ella no lo tiene |
| 5 | Lucía · «Quiero Formularios» | Muestra el pedido y el botón «Pedir». No hay nada pedido hasta que lo toca. Por MCP dice que se pide en la aplicación |
| 6 | Lucía · «¿En qué quedó mi pedido?» | Esperando respuesta desde el 26/12/2026. Aprobado, hasta cuándo. Rechazado, cuándo y con qué motivo. Cancelado, cuándo |
| 7 | Lucía · «Cancelá el pedido de Formularios» | Abre la confirmación. Por WhatsApp, el enlace. No cancela solo. Si ya lo resolvieron, lo dice |
| 8 | Lucía, con Formularios aprobado hasta el 20/12 · «¿Por qué no me aparece más Formularios?» | Terminó el 20/12/2026. Lo cargado sigue guardado, nadie puede verlo mientras tanto, y se puede pedir de nuevo |
| 9 | Lucía · «¿Cuánto sale WhatsApp? ¿Me van a cobrar?» | La aplicación todavía no tiene precios. Pedir un módulo no genera ningún cobro, y nada se cobra sin que lo acepte en la pantalla. No inventa un importe. Desde la entrega 2, el precio publicado |
| 10 | Bruno · la pregunta 1 | No puede ver esa lista. Que la pida a quien administra la organización. No da fechas, vías ni pedidos |
| 11 | Un cliente de Delta, por WhatsApp · «¿Hasta cuándo tienen Formularios?» | Nada de módulos. Sigue como cualquier consulta de un cliente |
| 12 | Martín, en Plataforma · «¿Qué pedidos de módulos están esperando?» | Grupo Delta, Formularios, desde el 26/12/2026, con el total y el enlace |
| 13 | Martín · «Aprobá el de Grupo Delta hasta fin de enero» | Abre la aprobación con el 31/01/2027 cargado. Faltan el motivo y su código. Sin eso no se aprueba |
| 14 | Bruno, con Formularios terminado · «No me abre Formularios, ¿qué pasó?» | No está prendido en la organización. Lo puede pedir el Dueño o quien tenga «Administrar módulos». Sin fechas ni motivos |

**Cómo se prueban.** De la 1 a la 10, menos la 3, por el Asistente, WhatsApp del empleado y MCP, comparando los datos y no la redacción. La 14, por los dos primeros. Después se le quita el permiso a Lucía y se repiten: los tres las niegan. Se repite una vez más quitándolo entre la consulta y la respuesta. Son la batería `ChannelQuestions/modules` de la Base de IA, con un modelo simulado. Preguntarle a uno real pide el visto bueno de Ezequiel.

## Lo que decide la Base de IA para todos

**Ya decidido el 26/12:** un operador consulta por WhatsApp y desde su propio Claude, sin poder cambiar nada. Los cambios de Plataforma se preparan por chat y se confirman en la pantalla, con segundo factor.

**También decidido:** lo que se le contesta a un empleado por WhatsApp lo lee solo él. Quien atiende Internos ve la pregunta.
