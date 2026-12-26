---
title: "Legales y auditoría"
icon: "scale"
description: "Los términos que se publican y el registro de lo que hizo cada operador."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/plataforma/documentos-legales) · [Recorridos de QA](/manual/pruebas/index)</Tip>

La publicación de documentos legales y la auditoría de seguridad que une eventos e ingresos. El panorama del área está en el [resumen](/features/plataforma).

## Documentos legales

**Cómo se publica una versión nueva y qué le pasa a cada persona:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Un operador publica el texto y la fecha de vigencia"] --> B["Queda una versión nueva, que no se edita"]
  B -->|"Antes de la fecha"| C["Todavía no obliga a nadie"]
  B -->|"Desde la fecha"| D["Cada cuenta tiene una versión por aceptar"]
  C -->|"Llega la fecha"| D
  D --> E["Hasta aceptarla, solo puede leerla y aceptarla"]
  E -->|"La persona acepta"| F["Sigue usando la aplicación"]
```

- **Rutas:** `GET /api/platform/legal-documents`, `GET /{id}` y `POST`, con `platform.legal.manage`. El POST lleva Idempotency-Key y responde 201 con el id y el número.
- **Versión nueva:** publicar crea una versión nueva e inmutable de Términos o Privacidad. El número es el último del tipo más uno, bajo un lock por tipo; ninguna versión se edita ni se borra.
- **Qué pide:** el texto en cada cultura habilitada y la fecha civil de vigencia, de hoy en adelante en la zona del operador. No pide motivo.
- **Efecto:** desde su vigencia, todas las cuentas tienen que aceptarla, operadores incluidos; una versión futura todavía no obliga. La aceptación está en [Identidad](/features/identidad).
- **Evento:** `LegalDocumentPublished`, con tipo, versión y vigencia, sin el texto.

## Auditoría de seguridad

Para buscar un cambio, seguí [Auditoría de Plataforma](/manual/plataforma/auditoria). Para probar la separación entre accesos, compará [la habilitación de un módulo](/manual/pruebas/plataforma#el-cambio-de-módulo-y-lo-que-ve-la-organización) con [la aprobación de una organización](/manual/pruebas/organizacion#auditoría-de-la-organización).

- **Rutas:** `GET /api/platform/audit` y `/{id}`, con `platform.audit.read`. Unen los `SecurityEvent` y los ingresos de `identity.LoginAudits`, del más nuevo al más viejo, con cursor por fecha e id y sin totales.
- **Filtros:**
  - período: hoy en la zona del operador, 7 días, 30 días o todo;
  - tipo (`PlatformAuditCategories`): ingresos, organizaciones, cuentas, operadores o configuración;
  - organización y cuenta;
  - búsqueda por motivo y nombres.
- **Opciones de organización:** `GET /api/platform/audit/organizations/paged` trae las organizaciones que aparecen como destino, con el mismo permiso y sin pedir `tenants.read`. La ruta `/organizations` sin paginar queda obsoleta.
- **Lista y detalle.** La fila muestra fecha y hora, qué pasó, sobre qué, quién y el motivo. El detalle agrega el rol («Operador», «Automático» o «Persona») y la IP tapada si está disponible. IPv4 conserva tres octetos e IPv6, los primeros 48 bits.
- **Módulos.** El interceptor exige un evento `TenantFeaturesChanged` con motivo en la misma transacción y excluye `TenantFeature` del historial privado. En Plataforma se filtra por **Organizaciones**. Lo comprueban `PlatformFeatureAdministrationTests` y, para la aprobación visible en la organización, `OrganizationAuditTests`.
- **Lo que nunca muestra:** correos, teléfonos, códigos ni enlaces completos.
- **Ingresos:** sin IP; dicen el método o el error. Suman los del segundo factor (configurar el autenticador y confirmar una acción). Se conservan `loginAuditRetentionMonths` meses, salvo el último de cada cuenta ([ADR 0062](/decisions/0062-retencion-de-los-datos-del-ingreso)). Los textos de los ingresos por WhatsApp los aporta el módulo (`IAuditTextSource`).
- **Diff del evento:** el `SecurityEvent` guarda el diff técnico (`before`/`after`). Admite solo booleanos, cantidades, enums e instantes UTC; nunca nombre, correo, dominio ni contenido de la página. El motivo va aparte.
- **Auditoría de la organización:** del registro de seguridad de Plataforma incorpora la aprobación con fecha y cambio de estado. Se ve sin búsqueda de texto ni filtro de persona, en el tema Organización o con todos los temas. La entrada omite el operador, el motivo y la IP (`OrganizationAuditReader`, [Organizaciones](/features/organizaciones)).

---

*Revisado el 13/12/2026.*
