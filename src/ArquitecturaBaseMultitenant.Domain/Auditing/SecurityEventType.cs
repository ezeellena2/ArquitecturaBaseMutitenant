namespace ArquitecturaBaseMultitenant.Domain.Auditing;

/// <summary>
/// Identifica el cambio sensible registrado en un evento de seguridad. Permite distinguir cambios de
/// ingreso, bajas de cuenta y acciones administrativas de plataforma.
/// </summary>
public enum SecurityEventType
{
    LoginMethodChanged,
    AccountDeletionRequested,
    AccountDeletionCancelled,
    AccountDeleted,
    OrganizationMembershipEnded,
    PlatformSettingsChanged,
    PlatformOperatorGranted,
    OrganizationRejected,
    OrganizationSuspended,
    OrganizationReactivated,
    OrganizationClosed,
    OrganizationApproved,
    OrganizationCreated,
    OrganizationProvisioningRetried,
    PlatformTenantEntered,
    TenantFeaturesChanged,
    PublicPageUnpublished,
    PublicPagePublicationAllowed,
    OrganizationDomainVerified,
    OrganizationDomainRemoved,
    AccountSuspended,
    AccountReactivated,
    AccountSessionsRevoked,
    AccountRecoveryApproved,
    AccountRecoveryRejected,
    PlatformOperatorInvited,
    PlatformOperatorPermissionsChanged,
    PlatformOperatorRemoved,
    LegalDocumentPublished,
    PlatformOperatorInvitationResent,
    PlatformOperatorInvitationRevoked,
    PlatformAuthenticatorConfigured,
    PlatformAuthenticatorReset,
    PlatformRecoveryCodeUsed,
    PlatformReauthenticated,
    IntegrationCredentialCreatedByOperator,
    IntegrationCredentialRotatedByOperator,
    IntegrationCredentialRevokedByOperator,
    ModuleOfferChanged,
}
