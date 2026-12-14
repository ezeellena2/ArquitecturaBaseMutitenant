// Bandeja de WhatsApp: cada operador de la organización grande (unos 50) mira la lista, el contador de «Sin tomar» y abre
// una conversación, con una pausa de persona entre vueltas.
import { sleep } from 'k6';
import { elementos, grande, obtener, opcionesBase, resumen } from './comun.js';
import { elegir, metas, perfiles } from './logica.js';

const perfil = perfiles.bandeja;
const base = '/api/organization/whatsapp/customers/conversations';

export const options = {
  ...opcionesBase,
  scenarios: { bandeja: { executor: 'constant-vus', vus: grande.operators.length, duration: perfil.duracion } },
  thresholds: metas('bandeja'),
};

export default function () {
  const { accessToken } = grande.operators[(__VU - 1) % grande.operators.length];
  const etiquetas = (paso) => ({ paso, org: 'grande' });
  const lista = obtener(`${base}?state=All&page=1&pageSize=20`, accessToken, etiquetas('bandeja'));
  obtener('/api/organization/whatsapp/untaken', accessToken, etiquetas('sin-tomar'));
  const conversaciones = elementos(lista, 'conversations.items');
  if (conversaciones.length > 0) {
    const { id } = elegir(conversaciones, Math.random());
    obtener(`${base}/${id}?page=1&pageSize=30`, accessToken, etiquetas('conversacion'));
  }
  sleep(perfil.pensar[0] + Math.random() * (perfil.pensar[1] - perfil.pensar[0]));
}

export const handleSummary = resumen('bandeja');
