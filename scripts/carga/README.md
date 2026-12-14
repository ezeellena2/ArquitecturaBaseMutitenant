# Prueba de carga (k6)

Mide cuántos pedidos por segundo aguanta una copia de la Api y qué se satura primero (E18, KAN-728). Se corre **a mano**, antes de un despliegue grande o de noche, nunca en cada PR ni en CI, y **nunca contra producción**: los escenarios solo aceptan `https://localhost` y el runner levanta su propio entorno aislado, el mismo del recorrido.

## Instalar k6
- Windows: `winget install k6 --source winget`.
- macOS: `brew install k6`. Linux: el paquete de [grafana.com/docs/k6](https://grafana.com/docs/k6/latest/set-up/install-k6/).
- Si no queda en el `PATH`, pasá su ruta con `--k6=<ruta>`.

## Correrlo
Con Docker abierto y sin otro AppHost levantado (usa los puertos fijos del recorrido, 5174 y 7280):

```
node scripts/carga/correr.mjs
node scripts/carga/correr.mjs --escenarios=bandeja,webhook --contactos=20000 --mensajes=500000 --sin-build
```

El runner compila la solución, levanta el AppHost con `MT_E2E_ISOLATED=1`, le pide al preparador la orden `load` (`tools/ArquitecturaBaseMultitenant.RealE2ESetup/LoadCommand.cs`), corre cada escenario con `k6 run` y apaga el entorno siempre, también si algo falla o lo cortás con Ctrl+C. Los tokens y las cookies de los operadores quedan en el temporal del entorno, que se borra al apagar; nunca se imprimen.

| Opción | Por defecto | Qué cambia |
|---|---|---|
| `--escenarios=a,b` | los cinco | cuáles corren; el orden es siempre el de la tabla de abajo |
| `--operadores=N` | 50 | operadores de la organización grande (1 a 200) |
| `--contactos=N`, `--mensajes=N`, `--auditoria=N` | 2.000, 40.000, 20.000 | volumen de la organización grande (hasta 200.000, 5.000.000 y 2.000.000) |
| `--organizaciones=N`, `--operadores-chicas=N` | 4, 2 | organizaciones chicas y sus operadores |
| `--contactos-chicas=N`, `--mensajes-chicas=N`, `--auditoria-chicas=N` | 100, 1.000, 500 | volumen de cada chica |
| `--sin-build`, `--k6=<ruta>` | | no compila antes; otro ejecutable de k6 |

Con los valores por defecto, la siembra tarda segundos y cada escenario alrededor de un minuto.

## Escenarios y metas
Cada escenario es un archivo de `escenarios/` y sus metas son `thresholds` de k6 (`escenarios/logica.js`). Todos exigen menos de 1 % de pedidos fallidos y más de 99 % de comprobaciones bien.

| Escenario | Qué hace | Meta de p95 |
|---|---|---|
| `bandeja` | cada operador de la organización grande mira la bandeja, «Sin tomar» y una conversación, con pausas de persona | 800 ms la lista y la conversación, 500 ms «Sin tomar» |
| `webhook` | ráfagas de mensajes firmados de Meta, hasta 100 por segundo | 300 ms |
| `listado` | contactos por página y con búsqueda, y la auditoría siguiendo el cursor | 800 ms |
| `vecino-ruidoso` | la grande sube a 40 vueltas por segundo mientras las chicas siguen tranquilas | 500 ms las chicas, 1.500 ms la grande |
| `ingreso` | pedir el código, autorizar como empresa con PKCE y canjear el token | 800 ms cada paso |

Un 429 del pedido de código (la espera entre envíos de un mismo correo) es esperado: no cuenta como error y el informe lo muestra aparte. El entorno aislado arranca con las cuotas de pedidos al máximo, así que la prueba mide la copia y no el limitador. El ingreso corre último porque pide códigos de los mismos operadores.

## Leer el informe
Al terminar, el runner imprime el informe y lo deja en `.local/carga/informe-<fecha>.md`. Por escenario dice:
- cuántos pedidos por segundo aguantó, su p95 y el porcentaje de errores;
- **qué se saturó primero**: el primer pool de conexiones a PostgreSQL que abrió todas las suyas (con el segundo desde que empezó el muestreo, que arranca un poco antes que k6: por eso no se informa la tasa pedida en ese momento), si no, las vueltas que k6 descartó porque la copia respondía más lento de lo que llegaban, si no, la meta de latencia que quedó en rojo;
- cada meta en verde o rojo, y el máximo de conexiones abiertas y ocupadas por pool (`app`, `cache`, `messaging`, `jobs`, `health`) contra su tope (`Database:Pools`), y las esperas por lock.

El uso del pool no es una meta de k6: la Api no lo publica (`/health` responde una sola palabra y las métricas de Npgsql van por OpenTelemetry). Lo muestrea el preparador cada medio segundo en `pg_stat_activity`, por el `Application Name` de cada pool. Un pool que abre todas sus conexiones no es un error en sí: es lo primero a mirar si la latencia sube.

El runner sale con 1 si alguna meta quedó en rojo, un escenario no terminó o no dejó su resumen, o la corrida se cortó antes de completar los escenarios pedidos.

## Pruebas
`node --test "scripts/carga/*.test.mjs"` prueba la lógica pura (argumentos, la orden y su respuesta, los escenarios y el informe), y `LoadVolumeSeederTests` (E18, KAN-728) la siembra y el ingreso de un operador contra la Api real. La corrida con k6 solo es manual.
