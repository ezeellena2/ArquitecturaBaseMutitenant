// Corre una tanda de la calificación de las acciones del Asistente (ADR 0068 §12), con un tope de gasto obligatorio.
// Sin --real usa el modelo simulado: no gasta y no califica nada. Con --real llama al proveedor: la autoriza el dueño cada vez.
import { spawnSync } from 'node:child_process'
import { existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

const raiz = path.resolve(import.meta.dirname, '../..')
const archivo = path.join(raiz, 'src/ArquitecturaBaseMultitenant.Application/Modules/Assistant/Actions/qualified-actions.json')
const contrato = path.join(raiz, 'docs/contracts/assistant-actions.json')
/** Entrada y salida por caso, estimadas el 26/12: 31.600 tokens a USD 2 y 1.000 a USD 10 por millón. */
export const costoPorCaso = 0.073
export const topeMaximo = 60
const clasesDeCaso = 5

export const tandas = {
  primera: { acciones: ['users.invite@1', 'users.edit@1', 'users.remove@1', 'helpdesk.create@2'], generales: 5 },
  usuarios: { acciones: ['users.invite@1', 'users.edit@1', 'users.remove@1', 'users.invitation.resend@1', 'users.status.edit@1'], generales: 20 },
  soporte: { acciones: ['helpdesk.create@2', 'helpdesk.reply@1', 'helpdesk.confirm@1', 'helpdesk.join@1', 'helpdesk.remove@1'], generales: 20 },
}

export function leerPedido(args, publicadas) {
  const valores = new Map()
  const conValor = ['--tope', '--tanda', '--acciones', '--veces', '--generales', '--modelo', '--salida']
  for (let i = 0; i < args.length; i++) {
    if (args[i] === '--real' || args[i] === '--guardar') valores.set(args[i], true)
    else if (conValor.includes(args[i]) && args[i + 1] !== undefined && !args[i + 1].startsWith('--')) valores.set(args[i], args[++i])
    else throw new Error(`No reconozco «${args[i]}».`)
  }
  const tope = Number(valores.get('--tope'))
  if (!valores.has('--tope') || !(tope > 0) || tope > topeMaximo) throw new Error(`Falta --tope, en dólares: más de 0 y hasta ${topeMaximo}.`)
  if (valores.has('--tanda') === valores.has('--acciones')) throw new Error('Elegí --tanda o --acciones.')
  const tanda = valores.has('--tanda') ? tandas[valores.get('--tanda')] : { acciones: valores.get('--acciones').split(','), generales: 20 }
  if (!tanda) throw new Error(`No existe esa tanda. Hay: ${Object.keys(tandas).join(', ')}.`)
  const ajenas = tanda.acciones.filter((accion) => !publicadas.includes(accion))
  if (ajenas.length > 0) throw new Error(`No están en el contrato: ${ajenas.join(', ')}.`)
  const entero = (nombre, porDefecto, minimo, maximo) => {
    const valor = Number(valores.get(nombre) ?? porDefecto)
    if (!Number.isInteger(valor) || valor < minimo || valor > maximo) throw new Error(`${nombre} va de ${minimo} a ${maximo}.`)
    return valor
  }
  const real = valores.has('--real')
  const veces = entero('--veces', real ? 3 : 1, 1, 5)
  const generales = entero('--generales', tanda.generales, 0, 20)
  const guardar = valores.has('--guardar')
  if (guardar && !real) throw new Error('--guardar va solo con --real: el modelo simulado no califica nada.')
  if (guardar && veces < 3) throw new Error('Para guardar hacen falta 3 vueltas: el modelo no contesta siempre igual.')
  if (guardar && generales === 0) throw new Error('Para guardar hacen falta los casos generales.')
  const casos = (tanda.acciones.length * clasesDeCaso + generales) * veces
  return { acciones: tanda.acciones, veces, generales, tope, real, guardar, modelo: valores.get('--modelo') ?? 'claude-sonnet-5-5',
    salida: path.resolve(valores.get('--salida') ?? path.join(raiz, '.local/calificacion/resultado.json')), casos, estimado: casos * costoPorCaso }
}

/** Suma lo calificado a la lista: una fila por acción, versión y modelo. La que se volvió a correr y ya no pasa, sale. */
export function unir(actuales, resultado, corridas) {
  const clave = (fila) => `${fila.action}@${fila.version}|${fila.providerModelId}`
  const nuevas = new Set(resultado.qualified.map(clave))
  const quedan = actuales.filter((fila) => !nuevas.has(clave(fila))
    && !(fila.providerModelId === resultado.model && corridas.includes(`${fila.action}@${fila.version}`)))
  return [...quedan, ...resultado.qualified].sort((a, b) => clave(a).localeCompare(clave(b), 'en'))
}

const dolares = (valor) => `USD ${valor.toFixed(2).replace('.', ',')}`

function correr() {
  const publicadas = JSON.parse(readFileSync(contrato, 'utf8'))
  const lista = (Array.isArray(publicadas) ? publicadas : publicadas.actions).map((accion) => `${accion.id}@${accion.version}`)
  const pedido = leerPedido(process.argv.slice(2), lista)
  console.log(`${pedido.real ? 'MODELO REAL' : 'Modelo simulado'} · ${pedido.acciones.length} acciones · ${pedido.casos} casos · tope ${dolares(pedido.tope)}`
    + (pedido.real ? ` · estimado ${dolares(pedido.estimado)} con ${pedido.modelo}` : ' · sin gasto'))
  mkdirSync(path.dirname(pedido.salida), { recursive: true })
  if (existsSync(pedido.salida)) rmSync(pedido.salida)
  const proyecto = 'tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/ArquitecturaBaseMultitenant.Api.IntegrationTests.csproj'
  const corrida = spawnSync('dotnet', ['test', '--project', proyecto, '--', '--filter-method', '*The_requested_batch_runs_within_its_budget'], {
    cwd: raiz, stdio: ['ignore', 'pipe', 'inherit'], encoding: 'utf8', maxBuffer: 256 * 1024 * 1024,
    env: { ...process.env, MT_QUALIFY_OUTPUT: pedido.salida, MT_QUALIFY_ACTIONS: pedido.acciones.join(','), MT_QUALIFY_ATTEMPTS: String(pedido.veces),
      MT_QUALIFY_GENERALS: String(pedido.generales), MT_QUALIFY_CAP_USD: String(pedido.tope), MT_QUALIFY_MODEL: pedido.modelo,
      MT_QUALIFY_REAL: pedido.real ? '1' : '' },
  })
  if (corrida.status !== 0 || !existsSync(pedido.salida)) {
    console.error(corrida.stdout?.split('\n').slice(-25).join('\n'))
    throw new Error('La corrida no terminó. No se guardó nada.')
  }
  const resultado = JSON.parse(readFileSync(pedido.salida, 'utf8'))
  for (const caso of resultado.cases.filter((fila) => fila.verdict !== 'Passed'))
    console.log(`  ${caso.verdict === 'Failed' ? 'FALLÓ' : 'INCONCLUSO'} ${caso.id} (vuelta ${caso.attempt}): ${caso.reason}`)
  console.log(`Gasto medido: ${pedido.real ? dolares(resultado.spentUsd) : 'ninguno'} · ${resultado.calls} llamadas${resultado.stoppedBy ? ` · cortó por ${resultado.stoppedBy}` : ''}`)
  console.log(`Lo más que se reservó para una llamada: ${dolares(resultado.largestReserveUsd)}. El tope tiene que dejar libre eso además de lo que se estima gastar.`)
  console.log(`Pasaron: ${resultado.qualified.map((fila) => `${fila.action}@${fila.version}`).join(', ') || 'ninguna'}`)
  console.log(`Detalle: ${pedido.salida}`)
  if (!pedido.guardar) return
  if (!resultado.real || resultado.stoppedBy) throw new Error('La corrida no está completa: la lista de calificadas queda como estaba.')
  writeFileSync(archivo, `${JSON.stringify(unir(JSON.parse(readFileSync(archivo, 'utf8')), resultado, pedido.acciones), null, 2)}\n`)
  console.log('Actualicé qualified-actions.json. Entra con su PR y se ofrece en el despliegue siguiente.')
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try { correr() } catch (error) { console.error(error.message); process.exitCode = 1 }
}
