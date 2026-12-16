# Centro de avisos · pedido para Multitenant · Diseño

**Estado:** insumo · se retira cuando estén publicados los tableros y sus recorridos en el lienzo y las specs enlacen los nombres definitivos.

## Texto para Diseño

> Diseñá el Centro de avisos del [programa de notificaciones](2026-12-15-notificaciones.md). Trabajá por entregas N1–N12. Antes de cada tanda, contrastá los nombres propuestos abajo con el lienzo vigente y la spec correspondiente. Usá datos ficticios y las piezas de Gestión de usuarios. Entregá tableros de escritorio y teléfono, comportamiento a 768 y control a 320, estados, navegación y recorridos JSON. Devolvé los nombres definitivos y el enlace al lienzo para reemplazar los propuestos. No mezcles controles de etapas futuras en una pantalla anterior.

La referencia local es la [guía del lienzo](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/design/lienzo/README.md). La edición del lienzo corresponde a Diseño. Los nombres siguientes son encargos pendientes, **no tableros aprobados**. Cada nombre incluye su par `M-`. Verificá en `canvas.json` qué versión sigue publicada. Reservá los nombres actuales de Avisos para sus pantallas vigentes.

## Personas y datos de muestra

- Lucía tiene espacio Personal, pertenece a Delta y también a Bosque. En Delta cargó la solicitud ficticia S-082. Martín puede aprobarla. Eva supervisa y puede leer el trámite, pero no decidir. Una corrección cambia la tarea.
- Noelia administra Delta. Daniel puede aprobar envíos, pero no administra conexiones. Alicia opera Plataforma. Ninguno hereda permisos del otro.
- Inés tiene cuenta y autorizó novedades comerciales de Delta por correo. Bruno solo autorizó WhatsApp como contacto externo. En Bosque no autorizaron comunicaciones comerciales. Mostrá qué cambia al revocar el permiso desde otro dispositivo.
- Fechas y horas completas en la zona de quien mira. Para acciones programadas indicá también la zona que rige el disparo. Sin números de teléfono, correos o comprobantes reales.

## Mapa de navegación

| Acceso | Entrada | Destino |
|---|---|---|
| Persona | Campana, «Ver avisos» y Mi cuenta | Atención, novedades, guardados, recordatorios y permisos por remitente |
| Organización, miembro | Campana, Mi cuenta y acciones de un registro | Datos propios del acceso activo |
| Organización, administración | Configuración → Notificaciones | Reglas, agenda, contenido, públicos, campañas, entregas, conexiones y resultados según permiso |
| Plataforma | Configuración → Comunicaciones y menú de operaciones | Políticas, disponibilidad, comunicados B2B, aprobaciones, capacidad y diagnóstico agregado |
| Contacto externo | Enlace de gestión del aviso | Baja o gestión mínima del canal y finalidad de ese emisor, sin entrar en una cuenta |
| Asistente | Tarjeta de propuesta | Editor real, diferencia, alcance y confirmación según política. En WhatsApp, «Revisar en la app» |

## Tableros y escenas por tanda

| Tanda y nombres propuestos | Contenido y recorrido que hay que dibujar | Referencias para copiar |
|---|---|---|
| N1 · `NT-Bandeja`, `NT-Preferencias` | Abrir campana → ver atención → novedades → guardar la decisión S-082 → volver desde el caso. Mostrar más de 50, información parcial, guardado vencido y pérdida de acceso. Personal sin novedades. Plataforma conserva la campana vigente. | `Campana`, `Campana-21`, `Campana-Plat`, `M-Campana-Personal`, `Cuenta`, `Otro-Acceso` |
| N2 · `NT-Recordatorios`, `NT-Recordatorio`, `NT-Reglas`, `NT-Regla`, `NT-Simulacion`, `NT-Agenda` | Menú del recurso → elegir fecha y zona → editar y cancelar. Alta de regla con frase guiada y prueba lateral sobre caso permitido. Mostrar rol vacío, solapamiento exacto, pausa, cambio de revisión y efecto sobre lo pendiente. | Recorrido `aprobar-o-rechazar.json`, `armar-las-reglas.json` y `crear-un-rol-y-asignarlo.json` |
| N3 · `NT-Resumen`, `NT-Entregas`, `NT-Diagnostico`, `NT-Revision` | Configurar silencio que cruza medianoche, resumen y ejemplo de correo. Separar «Mis avisos» de la historia administrativa. Fallo confirmado admite reintento. «Sin confirmar» permite registrar revisión. | `WA-Difusion-Resultados`, `Config-Plat-Base2` |
| N4 · `Plat-NT-Politicas`, `NT-Politicas`, `NT-Plantillas`, `NT-Plantilla`, `NT-Aprobaciones` | Mostrar valor heredado, máximo, efectivo y motivo. Preparar plantilla en dos idiomas, vista previa sin datos privados y diferencia de revisión. Alternar confirmación propia reforzada y revisión independiente. | `Config-Plat`, `Config-Plat-Modulos`, `WA-Plantilla-Nueva` |
| N5 · `Plat-NT-Comunicados`, `Plat-NT-Editor`, `Plat-NT-Resultado`, `NT-Responsables` | Plataforma elige tema y organizaciones, previsualiza, valida exclusiones y programa. Delta define quién recibe según tema. Mostrar actualización de incidente, acuse, destinatario inexistente y pausa de emergencia. | `Campana-Plat`, `Config-Plat`, `WA-Difusion-Nueva` |
| N6 · `NT-Publicos`, `NT-Campana`, `NT-Campana-Revision`, `NT-Consentimientos`, `NT-Baja` | Delimitar audiencia, revisar permisos, remitente y costo. Mostrar un cliente con cuenta y un contacto sin cuenta. Inés retira el canal desde su espacio. Bruno confirma baja desde enlace externo. Éxito neutro ante enlace usado o inválido. | `WA-Difusiones`, `WA-Difusion-Resultados`, `M-Otro-Acceso-Persona` |
| N7 · `NT-WhatsApp`, `NT-Canal-Estado`, `NT-Conversacion` | Conectar envío existente del módulo, número, WABA, plantilla, idioma y alcance. Ventana cerrada, aprobación revocada, baja, mensaje en duda, conversación y derivación a una persona. | `WA-Plantillas`, `WA-Chats-Avisos`, `M-WA-Conversacion-Avisos` |
| N8 · `NT-Origenes`, `NT-Secuencia`, `NT-Calendario`, `NT-Simulacion-Temporal` | Seleccionar evento de catálogo, empresa y política. Dibujar línea de tiempo, ramas de salida, espera, acuse, próxima fecha, simulación y bloqueo por ciclo. Vínculo de solo lectura desde el origen. | `FRM-Catalogo-Filtros`, `FRM-Catalogo-Opciones`, recorrido `armar-un-catalogo.json` |
| N9 · `NT-Asistente`, `NT-Integraciones`, `NT-Ejecucion` | Preguntar por un resultado, preparar borrador en tarjeta, comparar revisión y abrir para aprobar. Mostrar permisos de credencial, ejecución de regla aprobada e intento de ampliar público rechazado. | `MCP-Integraciones-Org`, `Rol-MCP` |
| N10 · `NT-Fuente-Externa`, `NT-Mapeo`, `NT-Sincronizacion` | Elegir conexión y lectura aprobadas, mapear referencia local, fecha y estado, simular con muestra ficticia. Mostrar esquema cambiado, origen atrasado, congelar, resincronizar y retomar. | `MCP-Cliente`, `MCP-Cliente-Probar`, `Config-Plat-BX` |
| N11 · `NT-Canales`, `NT-Canal`, `NT-Dispositivos`, `NT-Preferencia-Canal` | Activar adaptador, probar con destino autorizado, revocar dispositivo, ver canal caído, ordenar alternativas y probar que una entrega incierta detiene la secuencia. | `Config-Plat`, `Cuenta` |
| N12 · `NT-Resultados`, `Plat-NT-Operacion`, `NT-Detalle-Ejecucion` | Métricas por canal y finalidad, cobertura parcial, exportación autorizada, cola envejecida, límite de costo, mantenimiento y conciliación. Plataforma ve indicadores operativos sin cuerpos privados. | `Config-Plat`, `WA-Difusion-Resultados` |

## Composición de las pantallas principales

### Bandeja y atención

Encabezado con el perfil activo, acceso a preferencias y «Nuevo recordatorio» desde N2. Tres pestañas. Atención conserva las agrupaciones del módulo y enlaza «Ver todos». Novedades y Guardados usan búsqueda, área, estado y tipo seguidos de fecha, origen, asunto, estado y acciones en columnas propias. Al volver del detalle se recuperan filtros y posición mientras siga vigente el acceso. En teléfono, flecha de volver, nombre del perfil y acciones de fila en hoja.

### Editor y aprobación de campañas

1. **Qué comunicar.** Remitente, categoría, finalidad, plantilla e idioma. Mostrar qué ajustes vienen fijados por Plataforma.
2. **A quién.** Fuente, alcance y exclusiones. No presentar resultados de segmentos que la persona no puede consultar. Mostrar por qué un número total puede reducirse antes del envío.
3. **Cuándo y por dónde.** Programación, zona, vigencia, presupuesto y canal disponible. Vista previa en el formato del canal.
4. **Revisión.** Diferencia contra la última revisión aprobada, límites, destinatarios estimados autorizados y responsable. «Confirmar con segundo factor» o «Solicitar aprobación». Desde otra cuenta, «Aprobar» o «Devolver con motivo». En una campaña activa, «Detener los envíos pendientes» explica lo que ya salió.

### Editor de automatizaciones

La primera versión permite completar una frase. Al agregar secuencias, la misma pantalla muestra una lista ordenada de pasos, cada uno con condición, destino, demora, salida y estado. Sin lienzo libre obligatorio para editar. Teclado para ordenar, corregir y eliminar. «Probar sin enviar» presenta cronología, horario efectivo y motivo general por paso. Una modificación que cambia lo autorizado vuelve a revisión.

### Políticas y límites

Mostrar columnas separadas para ámbito, valor de Plataforma, valor solicitado y efectivo. Un panel de detalle explica quién puede modificarlo, motivo del último cambio y consecuencias sobre trabajos en curso. Se distingue deshabilitar automatizaciones, detener una campaña y revocar un consentimiento. Ninguna acción sugiere que puede retirar un mensaje ya aceptado por un proveedor.

## Lista de aceptación visual

- Copiar `FilterBar`, `DataTable`, `CursorTable`, campos y diálogos vigentes. Búsqueda y hasta tres filtros visibles. Un dato por columna. El texto puede ocupar varios renglones. Fecha completa con `DateText` y estado con texto además del color.
- Cubrir carga, vacío inicial, sin coincidencias, error recuperable, datos parciales, conexión interrumpida, 409, cuota, mantenimiento, módulo inactivo, permiso perdido y recurso ajeno. Conservar el borrador tras error recuperable. Descartar información de otra identidad al cambiar de acceso.
- Al recibir una señal, refrescar sin interrumpir la edición, robar foco ni abrir una notificación emergente. Indicar «Hay cambios» ante versión ajena. En lectores de pantalla anunciar cambios de estado sin leer toda la lista.
- Navegación por teclado, foco inicial y de retorno, etiquetas, contraste, zoom, textos largos en español e inglés. A 390 y 320 el filtro se abre a pantalla completa. No hay diálogos superpuestos.
- Recorridos en `docs/design/recorridos/` con contexto inicial, pasos, identificador de tablero y resultado. Verificar qué parte se cubre en galería, cuál exige interacción y cuál corresponde al E2E. Capturas ficticias para el manual solo al existir la pantalla.
