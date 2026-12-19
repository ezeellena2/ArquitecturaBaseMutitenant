# V7B · Usuarios de Organización

**Estado:** pendiente · etapa en curso. Se retira cuando se cierre el código y la verificación pase al backlog.

**Cierre visual aprobado · 19/12/2026.** [Decisión 329](formularios/v7b-usuarios.md#cierre-visual-de-usuarios). La aprobación de diseño de Usuarios en Genérico habilita el recorrido visual V7C. F3 debe adaptar la aplicación a las referencias 325, 328 y 329 antes de considerar el piloto listo.

**F1 · Marco aprobado el 19/12/2026.** [Decisión 328](formularios/v7b-usuarios.md#marco-de-navegación-aprobado). Usar los casos 10 a 14 y 24 al comparar U01 a U30. Mantener I01 e I08 para la barra de Plataforma. Es un control del piloto y conserva el orden de V7C a V7H.

**Diseño actualizado el 18/12/2026.** Para F3 y la comparación visual usar la [decisión de lista compacta](formularios/v7b-usuarios.md#referencia-visual-aprobada-el-18122026). Comparar consulta rápida y edición por separado. V2A y V6A conservan las situaciones adicionales. El piloto previo sirve de contraste. La aprobación visual deja pendiente la adaptación de la aplicación.

**Referencias vecinas.** [Siete listas aprobadas](formularios/v7b-usuarios.md#siete-listas-de-accesos) para comprobar continuidad de navegación. Su adopción queda fuera del piloto de Usuarios.

**Control transversal de diseño.** [Decisión 327](formularios/v7b-usuarios.md#listas-de-las-tandas-02-a-04). Usar la pareja de consulta correspondiente y sus antecedentes al contrastar la navegación. Incluir lateral expandido y contraído con el submenú activo, cierre independiente y regreso por Más en teléfono. La aprobación de las 91 parejas no agrega programación al piloto.

**Spec:** [v7b-usuarios.md](formularios/v7b-usuarios.md)

## Forma de trabajo

Contrato primero. Aplicar [el plan de adopción](2026-12-18-v7a-modernizacion-visual.md) a la navegación de Plataforma y las dos rutas de Usuarios. Una entrega reversible, sin habilitar el resto de la modernización.

| Trabajo | Estado |
| --- | --- |
| K0, K1 y B1 | Registro y contraste del contrato hechos. Sin cambios en la API. |
| F1–F3 | Implementados. La lista y la ficha comparten las variantes optativas. El resumen usa los conteos globales del servidor. No se infiere un total de entregas inciertas a partir de una página. |
| Código listo | Pendiente de la revisión y las suites completas del conductor. |
| Verificada | Pendiente de la puerta sobre el corte. Los controles dirigidos no acreditan el cierre. |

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

En `UserDetailPage.tsx` la quita de una empresa aún guarda al seleccionar. Para U15 y M18 probar primero en `UserDetailPage.test.tsx` apertura y cancelación sin escritura, confirmación por identidad y versión con un solo guardado, preservación de otras asignaciones, rechazo concurrente, vuelta del foco y resultado visible sobre el pie. Mantener U14 separado.


Aplicar los patrones de [V7A](formularios/v7a-modernizacion-visual.md) a UsersPage, columns y UserDetailPage. Conservar la tarjeta anterior para otros consumidores. Verificar con los tests homónimos, app.test.tsx y lists.test.tsx.

## IA, reportes y MCP de la etapa

Conservar las propuestas, confirmaciones y lecturas del contrato. Sin capacidades, reportes, canales ni exposición adicional.

## Revisión y cierre

Revisar doble envío, acceso perdido, datos de otra organización, foco y retorno. Actualizar el manual de Usuarios y el criterio de la variante. Los hitos de código y verificación requieren sus respectivas revisiones.

## Verificación de la etapa v7b-usuarios

Comparar lista y detalle V2A y V6A en Genérico, Nexobyte, Tower Travel y Del Sud. Probar 1440, 768, 390 y 320, U01–U29, U30, ida y vuelta, conflicto y consulta de solo lectura. Galería con datos ficticios y recorrido del piloto. Separar la verificación con servidor y teléfono físico de la galería.

Desde el front, `node scripts/estudio-diseno/prueba-usuarios.mjs` contrasta las cuatro vistas de referencia, la navegación, las muestras reparadas y cuatro situaciones en inglés. `node scripts/recorrido-usuario.mjs --etapa=v7b-usuarios` crea sesiones aisladas por ancho para los estados de entrega, la confirmación de reenvío, la apertura de la ficha y el regreso a la consulta. Completar la matriz de situaciones de V7A y los controles físicos antes de extender la adopción.

## Relación con otras etapas

Usa BASE12 y la referencia de diseño V7A. Deja variantes de presentación optativas para las áreas posteriores.

## Cambios al contrato

Sin cambios HTTP.
