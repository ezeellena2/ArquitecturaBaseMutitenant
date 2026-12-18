# P7 · Verificación integral y salida

**Estado:** pendiente · propuesta sin autorización de implementación. [Plan maestro](2026-12-18-ia-plan-maestro.md).

**Spec:** [P7 · contrato y escenarios](formularios/ia-p7-integracion.md)

Probar el circuito completo con permisos reales, fallos y recuperación antes de habilitarlo. Alcance original · IA-12 · A1–A5 y B1/F1–B12/F12.

## Forma de trabajo

Consolidar la verificación por entrega y hacer una sola pasada integral al final. No repetir suites por cada arreglo. Referencias de partida · Api.IntegrationTests/Tenancy y test-e2e-real-assistant.mjs.

## Contrato

Aplicar el [contrato transversal de identidad por canal](formularios/ia-p1-capacidades-parte-identidad.md) en la tarea «Corte en vuelo».

Aplicar [un motor de preguntas, varios canales](2026-12-18-ia-plan-maestro.md#un-motor-de-preguntas-varios-canales). Ver la tarea Regresión contextual y el alcance específico de la spec. Se conserva la funcionalidad del área con el panel cerrado o el módulo apagado.

Congelar el corte y la matriz de compatibilidad. No introducir privilegios ni rutas para facilitar pruebas.

## Tareas

| ID | Responsable | Trabajo y prueba de aceptación | Estado |
|---|---|---|---|
| K0 | Contrato | Revisar entregas verificadas, licencias y configuraciones de prueba, modelos calificados y clientes admitidos. Registrar explícitamente cualquier tramo simulado o bloqueado. No confundir con el cierre original E12–E25. | Pendiente |
| K1 | Contrato y diseño | Vincular cada escenario R1–R8 con su caso positivo, denegación y recuperación. Partir de AssistantDurableAuthorizationTests y las pruebas de cada entrega. Distinguir evidencia simulada de la obtenida en el entorno objetivo. Fijar el contrato, la matriz y las diferencias de diseño antes de dividir tareas. | Pendiente |
| Integral | Back y front | Extender tests de integración por área y scripts/test-e2e-real-assistant.mjs y recorrido-usuario del front con los 18 pasos, datos ficticios y aserciones de efectos. Reusar los casos dirigidos sin repetir suites por arreglo. | Pendiente |
| Aislamiento | Back | En Api.IntegrationTests/Tenancy y pruebas de autorización ejecutar los negativos de esta spec con dos réplicas, cambios de permiso y pérdida parcial de Redis. | Pendiente |
| Recuperación | Infraestructura | Con dobles de Meta, modelo, OAuth y túnel probar pico concurrente, retiro de módulo, recuperación de cola sin sondeo, dos versiones y vuelta a la anterior sin ampliar permisos. | Pendiente |
| Experiencia | Front y diseño | Cruzar galerías, guías y pruebas de los estados de los 134 pares. Probar en teléfono, escritorio y cuatro marcas. Mostrar cada diferencia pendiente con destino y responsable. | Pendiente |
| Salida | Responsables de área | Revisar la arquitectura y el manual de cada tarea. Aislar capacidades pendientes, ensayar suspensión y recuperación, y hacer la pasada integral con el usuario. Publicar solo lo verificado. | Pendiente |
| Regresión contextual | QA de ambos repos | Añadir al E2E dirigido los recorridos ia-contexto y el caso combinado con dobles. Comparar canales con y sin referencia, proveedor caído, módulo retirado y confirmación duplicada. Mantener los 18 pasos integrales y todas las pruebas de aislamiento. | Pendiente |
| Corte en vuelo | QA, seguridad y canales | En Api.IntegrationTests/Tenancy y los recorridos de identidad ejecutar revocación entre réplicas, caché degradada, entrega parcial y desconexión del proveedor. Medir consultas y efecto único. Comprobar que las otras organizaciones continúan sin interrupciones. | Pendiente |
| Cierre | Responsables de área | Actualizar guías de operación, recuperación, soporte y manual de cada área. Comprobar enlaces, caso «Para probar», manual por acceso y publicación en Mintlify cuando se entregue la funcionalidad. | Pendiente |

## Texto para los chats

**En cada tarea, también al retomarla.** Aplicar [revisión previa y alternativas](formularios/ia-p0-preparacion.md#revisión-previa-por-tarea) para P7. Leer las fichas de las rutas tocadas y vincular la operación con un ejemplo real, su prueba y el control manual que falte. Conservar las decisiones vigentes.

- **Contrato.** «Leé el maestro, ia-p7-integracion y sus referencias. Confirmá K0 y K1 del tramo autorizado. Detené solo el tramo sin evidencia o decisión, sin ampliar alcance».
- **Back.** «Aplicá el contrato para los escenarios de aislamiento y recuperación. Seguí las filas de back y compartidas. Probá denegación y recuperación en la capa dueña. No uses proveedores reales sin permiso».
- **Front.** «Usá el contrato y las guías propio, operacion, constructor, mcp, dueno, empleado, admin, flujoorg, flujoplat, datosorg, datosplat, atencion, operador, agente. Cubrí los estados asignados a P7 en ambos anchos, permisos y errores, preservando los tableros aprobados. Probá también la navegación directa.»

## Revisión y cierre

Revisar uso real, entradas hostiles, volumen, reglas y diferencias con la spec. Revisión adversarial de las filas que toquen identidad, permisos, efectos externos, datos o aislamiento. Aplicar [cierre común](2026-12-18-ia-plan-maestro.md#cierre-y-regresiones). No acreditar un caso pendiente con un doble de proveedor.

## Verificación de la etapa

Comprobar Las nueve parejas IA-Id y M-IA-Id en las guías ia-identidad-escritorio e ia-identidad-telefono. Verificar la denegación con permisos retirados en el caso de esta etapa.

Sumar las ocho parejas IA-Ctx y M-IA-Ctx en las guías ia-contexto-escritorio y ia-contexto-telefono del Estudio. Probar volver y quitar referencia sin guardar ni perder filtros. Contrastar interfaz, voz y texto con la misma autorización donde corresponda. Distinguir simulación, experiencia en dispositivo y prueba real.

Realizar la pasada completa con el usuario y credenciales de ensayo autorizadas. Registrar resultado por capacidad, cliente, motor y modalidad. Los defectos bloqueantes impiden habilitar la porción afectada y el cierre integral mientras persistan.

Usar en el front scripts/test-e2e-real-assistant.mjs, scripts/recorrido-usuario.mjs y scripts/capturar-etapa.mjs. Incorporar antes el mapeo de ia-p7-integracion a las guías y tableros del inventario, sin asumir que el selector ya admite la clave. Galería a 1440, 390 y 320, con revisión intermedia a 768.

## Relación con otras etapas

Diseñar los casos desde P0 y completar por cortes de P1–P6. La prueba integral completa depende de todas las capacidades incluidas. Una entrega parcial identifica lo pendiente con dueño.

## Cambios al contrato

## Para decidir

Recomiendo habilitación progresiva por capacidades comprobadas con lista visible de pendientes. Alternativa, esperar la verificación integral antes de cualquier habilitación.
