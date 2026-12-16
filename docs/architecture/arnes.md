# El arnés: cómo se guía a quien programa (persona o IA)

> **Objetivo:** que nadie invente. Un agente que abre un archivo tiene que encontrar, en la misma carpeta o a un enlace de distancia, **la regla, el archivo modelo para copiar y el test que lo va a frenar si se equivoca**. El arnés del front es espejo de este: `../ArquitecturaBaseMutitenantFront/docs/architecture/arnes.md`.

Para ver qué pasa al preparar un commit, consultá [Arneses del cambio](../guides/reglas-del-cambio.md). Incluye el circuito, ejemplos de errores y avisos, y los comandos para probar el cambio.

## 1. Los cuatro niveles

| Nivel | Qué es | Dónde | Tamaño |
|---|---|---|---|
| 0. Índice | Reglas que no se negocian, "dónde va cada cosa" y la tabla "si vas a tocar X, leé Y" | `AGENTS.md` de la raíz (`CLAUDE.md` = `@AGENTS.md`) | ≤ 140 líneas |
| 1. Fichas | Una por tema, con formato fijo (§2) | `docs/rules/<tema>.md` | 20 a 60 líneas cada una |
| 2. Punteros por carpeta | Responsabilidad y enlace a su ficha o feature | `AGENTS.md` + `CLAUDE.md` (`@AGENTS.md`) en cada carpeta del mapa (§3) | 1 a 3 líneas en las carpetas de capa; una línea, a `docs/features/<área>.md`, en las carpetas de un área |
| 3. Verificación | Tests de arquitectura, analizadores, `BannedSymbols.txt`, `CodeMetricsConfig.txt` (el umbral de CA1502), `TreatWarningsAsErrors` | `tests/*.ArchitectureTests`, `.editorconfig` | una verificación por regla |

Además hay **recetas** paso a paso en `docs/guides/` (la tabla del `AGENTS.md` raíz enlaza la de cada tarea) y un **área de referencia** (Roles): código real para copiar, no ejemplos inventados.

**Cómo llega cada nivel al agente:**
- **Claude Code** carga el `CLAUDE.md` de la raíz al empezar y el de cada subcarpeta cuando lee archivos de ella.
- **Codex** lee los `AGENTS.md` desde la raíz hasta la carpeta en la que trabaja.

Cada raíz del mapa lleva los dos archivos; sus subcarpetas heredan ese puntero.

**Por qué los punteros son cortos:** se cargan en cada sesión que toca la carpeta. El detalle vive en la ficha, que se lee solo si hace falta, y la ficha a su vez enlaza la sección de `backend.md`. Ninguna regla está escrita dos veces: un puntero **nombra** la ficha, no la copia.

## 2. Formato de una ficha (`docs/rules/<tema>.md`)

```markdown
# <Tema>

**Regla:** una o dos oraciones.

## Cómo se hace
- pasos concretos, con nombres reales de tipos y métodos
- un bloque de código mínimo, copiado del área de referencia (no inventado)

## Prohibido
- lo que rompe la regla, con el motivo en media línea

## Copiá de
- `ruta/al/archivo/real.cs`: qué mirar ahí

## Lo verifica
- `NombreDelTest` / analizador / BannedSymbols: qué falla y cómo se ve el error

## Detalle
- enlace a la sección de backend.md o multitenancy.md
```

Una ficha sin "Lo verifica" está **incompleta**. Todo test de "Lo verifica" lleva la marca `(E#)` de la etapa donde nace; también la lleva un archivo de "Copiá de" que nace en una etapa posterior. `HarnessTests` exige su existencia recién cuando esa etapa cierra. Si la regla todavía no tiene un test previsto en ninguna etapa, se escribe `Pendiente: <test que falta>` y se suma a una etapa del plan, y desde ahí pasa a llevar `(E#)`.

## 3. Mapa de carpetas → punteros

El mapa de responsabilidades y punteros vive en [arbol.md](arbol.md#mapa-de-carpetas--punteros).

## 4. La tabla "si vas a tocar X, leé Y" (vive en el `AGENTS.md` raíz)

La tabla está solo en el [`AGENTS.md` raíz](../../AGENTS.md#antes-de-escribir-código-el-arnés) y no se copia en otro lado. Cada fila lleva a una ficha de `docs/rules/` o, si el tema es operativo, a una guía de `docs/guides/` o `docs/operations/`.

Para [empezar un desarrollo](../guides/nuevo-desarrollo.md), aplicá las fichas a cada recorrido y elegí qué prueba o detector cubre los riesgos nuevos.

## 5. El arnés se verifica a sí mismo

`HarnessTests`, en `ArchitectureTests`, falla si:
1. una raíz de proyecto, área o módulo del mapa que ya existe, no tiene `AGENTS.md` y `CLAUDE.md`, o su `CLAUDE.md` no es `@AGENTS.md`;
2. un `AGENTS.md` o una ficha tiene un enlace roto, sea a una ficha, a un archivo "Copiá de" o a una sección (salvo los marcados `(E#)` de una etapa que todavía no cerró);
3. una ficha no tiene las secciones del formato (§2), o su "Lo verifica" nombra una clase C# `*Tests` sin método `[Fact]`/`[Theory]` o un archivo `.test.mjs`, `.test.ts` o `.test.tsx` que no existe, salvo que lleve `(E#)` de una etapa que todavía no cerró o diga `Pendiente:`; revisa el repo hermano cuando está presente;
4. el `AGENTS.md` raíz pasa las 140 líneas, o un puntero pasa las 3.
5. la cadena de `AGENTS.md` que carga un agente, desde la raíz hasta una carpeta, suma más de 30 KB: las reglas tienen que entrar enteras al empezar.

El `AGENTS.md` raíz está cerca de sus dos topes (las 140 líneas y casi todo el peso de la cadena): lo que se suma ahí se compensa acortando otra fila o llevándolo a una ficha.

Las etapas cerradas viven en una lista explícita de `HarnessStage`, que usan `HarnessTests` y se actualiza en el cierre de cada etapa, en la fase de cierre del conductor. Las etapas pueden cerrarse fuera de orden; una referencia o test se exige solo cuando su etapa está en la lista. En particular, cerrar E6 después de E4 no cierra E5.

Así, mover un archivo modelo o renombrar un test rompe el build hasta que se actualiza la guía: la documentación no puede quedar vieja en silencio.

Cada CI usa solo su propio checkout: los enlaces y los tests del repo hermano se verifican cuando ese checkout está al lado, como en la máquina de quien programa, y en CI se saltean.

## 6. Mantenimiento

- **Convención transversal nueva o modificada** → ficha (o sección de una ficha existente) + verificación pertinente, mediante un test existente o nuevo cuando haga falta, y fila en la tabla "si vas a tocar X, leé Y" del `AGENTS.md` raíz si corresponde, **en el mismo commit** que el código que la introduce. Una decisión local se registra en la feature o en una línea del plan de la etapa y, si agrega lógica, se cubre con su test de conducta; no crea una ficha ni una guarda de arquitectura por sí sola.
- **Carpeta nueva del mapa** → sus dos punteros en la misma tarea.
- **Un desarrollo terminado** → su revisión de arquitectura, una vez ([revisar-arquitectura](../guides/revisar-arquitectura.md)); lo que encuentre que se pueda controlar con código se propone como test de arquitectura.
- **Un agente inventó algo** → se corrige el código. Si el error se puede repetir, conviene aclarar la ficha o el puntero que no lo guió, pero no es un paso del cierre.
- Al cerrar la etapa alcanza con el detector en 0 dentro de los tests enteros de la revisión (`node scripts/arneses/arnes.mjs realinear-docs --detectar`). El arnés completo ([arneses ejecutables](../../scripts/arneses/README.md), [ADR 0037](../decisions/0037-arneses-ejecutables.md)), que arregla lo mecánico y deja en una copia aparte de `HEAD`, sin ramas, lo que hace falta mirar, se corre solo si el detector encuentra algo. `HarnessTests` sigue siendo la red final.

Durante una etapa, cada cambio coherente se verifica con su test focal y el build del proyecto afectado; las integraciones relevantes se suman al tocar rutas, persistencia, autenticación o aislamiento. Las suites completas de ambos repos corren al cerrar la etapa, en su revisión; el E2E real y la comparación visual, una vez por bloque, en la prueba integral de su cierre ([conducir una etapa](../guides/conducir-una-etapa.md)). No se repiten por cada paso interno.
