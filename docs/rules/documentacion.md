# Documentación

**Regla:** todo documento es de una de tres clases, y la carpeta dice cuál. **Vivo:** cuenta lo que existe hoy; si no coincide con el código, es un error. **Decisión:** cuenta por qué se eligió algo; no se reescribe, se reemplaza. **De paso:** sirve hasta que algo termina; declara su estado y, al terminar, lo que vale pasa a un vivo y el archivo se retira.

## Cómo se hace
1. **Antes de crear un archivo,** buscá su lugar en esta tabla. Si ya hay un documento del tema, se suma ahí. No hay otras carpetas.

| Si vas a contar… | Clase | Va en | Forma |
|---|---|---|---|
| cómo se hace algo, siempre igual | vivo | `docs/rules/` | esta misma, en 60 líneas como mucho |
| cómo usa una persona un proceso del producto | vivo | `docs/manual/<área>/` | `.mdx` con el molde de [Identidad](../manual/identidad/index.mdx): portada con el circuito y una página por tarea («Dónde está», «Antes de empezar», «Paso a paso», «Qué cambia», «Comportamientos no obvios», «Errores comunes» con el texto exacto de los resources, «Seguí con»); sin nombres de clases ni rutas de la API |
| qué hace un área hoy | vivo | `docs/features/` | como [Roles](../features/roles.md): termina en `Carpetas` y `Lo verifica` |
| cómo está armado el sistema | vivo | `docs/architecture/` | secciones numeradas |
| una receta paso a paso | vivo | `docs/guides/` | para qué sirve y los pasos |
| cómo configurar, levantar y desplegar | vivo | `docs/despliegue/` | una página por tema; cada clave de configuración, en `configuracion.json` (lo compara con el código `ConfigurationInventoryTests`), del que la web arma la referencia |
| cómo configurar u operar | vivo | `docs/operations/` | una sección por tarea |
| por qué se eligió algo | decisión | `docs/decisions/` | `**Estado:** vigente\|enmendada\|heredada\|reemplazada por NNNN · **Programada:** sí\|parcial (E#)\|no (E#)` en una línea, `Contexto`, `Decisión`, `Consecuencias` y, si cambió, `Enmiendas`; si entra en una línea, solo la fila del índice, de 40 palabras como mucho, en la tabla de su tema |
| qué encontró una revisión de arquitectura | decisión | [`docs/reviews/`](../reviews/README.md) | `AAAA-MM-DD-arquitectura-<desarrollo>.md`, según su [guía](../guides/revisar-arquitectura.md); vale para los commits que nombra: no se reescribe, la reemplaza la revisión siguiente |
| qué se va a hacer en una etapa | de paso | `docs/plans/` | [etapa en paralelo](../guides/etapa-en-paralelo.md), 4.000 palabras como mucho |
| la spec de una etapa | de paso | `docs/plans/formularios/` | [plantilla](../plans/formularios/plantilla.md), 4.000 palabras como mucho |
| material para escribir otra cosa | de paso | `docs/plans/` | libre, con su condición de salida |
| lo que una revisión dejó para después | de paso | `docs/backlog.md` | una sección por origen |

2. **Un documento de paso** lleva debajo del título `**Estado:** <palabra> · <detalle>`. Hay cuatro palabras: `pendiente`, `en curso`, `cerrado` e `insumo`, que además dice `se retira cuando …`.
3. **Una spec que no entra en 4.000 palabras** sigue en `NN-parte-<tema>.md`, con secciones enteras y sus mismos números, y la principal dice en una tabla qué hay en cada parte. Es la misma etapa: `alinear-etapas` cuenta las secciones de todas sus partes.
4. **Un vivo** no declara estado. Si está ahí, vale hoy. Cambia junto con el código y lo planeado lleva `(E#)`. Cada cambio funcional actualiza la explicación y el caso «Para probar» de la misma tarea en el manual, con resultado esperado y una prueba automatizada en cada repo de código afectado. Si cambia la pantalla, renová la captura enlazada con datos ficticios. Si la tarea es nueva, sumala en el área que corresponda. Seguí el [flujo de un ticket](../../scripts/arneses/README.md#flujo-de-un-ticket) también para vincular el front y declarar los cambios internos.
5. **Una ficha funcional que el detector marca** y sigue siendo cierta lleva `**Revisado:** AAAA-MM-DD` debajo del título.
6. **Una decisión** cambia con una enmienda fechada al final de su archivo, en «Enmiendas» (si la enmienda no entra en la fila, la decisión recibe archivo), o con una decisión nueva que la reemplaza. El cuerpo no se reescribe; cambian el estado y la fila, que dice siempre lo vigente.
7. **Al cerrar una etapa,** se suma a `ClosedStages` en los dos repos, lo que sirve de su plan pasa a sus vivos y el plan se retira con `git rm` (queda en `git log --diff-filter=D -- <ruta>`).
8. **La web (Mintlify)** se arma sola en cada push a `main` con `manual/`, `despliegue/`, `rules/`, `features/`, `architecture/`, `guides/`, `operations/` y `decisions/` ([`scripts/docs-site/`](../../scripts/docs-site/build.mjs) y la rama `docs-site`, que escribe solo CI). Se edita siempre el Markdown de `docs/`, nunca la web ni esa rama.
9. **Para saber qué está viejo:** `node scripts/arneses/arnes.mjs estado-docs --detectar`, que no gasta tokens. Una contradicción de sentido solo la ve quien lee.
### Entregables de un desarrollo
Antes de programar una funcionalidad nueva, creá o actualizá su [spec](../plans/formularios/plantilla.md) y enlazala desde el índice o la hoja de ruta. La spec incluye la [matriz por operación](../guides/nuevo-desarrollo.md#matriz-por-operación). El plan de etapa asigna tareas y pruebas. Verificá que el detector reconozca la spec y sus partes antes de interpretar un informe vacío.

Con la implementación, creá o actualizá la ficha funcional con la matriz real, «Carpetas» y «Lo verifica». Enlazá manual, fichas de canales, operación y retiro según corresponda. Verificá menú, enlaces y publicación en Mintlify. Los planes y specs quedan en Git. Un análisis de solo lectura no publica cambios.

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Un archivo fuera de esta tabla, o una carpeta nueva para documentos | nadie sabría de qué clase es ni cuándo vence | el detector `formato` de `estado-docs` |
| Un documento que nadie enlaza | no lo encuentra ni una persona ni un agente | el detector `huerfanos` de `estado-docs` |
| Que un vivo anuncie algo de una etapa que ya cerró | un vivo cuenta lo que existe hoy | el detector `futuro` de `estado-docs` |
| Repetir un dato en dos documentos | se corrige uno y el otro queda mintiendo: se enlaza el que manda | la revisión (ningún test) |
| Guardar evidencia en el repo: actas, recibos, informes de corrida o logs | va a `.local/` | la revisión (ningún test) |
| Tomar como regla un `insumo` o algo `cerrado` | ya no cuenta lo que existe | la revisión (ningún test) |
## Copiá de
- `docs/features/roles.md`, para una ficha funcional.
- `docs/decisions/0046-nombre-y-apellido.md`, para una decisión.
- `docs/plans/formularios/plantilla.md`, para una spec.
## Lo verifica
- `estado-docs.test.mjs` (E11): los detectores del arnés `estado-docs` (carpeta, estado, el estado cerrado de una decisión, largo, huérfanos y anuncios vencidos).
- `HarnessTests` (E0): el formato y los enlaces de las fichas, y `ClosedStages` igual en los dos repos.
- `build.test.mjs` (E0) controla menú, guías, casos y capturas. `impacto.test.mjs` (E0) prueba el control por cambio que usan el coordinador, Git y CI.
## Detalle
[Arnés](../architecture/arnes.md) · [arneses ejecutables](../../scripts/arneses/README.md)
