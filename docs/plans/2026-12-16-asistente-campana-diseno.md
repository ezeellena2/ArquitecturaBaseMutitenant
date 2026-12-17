# Asistente y Campana · Diseño V2G

**Estado:** insumo · se retira cuando la decisión se incorpore a los lienzos y las fichas y la etapa correspondiente tome las pruebas de implementación.

[Modernización progresiva](2026-12-16-modernizacion-visual.md#v2g-aprobada) · Diseño aprobado el 16/12/2026 en ambos dispositivos y cuatro marcas. Las ocho parejas anteriores quedan para comparación. El visor local V2G.html y su guía presentan 40 pasos y 189 situaciones independientes de Organización y Plataforma. El paso puede ser una página, una pestaña, un diálogo o el resultado de una acción. No se crean rutas ni operaciones. El mismo caso se compara en Genérico, Nexobyte, Tower Travel y Del Sud. Los datos, modelos, cuotas, días de retención, importes y fechas son ilustrativos.

## Referencias del Estudio

El [índice de lienzos y casos](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/434ca72fe5890770b9dc43cd9cac31b43882aad6/docs/design/estudio/V2G-Asistente/README.md) vincula los identificadores de cada pareja. Abrí [escritorio](http://127.0.0.1:4202/?tablero=V2G-Inicio&marca=generico) o [celular](http://127.0.0.1:4202/?tablero=M-V2G-Inicio&marca=generico) y elegí el recorrido V2G de 229 pasos. Los pasos 01–40 corresponden a la primera columna de la matriz. Para ubicar un caso de la última columna sumá 40 a su número. En celular se antepone M- a cada identificador.

| Bloque | Identificadores con prefijo V2G- |
|---|---|
| 01–04 · Inicio y consultas | Inicio · Consentimiento · Rapidas · Respuesta |
| 05–08 · Conversaciones | Historial · Nombre · Exportar · Borrar |
| 09–12 · Adjuntos, audio, reportes y propuestas | Adjuntos · Audio · Reporte · Propuesta |
| 13–16 · Configuración de Organización | Configuracion · Clave · Propia · Modelo |
| 17–20 · Uso y topes de Organización | Dia · Persona · Presupuesto · Cupo |
| 21–24 · Asistente de Plataforma | Operador · Lecturas · HistorialOperador · CupoOperador |
| 25–28 · Configuración global | Global · Permitidos · Limites · Retencion |
| 29–32 · Catálogo de modelos | Catalogo · Editor · Capacidades · Tokens |
| 33–36 · Consumo y política por organización | Consumo · Costos · Consulta · Politica |
| 37–40 · Campana y avisos | Campana · Abrir · CampanaPlataforma · Version |

La aprobación cierra V2. La propuesta de 12 se revisa en [V3A](2026-12-17-whatsapp-organizacion-mensajes-diseno.md) dentro de su destino. Se conserva la condición de calificación previa. La campana de 37–40 mantiene su separación de las pantallas futuras de Notificaciones.

## Qué se compara

Tomar la navegación de [V2E](2026-12-16-inicio-navegacion-tareas-diseno.md), la ficha de Organización de V2B, la configuración general de [V2D](2026-12-16-administracion-global-diseno.md) y los patrones transversales de [V1E](2026-12-16-modernizacion-visual.md#v1e--biblioteca-de-diseño). Cada identificador incluye su par con prefijo M-. En el visor, «Ver original» recupera el antecedente más próximo a la tarea. Varias hojas y estados no tenían lienzo individual.

| Pasos | Antecedentes | Decisión visual aprobada |
|---|---|---|
| 01–08 | Asistente-Org | Inicio con pendientes y consultas rápidas. Historial lateral en escritorio y de ancho completo en celular. Acciones de la conversación en una sola hoja. |
| 09–12 | Asistente-Org y referencias Asistente-Org-25, Asistente-Org-Reporte, Asistente-Org-Acciones | Bandeja de adjuntos junto al mensaje. Audio revisable antes de enviar. Separar descarga del diálogo, descarga de datos y revisión de una propuesta. |
| 13–16 | Asistente-Config-Org | Explicar qué clave paga antes de elegir el modelo y mostrar quién puede cambiar los topes. |
| 17–20 | Asistente-Uso-Org y Asistente-Org | Mostrar mes, gasto y saldo antes del desglose. Diferenciar tope mensual, cupo diario y espera. |
| 21–24 | Asistente-Plat | Mantener al operador en Plataforma incluso al consultar altas. No mostrar el chat de una organización. |
| 25–28 | Plat-Asistente-Config | Agrupar clave, modelos, topes y ajustes relacionados. Conservar el acceso real a retención desde Privacidad y retención de Configuración de Plataforma. El agrupamiento propuesto no cambia el dueño del ajuste. |
| 29–32 | Plat-Asistente-Config | Buscar por nombre o identificador, distinguir bajas y editar por secciones sin guardar parcialmente. |
| 33–36 | Plat-Asistente-Uso y ficha de Organización en Plataforma | Consumo por origen, lectura sin configuración, política y motivo fuera del informe. |
| 37–38 | Campana y aporte de Campana-25 | Panel en escritorio, página en celular y regreso del destino con contador actualizado. |
| 39–40 | Campana-Plat | Altas y recuperaciones según permiso. Nueva versión antes de los avisos. Separar vacío de error. |

Las referencias de V3 y V4 sirven para verificar la continuidad del recorrido. El acceso como persona y su campana pertenecen a V5. El paso 12 es un ejemplo futuro. El inventario de acciones calificadas del front está vacío en el corte revisado. La propuesta no habilita una invitación ni autoriza escritura desde el chat. La campana actual se contrasta con el [diseño de Notificaciones](2026-12-15-notificaciones-diseno.md) para conservar la entrada a Avisos. N1–N12, las campañas, las reglas y MCP mantienen su propio alcance.

## Acceso y autoridad

Cruzar [Asistente](../features/asistente.md), [configuración](../features/asistente-configuracion.md), [conversaciones](../features/asistente-conversaciones.md), [turnos](../features/asistente-turnos.md), [acciones](../features/asistente-acciones.md) y [WhatsApp](../features/asistente-whatsapp.md). En el front cotejar `src/modules/assistant/registration.ts`, RegisteredAssistant, AssistantWorkspace, AssistantSettingsEditor, ModelCatalog, ModelEditorDialog, AssistantUsageRows y OrganizationAssistantPolicy. La disponibilidad del módulo y los permisos efectivos prevalecen sobre la apariencia del menú. Una maqueta abierta por enlace no prueba la autorización.

| Superficie | Condición | Al perderla |
|---|---|---|
| Inicio y /org/asistente | Módulo disponible y assistant.use en la organización efectiva, incluida la proyección permitida. Cada consulta conserva las restricciones de su fuente. | Retirar el chat y su historial. Conservar las tareas vigentes de Inicio. |
| /org/asistente/configuracion y /org/asistente/uso | assistant.configure y módulo disponible. La modalidad de clave propia requiere además la política de la organización y un Dueño activo con correo verificado. | Sin datos ajenos, claves ni atajos de administración. Volver al contexto permitido. |
| Inicio y /plataforma/asistente | Capacidad disponible y platform.assistant.use. Los datos de cada consulta exigen su permiso individual. | Mantener Inicio con los pendientes autorizados. Consultar una alta no cambia de acceso. |
| /plataforma/asistente/configuracion | Capacidad canConfigure, asociada a platform.assistant.configure. | Ocultar la edición y las acciones del catálogo. El gasto requiere su propia comprobación. |
| /plataforma/asistente/uso | Capacidad canReadUsage, asociada a platform.assistant.read. | Una persona que solo configura no recibe el informe. Leer el gasto no otorga chat ni edición. |
| Ficha de organización en Plataforma | Módulo registrado y platform.tenants.read para ver, platform.tenants.manage para cambiar con motivo y auditoría. | Ocultar o dejar en consulta según autorización vigente. Nunca saltar al acceso de la organización. |
| Campana y Avisos | Fuente conocida, acceso de la sesión y permiso sobre el destino. Cotejar NotificationBell, NotificationsPage, NotificationList y useNotifications del front. | Retirar el elemento y su contribución al contador. Validar otra vez al abrir. No mostrar datos del recurso perdido. |

## Recorrido y aceptación

La última columna numera los casos del segundo PDF, independientemente del recorrido. Cada paso o caso ocupa cuatro páginas consecutivas, una por marca, con los dos dispositivos juntos. La primera página de cada grupo se calcula multiplicando su número por cuatro y restando tres. En el visor se puede desplazar el contenido interno. Los campos se reinician al cambiar de ejemplo.

| Paso | Vista | Resultado esperado | Casos de revisión |
|---|---|---|---|
| 01 | Inicio con Asistente | En escritorio el Asistente convive con los pendientes de Grupo Delta. En el teléfono se abre en su propio espacio. | 1 Cargando con pendientes · 2 Error con Inicio disponible · 3 Módulo apagado · 4 Sin permiso de chat · 5 Ningún pendiente · 6 Más de diez pendientes |
| 02 | Primera consulta | Antes de enviar, la persona conoce el tratamiento por un proveedor de IA y puede revisar la privacidad. | 7 Privacidad del proveedor · 8 Falló la aceptación · 9 Aviso actualizado |
| 03 | Consultas rápidas | Una lectura fija aplica los permisos de la organización. No requiere modelo ni consume cupo del proveedor. | 10 Invitaciones vencidas · 11 Dueños activos · 12 Últimos cambios · 13 Sin configurar con permiso · 14 Sin configurar sin permiso |
| 04 | Conversación y respuesta | Seguí la respuesta en curso, el resultado parcial y el enlace autorizado a la pantalla de origen. | 15 Consultando · 16 Escribiendo · 17 Consulta detenida · 18 Resultado parcial · 19 Falló la respuesta · 20 Se cortó la conexión · 21 Otro turno activo · 22 Consultas demasiado seguidas |
| 05 | Historial de conversaciones | Las conversaciones duran según la política de retención. Las guardadas se conservan. Revisá el historial plegado y desplegado. | 23 Historial plegado · 24 Historial vacío · 25 Más conversaciones · 26 Menú del historial · 27 Conversación no disponible · 28 Cuenta borrada |
| 06 | Acciones y nombre | Renombrar modifica el título de esta conversación. Comprobá validación, conflicto y cancelación. | 29 Nombre obligatorio · 30 Título modificado · 31 Nuevo título guardado |
| 07 | Guardar y exportar | Elegí Markdown o PDF. Se exporta el diálogo autorizado, sin herramientas, secretos ni archivos adjuntos. | 32 Conversación guardada · 33 Dejar de guardar · 34 Exportar en Markdown · 35 Exportar en PDF |
| 08 | Borrar conversación | Antes de confirmar, verificá qué conversación, adjuntos y audios se borrarán. Se cancela también el turno activo. | 36 Borrando la conversación · 37 Conversación borrada · 38 No se pudo borrar |
| 09 | Adjuntar archivos | Revisá tipo, tamaño, cupo y lectura de contexto antes de usar el documento. La muestra no sube archivos. | 39 Archivo demasiado grande · 40 Formato incompatible · 41 Subiendo un archivo · 42 Una subida a la vez · 43 Demasiados adjuntos · 44 Demasiados pendientes · 45 Subida sin cupo · 46 PDF cifrado · 47 Planilla para armar un catálogo |
| 10 | Audio y transcripción | Solo Organización y cuando esté habilitado. Revisá la transcripción antes de usarla. Sin acceso al micrófono real. | 48 Grabando · 49 Transcribiendo · 50 Sin acceso al micrófono · 51 Audio no reconocido · 52 Grabación no disponible |
| 11 | Reporte de Organización | Compará la vista previa autorizada y el total de filas. La descarga exige permiso vigente sobre los datos. | 53 Cargando reporte · 54 Error al cargar · 55 Sin permiso sobre los datos · 56 Módulo de datos deshabilitado · 57 Persona dada de baja · 58 Exportación en Excel · 59 Exportación en CSV |
| 12 | Propuesta para revisar | Referencia futura de V3. Hoy la lista de acciones calificadas está vacía. La revisión humana ocurre en la pantalla de origen. | 60 Sin acciones calificadas · 61 Revisar en Usuarios · 62 Permiso retirado · 63 Propuesta reemplazada |
| 13 | Configuración de Organización | Con la clave de Plataforma la organización puede elegir modelos permitidos y leer los topes vigentes. | 64 Clave compartida y topes fijos · 65 Cargando configuración · 66 Error al leer la configuración · 67 Sin permiso de configuración |
| 14 | Elección de clave | Usar una clave propia requiere política habilitada y un Dueño activo con correo verificado. | 68 Clave propia no habilitada · 69 Falta correo de un Dueño · 70 Volver a la clave compartida |
| 15 | Clave propia y proveedor | Una clave guardada solo muestra el sufijo. La sustitución es simulada. Los topes se administran según quién paga. | 71 Reemplazar la clave · 72 Clave rechazada · 73 Cupo del proveedor · 74 Modelo rechazado · 75 Sin conexión al proveedor · 76 Clave ilegible · 77 Proveedor desconocido |
| 16 | Modelo y esfuerzo | Verificá compatibilidad, esfuerzo y tarifa de ejemplo. Guardar un cambio exige una versión vigente. | 78 Elegir modelo · 79 Elegir esfuerzo · 80 Límite inválido · 81 Versión desactualizada · 82 Configuración guardada |
| 17 | Uso por día | Resumen mensual de consultas completadas, personas y costo por día. Compará con el límite del período. | 83 Mes anterior · 84 Sin uso este mes · 85 Falló el resumen · 86 Sin lectura de uso |
| 18 | Uso por persona | Revisá consultas de hoy, del mes y costo por persona dentro de la organización, sin abrir conversaciones privadas. | 87 Nombre largo · 88 Cupo individual agotado · 89 Mes sin usuarios |
| 19 | Tope mensual | Diferenciá el 80 % del 100 % y quién recibe el aviso según la clave que financia el uso. | 90 Clave propia al 80 % · 91 Clave propia al 100 % · 92 Clave compartida al 100 % |
| 20 | Cupo diario y espera | Cada persona tiene su cupo en la organización. Una consulta en espera puede detenerse sin enviar otra. | 93 Quedan diez consultas · 94 Dos consultas antes · 95 Próxima en la fila · 96 Espera cancelada · 97 Tope del mes |
| 21 | Inicio del operador | El Asistente se limita al contexto de Plataforma. Altas y recuperaciones se muestran solo con sus permisos. | 98 Primera consulta del operador · 99 Sin pendientes · 100 Consultando el estado · 101 Falló el chat · 102 Sin permiso de Plataforma |
| 22 | Lecturas de Plataforma | Consultas rápidas de altas, recuperaciones, seguridad y uso. La disponibilidad depende de cada autorización. | 103 Recuperaciones pendientes · 104 Seguridad de hoy · 105 Consulta de uso · 106 Solo lectura de altas · 107 Sin configurar |
| 23 | Historial del operador | Abrí conversaciones propias del operador. La lectura del uso global no da acceso a conversaciones ajenas. | 108 Acciones de la conversación · 109 Cambiar el título · 110 Exportar el diálogo · 111 Borrar el diálogo · 112 Historial no disponible |
| 24 | Límites del operador | La reposición del cupo diario usa la zona del perfil. Las consultas rápidas siguen disponibles si corresponde. | 113 Quedan diez consultas · 114 Imágenes y PDF · 115 Adjunto fuera de límite · 116 Consultando · 117 Respuesta interrumpida · 118 Respuesta detenida |
| 25 | Configuración global | Revisá la clave enmascarada, el modelo predeterminado, el esfuerzo y los topes de Plataforma. | 119 Sin clave de Plataforma · 120 Reemplazo de clave · 121 Clave no aceptada · 122 No se puede leer la clave · 123 Cuenta sin cupo · 124 Modelo no aceptado · 125 Sin conexión · 126 Proveedor no reconocido · 127 Sin permiso global |
| 26 | Modelos permitidos | Elegí qué modelos pueden usar las organizaciones. Un modelo guardado puede no ser elegible para el chat. | 128 Sin modelos elegibles · 129 Modelo no disponible · 130 Esfuerzo predeterminado · 131 Cambios guardados |
| 27 | Presupuestos y concurrencia | Separá el tope mensual de cada organización del compartido por Personas. Compará los dos límites simultáneos. | 132 Otra persona guardó · 133 Importe inválido · 134 Cupo simultáneo inválido · 135 Uso personal desactivado |
| 28 | WhatsApp y retención | Los máximos de WhatsApp no sobrescriben la configuración guardada por la organización. Revisá la retención del Inicio. | 136 Máximo fuera de rango · 137 Máximo reducido · 138 Retención inválida |
| 29 | Catálogo de modelos | Buscá por nombre o identificador y compará precios de entrada y salida por millón de tokens. | 139 Catálogo vacío · 140 Sin coincidencias · 141 Modelos de baja · 142 Error al consultar |
| 30 | Agregar o editar modelo | Identificá el modelo, definí su vigencia y revisá los importes antes de continuar. | 143 Editar un modelo · 144 Modelo de baja · 145 Falta identificador · 146 Tarifa inválida |
| 31 | Capacidades y esfuerzos | Las capacidades necesarias para usar un modelo en el chat deben coincidir con su configuración técnica. | 147 Sin esfuerzos permitidos · 148 Sin herramientas · 149 Sin soporte PDF |
| 32 | Tokens, caché y contexto largo | Compará contexto, salida, caché y umbral opcional. La edición no recalcula operaciones pasadas. | 150 Salida superior al contexto · 151 Umbral inválido · 152 Precio de caché inválido · 153 Sin contexto largo · 154 Cambio simultáneo · 155 Modelo guardado |
| 33 | Consumo de Plataforma | Compará organizaciones, clave que paga, consultas, costo y tope. Personas y Operadores se muestran agregados. | 156 Mes previo de Plataforma · 157 Sin uso registrado · 158 Error al consultar uso |
| 34 | Lectura de costos por clave | El costo de la clave de Plataforma se distingue del uso con clave propia. No hay nombres globales ni contenido privado. | 159 Clave de la organización · 160 Acceso personal agregado · 161 Operadores agregados |
| 35 | Uso sin configuración | Un operador con permiso de uso agregado puede revisar el mes sin tener chat, clave o permisos de configuración. | 162 Configuración sin lectura de gasto · 163 Sin permiso para el uso · 164 Consulta sin actividad |
| 36 | Política de clave propia | Se gestiona en la ficha de una organización. Leer la política y cambiarla requieren permisos diferentes. | 165 Consulta de la política · 166 Habilitar clave propia · 167 Revocar clave propia · 168 Falta motivo · 169 Política actualizada · 170 La política cambió |
| 37 | Campana de Organización | En escritorio se abre un panel. En celular se abre Avisos. Contá solo lo que esta persona puede ver. | 171 Sin avisos de Organización · 172 Todos leídos · 173 Cargando avisos · 174 Texto largo · 175 Nueva versión en Organización |
| 38 | Abrir un aviso | Al tocar la fila se registra la lectura y se navega al destino autorizado. Volvé para revisar el contador. | 176 Revisión de documentos · 177 Aprobaciones del formulario · 178 Aviso sin enlace válido · 179 Acceso al destino retirado · 180 Fuente retirada |
| 39 | Campana de Plataforma | Los avisos de alta y recuperación dependen del permiso del operador. No se mezclan con los de Organización. | 181 Solo altas autorizadas · 182 Solo recuperaciones autorizadas · 183 Alta leída · 184 Sin avisos de Plataforma · 185 Leídos por el operador |
| 40 | Versión nueva y recuperación | Una actualización aparece primero y recarga al abrirse. Compará la lista vacía, los errores y el reintento. | 186 Falló la lectura · 187 Reintentando · 188 Volvió a fallar · 189 Versión aplicada |

## Pruebas de continuidad para implementar

### Conversación y herramientas

- Abrir Inicio con y sin autorización. Contrastar la misma tarea con V2E y pasar a la vista de chat del teléfono. Interrumpir el primer consentimiento, actualizar la versión del aviso y provocar un error al registrarlo. Verificar que no se envíe una consulta al proveedor sin la aceptación correspondiente. Una consulta rápida fija respeta permisos y funciona sin clave, sin llamar a IA ni generar costo de proveedor.
- Probar con dos personas de la misma organización, la misma cuenta en dos organizaciones y un operador. Cambiar de acceso durante un turno. Descartar historial, adjuntos, borradores y respuestas del acceso anterior. Interrumpir, reanudar la vista, simular respuesta parcial y pérdida de conexión. Evitar un envío nuevo al reconectar.
- Abrir una conversación reciente, cambiar el título, conservarla, dejar de conservarla y borrar con un turno activo. Comparar guardada con sujeta a vencimiento. Verificar la advertencia de eliminación de mensajes y adjuntos, el fallo recuperable y la ausencia del diálogo borrado tras recargar. Exportar solo la conversación propia en PDF o Markdown.
- En Organización probar imágenes, PDF y los formatos de oficina habilitados, archivo ilegible, exceso de tamaño, espera y permiso de micrófono denegado. Conservar el texto al cancelar la grabación. Plataforma se limita a sus formatos autorizados. Revalidar la fuente al abrir el reporte y antes de descargar Excel o CSV. No ofrecer datos cuando cambió el permiso o se retiró el módulo.
- Para la futura propuesta, contrastar un usuario con permiso de consulta y otro con el de la acción. Mostrar la revisión en la pantalla de origen solo si la acción está calificada. Exigir los permisos, el acceso y la confirmación vigentes. Verificar retiro, reemplazo y acceso de Empresa. En el estado actual usar el caso de acciones no calificadas.

### Claves, topes y consumo

- Cambiar la modalidad, cancelar y recargar. Validar por separado proveedor, clave rechazada, saldo, modelo, incompatibilidad, falta de Dueño y conflicto de versión. No reponer credenciales en campos, mensajes o capturas. Una clave almacenada se identifica solo por el sufijo permitido. Revocar la modalidad mientras está en uso y solicitar elección explícita antes de volver a operar con la compartida.
- Contrastar días y personas del mismo mes. En Plataforma separar la suma de la clave compartida de los costos con clave propia. En el ejemplo, 48 + 40 + 20 = 108 USD a cargo de Plataforma y 30 USD con otra clave. Conservar Personas y Operadores agregados. Los datos internos de una conversación no forman parte del reporte. Validar cambio de mes, vacío y error.
- Simular umbrales del 80 y 100 por ciento. El aviso de la clave propia corresponde a los Dueños y el de la compartida al soporte de Plataforma. Distinguir agotamiento de cupo, espera por concurrencia y rechazo del proveedor. No presentar el aviso de consumo como un cobro ni inventar un canal de envío.
- Cambiar modelo, esfuerzos y tarifas. Revisar precio por millón de tokens, límites de salida y contexto, caché, umbral largo, baja y ausencia de modelos elegibles. Mantener las ediciones al cambiar de sección y resolver un guardado concurrente sin pisar la versión nueva. Separar los valores de Plataforma de los editables por la organización. Comparar con la retención de conversaciones de Inicio y los límites de WhatsApp en sus pantallas dueñas.

### Avisos y adaptación

- Abrir el panel de escritorio y la página móvil. Actualizar al abrir sin marcar automáticamente la lista. Probar contenido largo, lectura individual, retorno, error y reintento. Comprobar que un enlace inválido no permita navegar a un destino externo. Repetir con permiso retirado y módulo ausente. Contrastar los totales de dos operadores con permisos diferentes.
- Con versión nueva, ubicar primero la actualización local. Al abrirla se espera una recarga real en la aplicación. El visor solo ilustra el resultado. Mantener separados un fallo de carga y una lista vacía. No tratar la actualización como notificación de otra organización.
- Comparar 1440 × 900 y 390 × 844, más redistribución a 768 y 320 de ancho. En celular comprobar alcance de botones compactos, desplazamiento del editor y permanencia de la acción primaria con teclado abierto. En escritorio revisar el historial plegable, el ancho del panel y el foco al volver. En las cuatro marcas validar contraste, foco visible, etiquetas, lectura de estados sin depender del color y textos en español e inglés.

## Límite de la revisión

El visor local representa situaciones aisladas. No pide claves, usa el micrófono ni llama a proveedores reales. No confirma permisos del servidor, persistencia, facturación, simultaneidad, caducidad, descargas ni accesibilidad con tecnología de asistencia. La aprobación comprende 40 parejas, 189 casos y las cuatro marcas. Antes de implementar, validar la conducta con las fichas y los contratos vigentes. Mantener intactos los originales para la comparación.
