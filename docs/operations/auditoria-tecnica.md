# Fuentes y gráficos de la auditoría técnica

Usá esta referencia junto con el [catálogo de controles](../guides/auditoria-tecnica.md). El [simulador](../manual/pruebas/auditoria-tecnica.mdx) permite ensayar la lectura de un área. El [plan de integración](../plans/2026-12-16-auditoria-tecnica.md) detalla los conectores pendientes. Esta página no publica resultados del sistema.

## Abrir el tablero privado

Desde la raíz del back, con ambos repositorios hermanos, Node, Git y GitHub CLI autenticada con lectura de Actions, instalá el motor una vez y generá el informe.

```powershell
npm ci --prefix scripts/auditoria --ignore-scripts
node scripts/auditoria/correr.mjs
```

Abrí `.local/auditoria/index.html` en el navegador. Funciona sin servidor ni CDN. Elegí un área, desplegá su evidencia y consultá **Mediciones**, **Mejoras** y **Fuentes**. El HTML incluye los datos. Conservá junto a él el Markdown y el CSV para que funcionen las descargas. Mantené privada toda la carpeta.

El motor toma los dos HEAD locales. Para fijar el corte, pasá `--back=<SHA completo>` y `--front=<SHA completo>`. El perfil lee los workflows de push a main para esos commits y no corre suites ni proveedores. Si GitHub sigue trabajando, volvé a generar el mismo corte y recargá la página. Se actualiza un punto por pareja de commits. Con `--sin-red` reconstruís el informe desde la evidencia local ya importada.

Los XML se verifican por el SHA y el digest del artefacto. El informe agrupa por nombre de método, sin parámetros. Un método repetido requiere que pasen todas las variantes observadas. El perfil usa casos seleccionados por control. La sección de integración distingue cuántas partes llegaron. Una corrida incompleta deja pendientes los casos ausentes. El origen de cada control y las fallas de importación se consultan en el informe.

Para agregar una revisión manual, copiá `corte.json` como `revision.json` dentro de la carpeta del corte, agregá la lista `casos` y reconstruí con `--sin-red`. Cada caso requiere `id`, `estado` (cumple, pendiente, reserva, falla o excluido), `motivo` y `fuente`. Para un problema, indicá `gravedad` y `propuesta`. Usá evidencia saneada de esa misma pareja. Un fallo confirmado tiene prioridad sobre un resultado favorable.

## Aprovechar los controles existentes

| Fuente | Qué recuperar | Qué comprobar antes de usarla |
|---|---|---|
| [CI del back](../../.github/workflows/ci.yml) | Compilación, pruebas rápidas, integración, contratos y cobertura Cobertura XML | Domain y Application miden líneas con sus unitarios. No atribuir esa cobertura a la API |
| CI del front | TypeScript, lint, Vitest con cobertura V8 y verificación de contratos | La cobertura de componentes no prueba el recorrido completo |
| [Stryker del back](../../.github/workflows/mutantes.yml) y `mutantes.yml` del front | Informe de mutantes, sobrevivientes y casos sin cobertura | Se programan semanalmente y bajo demanda. Confirmar commit y alcance de Domain y `src/shared/lib` |
| Auditorías de paquetes y secretos de ambos repos | Avisos de NuGet, npm y controles existentes de secretos | Conservar identificadores y ubicación, nunca los valores detectados |
| [Carga con k6](../../scripts/carga/README.md) | Latencia por operación, tasa de error, comprobaciones y volumen | Distinguir escenario, perfil y estado de las cuotas. Un p95 general oculta operaciones lentas |
| [Recorrido automático](../manual/pruebas/recorrido-automatico.mdx), E2E real y `tamano.yml` del front | Casos por perfil, resultados de Playwright y peso por entrada | Confirmar anchos, idioma, versión y si el proveedor fue simulado |

## Conectar las fuentes previstas

Esta tabla especifica el objetivo de cada integración. El tablero local usa Apache ECharts y lee CI, Gitleaks, cobertura e informes xUnit. Los demás conectores quedan pendientes, aunque algunos motores ya se usen por separado. Los conectores no deben enviar el código ni el informe a servicios públicos.

| Área | Fuente prevista y formato | Gráfico o lectura |
|---|---|---|
| A01–A03 | SonarQube Community Build local con PostgreSQL propio, SonarScanner para .NET y scanner de front. Importar XML compatible de cobertura C# y [LCOV de Vitest](https://docs.sonarsource.com/sonarqube-community-build/analyzing-source-code/test-coverage/javascript-typescript-test-coverage) | Dos proyectos. Tendencia de duplicación, complejidad, cobertura y alertas por tipo. Verificar que el tablero haya importado archivos y líneas |
| A02 | Knip en JSON, contrastado con Vite, rutas diferidas y archivos generados | Barras por paquete, archivo, tipo y exportación. Revisar antes de proponer bajas |
| A03 | Stryker.NET, StrykerJS, cobertura .NET y Vitest | Mutantes detectados y sobrevivientes por componente. Serie de cobertura separada por conjunto de pruebas |
| A04 | [CodeQL](https://docs.github.com/en/code-security/concepts/code-scanning/codeql/codeql-cli) en SARIF y resultados de seguridad ya autorizados | Hallazgos confirmados y pendientes de revisión por categoría y antigüedad. Verificar condiciones de uso al cambiar la visibilidad de los repos |
| A04 | [Trivy para .NET](https://trivy.dev/docs/latest/coverage/language/dotnet/), paquetes npm e imágenes. JSON e inventario de componentes CycloneDX | Dependencias afectadas por origen y gravedad. Para transitivas usar artefactos resueltos como `*.deps.json` o lockfiles vigentes. `Directory.Packages.props` solo no alcanza |
| A05–A08 y A13 | Matrices de acceso, informes autorizados de contrato con Schemathesis y observaciones pasivas de OWASP ZAP en el entorno de pruebas | Matriz de resultados esperados y observados por perfil, módulo y operación. Confirmar diferencias con el contrato y los tests |
| A06–A07 | Squawk sobre el cambio SQL, catálogo de PostgreSQL y pruebas funcionales de compatibilidad | Tablas por clase de dato, controles de aislamiento, índices y operaciones de migración por revisar. Un aviso de DDL requiere contrastar los datos y las dos versiones |
| A09–A11 y A15 | [k6 y su informe HTML](https://grafana.com/docs/k6/latest/results-output/web-dashboard/), `pg_stat_statements` y `auto_explain` en base aislada | Series de carga, latencia, esperas y consultas por tiempo total y lecturas. Usar diferencias del intervalo observado y estadísticas sin texto sensible |
| A12 | Playwright, axe-core, Lighthouse y mediciones de navegador | Barras por ruta y ancho, distribución de tiempos y memoria por repetición. Distinguir laboratorio de experiencia real. Verificar foco y teclado a mano |
| A09, A10, A14–A16 | OpenTelemetry, Prometheus y Grafana locales. Métricas de API, trabajos, Redis, colas, proveedores simulados y restauración | Curvas alineadas por hora UTC y escenario. Marcar eventos de interrupción y recuperación. Acotar etiquetas y excluir identidades |
| Todas | Apache ECharts empaquetado en el informe local, sin CDN. Entradas del contrato de [mediciones](../plans/formularios/auditoria-tecnica.md#contrato) | Barras de cumplimiento y avance, evolución por corte, matriz de arquitectura y lista priorizada. Cada gráfico tiene una tabla equivalente |

## Leer el resultado de una fase

1. Comprobá los dos commits y el perfil. Abrí primero los bloqueos y las fuentes incompletas.
2. En un área con poco avance, revisá qué evidencia falta. Con avance completo y bajo cumplimiento, abrí los controles que fallan y sus casos.
3. Para explicar un cambio, compará el mismo indicador, unidad y población. Expresá la diferencia entre 50 % y 75 % como **25 puntos porcentuales**. No promedies percentiles ni porcentajes de proyectos con bases distintas.
4. Llevá a la lista de mejoras la causa confirmada, el alcance, el arreglo propuesto y la prueba que demuestra que se resolvió. Aplicá el [criterio de cierre](../guides/auditoria-tecnica.md#6-comprobá-una-mejora).
