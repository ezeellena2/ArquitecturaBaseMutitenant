import { catalogo } from '../catalogo.mjs';
import { validar } from '../politica.mjs';

export const nombre = 'catalogo';

export async function detectar(ctx) {
  const errores = [];
  const informar = (clave, real) => errores.push(ctx.crear({
    archivo: ctx.repo === 'back' ? 'scripts/arneses/seguridad/catalogo.mjs' : 'AGENTS.md',
    linea: 1, tipo: 'seguridad-incompleta', clave, real, accion: 'humano',
  }));
  if (!ctx.hermano) informar('pareja', 'Falta el repositorio hermano. Inventario incompleto.');
  for (const error of validar(catalogo)) informar(error, error);
  if (errores.length) return errores;

  // Solo nombres en el índice del motor. No abrir una referencia ni seguir enlaces.
  const revisar = (id, ruta) => {
    const front = ruta.startsWith('front/');
    if (front !== (ctx.repo === 'front')) return;
    if (!ctx.archivos.esArchivo(front ? ruta.slice(6) : ruta)) informar(id + '-' + ruta, id + ' sin referencia ' + ruta);
  };
  for (const q of catalogo.preguntas) revisar(q.id, q.regla);
  for (const caso of catalogo.casos) for (const ruta of caso.antecedentes) revisar(caso.id, ruta);
  if (ctx.repo === 'back') {
    // Contar una vez por ID, incluso si hay varias referencias o intervienen ambos repos.
    const grupos = new Map();
    for (const caso of catalogo.casos) {
      const faltan = caso.antecedentes.some(r => r.startsWith('front/')
        ? !ctx.hermano.esArchivo(r.slice(6)) : !ctx.archivos.esArchivo(r));
      const grupo = faltan ? 'con referencias incompletas'
        : caso.antecedentes.some(r => /^(tests|front\/src)\//.test(r)) ? 'con prueba relacionada'
        : caso.antecedentes.some(r => r.includes('.github/workflows/')) ? 'con flujo de CI'
        : 'con guía operativa';
      grupos.set(grupo, (grupos.get(grupo) ?? 0) + 1);
    }
    ctx.avisar(['SEG v' + catalogo.version, catalogo.preguntas.length + ' preguntas', catalogo.casos.length + ' casos',
      ...Array.from(grupos, ([tipo, n]) => n + ' ' + tipo), '0 controles de producto acreditados'].join(' · '));
  }
  return errores;
}
