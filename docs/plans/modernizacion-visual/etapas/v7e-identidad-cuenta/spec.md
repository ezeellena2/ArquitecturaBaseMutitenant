# V7E · Identidad, cuenta y páginas públicas

_Fecha de origen · 2026-12-23_

**Estado:** cerrado · Código listo. La decisión 332 aprueba el diseño. Los resultados con producto se consignan en el [plan](plan.md).

## Qué leer

[Decisión y alcance](../v7a-modernizacion-visual/spec.md#cierre-visual-de-v7e), [Identidad](../../../../features/identidad.md), [Personal](../../../../features/personal.md) y [Sitio público](../../../../features/sitio-publico.md). En el front, contrastar la tabla E de `docs/design/estudio/V7A/README.md`, el par M- y las variantes del Estudio con `src/app/routes.tsx`. Conservar el marco, la tipografía, el catálogo de marcas y los patrones accesibles de V7B–D donde correspondan.

## Qué se construye

Modernización de los recorridos existentes. La persona puede distinguir dónde entra, qué está verificando, qué acción queda pendiente y adónde volver. El servidor sigue decidiendo si la sesión, el desafío y el destino están vigentes. El formulario tiene prioridad en celular. En escritorio, el paisaje de Genérico acompaña al ingreso. Las otras marcas usan su portada.

## Pantallas

| Parejas | Fuente en el Estudio | Resultado observable |
|---|---|---|
| E01–E09 | V5A A01–A09 | Acceso personal o de empresa, código, regreso del proveedor, restricción, segundo factor, vinculación, respaldo y transición de sesión |
| E10–E15 | V5A A10–A15 | Registro personal o de empresa, verificación, datos de Organización y empresa y resultado del alta |
| E16–E19 | V5A A16–A19 | Contacto anterior, contacto nuevo, verificación y recepción del pedido, sin prometer aprobación |
| E20–E24 | V5B | Invitación, términos vigentes, enlaces de otro acceso y organización no disponible |
| E25–E30 | V5C | Inicio personal, Mi cuenta, agregar y verificar métodos, administrarlos y pedir la baja |
| E31–E33 | V5C | Entrada al Asistente personal, Más, cambio de perfil y avisos personales existentes |
| E34–E37 | V5D | Portada, directorio, sitio publicado y consulta de documentos |
| E38 | V6A A16 | Idioma y zona personal del titular |

Son 38 parejas y 479 situaciones de diseño por dispositivo. Los doce estados de exportación E26.25–E26.36 siguen previstos sin ruta. Una pareja se puede resolver con varias vistas del mismo componente. No contar los estados de diseño como pruebas ejecutadas.

## Contrato

Se mantienen los clientes HTTP, esquemas generados, tiempos de espera, idempotencia, segundo factor y validación del destino. No crear rutas por paso visual. Usar los canales habilitados, las traducciones y las zonas ofrecidas por los servicios. Las restricciones del segundo factor de Plataforma no se trasladan a otras identidades. Un enlace vencido se trata como tal aunque la página se haya renderizado antes de su vencimiento.

## Matriz por operación

| Acción y acceso | Autoridad y referencia | Riesgo y control | Prueba |
|---|---|---|---|
| Ingresar o verificar un desafío | Rutas públicas de identidad y sesión resultante | No pasar el código, el desafío ni el destino de un acceso a otro. No reintentar envíos por render | Cambiar canal, volver, error, expiración, doble clic y espera visible |
| Alta personal o de Organización | Registro correspondiente al acceso elegido | El contacto verificado no acredita por sí solo la creación de una organización | Comprobar cuenta existente, invitación y alta pendiente sin repetir el POST |
| Recuperar acceso | Verificación del nuevo método y resolución posterior de Plataforma | Mantener separado el contacto anterior, no anunciar un cambio ya realizado | Contacto inexistente, código inválido, recepción y consulta posterior |
| Aceptar invitación o términos | Titular, invitación vigente y versión exacta | Leer un documento no lo acepta. Un enlace no otorga acceso adicional | Caducar, sustituir versión, ya aceptado, cuenta distinta y retorno seguro |
| Cambiar de perfil | Perfiles y organizaciones actuales de la sesión | No conservar datos de la sesión anterior ni ofrecer una organización suspendida | Cambiar A por B y volver, revocación y enlace de otro perfil |
| Métodos, preferencia y baja | Titular autenticado. Respetar método administrado y prueba reciente | Diferenciar método, chat y contacto de recuperación. Una baja programada conserva su fecha | Último método, verificación cancelada, idioma y zona personales, baja cancelada |
| Consultar Inicio y avisos | Perfil activo y permiso vigente del destino | Ocultar resultados atrasados. Leer un aviso no resuelve la acción indicada | Abrir un aviso, cambiar perfil y revalidar |
| Consultar directorio y página | Datos publicados por el dueño, host y estado de publicación | No mostrar datos privados ni reutilizar la marca de la publicación anterior | Filtrar, volver del documento, sitio retirado, host desconocido |

## Datos

No hay persistencia nueva. Credenciales, códigos, enlaces de invitación y datos identificatorios se excluyen de capturas, trazas y atributos auxiliares de prueba. No trasladar la preferencia del titular a la Organización. El host público resuelve solo la publicación.

## Pasos

1. Abrir el destino como visitante, titular personal, miembro de una organización o cuenta de Plataforma según la ruta.
2. Confirmar que el encabezado expresa el acceso y la acción. Probar una salida sin completar el trámite.
3. Al cambiar de sesión o de empresa, revalidar destino, enlaces y datos visibles. Si se rechaza, volver a una salida habilitada.
4. Completar el trámite con cuentas ficticias y comprobar el resultado en una nueva lectura. Separar la entrega de un mensaje de su aceptación.
5. Repetir los cruces relevantes desde celular emulado con teclado, retroceso y texto largo.

## Aceptación de contrato

Conservar las operaciones de Identidad. En los flujos con código observar el envío único, el destino enmascarado, la posibilidad real de reintento y la respuesta del servidor. En el subdominio, comprobar que la consulta pública no inicia una sesión de empresa. Un rechazo no se acredita con un mensaje simulado cuando la prueba pide comprobar el permiso efectivo.

## Acciones del asistente

Mantener el descubrimiento y la ayuda contextual ya disponibles con la cuenta y el canal activos. La adopción no incorpora herramientas, permisos, exportaciones ni informes. El Asistente no recibe contraseñas, códigos de acceso ni facultades para aprobar un pedido. E31 reutiliza su anfitrión, sin interferir con la conversación y proveedores del punto 10.

## Qué verificar al arrancar

Confirmar V7D integrado, inventario vigente y cambios de otros chats. Revisar acceso y canales disponibles por marca, rutas de regreso y traducciones. Identificar qué estados son parciales antes de evaluar diferencias. Distinguir controles del navegador, API local y proveedores externos.

## Fuera de esta etapa

Exportación aún sin contrato, nuevo Centro de Notificaciones, panel de trabajos y cambios de política de seguridad. No se conectan proveedores reales. Siguen diferidos dispositivo físico, lector real y zoom nativo.

## Cómo se cierra

Controlar las 38 parejas contra el producto con las exclusiones indicadas. Verificar los recorridos afectados en español e inglés, escritorio y celular, cuatro marcas y anchos de 320, 390, 768 y 1440. Revisar el paso a 767, el foco, la lectura de errores y el regreso. Ejecutar las pruebas de conducta, compilación, lint y controles de manual. Solo la revisión y el CI de coordinación acreditan la integración.
