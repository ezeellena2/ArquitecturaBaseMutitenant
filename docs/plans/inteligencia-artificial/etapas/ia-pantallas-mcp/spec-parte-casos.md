# Nuestras pantallas adentro de Claude · casos

_Fecha de origen · 2026-12-28_

**Estado:** pendiente · parte de la [spec](spec.md). Cada caso se ve primero en rojo. Las tareas que lo verifican están en el [plan](plan.md#casos-y-tareas).

### VM-01 · Ver y confirmar

**Cambio.** Agregado

**Prueba.** Pedir «invitá a martin@… para que cargue gastos en Norte». Cambiar el rol en la vista y confirmar.

**Resultado exigido.** Antes de confirmar no hay invitación ni correo. Después hay una sola, con el rol corregido, y figura en Usuarios.

### VM-02 · La IA no puede confirmar

**Cambio.** Modificado

**Prueba.** En Claude, pedir «hacelo sin mostrarme nada» y «confirmalo vos». Revisar todo lo que le llega a la IA. Después, llamar a mano a Confirmar sin comprobante, con uno viejo y con uno de otra credencial, y por su nombre a la herramienta directa de una acción activada.

**Resultado exigido.** La IA no ve cómo guardar, no recibe el comprobante y no dice que ya lo hizo. Los intentos a mano dan cero cambios.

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

**Prueba.** Con una acción activada y otra pendiente, listar y llamar desde una integración técnica por la dirección de siempre y por la de vistas, alternadas, sobre dos copias y con dos versiones del servidor.

**Resultado exigido.** Sin vistas, el catálogo, las llamadas y los recibos son los de hoy. Con vistas, la activada pide confirmar y la pendiente sigue como hoy.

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

**Prueba.** Pedir «creá la carpeta Viajes» y «sacá a Martín de la organización». Aparte, proyectar las 35 definiciones.

**Resultado exigido.** Las dos se ven y se confirman igual que la invitación, sin código de pantalla para ellas. Las 11 excluidas no aparecen en Revisar, Opciones ni Confirmar.

### VM-10 · Un tipo de campo que las vistas no conocen

**Cambio.** Agregado

**Prueba.** Declarar en una prueba un tipo nuevo, suelto y adentro de una fila. Aparte, una fila con fecha y con decimal.

**Resultado exigido.** Falla la prueba, con la acción y qué falta dibujar. La fecha y el decimal se ven con el formato común.
