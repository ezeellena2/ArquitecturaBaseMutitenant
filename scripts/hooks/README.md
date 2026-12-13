# Guarda de main

main estuvo días en rojo sin que nadie lo viera, con 11 commits que nunca se habían subido (13/12/2026). Como todas
las sesiones commitean en main, desde entonces lo cuidan cuatro piezas:

| Pieza | Qué hace |
|---|---|
| `pre-commit` | Antes de cada commit controla el formato de los `.cs` que entran, igual que el CI (`dotnet format whitespace --folder`, unos segundos). Si falla, dice cómo arreglarlo. |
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
- El hook controla solo el formato. Los tests completos corren en el CI de cada commit, y si fallan llega el aviso.
