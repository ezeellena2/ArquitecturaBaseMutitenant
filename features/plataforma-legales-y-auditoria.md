---
title: "Legales y auditoría"
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/plataforma/documentos-legales) · [Recorridos de QA](/manual/pruebas/index)</Tip>

**Revisado:** 2026-12-13

La publicación de documentos legales y la auditoría de seguridad que une eventos e ingresos. El panorama del área está en el [resumen](/features/plataforma).

## Documentos legales

- **Rutas:** `GET /api/platform/legal-documents`, `GET /{id}` y `POST`, con `platform.legal.manage`. El POST lleva Idempotency-Key y responde 201 con el id y el número.
- **Versión nueva:** publicar crea una versión nueva e inmutable de Términos o Privacidad. El número es el último del tipo más uno, bajo un lock por tipo; ninguna versión se edita ni se borra.
- **Qué pide:** el texto en cada cultura habilitada y la fecha civil de vigencia, de hoy en adelante en la zona del operador. No pide motivo.
- **Efecto:** desde su vigencia, todas las cuentas tienen que aceptarla, operadores incluidos; una versión futura todavía no obliga. La aceptación está en [Identidad](/features/identidad).
- **Evento:** `LegalDocumentPublished`, con tipo, versión y vigencia, sin el texto.

## Auditoría de seguridad

- **Rutas:** `GET /api/platform/audit` y `/{id}`, con `platform.audit.read`. Unen los `SecurityEvent` y los ingresos de `identity.LoginAudits`, del más nuevo al más viejo, con cursor por fecha e id y sin totales.
- **Filtros:**
  - período: hoy en la zona del operador, 7 días, 30 días o todo;
  - tipo (`PlatformAuditCategories`): ingresos, organizaciones, cuentas, operadores o configuración;
  - organización y cuenta;
  - búsqueda por motivo y nombres.
- **Opciones de organización:** `GET /api/platform/audit/organizations/paged` trae las organizaciones que aparecen como destino, con el mismo permiso y sin pedir `tenants.read`. La ruta `/organizations` sin paginar queda obsoleta.
- **Qué muestra cada fila:** qué pasó (traducido), sobre qué, quién y con qué rol («Operador», «Automático» o «Persona»), el motivo y la IP tapada. IPv4 conserva tres octetos; IPv6, los primeros 48 bits.
- **Lo que nunca muestra:** correos, teléfonos, códigos ni enlaces completos.
- **Ingresos:** sin IP; dicen el método o el error. Suman los del segundo factor (configurar el autenticador y confirmar una acción). Se conservan `loginAuditRetentionMonths` meses, salvo el último de cada cuenta ([ADR 0062](/decisions/0062-retencion-de-los-datos-del-ingreso)). Los textos de los ingresos por WhatsApp los aporta el módulo (`IAuditTextSource`).
- **Diff del evento:** el `SecurityEvent` guarda el diff técnico (`before`/`after`). Admite solo booleanos, cantidades, enums e instantes UTC; nunca nombre, correo, dominio ni contenido de la página. El motivo va aparte.
- **Auditoría de la organización:** muestra las acciones de Plataforma sobre ella (hoy, aprobarla) con fecha y cambio de estado. Nunca muestra el operador, el motivo ni la IP (`OrganizationAuditReader`, [Organizaciones](/features/organizaciones)).
