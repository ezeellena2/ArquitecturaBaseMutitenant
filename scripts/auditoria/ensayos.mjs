import { mkdtemp, readFile, writeFile, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { alertas, nivelAlerta } from './limites.mjs';
import { validarRevision } from './motor.mjs';

const exigir=(condicion,texto)=>{if(!condicion) throw new Error(texto);};
const numero=n=>Number.isFinite(n)&&n>=0;
const ordenar=xs=>{
  exigir(xs.length>0 && xs.every(numero),'Serie incompleta o inválida.');
  return [...xs].sort((a,b)=>a-b);
};
const p95=xs=>ordenar(xs)[Math.ceil(xs.length*0.95)-1];
const media=xs=>xs.reduce((a,b)=>a+b,0)/xs.length;
const maximo=(xs,k)=>Math.max(...xs.map(x=>x[k]));
const mib=1024*1024;

export function incorporarSeries(corte,casos,cargar) {
  return casos.map(c=>{
    if(c.serie===undefined) return c;
    exigir(c.serie===true && ['A11.4','A12.4'].includes(c.id),'Serie sin adaptador.');
    const navegador=c.id==='A12.4';
    const archivo=navegador?'ciclos20.json':'conexiones.json';
    const datos=cargar(archivo);
    validarRevision(corte,{...datos,casos:[]});
    const medicion=navegador?medirCiclos(datos.muestras).valores:medirCarga(datos.muestreo);
    return {...c,valores:{...c.valores,...medicion}};
  });
}

// Ensayo aislado del canal local. El reloj de incidentes es sintético y la entrega se cronometra.
const acciones={
  cpu:'Revisar carga y operaciones lentas', memoria:'Revisar consumo y límites de cada copia',
  conexiones:'Verificar ocupación y espera de conexiones', errores:'Correlacionar 5xx con trazas',
  redis:'Comprobar estado de la caché y memoria libre', cola:'Verificar la edad y el consumo de mensajes',
  fallidos5m:'Revisar consumidor y entregas fallidas', caida:'Comprobar disponibilidad y dependencias',
  gasto:'Revisar previsión y consumos por servicio'
};
export async function alertaLocal() {
  const dir=await mkdtemp(join(tmpdir(),'auditoria-avisos-'));
  const eventos=[];
  const abiertos=new Set();
  try {
    for(const [tipo,[advertencia,critico,ventana]] of Object.entries(alertas)){
      const casos=[[critico,ventana,'crítico'],[0,ventana,'normal']];
      if(advertencia!==null) casos.unshift([advertencia,ventana,'advertencia']);
      if(ventana) exigir(nivelAlerta(tipo,critico,ventana-1)==='normal','Alerta anticipada.');
      for(const [valor,segundos,esperado] of casos) {
        const nivel=nivelAlerta(tipo,valor,segundos);
        exigir(nivel===esperado,'Nivel incorrecto para '+tipo);
        const inicio=performance.now();
        const ruta=join(dir,eventos.length+'.json');
        await writeFile(ruta,JSON.stringify({tipo,nivel,valor,segundos,procedimiento:acciones[tipo]}),{flag:'wx'});
        const aviso=JSON.parse(await readFile(ruta,'utf8'));
        const entregaMs=performance.now()-inicio;
        exigir(aviso.tipo===tipo && aviso.nivel===esperado && aviso.procedimiento,'Aviso sin identificación o acción.');
        if(aviso.nivel==='normal') exigir(abiertos.delete(tipo),'Recuperación sin incidente.');
        else abiertos.add(tipo);
        eventos.push({...aviso,recibido:true,entregaMs});
      }
    }
    exigir(!abiertos.size,'Incidentes pendientes de cierre.');
    const recibidos=(...tipos)=>tipos.every(t=>eventos.some(e=>e.tipo===t&&e.nivel==='crítico'&&e.recibido));
    return {eventos,valores:{errores:recibidos('errores'),cola:recibidos('cola','fallidos5m'),
      saturacion:recibidos('cpu','memoria','conexiones','redis'),disponibilidad:recibidos('caida'),
      procedimiento:eventos.every(e=>!!e.procedimiento)&&!abiertos.size,
      entregaMs:maximo(eventos.filter(e=>e.nivel==='crítico'),'entregaMs')}};
  } finally {await rm(dir,{recursive:true,force:true});}
}

export function medirCiclos(muestras) {
  const vistas=new Set();
  exigir(Array.isArray(muestras)&&muestras.length>0,'Faltan recorridos.');
  const filas=muestras.map(m=>{
    const nombre=[m.id,m.width,m.locale].join(' · ');
    exigir(['wa-mensajes-conversacion','frm-catalogos-todos','organizaciones-lista'].includes(m.id)
      && [390,1440].includes(m.width)&&['es-AR','en-US'].includes(m.locale)&&!vistas.has(nombre)
      && m.completo===true&&!m.errors.length&&!m.unmocked.length&&m.estados.length===21
      && m.estados.every((x,i)=>x.it===i&&[x.js,x.dom,x.jsEventListeners].every(numero)),
      'Serie incompleta o duplicada · '+nombre);
    vistas.add(nombre);
    const ciclos=m.estados.slice(1);
    const teclas=ordenar(ciclos.map(x=>x.desdeEscritura));
    const crece=k=>ciclos.every((x,i)=>x[k]>m.estados[i][k]);
    return {nombre,filtroMs:p95(ciclos.map(x=>x.filtrar)),retornoMs:p95(ciclos.map(x=>x.volver)),
      teclaMs:(teclas[9]+teclas[10])/2,crecimientoMiB:(ciclos.at(-1).js-m.estados[0].js)/mib,
      heapMiB:maximo(ciclos,'js')/mib,estable:!['js','dom','jsEventListeners'].some(crece)};
  });
  const valores=Object.fromEntries(['filtroMs','retornoMs','teclaMs','crecimientoMiB','heapMiB'].map(k=>[k,maximo(filas,k)]));
  return {filas,valores:{...valores,estable:filas.every(f=>f.estable),series:filas.length}};
}

export function medirCarga({samples,limits,probe,intervalMs}) {
  exigir(intervalMs===500&&samples.length>=120&&samples.at(-1).t-samples[0].t>=59.5
    && samples.every((s,i)=>s.pools&&numero(s.t)&&(!i||s.t>samples[i-1].t&&s.t-samples[i-1].t<=1.5))
    &&probe.elapsed>=60&&numero(probe.cpu)&&numero(probe.timeouts)&&numero(probe.errors),'Carga insuficiente.');
  const filas=['app','cache','messaging','jobs','health'].map(pool=>{
    const serie=samples.map(s=>s.pools[pool]===undefined?0:s.pools[pool].busy);
    exigir(limits[pool]>0&&serie.every(n=>numero(n)&&n<=limits[pool]),'Muestra de conexiones inválida.');
    const ventanas=[];
    let inicio=0,suma=0;
    for(const [i,s] of samples.entries()){
      suma+=serie[i];
      while(inicio<i&&s.t-samples[inicio].t>=60) suma-=serie[inicio++];
      if(s.t-samples[0].t>=59.5) ventanas.push(suma/(i-inicio+1));
    }
    return {pool,mediaPct:100*media(serie)/limits[pool],minutoPct:100*Math.max(...ventanas)/limits[pool]};
  });
  exigir(samples.some(s=>s.pools.app?.busy>0),'Sin actividad de aplicación.');
  return {mediaPct:maximo(filas,'mediaPct'),minutoPct:maximo(filas,'minutoPct'),
    esperaMs:p95(probe.open),sqlMs:p95(probe.sql),agotamientos:probe.errors?null:probe.timeouts};
}
