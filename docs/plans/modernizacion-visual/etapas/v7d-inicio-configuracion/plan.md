# V7D · Inicio, configuración y gestión

_Fecha de origen · 2026-12-22_

**Estado:** en curso · primera entrega de Configuración e Inicio de Organización. Dominios y Página pública se trabajan por separado.

**Spec:** [Alcance y pruebas](spec.md)

## Forma de trabajo

Contrato primero. Cada tarea usa una copia de main, la pareja aprobada, prueba de regresión, cambio, compilación y comprobación visual. Hacer la revisión conjunta cuando se complete el alcance. No modificar el front compartido si hay una sesión de Vite activa. Mantener las decisiones 331 y 335 y la prueba física diferida.

| Trabajo | Estado |
|---|---|
| K0 y K1 | Contrato de las dos primeras pantallas contrastado. Sin operación nueva |
| B1, F1 y F2 | Configuración e Inicio de Organización. Guardado, conflicto de edición y consulta de pendientes comprobados con servidor en escritorio y teléfono emulado |
| F3 | En curso, Dominios y Página pública |
| F4–F8 | Pendientes |
| Revisión y verificación | Pendientes |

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
