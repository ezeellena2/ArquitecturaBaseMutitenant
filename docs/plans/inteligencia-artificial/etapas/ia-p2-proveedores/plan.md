# P2 · Proveedores, privacidad y consumo

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · propuesta sin autorización de implementación. [Plan maestro](../../plan-maestro.md).

**Spec:** [P2 · contrato y escenarios](spec.md)

Elegir modelo, origen de fondos y privacidad, con gasto controlado por organización. Alcance original · IA-02 · B5/F5 y B6/F6.

## Forma de trabajo

Tras autorización, contrato primero y luego back y front en paralelo. Seguir las cinco fases de [conducción](../../../../guides/conducir-una-etapa.md) y los dos hitos del maestro. Cada tarea lleva test dirigido y build del repo afectado. Referencias de partida · AssistantUsageService y OrganizationAssistantUsagePage.

## Contrato

**Aceptación T23 · 28/12/2026.** Añadir al ensayo de proveedores una falla de costos mientras el catálogo responde. Comprobar cuota y gasto sin duplicar consumo al recuperar una llamada.

Aplicar el [contrato transversal de identidad por canal](../ia-p1-capacidades/spec-parte-identidad.md) en la tarea «Titular».

Aplicar [un motor de preguntas, varios canales](../../plan-maestro.md#un-motor-de-preguntas-varios-canales). Ver la tarea Salida y el alcance específico de la spec. Se conserva la funcionalidad del área con el panel cerrado o el módulo apagado.

Aplicar el [contrato de la spec](spec.md#contrato-) y el [contrato común](../../plan-maestro.md#contrato-común). En K1 cotejar rutas, cuerpos, errores, cuotas, permisos, versiones y estados del front con OpenAPI. Mantener el comportamiento anterior hasta habilitar la capacidad.

## Tareas

| ID | Responsable | Trabajo y prueba de aceptación | Estado |
|---|---|---|---|
| K0 | Contrato | Contrastar OrganizationAssistantUsageController, AssistantUsagePolicy, AssistantUsageReader, registration.ts y semántica de permisos implícitos. Preservar acceso de configuradores. El nuevo permiso aislado no concede uso del chat. Confirmar tarifas y retención vigentes antes de habilitar un proveedor. | Pendiente |
| K1 | Contrato y diseño | Separar contrato de modelo, transcripción, credencial y fondos. Contrastar AssistantFinanceTests y AssistantUsagePage.test.tsx con corte antes y después de facturar, cambio de titular y devolución única. Fijar el contrato, la matriz y las diferencias de diseño antes de dividir tareas. | Pendiente |
| Uso | Back y front B6/F6 | Modificar Permissions, resources, seed, AssistantUsagePolicy, controlador y registration.ts. Ampliar AssistantUsageAuthorizationTests y las dos UsagePage con Clara, configuración vigente, operador y acceso por URL ajena. | Pendiente |
| Fondos | Back B6 | En AssistantUsageService, lector y persistencia reservar antes de activar nuevos adaptadores. Ampliar AssistantUsageFinanceTests con dos réplicas, mil solicitudes al último saldo, corte, devolución, moneda, conciliación repetida y clave rotada. | Pendiente |
| Proveedor | Back B5 | En AssistantProviderCatalog e IChatClientFactory probar compatibilidad por propósito, destino fijo y ruta denegada. Ensayar una clave por organización y separación de gestión con dobles. Si cae OpenRouter, otros titulares continúan. | Pendiente |
| Privacidad | Back y front B5/F5 | En política de salida y AssistantSettingsEditor probar cambio a estricta a mitad del turno, historial y salida efectiva a cada destino. Bloquear propagación al segundo proveedor. | Pendiente |
| Panel | Front F5/F6 | En ModelSelect y OrganizationAssistantUsagePage y PlatformAssistantUsagePage probar desglose sin doble conteo, fuente y hora, pendiente, saldo desconocido, presupuesto agotado, conflicto y navegación sin permisos. | Pendiente |
| Salida | Política y experiencia | En la política de salida y las vistas de Uso distinguir titular, propósito y fuente de cada paso. Inspeccionar el cuerpo exacto en dobles para título, contexto, audio, herramienta y reintento. Verificar que abrir, quitar o cambiar referencia no consume IA. | Pendiente |
| Titular | Consumo e identidad | Vincular en AssistantUsagePolicy y AssistantUsageService cada reserva al titular, propósito, actor y canal resueltos. Bloquear la siguiente llamada si se revoca el acceso. Liquidar solo las ya realizadas y probar que una clave nunca identifica a la persona. | Pendiente |
| Cierre | Responsables de área | Actualizar asistente-configuracion, consumo por acceso y operación de claves. Comprobar enlaces, caso «Para probar», manual por acceso y publicación en Mintlify cuando se entregue la funcionalidad. | Pendiente |

## Texto para los chats

**En cada tarea, también al retomarla.** Aplicar [revisión previa y alternativas](../ia-p0-preparacion/spec.md#revisión-previa-por-tarea) para P2. Leer las fichas de las rutas tocadas y vincular la operación con un ejemplo real, su prueba y el control manual que falte. Conservar las decisiones vigentes.

- **Contrato.** «Leé el maestro, ia-p2-proveedores y sus referencias. Confirmá K0 y K1 del tramo autorizado. Detené solo el tramo sin evidencia o decisión, sin ampliar alcance».
- **Back.** «Aplicá el contrato para los permisos, las reservas y los proveedores. Seguí las filas de back y compartidas. Probá denegación y recuperación en la capa dueña. No uses proveedores reales sin permiso».
- **Front.** «Usá el contrato y las guías admin, flujoorg, flujoplat. Cubrí los estados asignados a P2 en ambos anchos, permisos y errores, preservando los tableros aprobados. Probá también la navegación directa.»

## Revisión y cierre

Revisar uso real, entradas hostiles, volumen, reglas y diferencias con la spec. Revisión adversarial de las filas que toquen identidad, permisos, efectos externos, datos o aislamiento. Aplicar [cierre común](../../plan-maestro.md#cierre-y-regresiones). No acreditar un caso pendiente con un doble de proveedor.

## Verificación de la etapa

Comprobar IdCuenta e IdOperador, junto a CtxCosto en las guías ia-identidad-escritorio e ia-identidad-telefono. Verificar la denegación con permisos retirados en el caso de esta etapa.

Sumar CtxCosto en las guías ia-contexto-escritorio y ia-contexto-telefono del Estudio. Probar volver y quitar referencia sin guardar ni perder filtros. Contrastar interfaz, voz y texto con la misma autorización donde corresponda. Distinguir simulación, experiencia en dispositivo y prueba real.

Configurar una cuenta ficticia, simular una prueba facturable y una respuesta tardía, conciliar, entrar como Clara y cambiar a otra organización. Inspeccionar peticiones salientes con dobles en los dos modos.

Usar en el front scripts/test-e2e-real-assistant.mjs, scripts/recorrido-usuario.mjs y scripts/capturar-etapa.mjs. Incorporar antes el mapeo de ia-p2-proveedores a las guías y tableros del inventario, sin asumir que el selector ya admite la clave. Galería a 1440, 390 y 320, con revisión intermedia a 768.

## Relación con otras etapas

Usa 318 con 324/320 según el traspaso. Entrega control de gasto y privacidad a P3–P6. El permiso de uso financiero puede salir solo. Prepago espera reservas y conciliación.

## Cambios al contrato

## Para decidir

Mantener la decisión de prepago sin recarga. Recomiendo habilitar primero las claves de inferencia y después la gestión automatizada al pasar las pruebas de saldo. Alternativa, provisión manual de subclaves con los mismos controles.
