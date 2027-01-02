---
title: "Fuentes y gráficos de la auditoría técnica"
sidebarTitle: "Fuentes y gráficos"
icon: "chart-line"
description: "De dónde sale cada dato del tablero."
---

Usá esta referencia junto con el [catálogo de controles](/guides/auditoria-tecnica). El [simulador](/manual/pruebas/auditoria-tecnica) permite ensayar la lectura de un área. El [plan de integración](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/auditoria/plan.md) detalla los conectores pendientes. Esta página no publica resultados del sistema.

## Límites aprobados

[Históricos y capacidad R10–R12](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/almacenamiento/10-historicos/plan.md) reutiliza estos límites por corte y perfil. Una estimación a diez años no acredita una medición. Registrar por separado saturación del origen, recuperación histórica y recuperación ante desastre.

El perfil **Hoy 2026-12-16 v1** rige desde la planificación de un [desarrollo](/guides/nuevo-desarrollo). El motor en `scripts/auditoria/limites.mjs` compara los valores sin redondearlos. Los porcentajes de su entrada se expresan de 0 a 100. La ausencia de un dato no equivale a cero. Las metas califican la evidencia del entorno y el volumen declarados.

| Control | Criterio de aprobación |
|---|---|
| A04.2 · Código | Análisis estático del 100 % del alcance de cada repositorio en los commits del corte, 100 % de alertas revisadas y cero defectos de seguridad confirmados abiertos |
| A04.3 · Dependencias e imágenes | Inventario y clasificación completos, sin avisos aplicables sin tratamiento ni plazos vencidos. Desde la detección hasta el tratamiento, máximo 24 horas para gravedad crítica, 7 días para alta, 30 para media y 90 para baja |
| A04.4 · Licencias | 100 % identificadas, cero desconocidas y cero excepciones sin autorización. El responsable revisa las restricciones de uso y distribución del alcance previsto |
| A11.4 · Base | Planes SQL aprobados, ocupación media por grupo hasta 70 % y en 60 s hasta 85 %. P95 de obtención de conexión hasta 50 ms y de SQL interactivo hasta 100 ms. Cero errores por agotamiento y al menos 2 conexiones libres en la configuración B1ms |
| A12.4 · Navegación | P95 de filtro hasta 750 ms y de regreso hasta 1.000 ms. Mediana desde la última tecla hasta 250 ms. Tras recolección, incremento hasta 5 MiB en 20 ciclos y máximo de 25 MiB. Sin crecimiento continuo de memoria, elementos ni escuchas |
| A15.4 · Recuperación | Ante desastre, recuperar el servicio y verificar los datos y adjuntos en hasta 60 minutos (RTO). Pérdida admisible de hasta 5 minutos (RPO). Al perder una réplica, cero operaciones confirmadas perdidas |
| A16.3 · Alertas | Verificar los niveles de la tabla, detectar la recuperación, comprobar el procedimiento y entregar cada aviso crítico al receptor en hasta 120 segundos desde la activación |
| A16.4 · Capacidad y gasto | Infraestructura mensual ideal de USD 100 y máximo de USD 150. Al menos 30 % de capacidad libre ante carga habitual, 50 operadores simultáneos o más y menos del 1 % de errores. Documentar el costo por 1.000 solicitudes y presupuestos separados de IA, WhatsApp y otros proveedores por organización |

Un dictamen de licencias para pruebas internas solo vale para ese uso y las versiones inventariadas. Conservá las referencias y los avisos, incluidas las herramientas, fuentes y datos. Antes de distribuir el producto, el responsable debe revisar el conjunto que se entrega. Una autorización interna tampoco aprueba una licencia comercial.

### Alertas y atención

| Indicador | Advertencia | Crítico | Condición |
|---|---|---|---|
| CPU | 70 % | 90 % | 5 minutos continuos |
| Memoria | 75 % | 90 % | 5 minutos continuos |
| Conexiones ocupadas | 70 % | 85 % | 1 minuto continuo |
| Errores HTTP 5xx | 1 % | 5 % | 5 minutos continuos |
| Memoria de Redis | 75 % | 90 % | Al alcanzar el nivel |
| Antigüedad del mensaje inmediato pendiente | 30 s | 120 s | Al alcanzar la edad |
| Mensajes fallidos | 1 | 5 | Conteo de los últimos 5 minutos |
| API indisponible | — | 1 minuto | Caída total sostenida |
| Gasto mensual | USD 120 | USD 150 | Acumulado del mes |

Confirmá la recepción y el nivel. Revisá la [salud del servicio](/despliegue/salud-y-ops), la dependencia o la cola señalada y las trazas del intervalo. Para gasto revisá los consumos por servicio y la proyección. Escalá al responsable si persiste y cerrá al comprobar la recuperación. En el ensayo local se inyectan incidentes con tiempo simulado y se cronometra la entrega real al buzón de prueba. Para acreditar producción, repetí el procedimiento con telemetría y canal de destino.

### Cargar mediciones

Registrá en el caso de `revision.json` el estado de entrada `pendiente`, motivo, fuente, próximo paso y el objeto `valores`. Cada clave toma un valor numérico, un booleano comprobado o `null` para lo desconocido. Los [ejemplos del motor](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/auditoria/limites.test.mjs) muestran las claves de cada control. Los milisegundos se indican con el sufijo `Ms`. En A04.3, `avisos` incluye solo los aplicables con gravedad, horas y tratamiento. Una lista vacía exige un dictamen que lo justifique. El motor conserva los fallos independientes.

Para navegación se mide Mensajes, Catálogos y Organizaciones a 390 y 1440 px en español e inglés. Se descarta un ciclo de calentamiento. Se toma el peor resultado de las 12 series de 20 ciclos y el percentil por rango más cercano. Crecimiento continuo significa que aumenta después de cada repetición. Esa señal exige investigación y por sí sola no prueba una fuga. Para la base, usá la mayor media por grupo y la peor ventana móvil de un minuto. Conservá la serie, las condiciones de carga y el perfil de conexiones.

Para recalcular desde las muestras, agregá `"serie": true` al caso de A11.4 o A12.4. Copiá los campos de `corte.json` en `conexiones.json` con `muestreo`, o en `ciclos20.json` con `muestras`. Usá el [formato del ensayo](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/auditoria/ensayos.test.mjs). Las series tienen prioridad sobre las cifras transcritas y se rechazan si pertenecen a otro corte. En A11.4 adjuntá también en `valores` el dictamen de planes y la cantidad de conexiones libres de configuración. Conservá solo duraciones y conteos, sin consultas, parámetros ni identificadores de personas.

Para A16.4, fijá región, horas, topología y volumen antes de consultar las tarifas de [Container Apps](https://azure.microsoft.com/en-us/pricing/details/container-apps/) y [PostgreSQL](https://azure.microsoft.com/en-us/pricing/details/postgresql/flexible-server/). Sumá base, cómputo, caché, almacenamiento, mensajería, red y observabilidad del mismo período. Dividí por las solicitudes del período y multiplicá por mil. Separá los cargos de proveedores. Una cotización parcial se muestra en Mediciones y no sustituye el total. Indicá si el margen de capacidad corresponde al componente observado o a todo el despliegue.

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

Si analizaste evidencia parcial, registrá en el caso pendiente qué se midió, por qué falta el dictamen y la acción concreta en `siguiente`. Por ejemplo, después de una restauración podés indicar «Acordar la pérdida máxima admisible y compararla con las escrituras recuperadas». Omití el campo si todavía falta revisar la evidencia. Consultá las [tres métricas](/features/auditoria-tecnica) para interpretar el resultado.

Podés agregar al nivel de `casos` un mapa opcional `tickets` con las claves verificadas por control, por ejemplo `{"A11.1":["KAN-123","KAN-456"]}` con claves ficticias. El tablero genera enlaces locales al seguimiento en Jira. Reconstruir el informe no crea, modifica ni consulta tickets.

Para completar los ensayos de integración, documentá el resultado y el alcance en el caso de la revisión. Agregá el campo `ensayo` con el valor `convivencia` en A07.3, `reversion` en A07.4 o `reconexion` en A15.2. El tablero conserva ambas fuentes y solo acepta el resultado favorable cuando también pasaron todos los métodos requeridos de CI. Si falta el ensayo o se omitió un método, el control queda pendiente.

## Agregar mediciones locales

Trabajá con los dos commits de `corte.json`. Verificá el origen antes de copiar un informe. En la carpeta de esa pareja guardá cada archivo con su copia de `corte.json` como `<archivo>.corte.json`. El motor comprueba la declaración del corte al importar. Esta declaración manual no certifica el origen del archivo.

1. Para medir la API, usá la [prueba de carga](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/carga/README.md) completa en una copia aislada, con las opciones de volumen predeterminadas y sin otra carga pesada. Guardá el Markdown saneado como `carga.md` junto a `carga.md.corte.json`. No copies la carpeta temporal del preparador. Se comparan las metas por paso, las tasas y las dos organizaciones por separado. Un escenario incompleto no da por aprobado su grupo. El p95 global que ves por escenario sirve de contexto.
2. Para medir la portada, compilá en el front con `node scripts/tamano.mjs` y ejecutá desde el back `node scripts/auditoria/navegador.mjs <carpeta-del-corte>/navegador.json`. Requiere las dependencias del front y Chrome. Adjuntá `navegador.json.corte.json`. Se interceptan todas las solicitudes, con el catálogo de prueba y un directorio vacío. Se miden cinco cargas a 390 y 1440 px por idioma, el primer foco y axe. El heap de JavaScript es una estimación del navegador. La mediana incluye la espera del enlace, del idioma y de las fuentes. Estos datos dejan abiertos los controles de recorridos completos, teclado y presupuesto.
   Para A12.2, registrá en `revision.json` dos casos independientes con `ensayo` igual a `teclado-portada` o `teclado-privado`. En la portada agregá `teclado` con una fila por `width` (390 y 1440) e `idioma` (es-AR y en-US). Contá los `controles` habilitados para Tab y cuántos alcanzaste en `ida` y `vuelta` en orden inverso, con `nombres` accesibles y `foco` visible en ambos sentidos. Registrá las `violaciones` de axe y los resultados booleanos de `busqueda` con Enter y, en móvil, `menu` con apertura, Escape y retorno del foco. Guardá el detalle sin datos personales. La portada requiere además la medición automática del punto 2. Un fallo en la interfaz privada conserva su prioridad.
3. Para completar A12.3, copiá los campos de `corte.json` a `recorridos.json` y agregá `filas` con una fila por combinación de `width` (390 o 1440), `idioma` (es-AR o en-US) y `flujo` (directorio, mensajes, catalogos, organizaciones, avisos, reporte, integraciones, formularios o edicion). Registrá el idioma observado en `lang` (es o en), `completo` y `desborde` como booleanos. Para la edición de Catálogos registrá además los estados HTTP de guardado y recarga en `http` y `lectura` y la coincidencia del valor en pantalla y en la lectura independiente en `persistido` y `api`. El perfil exige las cuatro muestras de portada y las 36 filas. Un fallo confirmado se registra también en la revisión y conserva su prioridad.
4. Para un ensayo de restauración o consumo, agregá en `revision.json` una lista `medidas`. Cada grupo tiene `titulo` y `filas`, cada fila tiene `nombre`, `valor` y `detalle`. Indicá el volumen y las condiciones. En `casos` registrá qué falta para el dictamen. Sin metas aprobadas o tarifas aplicables, conservá las unidades observadas y el control pendiente.
5. Repetí el comando del corte con los dos SHA y `--sin-red`. Recargá el tablero y revisá **Mediciones**, **Mejoras** y las evidencias de cada área.

## Aprovechar los controles existentes

| Fuente | Qué recuperar | Qué comprobar antes de usarla |
|---|---|---|
| [CI del back](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.github/workflows/ci.yml) | Compilación, pruebas rápidas, integración, contratos y cobertura Cobertura XML | La suite entera y la cobertura salen de una pasada completa (de noche o `gh workflow run ci.yml --ref main`): una subida a `main` trae solo lo que cambió. Domain y Application miden líneas con sus unitarios. No atribuir esa cobertura a la API |
| CI del front | TypeScript, lint, Vitest con cobertura V8 y verificación de contratos | La cobertura de componentes no prueba el recorrido completo |
| [Stryker del back](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.github/workflows/mutantes.yml) y `mutantes.yml` del front | Informe de mutantes, sobrevivientes y casos sin cobertura | Se programan semanalmente y bajo demanda. Confirmar commit y alcance de Domain y `src/shared/lib` |
| Auditorías de paquetes y secretos de ambos repos | Avisos de NuGet, npm y controles existentes de secretos | Conservar identificadores y ubicación, nunca los valores detectados |
| [Carga con k6](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/carga/README.md) | Latencia por operación, tasa de error, comprobaciones y volumen | Distinguir escenario, perfil y estado de las cuotas. Un p95 general oculta operaciones lentas |
| [Recorrido automático](/manual/pruebas/recorrido-automatico), E2E real y `tamano.mjs` del front | Casos por perfil, resultados de Playwright y peso por entrada | Confirmar anchos, idioma, versión y si el proveedor fue simulado |

## Conectar las fuentes previstas

Esta tabla especifica el objetivo de cada integración. El tablero local usa Apache ECharts y lee CI, Gitleaks, cobertura, informes xUnit, presupuestos de descarga, k6 y las muestras de Playwright con axe-core. Las demás fuentes requieren revisión manual o un conector pendiente. Los conectores no deben enviar el código ni el informe a servicios públicos.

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
| Todas | Apache ECharts empaquetado en el informe local, sin CDN. Entradas del contrato de [mediciones](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/auditoria/spec.md#contrato) | Barras de revisión, avance y cumplimiento, evolución por corte, matriz de arquitectura y lista priorizada. Cada gráfico tiene una tabla equivalente |

## Leer el resultado de una fase

1. Comprobá los dos commits y el perfil. Abrí primero los bloqueos y las fuentes incompletas.
2. En un área con poco avance, revisá qué evidencia falta. Con avance completo y bajo cumplimiento, abrí los controles que fallan y sus casos.
3. Para explicar un cambio, compará el mismo indicador, unidad y población. Expresá la diferencia entre 50 % y 75 % como **25 puntos porcentuales**. No promedies percentiles ni porcentajes de proyectos con bases distintas.
4. Llevá a la lista de mejoras la causa confirmada, el alcance, el arreglo propuesto y la prueba que demuestra que se resolvió. Aplicá el [criterio de cierre](/guides/auditoria-tecnica#6-comprobá-una-mejora).
