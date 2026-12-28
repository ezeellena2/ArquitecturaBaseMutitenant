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
  let pagina;
  for (const linea of diff.split(/\r?\n/)) {
    if (linea.startsWith('+++ ')) {
      pagina=undefined;
      const archivo=linea.match(/^\+\+\+ b\/docs\/([a-zA-Z0-9_/-]+\.mdx?)$/)?.[1]?.replace(/\/README\.md$/,'/index.md');
      if (!archivo) continue;
      const salida=leer(archivo);
      const titulo=salida?.match(/^title: *"?(.+?)"?\r?$/m)?.[1];
      if (!titulo) continue;
      pagina={ruta:archivo.replace(/\.mdx?$/,''),titulo,qa:/^## Para probar\r?$/m.test(salida),muestras:[]};
      resultado.push(pagina);
    } else if (pagina && linea.startsWith('+') && !/^\+\s*(?:[<#|]|[\w-]+:)/.test(linea)) {
      const muestra=normal(linea.slice(1));
      if (muestra.length>=24) pagina.muestras.push(muestra);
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

async function comprobar(pagina) {
  const url='https://arquitectura-base-multitenant.mintlify.site/'+pagina.ruta+'.md';
  try {
    const respuesta=await fetch(url,{redirect:'error',signal:AbortSignal.timeout(8000)});
    if (respuesta.ok && coincide(pagina,await respuesta.text())) {
      console.log((pagina.muestras.length ? 'Texto contrastado ' : 'Solo título y estructura ')+url);
      return true;
    }
  } catch { /* Una demora o una web privada dejan la verificación pendiente. */ }
  return false;
}

async function verificar(sitio,base) {
  if (!/^[a-f0-9]{40}$/.test(base) || /^0+$/.test(base)) base='HEAD^';
  const diff=await git(process.cwd(),['diff','--no-renames','--unified=0',base,'HEAD','--','docs/**/*.md','docs/**/*.mdx']);
  const pendientes=new Set(paginas(diff,ruta=>{
    const archivo=join(sitio,ruta);
    return existsSync(archivo) ? readFileSync(archivo,'utf8') : null;
  }));
  if (!pendientes.size) console.log('Sin páginas directas para contrastar.');
  for (let intento=0; pendientes.size && intento<5; intento++) {
    if (intento) await esperar(30000);
    const lote=[...pendientes];
    while (lote.length) {
      await Promise.all(lote.splice(0,4).map(async p=>{ if(await comprobar(p)) pendientes.delete(p); }));
    }
  }
  for (const p of pendientes) console.warn('::warning::Pendiente de verificar en Mintlify /'+p.ruta);
}

if (process.argv[1] && resolve(process.argv[1])===fileURLToPath(import.meta.url)) {
  await verificar(process.argv[2],process.argv[3]);
}
