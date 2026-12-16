// Vecino ruidoso: la organización grande sube hasta 40 vueltas por segundo de bandeja y contactos, mientras las chicas
// siguen con su ritmo normal. La meta mira a las chicas: la grande no debe frenarlas.
import { elementos, chicas, grande, obtener, opcionesBase, resumen } from './comun.js';
import { elegir, escenarioDeTasa, metas, perfiles } from './logica.js';

const perfil = perfiles['vecino-ruidoso'];
const bandeja = '/api/organization/whatsapp/customers/conversations?state=All&page=1&pageSize=20';
if (chicas.length === 0) throw new Error('El vecino ruidoso necesita organizaciones chicas (--organizaciones mayor que 0).');

export const options = {
  ...opcionesBase,
  scenarios: {
    grande: escenarioDeTasa(perfil, 'ruidosa'),
    chicas: {
      executor: 'constant-arrival-rate', rate: perfil.chicas, timeUnit: '1s', duration: perfil.duracionChicas,
      preAllocatedVUs: 10, maxVUs: 50, exec: 'tranquila',
    },
  },
  thresholds: metas('vecino-ruidoso'),
};

export function ruidosa() {
  const { accessToken } = elegir(grande.operators, Math.random());
  obtener(bandeja, accessToken, { paso: 'bandeja', org: 'grande' });
  obtener('/api/organization/whatsapp/contacts?page=1&pageSize=50', accessToken, { paso: 'contactos', org: 'grande' });
}

export function tranquila() {
  const organizacion = elegir(chicas, Math.random());
  const { accessToken } = elegir(organizacion.operators, Math.random());
  const lista = obtener(bandeja, accessToken, { paso: 'bandeja', org: 'chica' });
  const conversaciones = elementos(lista, 'conversations.items');
  if (conversaciones.length > 0) {
    const { id } = elegir(conversaciones, Math.random());
    obtener(`/api/organization/whatsapp/customers/conversations/${id}?page=1&pageSize=20`, accessToken,
      { paso: 'conversacion', org: 'chica' });
  }
}

export const handleSummary = resumen('vecino-ruidoso');
