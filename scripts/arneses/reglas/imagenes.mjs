import { pathToFileURL } from 'node:url';
import { execFileSync } from 'node:child_process';
import { readFileSync } from 'node:fs';

// Versiones de seguridad revisadas. La consulta remota queda fuera del hook.
export const postgres = '18.7';

const host = 'src/ArquitecturaBaseMultitenant.AppHost/';

// Solo se puede acreditar una etiqueta literal única en la cadena de alta.
function etiquetaHost(texto,motor,variable) {
  const altas = [...texto.matchAll(new RegExp('\\.Add'+motor+'\\s*\\([^;]*','g'))];
  if (altas.length!==1 || new RegExp('\\b'+variable+'\\s*(?=\\.)[^;]*\\.WithImageTag\\s*\\(').test(texto)) return;
  const alta = altas[0];
  if (alta[0].match(/\.WithImageTag\s*\(/g)?.length!==1) return;
  const tag = alta[0].match(/\.WithImageTag\s*\(\s*"([\w.-]+)"\s*\)/);
  if (tag) return {valor:tag[1],inicio:alta.index+tag.index};
}

// Solo se consulta el contenido del archivo preparado. No se descargan imágenes.
export function revisarImagen(archivo,texto) {
  const problema = linea => ({archivo,linea,tipo:'multitenancy',
    real:'Usá postgres:'+postgres+' en el alta común, las pruebas y la guía. Revisá el aviso de seguridad de la serie 18.'});
  if (archivo===host+'AppHost.cs') {
    const tag = etiquetaHost(texto,'Postgres','postgres');
    return tag?.valor===postgres && tag.inicio < texto.indexOf('.WithDataVolume(') ? [] : [problema(1)];
  }
  if (archivo==='docs/despliegue/base-de-datos.md' && !texto.includes('postgres:'+postgres)) return [problema(1)];
  if (!archivo.endsWith('.cs') && archivo!=='docs/despliegue/base-de-datos.md') return [];
  const errores = [];
  for (const m of texto.matchAll(/["\x60]postgres:([\w.-]+)|\bpostgres\.WithImageTag\(/g))
    if (m[1]!==postgres) errores.push(problema(texto.slice(0,m.index).split('\n').length));
  return errores;
}

// Solo en la corrida programada. Una etiqueta móvil no acredita el parche instalado.
const fuentes = [
  ['postgres','18','https://www.postgresql.org/support/security/18/',
    texto=>[...texto.matchAll(/<td>\s*(18\.\d+)\b/g)].map(m=>m[1])],
  ['redis','8.6','https://raw.githubusercontent.com/redis/redis/8.6/00-RELEASENOTES',
    texto=>texto.split(/^Redis /m).filter(b=>/^8\.6\.\d+\s+Released/.test(b) && /^Update urgency:\s*\x60?SECURITY/m.test(b))
      .map(b=>b.split(/\s/)[0])],
  ['rabbitmq','4.4','https://api.github.com/repos/rabbitmq/rabbitmq-server/security-advisories?per_page=100',
    texto=>JSON.parse(texto).filter(a=>!a.withdrawn_at).flatMap(a=>a.vulnerabilities.map(v=>v.patched_versions))
      .filter(v=>/^4\.4\.\d+$/.test(v))],
];
const comparar = (a,b)=>a.localeCompare(b,'en',{numeric:true});

export function referencias(
  codigo = execFileSync('git',['grep','-hE','(redis:|rabbitmq:|AddRabbitMQ\\()','--','src/*.cs','tests/*.cs'],{encoding:'utf8'}),
  app = readFileSync(host+'AppHost.cs','utf8')) {
  const tags = servicio=>[...new Set([...codigo.matchAll(new RegExp('"'+servicio+':([a-zA-Z0-9_.-]+)"','g'))].map(m=>m[1]))];
  const redisHost = etiquetaHost(app,'Redis','cache')?.valor;
  return {postgres:[postgres],redisHost,redis:tags('redis'),rabbitmq:[...new Set([...tags('rabbitmq'),
    codigo.match(/\.AddRabbitMQ\([^;]+\.WithImageTag\("([a-zA-Z0-9_.-]+)"/)?.[1]])]};
}

function resolverTag(tag,serie,tags) {
  const base = tag.replace(/-management$/,'');
  if (base!==serie) return base;
  const digest = tags.find(t=>t.name===tag)?.digest;
  if (!digest) return;
  const sufijo = tag.slice(serie.length);
  return tags.map(t=>t.digest===digest && /^(\d+\.\d+\.\d+)(-management)?$/.exec(t.name))
    .find(m=>m && m[1].startsWith(serie+'.') && (m[2]??'')===sufijo)?.[1];
}

export async function avisos(consultar, versiones=referencias()) {
  const salida = [];
  if ('redisHost' in versiones && !versiones.redisHost)
    salida.push('Redis en AppHost · no se pudo verificar la versión porque falta una etiqueta explícita única en AddRedis.');
  for (const [nombre,serie,url,extraer] of fuentes) {
    try {
      const parche = extraer(await consultar(url)).sort(comparar).at(-1);
      if (!parche || !versiones[nombre]?.length) throw new Error();
      const tags = nombre==='postgres' ? [] : JSON.parse(await consultar(
        'https://hub.docker.com/v2/repositories/library/'+nombre+'/tags?page_size=100&name='+serie)).results;
      const etiquetas = new Set(versiones[nombre]);
      if (nombre==='redis' && versiones.redisHost) {
        const version = resolverTag(versiones.redisHost,serie,tags);
        if (version && versiones.redis.map(t=>resolverTag(t,serie,tags)).some(v=>v && v!==version))
          salida.push('Redis en AppHost ('+versiones.redisHost+') · revisar la diferencia con las pruebas ('+versiones.redis.join(', ')+').');
        etiquetas.add(versiones.redisHost);
      }
      for (const tag of etiquetas) {
        if (!tag) throw new Error();
        const concreta = resolverTag(tag,serie,tags);
        if (!concreta?.startsWith(serie+'.') || concreta.split('.').length!==parche.split('.').length ||
            !/^\d+\.\d+(?:\.\d+)?$/.test(concreta) || comparar(concreta,parche)<0)
          salida.push(nombre+':'+tag+' · comprobar el parche de seguridad '+parche+' · '+url);
      }
    } catch {
      salida.push(nombre+' · no se pudo verificar el aviso o la imagen pública · '+url);
    }
  }
  return salida;
}

if (process.argv[1] && import.meta.url===pathToFileURL(process.argv[1]).href) {
  const alertas = await avisos(async url=>{
    const res = await fetch(url,{signal:AbortSignal.timeout(10000)});
    if (!res.ok) throw new Error();
    return res.text();
  });
  if (!alertas.length) console.log('Sin desfases detectados en las etiquetas públicas revisadas. No verifica instalaciones.');
  for (const alerta of alertas) console.log('::warning title=Seguridad de imágenes::'+alerta);
}
