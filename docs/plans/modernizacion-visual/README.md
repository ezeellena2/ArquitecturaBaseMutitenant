# Modernización visual

Diseños transversales, navegación y adopción por pantalla. V7B a V7H ya están en la aplicación: qué hace cada pantalla lo cuentan sus fichas.

| Trabajo | Estado | Dónde leerlo |
|---|---|---|
| V7A · Plan progresivo de modernización del front | Insumo de lo que falta programar | [Plan](etapas/v7a-modernizacion-visual/plan.md) · [Spec](etapas/v7a-modernizacion-visual/spec.md) |
| V7B · Usuarios de Organización | Código listo | [Organizaciones](../../features/organizaciones.md#consulta-y-acciones-en-pantalla) |
| V7C · Accesos, empresas y organizaciones | Código listo | [Roles](../../features/roles.md) · [Organizaciones](../../features/organizaciones.md) · [Plataforma](../../features/plataforma.md) |
| V7D · Inicio, configuración y gestión | Código listo | [Inicio](../../features/inicio.md) · [Organizaciones](../../features/organizaciones.md#configuración-y-dominios-de-correo) · [Plataforma](../../features/plataforma.md) |
| V7E · Identidad, cuenta y páginas públicas | Código listo | [Identidad](../../features/identidad.md) · [Sitio público](../../features/sitio-publico.md) |
| V7F · WhatsApp, Asistente e integraciones | Código listo | [WhatsApp](../../features/whatsapp.md) · [Asistente](../../features/asistente.md) · [Integraciones](../../features/mcp.md) |
| V7G · Formularios | Código listo | [Formularios](../../features/formularios.md) |
| V7H · Cierre transversal | Código listo | [Resultado del cierre](#resultado-del-cierre) · [Decisión 335](etapas/v7a-modernizacion-visual/spec.md#cierre-visual-de-v7h) |

Los planes y las specs de V7B a V7G se retiraron. Se leen con `git show 02c2b20b0:docs/plans/modernizacion-visual/etapas/v7b-usuarios/spec.md`, cambiando la carpeta: `v7c-accesos`, `v7d-inicio-configuracion`, `v7e-identidad-cuenta`, `v7f-comunicaciones` o `v7g-formularios`. Las aprobaciones de diseño son las [decisiones 325 a 335](../formularios/hoja-de-ruta.md#decisiones-del-traspaso-22).

## Resultado del cierre

| Control | Resultado |
|---|---|
| Pantallas | 2.628 capturas de las 148 pantallas a 1440, 768, 390 y 320, en las cuatro marcas y los dos idiomas. Se corrigieron 73 diferencias. Tres planillas de respuestas se desplazan de costado a propósito |
| Con servidor | 161 pasos en la computadora y 161 en el celular emulado: Formularios, Asistente, Integraciones, Usuarios y accesos, y WhatsApp simulado. Además se buscó romperlos con dos sesiones, permisos retirados, cortes de red y datos inválidos. Lo encontrado se corrigió, salvo lo que quedó en el [backlog](../../backlog.md#rediseño-v7b-a-v7h) |
| Diferido | El control en teléfono físico con lector de pantalla y las parejas que esperan otra etapa o decisión. Están en el [backlog](../../backlog.md#rediseño-v7b-a-v7h) |

## Documentos del área

- [Modernización progresiva de pantallas](plan-maestro.md)
- [Administración global de Plataforma · Diseño V2D](diseno/administracion-global.md)
- [Asistente y Campana · Diseño V2G](diseno/asistente-campana.md)
- [Inicio, navegación y tareas de Plataforma · Diseño V2E](diseno/inicio-navegacion-tareas.md)
- [WhatsApp de Organización, Mensajes y Asistente · Diseño V3A](diseno/whatsapp-organizacion-mensajes.md)
- [WhatsApp de Plataforma · Diseño V2F](diseno/whatsapp-plataforma.md)
- [Modernización visual · Revisión transversal V0 a V4 y preparación de V5 y V6](revision-transversal.md)

[Todas las áreas](../README.md) · [Hoja de ruta](../plan-de-desarrollo.md)
