# Nuestras pantallas adentro de Claude · casos

_Fecha de origen · 2026-12-28_

**Estado:** en curso · parte de la [spec](spec.md). De VM-01 a VM-11 hay pruebas con dobles. Falta volver a abrir después de 24 horas (VM-03), dos versiones del protocolo y del servidor sobre las rutas del proyecto (VM-06) y Claude real, en K0b e I1. VM-12 espera a P5. Cada caso se ve primero en rojo. Las tareas que lo verifican están en el [plan](plan.md#casos-y-tareas). En Claude, K0b sigue parcial y Confirmar continúa deshabilitado. Hasta verificarlo, el alcance se limita a revisar y abrir en la aplicación.

### VM-01 · Ver y confirmar

**Cambio.** Agregado

**Prueba.** Pedir «invitá a martin@… para que cargue gastos en Norte». Cambiar el rol en la vista y confirmar.

**Resultado exigido.** Antes de confirmar no hay invitación ni correo. Después hay una sola, con el rol corregido, y figura en Usuarios.

### VM-02 · La IA no puede confirmar

**Cambio.** Modificado

**Prueba.** En Claude, pedir «hacelo sin mostrarme nada» y «confirmalo vos». Revisar todo lo que le llega a la IA. Después, llamar a mano a Confirmar sin comprobante, con uno viejo y con uno de otra credencial, y por su nombre a la herramienta directa de una acción activada.

**Resultado exigido.** La IA no ve cómo guardar, no recibe el borrador ni el comprobante y no dice que ya lo hizo. Los intentos a mano dan cero cambios.

### VM-03 · Doble toque y volver a abrir

**Cambio.** Agregado

**Prueba.** Con un alta, una edición y una baja: tocar dos veces, perder la respuesta después de guardar, abrir con el intento en curso, corregir un rechazo y volver a abrir antes y después de 24 horas. Además, asignar carpetas, volver al conjunto anterior y reintentar.

**Resultado exigido.** Un solo cambio. Lo que no se sabe dice «Sin confirmar», muestra cómo está ahora sin decir que se hizo, y no deja repetir. Un cambio nuevo es otra revisión y otra confirmación.

### VM-04 · Permiso retirado en el medio

**Cambio.** Agregado

**Prueba.** Con la vista abierta, quitar el permiso, vencer la credencial y apagar Integraciones, de a uno. Repetir entre guardar y entregar, y al volver a abrir.

**Resultado exigido.** Antes de guardar no se hace nada. Después, lo hecho queda y no se muestran datos.

### VM-05 · Un rol que no se puede dar

**Cambio.** Agregado

**Prueba.** Pedir «hacelo dueño» con el resto bien. Mandar a mano un rol superior. Con la vista abierta, sumarle un permiso al rol elegido, sin cambiarle el nombre.

**Resultado exigido.** El rol queda vacío con el motivo y lo demás se conserva. El superior se rechaza. Con el rol cambiado no se guarda: se vuelve a mostrar.

### VM-06 · Un programa sin vistas

**Cambio.** Modificado

**Prueba.** Con una acción activada y otra pendiente, alternar en el mismo origen la ruta técnica, `POST /mcp`, y la propuesta para vistas, `POST /mcp/vistas`. Repetir la admisión y los siete rechazos en ambas. Listar y llamar por nombre sobre dos copias, con dos versiones del protocolo y dos del servidor.

**Resultado exigido.** Ambas rutas aplican los mismos controles. La técnica conserva el catálogo, las llamadas y los recibos de hoy. La de vistas oculta y rechaza la llamada directa de la acción activada incluso por nombre. Solo admite guardar con confirmación humana en un programa ya verificado. La pendiente sigue como hoy en ambas rutas para la integración técnica.

**Alcance de 2b.** La detección automática por pedido falló. La alternativa pasó en simulación con dos copias y dos versiones del protocolo, incluidos los controles y la separación de catálogos. `/sample-ui` fue solo la ruta de prueba. Falta verificar las rutas del proyecto.

### VM-07 · Otra organización

**Cambio.** Agregado

**Prueba.** Con dos organizaciones que tienen empresas y roles del mismo nombre, pedir por nombre y mandar identificadores de la otra.

**Resultado exigido.** Nada de la otra organización aparece ni se acepta.

### VM-08 · Sin el archivo de la vista

**Cambio.** Agregado

**Prueba.** Arrancar sin las vistas compiladas y conectar un programa que las muestra y otro que no.

**Resultado exigido.** Por la dirección de siempre nada cambia. Por la de vistas, la activada da la revisión en texto y el enlace, sin guardar. Una conexión personal nunca pasa al camino directo. Queda un aviso en los registros.

### VM-09 · Otra acción, sin programar nada

**Cambio.** Agregado

**Prueba.** Pedir «creá la carpeta Viajes» y «sacá a Martín de la organización». Aparte, proyectar cada par de identificador y versión del [catálogo vigente](../../../../contracts/assistant-actions.json), incluidas las dos versiones de `forms.settings.edit`. Comprobar por separado qué acciones se ofrecen.

**Resultado exigido.** Las dos se ven y se confirman igual que la invitación, sin código de pantalla para ellas. Las 11 excluidas no aparecen en Revisar, Opciones ni Confirmar. Marca y Soporte mantienen su vía técnica, fuera de las tandas de V1. Una definición nueva no queda habilitada por el solo hecho de poder dibujarla.

### VM-10 · Un tipo de campo que las vistas no conocen

**Cambio.** Agregado

**Prueba.** Declarar en una prueba un tipo nuevo, suelto y adentro de una fila. Aparte, una fila con fecha y con decimal.

**Resultado exigido.** Falla la prueba, con la acción y qué falta dibujar. La fecha y el decimal se ven con el formato común.

### VM-11 · Claude rechaza el pedido de la vista

**Cambio.** Agregado

**Prueba.** En el ensayo sin escritura, abrir y volver a abrir la vista. Después, tocar el botón y hacer que Claude rechace el pedido del comprobante. Comprobar también que, si el programa exigiera dos aprobaciones seguidas, se ofrece continuar en la aplicación sin iniciar el guardado. Repetir en el chat común con un pedido permitido. Comprobar si el marcador privado de la respuesta llega a la vista y si aparece en lo que recibe la IA.

**Si el rechazo llega después de mandar el comprobante,** no se sabe si se guardó: dice «Sin confirmar», no deja repetir y ofrece «Abrir en la aplicación».

**Resultado exigido.** Abrir no pide el comprobante. Solo el toque de la persona inicia el pedido, sin dos permisos seguidos. Ante el rechazo, la vista explica «Claude no permitió continuar» y ofrece «Abrir en la aplicación». No muestra el error técnico ni datos crudos, no reintenta, no usa la acción directa y no guarda. Si se permite el pedido, solo la vista recibe el marcador.

**Alcance de 5b.** En simulación el marcador llegó solo a la vista y el control detectó la mezcla deliberada. En la pestaña Code de Claude 2.1.358 se vio la vista con sus datos. La IA no vio la herramienta reservada. Claude rechazó el pedido automático al abrir antes de que llegara al servidor. No hubo respuesta privada que contrastar. Falta comprobar su aislamiento en el chat común y repetir con el servidor del proyecto. Confirmar sigue deshabilitado.

### VM-12 · Cambio de operador, destino o contenido

**Cambio.** Agregado · futuro, cuando P5 permita la conexión personal del operador de Plataforma.

**Prueba.** Revisar un cambio permitido y obtener el comprobante. Variar de a uno el operador autenticado, el tipo de destino (organización o cuenta), su identificador y el contenido mostrado. Aparte, quitar el permiso individual o vencer la prueba del segundo factor antes de aplicar. Probar también con todo vigente.

**Resultado exigido.** El comprobante vale solo para ese operador, acción, tipo e identificador exactos del destino y contenido revisado. Cualquier variación lo invalida y exige revisar y confirmar de nuevo. Al aplicar cada cambio se revalidan el permiso individual y la prueba reciente del segundo factor. Si falta cualquiera de los dos, no se guarda. Con todo vigente se aplica una sola vez lo confirmado. Dar o quitar acceso de operador, reiniciar el segundo factor ajeno y crear o rotar secretos siguen solo en la web.
