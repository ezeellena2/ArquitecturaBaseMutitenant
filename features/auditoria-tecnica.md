---
title: "Auditoría técnica del back y del front"
sidebarTitle: "Resumen"
icon: "compass"
description: "Cómo se decide qué arreglar primero y si el arreglo funcionó."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/pruebas/auditoria-tecnica) · [Recorridos de QA](/manual/pruebas/index)</Tip>

La auditoría ayuda a decidir qué arreglar primero y a comprobar después si el arreglo funcionó. El [tablero local](/operations/auditoria-tecnica) importa resultados de GitHub Actions de ambos repositorios, calcula el avance y permite abrir la evidencia de cada control. El [simulador de QA](/manual/pruebas/auditoria-tecnica) sigue siendo un ejemplo independiente.

El perfil Hoy mide los casos de CI definidos en [fuentes](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/auditoria/fuentes.mjs). También importa la carga local con k6 y muestra mediciones de Chrome, Playwright y axe-core. Los porcentajes valen para los casos y las condiciones que figuran en cada evidencia. La [guía de evaluación](/guides/auditoria-tecnica) incluye controles que aún requieren revisión manual. La matriz de arquitectura, Gran escala y el seguimiento de cierres están en el [plan de implementación](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/auditoria/plan.md) y su [spec](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/auditoria/spec.md).

En **Mediciones** consultá el peso inicial de cada entrada del front, la latencia y los errores por escenario, la cobertura y las observaciones locales. En **Mejoras** se separan los problemas confirmados de las verificaciones pendientes. Si falta definir un límite de memoria, tiempo de recuperación, pérdida de datos o costo por volumen, el tablero conserva la medición y deja el control pendiente.

Es una herramienta de desarrollo. La auditoría de acciones de operadores se consulta en [Plataforma](/features/plataforma-legales-y-auditoria).

## Qué significa cada porcentaje

En los ocho controles con [límites aprobados](/operations/auditoria-tecnica#límites-aprobados), abrí un área y compará **Medido** y **Objetivo**. El detalle conserva el alcance, el ensayo y sus fuentes. Si un indicador falla, el control ya tiene dictamen aunque falten otras mediciones. Si ninguno falla, todos deben estar acreditados para aprobar. Una prueba de laboratorio solo califica el perfil ensayado. El histórico compara resultados con la misma versión de límites.

Elegí un corte del back y del front, un alcance y un horizonte. Antes de mirar los resultados, fijá los controles aplicables por área. Cada control pesa una vez, aun cuando lo prueben varias herramientas o tenga cien casos. Para aprobarlo tienen que cumplirse todos sus casos obligatorios.

| Resultado | Qué se sabe | Revisión | Avance | Cumplimiento |
|---|---|---|---|---|
| Cumple | Toda la evidencia requerida confirma la regla | Sí | Sí | Sí |
| Con reservas | Hay una limitación comprobada y acotada | Sí | Sí | No |
| No cumple | Hay un incumplimiento confirmado | Sí | Sí | No |
| Revisado · Pendiente | Se investigó el caso y se documentó qué falta para evaluarlo | Sí | No | No |
| Sin verificar | Falta revisar la evidencia o conseguirla | No | No | No |
| No aplica | La pieza está fuera del alcance por una razón documentada | Fuera del total | Fuera del total | Fuera del total |

**Cumplimiento demostrado** = 100 × controles que cumplen / controles aplicables.

**Revisión** = 100 × controles revisados / controles aplicables. Cuenta una vez cada evaluado y cada pendiente con evidencia analizada, motivo y próximo paso documentados. Un control sin datos o con un ticket como única referencia queda sin revisar. Podés llegar al 100 % de revisión y seguir esperando límites, dictámenes o pruebas.

**Avance** = 100 × controles evaluados / controles aplicables. Evaluados incluye cumplidos, reservas comprobadas e incumplimientos. La parte pendiente es la diferencia hasta 100 % de avance.

Mostrá también las fracciones. Redondeá a un decimal solo al presentar. Con controles aplicables y ninguno evaluado, mostrá «Sin medir» y avance 0 %. Con cero aplicables, mostrá «No aplica» con la justificación. Un resultado incompleto dice «Parcial». Si hay un riesgo crítico confirmado, el área y el corte dicen **Bloqueado**, aunque todos los demás controles pasen. Conservá los números para poder comparar.

Por ejemplo, si de cuatro controles pasan dos, falla uno y falta medir otro, tenés **50 % demostrado y 75 % de avance**. Si el pendiente pasa, subís al 75 % con el área completamente revisada. Si además corregís y verificás el fallo, llegás al 100 %. Ese valor describe los controles definidos para ese corte. No garantiza que no existan otros defectos.

## Qué se compara

- Mantené separados los horizontes **Hoy** y **Gran escala** de la [revisión de arquitectura](/guides/revisar-arquitectura). En su matriz de 36 criterios conservá el veredicto original. Una reserva por falta de evidencia se cuenta como «Sin verificar» en el cálculo y conserva su motivo.
- Para cada área, mostrá porcentaje, avance, casos pendientes, problemas por gravedad y diferencia en puntos porcentuales frente al corte comparable anterior. Separá los cortes al cambiar el catálogo, el alcance, el perfil de carga o el método. Un cero medido es distinto de «Sin medir».
- La cobertura de líneas, los mutantes detectados, el tiempo de respuesta y los errores son **mediciones independientes**. Una prueba rápida no compensa un problema de privacidad. Evitá un promedio general que esconda esas diferencias.
- Al corregir, vinculá el cambio con el hallazgo y repetí el caso afectado. El hallazgo se cierra con evidencia del nuevo corte. Si se revisó solo una parte, conservá la última evaluación completa y rotulá el resultado nuevo como parcial.

## Carpetas

| Dónde | Qué consultar |
|---|---|
| [CI del back](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.github/workflows/ci.yml) y CI del repositorio hermano | Pruebas, cobertura y controles de los dos proyectos |
| [Pruebas](/rules/tests) y [carga](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/carga/README.md) | Alcance de los indicadores disponibles y metas de los escenarios |
| [Revisiones](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/reviews/README.md) | Dictámenes de arquitectura según el desarrollo y los commits revisados |
| [Motor](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/auditoria/correr.mjs) y `.local/auditoria/` | El motor genera informes privados e historial fuera de Mintlify |

## Lo verifica

Los [casos de QA](/manual/pruebas/auditoria-tecnica#para-probar) comprueban el cálculo. `AccessTests` y `RouteIsolationMatrixTests` sirven para contrastar permisos y aislamiento. `scripts/docs-site/build.test.mjs` comprueba que las páginas se encuentren en el menú y conduzcan al manual.

`node --test "scripts/auditoria/*.test.mjs"` comprueba el cálculo, la selección de evidencia y la exportación local sin usar la red.
