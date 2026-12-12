using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record FormRecordActionRow(Guid Id, int Number, uint Version, FormRecordState State, Guid? RespondentUserId);
