// Dos principales, dos índices independientes y una reserva ya ampliada. Nunca se usa el expediente de la PC.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { join, dirname } from 'node:path';
import { tmpdir } from 'node:os';
import { cp, mkdir, mkdtemp, readFile, rm, writeFile } from 'node:fs/promises';
import { git } from '../comun/git.mjs';
import { raizBackPorDefecto } from '../comun/repos.mjs';
import { flujo } from './ticket.mjs';
import { preparar } from './cola.mjs';
import { incidencia } from './fixtures/corte.mjs';

const key='KAN-90001', rama='codex/kan-90001-filtros';
const inventario='tests/ArquitecturaBaseMultitenant.ArchitectureTests/FileSummaryBaseline.txt';
const api='docs/contracts/openapi.json', schema='src/shared/api/generated/schema.d.ts';
const validacion='src/shared/api/generated/validation.ts';
const propios=['A','B','C','D'].map(n=>'src/'+n+'.cs');
const ajenos=['src/E.cs','src/F.cs'];
const lista=(...rutas)=>['# Solo baja',...rutas,'src/G.cs',''].join('\n');

async function poner(raiz,ruta,contenido) {
  await mkdir(dirname(join(raiz,ruta)),{recursive:true});
  await writeFile(join(raiz,ruta),contenido);
}
async function confirmar(cwd) {
  await git(cwd,['add','.']);
  await git(cwd,['-c','user.name=Test','-c','user.email=test@example.invalid','-c','commit.gpgsign=false','commit','-qm','Cambio']);
  await git(cwd,['update-ref','refs/remotes/origin/main','HEAD']);
  return (await git(cwd,['rev-parse','HEAD'])).trim();
}

async function entorno(t) {
  const dir=await mkdtemp(join(tmpdir(),'renovar-ticket-'));
  t.after(()=>rm(dir,{recursive:true,force:true}));
  const back=join(dir,'back'),front=join(dir,'front'), roots={back,front};
  const destino=join(back,'.local/copias/dueno'), rutas=join(back,'.local/arneses/coordinador');
  const activo=key+'.activo.json';
  const ejecutar=(...args)=>flujo(roots,args,undefined,[]);
  await poner(back,'.gitignore','.local/\n');
  for (const nombre of ['ticket','pr'])
    await cp(join(raizBackPorDefecto(),'.agents/skills',nombre),join(back,'.agents/skills',nombre),{recursive:true});
  await poner(back,inventario,lista(...propios,...ajenos));
  for (const p of [...propios,...ajenos]) await poner(back,p,'original\n');
  await poner(back,api,'{}\n');
  await poner(back,'tests/App.UnitTests/ReadingTests.cs','namespace App.UnitTests;\npublic class ReadingTests {}\n');
  await poner(front,'src/web.test.ts','// prueba\n');
  for (const p of [schema,validacion,'src/web.ts']) await poner(front,p,'original\n');
  const antes={},arbol={},copias={};
  for (const [repo,cwd] of Object.entries(roots)) {
    await git(cwd,['init','-q','-b','main']);
    antes[repo]=await confirmar(cwd);
    const copia=copias[repo]=join(destino,repo);
    await git(cwd,['clone','-q','--no-local',cwd,copia]);
    await git(copia,['switch','-qc',rama]);
  }
  await poner(rutas,'entrada.json',JSON.stringify(preparar([incidencia(90001)],[])));
  const inicial=['back/'+inventario,...propios.map(p=>'back/'+p),'front/src/web.ts',
    'back/tests/App.UnitTests/ReadingTests.cs','front/src/web.test.ts',
    ...Array.from({length:34},(_,n)=>'front/src/Extra'+n+'.ts')];
  await ejecutar('iniciar',key,...inicial);
  for (const p of propios) await poner(copias.back,p,'propio\n');
  await poner(copias.back,inventario,lista(...ajenos));
  await poner(copias.front,'src/web.ts','propio\n');
  for (const [repo,cwd] of Object.entries(copias)) {
    await git(cwd,['add','.']);
    arbol[repo]=(await git(cwd,['write-tree'])).trim();
  }
  for (const p of ajenos) await poner(back,p,'principal\n');
  await poner(back,inventario,lista(...propios));
  await poner(back,api,'{"nuevo":true}\n');
  for (const p of [schema,validacion]) await poner(front,p,'principal\n');
  const bases={back:await confirmar(back),front:await confirmar(front)};
  await ejecutar('ampliar',key,'back/'+api,'front/'+schema);
  const args=['renovar-bases',key,'dueno',rama,bases.back,bases.front,arbol.back,arbol.front];
  const leer=async()=>JSON.parse(await readFile(join(rutas,activo),'utf8'));
  return {ejecutar,leer,args,bases,antes,copias,roots,rutas,activo};
}

test('42 + 2 rutas, dos bajas del principal y cuatro propias, sin acreditar la entrega',async t=>{
  const {ejecutar,leer,args,bases,antes,copias,roots,rutas,activo}=await entorno(t);
  const original=await leer();
  assert.equal(original.rutas.length,44);
  await assert.rejects(ejecutar('revisar',key),/base no coincide/);
  const informe=await ejecutar(...args);
  const huella=informe.match(/Huella ([0-9a-f]{64})/)[1];
  assert.match(informe,/openapi.json/);
  assert.match(informe,/schema.d.ts/);
  assert.match(informe,/FileSummaryBaseline/);
  assert.deepEqual(await leer(),original);
  await assert.rejects(ejecutar(...args,'0'.repeat(64)),/huella/i);
  // Restos de una interrupción antes de la sustitución atómica no son una reserva.
  await poner(rutas,activo+'.incompleto','{');
  assert.match(await ejecutar(...args,huella),/Bases renovadas/);
  const final=await leer();
  assert.deepEqual(final.bases,bases);
  assert.deepEqual(final.renovacion.anteriores,antes);
  assert.deepEqual(final.rutas,original.rutas);
  assert.deepEqual(final.previas,original.previas);
  assert.equal(final.verificado,null);
  assert.equal(final.entregado,false);
  assert.match(await ejecutar(...args,huella),/ya renovadas/);
  assert.deepEqual(await leer(),final);
  for (const [i,cwd] of Object.values(copias).entries())
    assert.equal((await git(cwd,['write-tree'])).trim(),args[6+i]);
  await poner(roots.back,inventario,lista(...ajenos));
  await assert.rejects(ejecutar('revisar',key),/inventario/i);
  await poner(roots.back,inventario,lista());
  await assert.rejects(ejecutar('entregar',key),/traslado|verificar/i);
  for (const p of propios) await poner(roots.back,p,'propio\n');
  await poner(roots.front,'src/web.ts','distinto\n');
  await assert.rejects(ejecutar('entregar',key),/contenido del traslado/);
  await poner(roots.front,'src/web.ts','propio\n');
  await assert.rejects(ejecutar('entregar',key),/Falta verificar/);
});

test('exige regenerar en la copia aislada y comprobar los lectores antes de registrar un verde nuevo',async t=>{
  const {ejecutar,leer,args,roots}=await entorno(t);
  await ejecutar(...args,(await ejecutar(...args)).match(/Huella (\w+)/)[1]);
  await ejecutar('ampliar',key,'front/'+validacion,'back/src/Contributor.cs');
  for (const p of propios) await poner(roots.back,p,'propio\n');
  await poner(roots.back,inventario,lista());
  await poner(roots.back,'src/Contributor.cs','// contrato\n');
  await poner(roots.front,'src/web.ts','propio\n');
  const contrato='{"regenerado":true}\n';
  let lectores=0;
  const verificar=()=>flujo(roots,['verificar',key,'--interno=Prueba interna sin cambios visibles de contratos ficticios'],async (cmd,{cwd})=>{
    assert.ok(!Object.values(roots).includes(cwd));
    if (cmd[1]==='build') await poner(cwd,api,contrato);
    if (cmd.includes('scripts/check-contracts.mjs')) {
      lectores++;
      if ((await readFile(join(cwd,schema),'utf8')).trim()!=='regenerado') return {codigo:1,stderr:'schema viejo'};
    }
    return {codigo:0,stdout:'Tests  1 passed\ntotal: 1\nfailed: 0\nsucceeded: 1\nskipped: 0'};
  },[]);
  await assert.rejects(verificar(),/OpenAPI desactualizado/);
  assert.equal((await leer()).verificado,null);
  await poner(roots.back,api,contrato);
  await assert.rejects(verificar(),/schema viejo/);
  assert.equal((await leer()).verificado,null);
  await poner(roots.front,schema,'regenerado\n');
  await verificar();
  assert.equal(lectores,2);
  const actual=await leer();
  assert.ok(actual.verificado.pasos>0);
  assert.deepEqual(actual.verificado.bases,actual.bases);
  assert.equal(actual.entregado,false);
});

test('la confirmación no sobrevive a otra ampliación, titular, base, evidencia o árbol',async t=>{
  const {ejecutar,leer,args,copias,rutas,activo}=await entorno(t);
  const sello=(await ejecutar(...args)).match(/Huella (\w+)/)[1];
  await ejecutar('ampliar',key,'front/'+validacion);
  const original=await leer();
  await assert.rejects(ejecutar(...args,sello),/huella/i);
  assert.match(await ejecutar(...args),/validation.ts/);
  for (const [n,v] of [[2,'../dueno'],[3,'codex/kan-12-otro'],[4,original.bases.back],[7,args[5]]])
    await assert.rejects(ejecutar(...args.with(n,v)),/copia|rama|base|árbol/i);
  await poner(rutas,'KAN-90002.activo.json',JSON.stringify({key:'KAN-90002',rutas:['front/'+schema]}));
  await assert.rejects(ejecutar(...args),/90002/);
  await rm(join(rutas,'KAN-90002.activo.json'));
  for (const cambio of [{rojo:{pasos:1}},{verificado:{pasos:1}},{entregado:true}]) {
    await poner(rutas,activo,JSON.stringify({...original,...cambio}));
    await assert.rejects(ejecutar(...args),/evidencia/i);
    assert.deepEqual(await leer(),{...original,...cambio});
  }
  await poner(rutas,activo,JSON.stringify(original));
  await poner(copias.front,'ajeno.ts','ajeno');
  await assert.rejects(ejecutar(...args),/índice/i);
  await git(copias.front,['add','.']);
  await assert.rejects(ejecutar(...args),/árbol/i);
  args[7]=(await git(copias.front,['write-tree'])).trim();
  await assert.rejects(ejecutar(...args),/reserva/i);
  assert.deepEqual(await leer(),original);
});

test('un historial sin cambio local no ocupa la ruta, una entrega del mismo ticket impide renovar',async t=>{
  const {ejecutar,leer,args,rutas,roots}=await entorno(t);
  const original=await leer();
  await poner(roots.front,'src/otra-area.ts','// sesión ajena\n');
  const expediente={key:'KAN-90003',rutas:['back/'+inventario],archivos:{back:{[inventario]:'previo'}}};
  await poner(rutas,expediente.key+'.entrega.json',JSON.stringify(expediente));
  assert.match(await ejecutar(...args),/Huella/);
  await poner(rutas,key+'.entrega.json',JSON.stringify({...expediente,key}));
  await assert.rejects(ejecutar(...args),/evidencia/);
  assert.deepEqual(await leer(),original);
});

test('ni edición de un generado, ni bajas concurrentes iguales, ni un cruce de código',async t=>{
  const {ejecutar,leer,args,copias,roots}=await entorno(t);
  const original=await leer();
  const cambiar=async(ruta,contenido)=>{
    await poner(copias.back,ruta,contenido);
    await git(copias.back,['add','.']);
    args[6]=(await git(copias.back,['write-tree'])).trim();
  };
  await cambiar(api,'{"previo":true}\n');
  await assert.rejects(ejecutar(...args),/generado/i);
  await cambiar(api,'{}\n');
  await cambiar(inventario,lista());
  await assert.rejects(ejecutar(...args),/baja|inventario/i);
  await cambiar(inventario,lista(...ajenos,'src/Extra.cs'));
  await assert.rejects(ejecutar(...args),/baja|inventario/i);
  await cambiar(inventario,lista(...ajenos));
  await poner(roots.back,propios[0],'conflicto\n');
  await assert.rejects(ejecutar(...args),/principal/i);
  args[4]=await confirmar(roots.back);
  await assert.rejects(ejecutar(...args),/A\.cs/);
  assert.deepEqual(await leer(),original);
});
