# P0 · Preparación, diseño y pruebas técnicas

**Estado:** pendiente · propuesta sin autorización de implementación. [Plan maestro](2026-12-18-ia-plan-maestro.md).

**Spec:** [P0 · contrato y escenarios](formularios/ia-p0-preparacion.md)

Separar las decisiones que necesitan evidencia y conservar cada recorrido al unificar pantallas. Alcance original · Transversal · K0 y K1.

## Forma de trabajo

Preparación documental y pruebas aisladas cuando se autoricen. Cada prueba tiene su propia salida. Sin activar clientes ni cambiar el producto. Referencias de partida · canvas.json y los detectores de scripts/arneses.

## Contrato

El protocolo de cada comparación y los criterios de rechazo están en la spec. El resultado no autoriza implementación.

## Tareas

| ID | Responsable | Trabajo y prueba de aceptación | Estado |
|---|---|---|---|
| K0 | Contrato | Comparar los SHA del informe con main, cotejar contratos, inventario del front y dependencias del coordinador. Confirmar qué K0 ya tiene evidencia reproducible y autorización para cada entorno. | Pendiente |
| K1 | Contrato y diseño | Fijar el protocolo y los umbrales antes de medir. Registrar diferencias antes de dividir trabajo. | Pendiente |
| Mapa | Diseño · front | En docs/design/estudio y recorridos vincular cada estado con conservar, integrar o reemplazar y destino equivalente. Comprobar 117 pares, 862 pasos y aprobación de diferencias. No borrar referencias. | Pendiente |
| Control | Back · herramientas | En scripts/arneses/alinear-etapas y conformidad cubrir claves IA, anexos y ambos anchos. Al aprobar cada etapa, registrar clave y dependencias y actualizar nombre, enlaces y selección de la spec según el maestro. Probar spec ausente, vínculo roto y tablero móvil faltante sin falsos positivos en FRM/WA. H-09. | Pendiente |
| Datos | Back · arquitectura | En el inventario H01 de E10-H clasificar datos de P1–P6, secretos, reservas y evidencias. Revisar H07 para entrega, reintento y cambio de destino. Probar que la recuperación usa el destino vigente. | Pendiente |
| SQL | Back · K0-SQL | KAN-477 y KAN-784 en laboratorio descartable. Ejecutar pasos 1–3 y comparar con consulta de control. Emitir ADR para 322 solo con aislamiento, exactitud, costo y latencia aceptados. Si falla, bloquear solo la variante afectada. | Pendiente |
| OAuth | Back y front · K0-OAuth-MCP | Ensayar paso 4 con entorno de identidad separado. Confirmar matriz cliente × método × acceso, consentimiento y revocación. Un fallo conserva la vía técnica admitida. | Pendiente |
| Salida | Contrato y diseño | Consolidar resultados en ADR, contrato y diferencias de los tableros afectados. Verificar que cada decisión libera únicamente las tareas correspondientes. | Pendiente |
| Cierre | Responsables de área | Actualizar decisiones, guía de túnel y guía de desarrollo. Comprobar enlaces, caso «Para probar», manual por acceso y publicación en Mintlify cuando se entregue la funcionalidad. | Pendiente |

## Texto para los chats

- **Contrato.** «Leé el maestro, ia-p0-preparacion y sus referencias. Confirmá K0 y K1 del tramo autorizado. Detené solo el tramo sin evidencia o decisión, sin ampliar alcance».
- **Back.** «Aplicá el contrato para el mapa y la evidencia de cada prueba. Seguí las filas de back y compartidas. Probá denegación y recuperación en la capa dueña. No uses proveedores reales sin permiso».
- **Front.** «Usá el contrato y las guías propio, operacion, constructor, mcp, dueno, empleado, admin, flujoorg, flujoplat, datosorg, datosplat, atencion, operador, agente. Cubrí los estados asignados a P0 en ambos anchos, permisos y errores, preservando los tableros aprobados. Entregá el mapa sin tocar el producto.»

## Revisión y cierre

Revisar uso real, entradas hostiles, volumen, reglas y diferencias con la spec. Revisión adversarial de las filas que toquen identidad, permisos, efectos externos, datos o aislamiento. Aplicar [cierre común](2026-12-18-ia-plan-maestro.md#cierre-y-regresiones). Una prueba inconclusa sigue pendiente.

## Verificación de la etapa

Reproducir fallo de aislamiento, cliente delegado incompatible y referencia móvil rota. El control detiene la entrega afectada y conserva disponibles las demás.

Validar manifiestos y guías existentes. No corresponde E2E de aplicación para el laboratorio.

## Relación con otras etapas

E10-H para las decisiones de datos. Diseño, pruebas SQL, herramientas y OAuth avanzan de forma independiente. P0 entrega a cada plan solo su requisito.

## Cambios al contrato

## Para decidir

Recomiendo una entrada por tarea y conservar los detalles en opciones avanzadas. La alternativa de tres entradas paralelas duplica recorridos. Aprobar las diferencias antes de programar cada pantalla.
