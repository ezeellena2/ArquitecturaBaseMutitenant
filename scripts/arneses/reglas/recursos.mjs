import { git } from '../comun/git.mjs';

const tipo = 'textos-y-traducciones';
export const esRecurso = ruta => /^src\/[^/]+\.(?:Application|Api)\/.+\.resx$/.test(ruta);

// Formato de los recursos de texto del repo. Conservá los saltos de línea al
// quitar comentarios. La validez del XML completo la controla el compilador.
function entradas(xml) {
  const mapa = new Map();
  const texto = xml.replace(/<!--[\s\S]*?-->/g, s => s.replace(/[^\n]/g,' '));
  let linea = 1, desde = 0;
  for (const m of texto.matchAll(/<data\b([^>]*)>([\s\S]*?)<\/data\s*>/g)) {
    const clave = /\bname\s*=\s*["']([^"']+)["']/.exec(m[1])?.[1];
    const valor = /<value\s*>([\s\S]*?)<\/value\s*>|<value\s*\/>/.exec(m[2]);
    if (!clave || !valor) continue;
    for (; desde < m.index; desde++) if (texto[desde] === '\n') linea++;
    mapa.set(clave,{linea,valor:valor[1] ?? ''});
  }
  return mapa;
}

// Igual que ResourceParityTests. Permite reordenar, repetir o dar formato
// distinto a un argumento. Las llaves dobles representan texto literal.
function argumentos(valor) {
  const patron = /(?<!\{)\{(\d+|[A-Za-z_]\w*)(?:,[^}]*)?(?::[^}]*)?\}(?!\})/g;
  return [...new Set([...valor.matchAll(patron)].map(m=>m[1]))].sort().join(',');
}

export async function leerRecurso(raiz,revision,archivo) {
  try {
    return await git(raiz,['show',revision+':'+archivo]);
  } catch (e) {
    if (e.code === 128 && /does not exist|exists on disk|not in the index/.test(e.stderr)) return '';
    throw e;
  }
}

// El hook compara con el índice, CI con el commit y el ticket con su reserva.
// Si solo cambió un idioma, se consulta únicamente la pareja en esa misma versión.
export async function revisarRecursos(raiz,cambios,revision = 'HEAD') {
  const pares = new Map(), salida = [];
  for (const {archivo,antes,despues} of cambios) {
    const es = archivo.replace(/\.en\.resx$/,'.resx');
    if (!pares.has(es)) pares.set(es,{idiomas:new Map(),tocadas:new Map()});
    const {idiomas,tocadas} = pares.get(es);
    const previo = entradas(antes ?? await leerRecurso(raiz,'HEAD',archivo));
    const actual = entradas(despues);
    idiomas.set(archivo,actual);
    for (const clave of new Set([...previo.keys(),...actual.keys()])) {
      const entrada = actual.get(clave);
      if (previo.get(clave)?.valor === entrada?.valor) continue;
      const ubicacion = {archivo,linea:(entrada ?? previo.get(clave)).linea,tipo,aviso:false};
      tocadas.set(clave,ubicacion);
      if (entrada && /tenant/i.test(entrada.valor.replace(/\{[^{}]*\}/g,'')))
        salida.push({...ubicacion,real:'Usá Organización u Organization en el texto visible. Conservá los argumentos.'});
    }
  }
  for (const [es,{idiomas,tocadas}] of pares) {
    if (!tocadas.size) continue;
    const en = es.replace(/\.resx$/,'.en.resx');
    for (const ruta of [es,en]) {
      if (!idiomas.has(ruta)) idiomas.set(ruta,entradas(await leerRecurso(raiz,revision,ruta)));
    }
    for (const [clave,ubicacion] of tocadas) {
      const a = idiomas.get(es).get(clave), b = idiomas.get(en).get(clave);
      if (!a && !b) continue;
      if (!a || !b)
        salida.push({...ubicacion,real:'La clave falta en '+(a ? en : es)+'. Agregala o retirala en ambos idiomas.'});
      else if (argumentos(a.valor) !== argumentos(b.valor))
        salida.push({...ubicacion,real:'Revisá los argumentos de la misma clave en español e inglés. Deben coincidir aunque cambie el orden.'});
    }
  }
  return salida;
}
