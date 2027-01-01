import { execFileSync } from 'node:child_process';
import { pathToFileURL } from 'node:url';
import { conIndice } from './indice.mjs';

// Los números coinciden con la guía. Rutas exactas, sin adivinar por palabras en el diff.
const producto = 'ArquitecturaBaseMultitenant.';
const integracion = 'Api.IntegrationTests';
const dominio = 'Domain.UnitTests';
function prueba(caso, fuentes, metodo, proyecto = integracion, parte) {
  return { caso, metodo, proyecto: producto+proyecto, parte,
    fuentes: fuentes.map(f => 'src/'+producto+f+'.cs') };
}

const archivos = ['Api/Files/StoredFileResults','Application/Services/Files/StoredFileService'];
const cache = ['Infrastructure/Caching/SharedCache','Infrastructure/Caching/HybridCacheExtensions'];
const etiquetas = ['Infrastructure/Caching/CacheTags','Infrastructure/Caching/CacheGenerationInterceptor',
  'Infrastructure/Caching/CacheTagCollector'];
const permisos = ['Infrastructure/Caching/RolePermissionCache','Infrastructure/Persistence/Readers/RoleReader'];
const cuenta = ['Api/Controllers/Platform/PlatformAccountsController','Domain/Users/AccountLifecycle'];
const baja = ['Application/Services/Legal/AccountDeletionService','Application/Services/Legal/AccountDeletionScheduler',
  'Application/Services/Legal/AccountDeletionRequester','Api/Controllers/Account/AccountDeletionController'];
const metodos = ['Domain/Authentication/LoginMethod','Application/Services/Identity/LoginMethodEditor',
  'Application/Services/Identity/AccountLoginMethodsService','Api/Controllers/Account/AccountLoginMethodsController'];
const correo = ['Domain/ValueObjects/Email'];
const reserva = ['Api/Idempotency/IdempotencyFilter','Infrastructure/Idempotency/IdempotencyStore',
  'Infrastructure/Persistence/Configurations/Platform/IdempotencyKeyConfiguration'];

const respuestas = ['AssistantChannelProposalPolicy','AssistantChannelResolutionPolicy','AssistantChannelPricePolicy']
  .map(nombre=>'Application/Modules/Assistant/Services/'+nombre);

const ejecucion = [...respuestas,'Application/Modules/Assistant/Services/AssistantChannelExecutionRequester',
  'Application/Modules/Assistant/Services/ConversationAgentService'];
const turno = 'Application/Modules/Assistant/Services/AssistantChannelTurnBuilder';
const simulador = 'Application/Modules/Assistant/Services/AssistantAgentSimulationRequester';
const horario = [...ejecucion,turno];
const avisoPorTelefono = [
  'Application/Modules/WhatsApp/Services/WhatsAppServiceNoticeSender',
  'Application/Modules/WhatsApp/Interfaces/Persistence/IWhatsAppServiceNoticeReader',
  'Application/Modules/WhatsApp/Models/WhatsAppServiceNoticeRouteRow',
  'Application/Interfaces/Integrations/Messaging/IServiceNoticeSender',
  'Application/Models/Messaging/ServiceNotice',
  'Application/Modules/Helpdesk/Services/HelpdeskNoticePolicy',
  'Application/Modules/Helpdesk/Interfaces/Persistence/IHelpdeskNoticeAudienceReader',
  'Application/Modules/Helpdesk/Models/HelpdeskNoticeAudienceRow',
];

export const catalogo = [
  prueba(1, [...archivos,'Api/Modules/Forms/Controllers/BusinessFormRecordsController',
    'Infrastructure/Modules/Forms/Persistence/Readers/FormRecordReader.Files','Application/Modules/Forms/Services/FormRecordQueryService'],
    'Modules.Forms.FormRecordIsolationTests.File_routes_require_the_exact_private_link_and_deliver_only_the_verified_variant',
    integracion, 'Modules/Forms/FormRecordIsolationTests.FileDownloads.cs'),
  prueba(1, [...archivos,'Api/Modules/WhatsApp/Controllers/WhatsAppConversationsControllerBase',
    'Application/Modules/WhatsApp/Services/WhatsAppChatFileReadService','Infrastructure/Modules/WhatsApp/Persistence/WhatsAppChatFileReader'],
    'Modules.WhatsApp.WhatsAppInboxTests.Attachment_is_projected_only_in_detail_and_only_its_inbox_can_open_it',
    integracion, 'Modules/WhatsApp/WhatsAppInboxTests.Files.cs'),
  prueba(2, [...permisos,...etiquetas,'Domain/Authorization/Role','Domain/Authorization/RoleAssignment'],
    'Platform.RolePermissionCacheIsolationTests.Changing_a_role_refreshes_every_member_of_the_organization'),
  prueba(2, ['Application/Modules/Helpdesk/Services/HelpdeskAccessGuard'],
    'Modules.Helpdesk.HelpdeskPermissionChangeTests.Private_content_requires_read_all_after_the_final_member_read'),
  prueba(2, ['Application/Services/Roles/PermissionService','Application/Interfaces/Integrations/Caching/IRequestCacheGenerations',
    'Infrastructure/Caching/SharedCache'],
    'Persistence.DistributedCacheTests.Worker_permissions_read_generations_once_per_decision_and_refresh_the_next_one'),
  prueba(3, [...cache,'Infrastructure/Caching/CacheEntry'],
    'Persistence.DistributedCacheTests.A_failed_load_is_retried_and_only_the_recovered_value_is_cached'),
  prueba(4, ['Infrastructure/Caching/CacheTagInvalidator','Infrastructure/Caching/CacheKeys',
    'Infrastructure/Caching/CacheGenerationInterceptor','Infrastructure/Caching/SharedCache'],
    'Persistence.DistributedCacheTests.Warm_common_entries_need_no_SQL_and_a_commit_evicts_the_other_replica'),
  prueba(4, [...cache,...etiquetas,'Infrastructure/Caching/TenantStatusCache'],
    'Persistence.DistributedCacheTests.A_reader_inside_a_transaction_uses_the_committed_generation'),
  prueba(4, [...cache,...etiquetas],
    'Persistence.DistributedCacheTests.A_load_that_crosses_a_commit_never_caches_the_old_value_under_the_new_generation'),
  prueba(5, [...permisos,...etiquetas,'Infrastructure/Caching/CacheKeys'],
    'Platform.RolePermissionCacheIsolationTests.Legacy_entries_are_ignored_role_changes_advance_the_cache_and_other_tenants_are_isolated'),
  prueba(6, [...cuenta,'Application/Services/Platform/PlatformAccountStateService'],
    'Platform.PlatformAccountStateTests.Suspension_revokes_every_session_reactivation_restores_access_and_revoke_keeps_the_state'),
  prueba(6, [...cuenta,'Application/Services/Platform/PlatformAccountDeletionService'],
    'Platform.PlatformAccountDeletionTests.An_active_account_goes_to_pending_deletion_with_the_operator_and_the_person_can_cancel'),
  prueba(8, ['Application/Services/Messaging/EmailQuotaGuard','Application/Services/Messaging/MessageQuotaGuard',
    'Infrastructure/Persistence/Repositories/MessageQuotaRepository','Domain/Messaging/MessageQuotaWindow'],
    'Messaging.EmailQuotaEndpointsTests.Each_organization_has_its_own_limit_and_the_global_is_shared'),
  prueba(9, ['Api/Modules/Assistant/AssistantNewKeyRateLimitFilter','Api/RateLimiting/RateLimitMiddleware',
    'Infrastructure/Caching/RedisWindowQuotaCounter','Infrastructure/Persistence/WindowQuotaCounter'],
    'Modules.Assistant.AssistantRateLimitTests.A_new_key_over_its_quota_never_reaches_the_provider_and_keeping_the_key_is_free'),
  prueba(10, ['Domain/Users/AccountLifecycle'],
    'Users.AccountLifecycleTests.Grace_boundary_cannot_be_cancelled_and_can_be_completed', dominio),
  prueba(10, baja, 'Legal.AccountDeletionTests.Request_commits_grace_and_revokes_consumer_business_and_cookie_sessions'),
  prueba(10, ['Infrastructure/BackgroundJobs/AccountDeletionRunner','Infrastructure/Persistence/Repositories/AccountDeletionRepository',
    'Application/Services/Legal/AccountDeletionProcessor','Application/Services/Legal/AccountDeletionProcessingService'],
    'Legal.AccountDeletionProcessingTests.Durable_claim_resumes_partial_cleanup_and_anonymizes_pending_or_suspended_once'),
  prueba(11, [...metodos,'Application/Services/Identity/LoginMethodVerifier','Application/Services/Identity/LoginMethodIssuer'],
    'Identity.AccountMethodsHttpTests.An_unverified_reservation_is_preserved_until_proof_and_its_code_keeps_attempts_and_resends'),
  prueba(11, [...metodos,'Application/Services/Identity/LoginMethodGuard'],
    'Identity.AccountSessionActionsTests.Primary_and_removal_need_no_ticket_and_keep_a_verified_primary_and_the_last_method'),
  prueba(12, correo, 'ValueObjects.EmailTests.Dots_and_plus_tags_are_part_of_the_identity_even_for_gmail', dominio),
  prueba(13, correo, 'ValueObjects.EmailTests.Emails_with_the_same_normalized_value_are_equal', dominio),
  prueba(13, [...correo,'Application/Services/Auth/SignupPolicy','Application/Services/Auth/SignupCodeRequester',
    'Infrastructure/Persistence/Readers/LoginMethodReader','Api/Json/EmailJsonConverter'],
    'Auth.SignupTests.Existing_email_with_different_case_is_rejected_without_creating_second_account'),
  prueba(15, reserva, 'Api.IdempotencyTests.Parallel_requests_with_the_same_key_execute_once_and_replay_the_response'),
  prueba(15, ['Infrastructure/Persistence/Configurations/Platform/IdempotencyKeyConfiguration','Infrastructure/Idempotency/IdempotencyKey'],
    'Persistence.AuditAndIdempotencyModelTests.Idempotency_keys_use_platform_and_enforce_uniqueness_even_without_a_tenant'),
  prueba(15, ['Api/Idempotency/IdempotencyDurableAttribute','Application/Services/Idempotency/DurableIdempotencyService',
    'Application/Services/Idempotency/DurableIdempotencyWriter','Infrastructure/Persistence/Repositories/DurableIdempotencyRepository'],
    'Api.DurableIdempotencyTests.In_flight_returns_409_and_replay_revalidates_current_permission_403_and_target_existence_404'),
  prueba(16, [...reserva,'Api/Idempotency/IdempotentAttribute'],
    'Api.IdempotencyTests.Created_response_replays_the_original_location_without_executing_again'),
  prueba(17, ['Domain/WhatsApp/WhatsAppChatBase','Domain/WhatsApp/WhatsAppChat'],
    'WhatsApp.WhatsAppPhoneEchoTests.Phone_echo_marks_chat_answered_and_clears_waiting_without_opening_window_or_changing_assignment', dominio),
  prueba(17, ['Application/Modules/WhatsApp/Services/WhatsAppConversationService','Application/Modules/WhatsApp/Services/WhatsAppReplyIssuer',
    'Domain/WhatsApp/WhatsAppChatBase'],
    'Modules.WhatsApp.WhatsAppInboxTests.Nobody_replies_after_the_24_hour_window_or_once_the_number_is_disconnected'),
  prueba(17, ['Infrastructure/Modules/WhatsApp/WhatsAppChannelSender','Infrastructure/Modules/WhatsApp/WhatsAppCloudClient'],
    'Modules.WhatsApp.WhatsAppOutboxTests.Queue_delayed_past_inbound_window_rejects_terminally_and_erases_payload_without_HTTP'),
  ...[
    'A_number_changed_during_final_authorization_never_receives_the_notice',
    'Permission_revoked_while_the_number_is_being_checked_stops_the_delivery',
    'Queue_delay_expires_the_text_window_and_only_sends_the_approved_template',
  ].map(nombre => prueba(17, avisoPorTelefono, 'Modules.WhatsApp.WhatsAppServiceNoticeTests.' + nombre, 'Application.UnitTests')),
  ...[
    'Authorization_requires_the_exact_verified_phone_method_and_owner',
    'Only_enabled_facts_in_the_same_episode_are_grouped_once',
  ].map(nombre => prueba(17, avisoPorTelefono, 'Modules.Helpdesk.HelpdeskNoticePreferenceTests.' + nombre, 'Application.UnitTests')),
  prueba(18, ['Application/Modules/Assistant/Services/AssistantStateBuilder','Application/Modules/Assistant/Models/AssistantBudgetProgressResponse'],
    'Modules.Assistant.AssistantStateBudgetTests.Monthly_progress_preserves_decimal_thresholds_and_unclipped_over_budget_cost'),
  prueba(18, ['Application/Modules/Assistant/Services/AssistantUsageBuilder'],
    'Modules.Assistant.AssistantUsageFinanceTests.Single_funding_uses_latest_completed_budget_snapshot_and_exact_unclipped_progress'),
  prueba(18, ['Application/Common/Formatting/DisplayFormatter'],
    'Common.DisplayFormatterTests.Typed_methods_share_one_culture_profile_and_match_display_contract','Application.UnitTests'),
  prueba(19, ['Infrastructure/Persistence/Extensions/QueryableExtensions','Infrastructure/Persistence/Extensions/CursorCodec',
    'Application/Common/Pagination/CursorResult','Application/Common/Pagination/CursorRequest'],
    'Persistence.CursorPaginationTests.Consecutive_cursor_pages_generate_identical_parameterized_sql'),
  prueba(20, ['Domain/Forms/FormWorkLease','Infrastructure/Modules/Forms/Persistence/Repositories/FormWorkLeaseStore',
    'Infrastructure/Modules/Forms/Persistence/Configurations/FormWorkLeaseConfiguration'],
    'Modules.Forms.FormWorkLeaseTests.Two_people_asking_for_the_last_place_at_once_take_turns_and_only_one_gets_it'),
  prueba(20, ['Infrastructure/Modules/WhatsApp/Persistence/WhatsAppCodeQuotaRepository',
    'Application/Modules/WhatsApp/Services/WhatsAppCodeQuotaIssuer'],
    'Modules.WhatsApp.WhatsAppCodeQuotaPersistenceTests.Two_emitters_compete_for_last_slot_and_UTC_rollover_renews_it'),
  prueba(21, ['Infrastructure/Modules/WhatsApp/Webhook/WhatsAppWebhookReader','Infrastructure/Phones/LibPhoneNumberParser'],
    'Modules.WhatsApp.WhatsAppWebhookReaderTests.Invalid_phones_and_missing_fields_are_skipped_and_logged_without_raw_phone_numbers'),
  prueba(22, ['Application/Common/Text/TextNormalizer','Api/Json/NormalizedStringJsonConverter',
    'Application/Services/Profile/ProfileService','Api/Json/JsonConfiguration'],
    'Identity.AccountProfileNamesTests.Parts_are_independent_optional_normalized_and_persist_the_full_name'),
  prueba(23, ['Api/Json/JsonConfiguration'], 'Json.EnumAndOffsetJsonTests.Http_accepts_enum_names'),
  prueba(24, ['Infrastructure/Caching/RedisRateLimitCounter'],
    'Security.DistributedRateLimitTests.Without_redis_two_apis_count_together_in_postgres'),
  prueba(24, ['Infrastructure/Caching/RedisRateLimitCounter','Infrastructure/Caching/RedisWindowQuotaCounter'],
    'Security.DistributedRateLimitTests.Consumption_continues_when_redis_falls_and_when_it_comes_back'),
  prueba(25, ['Infrastructure/Caching/RedisExclusiveSlots','Application/Interfaces/Integrations/Security/IExclusiveSlots'],
    'Persistence.RedisExclusiveSlotsTests.Losing_the_redis_key_makes_renew_return_zero_signals_lease_lost_logs_a_warning_and_stops_renewing'),
  prueba(26, ['Application/Modules/Assistant/Services/AssistantAccessPolicy','Application/Modules/Assistant/Services/AssistantNoticePolicy',
    'Application/Interfaces/Integrations/Caching/IRequestCacheGenerations','Application/Modules/Assistant/Services/AssistantSessionPolicy',
    'Application/Interfaces/Persistence/IActiveSessionReader','Infrastructure/Persistence/Readers/UserTenantAccessReader'],
    'Modules.Assistant.AssistantExecutionActorBusinessTests.Each_worker_decision_reads_versions_once_and_revocation_in_another_replica_only_affects_its_organization'),
  prueba(27, ['Api/Modules/Integrations/Mcp/McpCapabilityCatalog'],
    'Modules.Integrations.McpCapabilityCatalogTests.Listing_reuses_one_projection_and_execution_checks_live_permissions_before_and_after_reading'),
  prueba(27, ['Api/Modules/Integrations/Mcp/McpCapabilityCatalog'],
    'Modules.Integrations.McpCapabilityCatalogTests.An_action_is_listed_only_while_every_module_its_save_route_requires_is_on'),
  prueba(28, ['Infrastructure/Queues/DispatchReceiver'],
    'Messaging.DispatchReceiverTests.Redeliveries_keep_their_scope_lease_and_retry_budget_until_durable_closure'),
  prueba(29, ['Infrastructure/Queues/OrganizationTurnQueue','Infrastructure/Queues/OrganizationTurnConsumer'],
    'Messaging.DispatchCutoverTests.Turn_handoff_rolls_back_and_an_interrupted_final_attempt_gets_one_bounded_recovery',
    integracion, 'Modules/WhatsApp/DispatchTurnHandoffTests.cs'),
  prueba(29, ['Infrastructure/Queues/OrganizationTurnQueue'],
    'Messaging.DispatchCutoverTests.A_turn_releases_and_replaces_only_its_own_lane_while_a_producer_is_waiting',
    integracion, 'Modules/WhatsApp/DispatchTurnHandoffTests.cs'),
  ...[
    'A_figure_needs_its_own_fact_and_the_complete_service_identity',
    'A_different_service_amount_currency_or_condition_is_not_price_evidence',
    'Only_current_authorized_knowledge_can_support_a_price_on_both_paths',
    'A_confirmed_price_or_free_service_can_be_quoted_and_recovered',
    'Duration_is_not_treated_as_a_price',
    'An_address_remains_usable_and_a_missing_price_does_not_erase_the_other_answer',
  ].map(nombre=>prueba(30,respuestas,'Modules.Assistant.AssistantChannelResolutionTests.'+nombre,'Application.UnitTests')),
  ...[
    'A_range_in_a_faq_depends_on_todays_calendar_even_without_schedule_keywords',
    'An_authorized_address_survives_the_missing_hours_in_a_double_question',
    'Todays_hours_and_address_do_not_prove_a_different_answer',
    'A_range_is_supported_on_the_open_day_without_a_faq',
    'Today_cannot_borrow_a_weekly_slot_against_a_special_date',
    'Today_uses_the_organizations_local_date_on_both_paths',
    'An_unknown_or_different_day_cannot_supply_todays_hours',
    'A_closure_overrides_the_weekly_faq_without_erasing_a_separate_confirmed_price',
  ].map(nombre=>prueba(30,[...horario,simulador],
    'Modules.Assistant.AssistantChannelResolutionTests.'+nombre,'Application.UnitTests')),
  prueba(30,[...respuestas,turno,simulador,'Application/Modules/Assistant/Services/AssistantAgentSimulationBuilder'],
    'Modules.Assistant.AssistantConversationAgentTests.Simulation_uses_the_local_day_for_todays_special_hours'),
  prueba(30,horario,
    'Modules.Assistant.AssistantConversationAgentTests.Special_hours_for_today_survive_recovery_without_another_provider_call'),
  prueba(30,ejecucion,
    'Modules.Assistant.AssistantConversationAgentTests.A_price_without_a_source_is_not_proposed_or_replayed_even_if_the_provider_reports_no_gap'),
];

export function seleccionar(rutas) {
  const cambios = new Set(rutas);
  return catalogo.filter(p => p.fuentes.some(f => cambios.has(f)));
}

export function comandos(plan, opciones = []) {
  const grupos = new Map();
  for (const {proyecto,metodo} of plan) {
    if (!grupos.has(proyecto)) grupos.set(proyecto,new Set());
    grupos.get(proyecto).add(proyecto+'.'+metodo);
  }
  return [...grupos].map(([p,metodos]) => ['dotnet','test','--project','tests/'+p+'/'+p+'.csproj',
    ...opciones,'--minimum-expected-tests',String(metodos.size),'--',
    ...[...metodos].flatMap(m => ['--filter-method',m])]);
}

if (process.argv[1] && pathToFileURL(process.argv[1]).href === import.meta.url) {
  const rutas = execFileSync('git',['diff','--cached','--no-renames','--name-only','-z','--','src'],
    {encoding:'utf8'}).split('\0');
  const plan = seleccionar(rutas);
  for (const p of plan) console.log('Comportamiento · '+p.caso+' · '+p.metodo);
  if (plan.length && !process.argv.includes('--listar')) {
    await conIndice(process.cwd(),cwd => {
      for (const [bin,...args] of comandos(plan))
        execFileSync(bin,args,{cwd,stdio:'inherit',timeout:600_000});
    });
  }
}
