const el = id => document.getElementById(id);
const datos = JSON.parse(el('datos').textContent);
const {areas,controles,total,hallazgos,historial,corte} = datos;
const formato = n => n.toLocaleString('es-AR',{maximumFractionDigits:1});
const pct = n => n==null?'Sin medir':formato(n)+' %';
const fecha = s => new Date(s).toLocaleString('es-AR',{dateStyle:'short',timeStyle:'short'});
const estados = {cumple:'Cumple',pendiente:'Sin verificar',reserva:'Con reservas',falla:'No cumple',excluido:'No aplica'};
const crear = (padre,tag,texto,clase) => {
  const nodo = document.createElement(tag);
  if (texto!=null) nodo.textContent=texto;
  if (clase) nodo.className=clase;
  padre.append(nodo);
  return nodo;
};
const enlace = (padre,url) => {
  if (/^https:\/\/github\.com\/ezeellena2\/ArquitecturaBaseMutitenant(Front)?\/actions\/runs\/\d+$/.test(url)) {
    const a = crear(padre,'a','Abrir corrida de GitHub');
    a.href=url; a.target='_blank'; a.rel='noopener';
  } else crear(padre,'p',url);
};
function seguimiento(padre,c) {
  if (c.estado==='pendiente') {
    for (const paso of new Set(c.pruebas.map(p=>p.siguiente).filter(Boolean)))
      crear(padre,'p','Próximo paso · '+paso,'paso');
  }
  if (!c.tickets.length) return;
  const fila=crear(padre,'div','Jira · ','tickets');
  for (const clave of c.tickets) {
    const a=crear(fila,'a',clave);
    a.href='https://ezequielellena0003.atlassian.net/browse/'+clave;
    a.target='_blank'; a.rel='noopener noreferrer';
  }
}
function barra(padre,valor,etiqueta,clase='') {
  const dato=crear(padre,'span',null,'dato '+clase);
  dato.setAttribute('aria-label',etiqueta+' '+pct(valor));
  const fondo=crear(dato,'span',null,'bar');
  crear(fondo,'i').style.width=(valor??0)+'%';
  crear(dato,valor==null?'small':'strong',pct(valor));
}

el('commits').textContent='Back '+corte.back.slice(0,9)+'   /   Front '+corte.front.slice(0,9);
el('fecha').textContent=corte.horizonte+' · '+corte.perfil+' · CI '+fecha(datos.fecha)+' · Tablero '+fecha(datos.actualizado)+
  ' · Límites '+datos.perfilLimites;
for (const [nombre,valor,cantidad,unidad] of [
  ['Revisión',total.revision,total.revisados,'revisados'],
  ['Avance',total.avance,total.evaluados,'evaluados'],
  ['Cumplimiento',total.cumplimiento,total.cumplen,'cumplen']
]) {
  const tarjeta=crear(el('resumen'),'div');
  crear(tarjeta,'span',nombre);
  crear(tarjeta,'strong',total.aplicables?pct(valor):'No aplica');
  crear(tarjeta,'small',cantidad+' de '+total.aplicables+' '+unidad);
}
const sinEvaluar=total.aplicables-total.evaluados;
const revisadosPendientes=total.revisados-total.evaluados;
el('alerta').textContent=(datos.bloqueado?'Bloqueado':!total.aplicables?'No aplica':sinEvaluar?'Evaluación parcial':'Evaluación completa')+
  ' · '+sinEvaluar+' pendientes · '+hallazgos.length+' hallazgos del corte'+
  (revisadosPendientes?' · La revisión incluye '+revisadosPendientes+' pendientes con evidencia y próximos pasos.':'');
const grafico=echarts.init(el('grafico'),null,{renderer:'svg'});
const estrecho=()=>matchMedia('(max-width:950px)').matches;
function detalle(a,mover=false) {
  const panel=el('detalle');
  panel.replaceChildren();
  for (const btn of el('lista').children) btn.setAttribute('aria-pressed',String(btn.dataset.area===a.id));
  const titulo=crear(panel,'h2',a.nombre);
  titulo.tabIndex=-1;
  crear(panel,'p',a.aplicables===0?'No aplica':(a.bloqueado?'Bloqueado · ':'')+
    'Revisados '+a.revisados+'/'+a.aplicables+' · Evaluados '+a.evaluados+'/'+a.aplicables+
    ' · Cumplen '+a.cumplen+'/'+a.aplicables);
  for (const c of controles.filter(c=>c.id.startsWith(a.id+'.'))) {
    const div=crear(panel,'div',null,'nota');
    const fila=crear(div,'div',null,'par');
    crear(fila,'span',c.id,'muted');
    const estado=c.estado==='pendiente' && c.revisado?'Revisado · Pendiente':estados[c.estado];
    crear(fila,'span',estado,c.estado==='cumple'?'ok':c.estado==='pendiente'?'muted':'error');
    crear(div,'div',c.nombre);
    seguimiento(div,c);
    if(c.criterios) {
      const tabla=crear(div,'table',null,'criterios');
      const cabecera=crear(tabla,'tr');
      for(const texto of ['Indicador','Medido','Objetivo']) crear(cabecera,'th',texto);
      for(const k of c.criterios) {
        const linea=crear(tabla,'tr');
        crear(linea,'td',k.nombre);
        crear(linea,'td',k.valor,k.estado==='falla'?'error':k.estado==='cumple'?'ok':'muted');
        crear(linea,'td',k.meta);
      }
    }
    for (const prueba of c.pruebas) {
      const d=crear(div,'details');
      crear(d,'summary','Ver evidencia');
      crear(d,'p',prueba.motivo);
      for (const url of prueba.fuente.split(' · ')) enlace(d,url);
    }
  }
  const i=areas.indexOf(a);
  const puntos=historial.map(h=>h.areas.find(x=>x.id===a.id));
  const delta=datos.variaciones[i];
  crear(panel,'h3','Cumplimiento por corte');
  crear(panel,'p',delta==null?'Sin variación comparable':(delta>0?'+':'')+formato(delta)+' puntos respecto del corte anterior');
  const color=getComputedStyle(document.body).getPropertyValue('--muted');
  grafico.setOption({animation:false,grid:{left:46,right:14,top:12,bottom:26},
    xAxis:{type:'category',data:puntos.map((_,j)=>'C'+(j+1)),axisLabel:{color}},
    yAxis:{type:'value',max:100,min:0,interval:50,axisLabel:{formatter:'{value}%',color},splitLine:{lineStyle:{color:'#8fa9bf55'}}},
    series:[{type:'bar',data:puntos.map(p=>p.cumplimiento),barMaxWidth:38,itemStyle:{color:'#159887',borderRadius:[4,4,0,0]}}]});
  const historia=el('historia');
  historia.replaceChildren();
  historial.forEach((h,j)=>crear(historia,'div','C'+(j+1)+' · '+fecha(h.fecha)+' · '+h.corte.front.slice(0,8)+' · '+pct(puntos[j].cumplimiento)+' · avance '+pct(puntos[j].avance)));
  if (mover && estrecho()) { titulo.focus(); panel.scrollIntoView({block:'start'}); }
}

function filas() {
  const lista=el('lista');
  lista.replaceChildren();
  const filtro=el('filtro').value;
  const visibles=areas.filter(a=>filtro==='todas'||(filtro==='medidas'&&a.evaluados>0)||
    (filtro==='pendientes'&&a.evaluados<a.aplicables)||(filtro==='fallos'&&hallazgos.some(h=>h.id.startsWith(a.id+'.'))));
  document.querySelector('aside').hidden=!visibles.length;
  if (!visibles.length) crear(lista,'p','No hay áreas con ese filtro.','fila');
  for (const a of visibles) {
    const btn=crear(lista,'button',null,'fila');
    btn.dataset.area=a.id;
    const nombre=crear(btn,'span',null,'area');
    crear(nombre,'small',a.id);
    crear(nombre,'span',a.nombre+(a.bloqueado?' · Bloqueado':''),a.bloqueado?'error':'');
    if(a.aplicables) {
      barra(btn,a.revision,'Revisión','revision');
      barra(btn,a.avance,'Avance','azul');
      barra(btn,a.cumplimiento,'Cumplimiento');
    }
    else crear(btn,'span','No aplica');
    btn.onclick=()=>detalle(a,true);
  }
  if (visibles.length) {grafico.resize(); detalle(visibles.find(a=>a.evaluados>0)??visibles[0]);}
}
el('filtro').onchange=filas;
if (datos.entradas?.length) {
  crear(el('medidas'),'h2','Descarga inicial · JS y CSS con gzip');
  for (const e of datos.entradas) {
    const fila=crear(el('medidas'),'div',null,'nota');
    crear(fila,'h3',e.nombre+' · '+formato(e.kb)+' de '+formato(e.tope)+' kB');
    barra(fila,100*e.kb/e.tope,'Presupuesto usado','azul');
  }
}
for (const grupo of datos.medidas) {
  crear(el('medidas'),'h2',grupo.titulo);
  const maximo = Math.max(0,...grupo.filas.map(m=>m.p95??0));
  if (maximo) crear(el('medidas'),'p','Latencia p95 por escenario. La barra más larga equivale a '+formato(maximo)+
    ' ms. Las metas de cada operación se consultan en A11.');
  for (const m of grupo.filas) {
    const fila=crear(el('medidas'),'div',null,'nota');
    crear(fila,'h3',m.nombre+' · '+m.valor);
    if (maximo && m.p95!=null) {
      const fondo=crear(fila,'div',null,'bar');
      crear(fondo,'i').style.width=(100*m.p95/maximo)+'%';
    }
    crear(fila,'p',m.detalle);
  }
}
for (const m of datos.indicadores) {
  const fila=crear(el('lineas'),'div',null,'nota');
  crear(fila,'h3',m.proyecto+' · '+formato(m.cubiertas)+' de '+formato(m.lineas)+' líneas');
  barra(fila,100*m.cubiertas/m.lineas,'Cobertura');
}
if(!datos.indicadores.length) crear(el('lineas'),'p','Sin artefactos de cobertura válidos en este corte.');
el('xml').textContent=datos.partes+' de '+(datos.partesTotal??4)+' informes XML disponibles. '+datos.pruebas.aprobados+' de '+
  datos.pruebas.metodos+' métodos identificados con todas sus variantes aprobadas.';
if (datos.vitest) {
  const v=datos.vitest;
  const bloque=crear(el('medidas'),'div',null,'nota');
  crear(bloque,'h2','Vitest · Front');
  crear(bloque,'p',formato(v.aprobados)+' de '+formato(v.total)+' pruebas aprobadas. Fallos registrados · '+v.fallos);
}
if (datos.knip) {
  const bloque=crear(el('medidas'),'div',null,'nota');
  crear(bloque,'h2','Código sin uso · Knip');
  crear(bloque,'p',datos.knip.archivos+' archivos posiblemente sin uso y '+datos.knip.conAvisos+
    ' archivos con avisos. Consultá el dictamen del control A02.3 para ver qué se confirmó.');
  const detalle=crear(bloque,'details');
  crear(detalle,'summary','Ver archivos candidatos');
  for (const archivo of datos.knip.candidatos) crear(detalle,'p',archivo);
}
for(const h of hallazgos) {
  const d=crear(el('pendientes'),'div',null,'nota');
  crear(d,'strong',h.id+' · '+h.gravedad,'error');
  crear(d,'h3',h.nombre); crear(d,'p',h.motivo); crear(d,'p',h.propuesta); enlace(d,h.fuente);
  seguimiento(d,h);
}
if(!hallazgos.length) crear(el('pendientes'),'p','Sin hallazgos confirmados en la evidencia disponible. Quedan '+(total.aplicables-total.evaluados)+' controles pendientes.');
const faltan=controles.filter(c=>c.estado==='pendiente');
if(faltan.length) {
  crear(el('pendientes'),'h2','Qué falta verificar · '+faltan.length);
  for (const c of faltan) {
    const d=crear(el('pendientes'),'div',null,'nota');
    crear(d,'strong',c.id+' · '+c.nombre);
    seguimiento(d,c);
    for(const p of c.pruebas) crear(d,'p',p.motivo);
    if(!c.pruebas.length) crear(d,'p','Sin evidencia suficiente en este corte.');
  }
}
for(const f of datos.fuentes) {
  const d=crear(el('origen'),'div',null,'nota');
  crear(d,'h3',f.repo+' · '+f.estado);
  crear(d,'p',f.sha); enlace(d,f.fuente);
  if(f.tamano) crear(d,'p','Tamaño del paquete · '+f.tamano);
  for(const aviso of f.avisos) crear(d,'p',aviso,'error');
  for(const [paso,estado] of Object.entries(f.pasos)) crear(d,'p',paso+' · '+estado);
}
const botones=[...document.querySelectorAll('nav button')];
for(const b of botones) b.onclick=()=>{
  for(const otro of botones) {
    el(otro.dataset.tab).hidden=otro!==b;
    otro.setAttribute('aria-current',String(otro===b));
  }
  if(b.dataset.tab==='areas') grafico.resize();
};
botones[0].click();
filas();
window.addEventListener('resize',()=>grafico.resize());
