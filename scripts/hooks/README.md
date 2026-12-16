# Guarda de main

main estuvo días en rojo sin que nadie lo viera, con 11 commits que nunca se habían subido (13/12/2026). Como todas
las sesiones commitean en main, desde entonces lo cuidan cuatro piezas:

| Pieza | Qué hace |
|---|---|
| `pre-commit` | Comprueba las [reglas del cambio](../arneses/README.md#reglas-del-cambio) sobre el índice. Ejecuta las pruebas de comportamiento asociadas a las fuentes preparadas y comprueba el formato de los `.cs` que entran (`dotnet format whitespace --folder`). |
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

Activa los hooks (`git config core.hooksPath scripts/hooks`) y registra la tarea programada
«ArquitecturaBase · sincronizar main», que corre `sincronizar-main.sh` cada 15 minutos en el back y en el front.

## Lo que no cubre

- Un commit armado con un índice propio (`git commit-tree` y `git update-ref`) no pasa por los hooks: lo sube la tarea
  programada en los 15 minutos siguientes, y quien lo armó corre `dotnet format` antes.
- Los tests completos corren en CI. El piloto de reglas revisa en CI el último commit contra su primer padre. En un push de varios commits, los anteriores dependen de los controles locales.
