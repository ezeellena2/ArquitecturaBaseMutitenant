// Que dos chats no tomen el mismo ticket ni los mismos archivos, y que una entrega no se dé por buena sin su prueba.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { execFileSync } from 'node:child_process';
import { mkdtemp, mkdir, writeFile, rm, cp, readFile, access, utimes } from 'node:fs/promises';
import { join } from 'node:path';
import { tmpdir } from 'node:os';
import { git } from '../comun/git.mjs';
import { raizBackPorDefecto } from '../comun/repos.mjs';
import { preparar } from './cola.mjs';
import { incidencia, pr } from './fixtures/corte.mjs';
import { flujo } from './ticket.mjs';
import { comprobarBlancos } from './ficha-publicada.mjs';
import { sinClave } from './titulo-publicado.mjs';
import { huellaIndividual } from './devolucion.mjs';
import { estadoFila } from '../fila.mjs';
import { afecta } from './alcance.mjs';
import { analizar, comandos, exigirResultado } from './controles.mjs';
import { consumo, resumir } from './metricas.mjs';
import { exigirRegresion, exigirRojo, manifiesto } from './entrega.mjs';

test('el cierre suma solo métodos de las fuentes cambiadas y respeta la clase que ya corre', () => {
  const roots = { back:raizBackPorDefecto(), front:'' };
  const reserva = ['back/tests/ArquitecturaBaseMultitenant.Domain.UnitTests/ValueObjects/EmailTests.cs'];
  const plan = comandos(roots,reserva,['back/src/ArquitecturaBaseMultitenant.Domain/ValueObjects/Email.cs'],{controles:[]});
  const metodos = plan.flatMap(p => p.cmd).filter(arg => arg.includes('SignupTests.'));
  assert.equal(metodos.length,1);
  assert.equal(plan.flatMap(p => p.cmd).filter(arg => arg.includes('EmailTests.')).length,0);
});

test('el contrato del back se compara desde el front, donde vive check-contracts', () => {
  const roots = { back:raizBackPorDefecto(), front:'' };
  const plan = comandos(roots,[],['back/docs/contracts/openapi.json'],{controles:[]});
  const contrato = plan.filter(p => p.cmd.includes('scripts/check-contracts.mjs'));
  assert.deepEqual(contrato.map(p => p.repo),['front']);
});

test('en un ticket mixto solo el código productivo del back elige controles de arquitectura', async t => {
  const { ejecutar, poner, roots } = await entorno(t);
  const reservada = 'back/scripts/demo.test.mjs';
  await poner(reservada,'// prueba para otro cambio');
  await confirmar(roots,reservada);
  await poner(uiTest,'// UI');
  await confirmar(roots,uiTest);
  const pantalla = 'front/src/CachePage.tsx';
  await ejecutar(['iniciar',key,service,prueba,pantalla,uiTest,reservada]);
  await poner(service,'class ReadingService { /* Queue */ }');
  await poner(pantalla,'const example = "Tenant Controller";');
  await poner(prueba,'namespace App.UnitTests;\npublic class ReadingTests { /* SaveChanges */ }');
  const informe = await ejecutar(['revisar',key]);
  assert.match(informe,/BackgroundExecutionArchitectureTests/);
  assert.doesNotMatch(informe,/CacheArchitectureTests|TenantScopeUsageTests|AccessDeclarationTests|TransactionBoundaryTests/);
  assert.doesNotMatch(informe,/--test .*demo\.test\.mjs/);
});

const key = 'KAN-90001';
const service = 'back/src/App.Application/Services/Forms/ReadingService.cs';
const prueba = 'back/tests/App.UnitTests/ReadingTests.cs';
const ui = 'front/src/areas/business/roles/RolePage.tsx';
const uiTest = ui.replace('.tsx','.test.tsx');

test('el flujo versionado y las referencias de la matriz siguen instalados en el back', async () => {
  const back = raizBackPorDefecto();
  const leer = p => readFile(join(back,p),'utf8');
  assert.match(await leer('AGENTS.md'), /coordinador\/ticket\.mjs preparar/);
  assert.match(await leer('CLAUDE.md'), /@AGENTS\.md/);
  const guia = await leer('.agents/skills/ticket/SKILL.md');
  for (const accion of ['preparar','iniciar','rojo','revisar','verificar','entregar','liberar','validar-pr'])
    assert.ok(guia.includes('ticket.mjs '+accion),accion);
  assert.match(await leer('.agents/skills/pr/SKILL.md'),/ticket\.mjs validar-pr/);
  assert.match(guia,/En revisión solo con los PR necesarios abiertos/);
  assert.doesNotMatch(guia,/propia copia\/worktree|ya pasado a «In Review»/);
  const r = analizar([service], 'Controller Tenant Migration Queue Cache Document Assistant Query Modules/ Roles Money DateTime resx');
  for (const p of r.lecturas.filter(p=>p.startsWith('back/'))) await access(join(back,p.slice(5)));
  for (const clase of r.controles)
    await access(join(back,'tests/ArquitecturaBaseMultitenant.ArchitectureTests',clase+'.cs'));
});

test('no considera éxito un timeout, un resultado parcial o un caso omitido', () => {
  for (const [tipo,stdout] of [['net','total: 2\nfailed: 0\nsucceeded: 1\nskipped: 1'],
    ['node','# pass 1\n# skipped 1'],['web','Tests  1 passed | 1 skipped (2)']])
    assert.throws(()=>exigirResultado({tipo,cmd:['test']},{codigo:0,stdout}), /casos/);
  assert.throws(()=>exigirResultado({cmd:['build']},{codigo:0,cortado:true}),/Falló/);
});

async function entorno(t) {
  const dir = await mkdtemp(join(tmpdir(),'kan-prueba-'));
  t.after(() => rm(dir,{recursive:true,force:true}));
  const roots = {back:join(dir,'back'),front:join(dir,'front')};
  async function poner(ruta,valor) {
    await mkdir(join(dir,ruta,'..'), {recursive:true});
    await writeFile(join(dir,ruta),valor);
  }
  await poner(service,'class ReadingService {}\n');
  await poner(prueba,'namespace App.UnitTests;\npublic class ReadingTests {}\n');
  await poner('back/tests/App.UnitTests/App.UnitTests.csproj','<Project/>');
  await poner('back/docs/plans/plan.md','Resolver KAN-90001 dentro de E1.');
  await poner(ui,'export const a = 2;\n');
  await poner('back/.gitignore','.local/\n.claude/\n');
  await cp(join(raizBackPorDefecto(),'.agents/skills/ticket'),join(roots.back,'.agents/skills/ticket'),{recursive:true});
  await cp(join(raizBackPorDefecto(),'.agents/skills/pr'),join(roots.back,'.agents/skills/pr'),{recursive:true});
  for (const cwd of Object.values(roots)) {
    await git(cwd,['init','-q']);
    await git(cwd,['add','.']);
    await git(cwd,['-c','user.email=test@example.invalid','-c','user.name=Prueba','-c','commit.gpgsign=false','commit','-qm','Inicial']);
  }
  const corte = (d = preparar([incidencia(90001,'10000',['ReadingService.cs'])],[])) =>
    poner('back/.local/arneses/coordinador/entrada.json',JSON.stringify(d));
  await corte();
  // Estos repos temporales representan una cola abierta tras los cierres del programa.
  const ejecutar = (args, runner) => flujo(roots,args,runner,[]);
  return {ejecutar, poner, corte, roots};
}

test('pausa general: permite consultar y terminar reservas previas, impide iniciar incluso una devolución',async t=>{
  const {roots,ejecutar}=await entorno(t);
  const consultar=(...args)=>flujo(roots,args,undefined,['REV-AUD','RABBIT','ARNESES']);
  assert.match(await consultar('preparar',key,service),/No iniciar .*REV-AUD.*RABBIT.*ARNESES/);
  assert.match(await consultar('paralelos'),/pausa.*REV-AUD.*RABBIT.*ARNESES/i);
  for (const motivo of ['REV-AUD','RABBIT','ARNESES'])
    await assert.rejects(flujo(roots,['iniciar',key,service],undefined,[motivo]),new RegExp(motivo));
  const vuelta = '--devolucion=1';
  await assert.rejects(consultar('iniciar',key,vuelta),/pausa/i);
  await ejecutar(['iniciar',key,service]);
  assert.match(await consultar('liberar',key),/liberada/);
});

test('el programa frena un inicio de la segunda entrega de Soporte sin tocar la reserva ni depender de enlaces Jira',async t=>{
  const {ejecutar,corte,roots}=await entorno(t);
  await corte(preparar([incidencia(812)],[]));
  assert.match(await ejecutar(['preparar','KAN-812']),/No iniciar .*S1/);
  assert.match(await ejecutar(['paralelos','KAN-812']),/Espera etapas S1/);
  await assert.rejects(ejecutar(['iniciar','KAN-812',service,prueba]),/Espera etapas S1/);
  await assert.rejects(access(join(roots.back,'.local/arneses/coordinador/KAN-812.activo.json')), {code:'ENOENT'});
});

test('retomar exige la mención revisada y su motivo, sin saltear PR ni nuevas menciones', async t => {
  const {ejecutar, roots, corte, poner} = await entorno(t);
  const mencionar = async (repo, titulo) => {
    await git(roots[repo],['-c','user.email=test@example.invalid','-c','user.name=Test','-c','commit.gpgsign=false',
      'commit','--allow-empty','-qm',titulo+' '+key]);
    return repo+'/'+(await git(roots[repo],['rev-parse','HEAD'])).slice(0,10);
  };
  const commit = await mencionar('back','Arreglo parcial');
  const motivo = 'Queda la lectura sin índice bajo un cast';
  const args = ['--retomar='+commit,'--motivo='+motivo,service,prueba];
  await assert.rejects(ejecutar(['iniciar',key,service]),/mención/);
  await assert.rejects(ejecutar(['iniciar',key,args[0],'--motivo=  ',service]),/motivo/);
  await assert.rejects(ejecutar(['iniciar',key,'--retomar=front/'+commit.slice(5),args[1],service]),/mención/);
  assert.match(await ejecutar(['preparar',key,...args]),/Consulta sin reserva/);
  await corte(preparar([incidencia(90001)], [pr(key)]));
  await assert.rejects(ejecutar(['iniciar',key,...args]),/PR abierto/);
  await corte();
  await ejecutar(['iniciar',key,...args]);
  const estado = JSON.parse(await readFile(join(roots.back,'.local/arneses/coordinador/KAN-90001.activo.json'),'utf8'));
  assert.deepEqual(estado.reanudacion,{commit,motivo});
  await poner(service,'class ReadingService { int x; }');
  assert.match(await ejecutar(['revisar',key]),/Queda la lectura/);
  await mencionar('front','Nuevo cambio');
  await assert.rejects(ejecutar(['revisar',key]),/mención/);
  await ejecutar(['liberar',key]);
});

test('retoma del par integrado: revisa ambas menciones, preserva la entrega y exige otra verificación',async t=>{
  const {roots,ejecutar,poner,corte}=await entorno(t);
  const back='back/docs/manual-par.md',front='front/docs/lector.md';
  const dir=join(roots.back,'.local/arneses/coordinador');
  const activo=join(dir,key+'.activo.json'), entrega=join(dir,key+'.entrega.json');
  await ejecutar(['iniciar',key,back,front]);
  await poner(back,'Primera entrega.\n');
  await poner(front,'Lector.\n');
  await ejecutar(['verificar',key]);
  await ejecutar(['entregar',key]);
  await ejecutar(['liberar',key]);
  const anterior=await readFile(entrega);
  const historial=join(dir,'historial',key+'.'+huellaIndividual(anterior)+'.entrega.json');
  const menciones=[];
  let primera;
  for (const [repo,ruta] of [['back',back],['front',front]]) {
    const cwd=roots[repo];
    const principal=(await git(cwd,['branch','--show-current'])).trim();
    await git(cwd,['switch','-qc','trabajo']);
    let sha=await confirmar(roots,ruta,'Primera entrega ('+key+')');
    if (repo==='back') {
      primera=sha.slice(0,10);
      await poner(back,'Primera entrega con aclaración.\n');
      sha=await confirmar(roots,back,'Aclaración ('+key+')');
    }
    menciones.push(repo+'/'+sha.slice(0,10));
    await git(cwd,['switch','-q',principal]);
    await git(cwd,['-c','user.email=test@example.invalid','-c','user.name=Test','-c','commit.gpgsign=false',
      'merge','-q','--no-ff','trabajo','-m','Integrar cambios']);
  }
  const commit=menciones.join(','),motivo='Falta comprobar la convivencia entre versiones';
  const args=['--retomar='+commit,'--motivo='+motivo,back,front];
  const iniciar=['iniciar',key,...args];
  await assert.rejects(ejecutar(['preparar',key,'--retomar='+menciones[0],...args.slice(1)]),/mención.*front/);
  const consulta=await ejecutar(['preparar',key,...args]);
  assert.ok(consulta.includes(commit) && consulta.includes(motivo));
  assert.match(consulta,/Consulta sin reserva/);
  await assert.rejects(ejecutar(iniciar.with(2,'--retomar=back/'+primera+','+menciones[1])),/mención.*back/);
  await corte(preparar([incidencia(90001)],[pr(key,'front')]));
  await assert.rejects(ejecutar(iniciar),/PR abierto/);
  await corte();
  await assert.rejects(access(historial),{code:'ENOENT'});
  assert.deepEqual(await readFile(entrega),anterior);
  await poner('back/.local/arneses/coordinador/historial/'+key+'.'+huellaIndividual(anterior)+'.entrega.json','incompleto');
  await assert.rejects(ejecutar(iniciar),/historial/);
  assert.deepEqual(await readFile(entrega),anterior);
  await assert.rejects(access(activo),{code:'ENOENT'});
  // Simula el reinicio después de conservar los bytes, antes de abrir la reserva.
  await writeFile(historial,anterior);
  await ejecutar(iniciar);
  const reserva=JSON.parse(await readFile(activo,'utf8'));
  assert.equal(reserva.reanudacion.commit,commit);
  assert.equal(reserva.reanudacion.motivo,motivo);
  assert.deepEqual(await readFile(historial),anterior);
  await assert.rejects(access(entrega),{code:'ENOENT'});
  await assert.rejects(ejecutar(iniciar),/Reserva local/);
  await poner(back,'Complemento del manual.\n');
  await assert.rejects(ejecutar(['entregar',key]),/Falta verificar/);
  await ejecutar(['verificar',key]);
  await ejecutar(['entregar',key]);
  await ejecutar(['liberar',key]);
  assert.equal(JSON.parse(await readFile(entrega,'utf8')).reanudacion.commit,commit);
  assert.deepEqual(await readFile(historial),anterior);
  const vuelta='1';
  await ejecutar(['revision',key,vuelta,'1']);
  const argumentosDevolucion=['iniciar',key,'--devolucion='+vuelta];
  await ejecutar(argumentosDevolucion);
  await alejar(roots.front,'Alcance nuevo '+key);
  await assert.rejects(ejecutar(['revisar',key]),/mención.*front/);
  assert.deepEqual(await readFile(historial),anterior);
});

test('retoma del par: rechaza referencias incompletas, ajenas, laterales o superadas en cualquiera de los repos',async t=>{
  const {roots,ejecutar,poner}=await entorno(t);
  const mencionar=async(repo,titulo)=>{
    const ruta=repo+'/docs/otro.md';
    await poner(ruta,titulo+'\n');
    return repo+'/'+(await confirmar(roots,ruta,titulo)).slice(0,10);
  };
  const ajena=await mencionar('front',key+'0\n\n'+key);
  const back=await mencionar('back','Servidor '+key);
  const front=await mencionar('front','Web '+key);
  const lateral='front/'+(await git(roots.front,['-c','user.email=test@example.invalid','-c','user.name=Test',
    'commit-tree','HEAD^{tree}','-p','HEAD^','-m','En otra historia '+key])).trim().slice(0,10);
  const par=back+','+front;
  const iniciar=(refs,motivo='Falta probar el complemento')=>ejecutar(['iniciar',key,'--retomar='+refs,'--motivo='+motivo,service,prueba]);
  for (const refs of [back+',',','+front,back+','+back,front+','+front,par+','+front,par.slice(0,-1)])
    await assert.rejects(iniciar(refs),/retomar/);
  await assert.rejects(iniciar(par,'  '),/motivo/);
  await assert.rejects(iniciar(back+','+ajena),/asunto/);
  await assert.rejects(iniciar(back+','+lateral),/no pertenece/);
  await assert.rejects(iniciar(back+',front/0000000000'),/ausente/);
  await assert.rejects(iniciar(front),/mención.*back/);
  await alejar(roots.front);
  await iniciar(par);
  await poner(service,'class ReadingService { int x; }');
  assert.match(await ejecutar(['revisar',key]),/Falta probar el complemento/);
  await alejar(roots.back,'Nueva mención '+key);
  await assert.rejects(ejecutar(['revisar',key]),/mención.*back/);
});

// Avanzar la historia ficticia sin lanzar centenares de procesos.
async function alejar(cwd,asunto='Sin relación') {
  const ref=(await git(cwd,['symbolic-ref','HEAD'])).trim();
  const base=(await git(cwd,['rev-parse','HEAD'])).trim();
  const input=Array.from({length:225},(_,i)=>{
    const titulo=i ? 'Otro cambio' : asunto;
    return 'commit '+ref+'\ncommitter Test <test@example.invalid> '+(1700000000+i)+' +0000\n'+
      'data '+Buffer.byteLength(titulo)+'\n'+titulo+'\n'+(i?'':'from '+base+'\n')+'\n';
  }).join('');
  execFileSync('git',['fast-import','--quiet'],{cwd,input,windowsHide:true});
}

test('retomar antiguo distingue asunto, clave exacta, SHA único e historia de los dos repos',async t=>{
  const {roots,ejecutar,poner,corte}=await entorno(t);
  const ruta='back/docs/parcial.md';
  await poner(ruta,'primera parte');
  const falso=await confirmar(roots,ruta,key+'0\n\n'+key);
  await poner(ruta,'segunda parte');
  const sha=await confirmar(roots,ruta,'Parte de '+key);
  const lateral=(await git(roots.back,['-c','user.email=test@example.invalid','-c','user.name=Test',
    'commit-tree','HEAD^{tree}','-p',falso,'-m','En otra historia '+key])).trim();
  const iniciar=id=>ejecutar(['iniciar',key,'--retomar=back/'+id.slice(0,10),'--motivo=Queda una prueba',service]);
  await alejar(roots.back,key+'0');
  await assert.rejects(iniciar(falso),/asunto/);
  await assert.rejects(iniciar(lateral),/no pertenece/);
  await corte(preparar([incidencia(90001)],[pr(key)]));
  await assert.rejects(iniciar(sha),/PR abierto/);
  await corte();
  await assert.rejects(iniciar('ffffffff00'),/mención/);
  await iniciar(sha);
  await ejecutar(['liberar',key]);
  const duplicado='back/.git/objects/'+sha.slice(0,2)+'/'+sha.slice(2,10)+'0'.repeat(30);
  await poner(duplicado,'');
  await assert.rejects(iniciar(sha),/mención/);
  await rm(join(roots.back,'..',duplicado));
  await alejar(roots.front,'Otra parte '+key);
  await assert.rejects(iniciar(sha),/mención.*front/);
});

test('una revisión parcial caduca con el siguiente commit del ticket y respeta dependencias', async t => {
  const {ejecutar, roots, corte} = await entorno(t);
  const mencionar = () => git(roots.back,['-c','user.email=test@example.invalid','-c','user.name=Test',
    '-c','commit.gpgsign=false','commit','--allow-empty','-qm','Parte de '+key]);
  await mencionar();
  const commit = (await git(roots.back,['rev-parse','HEAD'])).slice(0,10);
  const args = ['--retomar=back/'+commit,'--motivo=Falta probar la consulta con otra columna',service,prueba];
  const bloqueado = incidencia(90001);
  bloqueado.fields.issuelinks.push({type:{name:'Blocks'},inwardIssue:incidencia(90002)});
  await corte(preparar([bloqueado],[]));
  await assert.rejects(ejecutar(['iniciar',key,...args]),/KAN-90002/);
  await corte();
  await ejecutar(['iniciar',key,...args]);
  await mencionar();
  await assert.rejects(ejecutar(['ampliar',key,ui]),/mención/);
  await ejecutar(['liberar',key]);
  await assert.rejects(ejecutar(['iniciar',key,...args]),/mención/);
});

test('paralelo: distingue guías y herramientas de los contratos y entradas de compilación',()=>{
  const ticket = [service,prueba,'back/docs/manual/formularios/documentos.mdx'];
  for (const r of ['scripts/hooks/pre-commit','docs/features/avisos.md','docs/guides/reglas.md',
    '.agents/skills/ticket/SKILL.md','scripts/arneses/coordinador/ticket.mjs','docs/despliegue/base-de-datos.md'])
    assert.equal(afecta('back/'+r,ticket),false,r);
  for (const r of [service,'back/Directory.Build.props','back/src/Common.cs','back/docs/contracts/v1.json',
    'back/docs/manual/formularios/documentos.mdx'])
    assert.equal(afecta(r,ticket),true,r);
  assert.equal(afecta('back/scripts/arneses/otro.mjs',['back/scripts/arneses/test.mjs']),true);
  assert.equal(afecta('back/src/App.Api/Contracts/A.cs',['front/src/Form.tsx']),true);
  assert.equal(afecta('back/docs/guides/otro.md',['back/docs/rules/nueva.md']),true);
});

test('finales de línea: la entrega admite el commit CRLF real y rechaza otro contenido', async t=>{
  const {roots,poner,ejecutar} = await entorno(t);
  const ruta = 'back/docs/archivo heredado.md';
  const path = ruta.slice(5);
  await git(roots.back,['config','core.autocrlf','false']);
  await poner(ruta,'original\r\n');
  await confirmar(roots,ruta);
  await git(roots.back,['config','core.autocrlf','true']);
  await ejecutar(['iniciar',key,ruta]);
  await poner(ruta,'espacio real \r\n');
  await assert.rejects(ejecutar(['verificar',key]),/trailing whitespace|espacio.*final|Falló git/);
  await poner(ruta,'revisado\r\n');
  await ejecutar(['verificar',key]);
  await ejecutar(['entregar',key]);
  const sha = await confirmar(roots,ruta);
  assert.match(await ejecutar(['validar-pr',key,'back',sha]),/coincide/);
  await poner(ruta,'modificado\r\n');
  await git(roots.back,['add','--',path]);
  const tree = (await git(roots.back,['write-tree'])).trim();
  const otro = (await git(roots.back,['-c','user.email=test@example.invalid','-c','user.name=Test',
    'commit-tree',tree,'-p',sha+'^','-m','Misma base y contenido distinto'])).trim();
  await assert.rejects(ejecutar(['validar-pr',key,'back',otro]),/no coincide con la entrega.*heredado/);
});

test('finales de línea: respeta atributos, binarios y bajas sin tocar los índices compartidos',async t=>{
  const {roots,poner} = await entorno(t);
  const bases = {};
  for (const [repo,cwd] of Object.entries(roots)) {
    await git(cwd,['config','core.autocrlf','true']);
    await poner(repo+'/.gitattributes','*.md text eol=lf\n*.bin -text\n');
    bases[repo] = await confirmar(roots,repo+'/.gitattributes');
    await poner(repo+'/ajeno.md','en el índice\n');
    await git(cwd,['add','ajeno.md']);
    await poner(repo+'/ajeno.md','solo en disco\n');
  }
  const antes = await Promise.all(Object.values(roots).map(cwd=>git(cwd,['ls-files','-s'])));
  await poner('back/guía nueva.md','texto\r\n');
  await poner('front/datos.bin',Buffer.from([0,13,10,255]));
  await rm(join(roots.back,service.slice(5)));
  const archivos = await manifiesto(roots,['back/guía nueva.md',service,'front/datos.bin'],bases);
  assert.deepEqual(await Promise.all(Object.values(roots).map(cwd=>git(cwd,['ls-files','-s']))),antes);
  await git(roots.back,['add','--','guía nueva.md',service.slice(5)]);
  await git(roots.front,['add','datos.bin']);
  assert.deepEqual(archivos,{
    back:{'guía nueva.md':(await git(roots.back,['rev-parse',':guía nueva.md'])).trim(),[service.slice(5)]:null},
    front:{'datos.bin':(await git(roots.front,['rev-parse',':datos.bin'])).trim()},
  });
});

async function confirmar(roots, ruta, titulo='Cambio paralelo') {
  const [repo,...partes] = ruta.split('/');
  const archivo = partes.join('/');
  await git(roots[repo],['add','--',archivo]);
  await git(roots[repo],['-c','user.email=test@example.invalid','-c','user.name=Test','-c','commit.gpgsign=false',
    'commit','-qm',titulo,'--',archivo]);
  return (await git(roots[repo],['rev-parse','HEAD'])).trim();
}

test('ficha publicada: solo blancos sobrantes junto a títulos y sin cambiar los finales de línea',()=>{
  const relleno='- punto\r\n'.repeat(58);
  const valida='# Inicio\r\n## Detalle\r\n'+relleno;
  const original='# Inicio\r\n\r\n## Detalle\r\n'+relleno;
  comprobarBlancos(original,valida);
  for(const origen of [valida,original.replace('\r\n\r\n','\r\n \r\n'),original.replace('- punto','~~~'),
    original.replace('- punto','<pre>'),original.replace('- punto','    ejemplo')])
    assert.throws(()=>comprobarBlancos(origen,valida),/vacías/);
  for(const salida of [valida.replaceAll('\r',''),valida.replace('- punto\r\n',''),valida.trimEnd(),valida.replace('Inicio','Inicio ')])
    assert.throws(()=>comprobarBlancos(original,salida),/vacías/);
});

test('título publicado: rechaza ejemplo de código, mención en texto y clave repetida o ajena',()=>{
  const titulo='**'+key+' · Escribiendo.** En simulación.';
  const otro='\r\n\r\nOtro caso KAN-123.\r\n';
  assert.equal(sinClave(key,titulo+otro),'**Escribiendo.** En simulación.'+otro);
  for(const s of ['Ejemplo '+titulo,'~~~\n'+titulo+'\n~~~',titulo+'\n'+titulo,titulo+' '+key,
    titulo.replace(key,'KAN-123'),titulo.replace('** En',' En')])
    assert.throws(()=>sinClave(key,s),/clave|título/);
});

test('título publicado: revalida la entrega del servidor y solo quita la clave del título convertido',async t=>{
  const {roots,ejecutar,poner}=await entorno(t);
  const ruta='back/docs/features/atencion-mensajes.md';
  const texto='# Atención\n\n**Escribiendo.** Solo en simulación.\n\nOtro caso KAN-123.\n';
  const original=texto.replace('**Escribiendo.', '**'+key+' · Escribiendo.');
  await poner(ruta,'# Atención\n');
  const base=await confirmar(roots,ruta);
  await ejecutar(['iniciar',key,ruta]);
  await poner(ruta,original);
  await ejecutar(['verificar',key]);
  await ejecutar(['entregar',key]);
  await ejecutar(['liberar',key]);
  const registro=join(roots.back,'.local/arneses/coordinador',key+'.entrega.json');
  const antes=await readFile(registro);
  const padre=await confirmar(roots,ruta,'docs: caso ('+key+')');
  const reservar=['reservar-titulo',key,'24',padre,ruta];
  const pr={headRefOid:padre,baseRefName:'main',baseRefOid:base,state:'OPEN',isCrossRepository:false};
  const simular=async cmd=>{
    assert.equal(cmd[0],'gh');
    assert.ok(cmd.includes('ezeellena2/ArquitecturaBaseMutitenant'));
    return {codigo:0,stdout:JSON.stringify(pr)};
  };
  await assert.rejects(ejecutar(['reservar-ficha',...reservar.slice(1)],simular),/ficha/);
  assert.match(await ejecutar(reservar,simular),/reserv/i);
  await poner(ruta,texto);
  const hijo=await confirmar(roots,ruta);
  await assert.rejects(ejecutar(['validar-ficha',key,hijo],simular),/reserva/i);
  await assert.rejects(ejecutar(['validar-pr',key,'back',hijo]),/coincide/);
  const validar=sha=>ejecutar(['validar-titulo',key,sha],simular);
  const tree=(await git(roots.back,['rev-parse',hijo+'^{tree}'])).trim();
  const commit=async p=> (await git(roots.back,['-c','user.email=test@example.invalid','-c','user.name=Test',
    'commit-tree',(await git(roots.back,['write-tree'])).trim(),'-p',p,'-m','prueba'])).trim();
  await assert.rejects(validar(await commit(base)),/padre/);
  await poner(ruta,texto.replace('Solo','También'));
  await git(roots.back,['add','--',ruta.slice(5)]);
  const distinto=await commit(padre);
  await assert.rejects(validar(distinto),/cambios locales/);
  await poner(ruta,texto);
  await git(roots.back,['add','--',ruta.slice(5)]);
  await assert.rejects(validar(distinto),/título/);
  await poner('back/extra.md','otro');
  await git(roots.back,['add','--','extra.md',ruta.slice(5)]);
  await assert.rejects(validar(await commit(padre)),/ficha/);
  pr.headRefOid=hijo;
  await assert.rejects(validar(hijo),/punta/);
  pr.headRefOid=padre;
  const resultado=await validar(hijo);
  for (const dato of [padre,hijo,tree,'Mintlify']) assert.ok(resultado.includes(dato));
  await ejecutar(['liberar',key]);
  assert.deepEqual(await readFile(registro),antes);
});

test('manual publicado: exige una aclaración acordada en cada sección y conserva la entrega',async t=>{
  const {roots,ejecutar,poner}=await entorno(t);
  const ruta='back/docs/manual/formularios/respuestas.mdx';
  const inicial='---\ntitle: "Respuestas"\n---\n\n## Paso a paso\n\n<Steps>\n  <Step title="Filtrá">\n\n    Elegí dos estados.\n\n  </Step>\n</Steps>\n\n## Para probar\n\nElegí dos estados y una empresa.\n\nConservá los filtros al volver.\n';
  const previsto=inicial.replace('Elegí dos estados.', 'Con aprobaciones, elegí **Por aprobar** y **Aprobada**.')
    .replace('Elegí dos estados y una empresa.', 'Usá una empresa con respuestas en ambos estados.');
  await poner(ruta,inicial.replace('dos estados.', 'un estado.'));
  const base=await confirmar(roots,ruta);
  await ejecutar(['iniciar',key,ruta]);
  await poner(ruta,inicial);
  await ejecutar(['verificar',key],async()=>({codigo:0,stdout:'# pass 1'}));
  await ejecutar(['entregar',key]);
  await ejecutar(['liberar',key]);
  const registro=join(roots.back,'.local/arneses/coordinador',key+'.entrega.json');
  const entrega=await readFile(registro);
  const padre=await confirmar(roots,ruta,'docs: guía inicial');
  const pr={headRefOid:padre,baseRefName:'main',baseRefOid:base,state:'OPEN',isCrossRepository:false};
  const simular=async cmd=>{
    assert.equal(cmd[0],'gh');
    assert.ok(cmd.includes('ezeellena2/ArquitecturaBaseMutitenant'));
    return {codigo:0,stdout:JSON.stringify(pr)};
  };
  const reservar=['reservar-manual',key,'24',padre,ruta,'10','17',huellaIndividual(previsto)];
  await assert.rejects(ejecutar(reservar.slice(0,-1),simular),/huella/i);
  await assert.rejects(ejecutar(reservar.with(5,'17'),simular),/línea/i);
  await assert.rejects(ejecutar(reservar.with(6,'19'),simular),/párrafo|sección/i);
  await assert.rejects(ejecutar(reservar.with(4,'back/docs/features/respuestas.md'),simular),/ficha/i);
  await assert.rejects(ejecutar(reservar.with(7,huellaIndividual(inicial)),simular),/huella/i);
  assert.match(await ejecutar(reservar,simular),/reserv/i);
  await poner(ruta,previsto);
  const hijo=await confirmar(roots,ruta,'docs: aclarar requisitos');
  const validar=sha=>ejecutar(['validar-manual',key,sha],simular);
  await assert.rejects(ejecutar(['validar-pr',key,'back',hijo]),/coincide/);
  await assert.rejects(ejecutar(['validar-titulo',key,hijo],simular),/reserva/i);
  const resultado=await validar(hijo);
  for (const dato of [padre,hijo,'Mintlify','10','17',reservar[7]]) assert.ok(resultado.includes(dato));
  pr.headRefOid=hijo;
  await assert.rejects(validar(hijo),/punta/);
  pr.headRefOid=padre;
  await ejecutar(['liberar',key]);
  await ejecutar(reservar.with(7,'0'.repeat(64)),simular);
  await assert.rejects(validar(hijo),/huella/i);
  assert.deepEqual(await readFile(registro),entrega);
});

test('manual publicado: la huella por sí sola no habilita estructura, código ni otros párrafos',async()=>{
  const { cotejarTexto }=await import('./manual-publicado.mjs');
  const texto='## Paso a paso\n\nElegí dos estados.\n\n## Para probar\n\nUsá Norte.\n\nMantené el resto.\n';
  const bueno=texto.replace('Elegí','Con aprobaciones, elegí').replace('Usá Norte','Elegí **Norte**');
  const comparar=(a,b)=>cotejarTexto(a,b,{ejemplo:3,prueba:7,esperada:huellaIndividual(b)});
  await comparar(texto,bueno);
  const tarjetas='\n## Seguí con\n\n<CardGroup cols={2}>\n</CardGroup>\n';
  await comparar(texto+tarjetas,bueno+tarjetas);
  await assert.rejects(comparar(texto+tarjetas,bueno+tarjetas.replace('{2}','{3}')),/manual|líneas/i);
  for (const otro of [bueno.replace('Mantené','Cambiá'),bueno.replace('Elegí **Norte**','Usá Norte'),
    bueno.replaceAll('\n','\r\n'),bueno+'\n',bueno.replace('Con','  Con'),bueno.replace('Con','KAN-90001 Con'),
    ...['{valor}','<Tip>Hola</Tip>','[enlace](url)','**sin cierre','## Título','https://ejemplo.test','import X from "x"']
      .map(s=>bueno.replace('Elegí **Norte**',s))])
    await assert.rejects(comparar(texto,otro),/manual|texto|línea|párrafo|sección/i);
  for (const cerca of ['~~~','<!--','{','<CodeGroup>']) {
    const envolver=s=>s.replace('paso\n\n','paso\n'+cerca+'\n');
    await assert.rejects(comparar(envolver(texto),envolver(bueno)),/manual|texto|línea|párrafo|sección/i);
  }
});

test('ficha publicada: reserva única, entrega intacta y dirigido solo en el árbol hijo',async t=>{
  const {roots,ejecutar,poner}=await entorno(t);
  const ruta='front/docs/rules/listas.md';
  const original=['# Listas','','**Regla:** prueba','', '## Cómo se hace','', 'Parte uno','','Parte dos',
    ...Array(52).fill('- texto'),'','## Detalle','Final'].join('\n')+'\n';
  const ajustar=s=>s.replace('Listas\n\n','Listas\n').replace('\n\n## Cómo se hace\n\n','\n## Cómo se hace\n').replace('\n\n## Detalle','\n## Detalle');
  const ajustada=ajustar(original);
  const base=(await git(roots.front,['rev-parse','HEAD'])).trim();
  await ejecutar(['iniciar',key,ruta]);
  await poner(ruta,original);
  await ejecutar(['verificar',key]);
  await ejecutar(['entregar',key]);
  await ejecutar(['liberar',key]);
  const padre=await confirmar(roots,ruta,'fix: prueba ('+key+')');
  const registro=join(roots.back,'.local/arneses/coordinador',key+'.entrega.json');
  const antes=await readFile(registro);
  const reservar=['reservar-ficha',key,'12',padre,ruta];
  const pr={headRefOid:padre,baseRefName:'main',baseRefOid:base,state:'OPEN',isCrossRepository:false};
  const validar=hijo=>['validar-ficha',key,hijo];
  const informes=new Set();
  let casos=0,alProbar=()=>{}, escenario='válido';
  const simular=async (cmd,{cwd})=>{
    if(cmd[0]==='gh') {
      assert.ok(cmd.includes('12'));
      return {codigo:0,stdout:JSON.stringify(pr)};
    }
    assert.ok(cmd.includes('src/test/harness.test.ts'));
    assert.ok(cmd.some(s=>s.includes('mantiene completas todas las fichas')));
    assert.notEqual(cwd,roots.front);
    assert.equal((await git(cwd,['rev-parse','HEAD'])).trim(),hijo);
    assert.equal((await readFile(join(cwd,ruta.slice(6)),'utf8')).replaceAll('\r',''),ajustada);
    casos++;
    const archivo=cmd.find(s=>s.startsWith('--outputFile='))?.slice('--outputFile='.length);
    assert.ok(archivo && !informes.has(archivo));
    informes.add(archivo);
    await assert.rejects(access(archivo),{code:'ENOENT'});
    const resultado={success:true,numPassedTests:1,numFailedTests:0,numFailedTestSuites:0,testResults:[{
      name:join(cwd,'src/test/harness.test.ts').replaceAll('\\','/'),status:'passed',
      assertionResults:[{title:'mantiene completas todas las fichas',status:'passed'},{title:'otra',status:'skipped'}],
    }]};
    // Vitest 5.1.2 escribe un archivo. Ni un informe anterior ni uno en la consola acreditan la ejecución.
    if (escenario==='ausente') {
      await writeFile(join(cwd,'output.json'),JSON.stringify(resultado));
      return {codigo:0,stdout:JSON.stringify(resultado)};
    }
    const suite=resultado.testResults[0];
    if (escenario==='otro archivo') suite.name=join(cwd,'src/test/otro.test.ts');
    if (escenario==='otro caso') suite.assertionResults[0].title+=' adicional';
    if (escenario==='caso fallido') suite.assertionResults[0].status='failed';
    if (escenario==='fallo') resultado.success=false;
    await writeFile(archivo,escenario==='incompleto' ? '{' : JSON.stringify(resultado),{flag:'wx'});
    if (escenario==='anterior') await utimes(archivo,1,1);
    await alProbar(cwd);
    return {codigo:0,stdout:'JSON report written to '+archivo+'\n'};
  };
  await assert.rejects(ejecutar(validar(padre),simular),/reserva/i);
  pr.baseRefOid=padre;
  await assert.rejects(ejecutar(reservar,simular),/base/i);
  pr.baseRefOid=base;
  pr.headRefOid=base;
  await assert.rejects(ejecutar(reservar,simular),/publicado|punta/i);
  pr.headRefOid=padre;
  await assert.rejects(ejecutar([...reservar.slice(0,4),'front/docs/rules/otra.md'],simular),/entrega/i);
  assert.match(await ejecutar(reservar,simular),/reserv/i);
  await assert.rejects(ejecutar(['ampliar',key,ui],simular),/ficha/i);
  await assert.rejects(ejecutar(['verificar',key],simular),/ficha/i);
  await poner(ruta,ajustada);
  const hijo=await confirmar(roots,ruta,'docs: cuatro líneas');
  await assert.rejects(ejecutar(['validar-pr',key,'front',hijo]),/coincide/);
  const variante=async (texto,otro=false,p=padre)=>{
    await poner(ruta,texto);
    const rutas=[ruta.slice(6)];
    if(otro){await poner('front/otro.txt','extra');rutas.push('otro.txt');}
    await git(roots.front,['add','--',...rutas]);
    const tree=(await git(roots.front,['write-tree'])).trim();
    return (await git(roots.front,['-c','user.email=test@example.invalid','-c','user.name=Test',
      'commit-tree',tree,'-p',p,'-m','otra versión'])).trim();
  };
  await assert.rejects(ejecutar(validar(await variante(ajustada,false,base)),simular),/padre/i);
  await assert.rejects(ejecutar(validar(await variante(ajustada.replace('uno','otro'))),simular),/vacías/i);
  await assert.rejects(ejecutar(validar(await variante(ajustada.replace('uno\n\n','uno\n').replace('Listas\n','Listas\n\n'))),simular),/vacías/i);
  await assert.rejects(ejecutar(validar(await variante(ajustada,true)),simular),/ficha/i);
  assert.equal(casos,0);
  for (escenario of ['ausente','anterior','otro archivo','otro caso','caso fallido','fallo','incompleto'])
    await assert.rejects(ejecutar(validar(hijo),simular),/dirigido/i,escenario);
  escenario='válido';
  alProbar=cwd=>writeFile(join(cwd,ruta.slice(6)),'alterada');
  await assert.rejects(ejecutar(validar(hijo),simular),/árbol/i);
  alProbar=()=>{pr.headRefOid=hijo;};
  await assert.rejects(ejecutar(validar(hijo),simular),/punta|publicado/i);
  pr.headRefOid=padre;
  alProbar=()=>{};
  const informe=await ejecutar(validar(hijo),simular);
  for(const valor of [padre,hijo,(await git(roots.front,['rev-parse',hijo+'^{tree}'])).trim()]) assert.ok(informe.includes(valor));
  await ejecutar(['liberar',key]);
  assert.deepEqual(await readFile(registro),antes);
  assert.match(await ejecutar(['validar-pr',key,'front',padre]),/coincide/);
});

test('paralelo: excluye ediciones ajenas, conserva el verde y exige el contenido exacto del PR', async t => {
  const {ejecutar,poner,roots} = await entorno(t);
  const src = 'back/scripts/arneses/caso/dato.mjs';
  const spec = 'back/scripts/arneses/caso/dato.test.mjs';
  const ajeno = 'back/scripts/auditoria/medir.mjs';
  await poner(src,'export const n=1;');
  await confirmar(roots,src);
  await ejecutar(['iniciar',key,src,spec]);
  await poner(spec,"import {test} from 'node:test'; import assert from 'node:assert/strict'; import {n} from './dato.mjs'; test('valor',()=>assert.equal(n,2));");
  await poner(ajeno,'otro trabajo');
  await ejecutar(['rojo',key]);
  await poner(src,'export const n=2;');
  let veces=0, copia;
  await ejecutar(['verificar',key],async (_,opts)=>{
    veces++;
    copia = opts.cwd;
    assert.notEqual(copia,roots.back);
    await assert.rejects(access(join(copia,'scripts/auditoria/medir.mjs')),/ENOENT/);
    assert.equal(await readFile(join(copia,src.slice(5)),'utf8'),'export const n=2;');
    await confirmar(roots,ajeno);
    await poner('front/docs/design/pagina.html','ajeno');
    await confirmar(roots,'front/docs/design/pagina.html');
    return {codigo:0,stdout:'# pass 1'};
  });
  await assert.rejects(access(copia),/ENOENT/);
  await poner('back/docs/plans/otro.md','Plan');
  await confirmar(roots,'back/docs/plans/otro.md');
  await ejecutar(['entregar',key]);
  assert.equal(veces,1);
  const datos = JSON.parse(await readFile(join(roots.back,'.local/arneses/coordinador/'+key+'.entrega.json'),'utf8'));
  assert.deepEqual(Object.keys(datos.archivos.back).sort(),[src.slice(5),spec.slice(5)].sort());
  await poner('back/docs/design/captura.md','otro');
  await confirmar(roots,'back/docs/design/captura.md');
  await git(roots.back,['add','scripts/arneses/caso']);
  await git(roots.back,['-c','user.email=test@example.invalid','-c','user.name=Test','-c','commit.gpgsign=false','commit','-qm','PR']);
  const sha = (await git(roots.back,['rev-parse','HEAD'])).trim();
  assert.match(await ejecutar(['validar-pr',key,'back',sha]),/coincide/);
});

test('paralelo: la prueba .NET conserva su resultado si entran reglas y diseños ajenos', async t => {
  const {ejecutar,poner,roots} = await entorno(t);
  const interno='--interno=Reordenamiento privado sin cambios de permisos ni resultados.';
  await ejecutar(['iniciar',key,service,prueba]);
  await poner(prueba,'namespace App.UnitTests; class ReadingTests { int n; }');
  const regla = 'back/scripts/arneses/reglas/operaciones.mjs';
  await poner(regla,'// Auditoría');
  // Entra en la ruta original de Windows y supera 260 caracteres al anidar la copia.
  const captura = 'front/docs/design/'+ 'a'.repeat(Math.max(1,248-join(roots.front,'docs/design/a.png').length)) +'.png';
  await poner(captura,'captura');
  await confirmar(roots,captura);
  let build=0;
  const salida = await ejecutar(['verificar',key,interno],async (cmd,opts)=>{
    await assert.rejects(access(join(opts.cwd,regla.slice(5))),/ENOENT/);
    if (cmd.includes('build')) {
      build++;
      assert.equal(await readFile(join(opts.cwd,'..',captura),'utf8'),'captura');
      await confirmar(roots,regla);
      await poner('front/docs/design/aviso.html','Avisos');
    }
    return {codigo:0,stdout:'total: 1\nfailed: 0\nsucceeded: 1\nskipped: 0'};
  });
  assert.equal(build,1);
  assert.match(salida,/Controles ejecutados/);
  await ejecutar(['entregar',key]);
  const config = 'back/Directory.Packages.props';
  await poner(config,'<Project/>');
  await confirmar(roots,config);
  await assert.rejects(ejecutar(['entregar',key]),/Directory.Packages.props/);
});

test('convivencia: manual por área, QA y adjuntos quedan fuera de la copia y de la entrega',async t=>{
  const {ejecutar,poner,roots}=await entorno(t);
  const propia='back/docs/manual/formularios/documentos.mdx';
  const compartida='back/src/App.Infrastructure/Spreadsheets/Sheet.cs';
  const otra='back/docs/manual/identidad/avisos.mdx';
  const qa='back/docs/manual/pruebas/identidad.mdx';
  const global='back/docs/manual/pruebas/auditoria-tecnica.mdx';
  const foto='back/.codex-attachments/12345678-1234-1234-1234-123456789abc/12345678-1234-1234-1234-123456789def/123.jpg';
  const jpeg=Buffer.from([255,216,255,1,255,217]);
  const docs=[otra,qa,global];
  const portada='back/docs/manual/identidad/index.mdx';
  await poner(portada,'Identidad');
  await confirmar(roots,portada);
  const simulador='export const Simulador = () => {\n  return 1;\n}\n';
  const original=r=>(r===global ? simulador : '<CardGroup cols={2}>\n')+'Original\n';
  for (const r of docs) {
    await poner(r,original(r));
    await confirmar(roots,r);
  }
  await ejecutar(['iniciar',key,service,prueba,propia]);
  await poner(prueba,'namespace App.UnitTests; class ReadingTests { int n; }');
  await poner(otra,'<Accordion title="Pregunta">\nCambio independiente\n</Accordion>\n<CardGroup cols={2}>\n');
  const tarea='Otra tarea\n<CardGroup cols={2}>\n';
  await poner(qa,tarea);
  assert.match(await ejecutar(['revisar',key]),/2 cambios ajenos/);
  await ejecutar(['ampliar',key,compartida]);
  await poner(global,simulador+'Guía de auditoría\n');
  await poner(foto,jpeg);
  const args=['revisar',key,'--ajenos=Confirmé con documentación y soporte que son tareas independientes'];
  await assert.rejects(ejecutar(['revisar',key]),/avisos.mdx/);
  await assert.rejects(ejecutar([...args,foto]),/alcance|exacta/);
  await assert.rejects(ejecutar([...args,...docs,foto,propia]),/alcance|exacta/);
  await assert.rejects(ejecutar(['revisar',key,'--ajenos=  ',...docs,foto]),/motivo/);
  await poner(foto,'MZ');
  await assert.rejects(ejecutar([...args,...docs,foto]),/123.jpg/);
  await poner(foto,jpeg);
  await poner(global,simulador.replace('return 1','return 2')+'Guía de auditoría\n');
  await assert.rejects(ejecutar([...args,...docs,foto]),/auditoria-tecnica/);
  await poner(global,simulador+'Guía de auditoría\n');
  assert.match(await ejecutar([...args,...docs,foto]),/4 cambios ajenos/);
  const runner=async (_,opts)=>{
    await assert.rejects(access(join(opts.cwd,foto.slice(5))),/ENOENT/);
    for (const r of docs) assert.equal((await readFile(join(opts.cwd,r.slice(5)),'utf8')).replaceAll('\r',''),original(r));
    return {codigo:0,stdout:'total: 1\nfailed: 0\nsucceeded: 1\nskipped: 0'};
  };
  await ejecutar(['verificar',key],runner);
  await poner(foto,Buffer.from([255,216,255,2,255,217]));
  await assert.rejects(ejecutar(['entregar',key]),/123.jpg/);
  await poner(foto,jpeg);
  await poner(qa,tarea+'Edición posterior\n');
  await assert.rejects(ejecutar(['entregar',key]),/identidad.mdx/);
  await poner(qa,tarea);
  await git(roots.back,['add',qa.slice(5)]);
  await assert.rejects(ejecutar(['entregar',key]),/identidad.mdx/);
  await git(roots.back,['restore','--staged','--',qa.slice(5)]);
  await ejecutar(['entregar',key]);
  const entrega=JSON.parse(await readFile(join(roots.back,'.local/arneses/coordinador/'+key+'.entrega.json')));
  assert.deepEqual(Object.keys(entrega.archivos.back),[prueba.slice(5)]);
  assert.deepEqual(await readFile(join(roots.back,foto.slice(5))),jpeg);
});

test('convivencia: no se reconocen cruces, otras entregas alteradas ni archivos de código',async t=>{
  const {ejecutar,poner,roots}=await entorno(t);
  const otra='back/docs/manual/identidad/avisos.mdx';
  for (const r of [otra,'back/docs/manual/identidad/index.mdx','back/docs/manual/formularios/index.mdx',
    'back/docs/manual/formularios/otra.mdx','back/docs/manual/pruebas/formularios.mdx']) {
    await poner(r,'Antes');
    await confirmar(roots,r);
  }
  await ejecutar(['iniciar',key,service,prueba]);
  await poner(prueba,'namespace App.UnitTests; class ReadingTests { int x; }');
  const args=['revisar',key,'--ajenos=Confirmado como cambio documental independiente'];
  for (const rel of ['docs/manual/formularios/otra.mdx','docs/manual/pruebas/formularios.mdx',
    'src/Otro.cs','docs/contracts/v1.json','Directory.Build.props','appsettings.json','.codex-attachments/otro.exe']) {
    const r='back/'+rel;
    await poner(r,'No excluir');
    await assert.rejects(ejecutar([...args,r]),/alcance|exacta/);
    if (rel.startsWith('docs/manual/')) await poner(r,'Antes');
    else await rm(join(roots.back,rel));
  }
  await poner(otra,'Guía de [mi área](/manual/formularios/documentos)');
  await assert.rejects(ejecutar(['revisar',key]),/avisos.mdx/);
  await poner(otra,'Guía nueva');
  await poner('back/.local/arneses/coordinador/KAN-90002.devuelta.json',
    JSON.stringify({key:'KAN-90002',cambios:[otra],huella:'distinta'}));
  await assert.rejects(ejecutar(['revisar',key]),/avisos.mdx/);
  await assert.rejects(ejecutar([...args,otra]),/avisos.mdx/);
});

test('paralelo: un cambio compartido invalida el resultado y no queda copia', async t => {
  const {ejecutar,poner,roots} = await entorno(t);
  const interno='--interno=Prueba aislada sin cambios visibles';
  await ejecutar(['iniciar',key,service,prueba]);
  await poner(service,'class ReadingService { int x; }');
  let copia;
  await assert.rejects(ejecutar(['verificar',key,interno],async (_,opts)=>{
    if (!copia) {
      copia=opts.cwd;
      await poner('back/Directory.Build.props','<Project/>');
      await confirmar(roots,'back/Directory.Build.props');
    }
    return {codigo:0,stdout:'total: 1\nfailed: 0\nsucceeded: 1\nskipped: 0'};
  }),/Directory.Build.props/);
  await assert.rejects(access(copia),/ENOENT/);
  await assert.rejects(ejecutar(['entregar',key]),/verificar/);
});

test('paralelo: un commit sobre una ruta reservada antes de verificar frena el ticket', async t => {
  const {ejecutar,poner,roots}=await entorno(t);
  await ejecutar(['iniciar',key,service,prueba]);
  await poner(service,'class ReadingService { int cambioAjeno; }');
  await confirmar(roots,service);
  await poner(prueba,'namespace App.UnitTests; class ReadingTests {}');
  await assert.rejects(ejecutar(['revisar',key]),/ReadingService.cs/);
});

test('prepara sin tomar, reserva de a uno y protege cambios de otra sesión', async t => {
  const {ejecutar, poner} = await entorno(t);
  await poner('front/src/otro.ts','previo');
  const ficha = await ejecutar(['preparar',key]);
  assert.match(ficha, /ReadingService.cs/);
  assert.match(ficha, /docs\/plans\/plan.md/);
  await assert.rejects(ejecutar(['iniciar',key,'back/../x']),/ruta/i);
  await assert.rejects(ejecutar(['iniciar',key,'front/src/otro.ts']),/cambio/i);
  await ejecutar(['iniciar',key,service,prueba]);
  await assert.rejects(ejecutar(['iniciar',key,service]),/reserv/i);
  await assert.rejects(ejecutar(['liberar','KAN-90002']),/reserv/i);
  await assert.rejects(ejecutar(['verificar',key]),/sin cambios/i);
  await poner(service,'class A { DateTime X = DateTime.Now; }');
  await assert.rejects(ejecutar(['revisar',key]),/TimeProvider/);
  await poner(service,'class ReadingService { int x; }');
  await poner('back/src/olvido.cs','class B {}');
  await assert.rejects(ejecutar(['revisar',key]),/olvido.cs/);
  await ejecutar(['liberar',key]);
});

test('el arnés del front recibe solo la reserva y compara con HEAD, incluso con archivos nuevos', async t => {
  const {ejecutar,poner} = await entorno(t);
  await poner('front/scripts/reglas/cambio.mjs',`
    export const describir = h => h.real;
    export function revisarCambio(raiz, archivos) {
      const a = archivos.find(a=>a.ruta.endsWith("RolePage.tsx"));
      const b = archivos.find(a=>a.ruta.endsWith(".test.tsx"));
      const recorrido = archivos.find(a=>a.ruta === "scripts/test-e2e-real.test.mjs");
      const anidada = archivos.some(a=>a.ruta.endsWith("/es/enums/chats.json"));
      const base = archivos.some(a=>a.ruta === "src/test/duplicate-code-baseline.txt");
      const ficha = archivos.find(a=>a.ruta === "docs/rules/tests.md");
      if (archivos.length !== 6 || !ficha?.texto.includes("Regla") || !base || !anidada || !recorrido?.texto.includes("route") ||
          !a.diff.includes("-export const a = 2") || b.diff || !b.texto.includes("nuevo")) throw Error("Alcance incorrecto");
      return [{real:"Hallazgo en la reserva", aviso:!a.texto.includes("fetch")}];
    }
  `);
  await poner('front/src/ajeno.ts','fetch(url)');
  const recorrido = 'front/scripts/test-e2e-real.test.mjs';
  const anidada = 'front/src/modules/whatsapp/locales/es/enums/chats.json';
  const base = 'front/src/test/duplicate-code-baseline.txt';
  const ficha = 'front/docs/rules/tests.md';
  await ejecutar(['iniciar',key,ui,uiTest,recorrido,anidada,base,ficha]);
  await poner(ficha,'# Pruebas\n**Regla:** algo');
  await poner(anidada,'{}');
  await poner(base,'# base');
  await poner(recorrido,'route.fulfill({json: dato})');
  await poner(ui,'fetch(url)');
  await poner(uiTest,'// nuevo');
  await assert.rejects(ejecutar(['revisar',key]),/Hallazgo en la reserva/);
  await poner(ui,'export const a = 3;');
  assert.match(await ejecutar(['revisar',key]),/Hallazgo en la reserva/);
  await poner(recorrido,'test.only("route", fn)');
  await assert.rejects(ejecutar(['revisar',key]),/prueba omitida o exclusiva/);
});

test('Vitest suma solo los comportamientos de fuentes modificadas en la reserva, sin repetir la prueba dirigida', async t => {
  const {ejecutar,poner} = await entorno(t);
  const permisos = 'front/src/auth/usePermissions.ts';
  const cliente = 'front/src/shared/api/httpClient.ts';
  const consulta = 'front/src/shared/api/queryClient.ts';
  const directa = 'front/src/auth/usePermissions.test.ts';
  await poner('front/scripts/reglas/comportamiento.mjs',`
    export function seleccionar(rutas) {
      return rutas.filter(r => r.endsWith(".ts") && !r.endsWith(".test.ts"))
        .map(r => ({prueba:r.slice(0,-3)+".test.ts"}));
    }
  `);
  await poner('front/src/ajeno.ts','export const x = 1;');
  await ejecutar(['iniciar',key,permisos,cliente,consulta,directa]);
  await poner(permisos,'export const can = true;');
  await poner(cliente,'export const api = {};');
  await poner(directa,'test("permisos",()=>{});');
  const informe = await ejecutar(['revisar',key]);
  const pasos = informe.split('\n').filter(l=>l.includes('vitest.mjs'));
  assert.equal(pasos.length,1);
  assert.deepEqual(pasos[0].match(/src\/\S+\.test\.ts/g),[directa.slice(6),'src/shared/api/httpClient.test.ts']);
});

test('las reglas revisan solo el cambio reservado y alcanzan archivos nuevos sin agregar al índice', async t => {
  const {ejecutar, poner} = await entorno(t);
  const nuevo = 'back/src/App.Infrastructure/Nuevo.cs';
  await poner('back/src/Ajeno.cs','db.SaveChanges();');
  await ejecutar(['iniciar',key,service,prueba,nuevo]);
  await poner(service,'class A { void F() => db.IgnoreQueryFilters(["SoftDelete"]); }');
  await poner(nuevo,'db.SaveChangesAsync(ct);');
  await assert.rejects(ejecutar(['revisar',key]),/Nuevo.cs:1.*guardado/);
  await poner(nuevo,'db.Rows.ExecuteUpdateAsync(x);');
  assert.match(await ejecutar(['revisar',key]),/Aviso.*Nuevo.cs:1.*guardado/);
});

test('la revisión de una reserva reconoce una consulta nueva sobre una entidad creciente de HEAD', async t => {
  const {ejecutar, poner, roots} = await entorno(t);
  const entidad = 'back/src/App.Domain/Events/Event.cs', lector = 'back/src/App.Infrastructure/Readers/EventReader.cs';
  await poner(entidad,'public sealed class Event : Entity, IGrowsWithoutBound {}');
  await confirmar(roots,entidad);
  await ejecutar(['iniciar',key,service,prueba,lector]);
  await poner(lector,'await db.Set<Event>().ToArrayAsync(ct);');
  await assert.rejects(ejecutar(['revisar',key]),/EventReader.cs:1.*ciclo-de-vida/);
  await poner(lector,'await db.Set<Event>().Take(batch).ToArrayAsync(ct);');
  assert.doesNotMatch(await ejecutar(['revisar',key]),/ciclo-de-vida/);
});

test('una copia entre dos fuentes reservadas avisa una vez y no conserva el índice para la próxima revisión', async t => {
  const {ejecutar, poner} = await entorno(t);
  const otro = 'back/src/App.Application/Services/Forms/OtherService.cs';
  await ejecutar(['iniciar',key,service,prueba,otro]);
  const bloque = Array.from({length:25},(_,i)=>'valor += dato'+i+';').join('\n');
  await poner(service,bloque);
  await poner(otro,bloque);
  const salida = await ejecutar(['revisar',key]);
  assert.equal(salida.split(' · duplicacion · ').length,2);
  assert.match(salida,/ReadingService.cs:1 .*OtherService.cs:1/);
  await poner(otro,'class OtherService {}');
  assert.doesNotMatch(await ejecutar(['revisar',key]),/ · duplicacion · /);
});

test('el coordinador informa las tres reglas HTTP una vez y antes de ejecutar las pruebas', async t => {
  const {ejecutar, poner} = await entorno(t);
  const controller = 'back/src/App.Api/Controllers/ReadingController.cs';
  await ejecutar(['iniciar',key,controller,prueba]);
  await poner(controller, '[Authorize(Roles = "Admin")]\nif (!ModelState.IsValid)\n    return BadRequest("dato privado");');
  await assert.rejects(ejecutar(['verificar',key],assert.fail), error => {
    const lineas = error.message.split('\n');
    assert.equal(lineas.length,3);
    for (const [i,tipo] of ['permisos','validacion','result-y-errores'].entries()) {
      assert.ok(lineas.some(l=>l.includes('ReadingController.cs:'+(i+1)+' · '+tipo)), error.message);
    }
    assert.doesNotMatch(error.message,/dato privado|Admin/);
    return true;
  });
});

test('la selección ignora el nombre del proyecto y activa pruebas por operaciones del cambio', () => {
  const back = 'back/src/ArquitecturaBaseMultitenant.Application/';
  assert.deepEqual(analizar([back+'Resources/Audit.en.resx']).controles, []);
  const ruta = back+'Services/ReadingService.cs';
  assert.ok(!analizar([ruta], 'using ArquitecturaBaseMultitenant.Domain;').controles.includes('TenantScopeUsageTests'));
  assert.ok(analizar([ruta], 'rows.IgnoreQueryFilters(filtros)').controles.includes('QueryFilterBypassTests'));
  assert.ok(analizar([ruta], 'rows.ExecuteUpdateAsync(ct)').controles.includes('TransactionBoundaryTests'));
});

test('la revisión de un ticket contrasta los recursos nuevos sin agregar a Git', async t => {
  const {ejecutar,poner} = await entorno(t);
  const es = 'back/src/App.Application/Resources/Labels.resx';
  const en = es.replace('.resx','.en.resx');
  await ejecutar(['iniciar',key,es,en]);
  await poner(es,'<root><data name="Label"><value>Nombre {0}</value></data></root>');
  await assert.rejects(ejecutar(['revisar',key]),/Labels.resx:1.*textos-y-traducciones.*Labels.en.resx/);
  await poner(en,'<root><data name="Label"><value>Name {0}</value></data></root>');
  assert.doesNotMatch(await ejecutar(['revisar',key]),/Error .*textos-y-traducciones/);
});

test('un PR, un bloqueo, una copia vieja o una guía divergente impiden iniciar', async t => {
  const {ejecutar, corte, poner} = await entorno(t);
  const issue = incidencia(90001);
  await corte(preparar([issue],[pr(key)]));
  await assert.rejects(ejecutar(['iniciar',key,service]),/PR/);
  issue.fields.issuelinks = [{type:{name:'Blocks'}, inwardIssue:{key:'KAN-2'}}];
  await corte(preparar([issue],[]));
  await assert.rejects(ejecutar(['iniciar',key,service]),/KAN-2/);
  await corte({...preparar([issue],[]),fecha:'2020-01-01'});
  await assert.rejects(ejecutar(['preparar',key]),/actualiz/i);
  await corte();
  await poner('back/.claude/skills/ticket/SKILL.md','viejo');
  await assert.rejects(ejecutar(['iniciar',key,service]),/sincroniz/i);
});

test('tarjetas aisladas: conserva el primer guardado y entrega solo las dos altas en cada idioma',async t=>{
  const {ejecutar,poner,roots}=await entorno(t);
  const idiomas=['es','en'];
  const rutas=idiomas.map(i=>'src/modules/assistant/locales/'+i+'/assistant.json');
  const dialogo='front/src/modules/forms/components/FormIconDialog.test.tsx';
  const manual='back/docs/manual/asistente/acciones.mdx', imagen='back/docs/manual/asistente/img/tarjeta.jpg';
  const tarjeta='src/modules/assistant/components/AssistantActionCard.test.tsx';
  const textos={name:'Nombre',open:'Ver',applied:'Aplicada',appliedLink:'Abrir',target:'Objeto',noPermission:'Permiso',noTarget:'Falta',
    fields:{icon:'Emoji',remove:'Quitar'}};
  function contenido(firstSave,alta=false) {
    const item=()=>({...alta && {icon:{edit:textos}},otra:'original'});
    return JSON.stringify({operations:{firstSave},actionCard:{actions:{forms:item(),formcatalogs:item()}}},null,2)+'\n';
  }
  const rama='codex/kan-90001-iconos';
  const copia=join(roots.back,'.local/copias/prueba/front');
  await poner('front/'+tarjeta,'// contrato');
  for(const r of rutas) await poner('front/'+r,contenido('base'));
  await git(roots.front,['add','.']);
  const autor=['-c','user.email=test@example.invalid','-c','user.name=Test','-c','commit.gpgsign=false'];
  await git(roots.front,[...autor,'commit','-qm','Recursos']);
  const bases=[];
  for(const root of Object.values(roots)){
    await git(root,['branch','-M','main']);
    await git(root,['update-ref','refs/remotes/origin/main','HEAD']);
    bases.push((await git(root,['rev-parse','HEAD'])).trim());
  }
  await git(roots.back,['clone','-q',roots.front,copia]);
  await git(copia,['switch','-c',rama]);
  const previos=idiomas.map(i=>contenido('modelo previo '+i).replaceAll('\n','\r\n'));
  for(const [i,r] of rutas.entries()) await poner('front/'+r,previos[i]);
  await ejecutar(['iniciar',key,dialogo,manual,imagen]);
  const ampliar=['ampliar',key,'--tarjetas','prueba',rama,...bases,...previos.map(s=>huellaIndividual(Buffer.from(s)))];
  await assert.rejects(ejecutar(['ampliar',key,...rutas.map(r=>'front/'+r)]),/Cambios previos/);
  await assert.rejects(ejecutar(ampliar),/rojo/);
  await poner(dialogo,'// comportamiento');
  await ejecutar(['rojo',key],async()=>({codigo:1,stdout:'Tests  1 failed (1)\nAssertionError: expected 1 to be 2'}));
  await assert.rejects(ejecutar(ampliar.with(-1,ampliar.at(-2))),/huella/i);
  await assert.rejects(ejecutar(ampliar.with(6,bases[0])),/base/i);
  const ajena=previos[0].replace('original','ajena');
  await poner('front/'+rutas[0],ajena);
  await assert.rejects(ejecutar(ampliar.with(-2,huellaIndividual(Buffer.from(ajena)))),/firstSave/);
  await poner('front/'+rutas[0],previos[0]);
  assert.match(await ejecutar(ampliar),/ampliada/);
  await assert.rejects(ejecutar(ampliar),/reserva previa/i);
  await poner(manual,'## Paso a paso\nRevisá el cambio de marca.\n<img src="/manual/asistente/img/tarjeta.jpg" alt="Cambio" />\n## Para probar\nConfirmá el resultado de la tarjeta.');
  await poner(imagen,Buffer.from([255,216,255,1,255,217]));
  const propuesto=contenido('base',true);
  const preparar=async (r,valor)=>{
    await writeFile(join(copia,r),valor);
    await git(copia,['add','--',r]);
  };
  const revisar=()=>ejecutar(['revisar',key]);
  await preparar(rutas[1],propuesto);
  await assert.rejects(revisar(),/tarjeta|alta/i);
  await preparar(rutas[0],propuesto);
  assert.match(await revisar(),/AssistantActionCard.test.tsx/);
  for(const ruta of rutas) {
    for(const id of ['forms','formcatalogs']) {
      for(const cambio of ['falta','extra']) {
        const datos=JSON.parse(propuesto);
        const edit=datos.actionCard.actions[id].icon.edit;
        if(cambio==='falta') delete edit.appliedLink;
        else edit.otra='Ajena';
        await preparar(ruta,JSON.stringify(datos,null,2)+'\n');
        await assert.rejects(revisar(),/dos altas de tarjetas/,[ruta,id,cambio].join(' '));
      }
    }
    await preparar(ruta,propuesto);
  }
  for(const invalido of [contenido('modelo previo es',true),propuesto.replace('original','ajena'),
    propuesto.replace('"name":','"name": "duplicada", "name":'),propuesto.replace('"remove":','"otro":')]){
    await preparar(rutas[0],invalido);
    await assert.rejects(revisar(),/tarjeta|alta/i);
  }
  await preparar(rutas[0],propuesto);
  await writeFile(join(copia,rutas[0]),contenido('otro modelo',true));
  await assert.rejects(revisar(),/índice/);
  await writeFile(join(copia,rutas[0]),propuesto);
  let vitest=false;
  await ejecutar(['verificar',key],async(cmd,{cwd})=>{
    if(cmd.includes(tarjeta)){
      vitest=true;
      for(const r of rutas) assert.equal((await readFile(join(cwd,r),'utf8')).replaceAll('\r\n','\n'),propuesto);
    }
    return {codigo:0,stdout:'Tests  2 passed (2)\n# pass 1'};
  });
  assert.ok(vitest);
  await poner('front/'+rutas[0],contenido('otro modelo'));
  await assert.rejects(ejecutar(['entregar',key]),/huella/i);
  await poner('front/'+rutas[0],previos[0]);
  await preparar(rutas[0],propuesto.replace('Emoji','Diferente'));
  await assert.rejects(ejecutar(['entregar',key]),/verificar|huella/i);
  await preparar(rutas[0],propuesto);
  await ejecutar(['entregar',key]);
  await git(roots.back,['add',manual.slice(5),imagen.slice(5)]);
  await git(roots.back,[...autor,'commit','-qm','Manual']);
  const docs=(await git(roots.back,['rev-parse','HEAD'])).trim();
  await poner('back/.local/copias/prueba/'+dialogo,'// comportamiento');
  await git(copia,['add',dialogo.slice(6)]);
  async function validar(){
    const arbol=(await git(copia,['write-tree'])).trim();
    const hijo=(await git(copia,[...autor,'commit-tree',arbol,'-p',bases[1],'-m','Manual-QA: '+docs])).trim();
    await git(roots.front,['fetch','-q',copia,hijo]);
    return ejecutar(['validar-pr',key,'front',hijo]);
  }
  assert.match(await validar(),/coincide/);
  await git(copia,['update-index','--chmod=+x',rutas[0]]);
  await assert.rejects(validar(),/Modo/);
  await git(copia,['update-index','--chmod=-x',rutas[0]]);
  await preparar(rutas[0],contenido('modelo previo es',true));
  await assert.rejects(validar(),/coincide/);
  for(const [i,r] of rutas.entries()) assert.equal(await readFile(join(roots.front,r),'utf8'),previos[i]);
});

test('un ticket de front verifica en su copia con cupo de prueba dirigida', async t => {
  const { ejecutar, poner, roots } = await entorno(t);
  const guia = 'back/docs/manual/organizacion/roles.mdx';
  const imagen = 'back/docs/manual/organizacion/img/roles.jpg';
  await ejecutar(['iniciar',key,ui,uiTest,guia,imagen]);
  await poner(ui,'export const a = 3;');
  await poner(uiTest,'test("a",()=>{});');
  await poner(guia,'## Paso a paso\nGuardá el nuevo rol.\n<img src="/manual/organizacion/img/roles.jpg" alt="Roles" />\n## Para probar\nComprobá los permisos del rol.');
  await poner(imagen,Buffer.from([255,216,255,1,255,217]));
  const tipos = new Set();
  await ejecutar(['verificar',key],async () => {
    tipos.add(estadoFila(roots.back)[0]?.tipo);
    return {codigo:0, stdout:'Tests  2 passed (2)\n# pass 1'};
  });
  assert.deepEqual([...tipos],['rapida']);
  assert.deepEqual(estadoFila(roots.back),[]);
});

test('verifica los dos repos, exige pruebas y corta si una falla o no ejecuta casos', async t => {
  const {ejecutar, poner, roots} = await entorno(t);
  const guia = 'back/docs/manual/organizacion/roles.mdx';
  const forms = 'back/docs/manual/formularios/respuestas.mdx';
  const imagen = 'back/docs/manual/organizacion/img/roles.jpg';
  await ejecutar(['iniciar',key,service,prueba,ui,uiTest,guia,forms,imagen]);
  await poner(service,'class ReadingService { int x; }');
  await poner(ui,'export const a = 3;');
  await assert.rejects(ejecutar(['verificar',key], async()=>({codigo:0,stdout:''})),/prueba/i);
  await poner(uiTest,'test("a",()=>{});');
  await poner(prueba,'namespace App.UnitTests; class ReadingTests { public void Test() {} }');
  await assert.rejects(ejecutar(['verificar',key],async()=>{throw Error('No debe correr todavía');}),/manual/);
  await poner(forms,'## Paso a paso\nFiltrá las respuestas.\n## Para probar\nVerificá que se respete el filtro.');
  await poner(guia,'## Paso a paso\nGuardá el nuevo rol.\n<img src="/manual/organizacion/img/roles.jpg" alt="Roles" />\n## Para probar\nComprobá los permisos del rol.');
  await poner(imagen,Buffer.from([255,216,255,1,255,217]));
  await assert.rejects(ejecutar(['verificar',key], async()=>({codigo:0,stdout:''})),/casos/i);
  await assert.rejects(ejecutar(['verificar',key], async()=>({codigo:1,stdout:'fallo'})),/fall/i);
  const corridas = [];
  const salida = await ejecutar(['verificar',key],async (cmd) => {
    assert.equal(estadoFila(roots.back)[0]?.tipo,'pesada');
    corridas.push(cmd.join(' '));
    return {codigo:0, stdout:'total: 2\nfailed: 0\nsucceeded: 2\nskipped: 0\nTests  2 passed (2)\n# pass 1'};
  });
  assert.match(salida,/verificados/i);
  assert.match(corridas.join(' '),/App.UnitTests.ReadingTests/);
  for (const s of ['dotnet build','tsc','oxlint','vitest']) assert.ok(corridas.some(c=>c.includes(s)));
});

test('elige fichas y controles por capa, tema y contenido del cambio', () => {
  const r = analizar(['back/src/X.Api/Controllers/Forms/OrdersController.cs',ui],
    'ExecuteInTransactionAsync Redis IQueuedMessageConsumer ITenantScope');
  for (const tema of ['guardado','cache','trabajos-de-fondo','multitenancy','api-http','pantallas-y-ui'])
    assert.ok(r.lecturas.some(p=>p.endsWith('/'+tema+'.md')),tema);
  assert.ok(r.controles.includes('AccessDeclarationTests'));
  assert.ok(r.lecturas.some(p=>p.endsWith('formularios.md')));
  assert.ok(r.lecturas.some(p=>p.includes('0060-')));
});

test('una comprobación dirigida de Node funciona sin Jira ni proveedor', async t => {
  const {ejecutar, poner} = await entorno(t);
  const rutas = ['back/scripts/demo.mjs','back/scripts/demo.test.mjs'];
  await ejecutar(['iniciar',key,...rutas]);
  await poner(rutas[0],'export const dato = 1;');
  await poner(rutas[1],"import {test} from 'node:test'; import {dato} from './demo.mjs'; test('valor',()=>{if (dato!==1) throw Error()});");
  assert.match(await ejecutar(['verificar',key]),/verificados/i);
});

test('la reserva revisa la configuración sin revelar valores y avisa por una salida nueva',async t=>{
  const {ejecutar,poner} = await entorno(t);
  const config = 'back/src/App.Api/appsettings.json', registro = 'back/docs/evidencias/salida.json';
  await ejecutar(['iniciar',key,config,registro]);
  await poner(config,'{"Db":"Host=x;Password=privado;Include Error Detail=true"}');
  await poner(registro,'{}');
  await assert.rejects(ejecutar(['revisar',key]),e=>{
    assert.match(e.message,/appsettings.json:1 · logs/);
    assert.doesNotMatch(e.message,/privado/);
    return true;
  });
  await poner(config,'{"Db":"Host=x;Include Error Detail=false"}');
  assert.match(await ejecutar(['revisar',key]),/Aviso.*salida.json:1 · documentacion/);
});

test('un ticket usa las reglas de pruebas y documentación una sola vez, sin exigir corregir deuda de otro párrafo',async t=>{
  const {ejecutar,poner}=await entorno(t);
  const plan='back/docs/plans/plan.md';
  await ejecutar(['iniciar',key,prueba,plan]);
  await poner(prueba,'[Fact(\n Skip = "privado")]\npublic void Run() {}');
  await poner(plan,'# Plan\n**Estado:** borrador');
  await assert.rejects(ejecutar(['revisar',key]),e=>{
    assert.match(e.message,/ReadingTests.cs:2 · tests ·/);
    assert.match(e.message,/plan.md:2 · documentacion ·/);
    assert.doesNotMatch(e.message,/privado/);
    return true;
  });
  await poner(prueba,'namespace App.UnitTests;\npublic class ReadingTests { [Fact] public void Run() {} }');
  await poner(plan,'Resolver KAN-90001 dentro de E1.\nUna aclaración');
  assert.match(await ejecutar(['revisar',key]),/Solo revisión estática/);
});

test('un cambio exclusivamente documental verifica enlaces y anclas sin pedir código ficticio',async t=>{
  const {ejecutar,poner}=await entorno(t);
  const ruta='back/docs/guia.md';
  await ejecutar(['iniciar',key,ruta]);
  await poner(ruta,'# Guía\n[Sección](#ausente)');
  await assert.rejects(ejecutar(['verificar',key]),/enlace/i);
  await poner(ruta,'# Guía\n[Sección](#guía)');
  await ejecutar(['verificar',key]);
  assert.match(await ejecutar(['entregar',key]),/Entrega comprobada/);
});

test('permite ampliar antes de editar y evita colisiones que faltan en la descripción', async t => {
  const {ejecutar,poner,corte} = await entorno(t);
  const issue = incidencia(90001);
  await corte(preparar([issue,incidencia(90002,'3',['RolePage.tsx'])],[]));
  await assert.rejects(ejecutar(['iniciar',key,ui]), /KAN-90002/);
  await ejecutar(['iniciar',key,service]);
  await assert.rejects(ejecutar(['ampliar',key,ui]), /KAN-90002/);
  await poner(service,'class ReadingService { public void Run(){} }');
  await ejecutar(['ampliar',key,prueba]);
  assert.match(await ejecutar(['revisar',key]), /Solo revisión estática/);
  await poner(uiTest,'test("tarde",()=>{});');
  await assert.rejects(ejecutar(['ampliar',key,uiTest]),/cambio/i);
});

test('la sincronización repara ambas guías y vuelve a detectar desvíos', async t => {
  const {ejecutar, poner} = await entorno(t);
  await poner('back/.claude/skills/ticket/SKILL.md','viejo');
  await ejecutar(['sincronizar']);
  await ejecutar(['preparar',key]);
  await poner('back/.claude/skills/pr/SKILL.md','copia desfasada');
  await assert.rejects(ejecutar(['preparar',key]),/sincroniz/i);
  await ejecutar(['sincronizar']);
  await poner('back/.claude/skills/ticket/estandar.md','otra versión');
  await assert.rejects(ejecutar(['preparar',key]),/sincroniz/i);
});

test('no declara verificado un archivo que cambia durante una prueba', async t => {
  const {ejecutar, poner} = await entorno(t);
  const rutas = ['back/scripts/demo.mjs','back/scripts/demo.test.mjs'];
  await ejecutar(['iniciar',key,...rutas]);
  await poner(rutas[0],'export const dato = 1;');
  await poner(rutas[1],"test('demo',()=>{});");
  await assert.rejects(ejecutar(['verificar',key],async () => {
    await poner(rutas[0],'export const dato = 2;');
    return {codigo:0,stdout:'# pass 1'};
  }),/Cambió el código/);
});

test('devolución: rechaza PR, cambios preparados, homónimos ajenos y commits en las mismas rutas',async t=>{
  const {roots,ejecutar,poner,corte} = await entorno(t);
  const ruta='back/docs/guia.md';
  await corte(preparar([incidencia(90001,'10000',['guia.md'])],[]));
  await ejecutar(['iniciar',key,ruta]);
  await poner(ruta,'# Revisión\n');
  await ejecutar(['verificar',key]);
  await ejecutar(['entregar',key]);
  await ejecutar(['liberar',key]);
  await ejecutar(['revision',key,'1','1']);
  const args=['iniciar',key,'--devolucion=1'];
  await assert.rejects(ejecutar([...args,service]),/adicionales/);
  await corte(preparar([incidencia(90001)],[pr(key)]));
  await assert.rejects(ejecutar(args),/PR abierto/);
  await corte(preparar([incidencia(90001,'10000',['guia.md'])],[]));
  await poner('front/guia.md','de otra sesión');
  await assert.rejects(ejecutar(args),/No iniciar.*guia.md/);
  await git(roots.back,['add','docs/guia.md']);
  await assert.rejects(ejecutar(args),/índice/);
  await confirmar(roots,ruta);
  await poner(ruta,'nuevo contenido');
  await assert.rejects(ejecutar(args),/base no coincide/);
  await ejecutar(['revision',key,'1','0']);
  await assert.rejects(ejecutar(args),/devolución/);
});

test('devolución: solo retoma el contenido revisado, exige rojo nuevo sobre él y entrega el arreglo completo',async t=>{
  const {roots,ejecutar,poner} = await entorno(t);
  const src='back/scripts/arneses/dato.mjs', spec='back/scripts/arneses/dato.test.mjs';
  const prueba=n=>"import {test} from 'node:test'; import assert from 'node:assert/strict'; import {n} from './dato.mjs'; test('dato',()=>assert.equal(n,"+n+"));";
  const retomar=['iniciar',key,'--devolucion=1'];
  await poner(src,'export const n=1;');
  const sha=await confirmar(roots,src,'Arreglo parcial ('+key+')');
  const commit='back/'+sha.slice(0,10);
  await ejecutar(['iniciar',key,'--retomar='+commit,'--motivo=Falta comprobar la segunda lectura',src,spec]);
  await poner(spec,prueba(2));
  await ejecutar(['rojo',key]);
  await poner(src,'export const n=2;');
  await ejecutar(['verificar',key]);
  await ejecutar(['entregar',key]);
  await ejecutar(['liberar',key]);
  await assert.rejects(ejecutar(retomar),/devolución/i);
  await ejecutar(['revision',key,'1','2']);
  await alejar(roots.back);
  await assert.rejects(ejecutar(['iniciar',key,src,spec]),/previos/);
  await assert.rejects(ejecutar(['iniciar',key,'--devolucion=2']),/devolución/i);
  await poner(src,'export const n=8;');
  await assert.rejects(ejecutar(retomar),/cambi|coincid/i);
  await poner(src,'export const n=2;');
  await poner('back/src/ajeno.cs','en curso');
  assert.match(await ejecutar(['preparar',key,'--devolucion=1']),/Consulta sin reserva/);
  await ejecutar(retomar);
  await assert.rejects(ejecutar(retomar),/Reserva local/);
  await assert.rejects(ejecutar(['entregar',key]),/verific/i);
  await assert.rejects(ejecutar(['rojo',key]),/prueba nueva|prueba.*modificada/i);
  await assert.rejects(ejecutar(['verificar',key]),/nuevo rojo/);
  await poner(spec,prueba(3));
  await poner(src,'export const n=4;');
  await assert.rejects(ejecutar(['rojo',key]),/antes de tocar/i);
  await poner(src,'export const n=2;');
  await ejecutar(['rojo',key]);
  await poner(src,'export const n=3;');
  await ejecutar(['verificar',key]);
  await ejecutar(['entregar',key]);
  const dir=join(roots.back,'.local/arneses/coordinador');
  const entrega=JSON.parse(await readFile(join(dir,key+'.entrega.json'),'utf8'));
  assert.deepEqual(Object.keys(entrega.archivos.back).sort(),[src.slice(5),spec.slice(5)].sort());
  assert.equal(entrega.reanudacion.commit,commit);
  await alejar(roots.back,'Otra corrección '+key);
  await assert.rejects(ejecutar(['entregar',key]),/mención/);
  assert.equal(await readFile(join(roots.back,'src/ajeno.cs'),'utf8'),'en curso');
  await ejecutar(['liberar',key]);
  await assert.rejects(ejecutar(retomar),/devolución/i);
});

test('un error exige rojo real y verde sobre la misma prueba, luego comprueba el commit del PR', async t => {
  const {ejecutar,poner,roots} = await entorno(t);
  const src = 'back/scripts/arneses/ejemplo.mjs';
  const spec = 'back/scripts/arneses/ejemplo.test.mjs';
  const testReal = "import {test} from 'node:test'; import assert from 'node:assert/strict'; import {n} from './ejemplo.mjs'; test('valor',()=>assert.equal(n,2));";
  await poner(src,'export const n=1;');
  await git(roots.back,['add','scripts']);
  const commit = () => git(roots.back,['-c','user.email=test@example.invalid','-c','user.name=Test','-c','commit.gpgsign=false','commit','-qm','Caso']);
  await commit();
  await ejecutar(['iniciar',key,src,spec]);
  await poner(spec,testReal);
  await assert.rejects(ejecutar(['rojo',key],async()=>({codigo:1,stdout:'module not found'})),/aserción/);
  await ejecutar(['rojo',key]);
  // El rojo sigue acreditando el fallo en su corte. La verificación se hace sobre el nuevo.
  const ajena = 'back/src/Infrastructure/Caching/SharedCache.cs';
  await poner(ajena,'class SharedCache {}');
  await confirmar(roots,ajena);
  await poner(src,'export const n=2;');
  await assert.rejects(ejecutar(['entregar',key]),/verific/i);
  await poner(spec,testReal+'\n// cambio');
  await ejecutar(['verificar',key]);
  await assert.rejects(ejecutar(['entregar',key]),/rojo/i);
  await poner(spec,testReal);
  await ejecutar(['verificar',key]);
  await poner(src,'export const n=3;');
  await assert.rejects(ejecutar(['entregar',key]),/verific/i);
  await poner(src,'export const n=2;');
  assert.match(await ejecutar(['entregar',key]),/Entrega comprobada/);
  await ejecutar(['liberar',key]);
  await git(roots.back,['add','scripts']);
  await commit();
  const sha = (await git(roots.back,['rev-parse','HEAD'])).trim();
  assert.match(await ejecutar(['validar-pr',key,'back',sha]),/coincide/);
  await poner('back/extra.md','Ajeno');
  await git(roots.back,['add','extra.md']);
  await commit();
  const otro = (await git(roots.back,['rev-parse','HEAD'])).trim();
  await assert.rejects(ejecutar(['validar-pr',key,'back',otro]),/coincide/);
  const resumen = await ejecutar(['metricas']);
  assert.match(resumen,/KAN-90001/);
  assert.match(resumen,/sin dato/);
  await ejecutar(['revision',key,'1','2']);
  await assert.rejects(ejecutar(['validar-pr',key,'back',sha]),/Falta la entrega/);
});

test('el recorrido de Node del front demuestra el fallo y exige una prueba del mismo repo', async t => {
  const {ejecutar,poner,roots} = await entorno(t);
  const src = 'front/scripts/recorrido-usuario.mjs';
  const spec = 'front/scripts/recorrido-usuario.test.mjs';
  await poner(src,"export const salida = 'Más';");
  await git(roots.front,['add','scripts']);
  await git(roots.front,['-c','user.email=test@example.invalid','-c','user.name=Test','-c','commit.gpgsign=false','commit','-qm','Recorrido']);
  await ejecutar(['iniciar',key,src,spec]);
  await poner(spec,`import {test} from 'node:test';
    import assert from 'node:assert/strict';
    import {salida} from './recorrido-usuario.mjs';
    test('volver al listado',()=>assert.equal(salida,'Catálogos'));`);
  await ejecutar(['rojo',key]);
  await poner(src,"export const salida = 'Catálogos';");
  await ejecutar(['verificar',key]);
  assert.match(await ejecutar(['entregar',key]),/Entrega comprobada/);
  assert.throws(()=>exigirRegresion([src,'back/scripts/arneses/otro.test.mjs'],null,'',false),/prueba permanente/);
});

test('rechaza excepciones y errores de preparación en los tres ejecutores',()=>{
  const casos = [
    ['web',1,'Tests  1 failed (1)\nAssertionError: expected 1 to be 2'],
    ['net',2,'failed Sim.Tests.Caso (4ms)\nAssert.Equal() Failure\ntotal: 1\nfailed: 1\nsucceeded: 0\nskipped: 0'],
    ['node',1,"not ok 1 - prueba\n  code: 'ERR_ASSERTION'\n# fail 1"],
  ];
  for (const [tipo,codigo,stdout] of casos) {
    exigirRojo(tipo,{codigo,stdout});
    assert.throws(()=>exigirRojo(tipo,{codigo,stdout:stdout.replace(/AssertionError|Assert.Equal|ERR_ASSERTION/,'IOError')}));
    assert.throws(()=>exigirRojo(tipo,{codigo,stdout,cortado:true}));
  }
});

test('mide reintentos, tiempo, devoluciones y sesiones sin duplicar consumo ni inferir tarifas',()=>{
  const datos = consumo('claude','sesion1',JSON.stringify({usage:{input_tokens:7,output_tokens:2,cache_read_input_tokens:1},total_cost_usd:0.2}));
  const segundo = consumo('codex','sesion2',JSON.stringify({usage:{input_tokens:6,output_tokens:2}}));
  const eventos = [
    {tipo:'inicio',fecha:1000},{tipo:'verificar',ms:2000,ok:false},{tipo:'verificar',ms:3000,ok:true},
    {tipo:'entrega',fecha:61000},{tipo:'liberar',fecha:62000},
    {tipo:'revision',vuelta:1,hallazgos:3},{tipo:'revision',vuelta:1,hallazgos:2},
    {tipo:'consumo',...datos},{tipo:'consumo',...datos}
  ].map(e=>({...e,key}));
  assert.ok(resumir(eventos).includes('1.0 | 0 | 1 | 2 | 1 | 5.0 | 2 | 1 | 10 | 0.2000'));
  assert.match(resumir(eventos),/1 con devoluciones de 1 revisados/);
  assert.ok(resumir([...eventos,{key,tipo:'consumo',...segundo}]).includes('18 | sin dato'));
  assert.throws(()=>consumo('manual','sesion3','{"tokensEntrada":2,"tokensSalida":-3}'));
  assert.throws(()=>consumo('claude','sesion4','{}'));
});

test('verificar otra vez y fallar invalida el verde previo y un error sin rojo no se entrega',async t=>{
  const {ejecutar,poner} = await entorno(t);
  await ejecutar(['iniciar',key,service,prueba]);
  await poner(service,'class ReadingService { int n; }');
  await assert.rejects(ejecutar(['rojo',key]),/antes/i);
  const interno = '--interno=Reordenamiento privado sin cambios de permisos ni de resultados.';
  await ejecutar(['verificar',key,interno],async()=>({codigo:0,stdout:'total: 1\nfailed: 0\nsucceeded: 1\nskipped: 0'}));
  await assert.rejects(ejecutar(['entregar',key]),/rojo/i);
  await assert.rejects(ejecutar(['verificar',key,interno],async()=>({codigo:1})),/Falló/);
  await assert.rejects(ejecutar(['entregar',key]),/verific/i);
});

const otra = 'KAN-90002';
const dato = 'back/scripts/arneses/caso/dato.test.mjs';
const otro = 'back/scripts/arneses/otro/otro.test.mjs';
const corteDoble = () => preparar([incidencia(90001,'10000',['ReadingService.cs']),incidencia(90002,'10000',['RolePage.tsx'])],[]);

test('reservas: planifica sin escribir, detecta nombres inciertos, dependencias y rutas aunque no estén editadas', async t=>{
  const {corte,ejecutar,roots}=await entorno(t);
  const datos=corteDoble();
  datos.tickets.push(...preparar([incidencia(90003),incidencia(90004,'10000',['ReadingService.cs']),
    incidencia(90005,'10000',['Borrado.cs'])],[]).tickets);
  await corte(datos);
  const plan=await ejecutar(['paralelos']);
  assert.match(plan,/Grupo 1 · KAN-90001, KAN-90002/);
  assert.match(plan,/Grupo 2 · KAN-90004/);
  assert.match(plan,/KAN-90003 .*sin rutas/i);
  assert.match(plan,/KAN-90005 .*Borrado.cs/i);
  await ejecutar(['iniciar',key,service,prueba]);
  assert.match(await ejecutar(['preparar',otra,prueba]),/No iniciar .*KAN-90001.*ReadingTests/);
  await assert.rejects(ejecutar(['iniciar',otra,prueba.toUpperCase().replace('BACK','back')]),/KAN-90001/);
  await assert.rejects(ejecutar(['iniciar',otra,'back/src/App.Api/Contracts/Foo.cs']),/compartid/);
  await assert.rejects(ejecutar(['iniciar',otra,'back/src/App.Infrastructure/Migrations/Next.cs']),/compartid/);
  await assert.rejects(ejecutar(['iniciar',otra,'back/Directory.Build.props']),/compartid/);
  await assert.rejects(ejecutar(['iniciar','KAN-90004',otro]),/KAN-90001/);
  datos.tickets[0].bloqueos=[otra];
  await corte(datos);
  await assert.rejects(ejecutar(['iniciar',otra,ui]),/KAN-90001/);
  await corte(corteDoble());
  await ejecutar(['iniciar',otra,ui,'back/tests/App.IntegrationTests/Contracts/GrowingTableIndexPlanTests.cs']);
  await assert.rejects(ejecutar(['ampliar',otra,prueba]),/KAN-90001/);
  await ejecutar(['liberar',otra]);
  await assert.rejects(ejecutar(['iniciar',key,service]),/Reserva local/);
  await ejecutar(['liberar',key]);
  await access(join(roots.back,'.local/arneses/coordinador/entrada.json'));
});

test('reservas: serializa inicios simultáneos y ampliaciones sin ocupar la fila de pruebas',async t=>{
  const {corte,ejecutar}=await entorno(t);
  await corte(corteDoble());
  const carrera=async (accion,ruta)=>{
    const r=await Promise.allSettled([key,otra].map(k=>ejecutar([accion,k,ruta])));
    assert.equal(r.filter(x=>x.status==='fulfilled').length,1);
    const i=r.findIndex(x=>x.status==='rejected');
    assert.match(r[i].reason.message,/KAN-9000[12]/);
    return [key,otra][i];
  };
  const libre=await carrera('iniciar',dato);
  await ejecutar(['iniciar',libre,otro]);
  await carrera('ampliar',prueba);
});

test('reservas: convive con activo.json, aísla dos pruebas del mismo repo y conserva la entrega del vecino',async t=>{
  const {corte,poner,ejecutar,roots}=await entorno(t);
  const datos=corteDoble();
  for(const x of datos.tickets)x.error=false;
  await corte(datos);
  const dir=join(roots.back,'.local/arneses/coordinador');
  await poner('back/.local/arneses/coordinador/activo.json',JSON.stringify({key,rutas:[dato],previas:[]}));
  await poner(dato,'// primer caso');
  const ok={codigo:0,stdout:'# pass 1'};
  await ejecutar(['verificar',key],async (_,opts)=>{
    await ejecutar(['iniciar',otra,otro]);
    await poner(otro,'// segundo caso');
    await assert.rejects(access(join(opts.cwd,otro.slice(5))),/ENOENT/);
    await ejecutar(['verificar',otra],async (_,b)=>{
      await assert.rejects(access(join(b.cwd,dato.slice(5))),/ENOENT/);
      return ok;
    });
    await ejecutar(['entregar',otra]);
    await ejecutar(['liberar',otra]);
    return ok;
  });
  await ejecutar(['entregar',key]);
  for(const [k,r] of [[key,dato],[otra,otro]]){
    const e=JSON.parse(await readFile(join(dir,k+'.entrega.json'),'utf8'));
    assert.deepEqual(Object.keys(e.archivos.back),[r.slice(5)]);
  }
  await poner(otro,'// edición sin dueño');
  await assert.rejects(ejecutar(['entregar',key]),/otro.test.mjs/);
  await ejecutar(['liberar',key]);
});

test('reservas: entregar sobre la base probada conserva el corte y no acredita un PR sobre código nuevo',async t=>{
  const {ejecutar,poner,roots}=await entorno(t);
  await ejecutar(['iniciar',key,prueba]);
  await poner(prueba,'namespace App.UnitTests; class ReadingTests { int n; }');
  const base=(await git(roots.back,['rev-parse','HEAD'])).trim();
  await ejecutar(['verificar',key],async ()=>({codigo:0,stdout:'total: 1\nfailed: 0\nsucceeded: 1\nskipped: 0'}));
  const ajena='back/src/App.Infrastructure/Caching/SharedCache.cs';
  await poner(ajena,'class SharedCache {}');
  await confirmar(roots,ajena);
  await assert.rejects(ejecutar(['entregar',key]),/SharedCache/);
  const entregar=()=>ejecutar(['entregar',key,'--base-verificada']);
  assert.match(await entregar(),new RegExp(base));
  const entrega=JSON.parse(await readFile(join(roots.back,'.local/arneses/coordinador/'+key+'.entrega.json'),'utf8'));
  assert.equal(entrega.verde.bases.back,base);
  await poner('back/Directory.Build.props','<Project/>');
  await confirmar(roots,'back/Directory.Build.props');
  await assert.rejects(entregar(),/Directory.Build.props/);
  await confirmar(roots,prueba);
  const sha=(await git(roots.back,['rev-parse','HEAD'])).trim();
  await assert.rejects(ejecutar(['validar-pr',key,'back',sha]),/SharedCache/);
  await assert.rejects(entregar(),/ReadingTests/);
});
