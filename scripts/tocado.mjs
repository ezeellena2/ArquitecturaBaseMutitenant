#!/usr/bin/env node
/**
 * Prueba en la PC solo lo que tocaste, antes de subir. GitHub corre después eso y algo más, en paralelo y en unos diez minutos.
 * Todo entero corre de noche y al cerrar un grupo de PR, nunca en la PC.
 *
 *   node scripts/tocado.mjs                 lo que cambió respecto de origin/main, con y sin commit
 *   node scripts/tocado.mjs --plan          dice qué correría, sin correr nada
 *   node scripts/tocado.mjs --base <rev>    compara contra otra revisión
 *
 * A la vez: reglas del cambio, formato de los .cs tocados y pruebas de los scripts tocados, mientras compila. Después,
 * también a la vez: unitarias, arquitectura y las clases de integración más cercanas al cambio, hasta unos dos minutos.
 * Pide solo su turno en la fila de pruebas. Sale 0 si pasó todo y 1 si algo falló; los registros quedan en .local/tocado/.
 */
import { spawn, spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { availableParallelism } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { conCandado, raizDe } from './arneses/carril.mjs';
import { copiaDe, estadoFila } from './arneses/fila.mjs';
import { fallosDeTests, informe } from './arneses/verificar.mjs';
import { baseDe, cambiosDesde, fotoDe, git } from './tocado/cambios.mjs';
import { PREFIJO, leerClases } from './tocado/clases.mjs';
import { MEDICION, armarPartes } from './tocado/partes.mjs';
import { paraLaPc, paraSubir, seleccionar } from './tocado/seleccion.mjs';

const SOLUCION = 'ArquitecturaBaseMultitenant.slnx';
const CONTRATOS = [
  'docs/contracts/openapi.json',
  'docs/contracts/assistant-actions.json',
  'docs/contracts/assistant-screens.json',
  'docs/contracts/assistant-capabilities.json',
];
const proyecto = (nombre) => `tests/ArquitecturaBaseMultitenant.${nombre}/ArquitecturaBaseMultitenant.${nombre}.csproj`;
// La arquitectura y la integración corren a la vez: entre las dos no piden más hilos que los que hay. Con más, vencen
// esperas de pruebas sanas.
const hilos = (tope) => ['--max-threads', String(Math.max(4, Math.min(tope, Math.floor(availableParallelism() / 2))))];
const prueba = (nombre, filtros = []) => ['dotnet', 'test', '--project', proyecto(nombre), '--no-build', ...(filtros.length ? ['--', ...filtros] : [])];

const deIntegracion = (clases) => prueba('Api.IntegrationTests', [...hilos(12), '--filter-class', ...clases]);

/** Las pruebas de los scripts tocados: las de su carpeta. Las del coordinador tardan minutos y no corren por otra cosa. */
export function pruebasDeScripts(rutas, hay) {
  const patrones = new Set();
  for (const ruta of rutas) {
    const arnes = /^scripts\/arneses\/(?:([^/]+)\/)?/.exec(ruta);
    if (arnes) patrones.add(arnes[1] === 'comun' ? 'scripts/arneses/**/*.test.mjs' : `scripts/arneses/${arnes[1] ? `${arnes[1]}/**/` : ''}*.test.mjs`);
    // El índice de instrucciones y las skills los revisa arnes.test.mjs. Los planes tienen sus detectores.
    if (ruta === 'AGENTS.md' || /^\.(?:agents|claude)\//.test(ruta)) patrones.add('scripts/arneses/arnes.test.mjs');
    if (ruta.startsWith('docs/plans/')) patrones.add('scripts/arneses/alinear-etapas/**/*.test.mjs');
    if (/^(?:scripts\/tocado|\.github\/workflows\/|src\/|tests\/)/.test(ruta)) patrones.add('scripts/tocado/*.test.mjs');
    if (ruta.startsWith('.github/bot/')) patrones.add('.github/bot/tests/*.test.mjs');
    // Las que usan paquetes de npm propios, sin instalarlos, quedan para GitHub.
    const suelta = /^scripts\/(?!arneses|tocado)([^/]+)\//.exec(ruta)?.[1];
    if (suelta && hay(suelta)) patrones.add(`scripts/${suelta}/*.test.mjs`);
  }
  return [...patrones];
}

/** Qué corre, en dos tandas: lo que no necesita compilar va junto con la compilación. */
export function planDe({ cambios, base, foto, clases, deDocumentos, scripts }) {
  const antes = [{ nombre: 'Reglas del cambio', comando: ['node', 'scripts/arneses/reglas/cambio.mjs', '--desde', base, '--hasta', foto] }];
  const cs = cambios.filter((c) => c.ruta.endsWith('.cs') && c.estado !== 'D').map((c) => c.ruta);
  if (cs.length) {
    // Windows corta una línea de comandos en 32.000 letras: con muchos archivos se mira la carpeta entera.
    const incluir = cs.join(' ').length < 20_000 ? ['--include', ...cs] : [];
    antes.push({ nombre: 'Formato', comando: ['dotnet', 'format', 'whitespace', '.', '--folder', '--verify-no-changes', ...incluir], arreglo: ['dotnet', 'format', 'whitespace', '.', '--folder', ...incluir] });
  }
  if (scripts.length) antes.push({ nombre: 'Pruebas de scripts', comando: ['node', '--test', '--test-reporter=dot', ...scripts] });

  const deCodigo = cambios.some((c) => /^(?:src|tests|tools)\//.test(c.ruta) || /^[^/]+\.(?:props|targets|slnx|json|txt|config)$|^\.editorconfig$/i.test(c.ruta));
  const despues = [];
  if (deCodigo) {
    despues.push({ nombre: 'Domain', comando: prueba('Domain.UnitTests') }, { nombre: 'Application', comando: prueba('Application.UnitTests') },
      { nombre: 'Arquitectura', comando: prueba('ArchitectureTests', hilos(8)) });
  } else if (cambios.some((c) => /^(?:docs|\.github|scripts|\.agents)\/|\.md$/.test(c.ruta))) {
    despues.push({ nombre: 'Arquitectura', comando: prueba('ArchitectureTests', [...hilos(8), '--filter-class', ...deDocumentos]) });
  }
  if (clases.length) despues.push({ nombre: 'Integración', docker: true, comando: deIntegracion(clases.map((c) => PREFIJO + c)) });
  return { antes, compilar: despues.length ? { nombre: 'Compilar', comando: ['dotnet', 'build', SOLUCION, '-nologo', '-v', 'q', '-clp:NoSummary'] } : null, despues };
}

const entreComillas = (args) => args.map((a) => (/[\s*()"]/.test(a) ? `"${a}"` : a)).join(' ');

function correr({ nombre, comando }, raiz, logs) {
  const desde = Date.now();
  return new Promise((res) => {
    const p = spawn(comando[0], comando.slice(1), { cwd: raiz, windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'] });
    const trozos = [];
    p.stdout.on('data', (d) => trozos.push(d));
    p.stderr.on('data', (d) => trozos.push(d));
    p.once('error', (e) => trozos.push(Buffer.from(e.message)));
    p.once('close', (codigo) => {
      const texto = Buffer.concat(trozos).toString('utf8');
      const log = join(logs, `${nombre.toLowerCase().replaceAll(' ', '-').normalize('NFD').replace(/[^a-z-]/g, '')}.log`);
      writeFileSync(log, texto);
      res({ codigo: codigo ?? 1, texto, log, segundos: Math.round((Date.now() - desde) / 1000) });
    });
  });
}

/** Lo que se muestra de un paso: una línea si pasó y, si no, qué falló, dónde y con qué se repite. */
export function mostrar(paso, { codigo, texto, log, segundos }) {
  const deTests = paso.comando[1] === 'test';
  if (codigo === 0) {
    const cuenta = deTests ? /ok, (\d+) de/.exec(informe(paso.nombre, 0, texto, segundos)[0])?.[1] : null;
    return [`  bien   ${paso.nombre}${cuenta ? `, ${cuenta} pruebas` : ''} (${segundos} s)`];
  }
  const detalle = deTests || paso.nombre === 'Compilar'
    ? informe(paso.nombre === 'Compilar' ? 'build' : paso.nombre, codigo, texto, segundos).slice(1)
    : texto.trim().split(/\r?\n/).filter((l) => l.trim()).slice(-25).map((l) => `  ${l}`);
  return [`  FALLA  ${paso.nombre} (${segundos} s)`, ...detalle.map((l) => `       ${l}`), `         Registro: ${log}`,
    ...(paso.arreglo ? [`         Se arregla con: ${entreComillas(paso.arreglo)}`] : [])];
}

/** Las clases que fallaron, si son pocas como para repetirlas solas (docs/rules/tests.md): con la PC cargada vencen esperas. */
export function paraRepetir(texto, maximo = 5) {
  const clases = [...new Set(fallosDeTests(texto).map((f) => f.test.replace(/\(.*$/s, '').replace(/\.[^.]+$/, '')))];
  return clases.length <= maximo && clases.every((c) => c.startsWith(PREFIJO)) ? clases : [];
}

/**
 * Los contratos publicados que faltan sumar al commit: GitHub rechaza el PR si no son los que genera la compilación.
 * @param cambiados los que acaba de regenerar esta compilación. @param sinCommit los archivos con cambios sin commitear.
 * @returns { falla, avisa } Es falla si nadie los vio todavía o si el resto del código ya está en un commit.
 */
export function contratosPendientes(cambiados, sinCommit) {
  const pendientes = CONTRATOS.filter((c) => sinCommit.includes(c));
  const quedaCodigo = sinCommit.some((r) => r.startsWith('src/'));
  const falla = pendientes.filter((c) => cambiados.includes(c) || !quedaCodigo);
  return { falla, avisa: pendientes.filter((c) => !falla.includes(c)) };
}

/** El código y los contratos con cambios sin commitear. */
export function sinCommitear(raiz) {
  const codigo = git(raiz, 'status', '--porcelain', '-z', '--no-renames', '--untracked-files=all', '--', 'src').split('\0').filter(Boolean).map((l) => l.slice(3));
  // En Windows la compilación reescribe el contrato con otros finales de línea y `status` lo da por cambiado: se mira el contenido.
  const contratos = git(raiz, 'diff', '--numstat', '-z', '--no-renames', 'HEAD', '--', ...CONTRATOS).split('\0').filter(Boolean).map((l) => l.split('\t')[2]);
  return [...codigo, ...contratos];
}

/** La fila de pruebas vive en el checkout principal: en una copia, es su origin. */
function raizDeLaFila(raiz) {
  const url = (spawnSync('git', ['remote', 'get-url', 'origin'], { cwd: raiz, encoding: 'utf8', windowsHide: true }).stdout ?? '').trim();
  return url && existsSync(join(url, '.git')) ? resolve(url) : raiz;
}

/** Con `carril.mjs fila "node scripts/tocado.mjs"` el turno ya es nuestro: pedir otro se esperaría a sí mismo. */
export const yaTieneTurno = (filas, copia, pids) => filas.some((t) => t.inicio && t.copia === copia && pids.includes(t.hijo));

function parsear(argv) {
  const o = { plan: false, base: undefined };
  for (let i = 0; i < argv.length; i++) {
    if (argv[i] === '--plan') o.plan = true;
    else if (argv[i] === '--base' && argv[i + 1] && !argv[i + 1].startsWith('-')) o.base = argv[++i];
    else throw new Error(`Opción desconocida: ${argv[i]}. Uso: node scripts/tocado.mjs [--plan] [--base <revisión>]`);
  }
  return o;
}

const minutos = (s) => (s < 90 ? `${Math.round(s)} s` : `${Math.floor(s / 60)} min ${Math.round(s % 60)} s`);

export async function ejecutar(argv, { cwd = process.cwd(), escribir = (s) => process.stdout.write(`${s}\n`) } = {}) {
  const o = parsear(argv);
  const raiz = resolve(raizDe(cwd));
  const base = baseDe(raiz, o.base);
  const foto = fotoDe(raiz);
  const cambios = cambiosDesde(raiz, base, foto);
  if (!cambios.length) { escribir(`No cambió nada respecto de ${o.base ?? 'origin/main'}.`); return 0; }

  const indice = leerClases(raiz);
  const duraciones = JSON.parse(readFileSync(join(raiz, MEDICION), 'utf8'));
  const seleccion = seleccionar(cambios, indice, duraciones);
  const pc = paraLaPc(seleccion, duraciones);
  const enGitHub = paraSubir(seleccion, duraciones);
  const arquitectura = join(raiz, dirname(proyecto('ArchitectureTests')));
  const deDocumentos = readdirSync(arquitectura).filter((n) => n.endsWith('Tests.cs') && /\.md\b|"docs"|"\.github"/.test(readFileSync(join(arquitectura, n), 'utf8')))
    .map((n) => `ArquitecturaBaseMultitenant.ArchitectureTests.${n.slice(0, -3)}`);
  const hay = (carpeta) => readdirSync(join(raiz, 'scripts', carpeta)).some((n) => n.endsWith('.test.mjs'))
    && (!existsSync(join(raiz, 'scripts', carpeta, 'package.json')) || existsSync(join(raiz, 'scripts', carpeta, 'node_modules')));
  const plan = planDe({ cambios, base, foto, clases: pc.corre.map((c) => c.nombre), deDocumentos, scripts: pruebasDeScripts(cambios.map((c) => c.ruta), hay) });

  escribir(`Cambiaron ${cambios.length} archivo(s) respecto de ${o.base ?? 'origin/main'}.`);
  if (pc.corre.length) escribir(`Integración: ${pc.corre.length} clase(s) acá y ${enGitHub.corre.length} en GitHub al subir.`);
  if (seleccion.obligado) escribir(`GitHub va a correr toda la integración. ${seleccion.motivoTodo}.`);
  if (o.plan) {
    for (const paso of [...plan.antes, plan.compilar, ...plan.despues].filter(Boolean)) escribir(`  ${paso.nombre}: ${entreComillas(paso.comando).slice(0, 300)}`);
    for (const c of pc.corre.slice(0, 40)) escribir(`    ${c.nombre} (${c.segundos} s): ${c.motivo}`);
    if (pc.corre.length > 40) escribir(`    y ${pc.corre.length - 40} más`);
    avisarLoQueQueda();
    return 0;
  }

  const logs = join(raiz, '.local', 'tocado');
  mkdirSync(logs, { recursive: true });
  const fallaron = [];
  let probado = 0;
  let porSumar = [];
  const paso = async (p) => {
    let r = await correr(p, raiz, logs);
    const repetir = p.docker && r.codigo !== 0 ? paraRepetir(r.texto) : [];
    if (repetir.length) {
      const sola = await correr({ nombre: `${p.nombre} repetida`, comando: deIntegracion(repetir) }, raiz, logs);
      if (sola.codigo === 0) {
        escribir(`  ojo    ${repetir.map((c) => c.split('.').at(-1)).join(', ')} falló con la PC cargada y pasó al repetirla sola. Registro: ${r.log}`);
        r = { ...r, codigo: 0, segundos: r.segundos + sola.segundos };
      }
    }
    for (const l of mostrar(p, r)) escribir(l);
    if (r.codigo !== 0) fallaron.push(p.nombre);
    return r.codigo === 0;
  };
  const leer = (ruta) => (existsSync(join(raiz, ruta)) ? readFileSync(join(raiz, ruta), 'utf8').replaceAll('\r\n', '\n') : '');
  const todo = async () => {
    const desde = Date.now();
    const contratos = CONTRATOS.map(leer);
    const antes = plan.antes.map(paso);
    if (plan.compilar && await paso(plan.compilar)) {
      const { falla, avisa } = contratosPendientes(CONTRATOS.filter((ruta, i) => leer(ruta) !== contratos[i]),
        sinCommitear(raiz));
      porSumar = avisa;
      if (falla.length) {
        escribir(`  FALLA  Contrato publicado: la compilación cambió ${falla.join(' y ')} y falta en tu commit. GitHub rechaza el PR sin eso.`);
        escribir(`         Se arregla con: git add ${falla.join(' ')}, y commitealo con tu cambio.`);
        fallaron.push('Contrato publicado');
      }
      const sinDocker = plan.despues.some((p) => p.docker) && spawnSync('docker', ['info', '--format', '{{.ServerVersion}}'], { windowsHide: true }).status !== 0;
      if (sinDocker) { escribir('  FALLA  Integración: Docker no responde. Abrí Docker Desktop y volvé a correr.'); fallaron.push('Integración'); }
      await Promise.all(plan.despues.filter((p) => !(p.docker && sinDocker)).map(paso));
    }
    await Promise.all(antes);
    probado = (Date.now() - desde) / 1000;
  };
  const main = raizDeLaFila(raiz);
  if (!plan.compilar || yaTieneTurno(estadoFila(main), copiaDe(raiz), [process.pid, process.ppid])) await todo();
  else await conCandado(main, 'pesada', todo, { copia: copiaDe(raiz), avisar: escribir });

  escribir('');
  avisarLoQueQueda();
  escribir(fallaron.length ? `Falló: ${fallaron.join(', ')}. Tardó ${minutos(probado)}.` : `Pasó todo en ${minutos(probado)}. Ya podés subir${porSumar.length ? `, con ${porSumar.join(' y ')} en el commit` : ''}.`);
  return fallaron.length ? 1 : 0;

  function avisarLoQueQueda() {
    const aca = new Set(pc.corre.map((c) => c.nombre));
    const faltan = enGitHub.corre.filter((c) => !aca.has(c.nombre));
    if (faltan.length) {
      const partes = armarPartes(enGitHub.corre.map((c) => c.nombre), duraciones, indice, { todo: seleccion.obligado });
      const nombres = faltan.slice(0, 8).map((c) => c.nombre.split('.').at(-1)).join(', ');
      escribir(`GitHub suma ${faltan.length} clases, en ${partes.length} trabajo(s) a la vez: ${nombres}${faltan.length > 8 ? ' y más' : ''}.`);
    }
    if (enGitHub.quedan.length) escribir(`Otras ${enGitHub.quedan.length} corren en la pasada completa.`);
  }
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try { process.exitCode = await ejecutar(process.argv.slice(2)); } catch (e) { console.error(e.message); process.exitCode = 1; }
}
