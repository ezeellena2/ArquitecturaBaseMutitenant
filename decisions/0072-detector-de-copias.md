---
title: "ADR 0072 · Un detector de copias con una línea base que solo baja"
sidebarTitle: "Un detector de copias con una línea base que solo baja"
---

<Info>
**Estado:** enmendada · **Programada:** sí · **Aceptada:** 2026-11-29
</Info>

## Contexto

La regla es que la lógica se escribe una vez ([duplicacion](/rules/duplicacion)). Hasta acá la cuidaba solo la revisión. Un bloque copiado en lugar de sacar la pieza común hace que la próxima corrección se haga en un lugar y se olvide en el otro.

## Decisión

1. **`DuplicateCodeTests`** lee `src/` con Roslyn y marca las copias exactas de 100 tokens o más, sin contar espacios, comentarios, usings, atributos ni el namespace.
2. **El umbral es 100** porque, medido el 2026-11-29, las 30 copias que salen son copias reales. Con 75 aparecen 71, incluidas implementaciones vacías que pide una interfaz; con 50 aparecen 230, con estructura de entidades que no se parecen entre sí.
3. **Una línea base que solo baja.** Las 30 copias van a `DuplicateCodeBaseline.txt` en lugar de arreglarse en el mismo cambio, porque tocan áreas que otras sesiones tienen a medias.
4. **Corre con los tests de arquitectura,** sin Node ni Java.

## Alternativas descartadas

- **jscpd o PMD CPD:** suman Node o Java a los tests del back.
- **Un umbral de 75 o de 50 tokens:** marca como copias cosas que no lo son.
- **Arreglar las 30 copias en el mismo cambio:** pisa áreas que otras sesiones tienen a medias.

## Consecuencias

- Una copia nueva de 100 tokens en `src/` rompe los tests. Cómo sacar lo común y qué mira el detector: [duplicacion](/rules/duplicacion).
- Los tests (`tests/`) no entran: cada test repite su preparación para leerse solo.

## Enmiendas

**2026-11-29.** El front tiene el mismo detector, `duplicate-code.test.ts`, que lee los tokens del árbol del compilador de TypeScript, con el mismo umbral: con 100 salen 7 copias reales; con 75, 24, y con 50, 86, con el pie de cada diálogo y las props de cada tabla ([ficha del front](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/rules/duplicacion.md)). El mismo día se sacaron las 30 copias del back y las 7 del front: las dos líneas base quedaron vacías y su techo en 0 (`BaselineCeiling`), así que toda copia de 100 tokens falla.
