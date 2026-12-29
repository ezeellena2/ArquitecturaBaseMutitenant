# Soporte · Casos de la primera entrega

**Estado:** pendiente · parte de la [spec](spec.md). Los de S2 a S7 están en [contratos y pruebas](spec-parte-contratos-y-pruebas.md). El [plan](plan.md#quién-responde-por-cada-caso) dice qué tarea cumple cada uno.

Lucía pide, Bruno es un compañero y Valeria suma `helpdesk.readall`. Martín es operador. Todo con el Jira simulado y dos copias de la Api.

## Aceptación de contrato

### SP-01 · Un envío, un pedido

**Prueba.** Tocar «Enviar» dos veces, perder la respuesta y repetir con la misma clave desde otra copia de la Api.

**Resultado exigido.** Un pedido, una fila en la bandeja, un ticket y una sola copia de cada captura.

### SP-02 · Privado

**Prueba.** Lucía crea uno privado y uno compartido. Bruno abre los dos enlaces y una captura de cada uno, con la app abierta mientras se crean y cambian de estado. Alguien con `audit.read` y sin lectura total busca el privado en Auditoría, en su reporte y por MCP. Repetir con `helpdesk.readall` y al quitárselo con la lista abierta.

**Resultado exigido.** El privado y su captura dan 404 a Bruno, igual que uno inventado, y a su navegador no le llega nada de él. La auditoría no lo nombra. Con lectura total los ve. Al quitarla, dejan de verse también por enlace. Los totales nunca lo delatan.

### SP-03 · Dos organizaciones

**Prueba.** Lucía trabaja en Delta y en Bosque. Abrir en una lo de la otra por lista, búsqueda, enlace, captura y miniatura, y cambiar de organización con la lista abierta. Con Bosque abierto, crear y mover un pedido suyo de Delta. En Delta tiene roles en dos empresas: mirar desde las dos.

**Resultado exigido.** 404 y cero filas ajenas. La pantalla no deja nada de la anterior, tampoco una captura ya vista, y a la de Bosque no le llega ningún aviso de Delta. Desde las dos empresas ve lo mismo.

### SP-04 · Vuelve a entrar

**Prueba.** Quitar a Lucía e invitarla de nuevo con el mismo rol, sin cerrar la app. Mirar «Míos» y sus totales, buscar por el título viejo, abrir su privado y sus capturas, mover ese pedido en Jira, repetir el envío anterior con su clave, abrir la conversación con el Asistente donde lo contó y tocar la tarjeta y el botón de WhatsApp de antes. Aparte, suspenderla y reactivarla.

**Resultado exigido.** «Míos» y la búsqueda, vacíos y en cero, con su explicación; 404 en el privado, en sus capturas y en la repetición; ningún aviso en vivo de lo viejo; la conversación vieja no está y ningún botón envía. Tras la suspensión conserva todo.

### SP-05 · Jira caído

**Prueba.** Apagar el simulado, crear tres pedidos y prenderlo a los diez minutos. Repetir con un corte de dos días y con respuestas 401 y 429.

**Resultado exigido.** La persona ve «Recibido» y Plataforma, los tres con «Falta pasarlo a Jira». Al volver sale un ticket por pedido, sin tocar nada y sin haber gastado intentos.

### SP-06 · Jira contestó y no nos enteramos

**Prueba.** Cortar después de crear el ticket y antes de guardar su número. Repetir con dos copias.

**Resultado exigido.** Se encuentra el ticket y no se crea otro. Dos tickets con la misma etiqueta frenan ese pedido y avisan a Plataforma, sin mandar más datos. Se destraba en S2.

### SP-07 · Cambia de estado

**Prueba.** Mover el ticket a En curso y a Resuelto. Mandar la señal repetida, desordenada, con mala firma, sin secreto cargado y de otra instalación. Cerrar otro **sin** mandar la señal y esperar la lectura diaria.

**Resultado exigido.** La lista y el panel se actualizan solos, sin volver atrás. Mala firma, 401. La ajena no guarda ni consulta nada. El que perdió la señal figura Resuelto al día siguiente y se borra a su plazo.

### SP-08 · Plataforma

**Prueba.** Un operador con `platform.helpdesk.read` abre un pedido privado y dos capturas. Otro sin el permiso lo intenta por pantalla, por la ruta y por la campana.

**Resultado exigido.** El primero los ve y quedan tres eventos de seguridad, uno por apertura, que dicen cuál y que era privado, sin su título. El segundo recibe 403 y ningún aviso. Ninguno puede cambiar nada.

### SP-09 · Capturas

**Prueba.** Subir un ejecutable renombrado, una de 6 MB, seis juntas, la misma dos veces y una foto girada y con ubicación. Repetir sin almacenamiento. Mandar treinta envíos a la vez con imágenes enormes de un solo color y poco peso.

**Resultado exigido.** Cada rechazo en su campo, sin perder lo escrito. La foto se guarda derecha y sin la ubicación. Al ticket no van las capturas ni quién pidió. Sin almacenamiento se puede enviar el texto. En la tanda, los que no entran reciben 429, la memoria no crece y otra organización sigue enviando.

### SP-10 · Tope por hora

**Prueba.** Con nueve pedidos hechos, mandar dos a la vez, uno desde la pantalla y otro desde el Asistente, en dos copias.

**Resultado exigido.** Entra uno. El otro dice cuándo puede volver a intentar y conserva el borrador. Superado el tope, las capturas ni se abren.

### SP-11 · Módulo apagado

**Prueba.** Con dos organizaciones activas, listar Soporte en el Asistente y Claude e iniciar una consulta en cada una. Retener las respuestas. Apagar Soporte en la primera con un pedido pendiente para Jira. Liberar las respuestas, repetir el listado e invocar por nombre. Reactivar al día siguiente y reiniciar la Api con pendientes. En una copia de prueba, repetir el listado y la llamada directa tras retirar Soporte de la instalación.

**Resultado exigido.** En la organización apagada, las rutas de Soporte dan 404 y el módulo desaparece del menú, del Asistente y de MCP. Nada sale mientras dura, y lo vencido se borra igual. Al volver, y al reiniciar, sale una vez y sin que nadie toque nada. La otra organización conserva el acceso. Ni la llamada directa ni la consulta demorada entregan datos de la organización apagada. Al quitar el módulo de la instalación, ambas pierden las operaciones de Soporte y conservan las de los demás módulos.

### SP-12 · Reportar una falla

**Prueba.** Provocar un error del servidor con un formulario a medio cargar. Reportarlo y cancelar. Volver a reportarlo y enviar. Repetir en el teléfono y con un diálogo abierto.

**Resultado exigido.** El pedido lleva la pantalla y el código, sin el diagnóstico. Al cancelar y al enviar sigue lo cargado. En un error de validación y con un diálogo abierto, el botón no está.

### SP-13 · El mismo dato por todos los canales

**Prueba.** Hacer las [preguntas](spec-parte-matriz-y-auditoria.md#las-preguntas) por la pantalla, el Asistente, WhatsApp y MCP. Repetirlas sin el permiso y quitándolo a mitad de camino. Comparar la misma operación con permisos equivalentes en web, Asistente y Claude, también con un cliente sin vista. Para el alta compartida, reintentar el pedido de SP-10 por el mismo canal con la misma clave.

**Resultado exigido.** Los mismos pedidos y los mismos números en los canales habilitados. Mismos errores de negocio, un solo efecto por alta y auditoría con el actor real, sin atribuir la integración a una persona. Una credencial de organización no accede a «Míos» por MCP, tampoco llamándolo por su nombre. Sin permiso, ningún dato ni cantidad. En la conversación guardada no quedan el detalle ni el título de un privado ajeno.

### SP-14 · Pedir desde el chat

**Prueba.** Contar un problema, seguir la ayuda, decir que sigue igual y tocar «Enviar a soporte» dos veces. Repetir hablándolo, escribiendo «sí», sin nombrar el formulario, con uno igual ya abierto, pidiéndolo privado y con una propuesta vieja.

**Resultado exigido.** Un pedido con las palabras de la persona y sin datos inventados: si falta saber dónde, pregunta. Hablado o escrito, la misma tarjeta. Un «sí» no envía. Si ya tiene uno abierto por lo mismo, se lo dice antes. El privado abre la pantalla. La vieja no envía nada.

### SP-15 · Baja y conservación

**Prueba.** Dar de baja la cuenta de Lucía con un pedido ya en Jira y otro por salir. Vencer uno cerrado, dos que se reabrieron ese día sin que llegara la señal, uno de ellos con la lectura de Jira caída, uno abierto que no tuvo cambios y uno dudoso. Repetir con la organización suspendida, con una cerrada y con el módulo apagado.

**Resultado exigido.** Quedan los pedidos sin su nombre, y el que no había salido no sale. Se borran enteros el cerrado, el que no tuvo cambios y el dudoso, con sus capturas, sus miniaturas y su fila de la bandeja. Los que se reabrieron, no. Jira no se toca.

**Dónde quedan D1 a D5.** D1, en SP-02. D2 y D4, en [S6 y S2](spec-parte-contratos-y-pruebas.md). D3, en S7. D5, en SP-04 y sus [reglas](spec-parte-contratos-y-pruebas.md#d5-historial-al-volver-a-la-organización).
