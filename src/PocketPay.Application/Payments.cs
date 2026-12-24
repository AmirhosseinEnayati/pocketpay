using PocketPay.Domain;

namespace PocketPay.Application;

public interface IPaymentStore
{
    Task<Wallet?> FindAsync(Guid id, CancellationToken ct);
    void Add(Wallet wallet);
    void Add(Transfer transfer);
    Task SaveAsync(CancellationToken ct);
}

public sealed class WalletNotFoundException : Exception;
public sealed class BalanceChangedException(Exception cause)
    : Exception("Wallet changed during transfer. Retry with the current balance.", cause);

public sealed record TransferRequest(Guid SourceWalletId, Guid DestinationWalletId, decimal Amount);

public sealed class Payments(IPaymentStore store)
{
    public async Task<Wallet> CreateAsync(decimal balance, bool isVip, CancellationToken ct)
    {
        var wallet = new Wallet(balance, isVip);
        store.Add(wallet);
        await store.SaveAsync(ct);
        return wallet;
    }

    public async Task<Wallet> GetAsync(Guid id, CancellationToken ct) =>
        await store.FindAsync(id, ct) ?? throw new WalletNotFoundException();

    public async Task<TransferQuote> QuoteAsync(TransferRequest request, CancellationToken ct)
    {
        var source = await GetAsync(request.SourceWalletId, ct);
        var destination = await GetAsync(request.DestinationWalletId, ct);
        return source.Quote(destination, request.Amount);
    }

    public async Task<Transfer> TransferAsync(TransferRequest request, CancellationToken ct)
    {
        var source = await GetAsync(request.SourceWalletId, ct);
        var destination = await GetAsync(request.DestinationWalletId, ct);
        var transfer = source.TransferTo(destination, request.Amount);
        store.Add(transfer);
        await store.SaveAsync(ct);
        return transfer;
    }
}
