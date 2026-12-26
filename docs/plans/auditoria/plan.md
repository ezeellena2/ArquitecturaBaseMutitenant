# Plan de auditoría integral del back y del front

_Fecha de origen · 2026-12-16_

**Estado:** en curso · motor y tablero local con un primer perfil de CI. La [spec](spec.md), la [ficha](../../features/auditoria-tecnica.md), el [catálogo](../../guides/auditoria-tecnica.md) y el [simulador](../../manual/pruebas/auditoria-tecnica.mdx) definen qué entregar.

El conductor registra AUD y REV-AUD verificadas para la línea base «Hoy». Los responsables de las filas parciales conservan el inventario y la matriz de arquitectura en el primer bloque, los conectores y mutantes en B1–B2/F1 y los escenarios de Gran escala en B3–B5/F2–F3. Completar el dictamen con esas mediciones. La topología híbrida se coteja cuando se retome [E10-H](../almacenamiento/10-almacenamiento-hibrido/plan.md#en-pausa).

## Forma de trabajo

Objetivo del primer corte: publicar localmente los porcentajes por área y horizonte, poder explicar cada número y elegir el primer arreglo por impacto. El tablero se construye al inicio, se actualiza al terminar cada fase y guarda un historial privado. Ninguna fase corrige el producto. Separar el desarrollo de la herramienta de las corridas que miden la aplicación.

Implementar como utilitarios de ingeniería en `scripts/auditoria/` del back, fuera de la app y sus paquetes. Tomar el runner de [carga](../../../scripts/carga/correr.mjs) como referencia para los procesos aislados. Reusar los detectores existentes del [arnés](../../../scripts/arneses/README.md) en solo lectura. Los nombres de archivos y comandos siguientes son **entregas futuras**.

1. Fijar el contrato y las muestras, después desarrollar los lectores del back y del front contra esas mismas muestras. Los dos pueden avanzar en paralelo con autorización para abrir sesiones. Una sola tarea pesada a la vez.
2. Prueba dirigida por tarea y comprobación del componente que se toca. Revisión conjunta de casos, permisos, datos, aislamiento y efectos. Corregir los defectos del generador, revisar el cambio completo y cerrar «Código listo».
3. Verificar la herramienta en un entorno local aislado. El primer informe real se identifica por los dos commits. Reutilizar pruebas del mismo corte. Ejecutar solo las que faltan, una vez. Una mejora posterior lleva su prueba puntual y otro corte identificado.

## Contrato y primera entrega

| Tarea | Entrega en `scripts/auditoria/` | Referencia | Prueba de aceptación |
|---|---|---|---|
| K0 · Inventario | `inventario.mjs` y `perfil.json` con commits, módulos, perfiles, casos, herramientas disponibles y faltantes | CI de ambos repos, `scripts/carga/README.md`, fichas de cada módulo | Reconoce un módulo ausente y una herramienta ausente como situaciones distintas |
| K1 · Datos | `schemas/`, `catalogo.json` y `fixtures/` conforme a la spec. Conservar IDs v1 y validar correspondencia con la guía de Mintlify | `scripts/cobertura/resumen.mjs` y `scripts/docs-site/build.mjs` | Rechaza corte mezclado, control desconocido y exclusión sin motivo. Exige las 64 claves únicas |
| K2 · Cálculo | `evaluar.mjs` y `comparar.mjs` con pruebas en `*.test.mjs` | [Casos del simulador](../../manual/pruebas/auditoria-tecnica.mdx#para-probar) | Sin medir, cero real, no aplica, reserva, parcial, duplicado, bloqueo crítico, cambio de denominador y comparación de métodos distintos |
| K3 · Informe mínimo | `informe/` y `correr.mjs`. Generar resumen HTML y Markdown desde K0, incluso con todas las fuentes pendientes | `scripts/carga/lib/` y tablas de la ficha | Se puede abrir sin red. La primera evidencia cambia solo el control y área correctos. Un reinicio no duplica un punto |

Proponer una interfaz única para inventariar, procesar una fase, reanudar y reconstruir el informe desde resultados locales. La ayuda debe indicar el costo esperado, dependencias, efectos, duración observada cuando exista y salida de cada fase. Guardar la versión exacta y el origen de cada paquete e imagen en el manifiesto de herramientas, con lockfile propio. Restringir servicios al equipo local. No instalar analizadores como dependencias de la app.

> **Texto para el contrato.** Implementá K0–K3 con esta spec. Usá muestras ficticias y el caso de 50 % demostrado con 75 % de avance. Dejá el tablero mínimo navegable, la validación de corte y la reanudación probadas antes de conectar analizadores.

## Back y front

Las rutas de referencia del front son relativas a `../ArquitecturaBaseMutitenantFront`. Cada adaptador esperado en `scripts/auditoria/fuentes/` tiene una muestra válida, una incompleta y una incompatible. Vincular resultado y alcance antes de puntuar.

| Tarea | Archivos futuros | Copiar o consultar | Prueba dirigida |
|---|---|---|---|
| B1 · Calidad y pruebas | `dotnet.mjs`, `sonar.mjs`, `mutantes.mjs` | [CI](../../../.github/workflows/ci.yml), [cobertura](../../../tests/cobertura.config), [Stryker](../../../scripts/mutantes.mjs) | Cobertura de Domain y Application separada de integración. Un mutante equivalente queda justificado |
| B2 · Dependencias y contratos | `dependencias.mjs`, `contratos.mjs` | `Directory.Packages.props`, `docs/contracts/openapi.json` y `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/` | Distingue dependencia transitiva de directa, alerta repetida y rechazo esperado de un fallo de contrato |
| B3 · Datos y versiones | `postgres.mjs`, `versiones.mjs` | `Persistence/MigrationsTests.cs`, `Persistence/IsolationSchemaTests.cs` y [migración](../../guides/migracion.md) | Contrasta catálogo real y modelo por tabla, con una excepción justificada y escrituras de dos versiones |
| B4 · Distribución | `replicas.mjs`, `mensajeria.mjs`, `recuperacion.mjs` | [Concurrencia](../../rules/concurrencia.md), [trabajos](../../rules/trabajos-de-fondo.md) y [caché](../../rules/cache.md) | Dos copias, repetición, interrupción, operación recuperada y restauración solo en destino desechable |
| B5 · Operación | `carga.mjs`, `telemetria.mjs`, `costos.mjs` | `scripts/carga/carga.test.mjs` y `scripts/carga/escenarios/logica.js` | Distingue escenarios, p95, unidades y perfil. Sin tarifa, muestra consumo y costo desconocido |
| F1 · Calidad | `front.mjs`, `knip.mjs` y el lector común de Sonar | `vite.config.ts`, `scripts/cobertura-resumen.mjs` y `.github/workflows/mutantes.yml` del front | Respeta entradas dinámicas y código generado. Stryker de `src/shared/lib` no representa todo el front |
| F2 · Recorridos | `recorridos.mjs`, `accesibilidad.mjs` | `scripts/test-e2e-real.mjs` y `scripts/recorrido-usuario.mjs` del front | Dos organizaciones sintéticas, cambio de acceso, recuperación de foco, dos anchos e idiomas. Registrar lo que exige comprobación manual |
| F3 · Navegador | `navegador.mjs` | `scripts/tamano.mjs` y `scripts/e2e-completo-informe.mjs` del front | Separar portada, ingreso y app, arranque frío y caliente, entorno de laboratorio y datos reales |
| V1 · Gráficos e historial | `informe/graficos.mjs`, `informe/exportar.mjs`, `paneles/` | [Vistas de la spec](spec.md#pantallas) | Filtros, teclado, tema claro y oscuro, tabla accesible, historial, enlaces caídos y exportación segura |

B2–B5 y F2 requieren revisión de límites entre organizaciones, privacidad y efectos externos. V1 revisa el tratamiento de evidencia no confiable. La auditoría observa IA, reportes y MCP. No introduce acciones ni rutas nuevas.

> **Texto para back.** Implementá B1–B5 contra K1. Reutilizá CI y carga. Aislá las dependencias, medí por escenario y marcá los datos ausentes sin inventar aprobaciones. Entregá adaptadores y pruebas, sin cambios en el producto.

> **Texto para front e informe.** Implementá F1–F3 y V1 contra K1 y K3. Usá el front como fuente de evidencia de solo lectura. Mostrá cada porcentaje junto a su fracción y dejá llegar del gráfico al caso y a la mejora. Verificá el HTML sin servicios activos.

### Casos comparables del traspaso 22

Aplicar a las [rutas y pantallas seleccionadas](../traspasos/22/plan.md#rendimiento-y-pantallas) con el mismo perfil, versión y volumen. Reutilizar resultados del corte. La auditoría detecta y asigna, las correcciones van al dueño.

- **B2–B3.** Adaptar [controles de índices y conteo](https://github.com/ezeellena2/ArquitecturaBase/commit/3863c3d47) y [lecturas acotadas, persistencia asíncrona y bloqueos](https://github.com/ezeellena2/ArquitecturaBase/commit/af5a536b7). Usar ConstantQueryCountTests, RlsQueryPlanTests y los casos por área. Verificar filtro, orden, prefijo del índice, filas examinadas y concurrencia por recurso. Una consulta constante puede leer una tabla completa (KAN-603/852).
- **B4–B5.** Con proveedor simulado, distinguir caché fría, llenado lento, espera vencida, error y recuperación. Contar intentos reales y medir memoria máxima de descarga y Excel. Contrastar reposo, primera solicitud y carga sostenida. Medir también costo de trazas y logs, pérdida de correlación y espera de pools (KAN-836/837/848/850/854).
- **F2–F3.** Contar solicitudes por ruta y acción como en el [control de origen](https://github.com/ezeellena2/ArquitecturaBaseFront/commit/20cbe465). Comparar abrir, cambiar de fila, enfocar, reconectar y guardar. Incluir medios, sesión y pestañas ocultas. Un total estable de pedidos no compensa una respuesta de tamaño creciente.
- **B1 y F1.** Registrar fase, clase y último progreso al cortar un cuelgue. Aislar pruebas con estado global y cerrar host antes de borrar bases descartables. Comparar inventario de clases con ejecución por grupos, incluyendo saltos. Validar ejemplos HTTP de una misma revisión y capturas sin datos de clientes. Antes de proponer retirar código, revisar registros DI, rutas dinámicas, versiones anteriores y módulos ausentes.

## Primera corrida y entregables

Cada fase actualiza el resumen y emite un apartado de hallazgos, descartes justificados y controles faltantes. La [guía de herramientas](../../operations/auditoria-tecnica.md) asigna formatos y gráficos. Si falta una fuente, continuar las fases independientes. Suspender la prueba afectada si falla el aislamiento, hay un destino real o no alcanza el espacio.

| Fase | Qué medir | Qué tiene que quedar al terminar |
|---|---|---|
| 0 · Alcance | Inventario de CI, suites, revisiones, perfiles, módulos y presupuesto | Dos commits, catálogo congelado, recursos, huecos, fuentes reutilizables y tablero inicial sin resultados ficticios |
| 1 · Calidad | A01–A03 en los dos repos | Cobertura, duplicación, complejidad, código sin uso y mutantes con alcance por proyecto |
| 2 · Seguridad y permisos | A04–A06 y A13 | Dependencias y licencias, matriz de permisos, separación de organizaciones y privacidad, con revisión humana de alertas |
| 3 · PostgreSQL | A06–A07 | Diferencias entre modelo y esquema, políticas, índices contrastados con planes, bloqueos y convivencia N−1/N |
| 4 · Contratos y procesos | A08, A13 y A14 | Recorridos de persona, empresa, sitio público y Plataforma. Pruebas de los módulos presentes, incluidas confirmaciones y límites de IA y MCP |
| 5 · Distribución | A09, A10 y A15 | Casos sobre dos o más réplicas con base y Redis compartidos. Comparar efectos esperados y reales ante fallas controladas |
| 6 · Capacidad | A11 y A16 | Cinco escenarios existentes, primero en el perfil base y luego en el distribuido. Carga, esperas SQL, saturación y costos por unidad |
| 7 · Navegador | A12 | Carga, memoria, tamaño, navegación con teclado, accesibilidad y recorridos a 390 y 1440 px |
| 8 · Operación | A15 y A16 | Restauración verificada, pérdida y tiempo medidos, trazas y alertas. Mostrar metas faltantes como pendientes |
| 9 · Dictamen | Las 16 áreas y la matriz independiente de arquitectura | Resultado final, brechas de evidencia y propuestas de mejora ordenadas por impacto. Dejar visibles ambos horizontes |

## Verificación de la etapa

- Usar datos sintéticos y contrastar una fuente de cada área a mano. Simular un informe corrupto, un origen ausente, un hallazgo crítico y una reanudación interrumpida. Comparar HTML, Markdown, JSON y CSV.
- Revisar a dos anchos el paso resumen → área → caso → propuesta → prueba de cierre. Comprobar que el informe se lee con servicios apagados y que no publica datos de la ejecución en Mintlify.
- Contrastar los 36 criterios por desarrollo con la [guía formal](../../guides/revisar-arquitectura.md). Mantener separado lo que requiere confirmación humana. Guardar el dictamen formal según la ADR y los artefactos locales por separado.
- Probar una mejora con un caso controlado, pasando de dos a tres controles cumplidos sobre cuatro. La diferencia es +25 puntos porcentuales. Una comparación incompatible queda sin variación.
- Verificar que no queden copias, contenedores ni procesos temporales propios y que los dos checkouts conserven los cambios de otras sesiones. Actualizar la guía de operación y la ficha con las capacidades efectivas al retirar este plan.

## Estado de las tareas

| Grupo | Estado |
|---|---|
| Método, catálogo, spec, plan y simulador en documentación | Preparados |
| K0–K3 y V1 | Parcial. Cálculo, catálogo de la guía, historial por pareja, HTML, JSON, Markdown y CSV. Faltan inventario completo, esquemas formales, cortes de Gran escala y matriz de arquitectura |
| B1–B2 y F1 | Parcial. Lectores de CI, pruebas xUnit y cobertura. Faltan conectores externos y mutantes |
| B3–B5 y F2–F3 | Parcial. Casos de integración por control, lectura de k6, presupuesto de entradas, Chrome y axe en portada. Quedan los recorridos completos, dos versiones reales, telemetría y recuperación integral |
| Primera medición, dictamen y selección de mejoras | Empezó la medición con evidencia del CI. Quedan el dictamen y la priorización completa |

La programación de herramientas y la auditoría son trabajos separados. La priorización produce una lista local para decidir. Crear tickets, corregir la aplicación o convertir indicadores en bloqueos del CI queda fuera de este plan.
