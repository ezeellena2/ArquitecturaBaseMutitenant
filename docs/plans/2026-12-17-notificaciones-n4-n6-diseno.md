# Notificaciones N4 a N6 · Modernización V3C

**Estado:** insumo · se retira cuando las etapas incorporen las decisiones y las verificaciones de aplicación.

[Plan visual](2026-12-16-modernizacion-visual.md#v3c-aprobada) · [Control de las 61 parejas](2026-12-15-notificaciones-diseno.md) · [Contrato común](2026-12-15-notificaciones-contratos.md) · [Verificación funcional](2026-12-15-notificaciones-verificacion.md)

Aprobación visual del 17/12/2026 para 15–35. El Estudio incorpora las [21 parejas aprobadas](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2fbb7b6065d546d8952217965c9a2be0b0ae2e56/docs/design/estudio/V3C-Notificaciones/README.md) y los recorridos de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2fbb7b6065d546d8952217965c9a2be0b0ae2e56/docs/design/recorridos/v3c-escritorio.json) y [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2fbb7b6065d546d8952217965c9a2be0b0ae2e56/docs/design/recorridos/v3c-telefono.json). En ambos, los pasos 1–21 siguen el orden de las pantallas y los pasos 22–475 corresponden a los casos adicionales. Sumá 21 al número de caso de esta guía. Abrí el [Estudio de escritorio](http://127.0.0.1:4202/?tablero=V3C-Politicas&marca=generico) o [de celular](http://127.0.0.1:4202/?tablero=M-V3C-Politicas&marca=generico). Se conserva la aprobación funcional de las 61 parejas y la renovación aprobada de 01–14 en [V3B](2026-12-17-notificaciones-n1-n3-diseno.md). Las fuentes NT y Plat-NT quedan para comparación y trazabilidad. Se aprobaron las variantes en Genérico, Nexobyte, Tower Travel y Del Sud. La decisión no cambia las dependencias de N0, los permisos o los contratos.

## Cómo revisar

El visor local V3C.html incluye 21 pantallas y 454 situaciones adicionales. Son 341 combinaciones de pantalla y estado presentes en los antecedentes, más 134 ejemplos para recorrer decisiones. Las marcas y los dispositivos se aplican al mismo ejemplo.

- En la comparación de 21 páginas, cada lámina reúne las cuatro marcas y ambos tamaños. En el recorrido de 84 páginas, la pantalla n comienza en la página 4 × (n − 15) + 1. En el PDF de casos, el caso j comienza en la página 4 × j − 3. Las láminas representan el encuadre inicial. El visor permite desplazarse dentro del lienzo y abrir sus controles.
- En cada pantalla, compará la vista inicial y la primera alternativa con los dos pasos de su recorrido NT original. Las restantes alternativas se contrastan con el original principal. Los números de caso son locales a esta propuesta y permanecen separados de los identificadores del panel NT.
- Las elecciones son simulaciones independientes. Cambiar de vista puede restablecer el ejemplo. Los estados de aprobación, códigos, presupuestos, fechas y direcciones son ficticios. Las referencias a otras áreas terminan en el visor. No hay envíos, llamadas a proveedores, archivos reales, cargos ni cambios de acceso.
- En celular, el pie mantiene visibles las acciones y, cuando corresponde, el alcance y el importe. Los filtros largos y el desafío de verificación disponen del alto completo. Revisar la última fila y cada acción con teclado virtual. En escritorio, mantener comparables los valores por columna y alinear los campos relacionados.

## Fuentes y acceso

Cada ID tiene su par con prefijo `M-`. La etapa y el número F identifican la tarea en la spec. P corresponde a Plataforma, B al acceso de Organización y B+ requiere además el módulo activo. Personal y el enlace público se evalúan por separado. El rol de ejemplo nunca sustituye al permiso.

| Pantalla | Tarea y pareja original | Acceso inicial | Contexto | Casos |
| --- | --- | --- | --- | --- |
| 15 · Controles por riesgo | N4 F1 · `Plat-NT-Politicas` | Alicia Pérez · Plataforma | `/plataforma/comunicaciones/politicas` | 1–21 |
| 16 · Mínimo heredado | N4 F2 · `NT-Politicas` | Noelia Ruiz · Grupo Delta | `/automatizaciones/politicas` | 22–40 |
| 17 · Biblioteca de Organización | N4 F3 · `NT-Plantillas` | Noelia Ruiz · Grupo Delta | `/automatizaciones/plantillas` | 41–63 |
| 18 · Editor y vista previa | N4 F4 · `NT-Plantilla` | Noelia Ruiz · Grupo Delta | `/automatizaciones/plantillas/{id}` | 64–86 |
| 19 · Contenido de Plataforma | N4 F5 · `Plat-NT-Plantillas` | Alicia Pérez · Plataforma | `/plataforma/comunicaciones/plantillas` | 87–105 |
| 20 · Decisión de Organización | N4 F6 · `NT-Aprobaciones` | Daniel Soto · Grupo Delta | `/automatizaciones/aprobaciones` | 106–130 |
| 21 · Decisión de Plataforma | N4 F7 · `Plat-NT-Aprobaciones` | Alicia Pérez · Plataforma | `/plataforma/comunicaciones/aprobaciones` | 131–152 |
| 22 · Ensayo | N4 F8 · `NT-Ensayo` | Noelia Ruiz · Grupo Delta | `/automatizaciones/ensayos/{id}` | 153–171 |
| 23 · Comunicados institucionales | N5 F1 · `Plat-NT-Comunicados` | Alicia Pérez · Plataforma | `/plataforma/comunicaciones` | 172–193 |
| 24 · Preparar un comunicado | N5 F2 · `Plat-NT-Editor` | Alicia Pérez · Plataforma | `/plataforma/comunicaciones/{id}` | 194–215 |
| 25 · Cobertura institucional | N5 F3 · `Plat-NT-Resultado` | Alicia Pérez · Plataforma | `/plataforma/comunicaciones/{id}/cobertura` | 216–235 |
| 26 · Responsables por tema | N5 F4 · `NT-Responsables` | Noelia Ruiz · Grupo Delta | `/comunicados/responsables` | 236–259 |
| 27 · Leer y acusar recibo | N5 F5 · `NT-Comunicado-Lectura` | Lucía Fernández · Grupo Delta | `/comunicados/{id}` | 260–279 |
| 28 · Preparar público | N6 F1 · `NT-Publicos` | Noelia Ruiz · Grupo Delta | `/automatizaciones/publicos` | 280–301 |
| 29 · Preparar campaña | N6 F2 · `NT-Campana` | Noelia Ruiz · Grupo Delta | `/automatizaciones/campanas/{id}` | 302–326 |
| 30 · Revisar y controlar | N6 F3 · `NT-Campana-Revision` | Noelia Ruiz · Grupo Delta | `/automatizaciones/campanas/{id}/revision` | 327–354 |
| 31 · Consentimientos | N6 F4 · `NT-Consentimientos` | Noelia Ruiz · Grupo Delta | `/comunicados/consentimientos` | 355–376 |
| 32 · Importar con evidencia | N6 F5 · `NT-Importacion` | Noelia Ruiz · Grupo Delta | `/automatizaciones/importaciones/{id}` | 377–400 |
| 33 · Preferencias personales | N6 F6 · `NT-Suscripciones-Organizaciones` | Inés García · Personal | `/cuenta/suscripciones` | 401–422 |
| 34 · Baja sin sesión | N6 F7 · `NT-Baja` | Contacto externo · Grupo Delta | `/avisos/gestionar` | 423–432 |
| 35 · Remitente comercial | N6 F8 · `NT-Dominio` | Noelia Ruiz · Grupo Delta | `/automatizaciones/remitentes` | 433–454 |

### Reutilización y permisos

Las piezas citadas son referencias de implementación existentes en el front. La renovación utiliza el marco de V3B, los filtros de V2A y los patrones de V3A para contactos, importación y seguimiento. `PlatformSettingsPage` pertenece a Configuración de Plataforma. `SettingsPage` aporta estructura de configuración, `TemplatesPage` y `BroadcastsPage` son antecedentes de WhatsApp y `PlatformTemplatesPage` es un antecedente de Formularios. El resto se coteja con `src/shared/ui`. Los números V1E remiten a la biblioteca del Estudio.

| Pantalla | Acceso y tarea | V1E | Pieza para contrastar |
| --- | --- | --- | --- |
| 15 | P · leer, gestionar y aplicar | 03/05/06 | PlatformSettingsPage · FormField |
| 16 | B+ · leer, gestionar y aplicar | 04/05 | SettingsPage · DetailGrid |
| 17 | B+ · leer y gestionar | 03/04 | TemplatesPage · DataTable |
| 18 | B+ · leer y gestionar | 05/09 | TemplatesPage · FormField |
| 19 | P · leer y gestionar | 05/09 | PlatformTemplatesPage · tabs |
| 20 | B+ · presentar y aprobar | 06/10 | ConfirmDialog · DetailGrid |
| 21 | P · presentar y aprobar | 06/10 | PlatformSettingsPage · ConfirmDialog |
| 22 | B+ · gestionar | 07/09 | NewBroadcastPage · DateField |
| 23 | P · leer y gestionar | 03/07 | BroadcastsPage · CursorTable |
| 24 | P · gestionar y presentar | 05/06/09 | NewBroadcastPage · DateField |
| 25 | P · leer | 03/07 | BroadcastsPage · StatusDot |
| 26 | B · responsables | 05/08 | SettingsPage · FormField |
| 27 | B · recibir y acusar | 07/10 | DetailGrid · ConfirmDialog |
| 28 | B+ · campañas | 03/05 | NewBroadcastPage · DateField |
| 29 | B+ · campañas | 05/09 | NewBroadcastPage · tabs |
| 30 | B+ · campañas y aprobación N4 | 06/07/10 | BroadcastsPage · ConfirmDialog |
| 31 | B · gestionar consentimiento, B+ para importar | 03/10 | DataTable · ConfirmDialog |
| 32 | B+ · importar | 05/07 | EditableTable · FormField |
| 33 | Personal · titular | 06/09 | SettingsPage · ConfirmDialog |
| 34 | Público · referencia opaca | 06/09 | ConfirmDialog · StatusDot |
| 35 | B+ · canales | 08/09 | SettingsPage · DetailGrid |

- **Plataforma.** Separar consulta, preparación y decisión con `platform.notifications.read`, `platform.notifications.manage` y `platform.notifications.approve`. Exigir identidad reciente según la operación. Revisar en 21 la identidad del solicitante y el retiro de permiso.
- **Organización.** Diferenciar `automations.read`, `automations.manage` y `automations.approve`. En 26 exigir `notifications.responsibles.manage`. En 27 separar `notifications.receive` de `notifications.ack`. Mantener la gestión institucional disponible sin suscripción comercial.
- **Campañas.** En 28–30 usar `automations.campaigns.manage` y el circuito de aprobación N4. En 31 usar `notifications.consents.manage`, en 32 `automations.consents.manage` y en 35 `automations.channels.manage`. La baja se conserva al retirar el módulo. Un contacto importado sin evidencia queda excluido.
- **Titular y acceso público.** En 33 las autorizaciones pertenecen únicamente al titular y emisor seleccionados. En 34 la prueba opaca habilita solo la acción acotada. No presentar personas, direcciones, referencias privadas, menús de operador o una organización activa de la sesión.
- **Asistente e integraciones.** Las muestras de revisión representan decisiones humanas. Un borrador generado por un agente o una integración conserva autoría, permisos y alcance. Una ampliación de audiencia exige volver a una persona. No se introduce una vía de aprobación por MCP.

## N4 · [Políticas, plantillas y aprobaciones](formularios/n4-politicas.md)

### 15 · Controles por riesgo

El resumen de alcance y mínimo antecede a la edición. Los tramos comparten una unidad y la vigencia incluye la fecha de entrada.

- **Recorrido.** Elegí riesgo, canal y tramo. Revisá a cuántas organizaciones afectará el mínimo.
- **Contraste.** Probá 4.900 y 5.100 como inicio después del tramo que termina en 5.000. Revisá el solapamiento y el hueco. Pedí una simulación de impacto antes de publicar. Exigir motivo, identidad reciente y aprobación vigente. Una modificación nunca rebaja su propio control.
- **Segundo paso del antecedente.** Tramos superpuestos. En móvil mostrar primero el valor efectivo. Rechazar huecos, solapamientos ambiguos y cambios sin motivo. Publicación concurrente fuerza comparación.


### 16 · Mínimo heredado

Cada límite se compara con el valor solicitado y el efectivo. En teléfono se conserva la unidad al apilar la comparación.

- **Recorrido.** Compará el piso de Plataforma con el control local y el valor que se aplicará.
- **Contraste.** Subí el tope a 30.000 frente a 25.000 y comprobá el bloqueo. Ante una reducción global a 10.000 el valor efectivo baja aunque se hubieran solicitado 12.000. Restaurar un límite no reactiva reglas detenidas.
- **Segundo paso del antecedente.** Nuevo máximo de Plataforma. En móvil apilar los tres valores con rótulo. Una reducción de Plataforma muestra qué se detuvo sin reactivar lo anterior.


### 17 · Biblioteca de Organización

Idioma, finalidad, canal y revisión publicada permanecen visibles. Duplicar abre un borrador sin las aprobaciones anteriores.

- **Recorrido.** Ubicá la plantilla de turnos y contrastá la versión publicada con el borrador.
- **Contraste.** Filtrá por idioma y estado. Compará dos versiones, revisá la dependencia de Cambio de horario e intentá retirar una versión libre. Solo consulta conserva el acceso de lectura sin controles de edición.
- **Segundo paso del antecedente.** En uso. En teléfono mantener idioma y revisión. No permitir borrar una revisión usada. Sin permiso de edición conservar lectura cuando corresponda.


### 18 · Editor y vista previa

El cliente elige el idioma inicial. El teléfono alterna edición y vista previa con el mismo borrador. La alternativa por canal es explícita.

- **Recorrido.** Revisá la sustitución de campos en la vista previa antes de pedir aprobación.
- **Contraste.** Escribí el asunto y probá los campos de fecha y hora con datos ficticios. Retirá un campo o exigí una variante inexistente. Bloquear publicación hasta corregirla. No imponer una traducción al cliente.
- **Segundo paso del antecedente.** Campo retirado. En móvil alternar edición y vista previa sin perder el texto. Campo retirado invalida la publicación. Sin variante requerida no emitir. No exigir dos traducciones al cliente.


### 19 · Contenido de Plataforma

Dos idiomas en un editor. Las diferencias de variables se ven junto a la revisión y la acción interna.

- **Recorrido.** Compará asunto, variables y destino de la comunicación de servicio por revisión.
- **Contraste.** Quitá la hora de la variante inglesa. Bloquear la revisión y señalar el campo faltante. Comprobar el destino y la paridad de ambas variantes antes de aprobar. Las plantillas de identidad quedan reservadas.
- **Segundo paso del antecedente.** Falta una variable. En teléfono señalar idioma faltante sin duplicar formularios. Una categoría de identidad reservada no se ofrece en promociones. Falta de paridad bloquea publicación.


### 20 · Decisión de Organización

El pie mantiene el alcance y el costo mientras se comparan las diferencias. Se distingue la autoría de la identidad que decide.

- **Recorrido.** Contrastá destinatarios, presupuesto y vigencia con lo aprobado y comprobá quién preparó el cambio.
- **Contraste.** Compará la confirmación propia reforzada con la aprobación por otra persona. Si Noelia preparó el contenido y hace falta independencia, Daniel puede revisarlo. Revalidar si cambia el presupuesto, vence la prueba o hay otra decisión.
- **Segundo paso del antecedente.** Mismo autor. Mostrar si se necesita prueba reciente, si es el mismo autor o si venció la revisión. En móvil fijar el resumen de costo antes de confirmar, sin ocultar diferencias.


### 21 · Decisión de Plataforma

Cola institucional con autor, revisión, alcance y costo. La identidad del operador decide la disponibilidad de acciones.

- **Recorrido.** Revisá alcance, solicitante y política del comunicado antes de decidir.
- **Contraste.** Contrastá el caso de Diego como autor con Alicia como revisora. Una prueba ausente requiere verificación. Revocar el permiso debe cerrar el detalle y retirar la cola antes de decidir.
- **Segundo paso del antecedente.** Identidad sin verificar. En móvil explicar el bloqueo de identidad. Si se retira el permiso antes de aceptar, cerrar el detalle y no modificar la aprobación.


### 22 · Ensayo

El aviso de ensayo acompaña el escenario, el reloj y la cronología de salida. Todas las identidades de prueba son ficticias.

- **Recorrido.** Probá el caso ficticio y seguí la decisión por canal sin consumir crédito.
- **Contraste.** Compará una autorización válida, una baja y el silencio nocturno. Sin adaptador de ensayo no se genera un resultado exitoso. Salir nunca produce un envío ni reserva saldo.
- **Segundo paso del antecedente.** Sin simulador. En teléfono conservar la advertencia en cada paso. Un adaptador sin soporte de ensayo bloquea el escenario. Salir nunca convierte el ensayo en envío.

## N5 · [Comunicados institucionales](formularios/n5-plataforma.md)

### 23 · Comunicados institucionales

Se distinguen preparación, borrador, publicación y resolución. El estado de cobertura se mantiene junto al plazo de acuse.

- **Recorrido.** Filtrá por tema o severidad. Distinguí la preparación del comunicado de su publicación.
- **Contraste.** Consultá Mantenimiento y la incidencia de correo. Publicá una actualización de ejemplo y revisá el cierre. Un operador de consulta conserva los resultados. La resolución suprime los recordatorios posteriores.
- **Segundo paso del antecedente.** En preparación. En móvil mostrar estado y cobertura. Señalar destinatarios todavía en preparación. Un operador de lectura no recibe acciones de cambio.


### 24 · Preparar un comunicado

La selección se separa del resumen. El texto, período, severidad y destinos se revisan antes de elevar el comunicado.

- **Recorrido.** Revisá ambos idiomas, las organizaciones incluidas y el plazo para acusar recepción.
- **Contraste.** Compará ambos idiomas y prepará un corte con 126 incluidas y nueve exclusiones. Cambiar texto, severidad, plazo o conjunto obliga a recalcular. Sin destino habilitado se corrige el alcance, sin sumar miembros por defecto.
- **Segundo paso del antecedente.** Sin destino válido. En teléfono dividir selección y revisión. Un cambio de corte, contenido o severidad invalida confirmación. Sin destino válido ofrecer corregir y nunca elegir otros miembros.


### 25 · Cobertura institucional

El objetivo se distribuye por motivo y el acuse se mide dentro de las alcanzadas. La línea temporal usa datos de organización.

- **Recorrido.** Contrastá las organizaciones alcanzadas con las que confirmaron y las que quedaron afuera.
- **Contraste.** Verificá que 108 alcanzadas, ocho sin canal, cuatro omitidas y seis en preparación suman 126. Hay 84 acuses y 24 pendientes entre las alcanzadas. Filtrá y abrí una organización sin datos de personas ni direcciones.
- **Segundo paso del antecedente.** Cobertura incompleta. En teléfono ofrecer detalle de organización sin personas, contenido privado ni direcciones. Mostrar cobertura parcial mientras haya bases en mantenimiento.


### 26 · Responsables por tema

El canal institucional se verifica en una pantalla propia en celular. Los permisos y el rol se comprueban para el tema activo.

- **Recorrido.** Elegí responsable por tema y verificá el canal institucional antes de activarlo.
- **Contraste.** Reemplazá una dirección y contrastá el código vencido con el reenvío limitado. La dirección anterior pierde vigencia de inmediato. La gestión institucional sigue disponible sin el módulo comercial.
- **Segundo paso del antecedente.** Dirección reemplazada. En teléfono desafío en pantalla propia con reenvío limitado. Cambiar dirección invalida la anterior. Sin suscripción comercial se mantiene la gestión.


### 27 · Leer y acusar recibo

El mensaje más reciente se lee antes de las fechas. El acuse explícito identifica a Grupo Delta y mantiene el historial.

- **Recorrido.** Leé la actualización y revisá la vigencia antes de confirmar en nombre de la organización.
- **Contraste.** Lucía abre el comunicado, comprueba que falta el acuse y confirma por su organización. Noelia encuentra la hora del primer acuse. Retirar al responsable impide abrir nuevamente el detalle.
- **Segundo paso del antecedente.** Acuse registrado. En móvil ver la última actualización primero. Distinguir lectura personal de acuse institucional. Un segundo responsable ve el acuse ya registrado y la hora.

## N6 · [Clientes, consentimientos y campañas](formularios/n6-clientes.md)

### 28 · Preparar público

Condiciones tipadas con origen autorizado. El resumen muestra cantidades y motivos sin exponer nombres. El corte tiene avance propio.

- **Recorrido.** Definí el segmento y compará la estimación con el corte después de las exclusiones.
- **Contraste.** De 1.300 candidatos se excluyen 32 retiros, 18 sin evidencia y diez duplicados. Solo los 1.240 restantes son elegibles. Cambiar el origen invalida la estimación. Guardar el segmento conserva criterios, sin autorizar el envío.
- **Segundo paso del antecedente.** Cambió la fuente. En móvil condiciones verticales y resumen sin listado nominal. Un origen cambiado requiere recalcular. Una estimación no autoriza el envío.


### 29 · Preparar campaña

Se separan contenido y programación. El pie conserva audiencia y costo. El ensayo simulado y la prueba con costo se distinguen por destino y efecto.

- **Recorrido.** Revisá remitente, finalidad, público, programación y costo antes de pasar a la revisión.
- **Contraste.** Compará ARS 15 por cada uno de 1.240 destinos con un máximo de ARS 18.600. Un presupuesto menor, un corte incompleto o un remitente pendiente bloquean la revisión. La prueba real requiere un único control propio verificado.
- **Segundo paso del antecedente.** Remitente pendiente. En móvil pasos con resumen persistente. Bloquear remitente no verificado, tope superado y audiencia en preparación. Diferenciar prueba real de ensayo.


### 30 · Revisar y controlar

Se comparan cortes, costo y vigencia. Los controles responden al estado de la revisión. Los destinos aceptados conservan su resultado.

- **Recorrido.** Contrastá el alcance con la revisión anterior y separá lo ya entregado de lo pendiente.
- **Contraste.** La ampliación de C-12 a C-13 suma 45 destinos y requiere aprobación humana nueva. Una baja reduce el conjunto. Pausar conserva las 780 aceptaciones. Reanudar conserva el corte y revisa bajas. Detener cancela lo recuperable.
- **Segundo paso del antecedente.** Público ampliado. En móvil mostrar destino y costo antes de confirmar. Una baja reduce el envío. Una ampliación origina otra revisión y nunca añade filas al corte aprobado.


### 31 · Consentimientos

Datos enmascarados por canal y finalidad. Se puede revisar la procedencia y bloquear un destino. No se puede otorgar consentimiento a nombre del cliente.

- **Recorrido.** Buscá un contacto y compará la evidencia disponible por tema y canal.
- **Contraste.** Contrastá evidencia vigente, retiro y ausencia de comprobante. Una importación posterior conserva la baja. Al desactivar el módulo se conserva la supresión. La consulta no descubre cuentas ajenas.
- **Segundo paso del antecedente.** Baja vigente. En teléfono mostrar estado y fecha, ocultar destino completo. La retirada se conserva con módulo apagado. No conceder consentimiento en nombre del cliente.


### 32 · Importar con evidencia

Se parte de un archivo registrado. Las correspondencias y el resultado de validación preceden a la confirmación del lote.

- **Recorrido.** Verificá el mapeo, las altas y las filas excluidas antes de confirmar la importación.
- **Contraste.** Revisá las 140 filas. Hay 112 altas, 12 duplicados, diez sin evidencia y seis bajas. Interrumpir después de la fila 80 y reanudar desde la 81. El lote confirmado se consulta sin crear nuevas altas.
- **Segundo paso del antecedente.** Interrupción. En teléfono ofrecer resumen y motivos de fila sin consultar identidades globales. Ante interrupción reanudar sin duplicados. Evidencia ausente mantiene al contacto excluido.


### 33 · Preferencias personales

Primero se identifica al emisor y después al tema y los canales. La cuenta vinculada controla únicamente sus autorizaciones.

- **Recorrido.** Cambiá de organización y contrastá la autorización para cada finalidad y canal.
- **Contraste.** Inés retira el correo comercial de Turnos de Grupo Delta y cambia a Bosque. Comprobar que desaparecen los detalles del emisor anterior y que Bosque conserva sus decisiones. Un nuevo destino exige verificación.
- **Segundo paso del antecedente.** Autorización retirada. En teléfono resaltar la organización antes de retirar. No aparecen roles laborales. Un cambio en Delta no altera Bosque y prevalece frente a una importación.


### 34 · Baja sin sesión

Pantalla independiente sin menú privado. La decisión queda acotada al emisor, canal y finalidad. Salir no redirige a una cuenta.

- **Recorrido.** Comprobá qué mensajes continuarán antes de confirmar la baja del correo comercial.
- **Contraste.** Abrir el vínculo no retira el consentimiento. Confirmar conserva los mensajes necesarios de servicio. Contrastar visita automática, enlace vencido y confirmación repetida. El mecanismo automático del proveedor se valida aparte.
- **Segundo paso del antecedente.** Enlace no disponible. En teléfono acción visible sin rastreo ni contenido privado. Visita automática, prueba vencida y doble envío no revelan contactos. El POST automático del proveedor es independiente.


### 35 · Remitente comercial

La identidad comercial, la autenticación y el presupuesto son de la organización. Cada requisito de dominio tiene estado propio.

- **Recorrido.** Revisá el dominio, la identidad de envío y el presupuesto del remitente de la organización.
- **Contraste.** Compará dominio pendiente, suspendido y proveedor caído. Bloquear las acciones incompatibles. Verificar destino de prueba, costo y cuota. No usar las credenciales ni la capacidad reservada para el ingreso.
- **Segundo paso del antecedente.** Dominio suspendido. En teléfono presentar cada requisito en una fila. Dominio pendiente o suspendido impide publicar. Nunca usar el remitente de ingreso como reserva.

## Índice de situaciones

Los rangos son inclusivos. Primero se muestran los estados de la fuente previa, en el orden de su selector. Después, los ejemplos adicionales de esta propuesta.

| Pantalla | Casos de la fuente | Casos adicionales de V3C |
| --- | --- | --- |
| 15 | 1–16 | 17 Impacto simulado · 18 Falta el motivo · 19 Política publicada · 20 Revisión independiente · 21 Confirmación propia reforzada |
| 16 | 22–36 | 37 Ajustar controles · 38 Tope local inválido · 39 Control guardado · 40 Reglas afectadas |
| 17 | 41–56 | 57 Filtrar plantillas · 58 Nueva plantilla · 59 Duplicar como borrador · 60 Comparar versiones · 61 Retirar versión · 62 Plantilla retirada · 63 Borrador duplicado |
| 18 | 64–81 | 82 Campo agregado · 83 Alternativa explícita · 84 Borrador guardado · 85 Revisar publicación · 86 Pendiente de aprobación |
| 19 | 87–100 | 101 Versión en inglés · 102 Diferencias de revisión · 103 Comprobar paridad · 104 Revisión solicitada · 105 Identidad reservada |
| 20 | 106–123 | 124 Revisar aprobación · 125 Aprobación registrada · 126 Devolver con motivo · 127 Revisión devuelta · 128 Revisión independiente solicitada · 129 Presupuesto modificado · 130 Decisión de otra persona |
| 21 | 131–146 | 147 Confirmación de operador · 148 Comunicado aprobado · 149 Solicitar cambios · 150 Devuelto a edición · 151 Comprobar identidad · 152 Incidente de correo |
| 22 | 153–167 | 168 Destino sin autorización · 169 Horario de silencio · 170 Comparar resultados · 171 Ensayo terminado |
| 23 | 172–186 | 187 Filtrar comunicados · 188 Actualizar incidente · 189 Actualización publicada · 190 Cerrar incidente · 191 Incidente resuelto · 192 Ver comunicado · 193 Ver cobertura sin edición |
| 24 | 194–208 | 209 Inglés · 210 Nuevo borrador · 211 Revisar alcance · 212 En aprobación · 213 Borrador guardado · 214 Cambio de severidad · 215 Plazo inválido |
| 25 | 216–229 | 230 Filtrar cobertura · 231 Detalle institucional · 232 Organización con acuse · 233 Sin canal institucional · 234 Exclusión por política · 235 En preparación |
| 26 | 236–250 | 251 Cambiar responsable · 252 Reemplazar canal · 253 Canal revocado · 254 Revocar canal · 255 Canal verificado · 256 Código vencido · 257 Reenvío limitado · 258 Sin módulo comercial · 259 Organización suspendida |
| 27 | 260–273 | 274 Confirmar acuse · 275 Segundo responsable · 276 Actualizaciones · 277 Solo lectura personal · 278 Incidente resuelto · 279 Responsable retirado |
| 28 | 280–294 | 295 Condición adicional · 296 Estimación recalculada · 297 Exclusiones · 298 Preparando por páginas · 299 Corte preparado · 300 Segmento guardado · 301 Sin candidatos |
| 29 | 302–318 | 319 Contenido y remitente · 320 Programación y frecuencia · 321 Campaña guardada · 322 Prueba real controlada · 323 Prueba solicitada · 324 Control sin verificar · 325 Revisar cambios · 326 Ensayo de campaña |
| 30 | 327–344 | 345 Presentar a otra persona · 346 Esperando aprobación · 347 Programar campaña · 348 Campaña programada · 349 Pausar campaña · 350 Reanudar el mismo corte · 351 Detener definitivamente · 352 Campaña detenida · 353 Baja antes de enviar · 354 Nueva revisión de audiencia |
| 31 | 355–369 | 370 Filtrar preferencias · 371 Evidencia de autorización · 372 Bloquear contacto · 373 Supresión activa · 374 Evidencia insuficiente · 375 Historial de retiros · 376 Solo consulta |
| 32 | 377–392 | 393 Mapeo de campos · 394 Validación del archivo · 395 Motivo de exclusión · 396 Revisar lote · 397 Procesando lote · 398 Reanudado sin duplicados · 399 Sin evidencia · 400 Lote ya aplicado |
| 33 | 401–415 | 416 Revisar retiro · 417 Autorizar WhatsApp · 418 Canal autorizado · 419 Destino sin verificar · 420 Preferencias guardadas · 421 Cambio solo en Bosque · 422 Otro tema |
| 34 | 423–429 | 430 Visita automática · 431 Confirmación repetida · 432 Salida neutra |
| 35 | 433–448 | 449 Revisar destino de prueba · 450 Prueba solicitada · 451 Proveedor no disponible · 452 Costo y límites · 453 Configuración guardada · 454 Proveedor admitido |

## Pruebas pendientes en la aplicación

1. Probar las cuatro marcas a 1440 × 900 y 390 × 844 y la redistribución real a 768 y 320. Contrastar ambas traducciones de la interfaz, aumento de texto, contraste, lector, foco, teclado virtual, superficies táctiles y desplazamiento al último error. La traducción del contenido del cliente sigue la política del canal.
2. Con dos cuentas y dos sesiones, retirar permisos antes de confirmar, repetir una operación ya aceptada y cambiar versión, vigencia, corte, contenido y política en otra pestaña. Comprobar el rechazo sin mantener datos revocados. El modo de revisión no puede relajarse mediante la operación que está revisándose.
3. Comprobar la separación entre el ensayo sin efectos, la prueba real a un destino propio y la entrega a una audiencia. Ejecutar bajas y ampliaciones con mensajes pendientes, reintentos y recibos tardíos. Revalidar por canal y destino con el transporte y la agenda de la etapa. No deducir lectura de una aceptación.
4. Comprobar la cobertura institucional sin identidades de miembros, incluso en la exportación o el diagnóstico. Retirar al responsable durante el acuse. Un segundo responsable debe obtener el primer resultado válido.
5. Ejecutar la importación interrumpida, el reingreso del lote, el retiro anónimo, la visita automática al enlace y la baja del módulo. Comprobar que no se repongan autorizaciones retiradas ni se filtre información por diferencias de respuesta.
6. La decisión de 15–35 es visual. La presentación de [36–47](2026-12-17-notificaciones-n7-n9-diseno.md) quedó aprobada por separado. Las 14 parejas de [48–61](2026-12-17-notificaciones-n10-n12-diseno.md) conservan su diseño de origen durante la revisión de V3E.
