# V7B · Usuarios de Organización

**Estado:** pendiente · etapa en curso. Se retira cuando se cierre el código y la verificación pase al backlog.

**Spec:** [v7b-usuarios.md](formularios/v7b-usuarios.md)

## Forma de trabajo

Contrato primero. Aplicar [el plan de adopción](2026-12-18-v7a-modernizacion-visual.md) a la navegación de Plataforma y las dos rutas de Usuarios. Una entrega reversible, sin habilitar el resto de la modernización.

## Contrato

### K0 · Referencias y registro

Verificar V7A y BASE12, los pares V2A y V6A y la resolución de la etapa por nombre de plan y spec en scripts/arneses/coordinador. Prueba dirigida en programa.test.mjs.

### K1 · Facultades y datos (R)

Confirmar O1–O9 y U30 de la spec. Preservar los datos y permisos por operación. Ninguna ruta nueva.

## Back

### B1 · Contraste de permisos (R)

Verificar OrganizationUsersController y Permissions, sin modificar los derechos. Comparar la ficha de Organizaciones y las pruebas de OrganizationUsersTests. La acción humana conserva la autorización de servidor.

## Front

### F1 · Marco y galería

Aplicar I01 e I08 en BottomNav y las muestras de galería. Probar cinco destinos a 320, etiquetas completas y foco. Conservar las entradas ajenas al piloto.

### F2 · Invitaciones (R)

Ampliar UsersPage y UserDetailPage con U30. Cotejar las dos acciones de invitación con users.invite. Dar de baja y editar siguen bajo users.manage. Probar las cuatro combinaciones y estados de la invitación.

### F3 · Lista y ficha (R)

Aplicar los patrones de [V7A](formularios/v7a-modernizacion-visual.md) a UsersPage, columns y UserDetailPage. Conservar la tarjeta anterior para otros consumidores. Verificar con los tests homónimos, app.test.tsx y lists.test.tsx.

## IA, reportes y MCP de la etapa

Conservar las propuestas, confirmaciones y lecturas del contrato. Sin capacidades, reportes, canales ni exposición adicional.

## Revisión y cierre

Revisar doble envío, acceso perdido, datos de otra organización, foco y retorno. Actualizar el manual de Usuarios y el criterio de la variante. Los hitos de código y verificación requieren sus respectivas revisiones.

## Verificación de la etapa v7b-usuarios

Comparar lista y detalle V2A y V6A en Genérico, Nexobyte, Tower Travel y Del Sud. Probar 1440, 768, 390 y 320, U01–U29, U30, ida y vuelta, conflicto y consulta de solo lectura. Galería con datos ficticios y recorrido del piloto. Separar la verificación con servidor y teléfono físico de la galería.

## Relación con otras etapas

Usa BASE12 y la referencia de diseño V7A. Deja variantes de presentación optativas para las áreas posteriores.

## Cambios al contrato

Sin cambios HTTP.
