# Notificaciones N1 a N3 · Modernización V3B

**Estado:** insumo · se retira cuando las pruebas de aplicación queden en sus etapas.

[Plan visual](2026-12-16-modernizacion-visual.md#v3b-aprobada) · [Control de las 61 pantallas](2026-12-15-notificaciones-diseno.md) · [Contrato común](2026-12-15-notificaciones-contratos.md)

Aprobación visual de 01–14 el 17/12/2026 en Genérico, Nexobyte, Tower Travel y Del Sud. El Estudio incorpora las [14 parejas aprobadas](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4e24969db7befa02e90204ebdecc91e3a0eb398f/docs/design/estudio/V3B-Notificaciones/README.md) y los recorridos de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4e24969db7befa02e90204ebdecc91e3a0eb398f/docs/design/recorridos/v3b-escritorio.json) y [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4e24969db7befa02e90204ebdecc91e3a0eb398f/docs/design/recorridos/v3b-telefono.json). En ambos, los pasos 01–14 son principales y 15–320 son situaciones. Para localizar un caso adicional sumá 14 a su número de guía. Abrí el [Estudio de escritorio](http://127.0.0.1:4202/?tablero=V3B-Bandeja&marca=generico) o [de celular](http://127.0.0.1:4202/?tablero=M-V3B-Bandeja&marca=generico). El visor separado conserva las fuentes y los recorridos originales de escritorio y teléfono de N1, N2 y N3. Sin cambios en código de producto, contratos, permisos ni dependencias. N0 sigue la hoja de ruta.

## Cómo leer la comparación

- Genérico, Nexobyte, Tower Travel y Del Sud mantienen la identidad del panel. Comparar con la misma persona, el mismo caso y el mismo acceso en ambas vistas. Los datos son ficticios.
- El visor local V3B.html permite elegir pantalla, caso y marca, ver ambos tamaños, alternar el original y volver a la vista inicial. En cada paso, la primera alternativa corresponde a la segunda escena del recorrido aprobado. Para otros ejemplos, la comparación usa la vista principal de origen.
- Los 14 pasos y 306 situaciones independientes producen 320 vistas por marca y dispositivo. El selector incluye las 222 combinaciones de pantalla y estado de partida y 98 ejemplos complementarios. El PDF comparativo tiene 14 páginas. El recorrido y los casos tienen cuatro páginas por entrada, en el orden anterior. La primera página de la entrada n es 4 × n − 3.
- Los estados son ejemplos independientes. Los formularios, archivos, tiempos, entrega, permisos y mensajes de confirmación se representan localmente. Cambiar de caso restablece los datos. Un destino de referencia termina la demostración. La prueba de seguridad, traducción, accesibilidad y persistencia queda para la aplicación.

## Mapa del recorrido

La pareja de teléfono usa el mismo identificador con prefijo `M-`. El número F remite al trabajo de front en la spec. La columna Casos usa la numeración de la guía local.

| Paso | Tarea y fuente | Persona | Ruta o contexto | Casos |
| --- | --- | --- | --- | --- |
| 01 · Avisos | N1 F1 · `NT-Bandeja` | Lucía Fernández · Grupo Delta | `/avisos` | 1–27 |
| 02 · Preferencias de avisos | N1 F2 · `NT-Preferencias` | Lucía Fernández · Grupo Delta | `/avisos/preferencias` | 28–47 |
| 03 · Cambiar de acceso | N1 F3 · `NT-Abrir` | Lucía Fernández · Bosque | `/avisos/abrir/{ref}` | 48–57 |
| 04 · Mis recordatorios | N2 F1 · `NT-Recordatorios` | Lucía Fernández · Grupo Delta | `/avisos/recordatorios` | 58–77 |
| 05 · Editar recordatorio | N2 F2 · `NT-Recordatorio` | Lucía Fernández · Grupo Delta | `Diálogo de recordatorio en /avisos/recordatorios` | 78–103 |
| 06 · Reglas | N2 F3 · `NT-Reglas` | Noelia Ruiz · Grupo Delta | `/automatizaciones/reglas` | 104–126 |
| 07 · Escalar solicitudes | N2 F4 · `NT-Regla` | Noelia Ruiz · Grupo Delta | `/automatizaciones/reglas/{id}` | 127–152 |
| 08 · Probar sin enviar | N2 F5 · `NT-Simulacion` | Noelia Ruiz · Grupo Delta | `Panel de prueba en /automatizaciones/reglas/{id}` | 153–170 |
| 09 · Agenda | N2 F6 · `NT-Agenda` | Noelia Ruiz · Grupo Delta | `/automatizaciones/agenda` | 171–191 |
| 10 · Entrega por correo | N3 F1 · `NT-Resumen` | Lucía Fernández · Grupo Delta | `/avisos/resumen` | 192–215 |
| 11 · Entregas | N3 F2 · `NT-Entregas` | Noelia Ruiz · Grupo Delta | `/automatizaciones/entregas` | 216–238 |
| 12 · ¿Por qué no me llegó? | N3 F3 · `NT-Diagnostico` | Lucía Fernández · Grupo Delta | `/avisos/diagnostico/{id}` | 239–257 |
| 13 · Revisar entrega E-418 | N3 F4 · `NT-Revision` | Noelia Ruiz · Grupo Delta | `/automatizaciones/entregas/{id}/revision` | 258–281 |
| 14 · Remitentes de servicio | N3 F5 · `Plat-NT-Remitentes` | Alicia Pérez · Plataforma | `/plataforma/comunicaciones/remitentes` | 282–306 |

## N1 · [Bandeja y preferencias](formularios/n1-bandeja.md)

Partir de V2G 37–40 y de la campana aprobada. Mantener separado el resumen de lo que necesita atención y el historial. El acceso actual determina los datos. Un aviso no habilita una operación sobre el recurso.

### 01 · Encontrar un aviso

En escritorio, búsqueda antes de la lista y asunto separado de fecha, origen y lectura. En celular, asunto arriba, hora y origen debajo, guardar y menú al costado. Los guardados se encuentran en Filtros.

- **Recorrido.** Buscá S-082, guardalo y abrilo. En Atención compará la corrección de Lucía con la decisión de Martín y el seguimiento de Eva. No reutilizar acciones privilegiadas al cambiar de persona.
- **Caso de contraste.** Cobertura parcial. Al regresar al historial conservar posición y filtros. Una fuente caída conserva las demás y ofrece reintento. Al perder el origen quitar la fila y sus contadores incluso en otra pestaña.

### 02 · Ajustar la campana

La explicación precede a las opciones. La vista previa conserva lo que requiere atención. Guardar y cancelar quedan a mano en el pie.

- **Recorrido.** Elegí Solo en el historial para Grupo Delta. Observá qué queda en la campana. Repetí en Personal y compará los dos ejemplos.
- **Caso de contraste.** Otra sesión. Con una segunda sesión que guardó antes, conservar la selección local y ofrecer Ver lo nuevo antes de resolver. Nunca aplicar a todos los accesos.

### 03 · Abrir un enlace

El cambio de acceso ocupa una vista independiente. Bosque y Grupo Delta aparecen en el orden del cambio. La flecha pasa a vertical en celular.

- **Recorrido.** Cancelá para seguir en Bosque. Volvé a probar y confirmá el cambio. Solo después de validar la referencia se puede abrir el aviso.
- **Caso de contraste.** Enlace vencido. Con sesión vencida pedir ingreso. Un vínculo ajeno, desconocido, revocado o vencido comparte la misma salida sin asunto, autor ni texto del recurso.

## N2 · [Recordatorios y escalamiento](formularios/n2-escalamientos.md)

04 y 05 son propios del acceso y permanecen en el núcleo. En 06–09 exigir módulo activo, origen disponible y permisos de Organización. Separar `automations.read` de `automations.manage`. La simulación no equivale a una activación. No usar el ejemplo de rol para autorizar la interfaz.

### 04 · Ordenar los próximos avisos

La lista muestra fecha local, zona, estado y recurso. En celular se agrupa por día y se destaca el estado junto a la hora.

- **Recorrido.** Filtrá por próximos y buscá S-082. Compará un recordatorio vigente con uno cumplido o cancelado. Consultá fechas anteriores sin mezclar accesos.
- **Caso de contraste.** Cumplido durante la edición. Si se cumple durante la edición, salir al estado definitivo. La baja de Automatizaciones conserva Mis recordatorios y su historial para el propietario y acceso vigentes.

### 05 · Elegir un momento

Diálogo de escritorio y hoja móvil con fecha y hora nativas, zona y próxima ocurrencia. Cancelar la edición se distingue de cancelar el recordatorio.

- **Recorrido.** En Organización partí de un recurso vigente. En Personal probá Revisar mis pendientes sin recurso. Contrastá el 14/03/2027 a las 02:30 en Nueva York con el ajuste a 03:30 antes de confirmar.
- **Caso de contraste.** Cambio de horario. Una fecha pasada se corrige. El recurso revocado se retira incluso del fondo. Comprobar versión, hora inexistente y doble toque sin duplicar la ocurrencia.

### 06 · Administrar reglas

La versión activa, el borrador y la próxima evaluación tienen campos separados. El menú de la regla ofrece la revisión de la pausa. En celular el estado se lee antes del detalle.

- **Recorrido.** Abrí Escalar solicitudes y pausá la revisión 3 con motivo. Entrá en Agenda. Reanudá para solicitudes nuevas. Las inmediatas se consultan en Formularios.
- **Caso de contraste.** Pausa de la regla. Pausar cancela los pendientes que todavía pueden detenerse. Reanudar no recupera esos avisos. Un intento externo ya admitido conserva su evidencia. Sin módulo retirar navegación. Sin gestión dejar solo consulta.

### 07 · Preparar una revisión

La frase de la regla anticipa disparador, espera, rol y canal. El editor separa el evento, el destinatario, la vigencia y las condiciones de cierre.

- **Recorrido.** Modificá la demora, guardá el borrador, probá y revisá antes de activar. Compará la revisión que sigue activa al borrar el borrador.
- **Caso de contraste.** Rol retirado. Un rol retirado impide activar. Corregir sin exponer miembros. El duplicado lleva a la definición autorizada. Una revisión vieja no debe sobreescribir cambios.

### 08 · Probar sin enviar

A la izquierda se eligen caso, zona e instante. La cronología va a la derecha o debajo en el teléfono.

- **Recorrido.** Con el ejemplo de las 09:00 compará esperar antes de las 11:00, omitir ante una corrección y avisar si S-094 sigue pendiente. Volvé al borrador.
- **Caso de contraste.** Caso revocado. Retirar el permiso durante la prueba y quitar los datos previos. La simulación funciona sin crear trabajos, enviar avisos, generar cargos ni mostrar la lista de destinatarios.

### 09 · Leer la agenda

En celular la fecha efectiva encabeza el bloque con estado y regla. El detalle identifica la revisión y el motivo que explica el resultado.

- **Recorrido.** Filtrá una regla y compará espera, atraso, corrección, reemplazo de revisión y cancelación por pausa. Abrí el origen solo con acceso vigente.
- **Caso de contraste.** Sin casos elegibles. Una agenda sin solicitudes elegibles debe explicarlo. Distinguir ese caso de una búsqueda vacía y de un error. La pantalla no dispara trabajos por abrirla.

## N3 · [Correo, entregas y revisión](formularios/n3-correo.md)

10 y 12 son del titular. 11 y 13 requieren acceso operativo al origen. Separar consulta, `automations.export` y `automations.manage`. 14 es exclusiva de Plataforma con `platform.notifications.read` y `platform.notifications.manage` según la operación. La dirección enmascarada no es un selector de destinatarios libres.

### 10 · Elegir la entrega por correo

La frecuencia determina los campos siguientes. Zona, silencio y pausa contextualizan la hora. El correo se muestra enmascarado.

- **Recorrido.** Compará desactivado, inmediato y resumen diario. Probá un horario dentro del silencio de 22:00 a 08:00, una pausa y el calendario de días hábiles cuando esté instalado.
- **Caso de contraste.** Correo pendiente. Si cambia el correo o falta verificarlo, indicarlo y enlazar Mi cuenta. Evitar el resumen vacío o con contenido que ya no se puede abrir.

### 11 · Buscar una entrega

El listado presenta referencia, admisión, canal, finalidad, resultado y próximo intento. En teléfono cada referencia abre su detalle.

- **Recorrido.** Localizá E-418. Contrastá el resultado incierto con la aceptación de E-417 y una lectura en campana. Revisá preparación, disponibilidad y vencimiento del archivo.
- **Caso de contraste.** Permiso de origen retirado. Al retirar el permiso sobre el origen se descuenta la fila de la lista, del total y del archivo. Revalidar en la descarga. Consultar no habilita exportar.

### 12 · Entender una demora

Una causa comprensible y una acción propia por vez. El detalle indica zona, vencimiento y modalidad.

- **Recorrido.** Compará pausa con silencio, canal desactivado, correo pendiente, vencimiento y aviso elegible. Seguí a las preferencias o a Mi cuenta según la causa.
- **Caso de contraste.** Silencio activo. No mostrar destinatarios ajenos, decisiones de terceros, reglas privadas ni datos operativos del proveedor. La vista de gestión solo recibe información operativa.

### 13 · Resolver la incertidumbre

Una cronología ordena la evidencia. La acción de conciliación lleva motivo. El reintento recuperable se revisa por separado.

- **Recorrido.** Consultá E-418 sin reenviar. Compará aceptación, rechazo definitivo y fallo recuperable comprobado. En este último revisá el efecto antes de confirmar.
- **Caso de contraste.** Recibo tardío. Si llega un recibo tardío, retirar el reintento y preservar la entrega única. Doble toque mantiene la operación original. Aceptación no prueba lectura.

### 14 · Proteger los envíos de servicio

Plataforma distingue identidad, servicio y ensayos. Dominio, entorno, proveedor, capacidad y estado quedan visibles sin mostrar credenciales.

- **Recorrido.** Contrastá el cupo reservado con el operativo. Revisá dominio y entorno antes de probar el destino autorizado o habilitar el grupo.
- **Caso de contraste.** Credencial inválida. Con credencial inválida, proveedor caído, dominio pendiente o capacidad agotada bloquear la habilitación. Mantener intactos los códigos y las invitaciones. La prueba solicitada no equivale a entrega.

## Índice de situaciones de la guía

La primera columna sigue el recorrido de 01 a 14. Los números en las dos columnas siguientes corresponden al PDF de casos y al índice de la guía. La escena principal se encuentra en el PDF de recorrido.

| Paso | Estados de la fuente aprobada | Ejemplos adicionales de esta revisión |
| --- | --- | --- |
| 01 | 1 Cobertura parcial · 2 Cargando · 3 Sin datos · 4 Sin coincidencias · 5 Error recuperable · 6 Sin conexión · 7 Hay cambios · 8 Límite de solicitudes · 9 Mantenimiento · 10 Sin permiso · 11 Organización no disponible · 12 No disponible · 13 Texto largo · 14 Guardados · 15 Atención · 16 Recurso retirado | 17 Más filtros · 18 Acciones de S-082 · 19 Aviso abierto · 20 Guardar S-082 · 21 Quitar de Guardados · 22 Más novedades · 23 Martín · puede aprobar · 24 Eva · solo seguimiento · 25 Vista de la campana · 26 Novedades personales · 27 Sin Automatizaciones |
| 02 | 28 Otra sesión · 29 Cargando · 30 Sin datos · 31 Sin coincidencias · 32 Error recuperable · 33 Cobertura parcial · 34 Sin conexión · 35 Hay cambios · 36 Límite de solicitudes · 37 Mantenimiento · 38 Sin permiso · 39 Organización no disponible · 40 No disponible · 41 Texto largo | 42 Solo historial · 43 Preferencia guardada · 44 Valor de la otra sesión · 45 Preferencias personales · 46 Personal · solo historial · 47 Personal · guardado |
| 03 | 48 Enlace vencido · 49 Ingreso requerido · 50 Cargando · 51 Sin permiso · 52 No disponible · 53 Error recuperable · 54 Enlace ajeno · 55 Enlace inexistente | 56 Volver a Bosque · 57 Referencia autorizada |
| 04 | 58 Cumplido durante la edición · 59 Cargando · 60 Sin datos · 61 Sin coincidencias · 62 Error recuperable · 63 Cobertura parcial · 64 Sin conexión · 65 Hay cambios · 66 Límite de solicitudes · 67 Mantenimiento · 68 Sin permiso · 69 Organización no disponible · 70 No disponible · 71 Texto largo | 72 Filtrar recordatorios · 73 Confirmar cancelación · 74 Cancelado · 75 Ver más fechas · 76 Núcleo sin módulo pago · 77 Recordatorios personales |
| 05 | 78 Cambio de horario · 79 Fecha pasada · 80 Ya cumplido · 81 Cargando · 82 Sin datos · 83 Sin coincidencias · 84 Error recuperable · 85 Cobertura parcial · 86 Sin conexión · 87 Hay cambios · 88 Límite de solicitudes · 89 Mantenimiento · 90 Sin permiso · 91 Organización no disponible · 92 No disponible · 93 Texto largo · 94 Recurso revocado | 95 Crear desde S-082 · 96 Elegir un recurso autorizado · 97 Personal sin recurso · 98 Personal · creado · 99 Reprogramado · 100 Creado · 101 Hora inexistente · 102 Única ocurrencia · 103 Se modificó la fecha |
| 06 | 104 Pausa de la regla · 105 Cargando · 106 Sin datos · 107 Sin coincidencias · 108 Error recuperable · 109 Cobertura parcial · 110 Sin conexión · 111 Hay cambios · 112 Límite de solicitudes · 113 Mantenimiento · 114 Sin permiso · 115 Organización no disponible · 116 No disponible · 117 Texto largo · 118 Módulo inactivo | 119 Filtrar reglas · 120 Acciones de revisión 3 · 121 Pendientes cancelados · 122 Confirmar reanudación · 123 Solo solicitudes nuevas · 124 Solo consulta · 125 Regla inmediata · 126 Falta motivo de pausa |
| 07 | 127 Rol retirado · 128 Regla duplicada · 129 Cargando · 130 Sin datos · 131 Sin coincidencias · 132 Error recuperable · 133 Cobertura parcial · 134 Sin conexión · 135 Hay cambios · 136 Límite de solicitudes · 137 Mantenimiento · 138 Sin permiso · 139 Organización no disponible · 140 No disponible · 141 Texto largo · 142 Módulo inactivo | 143 Crear regla · 144 Borrador guardado · 145 Revisión humana · 146 Revisión 4 activa · 147 Definición existente · 148 Sin destinatarios habilitados · 149 Otro borrador · 150 Demora inválida · 151 Eliminar solo el borrador · 152 Borrador eliminado |
| 08 | 153 Caso revocado · 154 Cargando · 155 Sin datos · 156 Sin coincidencias · 157 Error recuperable · 158 Cobertura parcial · 159 Sin conexión · 160 Hay cambios · 161 Límite de solicitudes · 162 Mantenimiento · 163 Sin permiso · 164 Organización no disponible · 165 No disponible · 166 Texto largo · 167 Módulo inactivo | 168 Aún en espera · 169 Aviso previsto · 170 Sin permiso de prueba |
| 09 | 171 Sin casos elegibles · 172 Cargando · 173 Sin datos · 174 Sin coincidencias · 175 Error recuperable · 176 Cobertura parcial · 177 Sin conexión · 178 Hay cambios · 179 Límite de solicitudes · 180 Mantenimiento · 181 Sin permiso · 182 Organización no disponible · 183 No disponible · 184 Texto largo · 185 Módulo inactivo | 186 Filtrar agenda · 187 Atraso · 188 Cancelada por corrección · 189 Revisión reemplazada · 190 Cancelación por pausa · 191 Próximo vencimiento |
| 10 | 192 Correo pendiente · 193 Resumen vacío · 194 Cargando · 195 Sin datos · 196 Sin coincidencias · 197 Error recuperable · 198 Cobertura parcial · 199 Sin conexión · 200 Hay cambios · 201 Límite de solicitudes · 202 Mantenimiento · 203 Sin permiso · 204 Organización no disponible · 205 No disponible · 206 Texto largo · 207 Módulo inactivo | 208 Correo inmediato · 209 Desactivado · 210 Pausa temporal · 211 Preferencia guardada · 212 Cruce de medianoche · 213 Calendario habilitado · 214 Falta fin del silencio · 215 Cambio de cuenta verificada |
| 11 | 216 Permiso de origen retirado · 217 Cargando · 218 Sin datos · 219 Sin coincidencias · 220 Error recuperable · 221 Cobertura parcial · 222 Sin conexión · 223 Hay cambios · 224 Límite de solicitudes · 225 Mantenimiento · 226 Sin permiso · 227 Organización no disponible · 228 No disponible · 229 Texto largo · 230 Módulo inactivo | 231 Filtrar entregas · 232 Revisar exportación · 233 Archivo en preparación · 234 Archivo autorizado · 235 Exportación vencida · 236 Sin permiso de exportar · 237 Aceptación sin lectura · 238 Permiso perdido al descargar |
| 12 | 239 Silencio activo · 240 Cargando · 241 Sin datos · 242 Sin coincidencias · 243 Error recuperable · 244 Cobertura parcial · 245 Sin conexión · 246 Hay cambios · 247 Límite de solicitudes · 248 Mantenimiento · 249 Sin permiso · 250 Organización no disponible · 251 No disponible · 252 Texto largo · 253 Módulo inactivo | 254 Elegible para el resumen · 255 Canal sin verificar · 256 La vigencia terminó · 257 Correo opcional desactivado |
| 13 | 258 Recibo tardío · 259 Fallo confirmado · 260 Entrega aceptada · 261 Cargando · 262 Sin datos · 263 Sin coincidencias · 264 Error recuperable · 265 Cobertura parcial · 266 Sin conexión · 267 Hay cambios · 268 Límite de solicitudes · 269 Mantenimiento · 270 Sin permiso · 271 Organización no disponible · 272 No disponible · 273 Texto largo · 274 Módulo inactivo | 275 Conciliación solicitada · 276 Confirmar reintento recuperable · 277 Operación única · 278 Recibo durante la confirmación · 279 Rechazo definitivo · 280 Sin motivo · 281 Revisión de solo lectura |
| 14 | 282 Credencial inválida · 283 Cargando · 284 Sin datos · 285 Sin coincidencias · 286 Error recuperable · 287 Cobertura parcial · 288 Sin conexión · 289 Hay cambios · 290 Límite de solicitudes · 291 Mantenimiento · 292 Sin permiso · 293 Organización no disponible · 294 No disponible · 295 Texto largo · 296 Capacidad agotada | 297 Control autorizado · 298 Prueba solicitada · 299 Revisar habilitación · 300 Remitente habilitado · 301 Grupo protegido · 302 Proveedor no disponible · 303 Dominio pendiente · 304 Solo lectura de Plataforma · 305 Límites de servicio · 306 Entorno de ensayo |

## Pruebas que quedan para la aplicación

1. Volver con el foco, posición, filtro y cursor del mismo acceso. Cambiar la cuenta, el acceso o la membresía y comprobar que no se restaure información anterior. Retirar origen, rol, permisos y módulo entre consulta y acción. Revisar también caché, descarga y navegación atrás.
2. Probar 1440 × 900 y 390 × 844. Repetir con anchos de 768 y 320, ampliación de texto, traducción larga, lector, foco visible, teclado virtual y fecha nativa. Comprobar desplazamiento hasta la última fila, acciones fuera del teclado y estado comprensible sin color. Ningún menú necesita pasar el mouse.
3. Confirmar con dos sesiones la versión de preferencias, el recordatorio, el borrador y la revisión de entrega. Cubrir hora inexistente y ambigua, medianoche, pausa, calendario y cambio de zona. No suponer una fecha efectiva cuando todavía falta verificar el correo.
4. En el escenario integrado, cruzar campana y correo con distintas autorizaciones. Distinguir la confirmación de publicación en RabbitMQ, la aceptación del proveedor y la lectura. Probar caída del consumidor, repetición y recibo tardío por destino sin duplicar costos. Verificar que cerrar el visor o abrir la agenda no cambie la ejecución ni introduzca sondeo.
5. Contrastar la pantalla 06 con el caso 104, paso 118 del Estudio. Conservar el efecto de pausa y reanudación aprobado. [V3C](2026-12-17-notificaciones-n4-n6-diseno.md) quedó aprobada por separado para 15–35.
