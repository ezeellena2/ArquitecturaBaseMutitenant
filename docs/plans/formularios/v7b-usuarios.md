# V7B · Usuarios de Organización y navegación de Plataforma

**Estado:** pendiente · spec de implementación V7B.

## Qué leer

[Referencia V7A y matriz O1–O9](v7a-modernizacion-visual.md), [Organizaciones](../../features/organizaciones.md), [Roles](../../features/roles.md), [permisos](../../rules/permisos.md) y [regla por operación](../../guides/nuevo-desarrollo.md#matriz-por-operación). Usar la sección Usuarios de la documentación de V7A del front.

## Pantallas

En los dos tamaños, V2A-Usuarios y V6A-A02 corresponden al listado. V2A-Usuario y V6A-A03 completan la ficha. La regresión V2F-Consultas cubre la barra inferior de Plataforma. El control U30 es transversal. No crear otra ruta.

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
