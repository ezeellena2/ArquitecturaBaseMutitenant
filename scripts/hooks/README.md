# Guarda de main

Los cambios entran a main [por PR](../../AGENTS.md#forma-de-trabajo). Estas cinco piezas mantienen el main de la PC igual al de
GitHub y avisan si queda en rojo:

| Pieza | Qué hace |
|---|---|
| `pre-commit` | Comprueba las [reglas del cambio](../arneses/README.md#reglas-del-cambio) sobre el índice. Ejecuta las pruebas de comportamiento asociadas a las fuentes preparadas y comprueba el formato de los `.cs` que entran (`dotnet format whitespace --folder` sobre una copia de esos archivos y sus `.editorconfig` del índice). |
| `commit-msg` | Comprueba el manual y la justificación de QA del commit con `impacto.mjs`. En una copia usá el [control por rango](../arneses/README.md#flujo-de-un-ticket). |
| `post-commit` | Solo actúa si alguien commitea en main, que no corresponde: corre `sincronizar-main.sh` y ese commit **se sube a GitHub sin PR**. |
| `sincronizar-main.sh` | Deja main local igual a GitHub sin tocar el trabajo sin commitear: adelanta main si GitHub tiene commits nuevos, mezcla si los dos tienen commits propios y no hay conflictos ni archivos traídos con cambios sin commitear, y sube lo que falta. Si no puede, no toca nada y lo anota. |
| `aviso-main` (en `ci.yml`) | Si el CI de un push a main falla, abre el issue «main en rojo» en GitHub (o le suma la corrida). También si falla la pasada completa de la noche. Lo cierra el verde que vuelve a probar lo que falló. |

El estado de la última sincronización, con el último CI de main, queda en `.local/hooks/estado-main.txt`, y el
historial en `.local/hooks/sincronizar.log`.

## Instalación

Una vez, en las carpetas principales y no en las copias de trabajo, en PowerShell:

```powershell
pwsh scripts/hooks/instalar.ps1
```

Activa los hooks en el back y en el front si está al lado. Con `pwsh scripts/hooks/instalar.ps1 -SoloHooks` solo activa los hooks. Sin ese parámetro registra además la tarea programada
«ArquitecturaBase · sincronizar main», que corre `sincronizar-main.sh` cada 15 minutos en el back y en el front.

## Limpieza de las copias locales en Windows

La tarea independiente `ArquitecturaBase · limpiar .local` corre a las 04:10 con la sesión de Windows abierta. Si la PC está apagada, se ejecuta cuando vuelve a estar disponible. Usa Python 3.12 o superior para Windows con `psutil` y el Node del proyecto. No se instala con los hooks.

Desde el back, `python -B scripts/hooks/limpiar_local.py` muestra qué se puede quitar en las dos carpetas `.local`. Usá `--repo front` o `--repo back` para revisar una sola. Con `--aplicar` ejecuta la limpieza.

- Tras 48 horas sin cambios, limpia salidas de .NET 10, dependencias npm de las copias y cachés de Vite y Vitest.
- Tras siete días sin actividad, limpia salidas de pruebas y compilación en `.log` y `.txt` también en subcarpetas. Exige un nombre y un encabezado reconocibles, descarta textos con parches y respeta las carpetas de evidencia. También retira archivos de etapa `.tar` que Git puede reproducir byte por byte.
- Con el mismo plazo, reconoce copias de prueba sin `.git` en ambos repositorios, incluso dentro de otra carpeta. Compara la copia completa con Git. Usa el identificador del commit si es el nombre de la carpeta o busca una versión por la fecha de `docs`. Solo borra la copia si coinciden todas las rutas y contenidos. Para los dos contratos JSON que se regeneran con distintos finales de línea admite también los bytes originales de Git.
- En un proyecto del front con cambios propios puede retirar únicamente el duplicado exacto de `docs/design`, aunque el proyecto esté dentro de la `.local` del back. Preserva el código y las capturas de revisión de `ms-tour-review`. Si hay diferencias en el diseño, lo conserva entero.

La limpieza consulta la fila compartida del back, la fila local del front, las reservas y los procesos. Vuelve a comprobar los duplicados antes de borrarlos. Omite enlaces, áreas de coordinación y entregas. No elimina repositorios Git ni sus ramas. Para proteger una copia entre sesiones, creá un archivo vacío `.conservar` en su raíz. Las pruebas usan carpetas temporales y se corren con `python -B scripts/hooks/test_limpiar_local.py`.

## Lo que no cubre

- Una copia de trabajo no tiene los hooks. Ahí las reglas del cambio y el formato los comprueba [`tocado.mjs`](../arneses/README.md#turnos-de-pruebas), antes de subir.
- La suite completa corre de noche en CI; al subir, solo [lo que toca el cambio](../../docs/architecture/backend-hosting.md#22-qué-corre-el-ci). El control de reglas compara la punta anterior del push con la nueva. En un PR usa el primer padre del merge.
