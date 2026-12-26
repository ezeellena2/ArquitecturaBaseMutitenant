---
title: "Permisos y Plataforma"
sidebarTitle: "Todas las de este tema"
icon: "list"
description: "Quién da permisos y cómo trabaja un operador."
---

- **[Operadores de plataforma](/decisions/0042-operadores-de-plataforma)** (0042, enmendada). Cada operador de Plataforma tiene sus permisos elegidos uno por uno, sin roles, y una cuenta exclusiva: no es persona ni entra a una organización. Se lo invita por correo, y la invitación vence a los 7 días.
- **[Sesión de Plataforma aparte](/decisions/0044-sesion-de-plataforma-aparte)** (0044). La sesión de Plataforma va en su propia cookie, aparte de la de persona y empresa, y las dos conviven. Salir cierra solo su lado; cerrar las sesiones y la baja cierran las dos.
- **[Auditoría de módulos](/decisions/0050-auditoria-global-de-modulos)** (0050). Una entidad global de un módulo (`IGlobalSecurityAudited`) conserva su sello de auditoría y exige un `SecurityEvent` con motivo en la misma transacción, sin que el núcleo conozca el módulo.
- **[Nadie da lo que no tiene](/decisions/0061-nadie-da-lo-que-no-tiene)** (0061). Nadie da lo que no tiene: quien administra roles, personas u operadores solo da o quita permisos y roles que tiene, y solo actúa sobre alguien cuyos permisos tiene todos, en la organización, en cada empresa y en Plataforma.
