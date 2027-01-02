---
title: "ADR 0081 · Almacenamiento híbrido por organización"
sidebarTitle: "Almacenamiento híbrido"
icon: "clock"
---

<Info>
**Estado:** enmendada · **Programada:** parcial (E10-H) · **Aceptada:** 2026-12-12
</Info>

Amplía la topología de la 0008. Está hecho el [contrato](/features/contrato-http#la-organización-no-está-disponible): qué responde el sistema mientras se mudan los datos de una organización o si su base no contesta. Lo demás, con su plan en [E10-H](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/almacenamiento/10-almacenamiento-hibrido/plan.md), está en pausa ([enmienda](#enmiendas)).

## Contexto

Hoy la aplicación trabaja sobre una sola base. Una persona puede acceder a varias organizaciones y a su espacio personal con la misma cuenta. Queremos distribuir la carga y poder dedicar una base o un servidor a una organización conservando esos accesos y el mismo producto.

El esquema indica quién puede ver un dato. Mover todo `tenant` separaría escrituras que hoy se confirman juntas. Por ejemplo, los triggers sobre miembros, roles e invitaciones mantienen las proyecciones de ingreso en `identity`. La revocación de una integración modifica tanto la credencial privada como su secreto global. Un cambio de conexión por petición dejaría además sin resolver los procesos de fondo y el SQL directo.

## Decisión

1. **1A · Datos operativos dedicables.** Identidad, espacios personales del núcleo, organizaciones, empresas, miembros, roles, permisos, invitaciones y administración permanecen centrales. Se conserva el sitio público central. Cada organización tiene un destino operativo activo. Empiezan todas en la base compartida inicial, que también puede alojar el núcleo. Admitimos varias compartidas y bases exclusivas en el mismo servidor o en otro. El código, las funcionalidades y los contratos de negocio son comunes. La ubicación de las interacciones B2C/B2B y de cada operación mixta se resuelve preservando sus garantías antes de separarlas.
2. **2B · Compatibilidad integral al cierre de E10.** Todos los módulos existentes deben funcionar con organizaciones en ambos modos y después de trasladarlas en ambos sentidos. Un primer flujo sirve para probar el diseño. El cierre exige verificar también los restantes, los trabajos y la recuperación.
3. **3A · Mantenimiento por organización.** Durante el traslado se suspende el acceso operativo de esa organización, incluidas las lecturas. Los demás accesos independientes continúan. Solo una ubicación puede admitir escrituras de negocio y durante la copia ambas quedan cerradas al tráfico normal.
4. **4A · Herramienta administrativa.** Operadores autorizados preparan, ejecutan, inspeccionan y recuperan traslados mediante comandos auditados. Se separa la interfaz de los casos de uso para poder sumar un panel después. Quedan para otra decisión el panel, la asignación automática, las migraciones en caliente, la replicación geográfica y las instalaciones completamente independientes.

## Consecuencias

- Un dato privado puede permanecer central y conserva su aislamiento. Toda base dedicada mantiene `TenantId`, filtros con nombre, RLS forzado, inmutabilidad, permisos, auditoría y rol restringido. Una dedicación operativa no garantiza exclusividad de identidad, cómputo, Redis ni objetos.
- El acceso autenticado o el ámbito técnico autorizado determina la organización. Infrastructure resuelve después el destino. Una asignación ausente, obsoleta, incompatible o indisponible impide operar. Nunca se elige otra base por defecto ante un error.
- Cada escritura atómica se confirma en una sola base mediante [Guardar](/rules/guardado). Se mantienen juntas las invariantes que exigen consistencia inmediata. Para efectos recuperables se justifica por caso el uso de la mensajería durable de la [0076](/decisions/0076-mensajeria-y-trabajos-programados). Se descartan las transacciones distribuidas y la sincronización diferida generalizada.
- La información operativa puede mudarse sin cambiar IDs ni duplicar cuentas. Su respaldo necesita complementarse con el estado central, los objetos y las claves necesarias. La base central sigue siendo una dependencia común.
- La [regla de persistencia](/rules/persistencia-ef) guía los nuevos desarrollos. El plan fija las pruebas previas a habilitar destinos y las condiciones de recuperación.

## Enmiendas

**2026-12-26 · La mudanza queda en pausa (decisión del usuario).** Pasar los datos de una organización a otra base puede no hacer falta en años. H02 a H10 se programan cuando un cliente lo necesite. Hasta entonces hay una sola base compartida y E10 cierra así: la compatibilidad integral de la decisión 2 deja de ser condición de ese cierre y pasa a serlo de la primera mudanza. Siguen vigentes el contrato, la ubicación de cada dato y los controles que avisan cuando algo nuevo se aparta. [Qué se mantiene y cómo se retoma](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/almacenamiento/10-almacenamiento-hibrido/plan.md#en-pausa).
