using ArquitecturaBaseMultitenant.Domain.Results;
namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

public static class WhatsAppErrors
{
    public const string FlowTooManyFilesCode = "WhatsApp.Flow.TooManyFiles";
    public const string ChatFileNotFoundCode = "WhatsApp.Chat.FileNotFound";
    public const string ChatFileTooLargeCode = "WhatsApp.Chat.FileTooLarge";
    public const string ChatFileUnsupportedCode = "WhatsApp.Chat.FileUnsupported";
    public const string ChatUploadBusyCode = "WhatsApp.Chat.UploadBusy";
    public const string ChatUploadQueueFullCode = "WhatsApp.Chat.UploadQueueFull";
    public const string ChatUploadTimedOutCode = "WhatsApp.Chat.UploadTimedOut";

    public const string CountryNotAllowedCode = "WhatsApp.Phone.CountryNotAllowed";
    public const string WebhookTooManyRequestsCode = "WhatsApp.Webhook.TooManyRequests";
    public static readonly Error CountryNotAllowed = Error.Validation(CountryNotAllowedCode, "WhatsApp is not enabled for that country.");
    public static Error WebhookTooManyRequests(int retryAfter) => Error.TooManyRequests(WebhookTooManyRequestsCode,
        "Too many webhook requests.", new Dictionary<string, object?> { ["retryAfter"] = retryAfter });
    public static readonly Error InvalidSignature = Error.Unauthorized("WhatsApp.Webhook.InvalidSignature", "Invalid webhook signature.");
    public static readonly Error InvalidPayload = Error.Validation("WhatsApp.Webhook.InvalidPayload", "Invalid webhook payload.");
    public static readonly Error LeaseExpired = Error.Conflict("WhatsApp.Inbound.LeaseExpired", "Inbound message lease expired.");

    public const string NumberNotFoundCode = "WhatsApp.Number.NotFound";
    public const string NumberAlreadyConnectedCode = "WhatsApp.Number.AlreadyConnected";
    public const string WabaAlreadyConnectedCode = "WhatsApp.Waba.AlreadyConnected";
    public const string NumberSignupExpiredCode = "WhatsApp.Number.SignupExpired";
    public const string NumberMetaRejectedCode = "WhatsApp.Number.MetaRejected";
    public const string NumberReconnectMismatchCode = "WhatsApp.Number.ReconnectMismatch";
    public const string NumberTwoStepVerificationCode = "WhatsApp.Number.TwoStepVerification";
    public const string NumberSelectionExpiredCode = "WhatsApp.Number.SelectionExpired";
    public const string NumberSelectionInvalidCode = "WhatsApp.Number.SelectionInvalid";
    public const string ConversationNotFoundCode = "WhatsApp.Conversation.NotFound";
    public const string ConversationTakenByOtherCode = "WhatsApp.Conversation.TakenByOther";
    public const string ConversationWindowClosedCode = "WhatsApp.Conversation.WindowClosed";
    public const string ConversationPaymentRequiredCode = "WhatsApp.Conversation.PaymentRequired";
    public const string ConversationReconnectRequiredCode = "WhatsApp.Conversation.ReconnectRequired";
    public const string ConversationNumberRestrictedCode = "WhatsApp.Conversation.NumberRestricted";
    public const string ConversationReadOnlyCode = "WhatsApp.Conversation.ReadOnly";
    public const string BotTooManyOptionsCode = "WhatsApp.Bot.TooManyOptions";
    public const string BotSupportUnavailableCode = "WhatsApp.Bot.SupportUnavailable";
    public const string TeamNotFoundCode = "WhatsApp.Team.NotFound";
    public const string TeamAssistantUnavailableCode = "WhatsApp.Team.AssistantUnavailable";
    public const string TeamNameTakenCode = "WhatsApp.Team.NameTaken";
    public const string ContactNotFoundCode = "WhatsApp.Contact.NotFound";
    public const string TemplateNotFoundCode = "WhatsApp.Template.NotFound";
    public const string TemplateNameTakenCode = "WhatsApp.Template.NameTaken";
    public const string TemplateNotApprovedCode = "WhatsApp.Template.NotApproved";
    public const string TemplateNumberRequiredCode = "WhatsApp.Template.NumberRequired";
    public const string BroadcastNotFoundCode = "WhatsApp.Broadcast.NotFound";
    public const string BroadcastNoRecipientsCode = "WhatsApp.Broadcast.NoRecipients";
    public const string BroadcastNotCancellableCode = "WhatsApp.Broadcast.NotCancellable";
    public const string BroadcastNotPausedCode = "WhatsApp.Broadcast.NotPaused";
    public const string BroadcastWindowExpiredCode = "WhatsApp.Broadcast.WindowExpired";
    public const string BroadcastInvalidWindowCode = "WhatsApp.Broadcast.InvalidWindow";
    public const string BroadcastNoEligibleRecipientsCode = "WhatsApp.Broadcast.NoEligibleRecipients";
    public const string BroadcastTemplateWithoutUnsubscribeCode = "WhatsApp.Broadcast.TemplateWithoutUnsubscribe";
    public const string RatesUnavailableCode = "WhatsApp.Rates.Unavailable";
    public const string ImportInvalidFileCode = "WhatsApp.Import.InvalidFile";
    public const string ImportTooManyRowsCode = "WhatsApp.Import.TooManyRows";
    public const string LinkNotFoundCode = "WhatsApp.Link.NotFound";
    public const string ChatLinkNotFoundCode = "WhatsApp.ChatLink.NotFound";
    public const string ChatAlreadyLinkedCode = "WhatsApp.ChatLink.AlreadyLinked";
    public const string PhoneImportConsentRequiredCode = "WhatsApp.PhoneImport.ConsentRequired";
    public const string PhoneImportDailyLimitCode = "WhatsApp.PhoneImport.DailyLimit";
    public const string PhoneImportTooManyInvitationsCode = "WhatsApp.PhoneImport.TooManyInvitations";
    public const string RetryAfterKey = "retryAfter";
    public const string DailyLimitKey = "dailyLimit";

    public static readonly Error NumberNotFound = Error.NotFound(NumberNotFoundCode, "Number not found.");
    public static readonly Error NumberAlreadyConnected = Error.Conflict(NumberAlreadyConnectedCode, "That number is already connected.");
    public static readonly Error WabaAlreadyConnected = Error.Conflict(WabaAlreadyConnectedCode, "That Meta WhatsApp account is already connected.");
    public static readonly Error NumberSignupExpired = Field(NumberSignupExpiredCode, "The Meta signup expired. Connect the number again.", "code", ErrorType.Validation);
    public static Error NumberMetaRejected(string metaCode) => Error.ServiceUnavailable(NumberMetaRejectedCode,
        "Meta rejected the connection.", new Dictionary<string, object?> { ["metaCode"] = metaCode });
    public static Error NumberReconnectMismatch(string selectedNumber, string expectedNumber) => Error.Conflict(NumberReconnectMismatchCode,
        "The selected number does not match the number being reconnected.",
        new Dictionary<string, object?> { ["selectedNumber"] = selectedNumber, ["expectedNumber"] = expectedNumber });
    public static Error NumberTwoStepVerification(string displayNumber) => Error.Conflict(NumberTwoStepVerificationCode,
        "The number has two-step verification enabled in WhatsApp Business.",
        new Dictionary<string, object?> { ["metaCode"] = "133005", ["displayNumber"] = displayNumber });
    public static readonly Error NumberSelectionExpired = Error.Conflict(NumberSelectionExpiredCode,
        "The number selection expired. Start the connection again.");
    public static readonly Error NumberSelectionInvalid = Field(NumberSelectionInvalidCode,
        "The number selection is not valid.", "selectionToken", ErrorType.Validation);
    public static Error ChatFileTooLarge(long limit) => ChatFileSizeError(limit, ErrorType.Validation);

    public static Error ChatUploadTooLarge(long limit) => ChatFileSizeError(limit, ErrorType.PayloadTooLarge);

    private static Error ChatFileSizeError(long limit, ErrorType type) =>
        Field(ChatFileTooLargeCode, "The file is over WhatsApp's limit for its type.", "file", type)
            with
        { Metadata = new Dictionary<string, object?> { ["limit"] = limit } };
    public static readonly Error ChatFileUnsupported = Field(ChatFileUnsupportedCode,
        "WhatsApp doesn't accept this file type.", "file", ErrorType.Validation);
    public static readonly Error ChatUploadTimedOut = Error.Validation(ChatUploadTimedOutCode,
        "The file took too long to upload. Try again.");
    public static Error ChatUploadBusy(int retryAfter) => Error.TooManyRequests(ChatUploadBusyCode,
        "You're already uploading a file. Wait for it to finish.", new Dictionary<string, object?> { ["retryAfter"] = retryAfter });
    public static Error ChatUploadQueueFull(int retryAfter) => Error.TooManyRequests(ChatUploadQueueFullCode,
        "Many files are being uploaded right now. Try again in a moment.", new Dictionary<string, object?> { ["retryAfter"] = retryAfter });
    public static readonly Error ChatFileNotFound = Error.NotFound(ChatFileNotFoundCode, "The file was not found.");
    public static readonly Error ConversationNotFound = Error.NotFound(ConversationNotFoundCode, "Conversation not found.");

    /// <summary>
    /// 272: el plazo de los chats de una organización va de 1 al máximo que fija la plataforma al guardar. El texto del campo
    /// dice ese máximo, que el validador no conoce.
    /// </summary>
    public const string ChatRetentionOutOfRangeCode = "WhatsApp.Settings.ChatRetentionOutOfRange";
    public const string MaxChatRetentionDaysKey = "maxChatRetentionDays";
    public static Error ChatRetentionOutOfRange(int maxChatRetentionDays) => Error.Validation(ChatRetentionOutOfRangeCode,
        "The retention is above the platform maximum.", new Dictionary<string, object?> { [MaxChatRetentionDaysKey] = maxChatRetentionDays });

    /// <summary>
    /// E14 (decisión 270): el tiempo para contestar un formulario por WhatsApp va de 1 al máximo que fija la plataforma al guardar.
    /// </summary>
    public const string FlowSessionHoursOutOfRangeCode = "WhatsApp.Settings.FlowSessionHoursOutOfRange";
    public const string MaxFlowSessionHoursKey = "maxFlowSessionHours";
    public static Error FlowSessionHoursOutOfRange(int maxFlowSessionHours) => Error.Validation(FlowSessionHoursOutOfRangeCode,
        "The time to answer is above the platform maximum.", new Dictionary<string, object?> { [MaxFlowSessionHoursKey] = maxFlowSessionHours });

    /// <summary>Al menos un país habilitado debe tener tarifas de Meta cargadas para estimar costos de plantillas y difusiones.</summary>
    public const string CountriesWithoutRatesCode = "WhatsApp.Settings.CountriesWithoutRates";
    public static readonly Error CountriesWithoutRates = Field(CountriesWithoutRatesCode,
        "Include at least one country with Meta rates.", "allowedCountries", ErrorType.Validation);

    /// <summary>ADR 0066: solo se marca como revisado un mensaje que quedó «Sin confirmar».</summary>
    public const string MessageNotUncertainCode = "WhatsApp.Message.NotUncertain";
    public static readonly Error MessageNotUncertain = Error.Conflict(MessageNotUncertainCode, "The message is not unconfirmed.");
    public static Error ConversationTakenByOther(string takenBy) => Error.Conflict(ConversationTakenByOtherCode,
        "Someone else took this conversation.", new Dictionary<string, object?> { ["takenBy"] = takenBy });
    public static readonly Error ConversationWindowClosed = Error.Conflict(ConversationWindowClosedCode, "More than 24 hours passed: send a template.");
    public static readonly Error ConversationPaymentRequired = Error.Conflict(ConversationPaymentRequiredCode, "The number needs a payment method in Meta.");
    public static readonly Error ConversationReconnectRequired = Error.Conflict(ConversationReconnectRequiredCode, "The WhatsApp connection expired. Reconnect the number.");
    public static Error ConversationNumberRestricted(DateTime? restrictedUntilUtc) => restrictedUntilUtc is { } until
        ? Error.Conflict(ConversationNumberRestrictedCode, "WhatsApp restricted this number from sending templates.",
            new Dictionary<string, object?> { ["restrictedUntilUtc"] = until })
        : Error.Conflict(ConversationNumberRestrictedCode, "WhatsApp restricted this number from sending templates.");
    public static readonly Error ConversationReadOnly = Error.Conflict(ConversationReadOnlyCode, "The number of this conversation is disconnected.");
    public static readonly Error BotTooManyOptions = Field(BotTooManyOptionsCode, "The menu allows up to 10 options.", "menu", ErrorType.Validation);
    public static readonly Error BotSupportUnavailable = Field(BotSupportUnavailableCode, "Support is unavailable.", "menu", ErrorType.Validation);
    public static readonly Error TeamNotFound = Error.NotFound(TeamNotFoundCode, "Team not found.");
    public static readonly Error TeamAssistantUnavailable = Error.Validation(TeamAssistantUnavailableCode,
        "That assistant is deactivated or doesn't exist.");
    public static readonly Error TeamNameTaken = Field(TeamNameTakenCode, "There is already a team with that name.", "name", ErrorType.Conflict);
    public static readonly Error ContactNotFound = Error.NotFound(ContactNotFoundCode, "Contact not found.");
    public static readonly Error TemplateNotFound = Error.NotFound(TemplateNotFoundCode, "Template not found.");
    public static readonly Error TemplateNameTaken = Field(TemplateNameTakenCode, "There is already a template with that name.", "name", ErrorType.Conflict);
    /// <summary>Sin un número conectado no hay cuenta de Meta donde mandar la plantilla: es un estado, no un rechazo de Meta (CC27).</summary>
    public static readonly Error TemplateNumberRequired = Error.Conflict(TemplateNumberRequiredCode, "Connect a number to create templates.");
    public static readonly Error TemplateNotApproved = Field(TemplateNotApprovedCode, "Meta has not approved that template.", "templateId", ErrorType.Conflict);
    public static readonly Error BroadcastNotFound = Error.NotFound(BroadcastNotFoundCode, "Broadcast not found.");
    public static readonly Error BroadcastNoRecipients = Field(BroadcastNoRecipientsCode, "No contact in that audience accepts promotions.", "audience", ErrorType.Validation);
    public static readonly Error BroadcastNotCancellable = Error.Conflict(BroadcastNotCancellableCode, "The broadcast can no longer be cancelled.");
    public static readonly Error BroadcastNotPaused = Error.Conflict(BroadcastNotPausedCode, "Only paused broadcasts can be resumed.");
    public static readonly Error BroadcastWindowExpired = Error.Conflict(BroadcastWindowExpiredCode, "The broadcast window expired.");
    public static readonly Error BroadcastInvalidWindow = Field(BroadcastInvalidWindowCode, "Invalid broadcast window.", "sendUntilUtc", ErrorType.Validation);
    public static readonly Error BroadcastNoEligibleRecipients = Error.Conflict(BroadcastNoEligibleRecipientsCode, "There are no eligible pending recipients.");
    /// <summary>
    /// Una difusión es Marketing y cada mensaje lleva «No recibir más» (KAN-45): una Utility que Meta pasó a Marketing se creó sin
    /// ese botón, así que sirve en una conversación pero no en una difusión.
    /// </summary>
    public static readonly Error BroadcastTemplateWithoutUnsubscribe = Field(BroadcastTemplateWithoutUnsubscribeCode,
        "That template has no unsubscribe button, so it cannot be used for broadcasts.", "templateId", ErrorType.Conflict);
    public static readonly Error RatesUnavailable = Error.Conflict(RatesUnavailableCode, "There are no active WhatsApp rates to calculate the broadcast cost.");
    public static readonly Error ImportInvalidFile = Field(ImportInvalidFileCode, "Upload an .xlsx or .csv file like the sample.", "file", ErrorType.Validation);
    public static readonly Error ImportTooManyRows = Field(ImportTooManyRowsCode, "The file has more than 5,000 rows.", "file", ErrorType.Validation);
    public static readonly Error LinkNotFound = Error.NotFound(LinkNotFoundCode, "Link not found.");
    public static readonly Error ChatLinkNotFound = Error.NotFound(ChatLinkNotFoundCode, "Chat link not found.");
    public static readonly Error ChatAlreadyLinked = Error.Conflict(ChatAlreadyLinkedCode, "The chat is already linked.");
    /// <summary>«Cargar teléfonos» invita solo si quien carga confirma que la persona aceptó los mensajes (decisión 179).</summary>
    public static readonly Error PhoneImportConsentRequired = Field(PhoneImportConsentRequiredCode,
        "Confirm that the person agreed to receive WhatsApp messages.", "consentConfirmed", ErrorType.Validation);
    /// <summary>
    /// Tope diario de invitaciones por WhatsApp de «Cargar teléfonos» (decisión 1 de los arreglos de la revisión), que cuenta
    /// también sus reenvíos desde Usuarios o desde una empresa (B9).
    /// </summary>
    public static Error PhoneImportDailyLimit(int retryAfterSeconds) => Error.TooManyRequests(PhoneImportDailyLimitCode,
        "No more WhatsApp invitations can be sent for now, and nothing was saved.",
        new Dictionary<string, object?> { [RetryAfterKey] = Math.Max(1, retryAfterSeconds) });
    /// <summary>
    /// Una carga con más invitaciones que el tope diario (el menor entre el de la organización y el global) no entra ni con la
    /// ventana vacía: sin espera, con el máximo en <c>dailyLimit</c>, para partirla (B9).
    /// </summary>
    public static Error PhoneImportTooManyInvitations(int dailyLimit) => Error.Validation(PhoneImportTooManyInvitationsCode,
        "The upload has more invitations than can be sent by WhatsApp in a day, and nothing was saved.",
        new Dictionary<string, object?> { [DailyLimitKey] = dailyLimit });

    // Formularios por WhatsApp (E14, §4): armar y publicar el Flow, la vista oficial, mandar desde el chat y recibir la respuesta.
    public const string FlowOptionNotOfferedCode = "WhatsApp.Flow.OptionNotOffered";
    public static readonly Error FlowOptionNotOffered = Error.Validation(FlowOptionNotOfferedCode, "The option wasn't offered.");

    public const string FlowTextTooLongCode = "WhatsApp.Flow.TextTooLong";
    public static readonly Error FlowTextTooLong = Error.Validation(FlowTextTooLongCode, "Text exceeds the maximum length.");

    public const string FlowTooManyComponentsCode = "WhatsApp.Flow.TooManyComponents";
    public static readonly Error FlowTooManyComponents = Error.Validation(FlowTooManyComponentsCode, "Up to 50 items.");

    public const string FlowResponseTooLargeCode = "WhatsApp.Flow.ResponseTooLarge";
    public static readonly Error FlowResponseTooLarge = Error.Validation(FlowResponseTooLargeCode, "The response may exceed the limit.");

    public const string FlowUnsupportedConfigurationCode = "WhatsApp.Flow.UnsupportedConfiguration";
    public static readonly Error FlowUnsupportedConfiguration = Error.Validation(FlowUnsupportedConfigurationCode, "It can't be shown this way.");

    public const string FlowProviderRejectedCode = "WhatsApp.Flow.ProviderRejected";
    public static readonly Error FlowProviderRejected = Error.Failure(FlowProviderRejectedCode, "WhatsApp rejected the publication.");

    public const string FlowValidationFailedCode = "WhatsApp.Flow.ValidationFailed";
    public static readonly Error FlowValidationFailed = Error.Failure(FlowValidationFailedCode, "WhatsApp didn't accept the form.");

    public const string FlowDependentListNotSupportedCode = "WhatsApp.Flow.DependentListNotSupported";
    public const string FlowTooManyLocationsCode = "WhatsApp.Flow.TooManyLocations";
    public const string FlowConditionNotSupportedCode = "WhatsApp.Flow.ConditionNotSupported";
    public static Error FlowConditionNotSupported(string reason) => Error.Validation(FlowConditionNotSupportedCode,
        "WhatsApp can't show this condition.", new Dictionary<string, object?> { ["reason"] = reason });

    public const string FlowRowsMinimumOverLimitCode = "WhatsApp.Flow.RowsMinimumOverLimit";
    public static Error FlowRowsMinimumOverLimit(int limit, int minimum) => Error.Validation(FlowRowsMinimumOverLimitCode,
        "This block requires more items than WhatsApp allows.",
        new Dictionary<string, object?> { ["limit"] = limit, ["minimum"] = minimum });

    public const string FlowValidationUnlocatedCode = "WhatsApp.Flow.ValidationUnlocated";
    public static readonly Error FlowValidationUnlocated = Error.Failure(FlowValidationUnlocatedCode,
        "WhatsApp didn't accept how the app built the form. It isn't a problem with your questions: if it happens again, contact support.");

    public const string FlowAccountUnavailableCode = "WhatsApp.Flow.AccountUnavailable";
    public static readonly Error FlowAccountUnavailable = Error.ServiceUnavailable(FlowAccountUnavailableCode, "The WhatsApp account isn't available.");

    public const string FlowPreviewUnavailableCode = "WhatsApp.Flow.PreviewUnavailable";
    public static readonly Error FlowPreviewUnavailable = Error.ServiceUnavailable(FlowPreviewUnavailableCode, "WhatsApp didn't respond. Try again.");

    public const string FlowNotPublishedForNumberCode = "WhatsApp.Flow.NotPublishedForNumber";
    public static readonly Error FlowNotPublishedForNumber = Error.Conflict(FlowNotPublishedForNumberCode, "It isn't published for this number.");

    public const string FlowNumberAmbiguousCode = "WhatsApp.Flow.NumberAmbiguous";
    public static readonly Error FlowNumberAmbiguous = Error.Validation(FlowNumberAmbiguousCode, "The number can be read two ways.");

    public const string FlowSessionExpiredCode = "WhatsApp.Flow.SessionExpired";
    public static readonly Error FlowSessionExpired = Error.Conflict(FlowSessionExpiredCode, "The response arrived too late.");

    /// <summary>
    /// E17: el turno de la deprecación ya no es de quien lo pide (otro lo tomó, su reserva venció o el binding cambió de estado).
    /// Lo usa solo el worker; nunca llega a una persona.
    /// </summary>
    public const string FlowBindingStaleFenceCode = "WhatsApp.FlowBinding.StaleFence";
    public static readonly Error FlowBindingStaleFence = Error.Conflict(FlowBindingStaleFenceCode, "The deprecation turn is no longer current.");

    public const string ChatNotEmployeeCode = "WhatsApp.Chat.NotEmployee";
    public static readonly Error ChatNotEmployee = Error.Conflict(ChatNotEmployeeCode, "They're no longer a member.");

    public const string ChatFormUnavailableCode = "WhatsApp.Chat.FormUnavailable";
    public static readonly Error ChatFormUnavailable = Error.Conflict(ChatFormUnavailableCode, "It can no longer be sent.");

    public const string ChatSendPendingCode = "WhatsApp.Chat.SendPending";
    public static readonly Error SuggestionAlreadyHandled = Error.Conflict("WhatsApp.Suggestion.AlreadyHandled", "This suggestion was already sent or dismissed.");
    public const string SuggestionConversationChangedCode = "WhatsApp.Suggestion.ConversationChanged";
    public const string SuggestionVersionChangedCode = "WhatsApp.Suggestion.VersionChanged";
    public const string SuggestionFormNameKey = "formName";
    public const string SuggestionInvalidSelectionCode = "WhatsApp.Suggestion.InvalidSelection";
    public static readonly Error SuggestionInvalidSelection = Error.Validation(SuggestionInvalidSelectionCode,
        "Some selected fields are not part of this suggestion.");
    public static readonly Error SuggestionConversationChanged = Error.Conflict(SuggestionConversationChangedCode,
        "The conversation was taken after the suggestion was prepared. Refresh the chat before sending it.");
    public static Error SuggestionVersionChanged(string formName) => Error.Conflict(SuggestionVersionChangedCode,
        "A new version of the form was published. Choose the current form to send it.",
        new Dictionary<string, object?> { [SuggestionFormNameKey] = formName });
    public static readonly Error ChatSendPending = Error.Conflict(ChatSendPendingCode, "A message is being sent.");

    /// <summary>E14 (WA-Chats-Respuesta s7): el mensaje del chat ya venció por retención, pero la respuesta sigue guardada.</summary>
    public const string MessageUnavailableCode = "WhatsApp.Message.Unavailable";

    private static ValidationError Field(string code, string description, string field, ErrorType type) =>
        new(code, description, new Dictionary<string, string[]> { [field] = [code] }, type);
}
