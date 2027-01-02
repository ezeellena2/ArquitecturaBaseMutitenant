---
title: "Ciclo de vida, históricos y escala"
sidebarTitle: "Históricos y crecimiento"
icon: "history"
---

<Info>
**Regla:** antes de programar cualquier desarrollo, incluso de front, definí para cada dato su dueño, crecimiento, consultas, conservación y prueba a diez años. Al cerrar contrastá cada decisión con el cambio y los resultados. La [ADR 0084](/decisions/0084-ciclo-de-vida) separa esta obligación de la infraestructura futura.
</Info>

## Cómo se hace
1. Completá el [paso 3](/guides/nuevo-desarrollo#premisas-del-plan) por familia generada o consultada. Estimá altas y bytes por registro con índices, revisiones, adjuntos y copias por separado. Proyectá filas vivas, costo y capacidad al pico y a diez años, con millones de registros y una organización dominante. Indicá cómo validar la estimación y qué tarea resuelve cada incertidumbre.
2. Ubicá la tabla en [H01](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/almacenamiento/10-almacenamiento-hibrido/inventario.md) con su [familia](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/almacenamiento/10-historicos/crecimiento.md). El signo `?` de H01 solo admite deuda previa y el control del cambio impide sumar candidatas. Identificá límite efectivo o crecimiento ilimitado. En este último caso implementá `IGrowsWithoutBound`. Declarala en `PersonalDataPurgeTests` si corresponde a su inventario de datos personales y en `TableRetention.txt` solo si no figura allí. Probá la baja también en los módulos. Revisá también dependientes, entregas, errores y fuentes de reportes.
3. Separá operación inmediata, historia interactiva, recuperación y análisis. Si leer el estado actual exige recorrer el historial, mantené el estado o la referencia vigente en la misma transacción. Conservá revisiones inmutables cuando sea necesario reproducir lo decidido. Definí cómo reconstruir y conciliar resúmenes, con zona, corte y antigüedad admisible.
4. Proyectá solo columnas necesarias, sin seguimiento. Índice según predicados y orden real, con organización, empresa cuando aplica, tiempo y desempate único. Acotá períodos y lotes, usá cursor estable y totales acotados donde el contrato lo permita. Exportá por flujo o trabajo recuperable. Probá el SQL bajo RLS y el cliente anterior.
5. Indicá qué queda disponible al instante, qué se archiva, cómo se recupera, qué se conserva, anonimiza o elimina y quién lo autoriza. Aplicá las [políticas vigentes](/architecture/limpiezas-y-retencion) a cada copia. Un bloqueo de conservación impide retirar. Conciliá destino e integridad antes de cortar y ensayá restauración.
6. Revalidá organización, empresa, identidad, módulo y permisos en todos los niveles y canales al descubrir, ejecutar y entregar. Fuera de RLS aislá los objetos y su manifiesto en servidor. Limitá el trabajo por organización con turnos y cuotas. Medí el efecto en las demás.
7. Declarar que no aplica exige que no se generen **ni se consulten** datos crecientes y explicar por qué. En toda otra respuesta exigí prueba de volumen con resultado esperado. Aplicá los [límites aprobados](/operations/auditoria-tecnica) donde correspondan. Al cierre, revisá código, consulta, índice, prueba y resultado real. Derivá la activación futura a una tarea con condición medible.

## Prohibido
| Evitá | Riesgo | Control |
|---|---|---|
| Postergar el análisis o excluir una pantalla porque solo lee | La consulta crece igual | Premisas, revisión y CI |
| Materializar todo, N+1, OFFSET profundo o COUNT irrestricto | Una lista satura el servicio | [Rendimiento](/rules/rendimiento) y [reglas del cambio](/guides/reglas-del-cambio) |
| Ocultar deuda quitando una excepción, cambiar totales o imponer plazos por antigüedad | Regresión o pérdida de datos | Revisión de contrato y política, prueba con dos versiones |

## Copiá de
- [OrganizationAuditReader.cs](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Readers/OrganizationAuditReader.cs) para cursor y detalle por lote.
- [IGrowsWithoutBound.cs](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Common/IGrowsWithoutBound.cs) y [retención](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.ArchitectureTests/TableRetention.txt) para clasificar.

## Lo verifica
- `premisas.test.mjs` y `listados.test.mjs` cubren la declaración y las consultas directas reconocibles. Revisá a mano las consultas compuestas, SQL directo y la validez de las estimaciones.
- `StorageLocationTests` y `TableRetentionTests` contrastan tablas, familias y conservación.
- `ConstantQueryCountTests` y `QueryIndexPlanTests` verifican consultas y planes en las rutas cubiertas.

## Detalle
[Desarrollo y cierre](/guides/nuevo-desarrollo) · [Paginado](/rules/paginado-y-busqueda) · [E10-R](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/almacenamiento/10-historicos/plan.md)
