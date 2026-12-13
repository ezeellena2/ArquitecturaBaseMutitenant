using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record FormDocumentReviewRow(Guid Id, FormDocumentInbox Inbox, string FileName, Guid? ReviewedByUserId, DateTime? ReviewedAtUtc, DateTime? AutoLoadedAtUtc)
{
    public StructuredConversationInbox SourceInbox => Inbox == FormDocumentInbox.Internal
        ? StructuredConversationInbox.Internal : StructuredConversationInbox.Customers;

    public override string ToString() => nameof(FormDocumentReviewRow);
}
