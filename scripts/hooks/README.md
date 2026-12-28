# Controles locales y sincronización de main

## Instalación

El [inicio guiado](../../docs/despliegue/levantar-en-local.md#requisitos) clona el back y usa `pwsh scripts/hooks/instalar.ps1 -ClonarFront` desde el back para descargar el front si falta y preparar los dos. Si ya tenés las carpetas, `pwsh scripts/hooks/instalar.ps1` prepara el back y el front que esté al lado. `-SoloHooks` sigue funcionando.

Cada clon tiene su propio `scripts/hooks/activar.mjs`. Usa Node y Git sin dependencias ni red. El único ajuste que escribe es `core.hooksPath = scripts/hooks` en el `.git/config` de ese clon. Así Git encuentra los controles versionados al hacer commit. Se puede repetir en cualquier copia.

| Cuándo | Qué se comprueba |
|---|---|
| Compilación local de la solución o el AppHost de Aspire | El back ejecuta el activador desde `Directory.Build.targets` solo para el AppHost. |
| `npm ci` o `npm install` con scripts habilitados | El front lo ejecuta desde `prepare` de `package.json`. |
| Inicio de Codex o Claude Code | `SessionStart` en `.codex/hooks.json` y `.claude/settings.json` ejecuta el mismo control desde la raíz Git. La sesión necesita confiar en el proyecto y permitir el hook. Revisá la definición antes de aceptarla. |
| Otro agente o una copia nueva en una sesión abierta | `AGENTS.md` pide verificarlo antes de editar. `CLAUDE.md` importa esa regla. |
| CI | Omite la instalación local y ejecuta sus propios controles. |

Un clon hecho con Git a secas necesita una de esas entradas. Para comprobarlo a mano en la copia elegida, ejecutá `node scripts/hooks/activar.mjs`. Buscá «Hooks de calidad activos» y la carpeta correcta. Si ya hay otro directorio configurado o hooks en `.git/hooks`, los conserva y explica el conflicto. La preparación automática avisa sin interrumpir la instalación o la compilación. El comando directo devuelve error para que revises la combinación de controles. No cambies la configuración global. El front necesita el back al lado para comprobar el manual.

## Al hacer commit

- `pre-commit` comprueba las [reglas del cambio](../arneses/README.md#reglas-del-cambio) y las pruebas asociadas al índice. En el back también verifica el formato de los archivos C# preparados.
- `commit-msg` comprueba el manual y la justificación de QA con `impacto.mjs`.
- Los errores aparecen en la terminal del commit. Los cambios llegan a GitHub [por PR](../../AGENTS.md#forma-de-trabajo).

## Sincronización opcional

Solo en la PC de coordinación y por decisión explícita, `pwsh scripts/hooks/instalar-sincronizacion.ps1` registra o reemplaza la tarea de Windows «ArquitecturaBase · sincronizar main». Cada 15 minutos ejecuta `sincronizar-main.sh` en las carpetas principales. Puede mezclar cambios y **subir commits locales de main a GitHub**. No la instales en copias de trabajo. Una tarea anterior sigue activa hasta que su responsable la deshabilite en el Programador de tareas.

Los controles de calidad no crean ni cambian esa tarea. Consultá `.local/hooks/estado-main.txt` y `.local/hooks/sincronizar.log` para ver el resultado de la sincronización. Si el CI de main falla, `aviso-main` abre o actualiza el aviso en GitHub.

## Limpieza de las copias locales en Windows

La tarea independiente `ArquitecturaBase · limpiar .local` corre a las 04:10 con la sesión de Windows abierta. Si la PC está apagada, se ejecuta cuando vuelve a estar disponible. Usa Python 3.12 o superior para Windows con `psutil` y el Node del proyecto. No se instala con los hooks.

Desde el back, `python -B scripts/hooks/limpiar_local.py` muestra qué se puede quitar en las dos carpetas `.local`. Usá `--repo front` o `--repo back` para revisar una sola. Con `--aplicar` ejecuta la limpieza.

- Tras 48 horas sin cambios, limpia salidas de .NET 10, dependencias npm de las copias y cachés de Vite y Vitest.
- Tras siete días sin actividad, limpia salidas de pruebas y compilación en `.log` y `.txt` también en subcarpetas. Exige un nombre y un encabezado reconocibles, descarta textos con parches y respeta las carpetas de evidencia. También retira archivos de etapa `.tar` que Git puede reproducir byte por byte.
- Con el mismo plazo, reconoce copias de prueba sin `.git` en ambos repositorios, incluso dentro de otra carpeta. Compara la copia completa con Git. Usa el identificador del commit si es el nombre de la carpeta o busca una versión por la fecha de `docs`. Solo borra la copia si coinciden todas las rutas y contenidos. Para los dos contratos JSON que se regeneran con distintos finales de línea admite también los bytes originales de Git.
- En un proyecto del front con cambios propios puede retirar únicamente el duplicado exacto de `docs/design`, aunque el proyecto esté dentro de la `.local` del back. Preserva el código y las capturas de revisión de `ms-tour-review`. Si hay diferencias en el diseño, lo conserva entero.

La limpieza consulta la fila compartida del back, la fila local del front, las reservas y los procesos. Vuelve a comprobar los duplicados antes de borrarlos. Omite enlaces, áreas de coordinación y entregas. No elimina repositorios Git ni sus ramas. Para proteger una copia entre sesiones, creá un archivo vacío `.conservar` en su raíz. Las pruebas usan carpetas temporales y se corren con `python -B scripts/hooks/test_limpiar_local.py`.

## Lo que no cubre

- Antes de subir, ejecutá también [lo que tocaste](../arneses/README.md#turnos-de-pruebas) con turno.
- La suite completa corre de noche en CI; al subir, solo [lo que toca el cambio](../../docs/architecture/backend-hosting.md#22-qué-corre-el-ci). El control de reglas compara la punta anterior del push con la nueva. En un PR usa el primer padre del merge.
