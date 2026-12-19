# V7B · Usuarios de Organización y navegación de Plataforma

**Estado:** pendiente · spec de implementación V7B.

## Qué leer

[Referencia V7A y matriz O1–O9](v7a-modernizacion-visual.md), [Organizaciones](../../features/organizaciones.md), [Roles](../../features/roles.md), [permisos](../../rules/permisos.md) y [regla por operación](../../guides/nuevo-desarrollo.md#matriz-por-operación). Usar la sección Usuarios de la documentación de V7A del front.

## Pantallas

En los dos tamaños, V2A-Usuarios y V6A-A02 corresponden al listado. V2A-Usuario y V6A-A03 completan la ficha. La regresión V2F-Consultas cubre la barra inferior de Plataforma. El control U30 es transversal. No crear otra ruta.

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

## Contrato

Conservar íntegra la [matriz vigente](v7a-modernizacion-visual.md#contrato). Acceso Business con users.read para lista, conteos y ficha. users.invite para emitir, reenviar o revocar. users.manage para cambios de rol, estado y quita de miembro. companies.read para filtrar por empresa. No mezclar roles de empresa con permisos de Organización. Identidad del recurso y autorización vigentes al ejecutar. El backend decide los rechazos y la versión.

## Datos

Sin tablas, colas, migraciones ni cambios en caché distribuida. El estado del listado pertenece al acceso activo. Mantener filtros, orden y regreso. Distinguir estado, entrega y vencimiento. No disparar una escritura al montar o cambiar de marca. Conservar versión, idempotencia y errores existentes.

## Pasos

K0 y K1 comprueban alcance y registro. B1 contrasta el servidor. F1 corrige la navegación y la galería. F2 iguala las facultades de ficha y lista con el servidor. F3 aplica la variante común y comprueba la vuelta a la consulta. Ver [plan](../2026-12-18-etapa-v7b-usuarios.md) y las pruebas de V7A.

## Acciones del asistente

Conservar [la matriz de operaciones y canales](v7a-modernizacion-visual.md#acciones-del-asistente). Voz y texto respetan el contexto, la cuenta registrada y la autoridad efectiva al descubrir, ejecutar y entregar. Mantener las propuestas users.invite@1, users.edit@1 y users.remove@1 con su confirmación en la interfaz. Reenvío y revocación conservan la decisión humana. La ayuda puede orientar al destino autorizado. Ninguna ampliación de MCP, reportes o acciones por un cambio visual.

## Qué verificar al arrancar

Contrastar listados y detalle con los permisos independientes y la empresa elegida. Comprobar que el marco conserva las cinco entradas de Plataforma. Revisar la galería ante consultas no simuladas.

## Cómo se cierra

Contrastar los cuatro pares y la navegación con las cuatro marcas. Validar la ficha y el manual, los límites de acceso y las pruebas del plan. No acredita cambios de otras etapas ni la ejecución de servicios externos.
