import { unzipSync } from 'fflate';
import { resumir } from '../cobertura/resumen.mjs';

const patrones = {
  'cobertura-front': /^coverage-summary\.json$/,
  'cobertura-back': /^(Domain|Application)\.UnitTests\.cobertura\.xml$/,
  integracion: /^integracion-\d+\.xml$/,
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
  'A05.2': ['Each_access_keeps_its_scope_email_permissions_and_profile_version',
    'Company_permission_is_checked_on_the_exact_company_and_a_revoked_member_is_disconnected',
    'Membership_cache_reads_global_access_index_until_the_members_generation_advances'],
  'A05.4': ['The_operator_uses_the_integration_permission_and_audits_the_requested_change',
    'Only_operators_with_audit_read_query_and_a_bad_cursor_is_rejected',
    'Platform_edits_business_modules_with_reason_version_and_same_commit_event'],
  'A06.2': ['Every_protected_table_has_forced_rls_and_its_class_policy',
    'Every_protected_table_has_the_prevent_tenant_change_trigger_with_unquoted_columns',
    'Every_private_form_table_enforces_rls_across_organizations_and_blocks_anonymous_runtime_queries'],
  'A07.1': ['The_model_has_no_changes_outside_the_snapshot','The_snapshot_is_the_target_model_of_the_last_migration',
    'Every_migration_class_is_discovered_through_its_designer',
    'Down_goes_back_without_envelopes_and_refuses_to_lose_one',
    'Historical_work_blocks_startup_until_the_previous_version_finishes_draining'],
  'A07.2': ['Every_column_a_reader_searches_has_a_trigram_index_with_the_search_expression',
    'Platform_untaken_index_goes_up_and_down_recovers_and_is_used_by_platform_untaken_count_without_messages_join',
    'A_cut_while_building_the_new_ordering_index_keeps_the_old_one_valid_and_migrates_again',
    'A_listing_filtered_by_a_column_without_an_index_fails_naming_the_table_and_the_query',
    'Every_foreign_key_constant_names_a_foreign_key_of_the_model'],
  'A07.3': ['A_previous_binary_releases_the_primary_use_without_deleting_a_retained_copy',
    'An_old_version_envelope_only_wakes_its_row_and_the_turn_runs_it',
    'The_shared_permission_cache_keeps_a_code_that_only_the_next_version_knows'],
  'A07.4': ['Migration_up_backfills_existing_rows_and_down_restores_previous_schema_without_data_loss',
    'Empty_and_upgraded_up_down_up_preserves_notices_pending_requests_grants_and_cascade',
    'Forward_upgrade_preserves_existing_reference_rows_and_installs_runtime_permissions_and_RLS'],
  'A08.2': ['Empty_framework_errors_are_problem_details','Http_rejects_instant_without_offset_with_problem_details',
    'Http_rejects_numeric_enum_with_problem_details','Create_and_update_reject_bodies_larger_than_512_kib_with_413_problem_details',
    'Reference_routes_have_success_schemas_and_problem_details_errors'],
  'A09.3': ['Concurrent_claims_restart_expiry_and_stale_workers_keep_one_atomic_effect',
    'Stopping_after_first_delivery_commits_it_without_resending_on_restart',
    'Private_commit_recovers_after_global_complete_failure_or_client_abort'],
  'A10.1': ['A_load_that_crosses_a_commit_never_caches_the_old_value_under_the_new_generation',
    'A_commit_in_one_api_is_read_by_the_other_without_waiting_for_expiration',
    'A_failed_commit_neither_advances_the_generation_nor_drops_the_entry',
    'User_status_is_cached_until_its_generation_advances',
    'Publishing_a_new_legal_document_or_recording_an_acceptance_takes_effect_immediately_through_cache_generations'],
  'A10.3': ['Two_apis_share_each_window_and_a_rejection_tells_when_to_retry',
    'Each_organization_has_its_own_limit_and_the_global_is_shared',
    'Mcp_lists_live_permissions_without_session_affinity_and_shares_the_credential_quota'],
  'A13.3': ['Current_retention_expires_and_deletes_only_due_rows_and_preserves_a_shared_original',
    'Retention_leaves_a_pending_attachment_that_fails_for_the_next_pass_and_still_purges_the_others_with_their_files',
    'Retention_of_an_organization_conversation_removes_its_proposal_and_keeps_a_saved_one',
    'Neutral_retention_participant_consolidates_before_delete_and_preserves_rows_if_org_fails'],
  'A13.4': ['Pdf_content_keeps_catalog_data_and_rows_but_omits_hidden_fields_and_a_fenced_location',
    'Saved_deleted_subject_conversation_is_readable_exportable_with_redaction_and_blocks_new_turns',
    'An_additional_export_permission_hides_downloads_and_blocks_the_direct_route'],
  'A14.1': ['Selected_tool_permission_is_checked_before_reserving_and_revoked_before_replay',
    'The_writer_requires_the_route_permission_an_exact_pending_id_and_its_current_version',
    'Business_tools_use_real_role_filters_invitation_states_RLS_and_repeat_permissions',
    'Each_mcp_action_writer_is_registered_only_once_across_the_installed_modules'],
  'A14.2': ['The_worker_and_a_quick_query_run_their_tool_read_only_with_the_tenant_and_person_of_who_asked',
    'Submission_report_over_mcp_follows_live_record_permissions',
    'The_model_gets_aggregated_rows_and_the_saved_report_runs_again_with_the_permissions_of_now'],
  'A14.3': ['Network_and_timeout_exceptions_map_to_safe_meta_codes_while_caller_cancellation_propagates',
    'A_provider_that_never_answers_is_cut_at_its_delivery_timeout_without_holding_the_row_and_the_next_goes_out',
    'A_provider_failure_reaches_the_provider_once_without_global_retries',
    'Provider_failure_or_missing_usage_finishes_conservatively_and_replay_never_invokes_again'],
  'A14.4': ['Two_hosts_serialize_daily_quota_and_budget_without_overspending',
    'Daily_projection_keeps_one_platform_quota_per_organization_and_isolates_own_quota_by_current_organization',
    'Concurrent_completion_keeps_summary_budget_and_cost_in_one_database_snapshot'],
  'A15.1': ['Replica_recovers_an_abandoned_invocation_without_repeating_its_possible_external_effect',
    'A_turn_of_a_crashed_copy_waits_for_its_place_again_instead_of_passing_the_limit',
    'A_copy_that_lost_the_lease_cannot_overwrite_the_outcome_of_the_copy_that_reclaimed_it'],
  'A15.2': ['After_five_confirms_a_cut_or_shutdown_persists_the_prefix_before_handover',
    'Replays_a_committed_mcp_write_after_its_transport_completion_was_lost',
    'Redeliveries_keep_their_scope_lease_and_retry_budget_until_durable_closure'],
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

const ensayos = new Map([
  ['A07.3',['convivencia','Falta ejecutar la versión anterior sobre el esquema nuevo.']],
  ['A07.4',['reversion','Falta revertir el binario y comprobar las escrituras compatibles.']],
  ['A15.2',['reconexion','Falta cortar y reconectar la base y la cola con operaciones confirmadas.']],
]);

function detalle(nombres, estados, pendiente) {
  const pasaron = estados.filter(e=>e==='Pass').length;
  return pasaron+'/'+nombres.length+' casos de integración aprobados. '+(pendiente ? pendiente+' ' : '')+
    nombres.map((n,i)=>estados[i]+' · '+n).join(' · ');
}

function tecladoCompleto(filas) {
  return Array.isArray(filas) && filas.length===4 && [390,1440].every(width=>['es-AR','en-US'].every(idioma=>
    filas.some(m=>m?.width===width && m.idioma===idioma && Number.isSafeInteger(m.controles) && m.controles>0 &&
      [m.ida,m.vuelta,m.nombres,m.foco].every(n=>n===m.controles) && m.violaciones===0 &&
      m.busqueda===true && (width!==390 || m.menu===true))));
}

// El perfil v1 conserva los resultados por método en el motivo. Exigir la fila completa
// permite releer cortes archivados sin aceptar una omisión, un resumen parcial u otra prueba.
export function sumarEnsayos(automaticos, manuales) {
  const filas = [...automaticos];
  const accesibilidad = manuales.filter(c=>c.id==='A12.2');
  if (accesibilidad.some(c=>c.ensayo==='teclado-portada' || c.ensayo==='teclado-privado') &&
      !filas.some(c=>c.id==='A12.2')) {
    filas.push({id:'A12.2',estado:'pendiente',fuente:'Chrome',motivo:'Falta la medición automática de portada del corte.'});
  }
  const portada = filas.findIndex(c=>c.id==='A12.2' && c.estado==='pendiente' && c.esperaTeclado===true);
  if (portada>=0 && accesibilidad.some(c=>c.ensayo==='teclado-privado' && ['cumple','falla'].includes(c.estado)) &&
      accesibilidad.some(c=>c.ensayo==='teclado-portada' && c.estado==='cumple' && tecladoCompleto(c.teclado))) {
    filas[portada] = {...filas[portada], estado:'cumple', esperaTeclado:false,
      motivo:'Portada sin infracciones automáticas y con primer foco visible en los dos anchos e idiomas. Recorrido de teclado verificado por separado.'};
  }
  for (const [id,[ensayo,pendiente]] of ensayos) {
    const pruebas = manuales.filter(c=>c.id===id && c.estado==='cumple');
    if (!pruebas.length) continue;
    const nombres = casos[id];
    const estados = nombres.map(()=>'Pass');
    const esperado = detalle(nombres,estados,pendiente);
    const i = filas.findIndex(c=>c.id===id && c.estado==='pendiente' && c.motivo===esperado);
    if (i>=0 && pruebas.some(c=>c.ensayo===ensayo)) {
      filas[i] = {...filas[i],estado:'cumple',motivo:detalle(nombres,estados)};
    } else if (!filas.some(c=>c.id===id)) {
      filas.push({id,estado:'pendiente',fuente:'Integración',motivo:'Falta el resultado de integración del corte.'});
    }
  }
  return filas.concat(manuales);
}

export function integracion(resultados, fuente) {
  const filas = Object.entries(casos).map(([id,nombres])=>{
    const pasaron = nombres.filter(n=>resultados.get(n)==='Pass');
    const fallo = nombres.some(n=>resultados.get(n)==='Fail');
    const completo = !ensayos.has(id) && pasaron.length===nombres.length;
    return { id, estado: fallo?'falla':completo?'cumple':'pendiente', fuente,
      ...(fallo?{gravedad:'Alta',propuesta:'Revisar la variante fallida en el XML y repetir el caso aislado.'}:{}),
      motivo: detalle(nombres,nombres.map(n=>resultados.get(n)??'Ausente'),ensayos.get(id)?.[1]) };
  });
  const fallos = [...resultados].filter(([,v])=>v==='Fail').map(([nombre])=>nombre);
  if (fallos.length) filas.push({id:'A03.1',estado:'falla',fuente,gravedad:'Alta',
    motivo:('Fallos de integración ('+fallos.length+'). '+fallos.join(', ')).slice(0,990),
    propuesta:'Contrastar el resultado esperado con el observado en CI y ejecutar la prueba dirigida en el mismo corte.'});
  return filas;
}

/** El peso de cada entrada del front, como lo imprime scripts/tamano.mjs. */
export function entradasDe(log) {
  return [...log.matchAll(/^\S+Z bien\s+(Portada pública|Ingreso|App de la organización): ([\d.]+) kB de (\d+) kB\s*$/gm)]
    .map(([,nombre,kb,tope])=>({nombre,kb:Number(kb),tope:Number(tope)}));
}

/** Los casos de Vitest sumados entre los trabajos. Si falta el resumen de alguno, no hay total. */
export function vitestDe(logs) {
  const partes = logs.map(log=>log.replace(/\x1B\[[0-9;]*m/g,''))
    .map(texto=>/Test Files\s+(?:\d+ failed \| )?\d+ passed/.test(texto) && texto.match(/\bTests\s+(?:(\d+) failed \| )?(\d+) passed[^\r\n]*?\((\d+)\)/));
  if (!partes.length || partes.some(p=>!p)) return undefined;
  const suma = i=>partes.reduce((n,p)=>n+Number(p[i]??0),0);
  return { fallos:suma(1), aprobados:suma(2), total:suma(3) };
}

export function controlesCI(b,f) {
  const filas = [];
  function aprobar(id, origen, motivo) {
    filas.push({id, estado:'cumple', fuente:origen.fuente, motivo});
  }
  const ok = (origen,...pasos) => pasos.every(p=>origen.pasos[p]==='success');
  if (ok(b,'Compilar') && b.sinAdvertencias) aprobar('A01.1',b,'Build Release de la solución con cero advertencias.');
  const viejo = 'Probar Domain, Application y Architecture';
  if ((ok(b,viejo) || ok(b,'Probar la arquitectura')) && b.arquitectura) {
    aprobar('A01.2',b,'ArchitectureTests · LayerDependencyTests y ModuleIsolationTests.');
    if (ok(b,'Compilar')) aprobar('A01.3',b,'DuplicateCodeTests y compilación con CA1502.');
  }
  if (ok(f,'Compilar','Verificar lint')) aprobar('A02.1',f,'Compilación de producción con tsc y lint.');
  if (f.tamano==='success' && f.entradas?.length===3 && f.entradas.every(e=>e.kb>0 && e.kb<=e.tope)
      && new Set(f.entradas.map(e=>e.nombre)).size===3)
    aprobar('A12.1',{fuente:f.fuenteTamano},'Descarga inicial de JS y CSS con gzip. '+
      f.entradas.map(e=>e.nombre+' '+e.kb+' de '+e.tope+' kB').join(' · '));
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
  if ([viejo,'Probar Domain y Application','Probar la arquitectura'].some(p=>b.pasos[p]==='failure'))
    filas.push({id:'A03.1',estado:'falla',fuente:b.fuente,gravedad:'Alta',
      motivo:'Falló el paso de pruebas rápidas del back.',
      propuesta:'Revisar las clases fallidas de Domain, Application y ArchitectureTests en el resumen de la corrida.'});
  if (f.pasos.Probar==='failure')
    filas.push({id:'A03.1',estado:'falla',fuente:f.fuente,gravedad:'Alta',
      motivo:'Falló el paso de pruebas de Vitest.',propuesta:'Revisar los casos fallidos del front en CI.'});
  if (b.conclusion==='success' && f.pareja && ok(f,'Probar') && b.integracionCompleta)
    aprobar('A03.1',b,'Suite de CI del back, todas las partes de integración y suite de Vitest.');
  return filas;
}
