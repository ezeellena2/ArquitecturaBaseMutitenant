import assert from 'node:assert/strict'
import test from 'node:test'
import { leerPedido, tandas, unir } from './calificar-acciones.mjs'

const publicadas = ['users.invite@1', 'users.edit@1', 'users.remove@1', 'helpdesk.create@2', 'users.invitation.resend@1', 'users.status.edit@1']
const leer = (...args) => leerPedido(args, publicadas)

test('sin tope, con uno inválido o arriba del máximo no corre', () => {
  for (const args of [['--tanda', 'primera'], ['--tanda', 'primera', '--tope', '0'], ['--tanda', 'primera', '--tope', 'mucho'], ['--tanda', 'primera', '--tope', '61']])
    assert.throws(() => leer(...args), /--tope/)
})

test('simulada por defecto: el modelo real se pide y nunca guarda sin él', () => {
  const pedido = leer('--tanda', 'primera', '--tope', '5')
  assert.equal(pedido.real, false)
  assert.equal(pedido.casos, 25)
  assert.throws(() => leer('--tanda', 'primera', '--tope', '5', '--guardar'), /--real/)
  assert.throws(() => leer('--tanda', 'primera', '--tope', '5', '--real', '--guardar', '--veces', '1'), /3 vueltas/)
  assert.throws(() => leer('--tanda', 'primera', '--tope', '5', '--real', '--guardar', '--generales', '0'), /generales/)
})

test('la primera tanda real estima su costo con tres vueltas', () => {
  const pedido = leer('--tanda', 'primera', '--tope', '5', '--real')
  assert.deepEqual(pedido.acciones, tandas.primera.acciones)
  assert.equal(pedido.casos, 75)
  assert.equal(pedido.estimado.toFixed(2), '5.47')
})

test('rechaza una acción que no está publicada y un argumento que no conoce', () => {
  assert.throws(() => leer('--acciones', 'users.borrar@1', '--tope', '1'), /contrato/)
  assert.throws(() => leer('--tanda', 'primera', '--tope', '1', '--gratis'), /gratis/)
  assert.throws(() => leer('--tope', '1'), /--tanda o --acciones/)
})

test('al guardar, reemplaza lo que volvió a correr y conserva lo demás', () => {
  const fila = (action, providerModelId, qualifiedOn = '2027-01-01') => ({ action, version: 1, providerModelId, qualifiedOn })
  const actuales = [fila('users.invite', 'a'), fila('users.edit', 'a'), fila('users.edit', 'b'), fila('roles.edit', 'a')]
  const resultado = { model: 'a', qualified: [fila('users.invite', 'a', '2027-02-01')] }
  assert.deepEqual(unir(actuales, resultado, ['users.invite@1', 'users.edit@1']),
    [fila('roles.edit', 'a'), fila('users.edit', 'b'), fila('users.invite', 'a', '2027-02-01')])
})
