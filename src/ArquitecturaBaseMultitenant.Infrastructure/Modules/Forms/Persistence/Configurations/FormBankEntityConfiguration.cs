using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Configurations;

internal sealed class FormBankEntityConfiguration : IEntityTypeConfiguration<FormBankEntity>
{
    public void Configure(EntityTypeBuilder<FormBankEntity> builder)
    {
        builder.ToTable("BankEntities", Schemas.Platform,
            table => table.HasCheckConstraint("CK_BankEntities_Code", "\"Code\" ~ '^[0-9]{3}$' AND \"Code\" <> '000'"));
        builder.HasKey(bank => bank.Code);
        builder.Property(bank => bank.Code).HasMaxLength(FormBankEntity.CodeLength);
        builder.Property(bank => bank.Name).HasMaxLength(FormBankEntity.MaxNameLength).IsRequired();
        builder.Property(bank => bank.SearchName).HasMaxLength(FormBankEntity.MaxSearchNameLength).IsRequired();
    }
}
