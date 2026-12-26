# Módulos y suscripciones · casos de la entrega 1

**Estado:** pendiente · parte de la [spec](spec.md). Son las pruebas con que se acepta «Ver y pedir». Quién responde por cada una está en el [plan](plan.md#quién-responde-por-cada-caso).

## Aceptación de contrato

### VP-01 · Dos personas piden lo mismo

**Prueba.** Lucía y Ana piden Formularios a la vez, cada una contra una copia distinta. Repetir con doble clic y con la respuesta perdida. Después, pedir y cancelar mil veces.

**Resultado exigido.** Queda un pedido. A la otra persona se le dice que ya hay uno. Repetir la misma clave devuelve el mismo pedido. Las mil vueltas dejan una fila y un solo aviso en la campana.

### VP-02 · Una decisión contra otra

**Prueba.** Lucía cancela mientras Martín aprueba. Repetir con aprobar contra rechazar desde dos operadores. Y con el pedido abierto, que otra persona apague el módulo o le cambie la fecha en la ficha antes de aprobar. Aprobar, perder la respuesta y repetir.

**Resultado exigido.** Gana una sola y la otra recibe 409. Si ganó cancelar, el módulo no se prende y no sale correo. Lo que se apagó en la ficha sigue apagado y no despierta nada. Repetir la aprobación no prende dos veces ni manda otro correo.

### VP-03 · Dos vías a la vez

**Prueba.** Formularios prendido a mano hasta el 15 y aprobado hasta el 31. Pasar el 15 y después el 31.

**Resultado exigido.** Dice «hasta el 31» desde el principio. El 16 sigue andando. El 1 responde 404 y la página dice que terminó el 31.

### VP-04 · Apagar y cambiar la fecha desde la ficha

**Prueba.** Un módulo aprobado hasta el 31/03 y sin fila de Plataforma. Apagarlo. Repetir cambiando la fecha al 31/01. Repetir las dos con otra aprobación guardada en el medio, con el cliente anterior y con Redis cortado en la copia que guarda.

**Resultado exigido.** Apagado, queda apagado, y la página dice que lo apagó Plataforma y qué día. Con la fecha nueva sigue sin corte y termina el 31/01. Con la ficha vieja da 409 y no cambia nada. La otra copia lo ve apagado en el pedido siguiente.

### VP-05 · Se deja de ofrecer con un pedido esperando

**Prueba.** Retirar la oferta con un pedido pendiente de una organización que nunca lo tuvo, y otra con el módulo prendido hasta fin de mes.

**Resultado exigido.** Aprobar da 409. El pedido se sigue viendo, con la razón, y se puede cancelar o rechazar. La otra lo usa hasta su fecha y no puede pedir para seguir.

### VP-06 · Permisos y aislamiento

**Prueba.** Con «Ver módulos» solo, sin ninguno, administrando una sola empresa, desde Personal, desde otra organización y con el permiso quitado después de abrir el cuadro. Un operador con solo «Administrar módulos» y otro con solo «Administrar organizaciones», contra cada ruta. En la otra organización, un rechazo con una marca en el motivo.

**Resultado exigido.** Solo ver: la lista, sin acciones, y 403 al pedir. Sin ninguno, o administrando una sola empresa, 403. Un pedido ajeno da 404, igual que uno inventado, y la marca no aparece en ningún lado. Una clave que esta organización no puede ver da 404 también al pedirla. El permiso quitado a mitad de camino no guarda. Cada operador hace lo suyo y nada más.

### VP-07 · Organización suspendida o cerrada

**Prueba.** Aprobar, prender, cambiar la fecha y apagar con la organización suspendida. Reactivarla y aprobar. Después cerrarla con otro pedido esperando y con uno que se manda en ese mismo momento.

**Resultado exigido.** Suspendida, `can` no trae las tres primeras y llamarlas da 409, el pedido sigue pendiente y apagar funciona. Reactivada, se aprueba. Al cerrarla no queda ningún pedido pendiente.

### VP-08 · El último día

**Prueba.** Aprobar hasta el 31/12 una organización de Buenos Aires y otra de Madrid. Mirar un minuto antes y un minuto después de cada medianoche. Aprobar con la fecha de ayer.

**Resultado exigido.** Cada una se apaga al terminar su propio día. Ayer da 400 en la fecha.

### VP-09 · Lo que estaba esperando

**Prueba.** Apagar Formularios con acciones pendientes y volver a prenderlo al aprobar un pedido, con dos copias. Repetir aprobando cuando ya estaba prendido, y con el consumidor caído una hora.

**Resultado exigido.** Lo pendiente sale una vez. La segunda no despierta nada. El guardado de Plataforma no escribe en tablas del módulo.

### VP-10 · Un módulo nuevo sin tocar el núcleo

**Prueba.** Declarar uno de prueba con sus tres textos, y otro sin ellos. Después, sacar el primero con un pedido esperando.

**Resultado exigido.** El primero aparece en el Catálogo, se ofrece, se pide, se aprueba y se consulta por todos los canales. El segundo hace fallar la prueba de arquitectura. Sacado el primero, su pedido no se ve ni se cuenta, y nada falla.

### VP-11 · Lo mismo en todos los canales

**Prueba.** Las preguntas de [canales](spec-parte-canales.md#las-preguntas-con-que-se-cierra) por el Asistente, WhatsApp y MCP. Repetirlas sin el permiso y con el permiso quitado entre preguntar y contestar.

**Resultado exigido.** Los mismos datos en los tres. Sin permiso, ninguno da fechas, vías, pedidos ni motivos. Qué está prendido lo sabe cualquier miembro, por su menú.

### VP-12 · El correo de la respuesta

**Prueba.** Dos personas con el permiso en distinto idioma, una que entra solo con teléfono, una con el correo principal administrado por otra organización y otro propio verificado, y una que ya no está. Repetir con el WhatsApp de Plataforma prendido, con 500 administradores y con un rechazo.

**Resultado exigido.** Sale uno por persona que puede recibirlo, en su idioma y con la fecha de la organización. Nada llega al buzón de otra organización. La decisión se guarda aunque nadie tenga correo. Nunca lleva el motivo interno.

### VP-13 · Pedirlo de nuevo antes de que venza

**Prueba.** Con Formularios hasta el 31/12, pedirlo el 20/12. Aprobar hasta el 31/03. Repetir con el 21/12 y sin fecha, y rechazar. Probar también con un módulo sin fecha de fin.

**Resultado exigido.** Aprobado, sigue sin corte hasta el 31/03, y el correo dice que sigue. El 21/12 da 400 y dice hasta cuándo lo tiene. Rechazado, termina el 31/12 como estaba y el rechazo queda a la vista. Sin fecha de fin, no se puede pedir.

### VP-14 · Quién pidió y para quién

**Prueba.** Dos organizaciones que se llaman igual, una con un pedido. Pedirle al Asistente de Plataforma que lo apruebe por el nombre. Dar de baja la cuenta de quien pidió y la de quien decidió, con esa conversación guardada.

**Resultado exigido.** La bandeja y el cuadro muestran la dirección de cada una, y el Asistente pregunta cuál. Donde estaba el nombre dice «Cuenta borrada», también en la conversación.
