// Lógica pura del runner de carga (E18, KAN-728): argumentos, la orden «load» del preparador y la validación de su respuesta.
import path from 'node:path';

// El ingreso va último: pide códigos de los mismos operadores y, si fuera antes, el preparador podría leer uno de esos
// correos al renovar los tokens.
export const escenarios = ['bandeja', 'webhook', 'listado', 'vecino-ruidoso', 'ingreso'];

// Valores por defecto moderados: una corrida local siembra en segundos y cada escenario dura alrededor de un minuto.
export const volumenPorDefecto = Object.freeze({
  bigOperators: 50,
  smallOrganizations: 4,
  smallOperators: 2,
  big: Object.freeze({ contacts: 2_000, messages: 40_000, auditEntries: 20_000 }),
  small: Object.freeze({ contacts: 100, messages: 1_000, auditEntries: 500 }),
});

// Los mismos topes que LoadCommand y LoadVolume del preparador.
const topes = {
  bigOperators: [1, 200], smallOrganizations: [0, 20], smallOperators: [1, 10],
  contacts: [0, 200_000], messages: [0, 5_000_000], auditEntries: [0, 2_000_000],
};

const opciones = {
  '--operadores': ['bigOperators'], '--organizaciones': ['smallOrganizations'], '--operadores-chicas': ['smallOperators'],
  '--contactos': ['big', 'contacts'], '--mensajes': ['big', 'messages'], '--auditoria': ['big', 'auditEntries'],
  '--contactos-chicas': ['small', 'contacts'], '--mensajes-chicas': ['small', 'messages'], '--auditoria-chicas': ['small', 'auditEntries'],
};

function entero(nombre, texto, [min, max]) {
  if (!/^\d+$/.test(texto)) throw new Error(`${nombre} espera un número entero.`);
  const valor = Number(texto);
  if (valor < min || valor > max) throw new Error(`${nombre} va de ${min} a ${max}.`);
  return valor;
}

/** Lee la línea de comandos: escenarios, volumen, build y el ejecutable de k6. */
export function leerArgumentos(argv) {
  const volumen = { ...volumenPorDefecto, big: { ...volumenPorDefecto.big }, small: { ...volumenPorDefecto.small } };
  const resultado = { escenarios: [...escenarios], volumen, build: true, k6: 'k6' };
  for (const argumento of argv) {
    const [nombre, ...resto] = argumento.split('=');
    const valor = resto.join('=');
    if (nombre === '--sin-build' && resto.length === 0) resultado.build = false;
    else if (nombre === '--k6' && valor) resultado.k6 = valor;
    else if (nombre === '--escenarios' && resto.length > 0) {
      const pedidos = valor.split(',').map((item) => item.trim()).filter(Boolean);
      if (pedidos.length === 0) throw new Error(`--escenarios necesita al menos uno. Hay: ${escenarios.join(', ')}.`);
      const desconocido = pedidos.find((item) => !escenarios.includes(item));
      if (desconocido) throw new Error(`Escenario desconocido: ${desconocido}. Hay: ${escenarios.join(', ')}.`);
      resultado.escenarios = escenarios.filter((item) => pedidos.includes(item));
    } else if (opciones[nombre] && valor) {
      const [grupo, campo] = opciones[nombre];
      if (campo) volumen[grupo][campo] = entero(nombre, valor, topes[campo]);
      else volumen[grupo] = entero(nombre, valor, topes[grupo]);
    } else throw new Error(`Argumento desconocido: ${nombre}.`);
  }
  for (const grupo of ['big', 'small'])
    if (volumen[grupo].messages > 0 && volumen[grupo].contacts === 0) throw new Error('Los mensajes necesitan al menos un contacto.');
  if (resultado.escenarios.includes('vecino-ruidoso') && volumen.smallOrganizations === 0)
    throw new Error('El vecino ruidoso necesita organizaciones chicas (--organizaciones mayor que 0).');
  return resultado;
}

/** La orden «load» de siembra; el preparador rechaza una orden de más de 2048 bytes. */
export function ordenDeSiembra(volumen) {
  const orden = { kind: 'seed', ...volumen };
  if (Buffer.byteLength(JSON.stringify(orden), 'utf8') > 2048) throw new Error('La orden de siembra supera 2048 bytes.');
  return orden;
}

const uuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const texto = (valor) => typeof valor === 'string' && valor.length > 0;

/**
 * Comprueba la forma de la respuesta del preparador antes de dársela a k6. Los mensajes nunca llevan un token, una cookie ni
 * un correo: dicen solo qué campo falta.
 */
export function validarRespuesta(respuesta, volumen) {
  const falla = (campo) => { throw new Error(`La respuesta de la siembra no trae ${campo} válido.`); };
  if (respuesta === null || typeof respuesta !== 'object') falla('un objeto');
  for (const campo of ['webhookSecret', 'clientId', 'redirectUri', 'verifier', 'challenge', 'issuedAtUtc'])
    if (!texto(respuesta[campo])) falla(campo);
  if (Number.isNaN(Date.parse(respuesta.issuedAtUtc))) falla('issuedAtUtc');
  if (!Array.isArray(respuesta.organizations)) falla('organizations');
  const grandes = respuesta.organizations.filter((organizacion) => organizacion?.big === true);
  if (grandes.length !== 1) falla('una sola organización grande');
  if (respuesta.organizations.length !== volumen.smallOrganizations + 1) falla('la cantidad de organizaciones');
  for (const organizacion of respuesta.organizations) {
    if (!uuid.test(organizacion.tenantId ?? '')) falla('tenantId');
    if (!texto(organizacion.phoneNumberId) || !texto(organizacion.wabaId)) falla('el número de WhatsApp');
    for (const campo of ['contacts', 'chats', 'messages', 'auditEntries'])
      if (!Number.isInteger(organizacion[campo]) || organizacion[campo] < 0) falla(campo);
    const esperados = organizacion.big ? volumen.bigOperators : volumen.smallOperators;
    if (!Array.isArray(organizacion.operators) || organizacion.operators.length !== esperados) falla('la cantidad de operadores');
    for (const operador of organizacion.operators)
      if (!texto(operador?.email) || !operador.email.endsWith('@example.test') || !texto(operador.accessToken) || !texto(operador.cookie))
        falla('un operador');
  }
  return respuesta;
}

/** Si los tokens ya no alcanzan para otro escenario: vencen a los 15 minutos y se renuevan con 10 de margen. */
export function tokensPorVencer(emitidosUtc, ahoraMs, minutos = 10) {
  return ahoraMs - Date.parse(emitidosUtc) >= minutos * 60_000;
}

/** Los argumentos de `k6 run` de un escenario. Los datos viajan por archivo; en la línea de comandos solo van rutas. */
export function argumentosK6({ escenario, carpetaEscenarios, api, datos, resumen }) {
  if (!escenarios.includes(escenario)) throw new Error(`Escenario desconocido: ${escenario}.`);
  return ['run', '--quiet', '-e', `CARGA_API=${api}`, '-e', `CARGA_DATOS=${datos}`, '-e', `CARGA_RESUMEN=${resumen}`,
    path.join(carpetaEscenarios, `${escenario}.js`)];
}
