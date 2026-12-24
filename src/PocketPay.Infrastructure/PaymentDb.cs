using Microsoft.EntityFrameworkCore;
using PocketPay.Application;
using PocketPay.Domain;

namespace PocketPay.Infrastructure;

public sealed class PaymentDb(DbContextOptions<PaymentDb> options) : DbContext(options), IPaymentStore
{
    public DbSet<Wallet> Wallets => Set<Wallet>();
    public DbSet<Transfer> Transfers => Set<Transfer>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        var wallet = model.Entity<Wallet>();
        wallet.Property(w => w.Balance).HasPrecision(18, 2);
        wallet.Property<byte[]>("Version").IsRowVersion();

        var transfer = model.Entity<Transfer>();
        transfer.Property(t => t.Amount).HasPrecision(18, 2);
        transfer.Property(t => t.Fee).HasPrecision(18, 2);
        transfer.HasOne<Wallet>().WithMany().HasForeignKey(t => t.SourceWalletId).OnDelete(DeleteBehavior.Restrict);
        transfer.HasOne<Wallet>().WithMany().HasForeignKey(t => t.DestinationWalletId).OnDelete(DeleteBehavior.Restrict);
    }

    public async Task<Wallet?> FindAsync(Guid id, CancellationToken ct) =>
        await Wallets.FindAsync([id], ct);

    void IPaymentStore.Add(Wallet wallet) => Wallets.Add(wallet);
    void IPaymentStore.Add(Transfer transfer) => Transfers.Add(transfer);

    public async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            // EF commits both balances and the transfer record in one transaction.
            await SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new BalanceChangedException(ex);
        }
    }
}
