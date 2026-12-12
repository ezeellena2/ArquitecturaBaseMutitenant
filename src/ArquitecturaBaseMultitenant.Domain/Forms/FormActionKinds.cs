namespace ArquitecturaBaseMultitenant.Domain.Forms;

public enum FormRecordState { Received, PendingApproval, Approved, Rejected, Voided, Superseded }

public enum FormApprovalState { Open, Approved, Rejected, Closed }

public enum FormActionExecutionState { NotApplicable, Pending, InProgress, Done, Failed, Uncertain }

public enum FormActionRecipientState { NotApplicable, Pending, InProgress, Sent, Delivered, Read, Failed, Unconfirmed }

public enum FormActionRecipientKind { Member, Contact, Address }

public enum FormActionRecipientChannel { WhatsApp, Email }

public enum FormExecutionLastRequestKind { Retry, RetryRecipient }
