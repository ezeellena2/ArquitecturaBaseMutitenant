# Notificaciones N10 a N12 · Modernización V3E

**Estado:** insumo · se retira cuando la aplicación se haya contrastado con las parejas aprobadas y se trasladen los pendientes a sus etapas.

[Plan visual](2026-12-16-modernizacion-visual.md#v3e-aprobada) · [Control de las 61 parejas](2026-12-15-notificaciones-diseno.md) · [Contratos comunes](2026-12-15-notificaciones-contratos.md) · [Pruebas de aceptación](2026-12-15-notificaciones-verificacion.md)

Aprobación visual del 17/12/2026 para 48–61. El Estudio incorpora las [14 parejas](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9d73224b5e68d1e47ff35614c670f85aae7cb7f2/docs/design/estudio/V3E-Notificaciones/README.md) y los recorridos de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9d73224b5e68d1e47ff35614c670f85aae7cb7f2/docs/design/recorridos/v3e-escritorio.json) y [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9d73224b5e68d1e47ff35614c670f85aae7cb7f2/docs/design/recorridos/v3e-telefono.json). Pasos 1–14 para las principales y 15–341 para los casos. Sumá 14 a cada número de caso. [Revisión transversal](2026-12-17-notificaciones-revision-transversal.md). Siguen aprobadas las modernizaciones de [01–14](2026-12-17-notificaciones-n1-n3-diseno.md), [15–35](2026-12-17-notificaciones-n4-n6-diseno.md) y [36–47](2026-12-17-notificaciones-n7-n9-diseno.md). El panel NT conserva las 61 aprobaciones de base. Esta comparación no inicia N0 ni modifica la aplicación.

## Cómo revisar

La comparación abarca los 14 pares vigentes de N10, N11 y N12. La primera alternativa de cada pantalla reproduce el segundo paso de la referencia NT. En los restantes ejemplos, el visor ofrece el original principal para comparar. Se conservan las 224 vistas de referencia de esos dos pasos.

Genérico, Nexobyte, Tower Travel y Del Sud se aplican al mismo caso. Se comparan escritorio de 1440 × 900 y celular de 390 × 844. Revisá el marco, logo y selección de cada marca. En el teléfono comprobá que el contenido pueda desplazarse hasta la última acción. El PDF muestra el encuadre inicial. En el recorrido, la página 4 × (pantalla − 48) + 1 abre el primer diseño de la pantalla. En casos, la página 4 × j − 3 abre el caso j.

Las 14 vistas principales y 327 situaciones adicionales suman 341 estados. Se conservaron los 231 estados de origen y se agregaron 110 ejemplos. Son simulaciones independientes. Algunas transiciones conservan la edición para ilustrar el retorno, como el borrador de 57. Cambiar de escena puede restablecer el ejemplo. Los enlaces a otras áreas terminan en la maqueta. Los datos, límites, certificaciones, precios y fechas son ficticios. No hay llamadas a MCP, bases, proveedores, permisos del sistema operativo, descargas de datos reales ni cambios operativos.

## Tareas y accesos

Los contextos indican el anfitrión o la ruta previstos. La columna de casos usa los números locales de V3E. En el Estudio, el prefijo `M-` identifica la referencia de celular. Las operaciones de Plataforma se revisan con Alicia, las de configuración de Grupo Delta con Noelia, los dispositivos con Lucía y las preferencias con Inés. La banda de 57 vuelve al acceso de Lucía en Grupo Delta. Cada escena usa los permisos propios de su actor.

| Pantalla | Tarea y pareja original | Actor inicial | Contexto | Casos |
| --- | --- | --- | --- | --- |
| 48 · Conexión externa | N10 F1 · `NT-Fuente-Externa` | Noelia Ruiz · Grupo Delta | /automatizaciones/fuentes | 1–21 |
| 49 · Asignación de campos | N10 F2 · `NT-Mapeo` | Noelia Ruiz · Grupo Delta | /automatizaciones/fuentes/{id}/mapeo | 22–42 |
| 50 · Sincronización | N10 F3 · `NT-Sincronizacion` | Noelia Ruiz · Grupo Delta | /automatizaciones/fuentes/{id}/corridas | 43–67 |
| 51 · Entrada de eventos | N10 F4 · `NT-Entrada` | Noelia Ruiz · Grupo Delta | /automatizaciones/entradas/{id} | 68–90 |
| 52 · Catálogo de canales | N11 F1 · `Plat-NT-Canales` | Alicia Pérez · Plataforma | /plataforma/comunicaciones/canales | 91–113 |
| 53 · Canales de la organización | N11 F2 · `NT-Canales` | Noelia Ruiz · Grupo Delta | /automatizaciones/canales | 114–134 |
| 54 · Configurar SMS | N11 F3 · `NT-Canal` | Noelia Ruiz · Grupo Delta | /automatizaciones/canales/{id} | 135–163 |
| 55 · Mis dispositivos | N11 F4 · `NT-Dispositivos` | Lucía Fernández · Personal | /avisos/dispositivos | 164–187 |
| 56 · Orden de canales | N11 F5 · `NT-Preferencia-Canal` | Inés García · Personal | /avisos/canales | 188–210 |
| 57 · Solicitud S-082 | N11 F6 · `NT-Aviso-Interno` | Lucía Fernández · Grupo Delta | Banda en el acceso activo | 211–232 |
| 58 · Resultados | N12 F1 · `NT-Resultados` | Noelia Ruiz · Grupo Delta | /automatizaciones/resultados | 233–258 |
| 59 · Operación de entregas | N12 F2 · `Plat-NT-Operacion` | Alicia Pérez · Plataforma | /plataforma/comunicaciones/operacion | 259–281 |
| 60 · Detalle de ejecución | N12 F3 · `NT-Detalle-Ejecucion` | Noelia Ruiz · Grupo Delta | /automatizaciones/resultados/{id} | 282–304 |
| 61 · Recuperación por fases | N12 F4 · `Plat-NT-Recuperacion` | Alicia Pérez · Plataforma | /plataforma/comunicaciones/recuperacion/{id} | 305–327 |

## N10 · [Fuentes externas](formularios/n10-fuentes-externas.md)

### 48 · Conexión externa

El tipo de conexión abre la tarea. Se muestran titular, empresa, lectura aprobada y versión sin credenciales. La tarjeta de permisos diferencia interacción y automatización. En celular, la selección y el contrato se recorren en ese orden.

- **Acceso y origen.** Organización · automations.sources.manage. Pareja `NT-Fuente-Externa` y `M-NT-Fuente-Externa`. V1E 05/08/10. Para contrastar controles y composición, consultá SettingsPage · FormField.
- **Recorrido.** Alterná MCP saliente, túnel y entrada registrada. Revisá la fuente Agenda externa, el alcance Delta S.A. y el esquema 4. El ensayo usa una muestra ficticia. Con permiso interactivo o certificación pendiente no se habilita el uso automático. Una lectura por túnel depende de la consulta aprobada por Plataforma y de KAN-477.
- **Control al volver.** Solo el conector certificado admite automatización. El ensayo de lectura queda separado.

### 49 · Asignación de campos

Cada asociación conserva nombre, tipo y ejemplo. En el teléfono el valor aparece debajo del control. El panel de primera lectura permite revisar qué ocurre con duplicados, bajas e históricos antes de aceptar.

- **Acceso y origen.** Organización · automations.sources.manage · asignación y línea base humanas. Pareja `NT-Mapeo` y `M-NT-Mapeo`. V1E 04/05/06. Para contrastar controles y composición, consultá FormField · ConfirmDialog.
- **Recorrido.** Revisá código de turno, número de cambio, fecha y estado. Cambiá la fecha por un número y corregí el tipo. Ante coincidencia ambigua, no unir por correo. Tratar texto externo como dato inerte. Confirmá con motivo la línea base sin emitir avisos históricos.
- **Control al volver.** La coincidencia ambigua queda en revisión. La primera lectura conserva la línea base sin emitir.

### 50 · Sincronización

Se priorizan el último lote confirmado, la cobertura y la antigüedad. La cronología móvil no incluye filas del origen. La lectura parcial conserva la última referencia.

- **Acceso y origen.** Organización · automations.sources.manage · control humano. Pareja `NT-Sincronizacion` y `M-NT-Sincronizacion`. V1E 07/08/11. Para contrastar controles y composición, consultá AuditPage · ConfirmDialog.
- **Recorrido.** En el lote 085 hay tres páginas de cuatro y sigue confirmado el 084. Revisá la página faltante y la resincronización antes de retomar. Contrastá corte técnico, cambio de esquema, lectura vencida y vacío válido. Una ausencia no prueba una baja. Una lectura parcial no habilita el avance por sí sola.
- **Control al volver.** Un cambio de esquema suspende la reanudación. Una lectura vacía válida conserva el cursor.

### 51 · Entrada de eventos

La configuración visible identifica sistema, hecho permitido, versión, empresa y mandato. Los descartes se agrupan sin datos de autenticación. El control ficticio se separa de la entrada real.

- **Acceso y origen.** Organización · automations.sources.manage · emisor registrado en otro límite de acceso. Pareja `NT-Entrada` y `M-NT-Entrada`. V1E 06/08/10. Para contrastar controles y composición, consultá FormField · ConfirmDialog.
- **Recorrido.** Probá el turno confirmado de Agenda Delta. Repetí el hecho y comprobá un solo recibo EV-013. Verificá el alta inactiva y la activación con motivo, la rotación sin ampliación de audiencia y la revocación. El 202 de recepción no confirma que haya llegado un aviso.
- **Control al volver.** La recepción repetida conserva un único recibo. La rotación requiere confirmar su alcance.

## N11 · [Canales y dispositivos](formularios/n11-canales.md)

### 52 · Catálogo de canales

Se ven familia, certificación, perfil, entorno y costo. En celular cada fila reúne los atributos del adaptador. Las verificaciones muestran quién puede habilitarlo y bajo qué límite.

- **Acceso y origen.** Plataforma · platform.notifications.read y platform.notifications.manage. Pareja `Plat-NT-Canales` y `M-Plat-NT-Canales`. V1E 03/08/10. Para contrastar controles y composición, consultá PlatformSettingsPage · DataTable.
- **Recorrido.** Buscá SMS y contrastá la evidencia de entrega y rechazo con el chat sin receptor de producción. Una prueba en otro entorno no habilita el perfil. Revisá el máximo y la finalidad antes de habilitar o detener por incidente. Campana, correo y WhatsApp mantienen sus condiciones propias.
- **Control al volver.** La certificación se verifica para la familia elegida. La respuesta pendiente no habilita el canal.

### 53 · Canales de la organización

La lista se limita a los canales disponibles para la organización. Identifica salud, remitente y consumo. El detalle reúne alcance del perfil, ensayo y proveedor de respaldo.

- **Acceso y origen.** Organización · automations.channels.manage. Pareja `NT-Canales` y `M-NT-Canales`. V1E 03/04/08. Para contrastar controles y composición, consultá DataTable · WhatsAppSettingsPage.
- **Recorrido.** Abrí SMS, revisá el remitente Delta y los 72 segmentos. Elegí Mensajes B como respaldo certificado. Compará la suspensión del principal y el remitente sin verificar. No se habilita un reemplazo por el mero hecho de suspender otro proveedor. Las bajas permanecen vigentes.
- **Control al volver.** La suspensión bloquea al proveedor sin activar su reemplazo y conserva las bajas.

### 54 · Configurar SMS

En celular el orden de entrega y los importes anteceden al editor. Hay tres candidatos diferenciados por canal y proveedor. El destino de control se selecciona entre referencias verificadas.

- **Acceso y origen.** Organización · automations.channels.manage · verificación, prueba y activación humanas. Pareja `NT-Canal` y `M-NT-Canal`. V1E 05/07/08. Para contrastar controles y composición, consultá FormField · ConfirmDialog.
- **Recorrido.** Revisá Mensajes A por ARS 35 y Mensajes B por ARS 38 por segmento. El correo de ARS 15 representa otro canal. Son alternativas y no se suman por defecto. Un rechazo confirmado anterior a la aceptación permite evaluar el siguiente candidato autorizado. Aceptación o incertidumbre detienen la cadena. Revisá además webhook firmado y espacio de equipo.
- **Control al volver.** Un resultado incierto impide usar tanto otro proveedor como otro canal. Se conserva el orden y el costo.

### 55 · Mis dispositivos

El equipo actual se distingue de los demás. El permiso contextual explica la finalidad y permite consultar qué se mostraría en la pantalla bloqueada. El visor simula el diálogo sin solicitar permiso al sistema.

- **Acceso y origen.** Acceso propio · instalación del dispositivo y acceso vigentes. Pareja `NT-Dispositivos` y `M-NT-Dispositivos`. V1E 06/08/11. Para contrastar controles y composición, consultá NotificationsPage · ConfirmDialog.
- **Recorrido.** Permití o denegá en el ejemplo. La denegación conserva la bandeja y ofrece ayuda. Desvinculá solo la notebook. Al cerrar sesión o iniciar otro acceso no quedan equipos de la cuenta anterior. El ejemplo móvil no exhibe tokens.
- **Control al volver.** La denegación ofrece ayuda sin insistir con el permiso. Al cerrar sesión no quedan equipos visibles.

### 56 · Orden de canales

El orden se modifica con botones identificados por canal y sentido. Se explican costo y restricciones. En la maqueta se puede comparar el orden inicial con Correo o WhatsApp en otra posición.

- **Acceso y origen.** Acceso propio · emisor, finalidad, período y acceso activo. Pareja `NT-Preferencia-Canal` y `M-NT-Preferencia-Canal`. V1E 02/06/09. Para contrastar controles y composición, consultá NotificationList · FormField.
- **Recorrido.** Subí Correo con el teclado y devolvelo a su lugar. Retirá WhatsApp para Turnos. Cambiá a Bosque y verificá que solo queda Campana en la prioridad del ejemplo. El selector conserva los emisores autorizados para poder volver. Cambiar de acceso descarta la selección anterior. Cruzar el seguimiento de 44 y las bajas de N6.
- **Control al volver.** Al retirar un canal se actualiza el orden. El cambio de emisor descarta las alternativas previas.

### 57 · Solicitud S-082

La banda ocupa espacio dentro del contenido. El formulario queda utilizable y el pie permite guardar el borrador. El ejemplo separa ocultar la banda, consultar el comunicado y registrar recepción.

- **Acceso y origen.** Acceso activo · aviso propio y formulario autorizado. Pareja `NT-Aviso-Interno` y `M-NT-Aviso-Interno`. V1E 02/06/09. Para contrastar controles y composición, consultá NotificationList · DateField · ConfirmDialog.
- **Recorrido.** Cambiale las observaciones a la visita, descartá la banda y comprobá que el texto se conserva. Volvé desde Bandeja y confirmá el acuse en una segunda decisión. Guardar el formulario no acusa recibo. Verificá también la vigencia vencida y la pérdida de acceso.
- **Control al volver.** Descartar conserva el formulario y el comunicado en bandeja. Un acuse obligatorio sigue pendiente.

## N12 · [Resultados y operación](formularios/n12-operacion.md)

### 58 · Resultados

El encabezado identifica el corte. Las barras conservan valores en texto y el denominador para cada comparación. Se separan corte, cobertura, reserva, consumo y vigencia del archivo.

- **Acceso y origen.** Organización · automations.read y automations.export para preparar, consultar y descargar. Pareja `NT-Resultados` y `M-NT-Resultados`. V1E 03/04/10. Para contrastar controles y composición, consultá DataTable · AuditPage.
- **Recorrido.** Filtrá por finalidad y compará el corte comercial con Servicio. Sobre 1.300 evaluados hay 60 excluidos, 1.240 autorizados, 1.180 aceptados, 1.100 entregados y 684 lecturas confirmadas. La entrega sobre aceptados es 93,2 %. No deducir lectura de la entrega. Revisá exportación en preparación, archivo vigente, vencido y revocado, sin descargar datos reales.
- **Control al volver.** Un grupo pequeño oculta cifras y accesos a detalle o exportación. El atraso conserva la fecha de corte.

### 59 · Operación de entregas

El tablero agrega fases, organización habilitada, familia, proveedor, demora, presión y pendientes. La intervención queda separada de la consulta. La confirmación muestra el alcance y exige motivo e identidad reciente.

- **Acceso y origen.** Plataforma · platform.notifications.read y platform.notifications.operate. Pareja `Plat-NT-Operacion` y `M-Plat-NT-Operacion`. V1E 03/07/10. Para contrastar controles y composición, consultá PlatformSettingsPage · DataTable · ConfirmDialog.
- **Recorrido.** Contrastá 19 de 20 conexiones con el escenario de saturación. Los 404 pendientes se distribuyen en 82, 310, 12 y 0. Congelá solo la familia comercial de Grupo Delta y solicitá conciliación. En consulta o con prueba vencida no se confirma el cambio. Los códigos de acceso y las invitaciones siguen operativos.
- **Control al volver.** El operador debe justificar y verificar cambios. Con presión de conexiones la reapertura queda bloqueada.

### 60 · Detalle de ejecución

La cronología relaciona obligación E-418, ejecución EX-240, intento y evidencia. En celular se recorre por hora. La demora observada se compara con los dos minutos previstos.

- **Acceso y origen.** Organización · automations.read y autorización independiente para abrir el origen. Pareja `NT-Detalle-Ejecucion` y `M-NT-Detalle-Ejecucion`. V1E 04/07/11. Para contrastar controles y composición, consultá AuditPage · NotificationList.
- **Recorrido.** Comprobá el estado incierto a las 10:14 y la evidencia tardía a las 10:21. El historial mantiene ambos hitos. La lectura requiere otra señal. Sin permiso del origen no se muestra S-082 ni se ofrece abrirlo. Una repetición del recibo no crea otro intento ni cargo.
- **Control al volver.** El recibo se agrega a la cronología sin borrar la incertidumbre ni dar por leído el mensaje.

### 61 · Recuperación por fases

Se ordenan aislamiento, supresiones, conciliación y apertura. La ficha reúne responsable, posición, linaje, generación y tramo. En el teléfono la revisión de alcance precede a la confirmación.

- **Acceso y origen.** Plataforma · platform.notifications.operate · comprobación reciente. Pareja `Plat-NT-Recuperacion` y `M-Plat-NT-Recuperacion`. V1E 06/07/12. Para contrastar controles y composición, consultá AuditPage · ConfirmDialog.
- **Recorrido.** Partí del incidente INC-018 y el lote 084. Comprobá 42 supresiones y el cambio de origen 07 a destino 08. Solo el 085 puede habilitarse con evidencia completa. Repetir la orden deja cerrado el 086. Probá bajas pendientes, cola vacía, intento incierto, generación obsoleta y autorización vencida. El panel no ejecuta restauraciones.
- **Control al volver.** Si falta evidencia, las verificaciones permanecen pendientes y no se ofrece abrir el lote siguiente.

## Índice de situaciones

Abrí el [Estudio de escritorio](http://127.0.0.1:4202/?tablero=V3E-Conexion&marca=generico) o [de celular](http://127.0.0.1:4202/?tablero=M-V3E-Conexion&marca=generico). Podés comparar con V3E.html. En el recorrido impreso, la guía del paquete enlaza cada situación con su página inicial y su escena interactiva.

- **48 · Conexión externa.** 1 Falta certificación · 2 Cargando · 3 Sin datos · 4 Sin coincidencias · 5 Error recuperable · 6 Cobertura parcial · 7 Sin conexión · 8 Hay cambios · 9 Límite de solicitudes · 10 Mantenimiento · 11 Sin permiso · 12 Organización no disponible · 13 No disponible · 14 Texto largo · 15 Módulo inactivo · 16 Lectura por túnel · 17 Ensayo de lectura · 18 Solo uso interactivo · 19 Revisar autorización · 20 Conexión autorizada · 21 Permiso retirado.
- **49 · Asignación de campos.** 22 Referencia ambigua · 23 Cargando · 24 Sin datos · 25 Sin coincidencias · 26 Error recuperable · 27 Cobertura parcial · 28 Sin conexión · 29 Hay cambios · 30 Límite de solicitudes · 31 Mantenimiento · 32 Sin permiso · 33 Organización no disponible · 34 No disponible · 35 Texto largo · 36 Módulo inactivo · 37 Ejemplo ficticio · 38 Tipo incompatible · 39 Texto externo · 40 Revisar línea base · 41 Línea base aceptada · 42 Revisión ya registrada.
- **50 · Sincronización.** 43 Cambió el esquema · 44 Vacío válido · 45 Lectura atrasada · 46 Cargando · 47 Sin datos · 48 Sin coincidencias · 49 Error recuperable · 50 Cobertura parcial · 51 Sin conexión · 52 Hay cambios · 53 Límite de solicitudes · 54 Mantenimiento · 55 Sin permiso · 56 Organización no disponible · 57 No disponible · 58 Texto largo · 59 Módulo inactivo · 60 Página incompleta · 61 Congelar lectura · 62 Lectura congelada · 63 Nueva línea base · 64 Cobertura recuperada · 65 Revisar reanudación · 66 Lectura reanudada · 67 Corte de conexión.
- **51 · Entrada de eventos.** 68 Hecho repetido · 69 Cargando · 70 Sin datos · 71 Sin coincidencias · 72 Error recuperable · 73 Cobertura parcial · 74 Sin conexión · 75 Hay cambios · 76 Límite de solicitudes · 77 Mantenimiento · 78 Sin permiso · 79 Organización no disponible · 80 No disponible · 81 Texto largo · 82 Módulo inactivo · 83 Recepción de prueba · 84 Revisar rotación · 85 Referencia actualizada · 86 Revocar entrada · 87 Entrada revocada · 88 Empresa fuera de alcance · 89 Alta inactiva · 90 Revisar alta.
- **52 · Catálogo de canales.** 91 Certificación pendiente · 92 Incidente · 93 Cargando · 94 Sin datos · 95 Sin coincidencias · 96 Error recuperable · 97 Cobertura parcial · 98 Sin conexión · 99 Hay cambios · 100 Límite de solicitudes · 101 Mantenimiento · 102 Sin permiso · 103 Organización no disponible · 104 No disponible · 105 Texto largo · 106 Filtros del catálogo · 107 Evidencia de SMS · 108 Habilitar SMS · 109 Canal habilitado · 110 Desactivar por incidente · 111 Canal suspendido · 112 Entorno de prueba · 113 Chat sin receptor.
- **53 · Canales de la organización.** 114 Proveedor suspendido · 115 Cargando · 116 Sin datos · 117 Sin coincidencias · 118 Error recuperable · 119 Cobertura parcial · 120 Sin conexión · 121 Hay cambios · 122 Límite de solicitudes · 123 Mantenimiento · 124 Sin permiso · 125 Organización no disponible · 126 No disponible · 127 Texto largo · 128 Módulo inactivo · 129 Filtrar canales · 130 Salud y consumo · 131 Suspender proveedor · 132 Proveedor alternativo · 133 Alternativa configurada · 134 Remitente pendiente.
- **54 · Configurar SMS.** 135 Resultado incierto · 136 Destino no verificado · 137 Cargando · 138 Sin datos · 139 Sin coincidencias · 140 Error recuperable · 141 Cobertura parcial · 142 Sin conexión · 143 Hay cambios · 144 Límite de solicitudes · 145 Mantenimiento · 146 Sin permiso · 147 Organización no disponible · 148 No disponible · 149 Texto largo · 150 Módulo inactivo · 151 Proveedor principal · 152 Segundo proveedor · 153 Canal alternativo · 154 Ensayo controlado · 155 Prueba admitida · 156 Destino comprobado · 157 Cambios guardados · 158 Rechazo confirmado · 159 Aceptación del proveedor · 160 Espacio de equipo · 161 Webhook firmado · 162 Confirmar activación · 163 Perfil activo.
- **55 · Mis dispositivos.** 164 Permiso bloqueado · 165 Permiso denegado · 166 Cargando · 167 Sin datos · 168 Sin coincidencias · 169 Error recuperable · 170 Cobertura parcial · 171 Sin conexión · 172 Hay cambios · 173 Límite de solicitudes · 174 Mantenimiento · 175 Sin permiso · 176 Organización no disponible · 177 No disponible · 178 Texto largo · 179 Sesión cerrada · 180 Permiso contextual · 181 Instalación registrada · 182 Teléfono vinculado · 183 Desvincular equipo · 184 Equipo desvinculado · 185 Recuperar el permiso · 186 Pantalla bloqueada · 187 Otra cuenta.
- **56 · Orden de canales.** 188 Canal retirado · 189 Cargando · 190 Sin datos · 191 Sin coincidencias · 192 Error recuperable · 193 Cobertura parcial · 194 Sin conexión · 195 Hay cambios · 196 Límite de solicitudes · 197 Mantenimiento · 198 Sin permiso · 199 Organización no disponible · 200 No disponible · 201 Texto largo · 202 Bosque · 203 Orden actualizado · 204 WhatsApp en segundo lugar · 205 Retirar WhatsApp · 206 Preferencias guardadas · 207 Prioridad guardada · 208 Otra finalidad · 209 Otro acceso · 210 Canal no autorizado.
- **57 · Solicitud S-082.** 211 Banda descartada · 212 Acuse obligatorio · 213 Cargando · 214 Sin datos · 215 Sin coincidencias · 216 Error recuperable · 217 Cobertura parcial · 218 Sin conexión · 219 Hay cambios · 220 Límite de solicitudes · 221 Mantenimiento · 222 Sin permiso · 223 Organización no disponible · 224 No disponible · 225 Texto largo · 226 Módulo inactivo · 227 Comunicado completo · 228 Confirmar acuse · 229 Acuse registrado · 230 Aviso vencido · 231 Borrador guardado · 232 Volver a la bandeja.
- **58 · Resultados.** 233 Atraso de datos · 234 Grupo pequeño · 235 Cargando · 236 Sin datos · 237 Sin coincidencias · 238 Error recuperable · 239 Cobertura parcial · 240 Sin conexión · 241 Hay cambios · 242 Límite de solicitudes · 243 Mantenimiento · 244 Sin permiso · 245 Organización no disponible · 246 No disponible · 247 Texto largo · 248 Módulo inactivo · 249 Filtros del corte · 250 Preparar exportación · 251 Exportación en preparación · 252 Archivo disponible · 253 Exportación vencida · 254 Acceso al archivo retirado · 255 Costos por moneda · 256 Sin denominador · 257 Cruce protegido · 258 Solo servicio.
- **59 · Operación de entregas.** 259 Presión de conexiones · 260 Cargando · 261 Sin datos · 262 Sin coincidencias · 263 Error recuperable · 264 Cobertura parcial · 265 Sin conexión · 266 Hay cambios · 267 Límite de solicitudes · 268 Mantenimiento · 269 Sin permiso · 270 Organización no disponible · 271 No disponible · 272 Texto largo · 273 Filtros de operación · 274 Fase de entrega · 275 Congelar familia · 276 Admisiones congeladas · 277 Solicitar conciliación · 278 Conciliación pendiente · 279 Revisar reapertura · 280 Verificación vencida · 281 Operación en consulta.
- **60 · Detalle de ejecución.** 282 Evidencia tardía · 283 Pendiente de recibo · 284 Cargando · 285 Sin datos · 286 Sin coincidencias · 287 Error recuperable · 288 Cobertura parcial · 289 Sin conexión · 290 Hay cambios · 291 Límite de solicitudes · 292 Mantenimiento · 293 Sin permiso · 294 Organización no disponible · 295 No disponible · 296 Texto largo · 297 Módulo inactivo · 298 Permiso de origen retirado · 299 Evidencia del proveedor · 300 Lectura confirmada · 301 Sin señal concluyente · 302 Referencia retirada · 303 Cancelación previa · 304 Evidencia repetida.
- **61 · Recuperación por fases.** 305 Falta evidencia · 306 Tramo habilitado · 307 Cargando · 308 Sin datos · 309 Sin coincidencias · 310 Error recuperable · 311 Cobertura parcial · 312 Sin conexión · 313 Hay cambios · 314 Límite de solicitudes · 315 Mantenimiento · 316 Sin permiso · 317 Organización no disponible · 318 No disponible · 319 Texto largo · 320 Revisar controles · 321 Autorizar tramo · 322 Generación obsoleta · 323 Intentos inciertos · 324 Bajas sin conciliar · 325 Cola vacía · 326 Orden repetida · 327 Identidad vencida.

## Límites y aceptación pendiente

1. **Origen y mandato.** Comprobar una herramienta MCP retirada después de abrir 48, un túnel de otra empresa y una fuente que cambió de esquema. Revalidar en lectura, reintento y admisión. Una instrucción devuelta por el origen no puede iniciar otra llamada. El asistente puede preparar borradores permitidos. La asignación, la línea base y las acciones de control conservan intervención humana. Los hechos externos nunca amplían la audiencia por sí solos.
2. **Posición y duplicados.** Dos réplicas deben disputar el mismo lote sin avanzar dos veces. Repetir la última página, interrumpir la siguiente y variar la revisión. Comprobar posición y hechos en una misma confirmación durable, reanudación desde el último punto seguro, ningún envío histórico y bajas solo con evidencia suficiente. Probar recepción repetida, firma inválida, referencia rotada y revocación durante el intento. La prueba ficticia no consume el identificador real.
3. **Múltiples destinos.** Separar entregas independientes por destinatario y canal de la cadena de alternativas de una entrega. Revalidar permisos, finalidad, autorización, límite y costo antes de cada salida. En 54 probar rechazo anterior a aceptación, aceptación sin lectura, incertidumbre y suspensión por política. Solo el primer caso permite considerar un candidato siguiente autorizado por la revisión. No equiparar falta de acuse con fallo de transporte. Cada efecto aceptado conserva un solo costo.
4. **Dispositivos y preferencias.** En dos cuentas, cerrar sesión con el dispositivo desconectado, recuperar conexión e intentar abrir una señal vieja. Comprobar contenido mínimo en bloqueo y retiro de asociación. Probar baja en N6, seguimiento por objeto de N8 y dos modificaciones concurrentes de 56 con distinto emisor, acceso, finalidad o período. Para 57, verificar foco, descarte y acuse en pestañas separadas sin duplicar el efecto ni perder el formulario.
5. **Resultados y archivos.** Aplicar la misma supresión de grupos identificables en pantalla, cruces, descargas, reportes del Asistente y consultas externas. Retirar el permiso después de preparar el archivo y antes de descargar. Probar vigencia, moneda, zona, denominador cero, datos parciales y evidencia tardía. Para 59 y 60 comprobar que no se puede reconstruir contenido privado ni volver al origen con permiso vencido.
6. **Operación y recuperación.** Con dos réplicas, repetir una orden y cambiar alcance o generación durante la confirmación. La segunda orden idéntica no abre el lote posterior. La obsoleta exige releer. Con RabbitMQ vacío después de confirmar publicación y antes del acuse del consumidor, identificar por familia qué contratos recupera la herramienta existente y cuáles requieren recuperación específica. Reconstruir lo pendiente por identidad durable, conciliar lo incierto y mantener la pausa si falta evidencia. Comprobar que no haya envío ni cargo duplicado, que Identidad conserve su capacidad y que el sistema vuelva al reposo sin sondeo SQL.
7. **Presentación y acceso real.** Verificar adaptación, contraste, traducción, retorno de foco, lector de pantalla, teclado virtual y controles táctiles en equipos físicos. Confirmar permisos por operación y familia. El visor no certifica adaptadores, restauraciones, orden real de eventos ni accesibilidad de una implementación futura.
