import { posix } from 'node:path';

// El nombre de la carpeta conserva la clave de Tarea. El cero de N00–N09 es solo de orden.
export const RAIZ = 'docs/plans/';
export const esPlan = ruta => /^docs\/plans\/.+\/plan\.md$/.test(ruta);
export const esSpec = ruta => /^docs\/plans\/.+\/spec(?:-parte-[\w-]+)?\.md$/.test(ruta);
export const enRepo = ruta => ruta.replaceAll('\\', '/').replace(/^.*\/docs\/plans\//, RAIZ);

export const propuestaIA = /^docs\/plans\/inteligencia-artificial\/etapas\/(ia-p([0-7])-[\w-]+)\/plan\.md$/;

export function carpeta(clave) {
  if (/^n\d+-/.test(clave)) return RAIZ+'notificaciones/etapas/'+clave.replace(/^n(\d)-/, 'n0$1-');
  if (/^ia-p\d+-/.test(clave)) return RAIZ+'inteligencia-artificial/etapas/'+clave;
  if (/^v\d+[a-z]?-/.test(clave)) return RAIZ+'modernizacion-visual/etapas/'+clave;
  if (/^10-/.test(clave)) {
    const area = ['10-mensajeria','10-tareas-de-plataforma'].includes(clave) ? 'trabajos-de-fondo'
      : ['10-almacenamiento-hibrido','10-historicos'].includes(clave) ? 'almacenamiento' : 'despliegue';
    return RAIZ+area+'/'+clave;
  }
  const especiales = {
    '2026-12-07-bases-externas-por-tunel':'integraciones/bases-externas-por-tunel',
    'auditoria-tecnica':'auditoria',
    'seguridad':'auditoria/seguridad',
    'ampliaciones-traspaso-22':'traspasos/22',
    'ms-modulos-y-suscripciones':'modulos-y-suscripciones',
    'modulos-y-suscripciones':'modulos-y-suscripciones',
    'soporte':'soporte',
    'marca':'marca',
    'ia-base-comun':'inteligencia-artificial/etapas/ia-base-comun',
    'ia-pantallas-mcp':'inteligencia-artificial/etapas/ia-pantallas-mcp',
  };
  if (Object.hasOwn(especiales, clave)) return RAIZ+especiales[clave];
}

export function claveDeRuta(ruta) {
  const archivo = enRepo(ruta);
  if (esPlan(archivo)) {
    const tema = posix.basename(posix.dirname(archivo));
    if (tema==='modulos-y-suscripciones') return 'ms-'+tema;
    if (tema==='bases-externas-por-tunel') return '2026-12-07-'+tema;
    return tema.replace(/^n0(\d)-/, 'n$1-');
  }
  return posix.basename(archivo, '.md').replace(/^\d{4}-\d\d-\d\d-etapa-/, '');
}

export function referencias(texto, plan) {
  const linea = texto.split(/\r?\n/).find(l=>/\bSpec:/.test(l)) ?? '';
  return [...linea.matchAll(/\]\(([^)#]+\.md)(?:#[^)]*)?\)/g)]
    .map(m=>posix.join(posix.dirname(enRepo(plan)), m[1]));
}
