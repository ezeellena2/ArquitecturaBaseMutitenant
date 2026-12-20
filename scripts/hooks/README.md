# Guarda de main

main estuvo días en rojo sin que nadie lo viera, con 11 commits que nunca se habían subido (13/12/2026). Como todas
las sesiones commitean en main, desde entonces lo cuidan cuatro piezas:

| Pieza | Qué hace |
|---|---|
| `pre-commit` | Comprueba las [reglas del cambio](../arneses/README.md#reglas-del-cambio) sobre el índice. Ejecuta las pruebas de comportamiento asociadas a las fuentes preparadas y comprueba el formato de los `.cs` que entran (`dotnet format whitespace --folder` sobre una copia de esos archivos y sus `.editorconfig` del índice). |
| `post-commit` | Después de cada commit en main corre `sincronizar-main.sh` en segundo plano: integra lo nuevo de GitHub y sube main, así el CI corre sobre cada commit. |
| `sincronizar-main.sh` | Deja main local igual a GitHub sin tocar el trabajo sin commitear: adelanta main si GitHub tiene commits nuevos, mezcla si los dos tienen commits propios y no hay conflictos ni archivos traídos con cambios sin commitear, y sube lo que falta. Si no puede, no toca nada y lo anota. |
| `aviso-main` (en `ci.yml`) | Si el CI de un push a main falla, abre el issue «main en rojo» en GitHub (o le suma la corrida); cuando main vuelve a verde, lo cierra. |

El estado de la última sincronización, con el último CI de main, queda en `.local/hooks/estado-main.txt`, y el
historial en `.local/hooks/sincronizar.log`.

## Instalación

Una vez por clon, en PowerShell:

```powershell
pwsh scripts/hooks/instalar.ps1
```

Activa los hooks en el back y en el front si está al lado. Con `pwsh scripts/hooks/instalar.ps1 -SoloHooks` solo activa los hooks. Sin ese parámetro registra además la tarea programada
«ArquitecturaBase · sincronizar main», que corre `sincronizar-main.sh` cada 15 minutos en el back y en el front.

## Limpieza de las copias locales en Windows

La tarea independiente `ArquitecturaBase · limpiar .local` corre a las 04:10 con la sesión de Windows abierta. Si la PC está apagada, se ejecuta cuando vuelve a estar disponible. Usa Python 3.12 o superior para Windows con `psutil` y el Node del proyecto. No se instala con los hooks.

Desde el back, `python -B scripts/hooks/limpiar_local.py` muestra qué se puede quitar en las dos carpetas `.local`. Usá `--repo front` o `--repo back` para revisar una sola. Con `--aplicar` ejecuta la limpieza.

- Tras 48 horas sin cambios, limpia salidas de .NET 10, dependencias npm de las copias y cachés de Vite y Vitest.
- Tras siete días, limpia logs sueltos y archivos de etapa `.tar` que Git puede reproducir byte por byte. En copias de etapa del front sin `.git` también compara `docs/design` con el historial. Solo quita ese duplicado si coinciden todos los nombres y contenidos. Se conserva el original del repositorio y se excluyen las capturas de revisión de `ms-tour-review`.

La limpieza consulta la fila compartida del back, la fila local del front, las reservas y los procesos. Omite las copias con enlaces, las áreas de coordinación y las entregas. Para proteger una copia entre sesiones, creá un archivo vacío `.conservar` en su raíz. No elimina repositorios, parches ni respaldos. Las pruebas usan carpetas temporales y se corren con `python -B scripts/hooks/test_limpiar_local.py`.

## Lo que no cubre

- Un commit armado con un índice propio (`git commit-tree` y `git update-ref`) no pasa por los hooks: lo sube la tarea
  programada en los 15 minutos siguientes, y quien lo armó corre `dotnet format` antes.
- Las suites completas corren en CI. El control de reglas compara la punta anterior del push con la nueva. En un PR usa el primer padre del merge.
