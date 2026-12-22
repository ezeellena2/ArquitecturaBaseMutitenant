# V7B · Usuarios de Organización y navegación de Plataforma

**Estado:** en curso · piloto integrado. V7B-INTEGRADO cubre el código y el manual. Queda diferida la verificación con lector en teléfono físico.

## Qué leer

[Referencia V7A y matriz O1–O9](../v7a-modernizacion-visual/spec.md), [Organizaciones](../../../../features/organizaciones.md), [Roles](../../../../features/roles.md), [permisos](../../../../rules/permisos.md) y [regla por operación](../../../../guides/nuevo-desarrollo.md#matriz-por-operación). Usar la sección Usuarios de la documentación de V7A del front.

## Pantallas

En los dos tamaños, V2A-Usuarios y V6A-A02 corresponden al listado. V2A-Usuario y V6A-A03 completan la ficha. La regresión V2F-Consultas cubre la barra inferior de Plataforma. El control U30 es transversal. No crear otra ruta.

### Aplicación del cierre transversal

La [revisión del piloto](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2b61f441081fb29e0d160a46b835b04415f6e692/docs/design/estudio/V7A/piloto.md#adopción-pendiente) distingue la primera implementación del resultado requerido. Para contrastar F3 usar las 53 situaciones de composición por tamaño en Genérico y trasladar el comportamiento a las otras tres marcas. Las 29 situaciones base no incluyen los cuatro perfiles de U30 ni M1–M20.

- En lectura, nombre e iniciales o Enter abren la consulta con los datos autorizados. Ver detalle ofrece el mismo destino cuando hay menú. Si solo se puede consultar, omitir ⋮. Mantener accesible la ruta directa autorizada. Devolver foco al origen o a la fila vecina si se retiró.
- En gestión, abrir la sección de edición correspondiente desde el menú. Comprobar acciones en miembro activo, de baja, pendiente de borrado, invitación vigente y vencida. Una invitación sin identificador no se revoca ni se reenvía. Consultar nunca guarda, reenvía ni acepta una propuesta.
- Si se pierde lectura o cambia la organización, cerrar y retirar datos incluso con la solicitud anterior en curso. Si se pierde gestión, retirar sus acciones y confirmar de nuevo los permisos antes de cualquier escritura. Para U15 mantener identidad de miembro, versión y empresa del diálogo sin recalcular la intención sobre otro registro.

### Marco de navegación aprobado

Decisión 328 del 19/12/2026. En Genérico se aprueba el recorrido de 37 situaciones en escritorio y celular. En el front rigen `docs/architecture/tema.md` y la matriz MN de `docs/design/estudio/V1E-Sistema/pruebas.md`. El recorrido se identifica por su posición en la revisión. Los números no son rutas ni nuevas parejas.

| Casos del marco | Alcance aprobado |
| --- | --- |
| 01 a 08 · Personal | Inicio, Mensajes, vuelta del hilo, Mi cuenta, perfiles, avisos, Asistente y ausencia de módulos |
| 09 a 16 · Organización | Inicio, Usuarios, lateral contraído, submenú cerrado con búsqueda, acciones, consulta, Roles y Empresas |
| 17 a 25 · Organización | Chats, hilo, administración de WhatsApp, formularios, exploración de otro panel, auditoría, perfiles, solo lectura y ausencia de módulos |
| 26 a 30 · Plataforma | Inicio, Gestión de organizaciones, Cuentas, Recuperaciones y Consultas |
| 31 a 37 · Plataforma | Administración, número, uso del Asistente, cuenta del operador, sin módulos, solo lectura de cuentas y avisos |

Para F1 y F3 superponer los casos 10 a 14 sobre Usuarios-Compacta y M-Usuarios-Compacta. Comparar con 24 para lectura sola. Al entrar a la edición mantener Administración y Gestión de usuarios. Desde una ficha abierta directamente volver al listado del acceso vigente. Contrastar 30, 35 y 36 para la barra inferior. El selector de escenarios de revisión queda fuera del producto.

La decisión fija la composición del marco. La lista y las operaciones siguen 325 y U30.

### Cierre visual de Usuarios

Decisión 329 del 19/12/2026. Se aprueban 53 situaciones en Genérico, escritorio y celular. El índice de referencia es `docs/design/estudio/V7A/piloto.md` del front. U01 a U29 combinan las cuatro parejas de origen con el marco y la consulta compacta. U30A a U30D separan lectura, invitación, gestión y ambas facultades. M1 a M20 cubren consulta, acciones, filtros, regreso, revocación de acceso, conflicto, propuesta del Asistente y aportes de WhatsApp y Formularios.

**Quita de empresa, U15 y M18.** En la ficha de Usuarios, elegir la acción abre una confirmación con persona, empresa y efecto. Conservar las otras asignaciones, también las inactivas, y la pertenencia a la organización. Cancelar, cerrar o pulsar Escape conserva la ficha y el foco sin enviar. Al confirmar revalidar autorización, versión y vínculo, impedir doble envío y usar el guardado existente. Tras el éxito mostrar la ficha actualizada y el aviso por encima de las acciones. Ante conflicto o pérdida del permiso, evitar éxito local y reintento automático. Separar de U14, que afecta la organización. La decisión se limita a esta ficha.

El alta del piloto usa correo. U27 muestra una invitación existente por teléfono. M19 requiere el aporte de WhatsApp y permiso para invitar. M20 corresponde a la pestaña Datos de Formularios con acceso de gestión. No se agregan operaciones, rutas ni canales. La aplicación sigue pendiente de adaptación y pruebas en las cuatro marcas.

### Referencia visual aprobada el 18/12/2026

Decisión 325. En el Estudio del front prevalecen `Usuarios-Compacta` y `M-Usuarios-Compacta` para la presentación de la lista, el menú y la consulta rápida. Ambos recorridos «Usuarios · Lista compacta» tienen siete pasos. Genérico, Nexobyte, Tower Travel y Del Sud. Las fuentes V2A y V6A conservan los estados complementarios, la edición y el regreso. La nueva referencia de diseño queda pendiente de implementación.

- Nombre o iniciales abren la lectura del registro en contexto. Se omite el ojo. En escritorio se ve también empresa. En celular se priorizan identidad, punto de activo o excepción textual y ⋮. En la consulta se recuperan todos los datos autorizados, incluidas empresas, roles, entrega y vencimiento cuando correspondan.
- El menú ofrece Ver detalle. Para miembros con gestión agrega Editar acceso, Administrar roles, Administrar empresas y las acciones de estado y quita. Reactivar reemplaza a Dar de baja en inactivos. En borrado pendiente solo consulta y eventual quita. En invitaciones, roles y empresas dependen de gestión, reenvío y revocación de permiso e identificador vigentes. Con lectura sola alcanza el nombre.
- Las opciones de administración llevan a los controles existentes. El gesto de consulta nunca modifica datos. Mantener el flujo de confirmación, protección del último dueño y de la propia cuenta, restricciones de asignación, versión y separación de permisos por operación. No trasladar estos menús a operadores de Plataforma.

### Siete listas de accesos

Decisión 326 del 18/12/2026. Referencia visual posterior de las familias vecinas, fuera de la implementación del piloto. En el front, `docs/design/estudio/Accesos-Compactos/README.md` detalla la correspondencia. En `docs/design/recorridos/` usar `accesos-compactos-escritorio.json` y `accesos-compactos-telefono.json`, de 28 pasos cada uno. Genérico, Nexobyte, Tower Travel y Del Sud. Los siete ids llevan el prefijo adicional `M-` para celular.

| Origen | Consulta aprobada | Control |
| --- | --- | --- |
| V2A-Roles | LC1-Roles | Ámbito del homónimo y protección del rol en uso |
| V2A-Cuentas | LC1-Cuentas | Cuenta propia, suspensión, baja e invitación |
| V2A-Operadores | LC1-Operadores | Filtro de Cuentas. Permisos individuales, separar quita del operador y borrado de cuenta |
| V2B-Empresas | LC1-Empresas | Conservar identidad y situación de la empresa |
| V2B-Miembros | LC1-Miembros | Último administrador y vínculo de la empresa seleccionada |
| V2B-Roles | LC1-RolesEmpresa | Solo roles del ámbito de la empresa |
| V2B-Organizaciones | LC1-Organizaciones | La ficha de Plataforma respeta el estado de alta y no inicia sesión en la organización |

La lista, el menú permitido y la consulta rápida se superponen a la referencia previa. La edición, los permisos efectivos, las confirmaciones, las rutas y los contratos se conservan. Probar acceso parcial y solo consulta en ambos anchos. La aprobación de diseño no acredita implementación.

### Listas de las tandas 02 a 04

Decisión 327 del 19/12/2026. Aprobación en Genérico, escritorio y celular. El Estudio conserva las otras tres marcas para contrastar. Se actualizan 91 referencias de consulta fuera de la implementación del piloto. Cada carpeta de `docs/design/estudio/` del front incluye el manifiesto, las parejas, el índice por tarea y la correspondencia con sus originales. Para cada origen se antepone el prefijo indicado. Al id resultante se le antepone `M-` en celular. En `docs/design/recorridos/` se completa el nombre con `-escritorio.json` o `-telefono.json`.

| Tanda | Parejas | Prefijo | Carpeta | Recorrido y pasos por dispositivo |
| --- | ---: | --- | --- | --- |
| 02 · Actividad y vencimientos | 27 | `LC2-` | `Actividad-Compacta` | `actividad-compacta` · 95 |
| 03 · Comunicación y atención | 35 | `LC3-` | `Comunicacion-Compacta` | `comunicacion-compacta` · 130 |
| 04 · Formularios e integraciones | 29 | `LC4-` | `Formularios-Compactos` | `formularios-compactos` · 112 |

**Controles comunes.** Abrir el mismo registro por el nombre y por ⋮. Mantener estado, página, orden, filtro y foco al volver. Sin acción adicional basta la consulta. La selección directa en LC4-V4C-Opciones preserva el propósito del campo. En comunicación se abre el hilo o el aviso. Comprobar la revocación en origen antes de entregar información o confirmar un cambio. Las consultas de Plataforma y Organización conservan sus límites. La documentación de la pantalla original sigue vigente para edición, confirmación, error, espera y reintento.

**Navegación.** En escritorio validar el lateral con su panel contextual abierto al entrar en una ruta de panel. El cierre del panel y la contracción del lateral se controlan por separado. Contrastar Gestión de formularios, Administración y Gestión de Plataforma. El ejemplo público, Inicio y Personal siguen su propio marco. En teléfono comprobar las entradas inferiores y Más. La referencia está en `docs/design/estudio/revision-compacta.md` y `docs/architecture/tema.md` del front.

**Cruces.** LC4-V6A-A04 y LC4-V6A-A05 precisan la entrega de invitaciones de las listas de la tanda 01. Contrastar LC2-V2E-Historial en resultado incierto, LC3-V3B-Bandeja frente al destino autorizado y LC4-V6C-C11 en la separación de credenciales entrantes y MCP externo. V6A-A21 sigue como control de trece situaciones. Conservar la matriz por operación, la confirmación humana, los permisos y los contratos de cada área. El diseño no habilita operaciones ni acredita la verificación funcional.

## Contrato

Conservar íntegra la [matriz vigente](../v7a-modernizacion-visual/spec.md#contrato). Acceso Business con users.read para lista, conteos y ficha. users.invite para emitir, reenviar o revocar. users.manage para cambios de rol, estado y quita de miembro. companies.read para filtrar por empresa. No mezclar roles de empresa con permisos de Organización. Identidad del recurso y autorización vigentes al ejecutar. El backend decide los rechazos y la versión.

## Datos

Sin tablas, colas, migraciones ni cambios en caché distribuida. El estado del listado pertenece al acceso activo. Mantener filtros, orden y regreso. Distinguir estado, entrega y vencimiento. No disparar una escritura al montar o cambiar de marca. Conservar versión, idempotencia y errores existentes.

## Pasos

K0 y K1 comprueban alcance y registro. B1 contrasta el servidor. F1 corrige la navegación y la galería. F2 iguala las facultades de ficha y lista con el servidor. F3 aplica la variante común y comprueba la vuelta a la consulta. Ver [plan](plan.md) y las pruebas de V7A.

## Acciones del asistente

Conservar [la matriz de operaciones y canales](../v7a-modernizacion-visual/spec.md#acciones-del-asistente). Voz y texto respetan el contexto, la cuenta registrada y la autoridad efectiva al descubrir, ejecutar y entregar. Mantener las propuestas users.invite@1, users.edit@1 y users.remove@1 con su confirmación en la interfaz. Reenvío y revocación conservan la decisión humana. La ayuda puede orientar al destino autorizado. Ninguna ampliación de MCP, reportes o acciones por un cambio visual.

## Qué verificar al arrancar

Contrastar listados y detalle con los permisos independientes y la empresa elegida. Comprobar que el marco conserva las cinco entradas de Plataforma. Revisar la galería ante consultas no simuladas.

## Cómo se cierra

Contrastar los cuatro pares y la navegación con las cuatro marcas. Validar la ficha y el manual, los límites de acceso y las pruebas del plan. No acredita cambios de otras etapas ni la ejecución de servicios externos.
