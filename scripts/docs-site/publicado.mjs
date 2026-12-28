// Después de publicar solo se piden URLs generadas. Ni los fragmentos ni el diff salen de la máquina.
import { existsSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { setTimeout as esperar } from 'node:timers/promises';
import { fileURLToPath } from 'node:url';
import { git } from '../arneses/comun/git.mjs';

const normal = texto=>texto.replace(/<[^>]*>/g,' ').replace(/\[([^\]]+)\]\([^)]+\)/g,'$1')
  .replace(/[^\p{L}\p{N}]+/gu,' ').trim();

export function paginas(diff, leer) {
  const resultado=[];
  const retiradas=new Set();
  let pagina;
  for (const linea of diff.split(/\r?\n/)) {
    if (linea.startsWith('+++ ')) {
      pagina=undefined;
      retiradas.clear();
      const archivo=linea.match(/^\+\+\+ b\/docs\/([a-zA-Z0-9_/-]+\.mdx?)$/)?.[1]?.replace(/\/README\.md$/,'/index.md');
      if (!archivo) continue;
      const salida=leer(archivo);
      const titulo=salida?.match(/^title: *"?(.+?)"?\r?$/m)?.[1];
      if (!titulo) continue;
      pagina={ruta:archivo.replace(/\.mdx?$/,''),titulo,qa:/^## Para probar\r?$/m.test(salida),muestras:[]};
      resultado.push(pagina);
    } else if (pagina && linea.startsWith('-')) {
      retiradas.add(normal(linea.slice(1)));
    } else if (pagina && linea.startsWith('+') && !/^\+\s*(?:[<#|]|[\w-]+:)/.test(linea)) {
      const muestra=normal(linea.slice(1));
      // Un cambio de destino puede conservar todo el texto visible del enlace.
      if (muestra.length>=24 && !retiradas.has(muestra)) pagina.muestras.push(muestra);
    }
  }
  return resultado;
}

export function coincide({titulo,qa,muestras}, texto) {
  const encabezado=texto.match(/^# (.+)$/m)?.[1];
  if (!encabezado || normal(encabezado)!==normal(titulo) || (qa && !/^## Para probar\r?$/m.test(texto))) return false;
  const contenido=normal(texto);
  return muestras.every(m=>contenido.includes(m));
}

const esperaPeticion=8000;
const esperaRonda=30000;

async function comprobar(pagina,pedir,avisar) {
  const url='https://arquitectura-base-multitenant.mintlify.site/'+pagina.ruta+'.md';
  try {
    const respuesta=await pedir(url,{redirect:'error',signal:AbortSignal.timeout(esperaPeticion)});
    if (respuesta.ok && coincide(pagina,await respuesta.text())) {
      if (pagina.muestras.length) console.log('Texto contrastado '+url);
      else avisar('::warning::Verificación parcial. Solo se comprobó la estructura. Revisá el contenido de /'+pagina.ruta);
      return true;
    }
  } catch { /* Una demora o una web privada dejan la verificación pendiente. */ }
  return false;
}

async function verificar(sitio,base) {
  const inicio=Date.now();
  if (!/^[a-f0-9]{40}$/.test(base) || /^0+$/.test(base)) base='HEAD^';
  const diff=await git(process.cwd(),['diff','--no-renames','--unified=0',base,'HEAD','--','docs/**/*.md','docs/**/*.mdx']);
  await contrastar(paginas(diff,ruta=>{
    const archivo=join(sitio,ruta);
    return existsSync(archivo) ? readFileSync(archivo,'utf8') : null;
  }),{inicio});
}

export async function contrastar(lista,{ahora=Date.now,inicio=ahora(),pausa=esperar,pedir=fetch,avisar=console.warn}={}) {
  // El paso de CI dura cuatro minutos. Reservamos uno para Git y los avisos.
  const limite=inicio+180000;
  const pendientes=new Set(lista);
  if (!pendientes.size) console.log('Sin páginas directas para contrastar.');
  for (let intento=0; pendientes.size && intento<5; intento++) {
    if (intento) {
      if (ahora()+esperaRonda+esperaPeticion>limite) break;
      await pausa(esperaRonda);
    }
    const lote=[...pendientes];
    while (lote.length && ahora()+esperaPeticion<=limite) {
      await Promise.all(lote.splice(0,4).map(async p=>{ if(await comprobar(p,pedir,avisar)) pendientes.delete(p); }));
    }
  }
  for (const p of pendientes) avisar('::warning::Pendiente de verificar en Mintlify /'+p.ruta);
}

if (process.argv[1] && resolve(process.argv[1])===fileURLToPath(import.meta.url)) {
  await verificar(process.argv[2],process.argv[3]);
}
