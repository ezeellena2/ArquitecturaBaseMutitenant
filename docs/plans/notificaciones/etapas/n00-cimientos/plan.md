# N0 · Preparación, identidad y contratos de extensión

_Fecha de origen · 2026-12-16_

**Estado:** pendiente · [Programa](../../plan-maestro.md) · [Criterios de corrección](../../trazabilidad.md)

**Spec:** [Spec de n0 cimientos](spec.md)

**Resultado exigido.** Inventario N0–N12, claves alfanuméricas, lector de versiones y lienzo separado comprobables. Deja contratos de extensión, sin emisión.

## Forma de trabajo

[Conductor](../../../../guides/conducir-una-etapa.md) en modo rápido. Programar primero el contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos individuales, última revisión y cierre dejan **Código listo**. La verificación sobre el corte da el segundo hito. Cada fila indica qué commit espera. El orden interno es conservador para evitar que dos tareas compartan archivos o migración. Back y front pueden avanzar en paralelo después de K1. (R) exige revisión adversarial en el cierre.

### Referencias que se contrastan al arrancar

- `scripts/arneses/alinear-etapas/etapas.mjs`
- `scripts/arneses/estado-docs/detectores/estados.mjs`
- `scripts/arneses/realinear-docs/detectores/indices.mjs`
- `scripts/arneses/comun/markdown.mjs`

Rutas de producción del back relativas a `src/ArquitecturaBaseMultitenant.<capa>`. Las del front son relativas a su repositorio. Cada ruta de destino es una previsión. Mantener el archivo existente cuando corresponda y colocar tests de dominio, aplicación, integración o arquitectura en su proyecto. El test específico indicado en la tabla se crea o amplía con el comportamiento de la última columna.

## Contrato

### K0 · Lo que dejaron las etapas anteriores (R) · pendiente

Comparar el corte del back, front y E10. Verificar compatibilidad de claves, catálogo de permisos, topología y lectores anteriores. La validación de N0 admite dobles. Ningún resultado simulado acredita capacidad productiva.

- Contrastar el caso «Etapa técnica transversal» con las fuentes, los [datos y la conducta](spec.md#datos). Resolver antes de dividir el trabajo los tipos, dueños y permisos de cada referencia.
- Comparar el descubrimiento de claves por los detectores, el conductor y ambos registros de cierre. Acordar con Diseño el manifiesto del artefacto separado antes de programar el lector.
- **Riesgo a resolver.** El falso verde consiste en contar el plan como si fuera su propia spec. Ejecutar una prueba negativa por cada detector. No confundir aprobación de Diseño con existencia del nombre de un archivo.

### K1 · Espera K0 (R) · pendiente

Validar el contrato de descriptor, período, asiento de entrega y manifiesto. Usar orígenes ficticios con dos versiones y un adaptador sin confirmación. Mantener OpenAPI y acceso de producción idénticos.

Preparar casos válidos y negativos de `leerSpec`, registro de módulos y claves de cierre. Verificar las etapas históricas y las nuevas. Todo cambio de convención requiere ficha y prueba dirigidas. N0 no añade rutas HTTP.

#### Contrato y casos dirigidos

Probar el registro de etapa con la pareja válida y los cuatro defectos de descubrimiento. Incluir las etapas numéricas legadas, el lector de 501 y la selección de recorrido por clave completa. Comparar el catálogo de orígenes y el de herramientas con el inventario de los dos repos.

| Caso y resultado en la spec | Tareas responsables |
|---|---|
| [AV-00A · Descubrimiento completo](spec.md#aceptación-de-contrato) | B1–B3, F2–F3 |
| [AV-00B · Cierre sin colisiones](spec.md#aceptación-de-contrato) | B4–B5, F1 |
| [AV-00C · Clasificación de capacidades](spec.md#aceptación-de-contrato) | B9, F1 |
| [AV-00D · Propiedad de cada origen](spec.md#aceptación-de-contrato) | B6–B8, F2 |
| [AV-00E · Autoridad y canales](spec.md#aceptación-de-contrato) | B6–B9, F1–F3 |

> Contrato N0. Incluí AV-00A, AV-00B, AV-00C, AV-00D, AV-00E en los ejemplos de K1 y en los tests dirigidos de las tareas indicadas. Tomá docs/plans/notificaciones/etapas/n00-cimientos/plan.md. Completá K0 y K1. Comprobá en particular «Una pareja bien formada». Anotá toda diferencia en Cambios al contrato y dejá los ejemplos del caso válido, del rechazo y del cambio concurrente disponibles para los dos carriles.

**Alcance del 20/12 · AV-00E.** B6–B9, F1–F3 cubren el caso de la spec en contrato, implementación y prueba dirigida. Inventariar por operación las decisiones D1–D7, dueño del hecho, clasificación H01, comprobante H07 y productor único. En N0 usar dobles sin emitir. Verificar avisos protegidos de E10 sin programarlos de nuevo. Aplicar la [matriz por canal](../../creacion-asistida.md#matriz-de-operación-y-canal) y verificar el [transporte](../../entrega-programada.md) con el productor de esta fase.

## Back

| Estado y tarea | Espera | Destino y cambio | Referencia y prueba dirigida |
|---|---|---|---|
| Pendiente · B1 (R) | K1 | `scripts/arneses/conformidad/etapa.mjs` · Asegurar resolución explícita de Spec y error cuando el único documento sea el plan. Conservar partes y nombres históricos | `scripts/arneses/alinear-etapas/alinear-etapas.test.mjs` · `etapa.test.mjs` → Leer las trece parejas, un huérfano, una ruta mal escrita y n1 frente a n10 |
| Pendiente · B2 (R) | B1 | `scripts/arneses/alinear-etapas/etapas.mjs` · Vincular el índice del programa y el grafo de dependencias con claves N. No inferir fecha ni sumar N a la secuencia de Forms | `scripts/arneses/alinear-etapas/alinear-etapas.test.mjs` · `etapas.test.mjs` → Reconocer N0 técnica y detectar referencias futuras indebidas |
| Pendiente · B3 (R) | B2 | `scripts/arneses/comun/markdown.mjs` · Extender marcas, estado-docs y realinear-docs para tratar N por separado. Compartir la clasificación con los detectores | `scripts/arneses/alinear-etapas/alinear-etapas.test.mjs` · `markdown.test.mjs` → Una etapa N pendiente no desaparece del análisis por una E cerrada |
| Pendiente · B4 (R) | B3 | `tests/ArquitecturaBaseMultitenant.ArchitectureTests/HarnessStage.cs` · Añadir representación compatible de claves y comprobación de temporales en ClosedStageNo501ContractTests. No convertir N1 en el entero 1 | `CapabilityCoverageTests.cs` · `HarnessStageTests.cs` → Cierre N1 independiente de E1 con contrato incompleto detectado |
| Pendiente · B5 (R) | B4 | `.agents/workflows/etapa.js` · Contrastar extracción de tareas, dependencias, archivos y etapa sin UI con verificar-etapa.js. Ajustar lectura de clave y ubicación de la spec solo donde falte | `.agents/workflows/verificar-etapa.js` · `etapa-claves.test.mjs` → Plan sin tablero de N0 válido, N1 sin aprobar bloqueada, ruta a backlog conservada |
| Pendiente · B6 (R) | B5 | `Domain/Notifications/NoticeOccurrence.cs` · Definir identidad de hecho, revisión y período de participación. Validar que dos revisiones de transporte no creen dos hechos | `Domain/Authorization/Role.cs` · `HarnessNoticeOccurrenceTests.cs` → Referencias vacías, repetición del hecho y reingreso distinguibles |
| Pendiente · B7 (R) | B6 | `Application/Interfaces/Integrations/Notifications/INoticeOrigin.cs` · Definir contrato de descripción, política por lote y enlace registrado en interfaces independientes. Validar registro duplicado o incompatible | `Services/Notifications/NotificationService.cs` · `NoticeOriginContractTests.cs` → Origen ficticio sustituible y retiro sin depender del módulo comercial |
| Pendiente · B8 (R) | B7 | `Application/Interfaces/Integrations/Notifications/INoticeChannel.cs` · Separar capacidades, resolución de destino, entrega y consulta de recibo. Acordar aceptación con E10 sin adelantar proveedor ni llamada | `Services/Notifications/NotificationService.cs` · `NoticeChannelContractTests.cs` → Adaptador sin recibo no ofrece lectura y una aceptación incierta impide fallback |
| Pendiente · B9 (R) | B8 | `tests/ArquitecturaBaseMultitenant.ArchitectureTests/CapabilityCoverageTests.cs` · Especificar clasificación por verbo y ruta humana con motivo y negativa de invocación. Probar el caso Business propio con membresía activa, período vigente y autorización del recurso. Rechazar sustitución por credencial técnica. Mientras falte esa declaración, conservar el enlace humano del contrato. Conservar techo decreciente y cobertura de permisos compartidos | `CapabilityCoverageTests.cs` · `HarnessCapabilityCoverageTests.cs` → Una aprobación sin exclusión explícita falla y el writer nunca puede asumir al titular |

**Límite de N0.** Las representaciones internas se validan con dobles. E10 conserva la implementación de transporte y aceptación. La rotación durable y el mapeo de membresía pertenecen a N1. Antes de dar por cerrada N0 probar las etapas numéricas anteriores y una N en ambas representaciones de ClosedStages, sin marcar cerradas las pendientes.

**Trabajo con carga.** El catálogo se valida una vez al componer. Las pruebas de generación no deben consultar una tabla por módulo ni abrir un pool por regla. Separar consumo de las dos versiones y reserva de administración.

**Paso entre versiones.** Hacer que un cambio de la clave o del nombre de la spec rompa el test. Los trece pares deben poder detectarse en el checkout y en el corte verificado.

> Back N0. Seguí docs/plans/notificaciones/etapas/n00-cimientos/plan.md con el contrato cerrado. Ejecutá B1 a B9 en orden. Hacé fallar el caso «Dejar un 501 en una copia», implementá y comprobá «El control señala la acción y el dueño antes del cierre». Un test dirigido y el build por tarea. Conservá los límites de dependencias y la autoridad de cada capa.

## Front

**AV-00E · F2–F3.** En el [inventario aprobado el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado) distinguir vistas nuevas, variantes y controles ficticios. Verificar las referencias de NA-Revision junto a las de la base. N0 no incorpora pantallas.

Referencia para el inventario de páginas en `layouts/notifications/NotificationsPage.tsx`. Registrar la clave N sin perder las etapas numéricas y asociar el manifiesto separado a la guía y a los recorridos. Probar que una variante móvil huérfana se rechaza y que el cambio de acceso no reutiliza el dueño anterior.

| Tarea | Espera | Archivo y alcance | Prueba |
|---|---|---|---|
| Pendiente · F1 | K1 | `src/test/HarnessStage.ts` y controles de temporales. Mantener claves anteriores y distinguir las N. | Claves históricas, N1 y N10 cierran en forma independiente. |
| Pendiente · F2 | F1 | `scripts/recorrido-usuario.mjs` y lector de galería. Resolver el manifiesto del artefacto de Diseño según la guía de lienzos separados. | Referencia ausente, dos IDs repetidos y ancho sin par deben fallar. |
| Pendiente · F3 | F2 | `docs/design/recorridos/`. Comprobar selección por etapa en un escenario de prueba autorizado. | La prueba técnica no se publica como tablero aprobado. |

Usar los modelos de scripts de la etapa 21. Ningún cambio en la campana de producción.

> Front N0. Tomá docs/plans/notificaciones/etapas/n00-cimientos/plan.md. Con K1 cerrado, resolvé F1 a F3 con los estados descritos en la spec. Mostrá cómo se verifica «Diagnóstico de claves, lectura negativa de una spec, contador MCP y verificación de un lector anterior. Mantener una sola fuente para identidad de etapa.» con los datos de prueba. Corré prueba dirigida, tsc -b y lint de lo tocado. Registrá la entrada al recorrido sin repetir la verificación de la etapa.

## IA, reportes y MCP de la etapa

No hay acciones de negocio, herramientas ni datasets para publicar. Definir el test de clasificación que diferencia sesión propia, edición estructurada, propuesta simple, operación con mandato y acción exclusiva humana. Probar que el alta de un writer sin acción y una ruta sin clasificación fallen.

No se agrega un guardado conversacional en esta etapa. Las operaciones humanas con efectos quedan en su trámite autorizado.



Mantener la clasificación de escrituras compartidas con Business y el rechazo de credenciales sin identidad humana.

## Revisión y cierre

**Cierre de claves y compatibilidad.** El falso verde consiste en contar el plan como si fuera su propia spec. Ejecutar una prueba negativa por cada detector. No confundir aprobación de Diseño con existencia del nombre de un archivo. Cruzar con el [backlog](../../../../backlog.md) y las [reglas de verificación](../../verificacion.md). Al cerrar, actualizar `docs/features/notificaciones.md`, bandeja y fuentes de Forms, el manual de las tareas verificables y los AGENTS de carpetas nuevas. La revisión de E10 conserva los ensayos que requieran topología de despliegue. Trasladar la sección siguiente al backlog y conservar el vínculo a la spec hasta completar el cierre.

## Verificación de la etapa n0-cimientos

Cruzar AV-00A, AV-00B, AV-00C, AV-00D, AV-00E con los resultados de los dos carriles y el [criterio común de aceptación](../../verificacion.md#aceptación-por-etapa). Usar una muestra aislada para cada defecto. Conservar los casos de etapas legadas y evitar efectos de negocio.

Diagnóstico de claves, lectura negativa de una spec, contador MCP y verificación de un lector anterior. Mantener una sola fuente para identidad de etapa.

Retirar una referencia de spec en una copia controlada y esperar error. Restaurarla y resolver el plan y su única spec. Registrar un origen de ensayo dos veces y rechazar la composición. Probar reingreso, módulo retirado y receptor de otra generación con dobles.

Sobre el corte comprobar los dos índices, selección por clave, prueba negativa de descubrimiento y la plantilla de vínculo a Diseño. No corresponde galería funcional ni proveedor real.

## Relación con otras etapas

- **Usa de las anteriores.** Contrato vigente de campana y extensión por módulos. Sin dependencia de una salida N posterior.
- **Deja para las siguientes.** Inventario N0–N12, claves alfanuméricas, lector de versiones y lienzo separado comprobables. Deja contratos de extensión, sin emisión. Consumidores directos [N1](../n01-bandeja/plan.md).

## Cambios al contrato

## Para decidir

Producto cerrado según [NOT-048–054 y D1–D7](../../plan-maestro.md#decisiones-y-alcance). Las [ampliaciones visuales](../../diseno/general.md#ampliaciones-del-20-de-diciembre) conservan su propia validación. El acuerdo técnico con E10 queda en K0, sin incorporar un proveedor ni una política comercial por defecto.
