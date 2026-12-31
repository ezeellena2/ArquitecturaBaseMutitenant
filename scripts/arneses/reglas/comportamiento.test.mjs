import test from 'node:test';
import assert from 'node:assert/strict';
import { mkdtempSync, readFileSync, rmSync, mkdirSync, writeFileSync, existsSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import { join } from 'node:path';
import { tmpdir } from 'node:os';
import { catalogo, seleccionar, comandos } from './comportamiento.mjs';

test('con cambios de otra sesión se prueba el índice y se retira solo la copia', async t => {
  const { conIndice } = await import('./indice.mjs');
  const raiz = mkdtempSync(join(tmpdir(),'pruebas-indice-'));
  t.after(()=>rmSync(raiz,{recursive:true,force:true}));
  const git = (...args) => execFileSync('git',args,{cwd:raiz});
  git('init','-q');
  mkdirSync(join(raiz,'src'));
  const archivo = join(raiz,'src','A.cs');
  writeFileSync(archivo,'preparado');
  git('add','src');
  await conIndice(raiz,dir=>assert.equal(dir,raiz));
  writeFileSync(archivo,'sin preparar');
  writeFileSync(join(raiz,'src','Otro.cs'),'ajeno');
  let copia;
  await assert.rejects(conIndice(raiz,dir=>{
    copia = dir;
    assert.equal(readFileSync(join(dir,'src','A.cs'),'utf8'),'preparado');
    assert.equal(existsSync(join(dir,'src','Otro.cs')),false);
    throw new Error('prueba fallida');
  }),/prueba fallida/);
  assert.equal(existsSync(copia),false);
  assert.equal(readFileSync(archivo,'utf8'),'sin preparar');
});

test('el formato recibe solo C# preparado y su configuración del índice', async t => {
  const { conFuentesPreparadas } = await import('./indice.mjs');
  const raiz = mkdtempSync(join(tmpdir(),'formato-'));
  t.after(()=>rmSync(raiz,{recursive:true,force:true}));
  const git = (...args) => execFileSync('git',args,{cwd:raiz});
  git('init','-q');
  mkdirSync(join(raiz,'src'));
  writeFileSync(join(raiz,'Otro.cs'),'ajeno');
  git('add','Otro.cs');
  git('-c','user.name=Test','-c','user.email=test@example.invalid','-c','commit.gpgsign=false','commit','-qm','base');
  await conFuentesPreparadas(raiz,()=>assert.fail('sin cambios'));
  const ruta = 'src/Año en curso.cs';
  for (const nombre of [ruta,'.editorconfig','src/.editorconfig']) {
    writeFileSync(join(raiz,nombre),'índice');
    git('add',nombre);
    writeFileSync(join(raiz,nombre),'disco');
  }
  let copia;
  await assert.rejects(conFuentesPreparadas(raiz,dir=>{
    copia = dir;
    for (const nombre of [ruta,'.editorconfig','src/.editorconfig'])
      assert.equal(readFileSync(join(dir,nombre),'utf8'),'índice');
    assert.equal(existsSync(join(dir,'Otro.cs')),false);
    throw new Error('mal formato');
  }),/mal formato/);
  assert.equal(existsSync(copia),false);
  assert.equal(readFileSync(join(raiz,ruta),'utf8'),'disco');
});

const fuente = ruta => 'src/ArquitecturaBaseMultitenant.' + ruta + '.cs';

test('los avisos verifican el teléfono y la autorización en ambos órdenes solo al tocar su entrega', () => {
  const rutas = [
    'Application/Modules/WhatsApp/Services/WhatsAppServiceNoticeSender',
    'Application/Modules/WhatsApp/Interfaces/Persistence/IWhatsAppServiceNoticeReader',
    'Application/Modules/WhatsApp/Models/WhatsAppServiceNoticeRouteRow',
    'Application/Interfaces/Integrations/Messaging/IServiceNoticeSender',
    'Application/Models/Messaging/ServiceNotice',
    'Application/Modules/Helpdesk/Services/HelpdeskNoticePolicy',
    'Application/Modules/Helpdesk/Interfaces/Persistence/IHelpdeskNoticeAudienceReader',
    'Application/Modules/Helpdesk/Models/HelpdeskNoticeAudienceRow',
  ].map(fuente);
  const esperado = [
    'A_number_changed_during_final_authorization_never_receives_the_notice',
    'Permission_revoked_while_the_number_is_being_checked_stops_the_delivery',
    'Queue_delay_expires_the_text_window_and_only_sends_the_approved_template',
  ].map(m => 'Modules.WhatsApp.WhatsAppServiceNoticeTests.' + m);
  esperado.push('Modules.Helpdesk.HelpdeskNoticePreferenceTests.Authorization_requires_the_exact_verified_phone_method_and_owner',
    'Modules.Helpdesk.HelpdeskNoticePreferenceTests.Only_enabled_facts_in_the_same_episode_are_grouped_once');
  for (const ruta of rutas) {
    const plan = seleccionar([ruta]);
    assert.deepEqual(plan.map(p => p.metodo), esperado, ruta);
    assert.ok(plan.every(p => p.proyecto === 'ArquitecturaBaseMultitenant.Application.UnitTests'));
  }
  assert.equal(seleccionar(rutas).length, esperado.length);
  assert.deepEqual(seleccionar([fuente('Application/Modules/Helpdesk/Services/HelpdeskNoticeSettingsService')]), []);
});

test('cambios de réplicas, transporte y MCP solo convocan sus pruebas directas',()=>{
  const casos = (...rutas) => seleccionar(rutas.map(fuente)).map(p=>p.caso);
  assert.deepEqual(casos('Infrastructure/Caching/RedisRateLimitCounter'),[24,24]);
  assert.deepEqual(casos('Infrastructure/Caching/RedisExclusiveSlots'),[25]);
  assert.deepEqual(casos('Application/Modules/Assistant/Services/AssistantAccessPolicy',
    'Application/Modules/Assistant/Services/AssistantNoticePolicy'),[26]);
  for (const ruta of ['Application/Modules/Assistant/Services/AssistantSessionPolicy',
    'Application/Interfaces/Persistence/IActiveSessionReader','Infrastructure/Persistence/Readers/UserTenantAccessReader'])
    assert.deepEqual(casos(ruta),[26]);
  assert.deepEqual(casos('Api/Modules/Integrations/Mcp/McpCapabilityCatalog'),[27,27]);
  assert.deepEqual(casos('Infrastructure/Queues/DispatchReceiver'),[28]);
  assert.deepEqual(casos('Infrastructure/Queues/OrganizationTurnConsumer','Infrastructure/Queues/OrganizationTurnQueue'),[29,29]);
  assert.deepEqual(casos('Infrastructure/Queues/OrganizationTurnMetrics','Infrastructure/Queues/OtherDispatchReceiver'),[]);
});

test('la invalidación y la lectura de permisos eligen su propia prueba de caché', () => {
  const metodos = ruta => seleccionar([fuente(ruta)]).map(p=>p.metodo);
  assert.deepEqual(metodos('Application/Modules/Helpdesk/Services/HelpdeskAccessGuard'),
    ['Modules.Helpdesk.HelpdeskPermissionChangeTests.Private_content_requires_read_all_after_the_final_member_read']);
  assert.deepEqual(metodos('Application/Modules/Helpdesk/Services/PlatformHelpdeskAccessGuard'), []);
  assert.deepEqual(metodos('Infrastructure/Caching/CacheTagInvalidator'),
    ['Persistence.DistributedCacheTests.Warm_common_entries_need_no_SQL_and_a_commit_evicts_the_other_replica']);
  assert.deepEqual(metodos('Application/Services/Roles/PermissionService'),
    ['Persistence.DistributedCacheTests.Worker_permissions_read_generations_once_per_decision_and_refresh_the_next_one']);
});

test('sin fuente vinculada no arranca ningún proyecto, ni con una migración o un test', () => {
  assert.deepEqual(comandos(seleccionar(['docs/rules/cache.md', 'tests/EmailTests.cs',
    fuente('Infrastructure/Persistence/Migrations/Email'), fuente('Domain/Other/Email'),
    fuente('Application/Services/Roles/RoleServiceRead') ])), []);
});

test('se agrupa por proyecto, con métodos exactos, sin repetir los de dos piezas de la misma operación', () => {
  const plan = seleccionar([fuente('Infrastructure/Idempotency/IdempotencyStore'),
    fuente('Api/Idempotency/IdempotencyFilter'), fuente('Domain/ValueObjects/Email')]);
  const pasos = comandos(plan);
  assert.equal(pasos.length, 2);
  assert.deepEqual([...new Set(plan.map(p => p.caso))].sort(), [12, 13, 15, 16]);
  for (const paso of pasos) {
    const metodos = paso.filter(arg => arg.includes('Tests.') && !arg.includes('/'));
    assert.ok(metodos.length > 0);
    assert.equal(metodos.length, new Set(metodos).size);
    assert.ok(metodos.every(m => !m.includes('*')));
    assert.equal(paso.filter(arg => arg === '--filter-method').length, metodos.length);
  }
});

test('el catálogo apunta a fuentes y pruebas concretas del back y deja 7 y 14 en el front', () => {
  assert.deepEqual([...new Set(catalogo.map(p=>p.caso))].sort((a,b)=>a-b),
    [1,2,3,4,5,6,8,9,10,11,12,13,15,16,17,18,19,20,21,22,23,24,25,26,27,28,29,30]);
  for (const {fuentes, proyecto, metodo, parte} of catalogo) {
    for (const ruta of fuentes) {
      assert.ok(readFileSync(ruta).length, ruta);
      assert.ok(seleccionar([ruta]).some(p => p.metodo === metodo));
    }
    const segmentos = metodo.split('.');
    const nombre = segmentos.pop();
    const archivo = 'tests/'+proyecto+'/'+(parte ?? segmentos.join('/')+'.cs');
    const texto = readFileSync(archivo,'utf8');
    assert.ok(texto.includes('namespace '+proyecto+'.'+segmentos.slice(0,-1).join('.')+';'), archivo);
    assert.ok(texto.includes(' '+nombre+'('), nombre);
  }
});

test('el dato de la respuesta se coteja en propuesta y recuperación sin duplicar casos', () => {
  const ruta = nombre => fuente('Application/Modules/Assistant/Services/'+nombre);
  const resolucion = nombre => 'Modules.Assistant.AssistantChannelResolutionTests.'+nombre;
  const agente = nombre => 'Modules.Assistant.AssistantConversationAgentTests.'+nombre;
  const precios = [
    'A_figure_needs_its_own_fact_and_the_complete_service_identity',
    'A_different_service_amount_currency_or_condition_is_not_price_evidence',
    'Only_current_authorized_knowledge_can_support_a_price_on_both_paths',
    'A_confirmed_price_or_free_service_can_be_quoted_and_recovered',
    'Duration_is_not_treated_as_a_price',
    'An_address_remains_usable_and_a_missing_price_does_not_erase_the_other_answer',
  ].map(resolucion);
  const horarios = [
    'A_range_in_a_faq_depends_on_todays_calendar_even_without_schedule_keywords',
    'An_authorized_address_survives_the_missing_hours_in_a_double_question',
    'Todays_hours_and_address_do_not_prove_a_different_answer',
    'A_range_is_supported_on_the_open_day_without_a_faq',
    'Today_cannot_borrow_a_weekly_slot_against_a_special_date',
    'Today_uses_the_organizations_local_date_on_both_paths',
    'An_unknown_or_different_day_cannot_supply_todays_hours',
    'A_closure_overrides_the_weekly_faq_without_erasing_a_separate_confirmed_price',
  ].map(resolucion);
  const precio = agente('A_price_without_a_source_is_not_proposed_or_replayed_even_if_the_provider_reports_no_gap');
  const recuperacion = agente('Special_hours_for_today_survive_recovery_without_another_provider_call');
  const simulacion = agente('Simulation_uses_the_local_day_for_todays_special_hours');
  function comprobar(archivos, esperados) {
    assert.deepEqual(seleccionar(archivos.map(ruta)).map(p=>p.metodo).sort(),esperados.toSorted(),archivos.join(', '));
  }
  const reglas = ['AssistantChannelProposalPolicy','AssistantChannelResolutionPolicy','AssistantChannelPricePolicy'];
  const todos = [...precios,...horarios,precio,recuperacion,simulacion];
  for (const regla of reglas) comprobar([regla],todos);
  comprobar([...reglas,'AssistantAgentSimulationRequester'],todos);
  for (const entrada of ['AssistantChannelExecutionRequester','ConversationAgentService'])
    comprobar([entrada],[...horarios,precio,recuperacion]);
  comprobar(['AssistantChannelTurnBuilder'],[...horarios,recuperacion,simulacion]);
  comprobar(['AssistantAgentSimulationRequester'],[...horarios,simulacion]);
  comprobar(['AssistantAgentSimulationBuilder'],[simulacion]);
  assert.equal(seleccionar([ruta('Otra/AssistantChannelProposalPolicy')]).length,0);
});
