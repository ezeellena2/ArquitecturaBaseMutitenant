import { unzipSync } from 'fflate';
import { resumir } from '../cobertura/resumen.mjs';

const patrones = {
  'cobertura-front': /^coverage-summary\.json$/,
  'cobertura-back': /^(Domain|Application)\.UnitTests\.cobertura\.xml$/,
  integracion: /^integracion-[1-4]\.xml$/,
};

export function extraer(bytes, tipo) {
  let total = 0;
  const contenido = unzipSync(bytes, { filter: archivo => {
    if (!patrones[tipo].test(archivo.name)) return false;
    total += archivo.originalSize;
    if (total > 120_000_000) throw new Error('Informe demasiado grande');
    return true;
  }});
  return Object.values(contenido).map(b => Buffer.from(b).toString('utf8'));
}

export function cobertura(back, front) {
  const filas = resumir(back).filter(f => ['Domain','Application'].includes(f.proyecto));
  if (front.length) {
    const {covered,total} = JSON.parse(front[0]).total.lines;
    filas.push({ proyecto:'Front', cubiertas:covered, lineas:total });
  }
  for (const {cubiertas,lineas} of filas) {
    if (![cubiertas,lineas].every(Number.isSafeInteger) || cubiertas<0 || lineas<=0 || cubiertas>lineas)
      throw new Error('Totales de cobertura inválidos');
  }
  return filas;
}

const casos = {
  'A05.1': ['Server_requires_pkce_and_rotating_refresh_tokens_without_password_flow',
    'Revoking_one_browser_session_keeps_the_same_users_other_session_valid'],
  'A05.3': ['A_route_rejects_every_access_it_does_not_declare',
    'Identifiers_of_another_organization_person_or_operator_answer_404_without_data_or_effects'],
  'A06.1': ['Every_route_with_identifiers_has_an_isolation_case',
    'Identifiers_of_another_organization_person_or_operator_answer_404_without_data_or_effects'],
  'A06.3': ['Public_site_routes_answer_only_on_a_published_subdomain',
    'Public_rows_visible_only_when_published','Shared_rows_visible_only_to_parties','Business_sees_only_what_was_shared'],
  'A08.3': ['Rollback_discards_the_binding_and_a_confirmed_commit_replays_201_200_and_202_even_after_transport_key_deletion',
    'In_flight_returns_409_and_replay_revalidates_current_permission_403_and_target_existence_404',
    'Two_hosts_arbitrate_same_key_and_different_body_while_work_is_in_progress'],
  'A09.1': ['Second_edit_with_stale_xmin_returns_conflict_without_overwriting_first',
    'Api_returns_409_with_stable_code_for_concurrent_edit','Edit_without_version_is_rejected_before_the_action'],
  'A09.2': ['Worker_runs_once_per_cycle_across_replicas_and_isolated_account_failure_keeps_other_accounts_saved',
    'A_pending_own_key_alert_is_enqueued_once_for_the_real_verified_owner_across_two_hosts'],
  'A09.4': ['Claim_commits_before_transport_and_an_expired_lease_becomes_uncertain_without_old_completion',
    'Capture_seals_its_rule_revision_and_redelivered_messages_confirm_each_effect_once_in_order',
    'Outbox_drain_schedules_deferred_retry_when_key_ring_is_not_ready_and_delivers_once_ready'],
  'A10.2': ['Legacy_entries_are_ignored_role_changes_advance_the_cache_and_other_tenants_are_isolated',
    'Tenant_status_cache_is_invalidated_after_status_change'],
  'A10.4': ['Without_redis_the_business_answers_and_readiness_is_degraded',
    'An_open_stream_resyncs_while_redis_is_stopped_and_receives_notices_again_after_reconnection',
    'Redis_oom_noeviction_degrades_readiness_without_breaking_requests_and_recovers_after_the_oom_window'],
  'A13.2': ['Own_file_download_rechecks_permission_after_the_private_stream_opens',
    'Rescue_and_route_do_not_disclose_another_organizations_pending_file',
    'Release_uses_the_owners_transaction_and_only_deletes_released_files_after_storage_succeeds'],
  'A16.1': ['Liveness_endpoint_responds_ok','Readiness_returns_200_degraded_when_only_redis_is_down',
    'Readiness_returns_503_when_postgres_fails_and_liveness_stays_ok','The_email_check_is_part_of_the_readiness'],
};

export function leerPruebas(xmls) {
  const resultados = new Map();
  for (const xml of xmls) {
    for (const [tag] of xml.matchAll(/<test\s[^>]+>/g)) {
      const nombre = tag.match(/\bname="([^"]+)"/)?.[1].split('(')[0].split('.').at(-1);
      const estado = tag.match(/\bresult="(Pass|Fail|Skip)"/)?.[1];
      if (!nombre || !/^[A-Za-z_][A-Za-z_0-9]{0,250}$/.test(nombre) || !estado) continue;
      const previo = resultados.get(nombre);
      if (!previo || (previo !== 'Fail' && estado !== 'Pass')) resultados.set(nombre,estado);
    }
  }
  return resultados;
}

export function integracion(resultados, fuente) {
  const filas = Object.entries(casos).map(([id,nombres])=>{
    const pasaron = nombres.filter(n=>resultados.get(n)==='Pass');
    return { id, estado: pasaron.length===nombres.length ? 'cumple' : 'pendiente', fuente,
      motivo: pasaron.length+'/'+nombres.length+' casos de integración aprobados. '+nombres.join(' · ') };
  });
  const fallos = [...resultados].filter(([,v])=>v==='Fail').map(([nombre])=>nombre);
  if (fallos.length) filas.push({id:'A03.1',estado:'falla',fuente,gravedad:'Alta',
    motivo:('Fallos de integración ('+fallos.length+'). '+fallos.join(', ')).slice(0,990),
    propuesta:'Contrastar el resultado esperado con el observado en CI y ejecutar la prueba dirigida en el mismo corte.'});
  return filas;
}

export function controlesCI(b,f) {
  const filas = [];
  function aprobar(id, origen, motivo) {
    filas.push({id, estado:'cumple', fuente:origen.fuente, motivo});
  }
  const ok = (origen,...pasos) => pasos.every(p=>origen.pasos[p]==='success');
  if (ok(b,'Compilar') && b.sinAdvertencias) aprobar('A01.1',b,'Build Release de la solución con cero advertencias.');
  if (ok(b,'Probar Domain, Application y Architecture') && b.arquitectura) {
    aprobar('A01.2',b,'ArchitectureTests · LayerDependencyTests y ModuleIsolationTests.');
    if (ok(b,'Compilar')) aprobar('A01.3',b,'DuplicateCodeTests y compilación con CA1502.');
  }
  if (ok(f,'Compilar','Verificar lint')) aprobar('A02.1',f,'Compilación de producción con tsc y lint.');
  if (ok(f,'Probar') && f.limites) aprobar('A02.2',f,'Vitest · límites de módulos y composición del front.');
  if (f.pareja && ok(f,'Compilar','Verificar contratos generados')) {
    aprobar('A02.4',f,'Contratos generados y compilación para la pareja de commits.');
  }
  if (f.pareja && f.pasos['Verificar contratos generados']==='failure' && f.obsoleto) {
    filas.push({id:'A02.4',estado:'falla',fuente:f.fuente,gravedad:'Alta',
      motivo:'El contrato generado '+f.obsoleto+' no coincide con el back.',
      propuesta:'Regenerar los contratos del front y verificar contracts:check y build con el mismo back.'});
  }
  if (b.secretos && f.secretos) aprobar('A04.1',{fuente:b.secretos+' · '+f.secretos},
    'Gitleaks finalizó sin detectar secretos en los dos repositorios.');
  if (b.pasos['Probar Domain, Application y Architecture']==='failure')
    filas.push({id:'A03.1',estado:'falla',fuente:b.fuente,gravedad:'Alta',
      motivo:'Falló el paso de pruebas rápidas del back.',
      propuesta:'Revisar las clases fallidas del trabajo de Domain, Application y Architecture.'});
  if (f.pasos.Probar==='failure')
    filas.push({id:'A03.1',estado:'falla',fuente:f.fuente,gravedad:'Alta',
      motivo:'Falló el paso de pruebas de Vitest.',propuesta:'Revisar los casos fallidos del front en CI.'});
  if (b.conclusion==='success' && f.pareja && ok(f,'Probar') && b.integracionCompleta)
    aprobar('A03.1',b,'Suite de CI del back, cuatro partes de integración y suite de Vitest.');
  return filas;
}
