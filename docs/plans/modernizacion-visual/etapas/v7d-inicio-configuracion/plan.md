# V7D · Inicio, configuración y gestión

_Fecha de origen · 2026-12-22_

**Estado:** cerrado · Código listo. F1 a F8 integradas para las funciones existentes. La verificación física sigue diferida.

**Spec:** [Alcance y pruebas](spec.md)

## Forma de trabajo

Contrato primero. Cada tarea usa una copia de main, la pareja aprobada, prueba de regresión, cambio, compilación y comprobación visual. Hacer la revisión conjunta cuando se complete el alcance. No modificar el front compartido si hay una sesión de Vite activa. Mantener las decisiones 331 y 335 y la prueba física diferida.

| Trabajo | Integración | Verificación |
|---|---|---|
| K0 y K1 | Sin operación nueva. Se reutilizan la sesión, las lecturas de cada área y los componentes de Accesos | Contrastar por acceso sin deducir permisos de la interfaz |
| B1, F1 y F2 | Configuración e Inicio de Organización integrados | Guardado, conflicto de edición y consulta de pendientes comprobados con servidor en escritorio y teléfono emulado |
| F3 | Dominios y Página pública integrados | Diez pasos con servidor en ambos tamaños y conflicto de retiro en dos pestañas. Sin DNS externo |
| F4 | Movimientos y seguridad integrados | Doce pasos con servidor en ambos tamaños y comprobación del filtro de autor |
| F5 | Configuración de Plataforma integrada | Se comprobó cambio de permiso y salida con guardado pendiente |
| F6 | Recuperaciones y Legales integrados junto con las guías y sus capturas | Con servidor en 1440 y 390 se probaron consulta, cancelación, resolución, permisos, ingreso recuperado y vigencia de legales. Un método inexistente no crea un pedido. El registro histórico sin cuenta solo tiene cobertura simulada |
| F7 | D42–D56 integradas | Con servidor se comprobaron el acceso a empresa, la consulta de altas y recuperaciones en escritorio y la primera sección y Más en celular. Se probaron fallos parciales y la continuidad con y sin Asistente en pruebas dirigidas. En escritorio, al retirar solo el permiso de Recuperaciones en otra sesión, el servidor denegó la consulta con 403. Sin actualizar aún la sesión local, desaparecieron el pedido y el total parcial. El ajuste de D49 se comprobó con servidor. Al abrir el alta mientras se actualizaban los permisos, su detalle permaneció abierto y llevó a la ficha correcta. Al cambiar el rol de empresa, el detalle y la fila mostraron el nuevo y el foco volvió a la empresa |
| F8 | D65–D68 integradas | Con servidor en 1440 y 390 se comprobaron lectura, contador y destino en los tres accesos. La cuenta personal conservó el estado ya leído en Organización. En escritorio, al reabrir la campana tras retirar el permiso, no se ofrecieron enlaces durante la recarga y solo quedó el aviso autorizado. Destino ausente, versión nueva y reintento con respuestas simuladas |
| Verificación conjunta | Pruebas de navegador y servidor completadas con los límites indicados | Contrato, inventario de 64 parejas, QA de guías, validación y enlaces de Mintlify controlados. Se probaron las cuatro marcas, 320, 390, 768 y 1440, texto largo en inglés en el acceso a empresa, teclado y retorno de foco. Zoom nativo, teléfono y lector físicos pendientes |

## Contrato

### K0 · Dependencias y alternativa técnica

Partir de Accesos integrado y del manual del punto 4. Registrar V7D en el conductor con pruebas de dependencia y de resolución de los dos documentos. Conservar Page, Section, las piezas de Inicio y los tokens de marca. Un segundo marco duplicaría el regreso, los avisos y la lógica de acciones en celular. Usar las variantes del Estudio con datos y permisos del servidor.

### K1 · Autorización y datos (R)

Conservar clientes, permisos, errores, formatos y versiones de la [matriz](spec.md#contrato). No crear un endpoint de contadores. Omitir los subtotales de dominios si la lectura es parcial. Mostrar el nombre persistido aunque el campo esté en edición. No inferir urgencia ni fecha de un pendiente a partir de la etiqueta. Antes de F3–F8 cotejar las rutas con el código de cada área y sus permisos.

## Back

### B1 · Contraste y manual (R)

Revisar la lectura de Inicio y la página de dominios contra los controladores existentes. Probar con datos ficticios permiso retirado, recurso de otra organización y conflicto de versión. Actualizar las guías de Inicio y Configuración, sus capturas y la sección Para probar en la misma entrega que las respectivas pantallas.

## Front

### F1 · Configuración de Organización (R)

D01 y D71. Usar SettingsPage.tsx, sus pruebas y los recursos settings en español e inglés. Copiar la portada y el pie del editor de Usuarios. Conservar validación, lectura sola, cambio de zona y descarte. Reproducir filtro desde Inicio y revisar la página siguiente.

### F2 · Inicio de Organización (R)

D41. Partir de BusinessHomePage.tsx, PhoneHome.tsx y BusinessHomePage.test.tsx. Reutilizar los recursos home, el formato del perfil y la cabecera vigente. Probar saludo único, empresa, accesos permitidos, módulos ausentes y cambio de acceso sin mezclar información.

### F3 · Dominios y publicación (R)

D02–D08. Completar las acciones en SettingsPage y AddDomainDialog. En el área public-page contrastar borrador, publicación y despublicación con el estado guardado. Probar TXT inválido, cancelación y conflictos en las pruebas de las páginas.

### F4 · Movimientos y seguridad (R)

D09–D16 y D69. En AuditPage y SecurityAuditPage mantener actor, fecha y filtro de cuenta identificables. Probar regreso y privacidad por acceso con las guías de auditoría del manual.

### F5 · Configuración de Plataforma (R)

D17–D28 y D70. Cotejar las pestañas del área de configuración de Plataforma y sus pruebas. Mostrar límites y estados reales. Probar edición simultánea y cancelación de la confirmación de identidad. Preservar las contribuciones de módulos.

### F6 · Recuperaciones y legales (R)

D29–D40 y D72. Separar lectura, aprobación y rechazo en las páginas de recuperaciones. En legales contrastar borrador, versión, horario y publicación. Probar denegación y cancelación sin cambios.

### F7 · Pendientes, empresas y continuidad (R)

D42–D56. Completar los recorridos de Inicio, ToResolve, HomeCards y navegación de Plataforma. Mantener un único regreso en Más. Probar acceso restringido, conflicto y recuperación de lectura. Incluir Inicio con y sin Asistente.

### F8 · Campana y comparación (R)

D65–D68. Comprobar NotificationBell y NotificationsPage. Probar lectura y destino en cada acceso, aviso vencido y fallo temporal. Comparar los 64 pares en el Estudio sin agregar el calendario de tareas.

## IA, reportes y MCP de la etapa

Conservar las facultades existentes por canal. Probar contexto, denegación y relectura después de confirmar una propuesta de Inicio. Sin cambios en herramientas, informes ni proveedores.

## Revisión y cierre

Cruzar permisos con variantes de marca y móvil. Verificar el retiro de módulos, el filtro de dominios, acciones al pie y retorno de foco. No acreditar flujos reales con datos simulados.

## Verificación de la etapa v7d-inicio-configuracion

Ejecutar contrato, galería y recorrido con servidor en 1440 y 390. Añadir 320 y 768 a la comparación visual. Revisar español, inglés, texto largo, zoom y lector. Comprobar manual y QA antes de integrar cada entrega.

## Relación con otras etapas

Usa el código de V7C integrado. La verificación física permanece separada. D57–D64 se reservan para JP5/F8 tras JP2. No adelantar Notificaciones ni cambiar el transporte.

## Cambios al contrato

Ninguno.
