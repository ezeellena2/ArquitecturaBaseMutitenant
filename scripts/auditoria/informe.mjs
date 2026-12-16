import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
const leer = archivo => readFileSync(new URL(archivo,import.meta.url),'utf8');
const porcentaje = n => n==null ? 'Sin medir' : n.toLocaleString('es-AR',{maximumFractionDigits:1})+' %';

export function html(datos) {
  const motor = readFileSync(createRequire(import.meta.url).resolve('echarts/dist/echarts.min.js'),'utf8');
  return leer('tablero.html').replace('/*ESTILO*/',()=>leer('tablero.css'))
    .replace('/*GRAFICOS*/',()=>motor.replace(/<\/script/gi,'<\\/script'))
    .replace('/*VISTA*/',()=>leer('tablero.js'))
    .replace('/*DATOS*/',()=>JSON.stringify(datos).replaceAll('<','\\u003c'));
}

function tablaCsv(filas,separador) {
  const celda = valor => '"'+String(valor??'').replace(/^\s*[=+@-]/,x=>"'"+x).replaceAll('"','""')+'"';
  return '\ufeff'+filas.map(f=>f.map(celda).join(separador)).join('\r\n');
}

export function csv({hallazgos}) {
  const columnas = ['id','gravedad','nombre','motivo','propuesta','fuente','tickets'];
  return tablaCsv([columnas,...hallazgos.map(h=>columnas.map(c=>h[c]))],',');
}

export function pendientesCsv({controles,areas}) {
  const columnas=['Control','Área','Criterio','Pendiente por','Para cerrar','Medición y alcance','Fuente','Jira'];
  const filas=controles.filter(c=>c.estado==='pendiente').map(c=>{
    const lista=k=>c.pruebas.map(p=>p[k]).filter(Boolean).join(' · ');
    const faltantes=c.criterios?.filter(k=>k.estado==='pendiente').map(k=>k.nombre).join(' · ');
    return [c.id,areas.find(a=>a.id===c.id.slice(0,3)).nombre,c.nombre,faltantes||'Evidencia',
      lista('siguiente'),lista('motivo'),lista('fuente'),c.tickets.join(', ')];
  });
  return tablaCsv([columnas,...filas],';');
}

export function markdown({corte,areas,total,hallazgos,bloqueado,medidas=[],controles=[]}) {
  const jira = c => c.tickets?.length ? ' · Jira '+c.tickets.join(', ') : '';
  return ['# Auditoría técnica · '+corte.horizonte, '', 'Back `'+corte.back+'` · Front `'+corte.front+'`',
    '', (bloqueado?'**Bloqueado** · ':'')+total.revisados+' de '+total.aplicables+' revisados · '+
      total.evaluados+' de '+total.aplicables+' controles evaluados.',
    '', '| Área | Revisión | Avance | Cumplimiento | Cumplen |','|---|---|---|---|---|',
    ...areas.map(a=>'| '+a.nombre+' | '+(a.aplicables?[a.revision,a.avance,a.cumplimiento].map(porcentaje).join(' | ')+
      ' | '+a.cumplen+'/'+a.aplicables:'No aplica | — | — | —')+' |'),
    '', '## Límites y mediciones',...controles.flatMap(c=>c.criterios?
      ['','### '+c.id+' · '+c.nombre,'',...c.criterios.map(k=>'- '+k.nombre+' · '+k.valor+' · meta '+k.meta+' · '+k.estado),
        '',...c.pruebas.map(p=>p.motivo)]:[]),
    '', '## Mejoras',...hallazgos.map(h=>'- '+h.id+' · '+h.gravedad+' · '+h.motivo+' '+h.propuesta+jira(h)),
    ...medidas.flatMap(g=>['','## '+g.titulo,'',...g.filas.map(m=>'- '+m.nombre+' · '+m.valor+' · '+m.detalle)]),
    '', '## Pendientes','',...controles.filter(c=>c.estado==='pendiente').map(c=>
      '- '+c.id+' · '+c.nombre+' — '+(c.pruebas.map(p=>[p.motivo,p.siguiente].filter(Boolean).join(' ')).join(' ')||
        'Sin evidencia suficiente.')+jira(c)),''].join('\n');
}
