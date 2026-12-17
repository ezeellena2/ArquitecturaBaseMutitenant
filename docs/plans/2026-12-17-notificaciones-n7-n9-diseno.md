# Notificaciones N7 a N9 · Modernización V3D

**Estado:** insumo · se retira cuando las etapas incorporen las decisiones y las verificaciones de aplicación.

[Plan visual](2026-12-16-modernizacion-visual.md#v3d-aprobada) · [Control de las 61 parejas](2026-12-15-notificaciones-diseno.md) · [Contratos comunes](2026-12-15-notificaciones-contratos.md) · [Pruebas de aceptación](2026-12-15-notificaciones-verificacion.md)

Aprobación visual del 17/12/2026 para 36–47. El Estudio incorpora las [12 parejas aprobadas](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/1ee966e13ddaeb6496f835d62274a78fc01f605d/docs/design/estudio/V3D-Notificaciones/README.md) y los recorridos de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/1ee966e13ddaeb6496f835d62274a78fc01f605d/docs/design/recorridos/v3d-escritorio.json) y [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/1ee966e13ddaeb6496f835d62274a78fc01f605d/docs/design/recorridos/v3d-telefono.json). Los pasos 1–12 corresponden a 36–47 y los pasos 13–282 a las situaciones adicionales. Sumá 12 al número de caso de esta guía. Abrí el [Estudio de escritorio](http://127.0.0.1:4202/?tablero=V3D-WhatsApp&marca=generico) o [de celular](http://127.0.0.1:4202/?tablero=M-V3D-WhatsApp&marca=generico). Las presentaciones aprobadas de [01–14](2026-12-17-notificaciones-n1-n3-diseno.md) y [15–35](2026-12-17-notificaciones-n4-n6-diseno.md) son independientes. Se conserva la corrección de 41 en el paso 122. La decisión de 44 no resuelve la persistencia pendiente del canal opcional. [V3E](2026-12-17-notificaciones-n10-n12-diseno.md) queda en revisión. La decisión visual no habilita N0.

## Cómo revisar

Las parejas V3D son la presentación vigente en N7, N8 y N9. Los antecedentes NT se conservan para comparación. En cada pantalla, la primera alternativa reproduce el segundo estado del recorrido de origen. Los demás ejemplos usan el original principal como referencia. El visor conserva las 192 vistas originales de esos dos pasos.

En Genérico, Nexobyte, Tower Travel y Del Sud se muestran los mismos datos en escritorio de 1440 × 900 y celular de 390 × 844. Cada marca tiene su logo, marco y selección propios. Revisá el contenido desplazable, las acciones y el foco con el visor. El PDF muestra el encuadre inicial. Las páginas 4 × (pantalla − 36) + 1 a 4 × (pantalla − 36) + 4 del recorrido corresponden a la misma pareja. En casos, la primera página del caso j es 4 × j − 3.

Los 282 estados agrupan 12 principales y 270 adicionales. Incluyen los 205 estados del lienzo anterior y 77 ejemplos nuevos. Las situaciones son independientes. Navegar puede restablecer el ejemplo. Las ediciones fuera de las transiciones ilustradas no persisten. Los enlaces a otras áreas terminan en la maqueta. Los datos, horarios, límites y costos son ejemplos sin llamadas, envíos, autorizaciones ni cobros.

## Tareas y accesos

Cada contexto identifica el punto de entrada previsto por la spec. No implica una ruta implementada. En el Estudio usá el prefijo `M-` para la referencia de teléfono.

| Pantalla | Tarea y pareja original | Actor inicial | Contexto | Casos |
| --- | --- | --- | --- | --- |
| 36 · WhatsApp de la campaña | N7 F1 · `NT-WhatsApp` | Noelia Ruiz · Grupo Delta | Panel en regla o campaña | 1–23 |
| 37 · Estado de WhatsApp | N7 F2 · `NT-Canal-Estado` | Noelia Ruiz · Grupo Delta | /automatizaciones/canales/whatsapp | 24–42 |
| 38 · Conversación de WhatsApp | N7 F3 · `NT-Conversacion` | Noelia Ruiz · Grupo Delta | Dentro de la conversación autorizada de WhatsApp | 43–63 |
| 39 · Orígenes de eventos | N8 F1 · `NT-Origenes` | Noelia Ruiz · Grupo Delta | /automatizaciones/origenes | 64–83 |
| 40 · Secuencia de avisos | N8 F2 · `NT-Secuencia` | Noelia Ruiz · Grupo Delta | /automatizaciones/reglas/{id}/secuencia | 84–109 |
| 41 · Calendario de atención | N8 F3 · `NT-Calendario` | Noelia Ruiz · Grupo Delta | /automatizaciones/calendarios/{id} | 110–131 |
| 42 · Simular horario | N8 F4 · `NT-Simulacion-Temporal` | Noelia Ruiz · Grupo Delta | Panel en /automatizaciones/reglas/{id}/secuencia | 132–152 |
| 43 · Reglas de Delta S.A. | N8 F5 · `NT-Empresa` | Noelia Ruiz · Grupo Delta | /empresas/{companyId}/automatizaciones | 153–176 |
| 44 · Seguimiento de S-082 | N8 F6 · `NT-Seguimiento` | Lucía Fernández · Grupo Delta | Acción del recurso de origen | 177–200 |
| 45 · Asistente | N9 F1 · `NT-Asistente` | Noelia Ruiz · Grupo Delta | Tarjeta del Asistente | 201–223 |
| 46 · Mandato de integración | N9 F2 · `NT-Integraciones` | Noelia Ruiz · Grupo Delta | /automatizaciones/reglas/{id}/mandatos | 224–246 |
| 47 · Ejecución EX-240 | N9 F3 · `NT-Ejecucion` | Noelia Ruiz · Grupo Delta | /automatizaciones/ejecuciones/{id} | 247–270 |

## N7 · [WhatsApp](formularios/n7-whatsapp.md)

### 36 · WhatsApp de la campaña

El número encabeza el resumen móvil junto al alcance y el costo máximo. En escritorio, cuenta y parámetros quedan al lado de la muestra del mensaje.

- **Acceso y origen.** Organización · automations.read, automations.campaigns.manage o automations.manage según el editor. Pareja `NT-WhatsApp` y `M-NT-WhatsApp`. V1E 05/08/09. Referencias del front para contrastar la composición y los controles — TemplatesPage · NewBroadcastPage.
- **Recorrido.** Cambiá de Atención Delta a Sede Norte. Verificá el cambio de 320 a 84 contactos y de ARS 9.600 a ARS 2.520. En Parámetros, dejá la fecha sin asociar y corregila. Al retirar la plantilla, no hay guardado. Fuera de ventana, el texto libre de servicio requiere reemplazo por la plantilla autorizada. Para promoción se conserva Marketing, finalidad y baja.
- **Control al volver.** La cuenta seleccionada limita sus números. No se ofrecen números ajenos ni plantillas retiradas.

### 37 · Estado de WhatsApp

La disponibilidad actual de la línea está separada del resultado de DF-018. El último control sigue visible ante una desconexión.

- **Acceso y origen.** Organización · automations.channels.manage, vínculo a difusión con automations.campaigns.manage. Pareja `NT-Canal-Estado` y `M-NT-Canal-Estado`. V1E 04/07/08. Referencias del front para contrastar la composición y los controles — BroadcastPage · TemplatesPage.
- **Recorrido.** Recorré aceptación, entrega y respuesta de E-417. Verificá que sincronizar actualiza la comprobación sin repetir la difusión. Un estado incierto sigue en conciliación. Una plantilla retirada bloquea admisiones aunque la línea esté conectada.
- **Control al volver.** La desconexión conserva la comprobación más reciente y la historia de la difusión.

### 38 · Conversación de WhatsApp

La conversación conserva equipo, posición, mensajes y cronología. La derivación y la baja comercial son decisiones separadas.

- **Acceso y origen.** Organización · automations.read y acceso vigente a la conversación para el vínculo. Pareja `NT-Conversacion` y `M-NT-Conversacion`. V1E 07/09/10. Referencias del front para contrastar la composición y los controles — ChatsPage · BroadcastPage.
- **Recorrido.** Revisá la respuesta de Bruno, derivá con motivo y compará la baja por canal. Con solo WhatsApp se conservan la conversación y la difusión simple, sin campaña ni referencia de automatización. Perder acceso al chat retira también el historial.
- **Control al volver.** La conversación simple conserva la atención aun sin automatizaciones y oculta la referencia de campaña.

## N8 · [Secuencias y calendarios](formularios/n8-secuencias.md)

### 39 · Orígenes de eventos

En escritorio se comparan evento, origen, ámbito y fin. En teléfono se agrupan por evento y se abre el detalle con los tipos y operadores.

- **Acceso y origen.** Organización · automations.read y automations.manage para crear. Pareja `NT-Origenes` y `M-NT-Origenes`. V1E 03/04/05. Referencias del front para contrastar la composición y los controles — DataTable · FormRulesPage.
- **Recorrido.** Buscá disponibilidad y filtrá por Catálogos y Empresa. Consultá la revisión del origen. Desde Solicitud pendiente prepará un borrador. Desactivar Formularios debe retirar sus filas y dejar la regla dependiente en pausa. Cambiar de revisión obliga a revisar los campos.
- **Control al volver.** Los orígenes retirados desaparecen del listado. La regla dependiente continúa en pausa.

### 40 · Secuencia de avisos

La secuencia es una lista vertical con acciones de teclado. El ejemplo permite intercambiar los dos primeros pasos, insertar una espera antes de escalar y ver la salida por resolución o acuse.

- **Acceso y origen.** Organización · automations.manage. Pareja `NT-Secuencia` y `M-NT-Secuencia`. V1E 02/05/07. Referencias del front para contrastar la composición y los controles — RuleConditions · RuleActions.
- **Recorrido.** Intercambiá espera y condición con Enter y volvé al orden inicial. Agregá 15 minutos. Contrastá ciclo, rama abierta y referencia cruzada. Sin prueba positiva no se deduce la lectura. El acuse cancela el escalamiento. Revisar el borrador no autoriza la activación.
- **Control al volver.** La secuencia admite reordenamiento por teclado. Ciclos y ramas incompletas impiden revisar.

### 41 · Calendario de atención

Las próximas fechas preceden al editor en celular. El resumen de impacto contrasta revisiones antes de guardar. Semana, zona, excepciones y fin de mes conservan su propio significado.

- **Acceso y origen.** Organización · automations.read y automations.manage. Pareja `NT-Calendario` y `M-NT-Calendario`. V1E 04/05/07. Referencias del front para contrastar la composición y los controles — DateField · TimeField.
- **Recorrido.** En el caso 110, el domingo 07/11/2027 a la 01:30 en Nueva York se usa 05:30 UTC. Se muestra 06:30 UTC como omitida, sin pedir elección. El 14/03/2027 a las 02:30 se ajusta a las 03:00 locales. Verificá el feriado del 25/12 y el último día de febrero. Una nueva revisión nunca reabre períodos ejecutados.
- **Control al volver.** Una hora repetida usa la primera aparición válida y genera una sola ejecución. Un día cerrado desplaza la próxima apertura.

### 42 · Simular horario

La cronología distingue instante solicitado, cierre y apertura ajustada. El ensayo indica que no envía ni mueve la agenda.

- **Acceso y origen.** Organización · automations.manage en simulación. Pareja `NT-Simulacion-Temporal` y `M-NT-Simulacion-Temporal`. V1E 04/07/11. Referencias del front para contrastar la composición y los controles — DateField · TimeField · RuleSummary.
- **Recorrido.** Compará revisiones 3 y 4 desde el 24/12 a las 12:30. La nueva apertura es el lunes 28 a las 09:00. Contrastá tope, vigencia agotada, resolución e incertidumbre. Si se revoca el ejemplo desaparecen los datos y la cronología.
- **Control al volver.** La simulación por revisión distingue el freno por frecuencia y retira el ejemplo ante pérdida de permiso.

### 43 · Reglas de Delta S.A.

La empresa se lee antes de la lista y se repite en el detalle. En teléfono se confirma el cambio y se descarta la selección anterior.

- **Acceso y origen.** Empresa · company.automations.read y company.automations.manage por asignación. Pareja `NT-Empresa` y `M-NT-Empresa`. V1E 03/06/10. Referencias del front para contrastar la composición y los controles — DataTable · ConfirmDialog.
- **Recorrido.** Abrí Revisar visitas, comprobá la revisión 3 y pausá con motivo. Cambiá de Delta S.A. a Norte S.A. y confirmá que solo queda el remito de Norte. Sin asignación se retira el contenido. La consulta no habilita crear o pausar.
- **Control al volver.** El ámbito incluye empresa y revisión. Al perder la asignación se descartan las reglas y sus acciones.

### 44 · Seguimiento de S-082

El editor del recurso separa seguir, silenciar y restablecer. La comparación muestra el efecto de la elección frente al canal general.

- **Acceso y origen.** Acceso propio · origen registrado y recurso accesible. Pareja `NT-Seguimiento` y `M-NT-Seguimiento`. V1E 05/06/09. Referencias del front para contrastar la composición y los controles — NotificationList · DateField.
- **Recorrido.** Silenciá solo el correo de S-082 hasta el 22/12. Conservá campana, S-083 y los obligatorios. Alterná campana y ambos, restablecé y compará versiones en conflicto. La preferencia subsiste sin Automatizaciones si el origen continúa habilitado. Perder acceso elimina la referencia.
- **Control al volver.** El silencio afecta solo a S-082. La pérdida de acceso elimina el editor y los datos de fondo.

## N9 · [Asistente e integraciones](formularios/n9-asistente-mcp.md)

### 45 · Asistente

La conversación se acompaña de una propuesta con origen, canal, cantidad y costo. En celular se vuelve al chat al cancelar. La decisión se toma en el editor ordinario.

- **Acceso y origen.** Organización · capacidades de lectura y edición del recurso de destino. Pareja `NT-Asistente` y `M-NT-Asistente`. V1E 06/09/10. Referencias del front para contrastar la composición y los controles — AssistantProposalDialog · AssistantProposalParts.
- **Recorrido.** Desambiguá el segmento. Contrastá 1.180 y 1.240 contactos y el costo máximo de ARS 18.600. Guardar no suple la confirmación humana de la ampliación. En WhatsApp solo se invita a revisar. Con lectura o autorización vencida no se ofrece guardar.
- **Control al volver.** El chat solicita desambiguación antes de abrir el borrador. El cambio de alcance vuelve a una persona.

### 46 · Mandato de integración

Se muestran límite, vencimiento y ámbito antes de decidir. La credencial se elige por nombre. El permiso de consulta puede existir solo o acompañado de ejecución.

- **Acceso y origen.** Organización · automations.read y automations.approve para autorizar o revocar. Pareja `NT-Integraciones` y `M-NT-Integraciones`. V1E 06/08/10. Referencias del front para contrastar la composición y los controles — FormField · ConfirmDialog.
- **Recorrido.** Revisá Agenda interna, revisión 3, 50 por día y vencimiento. Probá límite cero, autorización humana con prueba y motivo, revocación y credencial inactiva. La integración no aprueba su propio mandato. No se ingresan ni exhiben secretos.
- **Control al volver.** Revocar la credencial deja el mandato inactivo sin acciones de disparo ni material secreto.

### 47 · Ejecución EX-240

El recibo separa admisión, hechos y cronología. En móvil la solicitud repetida retorna al mismo recibo. No hay edición del destino.

- **Acceso y origen.** Organización · automations.read o automations.execute y, para integraciones, mandato vigente. Pareja `NT-Ejecucion` y `M-NT-Ejecucion`. V1E 07/10/11. Referencias del front para contrastar la composición y los controles — NotificationList · ConfirmDialog.
- **Recorrido.** Repetí la solicitud de S-082 y contrastá EX-240, una sola reserva y dos entradas de historial. Probá cambio de contenido, falta de cupo, revocación, revisión vencida y resultado incierto. Sin mandato no se vuelve a exponer el cuerpo privado.
- **Control al volver.** Una solicitud repetida conserva EX-240. El mandato vencido no ofrece otro destinatario.

## Índice de situaciones

Los números de caso son locales a V3D. Las rutas y permisos los gobiernan las specs. Para volver a una escena, elegí pantalla y situación en V3D.html.

- **36 · WhatsApp de la campaña.** 1 Plantilla retirada · 2 Ventana cerrada · 3 Cargando · 4 Sin datos · 5 Sin coincidencias · 6 Error recuperable · 7 Cobertura parcial · 8 Sin conexión · 9 Hay cambios · 10 Límite de solicitudes · 11 Mantenimiento · 12 Sin permiso · 13 Organización no disponible · 14 No disponible · 15 Texto largo · 16 Módulo inactivo · 17 Cuenta ajena · 18 Parámetros de la plantilla · 19 Falta asociar una fecha · 20 Canal cambiado · 21 Canal guardado · 22 Servicio fuera de ventana · 23 Canal de una regla.
- **37 · Estado de WhatsApp.** 24 Número desconectado · 25 Cargando · 26 Sin datos · 27 Sin coincidencias · 28 Error recuperable · 29 Cobertura parcial · 30 Sin conexión · 31 Hay cambios · 32 Límite de solicitudes · 33 Mantenimiento · 34 Sin permiso · 35 Organización no disponible · 36 No disponible · 37 Texto largo · 38 Módulo inactivo · 39 Comprobación actualizada · 40 Confirmación pendiente · 41 Resultado en Difusiones · 42 Plantilla no disponible.
- **38 · Conversación de WhatsApp.** 43 Acceso retirado · 44 Sin automatizaciones · 45 Cargando · 46 Sin datos · 47 Sin coincidencias · 48 Error recuperable · 49 Cobertura parcial · 50 Sin conexión · 51 Hay cambios · 52 Límite de solicitudes · 53 Mantenimiento · 54 Sin permiso · 55 Organización no disponible · 56 No disponible · 57 Texto largo · 58 Módulo inactivo · 59 Derivar atención · 60 Atención derivada · 61 Baja comercial · 62 Baja registrada · 63 Respuesta recibida.
- **39 · Orígenes de eventos.** 64 Origen desactivado · 65 Cargando · 66 Sin datos · 67 Sin coincidencias · 68 Error recuperable · 69 Cobertura parcial · 70 Sin conexión · 71 Hay cambios · 72 Límite de solicitudes · 73 Mantenimiento · 74 Sin permiso · 75 Organización no disponible · 76 No disponible · 77 Texto largo · 78 Módulo inactivo · 79 Filtrar orígenes · 80 Campos de solicitud · 81 Disponibilidad del catálogo · 82 Regla desde origen · 83 Nueva revisión del formulario.
- **40 · Secuencia de avisos.** 84 Ciclo detectado · 85 Rama sin salida · 86 Cargando · 87 Sin datos · 88 Sin coincidencias · 89 Error recuperable · 90 Cobertura parcial · 91 Sin conexión · 92 Hay cambios · 93 Límite de solicitudes · 94 Mantenimiento · 95 Sin permiso · 96 Organización no disponible · 97 No disponible · 98 Texto largo · 99 Módulo inactivo · 100 Referencia cruzada · 101 Pasos reordenados · 102 Editar espera · 103 Editar condición · 104 Agregar paso · 105 Paso agregado · 106 Lectura desconocida · 107 Revisar secuencia · 108 Revisión preparada · 109 Acuse recibido.
- **41 · Calendario de atención.** 110 Hora repetida · 111 Día sin atención · 112 Cargando · 113 Sin datos · 114 Sin coincidencias · 115 Error recuperable · 116 Cobertura parcial · 117 Sin conexión · 118 Hay cambios · 119 Límite de solicitudes · 120 Mantenimiento · 121 Sin permiso · 122 Organización no disponible · 123 No disponible · 124 Texto largo · 125 Módulo inactivo · 126 Hora inexistente · 127 Excepción de calendario · 128 Impacto en reglas · 129 Revisión guardada · 130 Fin de mes · 131 Período ejecutado.
- **42 · Simular horario.** 132 Límite de frecuencia · 133 Cargando · 134 Sin datos · 135 Sin coincidencias · 136 Error recuperable · 137 Cobertura parcial · 138 Sin conexión · 139 Hay cambios · 140 Límite de solicitudes · 141 Mantenimiento · 142 Sin permiso · 143 Organización no disponible · 144 No disponible · 145 Texto largo · 146 Módulo inactivo · 147 Caso revocado · 148 Comparar revisiones · 149 Fin de vigencia · 150 Cálculo actualizado · 151 Resolución anticipada · 152 Resultado incierto.
- **43 · Reglas de Delta S.A..** 153 Asignación retirada · 154 Cambio de empresa · 155 Cargando · 156 Sin datos · 157 Sin coincidencias · 158 Error recuperable · 159 Cobertura parcial · 160 Sin conexión · 161 Hay cambios · 162 Límite de solicitudes · 163 Mantenimiento · 164 Sin permiso · 165 Organización no disponible · 166 No disponible · 167 Texto largo · 168 Módulo inactivo · 169 Filtrar reglas · 170 Regla de empresa · 171 Otra empresa activa · 172 Pausar regla · 173 Regla pausada · 174 Consulta de empresa · 175 Nueva regla de empresa · 176 Reposición de material.
- **44 · Seguimiento de S-082.** 177 Acceso perdido · 178 Cargando · 179 Sin datos · 180 Sin coincidencias · 181 Error recuperable · 182 Cobertura parcial · 183 Sin conexión · 184 Hay cambios · 185 Límite de solicitudes · 186 Mantenimiento · 187 Sin permiso · 188 Organización no disponible · 189 No disponible · 190 Texto largo · 191 Módulo inactivo · 192 Correo silenciado · 193 Silenciar campana · 194 Seguir solicitud · 195 Restablecer preferencias · 196 Preferencias generales · 197 Segundo objeto · 198 Comunicación obligatoria · 199 Seguimiento sin Automatizaciones · 200 Silenciar opcionales.
- **45 · Asistente.** 201 Referencia ambigua · 202 Sin permiso de edición · 203 Cargando · 204 Sin datos · 205 Sin coincidencias · 206 Error recuperable · 207 Cobertura parcial · 208 Sin conexión · 209 Hay cambios · 210 Límite de solicitudes · 211 Mantenimiento · 212 Sin permiso · 213 Organización no disponible · 214 No disponible · 215 Texto largo · 216 Módulo inactivo · 217 Revisar borrador · 218 Borrador guardado · 219 Revisión desde WhatsApp · 220 Ampliación de público · 221 Autorización vencida · 222 Volver al chat · 223 Segundo segmento autorizado.
- **46 · Mandato de integración.** 224 Credencial revocada · 225 Revocada · 226 Cargando · 227 Sin datos · 228 Sin coincidencias · 229 Error recuperable · 230 Cobertura parcial · 231 Sin conexión · 232 Hay cambios · 233 Límite de solicitudes · 234 Mantenimiento · 235 Sin permiso · 236 Organización no disponible · 237 No disponible · 238 Texto largo · 239 Módulo inactivo · 240 Autorizar mandato · 241 Mandato vigente · 242 Revocar mandato · 243 Solo consulta · 244 Límite inválido · 245 Prueba vencida · 246 Ampliación de alcance.
- **47 · Ejecución EX-240.** 247 Mandato vencido · 248 Solicitud repetida · 249 Cargando · 250 Sin datos · 251 Sin coincidencias · 252 Error recuperable · 253 Cobertura parcial · 254 Sin conexión · 255 Hay cambios · 256 Límite de solicitudes · 257 Mantenimiento · 258 Sin permiso · 259 Organización no disponible · 260 No disponible · 261 Texto largo · 262 Módulo inactivo · 263 Revisión vencida · 264 Solicitud por hecho · 265 Origen retirado · 266 Solicitud modificada · 267 Cupo agotado · 268 Resultado por conciliar · 269 Consulta autorizada · 270 Sin mandato.

## Límites y aceptación pendiente

1. **Canal de la pantalla 44.** El selector opcional ya figura en el lienzo aprobado. Los cuatro contratos de seguimiento de N8 exponen origen, elección, vencimiento y versión, sin codificar el canal. Antes de implementar F6 y B6, cerrar cómo se guarda, se recupera y se restablece por acceso, recurso y canal, también con dos sesiones y un cliente anterior. En AV-08B silenciar el correo de S-082 y recargar. Mantener la campana, S-083 y los obligatorios. Cruzar resumen N1, preferencias por emisor, finalidad y período de N11 y el seguimiento D4 de Soporte. Una versión obsoleta obliga a comparar de nuevo. El prototipo no define el contrato.
2. **Ámbito y retiro.** Probar dos organizaciones, dos empresas y dos accesos de la misma cuenta. Revocar durante la consulta y antes de confirmar. Retirar datos al volver, incluso si la respuesta anterior llega tarde. Repetir con WhatsApp sin Automatizaciones, y con seguimiento propio sin el módulo. La operación de Organización de la 44 es humana. La propuesta personal pertenece al núcleo. No exponer seguimientos personales por MCP.
3. **Tiempo y transporte.** Ensayar 41 y 42 con dos réplicas, cambio de zona, reentrega por RabbitMQ y reinicio. Conservar la identidad del período civil. Verificar la ocurrencia única de las 05:30 UTC y ningún segundo envío. Comprobar reposo sin sondeo SQL. Una simulación no reserva cupo, publica eventos ni avanza el cursor.
4. **Permisos y efectos.** En 36–38 correlacionar el intento por destino con la difusión y el recibo del proveedor. Ensayar baja entre preparación y salida, respuesta duplicada y conciliación tardía. En 45–47 cruzar actor, credencial, mandato, origen, revisión y empresa al descubrir, invocar, repetir y leer. Revocar durante la ejecución. Disputar el último cupo con dos instancias y caída parcial de Redis. Exigir una reserva durable, una ejecución y un costo por efecto, aun después de perder la respuesta.
5. **Presentación.** Revisar cada pareja en las cuatro marcas y el retorno a la referencia NT. Verificar con la aplicación real idioma, lector de pantalla, recorrido de foco, teclado virtual, objetivo táctil, última fila y último error con controles fijos. Las verificaciones en navegador de la maqueta no acreditan accesibilidad completa, persistencia, concurrencia ni comunicación con proveedores.
