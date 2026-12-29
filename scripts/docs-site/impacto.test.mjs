import assert from 'node:assert/strict';
import { test } from 'node:test';
import { mkdtemp, mkdir, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { git } from '../arneses/comun/git.mjs';
import { manualGroups } from './build.mjs';
import { comprobar, comprobarCommit, consultar, tareas } from './impacto.mjs';

const ui = 'front/src/modules/forms/pages/Records.tsx';
const web = 'front/src/modules/forms/pages/Records.test.tsx';
const servicio = 'back/src/App.Application/Modules/Forms/Services/RecordService.cs';
const net = 'back/tests/Domain/RecordTests.cs';
const guia = 'back/docs/manual/formularios/respuestas.mdx';
const foto = 'back/docs/manual/formularios/img/respuestas.jpg';
const base = '## Paso a paso\nAbrí la lista.\n## Para probar\nVerificá que aparezca la lista.\n## Seguí con\nMás.';
const nueva = '## Paso a paso\nElegí la empresa y abrí la lista.\n<img src="/manual/formularios/img/respuestas.jpg" alt="Lista filtrada" />\n## Para probar\nFiltrá por Norte y verificá que solo aparezcan sus pedidos.\n## Seguí con\nMás.';
const cambios = [ui,web,guia,foto];
const verificar = (rutas, despues=nueva, motivo='') => comprobar(rutas, () => [base,despues], motivo);

test('el mismo artículo debe cambiar la explicación y el caso de QA, sin contar formato, imagen ni enlaces', () => {
  for (const insuficiente of [base,base.replace('lista','grilla'),base.replace('Verificá','Comprobá'),
    base.replace('Abrí','Abrí   ').replace('Verificá','Comprobá'),base.replace('Más','Otro').replace('Verificá','Comprobá'),
    base.replace('## Paso a paso','<img src="/manual/formularios/img/respuestas.jpg" />').replace('Verificá','Comprobá')]) {
    assert.throws(()=>verificar([servicio,net,guia],insuficiente),/Para probar/);
  }
  verificar([servicio,net,guia]);
  assert.throws(()=>verificar([servicio,net,guia.replace('formularios','asistente')]),/formularios/);
});

test('exige una prueba por repo, una captura vinculada para UI y cubre cada área afectada', () => {
  verificar(cambios);
  assert.throws(()=>verificar([ui,guia,foto]),/prueba.*front/);
  assert.throws(()=>verificar([...cambios,servicio]),/prueba.*back/);
  assert.throws(()=>verificar([ui,web,guia]),/captura/);
  assert.throws(()=>verificar([ui,web,guia,foto.replace('respuestas','otra')]),/captura/);
  assert.throws(()=>verificar([...cambios,'front/src/modules/whatsapp/chats/Chat.tsx']),/whatsapp/);
  verificar([...cambios,servicio,net]);
});

test('no exige texto artificial para mantenimiento, tests ni código generado', () => {
  verificar([web,net,'front/src/test/users.ts','front/src/shared/api/generated/api.ts','back/scripts/runner.mjs']);
  assert.throws(()=>verificar([servicio,net],nueva,'interno'),/motivo/);
  verificar([servicio,net], nueva,'Se cambia el índice de consulta sin alterar filtros, datos ni permisos.');
  assert.throws(()=>verificar(['back/src/App.Api/Controllers/NewController.cs',net]),/manual/);
});

test('Git usa el contenido preparado, rechaza una foto borrada y verifica el SHA real del back',async t=>{
  const root=await mkdtemp(join(tmpdir(),'manual-qa-'));
  t.after(()=>rm(root,{recursive:true,force:true}));
  const repos={back:join(root,'back'),front:join(root,'front')};
  async function poner(ruta,txt){
    const p=join(root,ruta);
    await mkdir(join(p,'..'),{recursive:true});
    await writeFile(p,txt);
  }
  for(const repo of Object.values(repos)){
    await mkdir(repo);
    await git(repo,['init','-q']);
    await git(repo,['config','user.name','Prueba']);
    await git(repo,['config','user.email','qa@example.test']);
    await git(repo,['commit','--allow-empty','-qm','Inicio']);
  }
  await poner(servicio,'class A{}');await poner(net,'class ATests{}');
  await git(repos.back,['add','.']);
  await poner(guia,nueva);
  await assert.rejects(comprobarCommit(repos,'back','HEAD',null,''),/manual/);
  await poner(foto,Buffer.from([255,216,255,1,255,217]));
  await git(repos.back,['add','.']);
  await comprobarCommit(repos,'back','HEAD',null,'');
  await git(repos.back,['commit','-qm','Cambio']);
  const sha=(await git(repos.back,['rev-parse','HEAD'])).trim();
  await poner(ui,'export const x=1;');await poner(web,'test("carga",()=>{});');
  await git(repos.front,['add','.']);
  await assert.rejects(comprobarCommit(repos,'front','HEAD',null,''),/Manual-QA/);
  await comprobarCommit(repos,'front','HEAD',null,'Manual-QA: '+sha);
  await git(repos.front,['commit','-qm','Pantalla\n\nManual-QA: '+sha]);
  await poner(ui,'export const x=2;');
  await git(repos.front,['add','.']);
  await assert.rejects(comprobarCommit(repos,'front','HEAD',null,'Manual-QA: '+sha),/ya se usó/);
  await poner(web,'test("carga de nuevo",()=>{});');
  await git(repos.front,['add','.']);
  await git(repos.back,['rm','-q',foto.slice(5)]);
  await poner(guia,nueva.replace('Elegí','Seleccioná').replace('Filtrá','Buscá'));
  await git(repos.back,['add','.']);
  await git(repos.back,['commit','-qm','Sin captura']);
  const otro=(await git(repos.back,['rev-parse','HEAD'])).trim();
  await assert.rejects(comprobarCommit(repos,'front','HEAD',null,'Manual-QA: '+otro),/captura/);
});

test('cada tarea reconocible requiere su propia explicación, caso y captura, incluso dentro del área', () => {
  const usuarios='front/src/areas/business/users/pages/UsersPage.tsx';
  const roles='front/src/areas/business/roles/pages/RolesPage.tsx';
  const articulo='back/docs/manual/organizacion/usuarios.mdx';
  const imagen='back/docs/manual/organizacion/img/usuarios.jpg';
  const texto=nueva.replace('formularios/img/respuestas','organizacion/img/usuarios');
  verificar([usuarios,web,articulo,imagen],texto);
  const listaSoporte='front/src/modules/helpdesk/pages/HelpdeskPage.tsx';
  assert.throws(()=>verificar([listaSoporte,web,articulo,imagen],texto),/soporte\.mdx/);
  assert.throws(()=>verificar(['back/src/App.Api/Modules/Helpdesk/Controllers/BusinessHelpdeskController.cs',net,articulo],texto),/soporte\.mdx/);
  verificar([listaSoporte,web,articulo.replace('usuarios','soporte'),imagen.replace('usuarios','soporte-ver-mas')],texto.replace('usuarios','soporte-ver-mas'));
  assert.throws(()=>verificar([usuarios,web,articulo.replace('usuarios','roles'),imagen],texto),/usuarios\.mdx/);
  assert.throws(()=>verificar([usuarios,roles,web,articulo,imagen],texto),/roles\.mdx/);
  assert.throws(()=>comprobar([web,articulo,imagen],()=>[base,texto],'',[roles]),/roles\.mdx/);
  assert.throws(()=>verificar(['back/src/App.Api/Controllers/Organization/RolesController.cs',net,articulo],texto),/roles\.mdx/);
  assert.throws(()=>verificar([usuarios,web,articulo,imagen.replace('usuarios','otra')],texto),/captura/);
  verificar([usuarios,web,articulo,imagen],texto,'Solo se ordenan los imports existentes sin modificar ninguna pantalla.');
});

test('Soporte separa el alta de la organización, la bandeja y los topes de Plataforma', () => {
  const modulo='src/modules/helpdesk/';
  const api='src/App.Api/Modules/Helpdesk/Controllers/';
  const pedidos='organizacion/soporte', bandeja='plataforma/soporte', topes='plataforma/soporte-topes';
  const manual=tarea=>'back/docs/manual/'+tarea+'.mdx';
  const imagen=tarea=>manual(tarea).replace('/soporte','/img/soporte').replace('.mdx','.jpg');
  for (const [tarea,controller,pantallas] of [
    [pedidos,'BusinessHelpdesk',['pages/HelpdeskPage','pages/NewRequestPage','components/RequestForm','components/RequestCaptures','components/ReportProblem']],
    [bandeja,'PlatformHelpdesk',['pages/PlatformHelpdeskPage']],
    [topes,'PlatformHelpdeskSettings',['pages/PlatformHelpdeskSettingsPage']],
  ]) {
    const pagina=manual(tarea).slice(5);
    assert.ok(consultar('back',[api+controller+'Controller.cs']).split('\n').includes(pagina),controller);
    for(const pantalla of pantallas) assert.ok(consultar('front',[modulo+pantalla+'.tsx']).split('\n').includes(pagina),pantalla);
  }
  assert.match(consultar('front',[modulo+'lib/captures.ts',modulo+'locales/es/newRequest.json']),/organizacion\/soporte\.mdx/);
  assert.match(consultar('back',['src/App/Modules/Helpdesk/Services/PlatformHelpdeskDetailService.cs']),/plataforma\/soporte\.mdx/);
  assert.match(consultar('back',['src/App/Modules/Helpdesk/Services/HelpdeskSettingsService.cs']),/plataforma\/soporte-topes\.mdx/);
  const ambas=['front/'+modulo+'pages/PlatformHelpdeskPage.tsx','front/'+modulo+'pages/PlatformHelpdeskSettingsPage.tsx',
    'front/'+modulo+'pages/PlatformHelpdeskPage.test.tsx'];
  const validar=(...archivos)=>comprobar([...ambas,...archivos],ruta=>[base,nueva.replace(
    '/manual/formularios/img/respuestas.jpg',imagen(ruta===manual(bandeja) ? bandeja : topes).slice('back/docs'.length))]);
  assert.throws(()=>validar(manual(bandeja),imagen(bandeja)),/soporte-topes\.mdx/);
  assert.throws(()=>validar(manual(topes),imagen(topes)),/soporte\.mdx/);
  assert.throws(()=>validar(manual(bandeja),imagen(bandeja),manual(topes)),/captura.*soporte-topes/);
  validar(manual(bandeja),imagen(bandeja),manual(topes),imagen(topes));
});

test('consulta y validación usan los mismos destinos reales y conservan las áreas compartidas', () => {
  const paginas=new Set(manualGroups().flatMap(g=>g.pages));
  for (const [ruta,tarea] of tareas) assert.ok(paginas.has('manual/'+tarea),String(ruta));
  const resultado=consultar('front',['src\\areas\\business\\users\\pages\\UsersPage.tsx','src/modules/whatsapp/phones/pages/LoadPhonesPage.tsx','src/modules/forms/pages/Records.tsx']);
  assert.match(resultado,/docs\/manual\/organizacion\/usuarios.mdx/);
  assert.match(resultado,/docs\/features\/organizaciones.md/);
  assert.match(resultado,/docs\/manual\/whatsapp\/cargar-telefonos.mdx/);
  assert.match(resultado,/docs\/manual\/formularios\//);
  assert.doesNotMatch(resultado,/docs\/manual\/organizacion\/roles/);
  assert.match(consultar('back',['src/Infra/Shared.cs']),/docs\/manual\//);
});

const plataforma='src/areas/platform/accounts/';
const invitar=plataforma+'components/InviteOperatorDialog.tsx';
const quitar=plataforma+'components/RemoveOperatorDialog.tsx';
const organizaciones=plataforma+'tabs/AccountOrganizationsTab.tsx';
const operadores='back/docs/manual/plataforma/operadores.mdx';
const cuentas='back/docs/manual/plataforma/cuentas.mdx';
const imagenOperadores='back/docs/manual/plataforma/img/operadores.jpg';
const imagenCuentas='back/docs/manual/plataforma/img/cuentas.jpg';
const validarPlataforma=(fuentes,...docs)=>comprobar([
  ...fuentes.map(r=>'front/'+r), 'front/'+plataforma+'pages/AccountsPage.test.tsx',
  'front/'+plataforma+'pages/AccountPage.test.tsx', ...docs,
],ruta=>[base,nueva.replace('formularios/img/respuestas',ruta===operadores ? 'plataforma/img/operadores' : 'plataforma/img/cuentas')]);

test('la consulta de Plataforma distingue tareas de Operadores y Cuentas dentro de accounts', () => {
  for (const ruta of [invitar,quitar,plataforma+'components/ResetAuthenticatorDialog.tsx',plataforma+'tabs/AccountPermissionsTab.tsx']) {
    assert.deepEqual(consultar('front',[ruta]).split('\n'),['docs/features/plataforma-operadores.md',operadores.slice(5)]);
  }
  assert.deepEqual(consultar('front',[organizaciones]).split('\n'),['docs/features/plataforma-cuentas.md',cuentas.slice(5)]);
});

test('cada tarea de Plataforma exige su guía y captura propias, también al combinar las dos', () => {
  for (const dialogo of [invitar,quitar]) {
    validarPlataforma([dialogo],operadores,imagenOperadores);
    assert.throws(()=>validarPlataforma([dialogo],cuentas,imagenCuentas),/operadores\.mdx/);
  }
  validarPlataforma([organizaciones],cuentas,imagenCuentas);
  assert.throws(()=>validarPlataforma([organizaciones],operadores,imagenOperadores),/cuentas\.mdx/);
  const ambas=[invitar,organizaciones];
  assert.throws(()=>validarPlataforma(ambas,operadores,imagenOperadores),/cuentas\.mdx/);
  assert.throws(()=>validarPlataforma(ambas,cuentas,imagenCuentas),/operadores\.mdx/);
  assert.throws(()=>validarPlataforma(ambas,cuentas,operadores,imagenCuentas),/captura.*operadores/);
  validarPlataforma(ambas,cuentas,operadores,imagenCuentas,imagenOperadores);
});

test('una pantalla compartida de Plataforma admite la guía de la acción que cambió', () => {
  const detalle=plataforma+'pages/AccountPage.tsx';
  const opciones=consultar('front',[detalle]).split('\n');
  assert.ok(opciones.includes(operadores.slice(5)) && opciones.includes(cuentas.slice(5)));
  validarPlataforma([detalle],operadores,imagenOperadores);
  validarPlataforma([detalle],cuentas,imagenCuentas);
});
