import test from 'node:test';
import assert from 'node:assert/strict';
import { mkdir, mkdtemp, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { git } from '../comun/git.mjs';
import { controlar } from './cambio.mjs';
import { matriz } from './puertas.mjs';

const ruta = 'PUT api/ejemplo/{id}';
const accion = {id:'editar',version:1,saveRoute:ruta,screen:'editar',confirmIn:'screen',requirement:{permission:'editar'}};
const entrada = () => ({
  api:{paths:{'/api/ejemplo/{id}':{put:{'x-access':'business'}}}},
  acciones:{actions:[accion]},
  pantallas:{screens:[{key:'editar'}]},
  catalogo:{reads:[],reports:[],actions:[{...accion,channels:[
    {channel:'assistant',on:true},{channel:'mcp',on:false,reason:'Requiere al titular en su sesión.'}
  ]}]},
  fuentes:{'ejemplo.tsv':ruta+'\tmcp\tRequiere al titular en su sesión.'}
});

test('solo el POST técnico de Jira con firma queda fuera de las operaciones de la persona',()=>{
  const datos=entrada();
  const ruta='/webhooks/helpdesk/jira';
  const firma={in:'header',name:'X-Hub-Signature',required:true};
  datos.api.paths[ruta]={post:{parameters:[firma]}};
  const {filas,errores}=matriz(datos);
  assert.deepEqual(errores,[]);
  const señal=filas.find(f=>f.funcion==='post webhooks/helpdesk/jira');
  assert.match(señal.asistente,/Jira/);
  assert.equal(señal.asistente,señal.mcp);
  for (const cambio of [{get:{parameters:[firma]}},{post:{}},{post:{parameters:[{...firma,required:false}]}},
    {post:{parameters:[firma],'x-access':'business'}}]) {
    datos.api.paths[ruta]=cambio;
    assert.match(matriz(datos).errores.join(),/sin motivo/);
  }
});

test('por acción y versión, una excepción explicada conserva el canal disponible',()=>{
  const datos=entrada();
  const {filas,errores}=matriz(datos);
  assert.deepEqual(errores,[]);
  assert.equal(filas.length,1);
  assert.match(filas[0].mcp,/titular/);
  assert.match(filas[0].asistente,/Sí/);
  datos.catalogo.actions[0].channels[1].on=true;
  assert.match(matriz(datos).errores.join(),/contradice/);
});

test('el motivo MCP de una versión no bloquea a la otra ni exime otra ruta',()=>{
  const par=()=>{
    const datos=entrada();
    datos.fuentes={};
    const segunda={...accion,version:2};
    datos.acciones.actions.push(segunda);
    const canales=datos.catalogo.actions[0].channels;
    datos.catalogo.actions.push({...segunda,channels:structuredClone(canales)});
    canales[1]={channel:'mcp',on:true};
    datos.porVersion=[{accion:'editar@2',mcp:'editar@1',ruta,motivo:'Requiere al titular en su sesión.'}];
    return datos;
  };
  assert.deepEqual(matriz(par()).errores,[]);
  for (const romper of [
    d=>d.porVersion=[],
    d=>d.porVersion[0].motivo='pendiente',
    d=>d.porVersion[0].ruta='PUT api/otra',
    d=>d.porVersion[0].mcp='editar@3',
    d=>d.porVersion[0].accion='editar@3',
    d=>d.catalogo.actions.shift(),
    d=>d.acciones.actions[0].kind=d.catalogo.actions[0].kind='remove',
    d=>d.acciones.actions[0].module=d.catalogo.actions[0].module='otro',
    d=>d.catalogo.actions[1].channels[1].reason='Motivo distinto.',
    d=>d.porVersion.push({...d.porVersion[0]}),
    d=>d.catalogo.actions[1].channels[1].on=true,
    d=>d.catalogo.actions[0].channels[1]={channel:'mcp',on:false,reason:'Otro caso.'},
    d=>d.acciones.actions[0].requirement=d.catalogo.actions[0].requirement={permission:'otro'},
    d=>d.acciones.actions[0].id=d.catalogo.actions[0].id='otra',
    d=>d.fuentes['ejemplo.tsv']=ruta+'\tmcp\tReservada a la persona.',
  ]) {
    const datos=structuredClone(par());
    romper(datos);
    assert.ok(matriz(datos).errores.length,String(romper));
  }
});

test('frena la puerta sin motivo, la versión faltante y el permiso o destino distinto',()=>{
  for (const romper of [
    d=>delete d.catalogo.actions[0].channels[1].reason,
    d=>d.catalogo.actions[0].channels.pop(),
    d=>d.catalogo.actions[0].channels.push({channel:'mcp',on:true}),
    d=>d.acciones.actions.push({...accion,version:2}),
    d=>d.catalogo.actions[0].requirement={permission:'admin'},
    d=>d.catalogo.actions[0].saveRoute='PUT api/otra',
    d=>d.pantallas.screens=[],
    d=>d.api.paths={}
  ]) {
    const datos=entrada();
    romper(datos);
    assert.ok(matriz(datos).errores.length,String(romper));
  }
});

test('el canal declarado distingue la conexión de Empresa, el operador pendiente de P5 y la persona',()=>{
  const datos=entrada();
  for (const access of ['platform','business','consumer']) {
    const path='/api/'+access+'/consulta';
    datos.api.paths[path]={get:{'x-access':access}};
    datos.catalogo.reads.push({key:access,version:1,access,routes:['GET '+path],channels:[
      {channel:'assistant',on:true}, access==='consumer'
        ? {channel:'mcp',on:false,reason:'Requiere una persona.'}
        : {channel:'mcp',on:true}]});
  }
  const {filas,errores}=matriz(datos);
  assert.deepEqual(errores,[]);
  const [operador,empresa,personal]=filas.filter(f=>f.tipo==='reads');
  assert.equal(operador.mcp,'Sí');
  assert.match(operador.accesoMcp,/Pendiente de P5.*operador de Plataforma/);
  assert.equal(empresa.mcp,'Sí');
  assert.match(empresa.accesoMcp,/Empresa.*permisos/);
  assert.match(personal.mcp,/Requiere una persona/);
  assert.match(personal.accesoMcp,/Excluido.*personal/);
});

test('un GET excluido de MCP señala cada ruta y archivo aunque falte la conexión de operador',()=>{
  for (const tipo of ['reads','reports']) {
    const datos=entrada();
    const rutas=['GET api/platform/modules/requests/paged','GET api/platform/modules/requests/filter-counts'];
    for (const ruta of rutas) datos.api.paths['/'+ruta.slice(4)]={get:{'x-access':'platform'}};
    datos.fuentes['modules.tsv']=rutas.map(r=>r+'\tmcp\tLos pedidos nombran personas.').join('\n');
    const mcp={channel:'mcp',on:false,reason:'Los pedidos nombran personas.'};
    datos.catalogo[tipo].push({key:'pedidos',version:1,access:'platform',routes:rutas,
      channels:[{channel:'assistant',on:true},mcp]});
    assert.deepEqual(matriz(datos).errores,[]);
    mcp.on=true;
    const {errores}=matriz(datos);
    for (const ruta of rutas) assert.ok(errores.some(e=>e.includes(ruta) && e.includes('modules.tsv')),ruta);
  }
});

test('sin acción solo admite motivo o deuda declarada, sin convertir una lectura POST en alta',()=>{
  const datos=entrada();
  datos.acciones.actions=[];
  datos.catalogo.actions=[];
  datos.fuentes={};
  assert.match(matriz(datos).errores.join(),/sin motivo/);
  datos.fuentes['pendientes.tsv']='Business\t'+ruta;
  assert.deepEqual(matriz(datos).errores,[]);
  assert.match(matriz(datos).filas[0].asistente,/Pendiente/);
  datos.api.paths['/api/buscar']={post:{}};
  datos.catalogo.reads=[{key:'buscar',version:1,routes:['POST api/buscar'],channels:[
    {channel:'assistant',on:true},{channel:'mcp',on:true}]}];
  datos.fuentes['ejemplo.tsv']='POST api/buscar\tmcp\tFiltro con cuerpo sin escritura.';
  const {filas,errores}=matriz(datos);
  assert.deepEqual(errores,[]);
  assert.equal(filas.length,2);
  assert.ok(filas.some(f=>f.funcion==='buscar@1' && f.mcp==='Sí' && f.accesoMcp.startsWith('Empresa')));
});

test('las reglas leen el índice, el commit y solo las entradas de la matriz',async t=>{
  const raiz=await mkdtemp(join(tmpdir(),'puertas-'));
  t.after(()=>rm(raiz,{recursive:true,force:true}));
  const cmd=(...args)=>git(raiz,args);
  const confirmar=()=>cmd('-c','user.name=Test','-c','user.email=prueba@example.invalid','-c','commit.gpgsign=false','commit','-qm','Prueba');
  await cmd('init','-q');
  const contratos=join(raiz,'docs/contracts');
  const tsv=join(raiz,'tests/ArquitecturaBaseMultitenant.ArchitectureTests/CapabilityCoverage');
  for (const carpeta of [contratos,tsv]) await mkdir(carpeta,{recursive:true});
  const datos=entrada();
  const guardar=(nombre,dato)=>writeFile(join(contratos,nombre+'.json'),JSON.stringify(dato));
  await guardar('openapi',datos.api);
  await guardar('assistant-actions',datos.acciones);
  await guardar('assistant-screens',datos.pantallas);
  await guardar('assistant-capabilities',datos.catalogo);
  await writeFile(join(tsv,'ejemplo.tsv'),datos.fuentes['ejemplo.tsv']);
  await cmd('add','.');
  assert.deepEqual(await controlar(raiz),[]);
  await confirmar();
  const mal=structuredClone(datos.catalogo);
  mal.actions[0].channels.pop();
  await guardar('assistant-capabilities',mal);
  await cmd('add','.');
  await guardar('assistant-capabilities',datos.catalogo);
  const fallo=await controlar(raiz);
  assert.equal(fallo.length,1);
  assert.match(fallo[0].real,/mcp/);
  await confirmar();
  assert.deepEqual(await controlar(raiz,['HEAD^','HEAD']),fallo);
  await writeFile(join(raiz,'otro.txt'),'ajeno');
  await cmd('add','otro.txt');
  assert.deepEqual(await controlar(raiz),[]);
  await cmd('add','.');
  assert.deepEqual(await controlar(raiz),[]);
  await confirmar();
  await writeFile(join(tsv,'ejemplo.tsv'),'');
  await cmd('add','.');
  assert.ok((await controlar(raiz)).some(e=>e.real.includes('motivo MCP')));
});
