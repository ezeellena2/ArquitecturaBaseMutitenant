import { execFile } from 'node:child_process';
import { promisify } from 'node:util';
import { createHash } from 'node:crypto';
import { existsSync, readFileSync, writeFileSync, renameSync } from 'node:fs';
import { join } from 'node:path';
import { cobertura, controlesCI, extraer, integracion, leerPruebas } from './fuentes.mjs';

const ejecutar = promisify(execFile);
const base = 'ezeellena2/ArquitecturaBaseMutitenant';

async function obtener(repo, ruta, binario = false) {
  // Los bytes quedan en memoria. Nunca se imprime un log ni se vuelca a la terminal.
  const {stdout} = await ejecutar('gh',['api',...(binario?['--allow-escape-sequences']:[]),'repos/'+repo+'/actions/'+ruta],
    {timeout:120000,maxBuffer:40_000_000,encoding:'buffer',windowsHide:true,env:{...process.env,GH_PROMPT_DISABLED:'1'}});
  return binario ? stdout : JSON.parse(stdout.toString());
}

// La pasada completa (de noche o a mano) trae toda la suite y la cobertura. Una noche sin cambios termina en verde sin
// probar nada, y siempre después de una completa: por eso vale la más vieja en verde. Sin ninguna, queda la de la subida.
export function corridaDelCI(corridas, sha) {
  const deMain = corridas.filter(r=>r.head_sha===sha && r.head_branch==='main' && r.path==='.github/workflows/ci.yml')
    .sort((a,b)=>a.created_at<b.created_at?-1:1);
  const completas = deMain.filter(r=>['schedule','workflow_dispatch'].includes(r.event));
  return completas.find(r=>r.conclusion==='success') ?? completas.at(-1) ?? deMain.findLast(r=>r.event==='push');
}

async function leerRepo(sha, front, carpeta) {
  const repo = base+(front?'Front':'');
  const {workflow_runs} = await obtener(repo,'runs?head_sha='+sha+'&per_page=100');
  const buscar = nombre => workflow_runs.find(r=>r.head_sha===sha && r.head_branch==='main'
    && r.event==='push' && r.path==='.github/workflows/'+nombre+'.yml');
  const ci = corridaDelCI(workflow_runs,sha);
  const secretos = buscar('secretos');
  const tamano = buscar('tamano');
  const origen = { repo, sha, pasos:{}, fuente:ci?.html_url ?? '', conclusion:ci?.conclusion,
    estado:ci?.conclusion ?? ci?.status ?? 'sin corrida', avisos:[], xml:[], partesTotal:0, cobertura:[],
    secretos:secretos?.conclusion==='success' ? secretos.html_url : null, tamano:tamano?.conclusion };
  if (front && tamano?.conclusion==='success') {
    try {
      const {jobs} = await obtener(repo,'runs/'+tamano.id+'/jobs');
      const job = jobs.find(j=>j.name==='Paquetes de entrada' && j.head_sha===sha && j.conclusion==='success');
      const log = (await obtener(repo,'jobs/'+job.id+'/logs',true)).toString();
      origen.fuenteTamano = tamano.html_url;
      origen.entradas = [...log.matchAll(/^\S+Z bien\s+(Portada pública|Ingreso|App de la organización): ([\d.]+) kB de (\d+) kB\s*$/gm)]
        .map(([,nombre,kb,tope])=>({nombre,kb:Number(kb),tope:Number(tope)}));
      if (origen.entradas.length!==3) origen.avisos.push('Faltan entradas del informe de tamaño.');
    } catch { origen.avisos.push('Sin detalle del tamaño de las entradas.'); }
  }
  if (!ci) return origen;
  const [{jobs},{artifacts}] = await Promise.all(['jobs','artifacts'].map(tipo=>obtener(repo,'runs/'+ci.id+'/'+tipo)));
  const principal = jobs.find(j=>j.name===(front?'build-and-test':'Compilar y tests rápidos') && j.head_sha===sha);
  if (principal) {
    origen.pasos = Object.fromEntries(principal.steps.map(p=>[p.name,p.conclusion ?? p.status]));
    if (principal.status==='completed') {
      try {
        const log = (await obtener(repo,'jobs/'+principal.id+'/logs',true)).toString();
        if (front) {
          origen.back = [...log.matchAll(/^\S+Z ([0-9a-f]{40})\s*$/gm)].map(m=>m[1]).find(x=>x!==sha);
          origen.obsoleto = log.match(/Generated (validation\.ts|schema\.d\.ts) is stale/)?.[1] || null;
          const texto = log.replace(/\x1B\[[0-9;]*m/g,'');
          origen.limites = origen.pasos.Probar==='success' && /Test Files\s+\d+ passed/.test(texto);
          const resumen = texto.match(/\bTests\s+(?:(\d+) failed \| )?(\d+) passed[^\r\n]*?\((\d+)\)/);
          if (resumen) origen.vitest = { fallos:Number(resumen[1]??0), aprobados:Number(resumen[2]), total:Number(resumen[3]) };
        } else {
          origen.sinAdvertencias = /\b0 Warning\(s\)/.test(log) && !/\b[1-9]\d* Warning\(s\)/.test(log);
          origen.arquitectura = /ArchitectureTests/.test(log) && !/skipped:\s*[1-9]/i.test(log);
        }
      } catch { origen.avisos.push('El log del trabajo principal no está disponible.'); }
    }
  }
  const seleccion = artifacts.filter(a => front ? a.name==='cobertura-front' :
    a.name==='cobertura-back'||/^informes-integracion-\d+$/.test(a.name));
  for (const a of seleccion) {
    const tipo = a.name.startsWith('informes-')?'integracion':a.name;
    if (ci.run_attempt!==1 || a.expired || a.workflow_run?.head_sha!==sha || a.size_in_bytes>40_000_000) {
      origen.avisos.push('Revisar vigencia, tamaño o intento de '+a.name);
      continue;
    }
    try {
      if (!/^sha256:[a-f0-9]{64}$/.test(a.digest)) throw new Error('digest');
      const cache = join(carpeta, a.digest.slice(7)+'.json');
      const destino = tipo==='integracion'?origen.xml:origen.cobertura;
      if (existsSync(cache)) {
        destino.push(JSON.parse(readFileSync(cache,'utf8')));
        continue;
      }
      const zip = await obtener(repo,'artifacts/'+a.id+'/zip',true);
      if ('sha256:'+createHash('sha256').update(zip).digest('hex')!==a.digest) throw new Error('digest');
      const archivos = extraer(zip,tipo);
      if (!archivos.length) throw new Error('formato');
      const resumen = tipo==='integracion' ? [...leerPruebas(archivos)] :
        front ? cobertura([],archivos) : cobertura(archivos,[]);
      if (!resumen.length) throw new Error('sin datos');
      writeFileSync(cache+'.tmp',JSON.stringify(resumen),{flag:'wx'});
      renameSync(cache+'.tmp',cache);
      destino.push(resumen);
    } catch (e) {
      origen.avisos.push('No se pudo verificar o leer '+a.name+' ('+(e.killed?'tiempo agotado':e.code??'formato o integridad')+')');
    }
  }
  // Al subir a main solo se prueba lo que cambió. Sin una pasada completa no hay suite entera ni cobertura.
  const parcial = ci.event==='push' && jobs.some(j=>j.name==='Elegir qué se prueba');
  if (parcial) origen.avisos.push('Este commit no tiene una pasada completa. Corré gh workflow run ci.yml --ref main o usá el corte de la última noche.');
  // El total sale del nombre de los trabajos: cambiar el reparto del CI no toca la auditoría.
  const partes = jobs.map(j=>/^Integración (\d+) de (\d+)$/.exec(j.name)).filter(Boolean);
  origen.partesTotal = Math.max(0,...partes.map(([,,total])=>Number(total)));
  origen.integracionCompleta = !parcial && origen.partesTotal>0 && origen.xml.length===origen.partesTotal &&
    Array.from({length:origen.partesTotal},(_,i)=>i+1).every(i=>jobs.some(j=>
      j.name==='Integración '+i+' de '+origen.partesTotal && j.conclusion==='success'));
  return origen;
}

export async function medir(corte, carpeta) {
  const [b,f] = await Promise.all([leerRepo(corte.back,false,carpeta),leerRepo(corte.front,true,carpeta)]);
  f.pareja = f.back===corte.back;
  if (!f.pareja) f.avisos.push('Falta acreditar que el front usó exactamente este back.');
  const pruebas = new Map();
  for (const [k,v] of b.xml.flat()) {
    if (!pruebas.has(k) || (pruebas.get(k)!=='Fail' && v!=='Pass')) pruebas.set(k,v);
  }
  const casos = controlesCI(b,f);
  if (b.xml.length) casos.push(...integracion(pruebas,b.fuente));
  const indicadores = [];
  for (const origen of [b,f]) {
    try {
      const filas = origen.cobertura.flat();
      indicadores.push(...filas);
      if (!filas.length) origen.avisos.push('Sin informe de cobertura utilizable.');
    } catch { origen.avisos.push('Cobertura con formato inválido.'); }
  }
  const fuentes = [b,f].map(({repo,sha,fuente,estado,pasos,avisos,secretos,tamano}) =>
    ({repo,sha,fuente,estado,pasos,avisos,secretos,tamano}));
  return { ...corte, casos, fuentes, indicadores, entradas:f.entradas, partes:b.xml.length, partesTotal:b.partesTotal,
    vitest:f.vitest,
    pruebas:{ metodos:pruebas.size, aprobados:[...pruebas.values()].filter(v=>v==='Pass').length },
    fecha:new Date().toISOString() };
}
