// Un listado grande: contactos de la organización grande por página y con búsqueda, y la auditoría siguiendo el cursor
// tres páginas, como quien revisa el historial.
import { sleep } from 'k6';
import { elementos, grande, obtener, opcionesBase, resumen } from './comun.js';
import { elegir, metas, perfiles } from './logica.js';

const perfil = perfiles.listado;
const paginas = Math.max(1, Math.min(20, Math.ceil(grande.contacts / 50)));

export const options = {
  ...opcionesBase,
  scenarios: { listado: { executor: 'constant-vus', vus: perfil.vus, duration: perfil.duracion } },
  thresholds: metas('listado'),
};

export default function () {
  const { accessToken } = elegir(grande.operators, Math.random());
  const etiquetas = (paso) => ({ paso, org: 'grande' });
  const pagina = 1 + Math.floor(Math.random() * paginas);
  obtener(`/api/organization/whatsapp/contacts?page=${pagina}&pageSize=50`, accessToken, etiquetas('contactos'));
  const buscado = encodeURIComponent(`Contacto de carga ${1 + Math.floor(Math.random() * Math.max(1, grande.contacts))}`);
  obtener(`/api/organization/whatsapp/contacts?page=1&pageSize=50&search=${buscado}`, accessToken, etiquetas('busqueda'));
  let despues = null;
  for (let vuelta = 0; vuelta < 3; vuelta++) {
    const cursor = despues ? `&after=${encodeURIComponent(despues)}` : '';
    const respuesta = obtener(`/api/organization/audit?limit=50${cursor}`, accessToken, etiquetas('auditoria'));
    if (elementos(respuesta).length === 0) break;
    try { despues = respuesta.json('nextCursor'); } catch { despues = null; }
    if (!despues) break;
  }
  sleep(perfil.pensar[0] + Math.random() * (perfil.pensar[1] - perfil.pensar[0]));
}

export const handleSummary = resumen('listado');
