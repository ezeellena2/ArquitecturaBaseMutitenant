// Los pasos del bot de desarrollo (docs/plans/herramientas/bot-de-desarrollo.md, ADR 0073). Cada uno recibe lo que usa
// para que los tests lo prueben con dobles. `plan` y `workSubtask` corren con agentes: en la corrida real reciben un Jira
// que anota (lib/journal.mjs) y nada de GitHub. Los textos para el equipo, en español.

import { CONTRACTS, ISSUE_TYPES, LABELS, LIMITS, PROJECT, REPOS, STATUS, WORKFLOWS, branchFor, commitTrailer, statusClause } from '../config.mjs';
import { prompt } from './prompts.mjs';
import { SCHEMAS } from './schemas.mjs';
import { bullets, lastPart, redact, truncate, validTicket } from './text.mjs';

const MAIN_TICKETS = `project = ${PROJECT} AND labels = "${LABELS.bot}" AND issuetype not in subTaskIssueTypes()`;

// Freno 1: el planificador lee y propone; la persona aprueba pasando el ticket a «En curso».
export async function plan(ticket, deps) {
  const { jira, agent, dirs, log } = deps;
  validTicket(ticket);
  const issue = await jira.issue(ticket);
  if (issue.project !== PROJECT || issue.parent) return skip(log, `${ticket} no es un ticket principal de ${PROJECT}.`);
  if (issue.status !== STATUS.forBot) return skip(log, `${ticket} está en «${issue.status}», no en «${STATUS.forBot}».`);

  await jira.labels(ticket, { add: [LABELS.bot], remove: [LABELS.stuck, LABELS.question] });
  const existing = await Promise.all(issue.subtasks.map((key) => jira.issue(key)));
  log(`Planificador: ${ticket}`);
  const result = await agent.run({
    role: 'planner',
    cwd: dirs.back,
    extraDir: dirs.front,
    schema: SCHEMAS.planner,
    prompt: prompt('planner', {
      ticket,
      titulo: issue.summary,
      descripcion: truncate(issue.description || '(sin descripción)', 15000),
      comentarios: commentsText(issue),
      subtareas: existing.length ? bullets(existing.map((subtask) => `${subtask.key} «${subtask.summary}» (${subtask.status})`)) : '- (ninguna)',
    }),
  });
  const spent = addCost({}, 'planner', result.cost);
  if (!result.ok) return backToTodo(ticket, jira, spent, `El planificador no terminó: ${result.error}`);

  const output = result.output;
  if (output.estado !== 'plan') return backToTodo(ticket, jira, spent, output.explicacion);
  if (!output.subtareas.length || output.subtareas.length > LIMITS.subtasks) {
    return backToTodo(ticket, jira, spent, `El plan tiene ${output.subtareas.length} subtareas y el tope es ${LIMITS.subtasks}: conviene partir el ticket en varios.`);
  }

  // Un plan nuevo reemplaza lo que el anterior dejó sin hacer; lo terminado queda.
  for (const old of existing.filter((subtask) => subtask.labels.includes(LABELS.bot) && subtask.status !== STATUS.done)) {
    await jira.labels(old.key, { add: [LABELS.discarded] });
    await jira.comment(old.key, 'Descartada: el plan nuevo la reemplaza.');
    await jira.moveTo(old.key, STATUS.done);
  }
  const keys = [];
  for (const subtask of output.subtareas) {
    keys.push(await jira.create({
      parent: ticket,
      type: ISSUE_TYPES.subtask,
      summary: subtask.titulo,
      description: `${subtask.descripcion}\n\nCriterios:\n${bullets(subtask.criterios)}`,
      labels: [LABELS.bot, subtask.repo, ...(subtask.riesgo ? [LABELS.risk] : [])],
    }));
  }
  await jira.updateState(ticket, {
    set: {
      title: redact(output.titulo_publico),
      summary: redact(output.resumen_publico),
      plan: truncate(output.plan, 8000),
      subtasks: keys,
      programming: false,
      halted: false,
      queued: false,
      prs: [],
    },
    addCosts: spent,
  });
  await jira.comment(ticket, [
    'Plan del bot para aprobar (freno 1).',
    output.plan,
    `Subtareas, en orden:\n${bullets(output.subtareas.map((subtask, index) => `${keys[index]} [${subtask.repo}] ${subtask.titulo}${subtask.riesgo ? ' (con riesgo)' : ''}`))}`,
    `Para aprobarlo, pasá el ticket a «${STATUS.inProgress}» y el bot empieza a programar. Para cambiarlo, comentá qué cambiar y devolvelo a «${STATUS.forBot}».`,
  ].join('\n\n'));
  await jira.moveTo(ticket, STATUS.planReview);
  log(`Plan listo: ${keys.length} subtareas. ${ticket} queda en «${STATUS.planReview}».`);
  return { planned: keys };
}

// Qué toca en la próxima corrida de «Bot · Programar»: una subtarea, abrir los PR o nada. Un ticket frenado lo retoma una
// persona (Jira o Actions), nunca una corrida que disparó el mismo bot.
export async function choose(ticket, deps) {
  const { jira, dispatcher, byBot = false } = deps;
  validTicket(ticket);
  const issue = await jira.issue(ticket);
  if (issue.project !== PROJECT || issue.parent) return none(`${ticket} no es un ticket principal de ${PROJECT}.`);
  if (issue.status !== STATUS.inProgress) return none(`${ticket} está en «${issue.status}», no en «${STATUS.inProgress}».`);
  const state = await jira.state(ticket);
  if (!state?.subtasks?.length) return none(`${ticket} no tiene un plan del bot.`);
  if (state.halted && byBot) return none(`${ticket} está frenado: lo retoma una persona, desde Actions.`);

  // Un ticket programándose por vez: dos ramas abiertas a la vez chocan en migraciones y archivos compartidos.
  if (!state.programming || state.halted) {
    const active = await findTicket(ticket, jira, (other) => other.programming && !other.halted);
    if (active) {
      await dispatcher.dispatch(REPOS.back, WORKFLOWS.program, 'main', { ticket: active });
      if (!state.queued || state.programming || state.halted) {
        await jira.comment(ticket, `En cola: el bot termina primero ${active} y después sigue con este.`);
        await jira.updateState(ticket, { set: { queued: true, programming: false, halted: false } });
      }
      return { ...none(`${ticket} espera a ${active}.`), waiting: true };
    }
  }

  for (const key of state.subtasks) {
    const subtask = await jira.issue(key);
    if (subtask.labels.includes(LABELS.discarded)) continue;
    const stop = [LABELS.stuck, LABELS.question].find((label) => subtask.labels.includes(label));
    if (stop) {
      if (!state.halted) await jira.updateState(ticket, { set: { halted: true } });
      return none(`${key} está frenada (${stop}).`);
    }
    if (subtask.status !== STATUS.done) {
      if (!state.programming || state.halted || state.queued) await jira.updateState(ticket, { set: { programming: true, halted: false, queued: false } });
      return { action: 'subtask', subtask: key, repo: repoOf(subtask) };
    }
  }
  return { action: 'close' };
}

// Una subtarea entera: programar, revisar, hasta dos vueltas de arreglo y verificar (BD2, BD6). Los commits quedan en la
// copia; los empuja el paso de entrega, que no corre agentes.
export async function workSubtask(ticket, subtaskKey, deps) {
  const { jira, git, agent, dispatcher, dirs, log } = deps;
  validTicket(ticket);
  validTicket(subtaskKey);
  const parent = await jira.issue(ticket);
  const subtask = await jira.issue(subtaskKey);
  if (subtask.parent !== ticket) throw new Error(`${subtaskKey} is not a subtask of ${ticket}.`);

  const state = (await jira.state(ticket)) ?? {};
  const spent = {};
  const repo = repoOf(subtask);
  const other = repo === 'front' ? 'back' : 'front';
  const cwd = dirs[repo];
  const extraDir = dirs[other];
  const branch = branchFor(ticket);
  const trailer = `\n\n${commitTrailer(ticket)}`;
  const run = async (role, data) => {
    const result = await agent.run({ role, cwd, extraDir, schema: SCHEMAS[role], prompt: prompt(role, data) });
    addCost(spent, role, result.cost);
    return result;
  };
  // Revisor y verificador no escriben: lo que dejen se descarta.
  const readOnly = async (role, data) => {
    const before = git.head(cwd);
    try {
      return await run(role, data);
    } finally {
      git.discard(cwd, before);
    }
  };
  const halt = (reason, label = LABELS.stuck) => haltSubtask({ ticket, subtask: subtaskKey, reason, label, spent, jira, log });
  const protectedChange = (base) => {
    const touched = git.protectedChanges(cwd, base);
    return touched.length ? `La subtarea cambió archivos que gobiernan al bot o a los agentes (${touched.join(', ')}): eso lo decide una persona.` : null;
  };

  try {
    git.prepareBranch(cwd, REPOS[repo], branch);
    git.followBranch(extraDir, REPOS[other], branch);
  } catch (error) {
    return halt(`No pude preparar la rama ${branch}: ${error.message}`);
  }
  const base = git.head(cwd);
  const data = {
    ticket,
    subtarea: subtaskKey,
    titulo: subtask.summary,
    descripcion: truncate(subtask.description || '(sin descripción)', 15000),
    repo: REPOS[repo],
    rama: branch,
    base,
    plan: truncate(state.plan ?? state.summary ?? '', 8000),
  };

  await jira.moveTo(subtaskKey, STATUS.inProgress);
  log(`Programador: ${subtaskKey}`);
  const programmed = await run('programmer', data);
  if (!programmed.ok || !programmed.output.hecho) {
    git.commitPending(cwd, `wip(bot): lo que dejó el programador en ${subtaskKey}${trailer}`);
    return halt(`El programador no terminó: ${programmed.ok ? programmed.output.motivo : programmed.error}`);
  }
  git.commitPending(cwd, `chore(bot): cambios sin commitear de ${subtaskKey}${trailer}`);
  const guarded = protectedChange(base);
  if (guarded) return halt(guarded, LABELS.question);
  await jira.comment(subtaskKey, [
    `Programador: listo (${programmed.turns} turnos).`,
    programmed.output.resumen,
    `Commits:\n${bullets(git.log(cwd, base))}`,
    `Tests:\n${bullets(programmed.output.tests)}`,
  ].join('\n\n'));

  await jira.moveTo(subtaskKey, STATUS.inReview);
  const deep = subtask.labels.includes(LABELS.risk);
  const level = deep ? 'a fondo' : 'liviano';
  log(`Revisor (${level}): ${subtaskKey}`);
  const reviewed = await readOnly('reviewer', { ...data, nivel: level });
  if (!reviewed.ok) return halt(`El revisor no terminó: ${reviewed.error}`);
  const { errores, sugerencias, choques } = reviewed.output;
  await jira.comment(subtaskKey, [
    `Revisor (${level}): ${count(errores.length, 'error', 'errores', 'sin errores')}${sugerencias.length ? ` y ${count(sugerencias.length, 'sugerencia', 'sugerencias')}` : ''}.`,
    ...(errores.length ? [`Errores:\n${bullets(errores.map(formatError))}`] : []),
    ...(sugerencias.length ? [`Sugerencias, sin arreglo:\n${bullets(sugerencias)}`] : []),
  ].join('\n\n'));
  if (choques.length) {
    return halt([
      'El revisor encontró algo que choca con una decisión ya tomada:',
      bullets(choques.map((clash) => `${clash.decision}: ${clash.explicacion}`)),
      'No lo arreglo: lo decide una persona. Contestá acá qué hacer.',
    ].join('\n\n'), LABELS.question);
  }

  let pending = errores.map(formatError);
  let rounds = 0;
  for (;;) {
    if (pending.length) {
      if (rounds === LIMITS.fixRounds) return halt(`Agoté las ${LIMITS.fixRounds} vueltas de arreglo. Lo que sigue fallando:\n${bullets(pending)}`);
      rounds += 1;
      log(`Arreglador, vuelta ${rounds}: ${subtaskKey}`);
      const fixed = await run('fixer', { ...data, vuelta: rounds, pendientes: bullets(pending) });
      git.commitPending(cwd, `fix(bot): arreglos de la vuelta ${rounds} de ${subtaskKey}${trailer}`);
      if (!fixed.ok || !fixed.output.hecho) return halt(`El arreglador no terminó: ${fixed.ok ? fixed.output.motivo : fixed.error}`);
      const fixedGuard = protectedChange(base);
      if (fixedGuard) return halt(fixedGuard, LABELS.question);
      await jira.comment(subtaskKey, `Arreglador, vuelta ${rounds}: ${fixed.output.resumen}\n\nCorregido:\n${bullets(fixed.output.corregidos)}`);
    }

    log(`Verificador: ${subtaskKey}`);
    const verified = await readOnly('verifier', data);
    if (!verified.ok) return halt(`El verificador no terminó: ${verified.error}`);
    const { ok, corrido, fallas, ajenas } = verified.output;
    await jira.comment(subtaskKey, [
      `Verificador: ${ok ? 'todo en verde' : 'falló'}.`,
      `Corrió:\n${bullets(corrido)}`,
      ...(fallas.length ? [`Falló:\n${bullets(fallas.map((failure) => failure.prueba))}`] : []),
    ].join('\n\n'));
    if (ajenas.length) {
      const bug = await jira.create({
        type: ISSUE_TYPES.bug,
        summary: `Falla también en main: ${ajenas[0].prueba}`,
        description: `La encontró el verificador del bot en ${subtaskKey}, y falla igual en main:\n\n${bullets(ajenas.map((foreign) => `${foreign.prueba}: ${foreign.evidencia}`))}`,
        labels: [LABELS.bot],
      });
      return halt(`La falla no es de esta subtarea: también pasa en main. La cargué en ${bug}.`);
    }
    if (ok) break;
    pending = fallas.length ? fallas.map((failure) => `${failure.prueba}: ${truncate(failure.salida, 1500)}`) : ['El verificador no dio verde y no dijo qué falló.'];
  }

  await jira.moveTo(subtaskKey, STATUS.done);
  if (parent.labels.includes(LABELS.pilot)) {
    await jira.updateState(ticket, { set: { halted: true }, addCosts: spent });
    await jira.comment(ticket, `Piloto: frené después de ${subtaskKey}, como estaba previsto. Para seguir, corré «Bot · Programar» con ${ticket} desde Actions.`);
    log(`${subtaskKey} terminada. Piloto: el bot espera.`);
    return { done: subtaskKey, paused: true };
  }
  await jira.updateState(ticket, { addCosts: spent });
  await dispatcher.dispatch(REPOS.back, WORKFLOWS.program, 'main', { ticket });
  log(`${subtaskKey} terminada. Sigue el próximo paso de ${ticket}.`);
  return { done: subtaskKey };
}

// Todas las subtareas terminaron: un PR por repo que cambió. Su CI es la suite completa, y lo que sigue es de personas:
// probar la rama antes de unir (freno 2) y unir el PR (freno 3).
export async function close(ticket, deps) {
  const { jira, github, dispatcher, log } = deps;
  validTicket(ticket);
  const state = (await jira.state(ticket)) ?? {};
  const branch = branchFor(ticket);
  const changed = {};
  for (const repo of ['back', 'front']) {
    if (!(await github.branchSha(REPOS[repo], branch))) continue;
    const comparison = await github.compare(REPOS[repo], branch);
    if (comparison.ahead > 0) changed[repo] = comparison.files;
  }

  // El front lee el contrato del back: si cambió y el front no, el CI del front de main queda en rojo al unir.
  const contracts = (changed.back ?? []).filter((file) => file.startsWith(CONTRACTS));
  if (contracts.length && !changed.front) {
    await jira.labels(ticket, { add: [LABELS.stuck] });
    await jira.updateState(ticket, { set: { programming: false, halted: true, queued: false } });
    await jira.comment(ticket, [
      `No abrí los PR: el back cambió el contrato (${contracts.slice(0, 5).join(', ')}) y ninguna subtarea del front regeneró sus contratos, así que el CI del front de main quedaría en rojo.`,
      `Para seguir, comentá que falta la subtarea del front y devolvé el ticket a «${STATUS.forBot}», o regeneralos en un chat en la rama ${branch} del front y corré «Bot · Programar» con ${ticket} desde Actions.`,
    ].join('\n\n'));
    await releaseQueue(ticket, deps);
    log(`${ticket}: el contrato cambió sin el front. No abrí los PR.`);
    return { halted: ticket };
  }

  const prs = [];
  const both = Boolean(changed.back && changed.front);
  for (const repo of ['back', 'front']) {
    if (!changed[repo]) continue;
    const body = pullRequestBody(ticket, state, { repo, both, backUrl: prs.find((pr) => pr.repo === 'back')?.url });
    const pr = await github.openPullRequest(REPOS[repo], { head: branch, title: redact(`${ticket} · ${state.title || ticket}`), body: redact(body) });
    prs.push({ repo, number: pr.number, url: pr.html_url });
  }
  await jira.updateState(ticket, { set: { programming: false, halted: false, queued: false, prs } });

  if (!prs.length) {
    await jira.comment(ticket, `Las subtareas terminaron sin cambios en el código: no hay PR que unir. Revisalo y, si está bien, pasalo a «${STATUS.done}».`);
  } else {
    await jira.comment(ticket, [
      `Abrí ${prs.map((pr) => pr.url).join(' y ')}. El CI de cada PR es la suite completa.`,
      `Freno 2, la prueba a mano antes de unir: pedile a un chat «/ticket ${ticket}: probá en vivo la rama ${branch}». Si el cambio no se ve en una pantalla, alcanza con el CI.`,
      `Freno 3: con el CI en verde y la prueba bien, revisá el PR, aprobalo y unilo${both ? ' (primero el del back)' : ''}, y pasá el ticket a «${STATUS.done}». Si algo falla, comentá qué y devolvelo a «${STATUS.forBot}».`,
    ].join('\n\n'));
  }
  await jira.moveTo(ticket, STATUS.inReview);
  const next = await findTicket(ticket, jira, (other) => other.subtasks?.length && !other.halted);
  if (next) await dispatcher.dispatch(REPOS.back, WORKFLOWS.program, 'main', { ticket: next });
  log(`${ticket} queda en «${STATUS.inReview}» con ${prs.length} PR.`);
  return { prs };
}

// Si un paso se corta sin dejar lo suyo, el ticket lo dice y no traba la cola de los demás.
export async function reportCrash(ticket, step, reason, { jira, subtask = null }) {
  validTicket(ticket);
  const text = `El bot se cortó en «${step}»: ${truncate(reason, 500)}\n\nCuando esté resuelto, se puede volver a correr desde Actions.`;
  if (subtask) {
    await jira.labels(subtask, { add: [LABELS.stuck] });
    await jira.comment(subtask, text);
  }
  await jira.comment(ticket, text);
  if (await jira.state(ticket)) await jira.updateState(ticket, { set: { halted: true } });
}

async function haltSubtask({ ticket, subtask, reason, label, spent, jira, log }) {
  await jira.labels(subtask, { add: [label] });
  const resume = `Para que el bot siga, sacá la etiqueta ${label} y corré «Bot · Programar» con ${ticket} desde Actions.`;
  await jira.comment(subtask, label === LABELS.question
    ? `${reason}\n\n${resume}`
    : `${reason}\n\nFrené esta subtarea con la etiqueta ${label}. Una persona decide: arreglarlo en un chat, cambiar el plan o partir la subtarea. ${resume}`);
  await jira.comment(ticket, `Frené en ${subtask}: ${reason.split('\n')[0]}`);
  await jira.updateState(ticket, { set: { halted: true }, addCosts: spent });
  log(`Frené en ${subtask}.`);
  return { halted: subtask };
}

export async function releaseQueue(ticket, { jira, dispatcher }) {
  const next = await findTicket(ticket, jira, (other) => other.subtasks?.length && !other.halted && !other.programming);
  if (next) await dispatcher.dispatch(REPOS.back, WORKFLOWS.program, 'main', { ticket: next });
  return next;
}

export async function keepActiveMoving(ticket, { jira, dispatcher }) {
  const active = await findTicket(ticket, jira, (other) => other.programming && !other.halted);
  if (active) await dispatcher.dispatch(REPOS.back, WORKFLOWS.program, 'main', { ticket: active });
  return active;
}

async function findTicket(ticket, jira, accept) {
  const candidates = await jira.search(`${MAIN_TICKETS} AND ${statusClause(STATUS.inProgress)} AND key != ${ticket} ORDER BY updated ASC`);
  for (const candidate of candidates) {
    if (accept((await jira.state(candidate.key)) ?? {})) return candidate.key;
  }
  return null;
}

async function backToTodo(ticket, jira, spent, reason) {
  await jira.updateState(ticket, { addCosts: spent });
  await jira.comment(ticket, `${reason}\n\nLo devuelvo a «${STATUS.todo}». Cuando esté resuelto, pasalo otra vez a «${STATUS.forBot}».`);
  await jira.moveTo(ticket, STATUS.todo);
  return { returned: true };
}

function pullRequestBody(ticket, state, { repo, both, backUrl }) {
  const together = !both ? [] : repo === 'back'
    ? ['Va junto con el PR del front de la misma rama: uní primero este.']
    : [`Va junto con ${backUrl}: uní primero ese. El CI de este PR prueba contra la rama del back con el mismo nombre.`];
  return [
    state.summary ?? '',
    `Ticket ${ticket} del tablero ${PROJECT}. Subtareas: ${(state.subtasks ?? []).join(', ')}.`,
    'Lo armó el bot de desarrollo: cada subtarea pasó por programador, revisor y verificador. El CI de este PR es la suite completa.',
    ...together,
    'Antes de unirlo, la prueba a mano de la rama (freno 2); unirlo es el freno 3.',
  ].join('\n\n');
}

function commentsText(issue) {
  if (!issue.comments.length) return '(sin comentarios)';
  return lastPart(issue.comments.map((comment) => `[${comment.created}] ${comment.author}:\n${comment.body}`).join('\n\n'), 15000);
}

function addCost(costs, role, cost = 0) {
  costs[role] = (costs[role] ?? 0) + cost;
  costs.total = (costs.total ?? 0) + cost;
  return costs;
}

function skip(log, reason) {
  log(reason);
  return { skipped: true, reason };
}

const repoOf = (subtask) => (subtask.labels.includes(LABELS.front) ? 'front' : 'back');
const none = (reason) => ({ action: 'none', reason });
const count = (n, one, many, zero = `0 ${many}`) => (n === 0 ? zero : `${n} ${n === 1 ? one : many}`);
const formatError = (error) => `${error.archivo}: ${error.problema} (${error.por_que})`;
