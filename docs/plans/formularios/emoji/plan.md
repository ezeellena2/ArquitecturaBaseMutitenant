# Formularios · emoji de formulario y catálogo · plan

_Fecha de origen · 2026-12-28_

**Estado:** pendiente · KAN-882. [Spec](spec.md) y [orden del traspaso](../../traspasos/23/plan.md). Propuesta pendiente de elección individual y confirmación visual (344 y 347).

## Forma de trabajo

K0 y contrato primero. Back y front en paralelo después del contrato. Prueba que falla, cambio mínimo y build por tarea. [Conductor](../../../guides/conducir-una-etapa.md) para revisión, correcciones, revisión final y cierre. Verificación en un segundo hito. Sin duplicar tickets, integración ni puerta.

## Contrato

### K0 · Pendiente.

Versión efectiva de cada entidad, controles de baja y topes del canal. El selector ya existe en Carpetas. Las carpetas no cambian.
### K1 · Pendiente.

Fijar en OpenAPI los [cuerpos, errores y permisos](spec.md#contrato-), compatibilidad de lectores y prueba de contrato en los dos repos. Revisión adversarial de permisos y versiones.
- **Texto para Contrato.** Tomá KAN-882 con la spec y reglas actuales. Comprobá K0 en el código, cerrá K1 con DTO, validación y fixtures compatibles. Registrá diferencias en Cambios al contrato antes de habilitar escritores.

## Back

### B1 · Pendiente · revisión adversarial.

Agregar dato, permisos, rutas y operación común en FormDefinition.cs, FormCatalog.cs, configuraciones EF y controllers del área. Referencia FormIcon.cs y FormFolderConfiguration.cs. Primero probar migración, snapshot y dos sesiones.
### B2 · Pendiente · revisión adversarial.

Publicar capacidad y lectura con revisión en FormDefinitionActionSource.cs y FormCatalogActionSource.cs. Referencia FormFolderActionSource.cs. Primero probar confirmar tras cambio ajeno.
### B3 · Pendiente · revisión adversarial.

Composición segura del canal tras F1 y B2 en WhatsAppFormCardBuilder.cs y adaptadores de opciones. Referencia WhatsAppFlowBuilder y validadores del canal. Primero probar límite exacto y excedido en cada idioma.

**Texto para Back.** Usá el contrato de KAN-882 y sus fixtures. Seguí las tareas B en orden, aplicá RLS y control de permisos en cada entrega y coordiná capacidades con IA. B3 queda después de F1 y de comprobar el largo del canal.

## Front

### F1 · Pendiente · revisión adversarial de acceso.

Editor, quitar, conflicto y etiquetas. Listas de formularios y catálogos y selector. FolderFields.tsx y EmojiField.tsx. Teclado, 409, sin permiso.

**Texto para Front.** Implementá F1 de KAN-882 solo tras la elección individual, la confirmación visual, K1 y la asignación del coordinador. Reutilizá las parejas confirmadas y las piezas de la spec, probá revocación con pantalla abierta y controlá es/en, tsc y lint. Dejá pruebas y manual junto al cambio.

## IA, reportes y MCP

B2 y F1 cotejan [la matriz](spec.md#acciones-del-asistente-) con el inventario de E1b, identidad por canal y pruebas de cobertura. Confirmar edición de cada recurso, sin nuevo dataset ni escritura externa.

## Revisión y cierre

| Caso | Tareas responsables |
|---|---|
| [EM-01](spec.md#aceptación-de-contrato) | K1, B1, F1 |
| [EM-02](spec.md#aceptación-de-contrato) | K0, B1, B2, F1, B3 |

Controlar permisos, módulos, capas, SOLID, errores y costo con la lista del plan de T23. Actualizar docs/features/formularios-diseno.md, formularios-catalogos.md y whatsapp-flows.md y docs/manual/formularios/publicar.mdx, catalogos.mdx y por-whatsapp.mdx con opcionalidad, conflicto, quitar y omisión por longitud.

## Verificación de la etapa

Con el corte de los dos repos, recorrido Playwright de la galería del área en 1440, 390 y 320 y contraste a 768, cuatro marcas. Cubrir los dos escenarios de aceptación, retorno y teclado. En E10 I1 validar listas y botones en dispositivo con autorización expresa. Probar el retiro del módulo en base vacía.

## Relación con otras etapas

**Usa de las anteriores.** Turno de migración del coordinador. B3 espera medición en simulador y contrato de límites por superficie.

**Deja para las siguientes.** Compuesto de etiqueta acotado del canal y editor común con versión.

## Cambios al contrato

Sin diferencias registradas.

## Para decidir

Elegir si se incorpora KAN-882 y confirmar las tres parejas antes de implementar.
